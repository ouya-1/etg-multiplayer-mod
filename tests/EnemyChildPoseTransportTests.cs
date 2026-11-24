// #193 offline transport contract tests: compile the Unity-free 0xC6 wire class alone and
// drive its public Encode/Read/Validate surface with positive and negative controls. The
// companion script (tests/test_enemy_child_pose_transport.ps1) adds mutation coverage and
// wiring greps, so a broken count/length/flag/seq check cannot survive silently.
using System;
using System.Collections.Generic;
using EtgMultiplayer;

namespace EtgMultiplayer
{
    // Minimal stand-ins for the product symbols the wire class references. The product's real
    // WireProtocol is not compiled here, so the transport contract is tested in isolation.
    public static class WireProtocol
    {
        public const uint Magic = 0x4547544D;
        public const int MaxInnerPayload = 1164;
    }
}

public static class EnemyChildPoseTransportTests
{
    private static int checks;
    private static readonly byte Revision = 133;

    private static void Check(bool ok, string name)
    {
        checks++;
        if (!ok) throw new Exception("FAIL " + name);
    }

    // A malformed (truncated) datagram must be rejected without throwing out of Validate; a
    // mutation that removes the strict-length check can make the loop read past the end, so the
    // negative control treats any exception as a rejection and the following extended-length
    // control still proves the strict-length check itself.
    private static bool ValidateSafe(byte[] data)
    {
        try { return EnemyChildPoseWire.Validate(data, Revision); }
        catch (Exception) { return false; }
    }

    private static EnemyChildPoseWire.Record Record(ushort id, string child, string clip, ushort frame,
        short x, short y, uint seq, byte flags)
    {
        EnemyChildPoseWire.Record record = new EnemyChildPoseWire.Record();
        record.id = id;
        record.childHash = EnemyChildPoseWire.HashText(child);
        record.clipHash = EnemyChildPoseWire.HashText(clip);
        record.frame = frame;
        record.x = x;
        record.y = y;
        record.seq = seq;
        record.flags = flags;
        return record;
    }

