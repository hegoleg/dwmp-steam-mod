using System;
using System.Collections.Generic;
using DummyWar.Multiplayer;

internal static class Program
{
    private static int checks;
    private static int failures;

    private static int Main()
    {
        RoundTrip(0);
        RoundTrip(1);
        RoundTrip(1000);
        RoundTrip(1001);
        RoundTrip(10 * 1024);
        OutOfOrderTest();
        MissingChunkTest();
        NewerSequenceDropsOlderTest();
        InvalidChunkTest();
        SequenceWrapTest();

        Console.WriteLine("SnapshotChunker tests: " + (checks - failures) + "/" + checks + " checks passed.");
        return failures == 0 ? 0 : 1;
    }

    private static void RoundTrip(int size)
    {
        byte[] payload = MakePayload(size);
        List<byte[]> chunks = SnapshotChunker.Split(payload, 7);
        int expectedChunks = SnapshotChunker.CountChunks(size);
        Check(chunks.Count == expectedChunks, size + "-byte payload chunk count is " + expectedChunks);
        Check(chunks.Count <= SnapshotChunker.MaxChunks, size + "-byte payload stays under chunk cap");
        Check(chunks.Count == 0 || chunks[0].Length <= SnapshotChunker.ChunkHeaderSize + SnapshotChunker.ChunkDataSize,
            size + "-byte payload chunks are at most " + SnapshotChunker.ChunkDataSize + " data bytes");

        SnapshotReassembler reassembler = new SnapshotReassembler();
        byte[] completed = null;
        for (int i = 0; i < chunks.Count; i++)
        {
            Check(SnapshotChunker.ReadUInt32(chunks[i], 0) == 7, "chunk sequence");
            Check(SnapshotChunker.ReadUInt16(chunks[i], 4) == i, "chunk index " + i);
            Check(SnapshotChunker.ReadUInt16(chunks[i], 6) == chunks.Count, "chunk total");
            byte[] snapshot;
            if (reassembler.TryAdd(chunks[i], 1000 + i, out snapshot))
            {
                completed = snapshot;
            }
        }

        Check(completed != null, size + "-byte payload reassembles");
        Check(Equal(completed, payload), size + "-byte payload is byte-for-byte identical");
        Check(reassembler.PendingCount == 0, size + "-byte payload leaves no pending assembly");
    }

    private static void OutOfOrderTest()
    {
        byte[] payload = MakePayload(10 * 1024);
        List<byte[]> chunks = SnapshotChunker.Split(payload, 8);
        SnapshotReassembler reassembler = new SnapshotReassembler();
        byte[] completed = null;
        for (int i = chunks.Count - 1; i >= 0; i--)
        {
            byte[] snapshot;
            if (reassembler.TryAdd(chunks[i], 2000 + (chunks.Count - i), out snapshot))
            {
                completed = snapshot;
            }
        }
        Check(completed != null, "out-of-order chunks reassemble");
        Check(Equal(completed, payload), "out-of-order payload is byte-for-byte identical");
        Check(reassembler.PendingCount == 0, "out-of-order completion removes the assembly");
    }

    private static void MissingChunkTest()
    {
        byte[] payload = MakePayload(1001);
        List<byte[]> chunks = SnapshotChunker.Split(payload, 11);
        Check(chunks.Count == 2, "1001-byte payload uses two chunks");

        SnapshotReassembler reassembler = new SnapshotReassembler();
        byte[] snapshot;
        Check(!reassembler.TryAdd(chunks[0], 100, out snapshot), "a missing chunk does not complete the snapshot");
        Check(snapshot == null, "no Snapshot is produced with one chunk missing");
        Check(reassembler.PendingCount == 1, "one chunk is pending");

        int staleAt = 100 + SnapshotChunker.AssemblyTimeoutMs;
        Check(!reassembler.TryAdd(chunks[1], staleAt, out snapshot), "expired assembly does not complete on a late chunk");
        Check(snapshot == null, "no Snapshot is produced after the first chunk expires");
        Check(reassembler.PendingCount == 1, "the late chunk started a fresh assembly");

        Check(reassembler.TryAdd(chunks[0], staleAt + 1, out snapshot), "a fresh assembly completes once all chunks arrive");
        Check(Equal(snapshot, payload), "fresh assembly payload is byte-for-byte identical");
        Check(reassembler.PendingCount == 0, "completion removes the assembly");
    }

