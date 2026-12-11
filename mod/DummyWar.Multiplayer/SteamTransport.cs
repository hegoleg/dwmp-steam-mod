using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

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
        private readonly ConcurrentQueue<byte[]> outbox = new ConcurrentQueue<byte[]>();
        private volatile bool alive = true;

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
            }            int length = payload != null ? payload.Length : 0;
            if (length < 0 || length > 16 * 1024 * 1024)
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
            outbox.Enqueue(frame);
            return true;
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
            byte[] payload = new byte[payloadLength];
            if (payloadLength > 0)
            {
                Buffer.BlockCopy(data, 5, payload, 0, payloadLength);
            }
            inbox.Enqueue(new NetMessage { Type = (MsgType)data[4], Payload = payload });
        }

        internal void Flush()
        {
            if (!alive)
            {
                return;
            }
            for (int i = 0; i < 64; i++)
            {
                byte[] frame;
                if (!outbox.TryDequeue(out frame))
                {
                    return;
                }
                if (!SteamTransport.Send(remoteId, frame))
                {
                    outbox.Enqueue(frame);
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
            alive = false;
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

        private const int P2PSessionRequestCallbackId = 1202;

        private static IntPtr callbackObject;
        private static IntPtr callbackVtable;
        private static RunCallbackDelegate callbackRun;
        private static RunResultCallbackDelegate callbackRunResult;
        private static GetCallbackSizeDelegate callbackGetSize;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RunCallbackDelegate(IntPtr self, IntPtr param);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RunResultCallbackDelegate(
            IntPtr self, IntPtr param, [MarshalAs(UnmanagedType.I1)] bool ioFailure, ulong call);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int GetCallbackSizeDelegate(IntPtr self);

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
                RegisterP2PCallback();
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
            }
        }

        internal static bool Send(ulong remote, byte[] frame)
        {
            if (!initialized || networkingInterface == IntPtr.Zero || frame == null)
            {
                return false;
            }
            return SteamNative.SteamAPI_ISteamNetworking_SendP2PPacket(
                networkingInterface, remote, frame, (uint)frame.Length, 2, 0);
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

        private static unsafe void RegisterP2PCallback()
        {
            if (callbackObject != IntPtr.Zero)
            {
                return;
            }
            callbackRun = OnP2PSessionRequest;
            callbackRunResult = OnP2PResult;
            callbackGetSize = OnGetCallbackSize;

            IntPtr runPtr = Marshal.GetFunctionPointerForDelegate(callbackRun);
            IntPtr resultPtr = Marshal.GetFunctionPointerForDelegate(callbackRunResult);
            IntPtr sizePtr = Marshal.GetFunctionPointerForDelegate(callbackGetSize);

            callbackVtable = Marshal.AllocHGlobal(IntPtr.Size * 3);
            byte* vtable = (byte*)callbackVtable.ToPointer();
            *(IntPtr*)vtable = runPtr;
            *(IntPtr*)(vtable + IntPtr.Size) = resultPtr;
            *(IntPtr*)(vtable + IntPtr.Size * 2) = sizePtr;

            // CCallbackBase on x64: vtable pointer at 0, uint8 flags at 8,
            // int callback id at 12. No per-instance object is needed: the
            // virtual methods are static delegates.
            callbackObject = Marshal.AllocHGlobal(IntPtr.Size + 8);
            byte* obj = (byte*)callbackObject.ToPointer();
            *(IntPtr*)obj = callbackVtable;
            obj[IntPtr.Size] = 0;
            *(int*)(obj + IntPtr.Size + 4) = P2PSessionRequestCallbackId;

            SteamNative.SteamAPI_RegisterCallback(callbackObject, P2PSessionRequestCallbackId);
            Plugin.Info("Steam P2P session-request callback registered.");
        }

        private static unsafe void OnP2PSessionRequest(IntPtr self, IntPtr param)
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

        private static void OnP2PResult(IntPtr self, IntPtr param, bool ioFailure, ulong call)
        {
        }

        private static int OnGetCallbackSize(IntPtr self)
        {
            return sizeof(ulong);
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
            peers.Clear();
            try
            {
                if (callbackObject != IntPtr.Zero)
                {
                    SteamNative.SteamAPI_UnregisterCallback(callbackObject);
                    callbackObject = IntPtr.Zero;
                }
                SteamNative.SteamAPI_Shutdown();
            }
            catch
            {
            }
            initialized = false;
            networkingInterface = IntPtr.Zero;
            userInterface = IntPtr.Zero;
        }
    }
}
