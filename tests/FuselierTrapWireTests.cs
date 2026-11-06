using System;
using EtgMultiplayer;

public static class FuselierTrapWireTests
{
    private static int checks;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static FuselierTrapWire.Record Record(byte kind, ushort ordinal = 3)
    {
        return new FuselierTrapWire.Record {
            enemy = 65530,
            ordinal = kind == FuselierTrapWire.KindClear ? (ushort)0 : ordinal,
            kind = kind,
            sequence = 0xFEDCBA98u,
            positionX = 13.125f,
            positionY = 2.5f,
            positionZ = -4.75f
        };
    }

    public static void Main()
    {
        try { Run(); }
        catch (Exception error)
        {
            Console.WriteLine("FAIL " + error.Message);
            Environment.Exit(1);
        }
    }

    private static void Run()
    {
        byte revision = WireProtocol.Revision;
        Check(FuselierTrapWire.Message == 0xF3, "reserved opcode");
        Check(FuselierTrapWire.HeaderSize == 8 && FuselierTrapWire.PacketSize == 28,
            "fixed event layout");
        for (byte kind = FuselierTrapWire.KindSpawn; kind <= FuselierTrapWire.KindDestroyPoof; kind++)
        {
            FuselierTrapWire.Record source = Record(kind);
            byte[] packet = FuselierTrapWire.Build(revision, source);
            Check(packet != null && packet.Length == FuselierTrapWire.PacketSize,
                "packet length kind " + kind);
            Check(packet.Length <= WireProtocol.MaxInnerPayload, "inner payload bound");
            Check(BitConverter.ToUInt32(packet, 0) == WireProtocol.Magic
                && packet[4] == FuselierTrapWire.Message && packet[5] == kind
                && packet[6] == revision && packet[7] == 0, "header kind " + kind);
            FuselierTrapWire.Record result;
            Check(FuselierTrapWire.TryRead(packet, revision, out result), "roundtrip kind " + kind);
            Check(result.enemy == source.enemy && result.ordinal == source.ordinal
                && result.kind == source.kind && result.sequence == source.sequence
                && result.positionX == source.positionX && result.positionY == source.positionY
                && result.positionZ == source.positionZ, "all fields kind " + kind);
        }
        Check(FuselierTrapWire.Build(revision, Record(0)) == null, "unknown kind refused");
        Check(FuselierTrapWire.Build(revision, Record(6)) == null, "kind above range refused");
        Check(FuselierTrapWire.Build(revision, new FuselierTrapWire.Record {
            kind = FuselierTrapWire.KindSpawn, ordinal = 0 }) == null, "spawn ordinal required");
        Check(FuselierTrapWire.Build(revision, new FuselierTrapWire.Record {
            kind = FuselierTrapWire.KindDestroy, ordinal = 0 }) == null, "destroy ordinal required");
        Check(FuselierTrapWire.Build(revision, new FuselierTrapWire.Record {
            kind = FuselierTrapWire.KindClear, ordinal = 1 }) == null, "clear ordinal must be zero");
        Check(FuselierTrapWire.Build(revision, new FuselierTrapWire.Record {
            kind = FuselierTrapWire.KindClear, sequence = 0 }) == null, "zero sequence refused");
        foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            FuselierTrapWire.Record invalid = Record(FuselierTrapWire.KindSpawn);
            invalid.positionX = bad;
            Check(FuselierTrapWire.Build(revision, invalid) == null, "nonfinite x refused");
            invalid = Record(FuselierTrapWire.KindSpawn);
            invalid.positionY = bad;
            Check(FuselierTrapWire.Build(revision, invalid) == null, "nonfinite y refused");
            invalid = Record(FuselierTrapWire.KindSpawn);
            invalid.positionZ = bad;
            Check(FuselierTrapWire.Build(revision, invalid) == null, "nonfinite z refused");
        }
        byte[] canonical = FuselierTrapWire.Build(revision, Record(FuselierTrapWire.KindSpawn));
        Check(!FuselierTrapWire.Valid(null, revision), "null refused");
        Check(!FuselierTrapWire.Valid(new byte[FuselierTrapWire.PacketSize - 1], revision), "short refused");
        byte[] trailing = new byte[FuselierTrapWire.PacketSize + 1];
        Array.Copy(canonical, trailing, canonical.Length);
        Check(!FuselierTrapWire.Valid(trailing, revision), "trailing byte refused");
        foreach (int offset in new int[] { 0, 1, 2, 3, 4, 6, 7 })
        {
            byte[] corrupt = (byte[])canonical.Clone();
            corrupt[offset] ^= 1;
            Check(!FuselierTrapWire.Valid(corrupt, revision), "header corruption " + offset);
        }
        foreach (int offset in new int[] { 8, 10, 12, 16, 20, 24 })
        {
            byte[] changed = (byte[])canonical.Clone();
            changed[offset] ^= 1;
            FuselierTrapWire.Record payload;
            Check(FuselierTrapWire.TryRead(changed, revision, out payload),
                "payload field remains readable " + offset);
        }
        byte[] oldRevision = (byte[])canonical.Clone();
        oldRevision[6]--;
        Check(!FuselierTrapWire.Valid(oldRevision, revision), "foreign revision refused");
        byte[] reserved = (byte[])canonical.Clone();
        reserved[7] = 1;
        Check(!FuselierTrapWire.Valid(reserved, revision), "reserved byte refused");
        byte[] unknown = (byte[])canonical.Clone();
        unknown[5] = 0;
        Check(!FuselierTrapWire.Valid(unknown, revision), "unknown kind refused");
        byte[] zeroOrdinal = (byte[])canonical.Clone();
        Array.Clear(zeroOrdinal, 10, 2);
        Check(!FuselierTrapWire.Valid(zeroOrdinal, revision), "zero ordinal refused");
        byte[] clearOrdinal = FuselierTrapWire.Build(revision, Record(FuselierTrapWire.KindClear));
        clearOrdinal[10] = 1;
        Check(!FuselierTrapWire.Valid(clearOrdinal, revision), "clear ordinal refused");
        byte[] zeroSequence = (byte[])canonical.Clone();
        Array.Clear(zeroSequence, 12, 4);
        Check(!FuselierTrapWire.Valid(zeroSequence, revision), "zero sequence refused");
        foreach (int offset in new int[] { 16, 20, 24 })
            foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
            {
                byte[] nonfinite = (byte[])canonical.Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, nonfinite, offset, 4);
                Check(!FuselierTrapWire.Valid(nonfinite, revision), "nonfinite position refused");
            }
        Check(WireProtocol.ScopeOf(FuselierTrapWire.Message) == WireProtocol.ScopeFloor,
            "trap events are floor scoped");
        Console.WriteLine("FUSELIER-TRAP-WIRE PASS checks=" + checks + " nativeNetworkExecution=False");
    }
}
