using System;
using System.Collections.Generic;

namespace DummyWar.Multiplayer
{
    /// <summary>
    /// Splits snapshots into Steam P2P sized chunks and reassembles them.
    /// This file deliberately has no Steam, Unity or game dependencies so the
    /// splitting and reassembly rules can be tested outside the game.
    ///
    /// Chunk payload:
    ///   int    sequence
    ///   ushort index      (0-based)
    ///   ushort total
    ///   byte[] data       (at most <see cref="MaxChunkData"/> bytes)
    /// The normal frame header (length + message type) is added by SteamPeer.
    /// </summary>
    internal static class SnapshotChunker
    {
        public const int ChunkDataSize = 1000;
        public const int ChunkHeaderSize = 8;
        public const int MaxChunkData = 1200;
        public const int MaxChunks = 256;
        public const int MaxSnapshotBytes = 512 * 1024;
        public const int AssemblyTimeoutMs = 2000;
        public const int MaxNewerSequences = 4;
        public const int MaxPendingAssemblies = 8;
        public const int MaxPendingBytes = 2 * 1024 * 1024;

        public static int CountChunks(int payloadLength)
        {
            if (payloadLength < 0)
            {
                return 0;
            }
            return payloadLength == 0 ? 1 : 1 + (payloadLength - 1) / ChunkDataSize;
        }

        public static List<byte[]> Split(byte[] payload, uint sequence)
        {
            int length = payload != null ? payload.Length : 0;
            int total = CountChunks(length);
            if (total > MaxChunks)
            {
                throw new ArgumentException("Snapshot payload is too large to chunk.", "payload");
            }
            List<byte[]> chunks = new List<byte[]>(total);
            for (int index = 0; index < total; index++)
            {
                int offset = index * ChunkDataSize;
                int count = length - offset;
                if (count > ChunkDataSize)
                {
                    count = ChunkDataSize;
                }
                if (count < 0)
                {
                    count = 0;
                }
                chunks.Add(BuildChunk(sequence, (ushort)index, (ushort)total, payload, offset, count));
            }
            return chunks;
        }

        public static byte[] BuildChunk(uint sequence, ushort index, ushort total,
            byte[] payload, int offset, int count)
        {
            byte[] chunk = new byte[ChunkHeaderSize + count];
            WriteUInt32(chunk, 0, sequence);
            WriteUInt16(chunk, 4, index);
            WriteUInt16(chunk, 6, total);
            if (count > 0)
            {
                Buffer.BlockCopy(payload, offset, chunk, ChunkHeaderSize, count);
            }
            return chunk;
        }

        public static void WriteUInt16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        public static void WriteUInt32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        public static ushort ReadUInt16(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        public static uint ReadUInt32(byte[] buffer, int offset)
        {
            return (uint)(buffer[offset]
                | (buffer[offset + 1] << 8)
                | (buffer[offset + 2] << 16)
                | (buffer[offset + 3] << 24));
        }

        /// <summary>
        /// Sequences are compared as a wrapping 32-bit ring. The difference
        /// stays correct as long as fewer than 2^31 snapshots are outstanding.
        /// </summary>
        public static bool IsNewer(uint candidate, uint reference)
        {
            return unchecked((int)(candidate - reference)) > 0;
        }
    }

    /// <summary>
    /// Per-peer receive state for chunked snapshots. Runs on the network pump
    /// thread only (SteamTransport.Pump), so it does not need locks.
    /// </summary>
    internal sealed class SnapshotReassembler
    {
        private sealed class Assembly
        {
            public uint Sequence;
            public int Total;
            public byte[][] Chunks;
            public int Received;
            public int ReceivedBytes;
            public int FirstSeenMs;
        }

        private readonly Dictionary<uint, Assembly> assemblies = new Dictionary<uint, Assembly>();
        private readonly List<uint> scratch = new List<uint>();
        private bool hasCompleted;
        private uint lastCompleted;
        private bool hasNewest;
        private uint newest;
        private int pendingBytes;

        public int PendingCount => assemblies.Count;
        public int PendingBytes => pendingBytes;

        public bool HasPending(uint sequence)
        {
            return assemblies.ContainsKey(sequence);
        }

        public void Clear()
        {
            assemblies.Clear();
            scratch.Clear();
            hasCompleted = false;
            lastCompleted = 0;
            hasNewest = false;
            newest = 0;
            pendingBytes = 0;
        }

        public bool TryAdd(byte[] chunk, int nowMs, out byte[] snapshot)
        {
            int length = chunk != null ? chunk.Length : 0;
            return TryAdd(chunk, 0, length, nowMs, out snapshot);
        }