    public static int Main()
    {
        Check(EnemyChildPoseWire.Message == 0xC6, "opcode is 0xC6");
        Check(EnemyChildPoseWire.RecordSize == 24, "record size is 24 bytes");
        Check(EnemyChildPoseWire.MaxRecords == 48, "record cap is derived from the payload budget");
        Check(EnemyChildPoseWire.IsRegisteredGuid("c0260c286c8d4538a697c5bf24976ccf"), "ticket GUID registered");
        Check(EnemyChildPoseWire.IsRegisteredGuid("5f15093e6f684f4fb09d3e7e697216b4"), "DynaM80 skin registered");
        Check(!EnemyChildPoseWire.IsRegisteredGuid("475c20c1fd474dfbad54954e7cba29c1"), "other ticket GUID rejected");
        Check(EnemyChildPoseWire.HashText("vfx") != EnemyChildPoseWire.HashText("spark"), "child hashes differ");
        string childName;
        Check(EnemyChildPoseWire.TryGetChildName(EnemyChildPoseWire.HashText("vfx"), out childName) && childName == "vfx",
            "vfx child hash round-trips");
        Check(!EnemyChildPoseWire.TryGetChildName(1234567u, out childName), "unknown child hash rejected");

        List<EnemyChildPoseWire.Record> records = new List<EnemyChildPoseWire.Record>();
        records.Add(Record(7, "vfx", "spawn", 3, 32, -16, 1, EnemyChildPoseWire.FlagVisible | EnemyChildPoseWire.FlagEnabled));
        records.Add(Record(7, "spark", null, 0, 0, 0, 1, EnemyChildPoseWire.FlagEnabled));
        byte[] packet = EnemyChildPoseWire.Build(Revision, records, 0, 2);
        Check(packet != null && packet.Length == 8 + 24 * 2, "build emits exact length");
        Check(packet[4] == 0xC6 && packet[5] == 0 && packet[6] == 2 && packet[7] == Revision,
            "header is magic|0xC6|reserved=0|count|revision");
        Check(EnemyChildPoseWire.Validate(packet, Revision), "valid packet accepted");
        Check(!EnemyChildPoseWire.Validate(packet, 132), "revision mismatch rejected");

        EnemyChildPoseWire.Record read = new EnemyChildPoseWire.Record();
        Check(EnemyChildPoseWire.ReadRecord(packet, 0, read), "first record decodes");
        Check(read.id == 7 && read.childHash == EnemyChildPoseWire.HashText("vfx")
            && read.clipHash == EnemyChildPoseWire.HashText("spawn") && read.frame == 3
            && read.x == 32 && read.y == -16 && read.seq == 1, "round-trip fields");
        Check(EnemyChildPoseWire.ReadRecord(packet, 1, read) && read.childHash == EnemyChildPoseWire.HashText("spark")
            && read.clipHash == 0u, "spark record has no clip");

        byte[] badMagic = (byte[])packet.Clone(); badMagic[0] ^= 0xFF;
        Check(!EnemyChildPoseWire.Validate(badMagic, Revision), "bad magic rejected");
        byte[] badType = (byte[])packet.Clone(); badType[4] = 0xC3;
        Check(!EnemyChildPoseWire.Validate(badType, Revision), "wrong opcode rejected");
        byte[] badReserved = (byte[])packet.Clone(); badReserved[5] = 1;
        Check(!EnemyChildPoseWire.Validate(badReserved, Revision), "header reserved byte rejected");
        byte[] zeroCount = (byte[])packet.Clone(); zeroCount[6] = 0;
        Check(!EnemyChildPoseWire.Validate(zeroCount, Revision), "zero count rejected");
        byte[] overCount = (byte[])packet.Clone(); overCount[6] = 49;
        Check(!EnemyChildPoseWire.Validate(overCount, Revision), "over-cap count rejected");
        // A self-consistent packet whose header count is over the cap must be rejected by the
        // count check alone (the strict-length check would accept it otherwise), so the count
        // mutation is really covered.
        byte[] overCapExact = new byte[EnemyChildPoseWire.HeaderSize + EnemyChildPoseWire.RecordSize * 49];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, overCapExact, 0, 4);
        overCapExact[4] = EnemyChildPoseWire.Message;
        overCapExact[EnemyChildPoseWire.CountOffset] = 49;
        overCapExact[EnemyChildPoseWire.RevisionOffset] = Revision;
        for (int i = 0; i < 49; i++)
        {
            int off = EnemyChildPoseWire.HeaderSize + i * EnemyChildPoseWire.RecordSize;
            Array.Copy(BitConverter.GetBytes(EnemyChildPoseWire.HashText("vfx")), 0, overCapExact, off + EnemyChildPoseWire.ChildHashOffset, 4);
            overCapExact[off + EnemyChildPoseWire.FlagsOffset] = EnemyChildPoseWire.FlagVisible;
            Array.Copy(BitConverter.GetBytes((uint)(i + 1)), 0, overCapExact, off + EnemyChildPoseWire.SeqOffset, 4);
        }
        Check(!EnemyChildPoseWire.Validate(overCapExact, Revision), "exact-length over-cap packet rejected");
        byte[] truncated = new byte[packet.Length - 1];
        Array.Copy(packet, truncated, truncated.Length);
        Check(!ValidateSafe(truncated), "truncated packet rejected");
        byte[] extended = new byte[packet.Length + 1];
        Array.Copy(packet, extended, packet.Length);
        Check(!EnemyChildPoseWire.Validate(extended, Revision), "extended packet rejected");
        byte[] unknownFlag = (byte[])packet.Clone(); unknownFlag[8 + EnemyChildPoseWire.FlagsOffset] = 0x80;
        Check(!EnemyChildPoseWire.Validate(unknownFlag, Revision), "unknown flag bit rejected");
        // #930: both booleans false is a normal state, not an empty record.
        records[1].flags = 0;
        byte[] disabledSpark = EnemyChildPoseWire.Build(Revision, records, 0, 2);
        Check(EnemyChildPoseWire.Validate(disabledSpark, Revision), "spawn vfx plus disabled spark accepted together");
        Check(EnemyChildPoseWire.ReadRecord(disabledSpark, 0, read) && read.clipHash == EnemyChildPoseWire.HashText("spawn"),
            "disabled spark does not discard the vfx record");
        Check(EnemyChildPoseWire.ReadRecord(disabledSpark, 1, read) && read.flags == 0,
            "disabled spark round-trips without inventing visible or enabled");
        for (byte flags = 0; flags <= EnemyChildPoseWire.KnownFlags; flags++)
        {
            records[0].flags = flags;
            byte[] state = EnemyChildPoseWire.Build(Revision, records, 0, 2);
            Check(EnemyChildPoseWire.Validate(state, Revision), "vfx state combination accepted " + flags);
            Check(EnemyChildPoseWire.ReadRecord(state, 0, read) && read.flags == flags, "vfx state combination round-trips " + flags);
        }
        byte[] badPad = (byte[])packet.Clone(); badPad[8 + EnemyChildPoseWire.PadOffset] = 1;
        Check(!EnemyChildPoseWire.Validate(badPad, Revision), "record pad rejected");
        // @22..23 不再是"必须为 0"的保留位，而是量化后的 clipFps（×1000，0 = 未提供）。
        byte[] fpsPacket = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes((ushort)1000), 0, fpsPacket, 8 + EnemyChildPoseWire.ClipFpsOffset, 2);
        EnemyChildPoseWire.Record fpsRead = new EnemyChildPoseWire.Record();
        Check(EnemyChildPoseWire.Validate(fpsPacket, Revision)
            && EnemyChildPoseWire.ReadRecord(fpsPacket, 0, fpsRead)
            && Math.Abs(fpsRead.clipFps - 1f) < 0.0001f,
            "clip fps field round-trips and is no longer rejected as reserved");
        float[] zeroFpsInputs = { 0f, -1f, Single.NaN, Single.PositiveInfinity, Single.NegativeInfinity };
        foreach (float badFps in zeroFpsInputs)
        {
            records[0].clipFps = badFps;
            byte[] zeroed = EnemyChildPoseWire.Build(Revision, records, 0, 1);
            Check(EnemyChildPoseWire.Validate(zeroed, Revision)
                && EnemyChildPoseWire.ReadRecord(zeroed, 0, fpsRead) && fpsRead.clipFps == 0f,
                "non-positive or non-finite clipFps encodes as 0: " + badFps);
        }
        records[0].clipFps = 0.001f;
        byte[] freezeFps = EnemyChildPoseWire.Build(Revision, records, 0, 1);
        Check(EnemyChildPoseWire.Validate(freezeFps, Revision)
            && EnemyChildPoseWire.ReadRecord(freezeFps, 0, fpsRead)
            && Math.Abs(fpsRead.clipFps - 0.001f) < 0.00001f,
            "native freeze clipFps 0.001 round-trips without 10x inflation");
        records[0].clipFps = 1e-5f;
        byte[] subUnitFps = EnemyChildPoseWire.Build(Revision, records, 0, 1);
        Check(EnemyChildPoseWire.Validate(subUnitFps, Revision)
            && EnemyChildPoseWire.ReadRecord(subUnitFps, 0, fpsRead)
            && Math.Abs(fpsRead.clipFps - 0.001f) < 0.00001f,
            "sub-millifps positive clipFps clamps to minimum non-zero unit 0.001");
        records[0].clipFps = 1000f;
        byte[] maxFps = EnemyChildPoseWire.Build(Revision, records, 0, 1);
        Check(EnemyChildPoseWire.Validate(maxFps, Revision)
            && EnemyChildPoseWire.ReadRecord(maxFps, 0, fpsRead)
            && Math.Abs(fpsRead.clipFps - 65.535f) < 0.0005f,
            "oversized clipFps clamps to ushort max 65.535");
        records[0].clipFps = 0f;
        byte[] zeroChild = (byte[])packet.Clone();
        Array.Clear(zeroChild, 8 + EnemyChildPoseWire.ChildHashOffset, 4);
        Check(!EnemyChildPoseWire.Validate(zeroChild, Revision), "zero child hash rejected");
        byte[] unknownChild = (byte[])packet.Clone();
        Array.Copy(BitConverter.GetBytes(1234567u), 0, unknownChild, 8 + EnemyChildPoseWire.ChildHashOffset, 4);
        Check(!EnemyChildPoseWire.Validate(unknownChild, Revision), "unknown child hash rejected");
        byte[] zeroSeq = (byte[])packet.Clone();
        Array.Clear(zeroSeq, 8 + EnemyChildPoseWire.SeqOffset, 4);
        Check(!EnemyChildPoseWire.Validate(zeroSeq, Revision), "zero seq rejected");
        Check(EnemyChildPoseWire.Build(Revision, records, 0, 0) == null, "empty build rejected");
        Check(EnemyChildPoseWire.Build(Revision, records, 0, EnemyChildPoseWire.MaxRecords + 1) == null,
            "over-cap build rejected");
        Check(EnemyChildPoseWire.Build(Revision, records, 1, 2) == null, "out-of-range build rejected");
        Check(EnemyChildPoseWire.QuantizePosition(2f) == 32
            && Math.Abs(EnemyChildPoseWire.DequantizePosition(32) - 2f) < 0.0001f, "position quantization round-trips");

        Console.WriteLine("PASS enemy-child-pose transport checks=" + checks + " nativeNetworkExecution=False");
        return 0;
    }
}
