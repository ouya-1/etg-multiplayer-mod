using System;
using System.Reflection;

public static class PacketSlice2096Tests
{
    private const BindingFlags StaticMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private const int Start = 17;
    private static readonly Guid Session = new Guid("00000000-0000-0000-0000-000000000001");

    private static byte[] Packet(byte opcode, byte revision, int length)
    {
        byte[] packet = new byte[length];
        packet[0] = 0x45; packet[1] = 0x54; packet[2] = 0x47; packet[3] = 0x4D;
        packet[4] = opcode;
        packet[5] = revision;
        return packet;
    }

    private static byte[] Pad(byte[] packet)
    {
        var data = new byte[Start + packet.Length * 2];
        Buffer.BlockCopy(packet, 0, data, Start, packet.Length);
        Buffer.BlockCopy(packet, 0, data, Start + packet.Length, packet.Length);
        return data;
    }

    private static byte[] BossState(byte revision, byte count)
    {
        byte[] packet = Packet(0x70, 0, 12 + count * 104);
        packet[6] = count;
        packet[7] = revision;
        return packet;
    }

    private static byte[] Change(byte[] packet, int index, byte value)
    {
        byte[] changed = (byte[])packet.Clone();
        changed[index] = value;
        return changed;
    }

    public static void Run(Assembly candidate, Assembly baseline)
    {
        Type plugin = candidate.GetType("EtgMultiplayer.EtgMultiplayerPlugin", true);
        Type oldPlugin = baseline.GetType(plugin.FullName, true);
        var oldShape = (Func<byte[], bool>)oldPlugin.GetMethod("IsCompletePacket", StaticMembers,
            null, new[] { typeof(byte[]) }, null).CreateDelegate(typeof(Func<byte[], bool>));
        var newShape = (Func<byte[], bool>)plugin.GetMethod("IsCompletePacket", StaticMembers,
            null, new[] { typeof(byte[]) }, null).CreateDelegate(typeof(Func<byte[], bool>));
        var range = (Func<byte[], int, int, bool>)plugin.GetMethod("IsCompletePacket", StaticMembers,
            null, new[] { typeof(byte[]), typeof(int), typeof(int) }, null).CreateDelegate(typeof(Func<byte[], int, int, bool>));
        var pure = (Func<byte[], bool>)plugin.GetMethod("IsCompleteWorldEnvelope", StaticMembers).CreateDelegate(typeof(Func<byte[], bool>));
        Type wire = candidate.GetType("EtgMultiplayer.WireProtocol", true);
        byte revision = (byte)wire.GetField("Revision", StaticMembers).GetRawConstantValue();
        var scope = (Func<byte, byte>)wire.GetMethod("ScopeOf", StaticMembers).CreateDelegate(typeof(Func<byte, byte>));
        var wrap = (Func<byte[], byte, ushort, uint, Guid, uint, byte[]>)candidate.GetType("EtgMultiplayer.EnvelopeCodec", true)
            .GetMethod("Write", StaticMembers).CreateDelegate(typeof(Func<byte[], byte, ushort, uint, Guid, uint, byte[]>));
        Func<byte[], byte[]> envelope = packet => wrap(packet, scope(packet[4]), 1, 1, Session, 1);

        byte[] coin = Packet(0x4B, revision, 118);
        coin[8] = 1; coin[16] = 54; coin[24] = 1;
        byte[] request = Packet(0xA2, 1, 32), verdict = Packet(0xA3, 0, 16);
        request[7] = verdict[7] = revision;
        verdict[6] = 1;
        byte[] intent = Packet(0xE2, revision, 20), state = Packet(0xE3, revision, 76), end = Packet(0xE4, revision, 28);
        intent[8] = intent[12] = end[12] = end[16] = 1;
        state[6] = 2;
        for (int record = 0; record < 2; record++)
        {
            int start = 12 + 32 * record;
            state[start] = (byte)(record + 1);
            state[start + 8] = state[start + 12] = 1;
        }
        byte[] emptyBoss = BossState(revision, 0), fullBoss = BossState(revision, 11);
        int maxInner = (int)wire.GetField("MaxInnerPayload", StaticMembers).GetRawConstantValue();
        if (fullBoss.Length > maxInner) throw new InvalidOperationException("11 Boss records must fit the envelope");
        foreach (byte count in new byte[] { 12, 13 })
        {
            byte[] raw = BossState(revision, count);
            bool expected = count == 12;
            if (raw.Length <= maxInner || oldShape(raw) != expected || newShape(raw) != expected
                || range(Pad(raw), Start, raw.Length) != expected)
                throw new InvalidOperationException("Raw Boss record limit: " + count);
        }
        byte[][] valid = { coin, request, verdict, intent, state, end, emptyBoss, fullBoss };
        byte[][] invalid = { Change(coin, 20, 1), Change(request, 31, 1), Change(verdict, 6, 255),
            Change(intent, 12, 0), Change(state, 67, 0x7F), Change(end, 19, 1),
            Change(emptyBoss, 6, 1), Change(fullBoss, 7, 0) };
        invalid[4][66] = 0x80;
        int parity = 0;
        for (int sample = 0; sample < valid.Length; sample++)
        {
            byte[] packet = valid[sample];
            if (!oldShape(packet) || !oldShape(envelope(packet)) || oldShape(invalid[sample]))
                throw new InvalidOperationException("Invalid fixture for opcode " + packet[4]);
            if (range(Pad(packet), Start, packet.Length - 1) || range(Pad(packet), Start, packet.Length + 1))
                throw new InvalidOperationException("Slice boundary for opcode " + packet[4]);
            for (int byteIndex = 0; byteIndex < packet.Length; byteIndex++)
            {
                if (byteIndex == 4) continue;
                foreach (byte value in new byte[] { 0, 1, 0x7F, 0xFF })
                {
                    byte[] changed = Change(packet, byteIndex, value);
                    bool expected = oldShape(changed);
                    if (newShape(changed) != expected || range(Pad(changed), Start, changed.Length) != expected)
                        throw new InvalidOperationException("Baseline mismatch for opcode " + packet[4] + " byte " + byteIndex);
                    parity++;
                }
            }
        }

        byte[][] goodEnvelopes = Array.ConvertAll(valid, envelope.Invoke);
        byte[][] badEnvelopes = Array.ConvertAll(invalid, envelope.Invoke);
        byte[][] goodBacking = Array.ConvertAll(goodEnvelopes, Pad);
        byte[][] badBacking = Array.ConvertAll(badEnvelopes, Pad);
        Type scratch = plugin.GetNestedType("CompletePacketScratch", BindingFlags.NonPublic);
        FieldInfo buffers = scratch == null ? null : scratch.GetField("buffers", StaticMembers);
        const int iterations = 100000;
        _ = GC.GetAllocatedBytesForCurrentThread();
        int mismatch = 0;
        long startAllocated = GC.GetAllocatedBytesForCurrentThread();
        for (int index = 0; index < iterations; index++)
        {
            int sample = index % valid.Length;
            if (!pure(goodEnvelopes[sample]) || pure(badEnvelopes[sample])
                || !range(goodBacking[sample], Start, goodEnvelopes[sample].Length)
                || range(badBacking[sample], Start, badEnvelopes[sample].Length)) mismatch++;
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - startAllocated;
        if (mismatch != 0 || bytes != 0 || (buffers != null && buffers.GetValue(null) != null))
            throw new InvalidOperationException("Envelope validation: mismatch=" + mismatch + ", bytes=" + bytes + ", scratch touched");
        Console.WriteLine("PACKET-SLICE parity={0} envelopeCalls={1} allocated={2}B legacyScratch=unused", parity, 4 * iterations, bytes);
    }
}
