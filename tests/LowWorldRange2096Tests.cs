using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

public static class LowWorldRange2096Tests
{
    private const BindingFlags StaticMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private delegate bool Shape(byte[] data, int offset, int length, byte opcode, out bool valid);
    private const int Offset = 19;

    private static byte[] Packet(int opcode, int length, int revisionIndex, byte revision, params int[] indexValue)
    {
        byte[] packet = new byte[length];
        packet[0] = 0x45; packet[1] = 0x54; packet[2] = 0x47; packet[3] = 0x4D;
        packet[4] = (byte)opcode;
        if (revisionIndex >= 0) packet[revisionIndex] = revision;
        for (int index = 0; index < indexValue.Length; index += 2)
            packet[indexValue[index]] = (byte)indexValue[index + 1];
        return packet;
    }

    private static byte[][] Samples(byte revision, int settlementSize)
    {
        return new[] {
            Packet(0x15, 16, 5, revision, 8, 1),
            Packet(0x1B, 36, 7, revision, 6, 1),
            Packet(0x1D, 63, 7, revision, 6, 1, 59, 1),
            Packet(0x1E, 14, 7, revision, 6, 3, 8, 1, 12, 78),
            Packet(0x1F, 26, 7, revision, 6, 1, 10, 255, 11, 255, 20, 1, 25, 'a'),
            Packet(0x20, 32, -1, revision),
            Packet(0x20, 36, -1, revision, 6, 0x3C),
            Packet(0x20, 32, -1, revision, 6, 0x38),
            Packet(0x20, 32, -1, revision, 6, 0x34),
            Packet(0x20, 52, -1, revision, 6, 0x30, 32, 8),
            Packet(0x20, 52, -1, revision, 6, 4, 32, 1),
            Packet(0x20, 72, -1, revision, 6, 0x2C, 32, 3, 52, 9),
            Packet(0x20, 48, -1, revision, 6, 0x28),
            Packet(0x20, 36, -1, revision, 6, 0x80),
            Packet(0x23, 32, 7, revision, 8, 1),
            Packet(0x24, 194, 6, revision, 7, 1, 8, 1, 12, 1, 20, 1, 24, 1, 28, 1, 33, 1, 192, 'a', 193, 'b'),
            Packet(0x25, 44, 5, revision, 8, 1, 12, 1, 16, 1, 20, 1, 24, 1),
            Packet(0x26, 20, 6, revision),
            Packet(0x26, 92, 6, revision, 7, 1, 16, 1, 20, 34),
            Packet(0x27, 14, 6, revision, 12, 1, 13, 'a'),
            Packet(0x28, 20, 6, revision, 16, 1),
            Packet(0x28, 96, 6, revision, 7, 1, 16, 1, 20, 190, 92, 255, 93, 255),
            Packet(0x29, 20, 6, revision, 16, 1),
            Packet(0x2A, 20, 6, revision),
            Packet(0x2A, 248, 6, revision, 7, 1, 16, 1, 20, 182, 21, 1, 96, 36, 172, 37),
            Packet(0x2B, 20, 6, revision),
            Packet(0x2B, 104, 6, revision, 7, 1, 18, 1),
            Packet(0x2D, 20, 6, revision, 16, 82, 17, 1),
            Packet(0x2D, 49, 6, revision, 7, 1, 12, 1, 16, 82, 17, 1, 44, 3, 46, 'a', 47, 'b', 48, 'c'),
            Packet(0x2E, 68, 6, revision, 8, 1),
            Packet(0x2F, 16, 6, revision, 8, 1),
            Packet(0x2F, 28, 6, revision, 7, 1, 8, 1, 20, 1, 24, 1),
            Packet(0x36, 48, 7, revision, 6, 1, 8, 1, 16, 1, 20, 1),
            Packet(0x36, 80, 7, revision, 8, 1, 17, 1),
            Packet(0x37, 13, 7, revision, 6, 1, 8, 1),
            Packet(0x37, 20, 7, revision, 8, 1),
            Packet(0x3B, 104, 7, revision, 5, 1, 8, 56, 9, 3, 11, 3, 12, 1, 40, 'a', 41, ':', 42, 'b'),
            Packet(0x3C, 48, 7, revision, 6, 1, 8, 1, 12, 1),
            Packet(0x3D, 44, 7, revision, 8, 1),
            Packet(0x3E, 16, 6, revision, 7, 2, 12, 1),
            Packet(0x3E, 53, 6, revision, 7, 1, 14, 3, 16, 1, 34, 128, 35, 63, 38, 128, 39, 63,
                42, 128, 43, 63, 50, 'a', 51, ':', 52, 'b'),
            Packet(0x3E, 57, 6, revision, 7, 3, 12, 1, 18, 3, 20, 1, 38, 128, 39, 63, 42, 128, 43, 63,
                46, 128, 47, 63, 54, 'a', 55, ':', 56, 'b'),
            Packet(0x3F, 35, 7, revision, 5, 1, 8, 1, 28, 3, 32, 'a', 33, ':', 34, 'b'),
            Packet(0x48, 60, 5, revision, 10, 1, 28, 1, 38, 11),
            Packet(0x49, 14, 5, revision, 6, 1, 12, 1),
            Packet(0x4D, 36, 5, revision, 6, 1),
            Packet(0x4F, 14, 5, revision, 6, 1),
            Packet(0x54, settlementSize, 13, revision, 6, 4),
            Packet(0x65, 20, 7, revision, 8, 1),
            Packet(0x65, 85, 7, revision, 8, 1, 12, 1),
            Packet(0x66, 86, 7, revision, 6, 1, 8, 1, 16, 1),
            Packet(0x67, 24, 7, revision, 6, 1, 8, 1),
            Packet(0x68, 188, 6, revision, 8, 1, 12, 1, 20, 160, 26, 1),
            Packet(0x69, 188, 6, revision, 8, 1, 12, 1, 20, 160, 26, 1),
            Packet(0x6A, 18, 7, revision, 5, 1, 8, 1),
            Packet(0x6A, 40, 7, revision, 5, 2, 8, 1),
            Packet(0x6B, 169, 7, revision, 8, 1),
            Packet(0x6C, 81, -1, revision),
            Packet(0x6D, 20, 7, revision, 8, 1),
            Packet(0x6E, 88, 7, revision, 8, 1, 12, 1, 20, 1),
            Packet(0x6F, 56, 7, revision, 5, 2, 6, 1, 8, 1, 12, 1, 16, 1),
        };
    }

