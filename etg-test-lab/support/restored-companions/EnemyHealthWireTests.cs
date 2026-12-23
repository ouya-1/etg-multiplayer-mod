using System;
using EtgMultiplayer;

public static class EnemyHealthWireTests
{
    private const uint ExpectedMagic = 0x4D475445;
    private const byte ExpectedMessage = 0xC2;
    private const int ExpectedHeaderSize = 8;
    private const int ExpectedRecordSize = 14;
    private const int ExpectedMaxRecords = 82;
    private const int ExpectedIdOffset = 0;
    private const int ExpectedCurrentOffset = 2;
    private const int ExpectedMaxOffset = 6;
    private const int ExpectedSeqOffset = 10;
    private static int checks;
    private static int failures;

    private static void Check(bool condition, string label)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL enemy-health " + label);
    }

    private static float FloatFromBits(uint bits)
    {
        return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
    }

    private static uint BitsOf(float value)
    {
        return BitConverter.ToUInt32(BitConverter.GetBytes(value), 0);
    }

    private static bool LittleEndianUInt32(byte[] packet, int offset, uint value)
    {
        return packet[offset] == (byte)value && packet[offset + 1] == (byte)(value >> 8)
            && packet[offset + 2] == (byte)(value >> 16) && packet[offset + 3] == (byte)(value >> 24);
    }

    private static void CheckRecord(byte[] packet, int offset, ushort id, float current, float max, uint sequence)
    {
        Check(packet[offset] == (byte)id && packet[offset + 1] == (byte)(id >> 8), "record id little endian");
        Check(BitsOf(BitConverter.ToSingle(packet, offset + EnemyHealthWire.CurrentOffset)) == BitsOf(current),
            "current float bits");
        Check(BitsOf(BitConverter.ToSingle(packet, offset + EnemyHealthWire.MaxOffset)) == BitsOf(max),
            "max float bits");
        Check(LittleEndianUInt32(packet, offset + EnemyHealthWire.SeqOffset, sequence), "sequence little endian");
    }

    private static void CheckPacket(byte mode, byte revision, ushort[] ids, float[] current, float[] max, uint[] sequence,
        int start, int count)
    {
        byte[] packet = EnemyHealthWire.Build(mode, revision, ids, current, max, sequence, start, count);
        Check(packet != null, "build mode=" + mode + " count=" + count);
        if (packet == null) return;
        byte[] reference = ReferenceBuild(mode, revision, ids, current, max, sequence, start, count);
        Check(packet.Length == ExpectedHeaderSize + ExpectedRecordSize * count, "packet length");
        Check(packet.Length == reference.Length, "legacy packet length");
        for (int index = 0; index < packet.Length; index++)
            Check(packet[index] == reference[index], "legacy byte " + index);
        Check(LittleEndianUInt32(packet, 0, ExpectedMagic), "magic little endian");
        Check(packet[4] == ExpectedMessage && packet[5] == mode && packet[6] == count
            && packet[7] == revision, "header fields");
        Check(EnemyHealthWire.Validate(packet, revision), "validate built packet");
        CheckRecord(packet, ExpectedHeaderSize, ids[start], current[start], max[start], sequence[start]);
        int last = start + count - 1;
        CheckRecord(packet, ExpectedHeaderSize + (count - 1) * ExpectedRecordSize,
            ids[last], current[last], max[last], sequence[last]);
        ushort readId;
        float readCurrent, readMax;
        uint readSequence;
        Check(EnemyHealthWire.ReadRecord(packet, count - 1, out readId, out readCurrent, out readMax, out readSequence),
            "read last record");
        Check(readId == ids[last] && BitsOf(readCurrent) == BitsOf(current[last])
            && BitsOf(readMax) == BitsOf(max[last]) && readSequence == sequence[last], "read values");
    }

    public static int Main()
    {
        const byte revision = 253;
        Check(BitConverter.IsLittleEndian, "supported Windows little endian encoding");
        Check(EnemyHealthWire.Message == ExpectedMessage && EnemyHealthWire.HeaderSize == ExpectedHeaderSize
            && EnemyHealthWire.RecordSize == ExpectedRecordSize && EnemyHealthWire.MaxRecords == ExpectedMaxRecords,
            "fixed published message shape and capacity");
        Check(EnemyHealthWire.IdOffset == ExpectedIdOffset && EnemyHealthWire.CurrentOffset == ExpectedCurrentOffset
            && EnemyHealthWire.MaxOffset == ExpectedMaxOffset && EnemyHealthWire.SeqOffset == ExpectedSeqOffset,
            "fixed published field offsets");
        int length = EnemyHealthWire.MaxRecords + 2;
        ushort[] ids = new ushort[length];
        float[] current = new float[length];
        float[] max = new float[length];
        uint[] sequence = new uint[length];
        for (int index = 0; index < length; index++)
        {
            ids[index] = (ushort)index;
            current[index] = index * -0.25f;
            max[index] = 100f + index * 0.5f;
            sequence[index] = 0xF1230000u + (uint)index;
        }
        ids[length - 1] = ushort.MaxValue;
        current[0] = FloatFromBits(0x80000000u);
        current[length - 1] = float.MaxValue;

        byte[] modes = { EnemyHealthWire.ModeDelta, EnemyHealthWire.ModeSnapshot, EnemyHealthWire.ModeSpawn };
        for (int index = 0; index < modes.Length; index++)
        {
            CheckPacket(modes[index], revision, ids, current, max, sequence, 0, 1);
            CheckPacket(modes[index], revision, ids, current, max, sequence, 2, EnemyHealthWire.MaxRecords);
            Check(EnemyHealthWire.ModeName(modes[index]) == (modes[index] == EnemyHealthWire.ModeSpawn ? "spawn"
                : modes[index] == EnemyHealthWire.ModeSnapshot ? "snapshot" : "delta"), "mode name");
        }

        byte[] packet = EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, revision, ids, current, max, sequence, 0, 1);
        Check(!EnemyHealthWire.Validate(packet, (byte)(revision - 1)), "revision mismatch");
        Check(!EnemyHealthWire.Validate(new byte[packet.Length - 1], revision), "short packet");
        Check(!EnemyHealthWire.Validate(null, revision), "null packet");
        Check(EnemyHealthWire.Build(3, revision, ids, current, max, sequence, 0, 1) == null, "unknown mode");
        Check(EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, revision, ids, current, max, sequence, -1, 1) == null,
            "negative start");
        Check(EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, revision, ids, current, max, sequence, 0,
            EnemyHealthWire.MaxRecords + 1) == null, "oversized batch");

        byte[] malformed = (byte[])packet.Clone();
        malformed[0] ^= 1;
        Check(!EnemyHealthWire.Validate(malformed, revision), "wrong magic");
        malformed = (byte[])packet.Clone();
        malformed[4]++;
        Check(!EnemyHealthWire.Validate(malformed, revision), "wrong message");
        malformed = (byte[])packet.Clone();
        malformed[5] = 3;
        Check(!EnemyHealthWire.Validate(malformed, revision), "unknown mode");
        malformed = (byte[])packet.Clone();
        malformed[6] = 0;
        Check(!EnemyHealthWire.Validate(malformed, revision), "empty batch");
        malformed = new byte[ExpectedHeaderSize + ExpectedRecordSize * (ExpectedMaxRecords + 1)];
        Array.Copy(packet, malformed, ExpectedHeaderSize);
        malformed[6] = ExpectedMaxRecords + 1;
        Check(!EnemyHealthWire.Validate(malformed, revision), "record count exceeds capacity");
        malformed = new byte[packet.Length + 1];
        Array.Copy(packet, malformed, packet.Length);
        Check(!EnemyHealthWire.Validate(malformed, revision), "trailing bytes");

        ushort id;
        float readCurrent, readMax;
        uint seq;
        Check(!EnemyHealthWire.ReadRecord(null, 0, out id, out readCurrent, out readMax, out seq), "read null");
        Check(!EnemyHealthWire.ReadRecord(packet, -1, out id, out readCurrent, out readMax, out seq), "read negative index");
        Check(!EnemyHealthWire.ReadRecord(packet, 1, out id, out readCurrent, out readMax, out seq), "read past end");
        foreach (uint bits in new uint[] { 0x7FC00000u, 0x7F800000u, 0xFF800000u })
        {
            float value = FloatFromBits(bits);
            float[] invalidCurrent = { value };
            byte[] invalidPacket = EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, revision, new ushort[] { 1 },
                invalidCurrent, new float[] { 10f }, new uint[] { 1u }, 0, 1);
            Check(invalidPacket != null && !EnemyHealthWire.Validate(invalidPacket, revision),
                "validate rejects nonfinite current " + bits);
            if (invalidPacket != null)
                Check(!EnemyHealthWire.ReadRecord(invalidPacket, 0, out id, out readCurrent, out readMax, out seq),
                    "read rejects nonfinite current " + bits);
            byte[] invalidMaxPacket = EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, revision, new ushort[] { 1 },
                new float[] { 1f }, new float[] { value }, new uint[] { 1u }, 0, 1);
            Check(invalidMaxPacket != null && !EnemyHealthWire.Validate(invalidMaxPacket, revision),
                "validate rejects nonfinite max " + bits);
            if (invalidMaxPacket != null)
                Check(!EnemyHealthWire.ReadRecord(invalidMaxPacket, 0, out id, out readCurrent, out readMax, out seq),
                    "read rejects nonfinite max " + bits);
        }

        Console.WriteLine("ENEMY_HEALTH_WIRE checks=" + checks + " semanticFailures=" + failures);
        return failures == 0 ? 0 : 1;
    }

    private static byte[] ReferenceBuild(byte mode, byte revision, ushort[] ids, float[] current, float[] max,
        uint[] sequence, int start, int count)
    {
        byte[] packet = new byte[ExpectedHeaderSize + ExpectedRecordSize * count];
        Array.Copy(BitConverter.GetBytes(ExpectedMagic), 0, packet, 0, 4);
        packet[4] = ExpectedMessage;
        packet[5] = mode;
        packet[6] = (byte)count;
        packet[7] = revision;
        for (int index = 0; index < count; index++)
        {
            int record = ExpectedHeaderSize + index * ExpectedRecordSize;
            int source = start + index;
            Array.Copy(BitConverter.GetBytes(ids[source]), 0, packet, record + ExpectedIdOffset, 2);
            Array.Copy(BitConverter.GetBytes(current[source]), 0, packet, record + ExpectedCurrentOffset, 4);
            Array.Copy(BitConverter.GetBytes(max[source]), 0, packet, record + ExpectedMaxOffset, 4);
            Array.Copy(BitConverter.GetBytes(sequence[source]), 0, packet, record + ExpectedSeqOffset, 4);
        }
        return packet;
    }
}