        public bool TryAdd(byte[] buffer, int offset, int length, int nowMs, out byte[] snapshot)
        {
            snapshot = null;
            if (buffer == null || offset < 0 || length < 0 || offset > buffer.Length - length)
            {
                return false;
            }

            Expire(nowMs);

            if (length < SnapshotChunker.ChunkHeaderSize)
            {
                return false;
            }
            uint sequence = SnapshotChunker.ReadUInt32(buffer, offset);
            int index = SnapshotChunker.ReadUInt16(buffer, offset + 4);
            int total = SnapshotChunker.ReadUInt16(buffer, offset + 6);
            int dataOffset = offset + SnapshotChunker.ChunkHeaderSize;
            int dataLength = length - SnapshotChunker.ChunkHeaderSize;

            if (total < 1 || total > SnapshotChunker.MaxChunks ||
                index < 0 || index >= total ||
                dataLength > SnapshotChunker.MaxChunkData)
            {
                Drop(sequence);
                return false;
            }

            // A snapshot that was already completed is final. Also ignore
            // sequences more than a few snapshots behind the newest one we
            // have seen, otherwise delayed chunks could rebuild stale state.
            if (hasCompleted && !SnapshotChunker.IsNewer(sequence, lastCompleted))
            {
                Drop(sequence);
                return false;
            }
            if (hasNewest && !SnapshotChunker.IsNewer(sequence, newest) &&
                unchecked((uint)(newest - sequence)) > SnapshotChunker.MaxNewerSequences)
            {
                Drop(sequence);
                return false;
            }
            if (!hasNewest || SnapshotChunker.IsNewer(sequence, newest))
            {
                newest = sequence;
                hasNewest = true;
            }

            Assembly assembly;
            if (!assemblies.TryGetValue(sequence, out assembly))
            {
                if (assemblies.Count >= SnapshotChunker.MaxPendingAssemblies)
                {
                    DropOldest(sequence);
                }
                assembly = new Assembly
                {
                    Sequence = sequence,
                    Total = total,
                    Chunks = new byte[total][],
                    FirstSeenMs = nowMs
                };
                assemblies.Add(sequence, assembly);
            }
            else if (assembly.Total != total)
            {
                Drop(sequence);
                return false;
            }

            if (assembly.Chunks[index] != null)
            {
                return false;
            }
            if (assembly.ReceivedBytes + dataLength > SnapshotChunker.MaxSnapshotBytes)
            {
                Drop(sequence);
                return false;
            }

            byte[] part = new byte[dataLength];
            if (dataLength > 0)
            {
                Buffer.BlockCopy(buffer, dataOffset, part, 0, dataLength);
            }
            assembly.Chunks[index] = part;
            assembly.Received++;
            assembly.ReceivedBytes += dataLength;
            pendingBytes += dataLength;

            // Keep at most four newer sequence numbers of history.
            DropOlderThan(sequence);

            while (pendingBytes > SnapshotChunker.MaxPendingBytes)
            {
                if (!DropOldestExcept(sequence))
                {
                    break;
                }
            }

            // A pending-bytes eviction must never complete an assembly that
            // has already been removed from the dictionary.
            Assembly current;
            if (!assemblies.TryGetValue(sequence, out current) || !ReferenceEquals(current, assembly))
            {
                return false;
            }

            if (assembly.Received != assembly.Total)
            {
                return false;
            }

            byte[] full = new byte[assembly.ReceivedBytes];
            int write = 0;
            for (int i = 0; i < assembly.Total; i++)
            {
                byte[] piece = assembly.Chunks[i];
                if (piece == null)
                {
                    Drop(sequence);
                    return false;
                }
                Buffer.BlockCopy(piece, 0, full, write, piece.Length);
                write += piece.Length;
            }

            Remove(assembly);
            hasCompleted = true;
            lastCompleted = sequence;
            DropNotNewerThan(sequence);
            snapshot = full;
            return true;
        }

        public void Expire(int nowMs)
        {
            if (assemblies.Count == 0)
            {
                return;
            }
            scratch.Clear();
            foreach (KeyValuePair<uint, Assembly> pair in assemblies)
            {
                if (unchecked((uint)(nowMs - pair.Value.FirstSeenMs)) >= SnapshotChunker.AssemblyTimeoutMs)
                {
                    scratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                Drop(scratch[i]);
            }
        }

        private void DropOlderThan(uint sequence)
        {
            if (assemblies.Count == 0)
            {
                return;
            }
            scratch.Clear();
            foreach (KeyValuePair<uint, Assembly> pair in assemblies)
            {
                if (SnapshotChunker.IsNewer(sequence, pair.Key) &&
                    unchecked((uint)(sequence - pair.Key)) > SnapshotChunker.MaxNewerSequences)
                {
                    scratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                Drop(scratch[i]);
            }
        }

        private void DropNotNewerThan(uint sequence)
        {
            if (assemblies.Count == 0)
            {
                return;
            }
            scratch.Clear();
            foreach (KeyValuePair<uint, Assembly> pair in assemblies)
            {
                if (!SnapshotChunker.IsNewer(pair.Key, sequence))
                {
                    scratch.Add(pair.Key);
                }
            }
            for (int i = 0; i < scratch.Count; i++)
            {
                Drop(scratch[i]);
            }
        }

        private void DropOldest(uint reference)
        {
            Assembly oldest = null;
            int oldestAge = int.MinValue;
            foreach (Assembly candidate in assemblies.Values)
            {
                int age = unchecked((int)(reference - candidate.Sequence));
                if (oldest == null || age > oldestAge)
                {
                    oldest = candidate;
                    oldestAge = age;
                }
            }
            if (oldest != null)
            {
                Drop(oldest.Sequence);
            }
        }

        private bool DropOldestExcept(uint sequence)
        {
            Assembly oldest = null;
            int oldestAge = int.MinValue;
            foreach (Assembly candidate in assemblies.Values)
            {
                if (candidate.Sequence == sequence)
                {
                    continue;
                }
                int age = unchecked((int)(sequence - candidate.Sequence));
                if (oldest == null || age > oldestAge)
                {
                    oldest = candidate;
                    oldestAge = age;
                }
            }
            if (oldest == null)
            {
                return false;
            }
            Drop(oldest.Sequence);
            return true;
        }

        private void Drop(uint sequence)
        {
            Assembly assembly;
            if (assemblies.TryGetValue(sequence, out assembly))
            {
                Remove(assembly);
            }
        }

        private void Remove(Assembly assembly)
        {
            if (assembly == null)
            {
                return;
            }
            Assembly existing;
            if (assemblies.TryGetValue(assembly.Sequence, out existing) &&
                ReferenceEquals(existing, assembly))
            {
                assemblies.Remove(assembly.Sequence);
                pendingBytes -= assembly.ReceivedBytes;
                if (pendingBytes < 0)
                {
                    pendingBytes = 0;
                }
            }
        }
    }
}