    private static void NewerSequenceDropsOlderTest()
    {
        byte[] oldPayload = MakePayload(10 * 1024);
        List<byte[]> oldChunks = SnapshotChunker.Split(oldPayload, 20);
        SnapshotReassembler reassembler = new SnapshotReassembler();
        byte[] snapshot;
        Check(!reassembler.TryAdd(oldChunks[0], 0, out snapshot), "old sequence first chunk is pending");
        Check(!reassembler.TryAdd(oldChunks[1], 1, out snapshot), "old sequence second chunk is pending");
        Check(reassembler.HasPending(20), "old incomplete assembly exists");

        byte[] newPayload = MakePayload(2000);
        List<byte[]> newChunks = SnapshotChunker.Split(newPayload, 25);
        Check(!reassembler.TryAdd(newChunks[0], 2, out snapshot), "newer sequence first chunk is pending");
        Check(!reassembler.HasPending(20), "a sequence five generations newer drops the old incomplete assembly");
        Check(reassembler.HasPending(25), "the newer assembly remains");
        Check(reassembler.PendingCount == 1, "only the newer assembly remains");

        Check(!reassembler.TryAdd(oldChunks[2], 3, out snapshot), "a delayed old chunk is ignored");
        Check(!reassembler.HasPending(20), "the delayed old chunk does not resurrect the dropped assembly");

        Check(reassembler.TryAdd(newChunks[1], 4, out snapshot), "newer sequence completes");
        Check(Equal(snapshot, newPayload), "newer sequence payload is byte-for-byte identical");
        Check(reassembler.PendingCount == 0, "newer sequence completion removes its assembly");
    }

    private static void InvalidChunkTest()
    {
        SnapshotReassembler reassembler = new SnapshotReassembler();
        byte[] snapshot;

        byte[] badTotal = new byte[SnapshotChunker.ChunkHeaderSize + 1];
        SnapshotChunker.WriteUInt32(badTotal, 0, 30);
        SnapshotChunker.WriteUInt16(badTotal, 4, 0);
        SnapshotChunker.WriteUInt16(badTotal, 6, 0);
        Check(!reassembler.TryAdd(badTotal, 0, out snapshot), "total=0 is rejected");
        Check(!reassembler.HasPending(30), "invalid total drops the assembly");

        byte[] badIndex = new byte[SnapshotChunker.ChunkHeaderSize + 1];
        SnapshotChunker.WriteUInt32(badIndex, 0, 31);
        SnapshotChunker.WriteUInt16(badIndex, 4, 2);
        SnapshotChunker.WriteUInt16(badIndex, 6, 2);
        Check(!reassembler.TryAdd(badIndex, 0, out snapshot), "index >= total is rejected");
        Check(!reassembler.HasPending(31), "invalid index drops the assembly");

        byte[] tooMuchData = new byte[SnapshotChunker.ChunkHeaderSize + SnapshotChunker.MaxChunkData + 1];
        SnapshotChunker.WriteUInt32(tooMuchData, 0, 32);
        SnapshotChunker.WriteUInt16(tooMuchData, 4, 0);
        SnapshotChunker.WriteUInt16(tooMuchData, 6, 1);
        Check(!reassembler.TryAdd(tooMuchData, 0, out snapshot), "oversized chunk data is rejected");
        Check(!reassembler.HasPending(32), "oversized chunk data drops the assembly");
    }

    private static void SequenceWrapTest()
    {
        SnapshotReassembler reassembler = new SnapshotReassembler();
        byte[] beforeWrap = MakePayload(1001);
        byte[] afterWrap = MakePayload(1001);
        List<byte[]> beforeChunks = SnapshotChunker.Split(beforeWrap, uint.MaxValue);
        List<byte[]> afterChunks = SnapshotChunker.Split(afterWrap, 0);
        byte[] snapshot;
        Check(reassembler.TryAdd(beforeChunks[0], 0, out snapshot) == false, "wrapping sequence first chunk is pending");
        Check(reassembler.TryAdd(beforeChunks[1], 1, out snapshot), "wrapping sequence completes");
        Check(Equal(snapshot, beforeWrap), "wrapping sequence payload matches");
        Check(reassembler.TryAdd(afterChunks[0], 2, out snapshot) == false, "sequence 0 after uint.MaxValue is newer");
        Check(reassembler.TryAdd(afterChunks[1], 3, out snapshot), "sequence 0 completes after wrap");
        Check(Equal(snapshot, afterWrap), "sequence 0 payload matches");
        Check(reassembler.TryAdd(beforeChunks[0], 4, out snapshot) == false, "pre-wrap chunk is stale after wrap");
    }

    private static byte[] MakePayload(int size)
    {
        byte[] payload = new byte[size];
        for (int i = 0; i < size; i++)
        {
            payload[i] = (byte)((i * 37 + 11) & 0xFF);
        }
        return payload;
    }

    private static bool Equal(byte[] left, byte[] right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }
        if (left == null || right == null || left.Length != right.Length)
        {
            return false;
        }
        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
            {
                return false;
            }
        }
        return true;
    }

    private static void Check(bool condition, string what)
    {
        checks++;
        if (!condition)
        {
            failures++;
            Console.WriteLine("FAIL: " + what);
        }
    }
}
