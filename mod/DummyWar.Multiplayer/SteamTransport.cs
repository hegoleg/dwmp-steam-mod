using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// One Steam P2P remote. The wire format is identical to NetPeer:
    /// 4-byte little-endian payload length, 1 type byte, payload.
    /// </summary>
    internal sealed class SteamPeer : INetPeer
    {
        private readonly ulong remoteId;
        private readonly ConcurrentQueue<NetMessage> inbox = new ConcurrentQueue<NetMessage>();
        private readonly ConcurrentQueue<Outgoing> outbox = new ConcurrentQueue<Outgoing>();
        private readonly SnapshotReassembler snapshotAssembler = new SnapshotReassembler();
        private volatile bool alive = true;
        // The game's stripped mscorlib only has Interlocked.Increment(ref int).
        // The wire value is still a wrapping uint sequence number.
        private int snapshotSequence;
        private bool oversizeSnapshotWarned;

        private struct Outgoing
        {
            public byte[] Frame;
            public bool Reliable;
        }

        public ulong RemoteId => remoteId;
        public bool Alive => alive;
        public string RemoteAddress => "steam:" + remoteId;

        public SteamPeer(ulong remoteId)
        {
            this.remoteId = remoteId;
            SteamTransport.Register(this);
        }

        public bool Send(MsgType type, byte[] payload)
        {
            if (!alive)
            {
                return false;
            }
            int length = payload != null ? payload.Length : 0;
            if (length < 0 || length > 16 * 1024 * 1024)
            {
                return false;
            }
            if (type == MsgType.Snapshot)
            {
                return SendSnapshot(payload, length);
            }
            bool reliable = !IsUnreliable(type);
            bool queued = EnqueueFrame(type, payload, length, reliable);
            if (type == MsgType.FightStarted)
            {
                Plugin.Info("SteamPeer.Send FightStarted len=" + length + " queued=" + queued +
                    " reliable=" + reliable + " outbox=" + outbox.Count + " remote=" + remoteId);
            }
            return queued;
        }

        /// <summary>
        /// Snapshots are several KB, while Steam's legacy P2P unreliable
        /// packets are limited to 1200 bytes. Split them into small unreliable
        /// no-delay chunks so one lost packet only costs one snapshot instead
        /// of head-of-line blocking every later reliable message.
        /// A 5-byte frame header + 8-byte chunk header + 1000 bytes of data is
        /// 1013 bytes, safely below the Steam limit.
        /// </summary>
        private bool SendSnapshot(byte[] payload, int length)
        {
            int total = SnapshotChunker.CountChunks(length);
            if (total > SnapshotChunker.MaxChunks)
            {
                if (!oversizeSnapshotWarned)
                {
                    oversizeSnapshotWarned = true;
                    Plugin.Warn("Snapshot payload of " + length
                        + " bytes exceeds the Steam chunk limit and was dropped.");
                }
                return false;
            }

            uint sequence = unchecked((uint)Interlocked.Increment(ref snapshotSequence));
            List<byte[]> chunks = SnapshotChunker.Split(payload, sequence);
            for (int i = 0; i < chunks.Count; i++)
            {
                byte[] chunk = chunks[i];
                if (!EnqueueFrame(MsgType.SnapshotChunk, chunk, chunk.Length, false))
                {
                    return false;
                }
            }
            return true;
        }

        private bool EnqueueFrame(MsgType type, byte[] payload, int length, bool reliable)
        {
            if (length < 0 || length > 16 * 1024 * 1024)
            {
                return false;
            }
            if (length > 0 && payload == null)
            {
                return false;
            }
            byte[] frame = new byte[5 + length];
            frame[0] = (byte)length;
            frame[1] = (byte)(length >> 8);
            frame[2] = (byte)(length >> 16);
            frame[3] = (byte)(length >> 24);
            frame[4] = (byte)type;
            if (length > 0)
            {
                Buffer.BlockCopy(payload, 0, frame, 5, length);
            }
            outbox.Enqueue(new Outgoing { Frame = frame, Reliable = reliable });
            return true;
        }

        private static bool IsUnreliable(MsgType type)
        {
            return type == MsgType.Voice ||
                type == MsgType.Ping ||
                type == MsgType.Pong ||
                type == MsgType.ClientInput ||
                type == MsgType.DroneInput ||
                type == MsgType.SnapshotChunk;
        }

        public bool Send(MsgType type, Action<BinaryWriter> writer)
        {
            using (MemoryStream ms = new MemoryStream(1024))
            {
                using (BinaryWriter bw = new BinaryWriter(ms, Encoding.UTF8, true))
                {
                    writer?.Invoke(bw);
                }
                return Send(type, ms.ToArray());
            }
        }

        public bool TryDequeue(out NetMessage message)
        {
            return inbox.TryDequeue(out message);
        }

        internal void Enqueue(byte[] data, int length)
        {
            if (!alive || data == null || length < 5)
            {
                return;
            }
            int payloadLength = data[0] | (data[1] << 8) | (data[2] << 16) | (data[3] << 24);
            if (payloadLength < 0 || payloadLength != length - 5)
            {
                return;
            }
            MsgType type = (MsgType)data[4];
            if (type == MsgType.SnapshotChunk)
            {
                byte[] snapshot;
                if (snapshotAssembler.TryAdd(data, 5, payloadLength, Environment.TickCount, out snapshot))
                {
                    inbox.Enqueue(new NetMessage { Type = MsgType.Snapshot, Payload = snapshot });
                }
                return;
            }
            byte[] payload = new byte[payloadLength];
            if (payloadLength > 0)
            {
                Buffer.BlockCopy(data, 5, payload, 0, payloadLength);
            }
            inbox.Enqueue(new NetMessage { Type = type, Payload = payload });
        }

        internal void Flush()
        {
            if (!alive)
            {
                return;
            }
            // Drop abandoned partial snapshots even if no further chunks arrive.
            snapshotAssembler.Expire(Environment.TickCount);
            // 128 frames leaves headroom for ~11 chunk frames per snapshot at
            // 20 Hz. The outbox is FIFO, so chunks queued after control
            // messages never overtake them.
            for (int i = 0; i < 128; i++)
            {
                Outgoing outgoing;
                if (!outbox.TryDequeue(out outgoing))
                {
                    return;
                }
                if (!SteamTransport.Send(remoteId, outgoing.Frame, outgoing.Reliable))
                {
                    // Only this chunk is requeued; its siblings may already be
                    // in flight and retrying the whole snapshot would multiply
                    // traffic on an unreliable channel.
                    if (outgoing.Frame.Length >= 5)
                    {
                        MsgType failedType = (MsgType)outgoing.Frame[4];
                        int failedLen = outgoing.Frame[0] | (outgoing.Frame[1] << 8) |
                            (outgoing.Frame[2] << 16) | (outgoing.Frame[3] << 24);
                        if (failedType == MsgType.FightStarted || failedType == MsgType.Scenario ||
                            failedType == MsgType.StartBattle || failedType == MsgType.BattleReady ||
                            failedType == MsgType.Ready)
                        {
                            Plugin.Warn("SteamPeer.Send failed: type=" + failedType + " len=" +
                                failedLen + " reliable=" + outgoing.Reliable + " remote=" + remoteId);
                        }
                    }
                    outbox.Enqueue(outgoing);
                    return;
                }
            }
        }

        public void Close()
        {
            if (!alive)
            {
                return;
            }
            Flush();
            alive = false;
            Outgoing ignored;
            while (outbox.TryDequeue(out ignored))
            {
            }
            snapshotAssembler.Clear();
            SteamTransport.Unregister(this);
            SteamTransport.CloseSession(remoteId);
        }
    }

    internal static class SteamTransport
    {
        private static bool initialized;
        private static IntPtr userInterface;
        private static IntPtr networkingInterface;
        private static bool hostMode;
        private static Action<INetPeer> accepted;
        private static readonly ConcurrentDictionary<ulong, SteamPeer> peers =
            new ConcurrentDictionary<ulong, SteamPeer>();
        private static readonly HashSet<ulong> voicePeers = new HashSet<ulong>();

        private const int P2PSessionRequestCallbackId = 1202;

        public static bool Initialized => initialized;
        public static ulong LocalSteamId { get; private set; }

        public static bool Init()
        {
            if (initialized)
            {
                return true;
            }
            try
            {
                if (!SteamNative.SteamAPI_Init())
                {
                    Plugin.Warn("SteamAPI_Init failed. Is Steam running and Spacewar (480) available?");
                    return false;
                }
                userInterface = SteamNative.SteamAPI_SteamUser_v023();
                networkingInterface = SteamNative.SteamAPI_SteamNetworking_v006();
                if (userInterface == IntPtr.Zero || networkingInterface == IntPtr.Zero)
                {
                    Plugin.Warn("Steam interfaces are missing (steam_api64.dll version mismatch).");
                    SteamNative.SteamAPI_Shutdown();
                    return false;
                }
                LocalSteamId = SteamNative.SteamAPI_ISteamUser_GetSteamID(userInterface);
                SteamNative.SteamAPI_ISteamNetworking_AllowP2PPacketRelay(networkingInterface, true);
                if (SteamCallback.Register(1202, 8, OnP2PSessionRequest))
                {
                    Plugin.Info("Steam P2P session-request callback registered.");
                }
                else
                {
                    Plugin.Warn("Steam P2P session-request callback was not registered.");
                }
                initialized = true;
                Plugin.Info("Steam P2P initialized. Local SteamID64: " + LocalSteamId);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam P2P init failed: " + ex.GetType().Name + ": " + ex.Message);
                return false;
            }
        }

        public static bool StartHost(Action<INetPeer> onAccepted)
        {
            if (!Init())
            {
                return false;
            }
            PreAcceptFriends();
            hostMode = true;
            accepted = onAccepted;
            Plugin.Info("Steam host started. SteamID64: " + LocalSteamId);
            return true;
        }

        public static SteamPeer Connect(ulong hostId)
        {
            if (!Init() || hostId == 0)
            {
                return null;
            }
            SteamNative.SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(networkingInterface, hostId);
            SteamPeer peer = new SteamPeer(hostId);
            Plugin.Info("Steam client connecting to " + hostId);
            return peer;
        }

        internal static void Register(SteamPeer peer)
        {
            if (peer != null)
            {
                peers[peer.RemoteId] = peer;
            }
        }

        internal static void Unregister(SteamPeer peer)
        {
            SteamPeer ignored;
            if (peer != null)
            {
                peers.TryRemove(peer.RemoteId, out ignored);
                voicePeers.Remove(peer.RemoteId);
            }
        }

        public static SteamPeer EnsureVoicePeer(ulong remote)
        {
            if (!initialized || remote == 0 || remote == LocalSteamId)
            {
                return null;
            }
            SteamPeer existing;
            if (peers.TryGetValue(remote, out existing) && existing != null && existing.Alive)
            {
                voicePeers.Add(remote);
                return existing;
            }
            SteamNative.SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(networkingInterface, remote);
            SteamPeer peer = new SteamPeer(remote);
            voicePeers.Add(remote);
            Plugin.Info("Voice mesh peer prepared: " + remote);
            return peer;
        }

        internal static void SetVoicePeers(List<ulong> ids)
        {
            if (!initialized)
            {
                return;
            }
            List<ulong> remove = new List<ulong>();
            foreach (ulong id in voicePeers)
            {
                if (ids == null || !ids.Contains(id))
                {
                    remove.Add(id);
                }
            }
            for (int i = 0; i < remove.Count; i++)
            {
                ulong id = remove[i];
                voicePeers.Remove(id);
                SteamPeer peer;
                if (peers.TryGetValue(id, out peer) && peer != null)
                {
                    peer.Close();
                }
            }
            if (ids != null)
            {
                for (int i = 0; i < ids.Count; i++)
                {
                    EnsureVoicePeer(ids[i]);
                }
            }
        }

        internal static SteamPeer[] GetVoicePeers()
        {
            List<SteamPeer> list = new List<SteamPeer>();
            foreach (ulong id in voicePeers)
            {
                SteamPeer peer;
                if (peers.TryGetValue(id, out peer) && peer != null && peer.Alive)
                {
                    list.Add(peer);
                }
            }
            return list.ToArray();
        }

        internal static void ClearVoicePeers()
        {
            voicePeers.Clear();
        }

        internal static bool Send(ulong remote, byte[] frame)
        {
            return Send(remote, frame, true);
        }

        internal static bool Send(ulong remote, byte[] frame, bool reliable)
        {
            if (!initialized || networkingInterface == IntPtr.Zero || frame == null)
            {
                return false;
            }
            // 2 = k_EP2PSendReliable, 1 = k_EP2PSendUnreliableNoDelay.
            // Voice, snapshot chunks and input are small and want low latency,
            // not retransmits; reliable messages keep their ordering guarantee.
            return SteamNative.SteamAPI_ISteamNetworking_SendP2PPacket(
                networkingInterface, remote, frame, (uint)frame.Length,
                reliable ? 2 : 1, 0);
        }

        private static void PreAcceptFriends()
        {
            try
            {
                IntPtr friends = SteamNative.SteamAPI_SteamFriends_v017();
                if (friends == IntPtr.Zero)
                {
                    Plugin.Warn("SteamFriends interface is unavailable.");
                    return;
                }
                const int immediateFriends = 0x04; // k_EFriendFlagImmediate
                int count = SteamNative.SteamAPI_ISteamFriends_GetFriendCount(friends, immediateFriends);
                int accepted = 0;
                for (int i = 0; i < count; i++)
                {
                    ulong friendId = SteamNative.SteamAPI_ISteamFriends_GetFriendByIndex(friends, i, immediateFriends);
                    if (friendId == 0)
                    {
                        continue;
                    }
                    if (SteamNative.SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(networkingInterface, friendId))
                    {
                        accepted++;
                    }
                }
                Plugin.Info("Steam P2P pre-accepted " + accepted + "/" + count + " friends.");
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam pre-accept friends failed: " + ex.Message);
            }
        }

        internal static void CloseSession(ulong remote)
        {
            if (initialized && networkingInterface != IntPtr.Zero)
            {
                SteamNative.SteamAPI_ISteamNetworking_CloseP2PSessionWithUser(networkingInterface, remote);
            }
        }

        private static unsafe void OnP2PSessionRequest(IntPtr param)
        {
            try
            {
                if (param == IntPtr.Zero)
                {
                    return;
                }
                ulong remote = *(ulong*)param.ToPointer();
                AcceptSession(remote);
            }
            catch (Exception ex)
            {
                Plugin.Warn("Steam P2P session request callback failed: " + ex.Message);
            }
        }

        internal static void AcceptSession(ulong remote)
        {
            if (!initialized || networkingInterface == IntPtr.Zero || remote == 0)
            {
                return;
            }
            bool accepted = SteamNative.SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(networkingInterface, remote);
            Plugin.Info("Steam P2P session request from " + remote + " accepted=" + accepted);
        }

        public static void Pump()
        {
            if (!initialized || networkingInterface == IntPtr.Zero)
            {
                return;
            }
            SteamNative.SteamAPI_RunCallbacks();
            for (int guard = 0; guard < 256; guard++)
            {
                uint size;
                if (!SteamNative.SteamAPI_ISteamNetworking_IsP2PPacketAvailable(networkingInterface, out size, 0) || size == 0)
                {
                    break;
                }
                if (size > 16 * 1024 * 1024)
                {
                    break;
                }
                byte[] buffer = new byte[size];
                uint read;
                ulong remote;
                if (!SteamNative.SteamAPI_ISteamNetworking_ReadP2PPacket(
                        networkingInterface, buffer, size, out read, out remote, 0))
                {
                    break;
                }
                if (read == 0)
                {
                    continue;
                }
                SteamPeer peer = null;
                if (hostMode)
                {
                    if (!peers.TryGetValue(remote, out peer))
                    {
                        SteamNative.SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(networkingInterface, remote);
                        peer = new SteamPeer(remote);
                        peers[remote] = peer;
                        if (accepted != null)
                        {
                            try
                            {
                                accepted(peer);
                            }
                            catch (Exception ex)
                            {
                                Plugin.Error("Steam accept callback failed: " + ex);
                            }
                        }
                    }
                }
                else
                {
                    peers.TryGetValue(remote, out peer);
                    if (peer == null && voicePeers.Contains(remote))
                    {
                        SteamNative.SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(networkingInterface, remote);
                        peer = new SteamPeer(remote);
                        peers[remote] = peer;
                    }
                }
                if (peer != null)
                {
                    peer.Enqueue(buffer, (int)read);
                }
            }
            foreach (SteamPeer peer in peers.Values)
            {
                peer.Flush();
            }
        }

        public static void StopHost()
        {
            hostMode = false;
            accepted = null;
            voicePeers.Clear();
            foreach (SteamPeer peer in peers.Values)
            {
                peer.Close();
            }
            peers.Clear();
        }

        public static void Shutdown()
        {
            if (!initialized)
            {
                return;
            }
            hostMode = false;
            accepted = null;
            voicePeers.Clear();
            peers.Clear();
            try
            {
                SteamCallback.UnregisterAll();
                SteamNative.SteamAPI_Shutdown();
            }
            catch
            {
            }
            initialized = false;
            networkingInterface = IntPtr.Zero;
            userInterface = IntPtr.Zero;
            userInterface = IntPtr.Zero;
        }
    }
}