    private static byte[] Pad(byte[] packet, Random random)
    {
        byte[] backing = new byte[Offset + packet.Length * 2 + 3];
        random.NextBytes(backing);
        Buffer.BlockCopy(packet, 0, backing, Offset, packet.Length);
        Buffer.BlockCopy(packet, 0, backing, Offset + packet.Length, packet.Length);
        return backing;
    }

    private static bool Compare(Func<byte[], bool> baseline, Func<byte[], bool> candidateExact, Shape range,
        byte[] backing, int start, int length, int field)
    {
        byte[] exact = new byte[length];
        Buffer.BlockCopy(backing, start, exact, 0, length);
        bool expected = baseline(exact), valid;
        if (!range(backing, start, length, exact[4], out valid) || expected != valid || candidateExact(exact) != expected)
            throw new InvalidOperationException(string.Format("0x{0:X2} start={1} length={2} changed={3}: old={4}, range={5}",
                exact[4], start, length, field, expected, valid));
        return expected;
    }

    public static void Run(Assembly candidate, Assembly baseline)
    {
        Type plugin = candidate.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type before = baseline.GetType(plugin.FullName, true);
        var world = (Func<byte, bool>)before.GetMethod("IsWorldPayload", StaticMembers).CreateDelegate(typeof(Func<byte, bool>));
        var previousRange = (Shape)before.GetMethod("TryValidatePacketShape", StaticMembers).CreateDelegate(typeof(Shape));
        var range = (Shape)plugin.GetMethod("TryValidateLowWorldRange", StaticMembers).CreateDelegate(typeof(Shape));
        var oldExact = (Func<byte[], bool>)before.GetMethod("IsCompletePacket", StaticMembers, null, new[] { typeof(byte[]) }, null)
            .CreateDelegate(typeof(Func<byte[], bool>));
        var newExact = (Func<byte[], bool>)plugin.GetMethod("IsCompletePacket", StaticMembers, null, new[] { typeof(byte[]) }, null)
            .CreateDelegate(typeof(Func<byte[], bool>));
        byte revision = (byte)before.GetField("ProtocolRevision", StaticMembers).GetRawConstantValue();
        int settlement = (int)before.GetField("SettlementHeaderSize", StaticMembers).GetRawConstantValue()
            + 4 * (int)before.GetField("SettlementRecordSize", StaticMembers).GetRawConstantValue();
        byte[][] seeds = Samples(revision, settlement);
        var witnesses = new HashSet<byte>();
        foreach (byte[] seed in seeds) witnesses.Add(seed[4]);
        for (int opcode = 0; opcode <= byte.MaxValue; opcode++)
        {
            byte[] probe = Packet(opcode, 8, -1, revision);
            bool expected = opcode <= 0x6F && world((byte)opcode) && !previousRange(probe, 0, probe.Length, (byte)opcode, out _);
            if (range(probe, 0, probe.Length, (byte)opcode, out _) != expected || witnesses.Contains((byte)opcode) != expected)
                throw new InvalidOperationException("Low allowlist coverage mismatch 0x" + opcode.ToString("X2"));
        }

        var random = new Random(2096);
        int comparisons = 0, accepted = 0;
        foreach (byte[] sample in seeds)
        {
            byte[] backing = Pad(sample, random);
            if (!Compare(oldExact, newExact, range, backing, Offset, sample.Length, -1))
                throw new InvalidOperationException("Baseline rejected positive witness 0x" + sample[4].ToString("X2") + " length=" + sample.Length);
            comparisons++; accepted++;
            for (int length = 8; length <= sample.Length + 2; length++)
            {
                if (Compare(oldExact, newExact, range, backing, Offset, length, -1)) accepted++;
                comparisons++;
            }
            for (int field = 5; field < sample.Length; field++)
            {
                foreach (byte value in new byte[] { 0, 1, 0x7F, 0x80, 0xFF })
                {
                    backing[Offset + field] = value;
                    if (Compare(oldExact, newExact, range, backing, Offset, sample.Length, field)) accepted++;
                    comparisons++;
                }
                backing[Offset + field] = sample[field];
            }
            for (int attempt = 0; attempt < 64; attempt++)
            {
                int field = random.Next(5, sample.Length);
                backing[Offset + field] = (byte)random.Next(256);
                if (Compare(oldExact, newExact, range, backing, Offset, sample.Length, field)) accepted++;
                comparisons++;
            }
        }
        Console.WriteLine("LOW-WORLD parity={0} accepted={1} rejected={2} opcodes={3} positiveLayouts={4}",
            comparisons, accepted, comparisons - accepted, witnesses.Count, seeds.Length);

        byte[][] carriers = Array.ConvertAll(seeds, packet => Pad(packet, random));
        const int iterations = 210000;
        for (int index = 0; index < 20000; index++)
        {
            int sample = index % seeds.Length;
            range(carriers[sample], Offset, seeds[sample].Length, seeds[sample][4], out _);
        }
        Stopwatch watch = Stopwatch.StartNew();
        int passed = 0;
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < iterations; index++)
        {
            int sample = index % seeds.Length;
            if (range(carriers[sample], Offset, seeds[sample].Length, seeds[sample][4], out bool valid) && valid) passed++;
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        double rangeMs = watch.Elapsed.TotalMilliseconds;
        if (passed != iterations || bytes != 0) throw new InvalidOperationException("Low range allocation or acceptance regression");
        watch.Restart();
        int legacyPassed = 0;
        start = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < iterations; index++)
        {
            int sample = index % seeds.Length;
            byte[] exact = new byte[seeds[sample].Length];
            Buffer.BlockCopy(carriers[sample], Offset, exact, 0, exact.Length);
            if (oldExact(exact)) legacyPassed++;
        }
        long legacyBytes = GC.GetAllocatedBytesForCurrentThread() - start;
        if (legacyPassed != passed) throw new InvalidOperationException("Legacy control did not accept the same workload");
        Console.WriteLine("LOW-WORLD alloc calls={0} range={1}B/{2:F2}ms legacyCopyAndValidate={3}B/{4:F2}ms",
            iterations, bytes, rangeMs, legacyBytes, watch.Elapsed.TotalMilliseconds);
    }
}
