using System;
using EtgMultiplayer;

public static class ReinforcementWireAllocationTests
{
    private const int Iterations = 4096;
    private static byte[] packetSink;
    private static int checks, failures;
    private static readonly Func<long> Allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
        typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));

    private static long Measure(Action action)
    {
        for (int iteration = 0; iteration < 64; iteration++) action();
        long before = Allocated();
        for (int iteration = 0; iteration < Iterations; iteration++) action();
        return Allocated() - before;
    }

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
    }

    public static int Main()
    {
        int semanticChecks = ReinforcementVfxWireTests.Run();
        foreach (int count in new int[] { 0, 1, ReinforcementVfxWire.MaxRecords })
        {
            ReinforcementVfxWire.Record[] records = new ReinforcementVfxWire.Record[count + 1];
            for (int index = 0; index < records.Length; index++)
                records[index] = new ReinforcementVfxWire.Record {
                    AudioSequence = 0xFEDCBA9876543210ul + (ulong)index, Enemy = (ushort)index,
                    Kind = 1, Paused = true, RoomX = int.MinValue + index, RoomY = -92,
                    Frames = 23, Phase = 1.25f, Fps = 12f, X = -22.75f, Y = 1f,
                    Z = 92f, Height = -1.5f, ScaleX = -1f, ScaleY = 2f, ScaleZ = .5f };
            int start = count == 0 ? 0 : 1;
            ReinforcementVfxWire.Snapshot snapshot = new ReinforcementVfxWire.Snapshot {
                Sequence = uint.MaxValue, HostMs = 0x98765432u, ScaledTime = 12.75f, TimeScale = .5f,
                Records = count == 0 ? new ReinforcementVfxWire.Record[0] : records };
            int length = ReinforcementVfxWire.HeaderSize + count * ReinforcementVfxWire.RecordSize;
            long expected = Measure(delegate { packetSink = new byte[length]; });
            long actual = Measure(delegate { packetSink = ReinforcementVfxWire.Encode(snapshot, start, 255); });
            Console.WriteLine("ALLOC records=" + count + " actual=" + actual + " returnedPacket=" + expected);
            Check(actual == expected, "encode allocates only its returned packet: " + count);
            ReinforcementVfxWire.Snapshot decoded;
            int decodedStart;
            bool parsed = ReinforcementVfxWire.TryRead(packetSink, 255, out decoded, out decodedStart);
            Check(parsed && decodedStart == start && decoded.Sequence == uint.MaxValue
                && decoded.HostMs == snapshot.HostMs && decoded.Records.Length == count
                && BitConverter.ToUInt16(packetSink, 12) == snapshot.Records.Length
                && decoded.ScaledTime == snapshot.ScaledTime && decoded.TimeScale == snapshot.TimeScale,
                "header and offset slice preserved: " + count);
            if (!parsed) continue;
            for (int index = 0; index < count; index++)
            {
                ReinforcementVfxWire.Record record = decoded.Records[index];
                ReinforcementVfxWire.Record original = records[start + index];
                Check(record.AudioSequence == original.AudioSequence && record.Enemy == original.Enemy
                    && record.Kind == original.Kind && record.Paused == original.Paused
                    && record.RoomX == original.RoomX && record.RoomY == original.RoomY && record.Frames == original.Frames
                    && record.Phase == original.Phase && record.Fps == original.Fps && record.X == original.X
                    && record.Y == original.Y && record.Z == original.Z && record.Height == original.Height
                    && record.ScaleX == original.ScaleX && record.ScaleY == original.ScaleY && record.ScaleZ == original.ScaleZ,
                    "signed fields and high audio identity preserved: " + count + "/" + index);
            }
        }
        float negativeZero = BitConverter.ToSingle(BitConverter.GetBytes(0x80000000u), 0);
        ReinforcementVfxWire.Snapshot signedZero = new ReinforcementVfxWire.Snapshot {
            Sequence = 1, ScaledTime = negativeZero, TimeScale = negativeZero,
            Records = new ReinforcementVfxWire.Record[] {
                new ReinforcementVfxWire.Record { AudioSequence = 1, Frames = 1, Fps = 1,
                    Phase = negativeZero, X = negativeZero, Y = negativeZero, Z = negativeZero,
                    Height = negativeZero, ScaleX = negativeZero, ScaleY = negativeZero, ScaleZ = negativeZero } } };
        byte[] signedPacket = ReinforcementVfxWire.Encode(signedZero, 0, 255);
        foreach (int offset in new int[] { 20, 24, 52, 60, 64, 68, 72, 76, 80, 84 })
            Check(BitConverter.ToUInt32(signedPacket, offset) == 0x80000000u,
                "float negative zero bits preserved at field " + offset);
        Console.WriteLine("REINFORCEMENT_ALLOCATION semanticChecks=" + semanticChecks + " checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
