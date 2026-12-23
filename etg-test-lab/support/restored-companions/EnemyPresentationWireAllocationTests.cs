using System;
using EtgMultiplayer;

public static class EnemyPresentationWireAllocationTests
{
    private static int checks, semanticFailures, allocationFailures;
    private static byte[] packetSink;
    private static bool validSink;
    private const int Iterations = 4096;
    private const byte Revision = 255;
    private static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));

    private static void Check(bool valid, string label)
    {
        checks++;
        if (valid) return;
        semanticFailures++;
        Console.WriteLine("FAIL semantic " + label);
    }

    private static float FromBits(uint bits)
    {
        return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
    }

    private static long Measure(Action action)
    {
        for (int iteration = 0; iteration < 64; iteration++) action();
        long before = Allocated();
        for (int iteration = 0; iteration < Iterations; iteration++) action();
        return Allocated() - before;
    }

    private static void Allocation(string label, Action action, int packetLength)
    {
        long required = packetLength == 0 ? 0 : Measure(delegate { packetSink = new byte[packetLength]; });
        long actual = Measure(action);
        Console.WriteLine("ALLOC " + label + " iterations=" + Iterations + " actual=" + actual + " required=" + required);
        checks++;
        if (actual != required) allocationFailures++;
    }

    public static int Main()
    {
        if (EnemyLaserWireTests.Main() != 0) semanticFailures++;
        if (EnemyVfxWireTests.Main() != 0) semanticFailures++;
        if (EnemyHealthWireTests.Main() != 0) semanticFailures++;
        var laser = new EnemyLaserWire.Frame {
            EnemyId = 0x1234, Sequence = 0x12345678, SpriteId = 0x5678, Collection = 0x87654321,
            Flags = 31, X = -1.25f, Y = 2.5f, Z = -3.75f, Angle = 45f, Length = 12f,
            Width = 2f, Height = -4.5f, ScaleX = -2f, ScaleY = 3f, R = 1, G = 2, B = 3, A = 4
        };
        byte[] encoded = EnemyLaserWire.Encode(laser, Revision);
        Check(encoded[8] == 0x78 && encoded[9] == 0x56 && encoded[10] == 0x34 && encoded[11] == 0x12
            && encoded[12] == 0x34 && encoded[13] == 0x12 && encoded[14] == 0x78 && encoded[15] == 0x56
            && encoded[16] == 0x21 && encoded[17] == 0x43 && encoded[18] == 0x65 && encoded[19] == 0x87,
            "laser integer little endian");
        float[] laserValues = { laser.X, laser.Y, laser.Z, laser.Angle, laser.Length, laser.Width,
            laser.Height, laser.ScaleX, laser.ScaleY };
        for (int index = 0; index < laserValues.Length; index++)
            Check(BitConverter.ToSingle(encoded, 20 + index * 4) == laserValues[index], "laser float offset " + index);
        Check(encoded[56] == 1 && encoded[57] == 2 && encoded[58] == 3 && encoded[59] == 4, "laser RGBA offsets");
        laser.X = FromBits(0x80000000);
        Check(BitConverter.ToUInt32(EnemyLaserWire.Encode(laser, Revision), 20) == 0x80000000, "laser preserves negative zero");

        var records = new EnemyVfxWire.Record[EnemyVfxWire.MaxRecords + 1];
        for (int index = 0; index < records.Length; index++)
            records[index] = new EnemyVfxWire.Record { id = (ushort)(0x1234 + index), kind = EnemyVfxWire.Play,
                nameHash = 0x12345678, hostMillis = 0x87654321,
                flags = EnemyVfxWire.WithChainDepth(EnemyVfxWire.HasPosition | EnemyVfxWire.HasNormal | EnemyVfxWire.HasVelocity, 7),
                positionX = -1.25f, positionY = 2.5f, normalX = -3.75f, normalY = 4.5f, velocityX = -5.25f, velocityY = 6.5f };
        encoded = EnemyVfxWire.Build(records, 1, EnemyVfxWire.MaxRecords, 0x87654321, Revision);
        Check(encoded[8] == 0x21 && encoded[9] == 0x43 && encoded[10] == 0x65 && encoded[11] == 0x87, "VFX sequence little endian");
        for (int index = 0; index < EnemyVfxWire.MaxRecords; index++)
        {
            int offset = EnemyVfxWire.HeaderSize + index * EnemyVfxWire.RecordSize;
            Check(BitConverter.ToUInt16(encoded, offset) == records[index + 1].id && encoded[offset + 2] == EnemyVfxWire.Play
                && encoded[offset + 3] == records[index + 1].flags && encoded[offset + 4] == 0x78
                && encoded[offset + 5] == 0x56 && encoded[offset + 6] == 0x34 && encoded[offset + 7] == 0x12
                && encoded[offset + 8] == 0x21 && encoded[offset + 9] == 0x43
                && encoded[offset + 10] == 0x65 && encoded[offset + 11] == 0x87, "VFX full batch integer offsets " + index);
            float[] values = { -1.25f, 2.5f, -3.75f, 4.5f, -5.25f, 6.5f };
            for (int field = 0; field < values.Length; field++)
                Check(BitConverter.ToSingle(encoded, offset + 12 + field * 4) == values[field], "VFX vector offset " + field);
        }
        foreach (uint bits in new uint[] { 0, 0x80000000, 1, 0x80000001, 0x7FC12345, 0x7F800000, 0xFF800000 })
        {
            float value = FromBits(bits);
            var record = new EnemyVfxWire.Record { kind = EnemyVfxWire.Stop, nameHash = 1 };
            record.positionX = value;
            Check(EnemyVfxWire.ValidRecord(record) == (bits == 0), "absent vector exact positive zero " + bits);
            record.kind = EnemyVfxWire.Play; record.flags = EnemyVfxWire.HasPosition;
            bool finite = !float.IsNaN(value) && !float.IsInfinity(value);
            Check(EnemyVfxWire.ValidRecord(record) == finite, "present vector permits signed zero and finite subnormal " + bits);
            byte[] packet = EnemyVfxWire.Build(new[] { record }, 0, 1, 1, Revision);
            Check((packet != null) == finite, "builder rejects nonfinite vector " + bits);
            if (finite) Check(BitConverter.ToUInt32(packet, EnemyVfxWire.HeaderSize + 12) == bits, "present vector bits retained " + bits);
        }

        Allocation("laser", delegate { packetSink = EnemyLaserWire.Encode(laser, Revision); }, EnemyLaserWire.PacketSize);
        foreach (int count in new[] { 1, EnemyVfxWire.MaxRecords })
        {
            Allocation("vfx-present-" + count, delegate { packetSink = EnemyVfxWire.Build(records, 1, count, 1, Revision); },
                EnemyVfxWire.HeaderSize + count * EnemyVfxWire.RecordSize);
        }
        for (int index = 0; index < records.Length; index++)
            records[index] = new EnemyVfxWire.Record { id = (ushort)index, kind = EnemyVfxWire.Stop, nameHash = 1 };
        foreach (int count in new[] { 1, EnemyVfxWire.MaxRecords })
        {
            Allocation("vfx-absent-" + count, delegate { packetSink = EnemyVfxWire.Build(records, 1, count, 1, Revision); },
                EnemyVfxWire.HeaderSize + count * EnemyVfxWire.RecordSize);
            byte[] packet = EnemyVfxWire.Build(records, 1, count, 1, Revision);
            Allocation("vfx-validate-" + count, delegate { validSink = EnemyVfxWire.Valid(packet, Revision); }, 0);
            Check(validSink, "measured validator accepts packet");
        }
        ushort[] healthIds = new ushort[EnemyHealthWire.MaxRecords];
        float[] healthCurrent = new float[EnemyHealthWire.MaxRecords];
        float[] healthMax = new float[EnemyHealthWire.MaxRecords];
        uint[] healthSeq = new uint[EnemyHealthWire.MaxRecords];
        for (int index = 0; index < healthIds.Length; index++)
        {
            healthIds[index] = (ushort)index;
            healthCurrent[index] = 80.25f - index;
            healthMax[index] = 100.5f + index;
            healthSeq[index] = 0x12340000u + (uint)index;
        }
        Allocation("enemy-health-single", delegate {
            packetSink = EnemyHealthWire.Build(EnemyHealthWire.ModeDelta, Revision, healthIds,
                healthCurrent, healthMax, healthSeq, 0, 1);
        }, EnemyHealthWire.HeaderSize + EnemyHealthWire.RecordSize);
        Allocation("enemy-health-full", delegate {
            packetSink = EnemyHealthWire.Build(EnemyHealthWire.ModeSnapshot, Revision, healthIds,
                healthCurrent, healthMax, healthSeq, 0, EnemyHealthWire.MaxRecords);
        }, EnemyHealthWire.HeaderSize + EnemyHealthWire.RecordSize * EnemyHealthWire.MaxRecords);
        byte[] healthPacket = EnemyHealthWire.Build(EnemyHealthWire.ModeSnapshot, Revision, healthIds,
            healthCurrent, healthMax, healthSeq, 0, EnemyHealthWire.MaxRecords);
        Allocation("enemy-health-validate", delegate {
            validSink = EnemyHealthWire.Validate(healthPacket, Revision);
        }, 0);
        Check(validSink, "measured enemy health validator accepts full packet");
        GC.KeepAlive(packetSink);
        Console.WriteLine("PRESENTATION_WIRE checks=" + checks + " semanticFailures=" + semanticFailures + " allocationFailures=" + allocationFailures);
        return semanticFailures == 0 && allocationFailures == 0 ? 0 : 1;
    }
}
