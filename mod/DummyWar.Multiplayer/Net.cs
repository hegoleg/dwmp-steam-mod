using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace DummyWar.Multiplayer
{
    internal enum MsgType : byte
    {
        Hello = 1,
        Welcome = 2,
        Side = 3,
        StartBattle = 4,
        SceneReady = 5,
        Scenario = 6,
        FightStarted = 7,
        BackToSetup = 8,
        BattleReady = 9,
        UnitSpawn = 10,
        Snapshot = 11,
        VehicleSpawn = 12,
        ClientInput = 13,
        ClientPossess = 14,
        ClientRelease = 15,
        HostPossess = 16,
        HostRelease = 17,
        PossessDenied = 18,
        Shot = 19,
        Explosion = 20,
        Notice = 21,
        Ping = 22,
        Pong = 23,
        Disconnect = 24,
        Mode = 25,
        Ready = 26,
        ReadyState = 27,
        CaptureState = 28,
        CaptureWin = 29,
        MatchWin = 30,
        KillEvent = 31,
        Chat = 32,
        ClientUnit = 33,
        DroneInput = 34,
        BodyHit = 35,
        ClientPossessConfirmed = 36,
        RoomRules = 37,
        PlayerList = 38,
        Kick = 39,
        YourSide = 40,
        Voice = 41,
        Deploy = 42,
        DeployResult = 43,
        DeployPending = 44,
        RespawnConfig = 45,
        VoicePeers = 46,
        GiveUp = 47,
        Resync = 48,
        SnapshotChunk = 49
    }

    internal struct NetMessage
    {
        public MsgType Type;
        public byte[] Payload;
    }

    internal interface INetPeer
    {
        bool Alive { get; }
        string RemoteAddress { get; }
        bool Send(MsgType type, byte[] payload);
        bool Send(MsgType type, Action<System.IO.BinaryWriter> writer);
        bool TryDequeue(out NetMessage message);
        void Close();
    }

    internal sealed class NetPeer : INetPeer
    {
        private const int MaxMessage = 16 * 1024 * 1024;
        private const int MaxPending = 256;

        private readonly Socket socket;
        private readonly NetworkStream stream;
        private readonly object sendLock = new object();
        private readonly List<NetMessage> outbox = new List<NetMessage>();
        private readonly ConcurrentQueue<NetMessage> inbox = new ConcurrentQueue<NetMessage>();
        private int pendingReceives;
        private volatile bool alive = true;

        public string RemoteAddress { get; }

        public bool Alive => alive;
        public int SentMessages;
        public long SentBytes;
        public int ReceivedMessages;
        public long ReceivedBytes;

        public NetPeer(Socket socket)
        {
            this.socket = socket;
            try { socket.NoDelay = true; } catch { }
            stream = new NetworkStream(socket, true);
            try
            {
                RemoteAddress = socket.RemoteEndPoint != null ? socket.RemoteEndPoint.ToString() : "?";
            }
            catch
            {
                RemoteAddress = "?";
            }
            new Thread(ReceiveLoop) { IsBackground = true, Name = "DWMP receive" }.Start();
            new Thread(SendLoop) { IsBackground = true, Name = "DWMP send" }.Start();
        }

        public bool TryDequeue(out NetMessage message)
        {
            if (!inbox.TryDequeue(out message)) return false;
            Interlocked.Decrement(ref pendingReceives);
            return true;
        }

        public bool Send(MsgType type, byte[] payload)
        {
            if (payload != null && payload.Length > MaxMessage) return false;
            var message = new NetMessage { Type = type, Payload = payload };
            lock (sendLock)
            {
                if (!alive) return false;
                if (type == MsgType.Snapshot && outbox.Count > 0 && outbox[outbox.Count - 1].Type == type)
                {
                    outbox[outbox.Count - 1] = message;
                    return true;
                }
                if (outbox.Count < MaxPending)
                {
                    outbox.Add(message);
                    Monitor.Pulse(sendLock);
                    return true;
                }
            }
            Plugin.Warn("Send queue is full; closing the connection.");
            Close();
            return false;
        }

        private void SendLoop()
        {
            byte[] header = new byte[5];
            try
            {
                while (alive)
                {
                    NetMessage message;
                    lock (sendLock)
                    {
                        while (alive && outbox.Count == 0) Monitor.Wait(sendLock, 2000);
                        if (!alive) break;
                        message = outbox[0];
                        outbox.RemoveAt(0);
                    }
                    int length = message.Payload != null ? message.Payload.Length : 0;
                    header[0] = (byte)length;
                    header[1] = (byte)(length >> 8);
                    header[2] = (byte)(length >> 16);
                    header[3] = (byte)(length >> 24);
                    header[4] = (byte)message.Type;
                    stream.Write(header, 0, header.Length);
                    if (length > 0) stream.Write(message.Payload, 0, length);
                    SentMessages++;
                    SentBytes += length + 5;
                }
            }
            catch (Exception ex)
            {
                if (alive) Plugin.VerboseInfo("send failed: " + ex.Message);
            }
            finally
            {
                Close();
            }
        }

        public bool Send(MsgType type, Action<BinaryWriter> writePayload)
        {
            using (MemoryStream ms = new MemoryStream(1024))
            {
                using (BinaryWriter writer = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
                {
                    writePayload?.Invoke(writer);
                }
                return Send(type, ms.ToArray());
            }
        }

        private void ReceiveLoop()
        {
            byte[] header = new byte[5];
            try
            {
                while (alive)
                {
                    if (!ReadExact(header, 5))
                    {
                        break;
                    }
                    int length = header[0] | (header[1] << 8) | (header[2] << 16) | (header[3] << 24);
                    if (length < 0 || length > MaxMessage)
                    {
                        Plugin.Warn("Bad message length " + length);
                        break;
                    }
                    byte[] payload = length == 0 ? new byte[0] : new byte[length];
                    if (length > 0 && !ReadExact(payload, length))
                    {
                        break;
                    }
                    MsgType type = (MsgType)header[4];
                    if (Interlocked.Increment(ref pendingReceives) > MaxPending)
                    {
                        Plugin.Warn("Receive queue is full; closing the connection.");
                        break;
                    }
                    inbox.Enqueue(new NetMessage { Type = type, Payload = payload });
                    ReceivedMessages++;
                    ReceivedBytes += length + 5;
                }
            }
            catch (Exception ex)
            {
                if (alive) Plugin.VerboseInfo("receive failed: " + ex.Message);
            }
            finally
            {
                Close();
            }
        }

        private bool ReadExact(byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0)
                {
                    return false;
                }
                offset += read;
            }
            return true;
        }

        public void Close()
        {
            lock (sendLock)
            {
                if (!alive) return;
                alive = false;
                outbox.Clear();
                Monitor.PulseAll(sendLock);
            }
            try { stream.Close(); } catch { }
            try { socket.Close(); } catch { }
        }

        public static bool Resolve(string host, out IPAddress address)
        {
            address = null;
            IPAddress parsed;
            if (IPAddress.TryParse(host, out parsed))
            {
                address = parsed;
                return true;
            }
            return false;
        }

        public static NetPeer Connect(string host, int port, int timeoutMs, out string error)
        {
            error = null;
            Socket socket = null;
            try
            {
                host = host.Trim();
                int separator = host.IndexOf(':');
                if (separator >= 0 && separator == host.LastIndexOf(':'))
                {
                    if (!int.TryParse(host.Substring(separator + 1), out port) || port < 1 || port > 65535)
                    {
                        error = "Invalid port";
                        return null;
                    }
                    host = host.Substring(0, separator).Trim();
                }
                IPAddress address;
                if (!Resolve(host, out address))
                {
                    error = "could not resolve " + host;
                    return null;
                }
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                IAsyncResult ar = socket.BeginConnect(new IPEndPoint(address, port), null, null);
                if (!ar.AsyncWaitHandle.WaitOne(timeoutMs, false))
                {
                    throw new TimeoutException("Connection timed out");
                }
                socket.EndConnect(ar);
                return new NetPeer(socket);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                try { if (socket != null) socket.Close(); } catch { }
                return null;
            }
        }
    }

    internal sealed class NetServer
    {
        [DllImport("ws2_32.dll")]
        private static extern int listen(IntPtr socket, int backlog);

        private Socket listener;
        private Thread thread;
        private volatile bool running;

        public int Port { get; private set; }
        public Action<NetPeer> Accepted;
        public Action<string> Failed;

        public bool Start(int port)
        {
            Stop();
            try
            {
                listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    listener.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, 1);
                }
                catch
                {
                }
                listener.Bind(new IPEndPoint(IPAddress.Any, port));
                if (listen(listener.Handle, 16) != 0)
                {
                    throw new Exception("listen() failed");
                }
                Port = port;
                running = true;
                thread = new Thread(AcceptLoop);
                thread.IsBackground = true;
                thread.Name = "DWMP accept";
                thread.Start();
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Warn("listen failed: " + ex.Message);
                Failed?.Invoke(ex.Message);
                listener = null;
                running = false;
                return false;
            }
        }

        private void AcceptLoop()
        {
            while (running)
            {
                try
                {
                    Socket socket = listener.Accept();
                    if (!running)
                    {
                        try { socket.Close(); } catch { }
                        break;
                    }
                    NetPeer peer;
                    try
                    {
                        peer = new NetPeer(socket);
                    }
                    catch (Exception ex)
                    {
                        Plugin.Warn("peer init failed: " + ex.Message);
                        try { socket.Close(); } catch { }
                        continue;
                    }
                    Action<NetPeer> accepted = Accepted;
                    if (accepted != null)
                    {
                        accepted(peer);
                    }
                }
                catch (Exception ex)
                {
                    if (running)
                    {
                        Plugin.VerboseInfo("accept failed: " + ex.Message);
                    }
                    break;
                }
            }
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Close(); } catch { }
            listener = null;
            thread = null;
        }
    }
}
