using System;
using EtgMultiplayer;

public static class BossChildrenWireTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static byte[] Packet(int count)
    {
        byte[] p = new byte[BossChildrenWire.HeaderSize + count * BossChildrenWire.RecordSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), p, 4);
        p[4] = BossChildrenWire.MsgBossChildren; p[5] = (byte)count; p[6] = (byte)count;
        p[7] = WireProtocol.Revision; p[8] = 1;
        p[15] = (byte)Math.Max(1, (count + BossChildrenWire.PartsPerPacket - 1)
            / BossChildrenWire.PartsPerPacket);
        for (int i = 0; i < count; i++)
            Array.Copy(BitConverter.GetBytes((uint)i), 0, p, 16 + i * BossChildrenWire.RecordSize, 4);
        return p;
    }

    private static bool Valid(byte[] p) { return BossChildrenWire.Valid(p, WireProtocol.Revision); }

    public static void Main()
    {
        Check(!Valid(null), "null");
        Check(!Valid(new byte[15]), "short");
        for (int i = 0; i <= BossChildrenWire.MaxParts; i++)
        {
            byte[][] chunks = BossChildrenWire.Split(Packet(i));
            BossChildrenWire.Assembler assembler = new BossChildrenWire.Assembler();
            byte[] complete = null;
            for (int n = chunks.Length - 1; n >= 0; n--)
            {
                Check(Valid(chunks[n]), "count/chunk " + i + "/" + n);
                Check(chunks[n].Length + WireProtocol.EnvelopeSize <= WireProtocol.DatagramBudget, "MTU");
                byte[] accepted = assembler.Accept(chunks[n], WireProtocol.Revision);
                if (n > 0) Check(accepted == null, "partial frame invisible");
                else complete = accepted;
            }
            Check(complete != null && complete[6] == i, "atomic complete");
            Check(assembler.Accept(chunks[0], WireProtocol.Revision) == null, "replay");
        }
        foreach (int offset in new int[] { 0, 4, 7 })
        {
            byte[] p = BossChildrenWire.Split(Packet(1))[0]; p[offset]++;
            Check(!Valid(p), "header/reserved " + offset);
        }
        byte[] data = BossChildrenWire.Split(Packet(1))[0]; data[15] = 0;
        Check(!Valid(data), "missing chunk count");
        byte[] badMaterialFlag = BossChildrenWire.Split(Packet(1))[0]; badMaterialFlag[27] = 4;
        Check(!Valid(badMaterialFlag), "unknown material flags");
        data = BossChildrenWire.Split(Packet(1))[0]; data[26] = 16;
        Check(!Valid(data), "unknown flags");
        data = BossChildrenWire.Split(Packet(1))[0]; data[8] = 0;
        Check(!Valid(data), "zero sequence");
        data = BossChildrenWire.Split(Packet(2))[0]; data[16 + BossChildrenWire.RecordSize] = 0;
        Check(!Valid(data), "duplicate paths");
        data = BossChildrenWire.Split(Packet(1))[0]; data[6] = 2;
        Check(!Valid(data), "truncated");
        data = BossChildrenWire.Split(Packet(1))[0];
        data[60] = 1;
        Check(!Valid(data), "material fields without material flag");
        data = BossChildrenWire.Split(Packet(1))[0];
        data[27] = BossChildrenWire.CrackMaterial;
        Array.Copy(BitConverter.GetBytes(1f), 0, data, 16 + 48, 4);
        Array.Copy(BitConverter.GetBytes(50000f), 0, data, 16 + 52, 4);
        Check(Valid(data), "native char and death emission limits");
        foreach (int offset in new int[] { 48, 52, 56, 60, 64, 68 })
            foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity,
                -0.01f, offset == 48 ? 1.01f : 50001f })
            {
                byte[] invalid = (byte[])data.Clone();
                Array.Copy(BitConverter.GetBytes(bad), 0, invalid, 16 + offset, 4);
                Check(!Valid(invalid), "invalid material " + offset);
            }
        data = BossChildrenWire.Split(Packet(1))[0];
        byte[] withOverride = new byte[data.Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(data, withOverride, data.Length);
        Array.Copy(BitConverter.GetBytes(1f), 0, withOverride, data.Length, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, withOverride, data.Length + 4, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, withOverride, data.Length + 8, 4);
        Array.Copy(BitConverter.GetBytes(0.25f), 0, withOverride, data.Length + 12, 4);
        Check(Valid(withOverride), "override color appended payload");
        byte[] missingOverride = new byte[withOverride.Length - 4];
        Array.Copy(withOverride, missingOverride, missingOverride.Length);
        Check(!Valid(missingOverride), "truncated override payload");
        byte[] trailingOverride = new byte[withOverride.Length + 4];
        Array.Copy(withOverride, trailingOverride, withOverride.Length);
        Check(!Valid(trailingOverride), "trailing override payload");
        byte[][] overrideChunks = BossChildrenWire.Split(withOverride);
        BossChildrenWire.Assembler overrideAssembler = new BossChildrenWire.Assembler();
        byte[] overrideComplete = null;
        for (int i = 0; i < overrideChunks.Length; i++)
        {
            Check(Valid(overrideChunks[i]), "override chunk valid " + i);
            overrideComplete = overrideAssembler.Accept(overrideChunks[i], WireProtocol.Revision);
        }
        Check(overrideComplete != null && overrideComplete.Length == withOverride.Length
            && BitConverter.ToSingle(overrideComplete, overrideComplete.Length - 16) == 1f
            && BitConverter.ToSingle(overrideComplete, overrideComplete.Length - 4) == 0.25f,
            "override color survives split and assembly");
        foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity,
            -0.01f, 1.01f })
        {
            byte[] invalid = (byte[])withOverride.Clone();
            Array.Copy(BitConverter.GetBytes(bad), 0, invalid, invalid.Length - 4, 4);
            Check(!Valid(invalid), "invalid override alpha " + bad);
        }
        byte[] largeFrame = Packet(32);
        byte[] largeOverride = new byte[largeFrame.Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(largeFrame, largeOverride, largeFrame.Length);
        Array.Copy(BitConverter.GetBytes(1f), 0, largeOverride, largeFrame.Length, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, largeOverride, largeFrame.Length + 4, 4);
        Array.Copy(BitConverter.GetBytes(1f), 0, largeOverride, largeFrame.Length + 8, 4);
        Array.Copy(BitConverter.GetBytes(0.25f), 0, largeOverride, largeFrame.Length + 12, 4);
        Check(BossChildrenWire.ValidPayload(largeOverride, WireProtocol.Revision),
            "large decoded override payload valid");
        Check(!Valid(largeOverride), "large decoded payload is not a datagram");
        byte[][] largeChunks = BossChildrenWire.Split(largeOverride);
        Check(largeChunks.Length == 3, "large override split");
        byte[] earlyTail = new byte[largeChunks[0].Length + BossChildrenWire.OverrideColorSize];
        Array.Copy(largeChunks[0], earlyTail, largeChunks[0].Length);
        Check(!Valid(earlyTail), "override tail is forbidden on a non-final fragment");
        BossChildrenWire.Assembler largeAssembler = new BossChildrenWire.Assembler();
        byte[] largeComplete = null;
        for (int i = largeChunks.Length - 1; i >= 0; i--)
        {
            Check(Valid(largeChunks[i]), "large override chunk valid " + i);
            largeComplete = largeAssembler.Accept(largeChunks[i], WireProtocol.Revision);
        }
        Check(largeComplete != null && largeComplete[5] == 32 && largeComplete[6] == 32
            && largeComplete.Length == largeOverride.Length
            && BitConverter.ToSingle(largeComplete, largeComplete.Length - 16) == 1f
            && BitConverter.ToSingle(largeComplete, largeComplete.Length - 4) == 0.25f,
            "large override survives fragment assembly");
        byte[] end = new byte[BossChildrenWire.HeaderSize];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), end, 4);
        end[4] = BossChildrenWire.MsgBossChildren; end[7] = WireProtocol.Revision; end[8] = 9;
        end[15] = 1;
        BossChildrenWire.Assembler endAssembler = new BossChildrenWire.Assembler();
        Check(endAssembler.Accept(end, WireProtocol.Revision) != null, "empty terminal frame accepted");
        byte[][] endChunks = BossChildrenWire.Split(end);
        Check(endChunks.Length == 1 && endChunks[0].Length == BossChildrenWire.HeaderSize,
            "empty terminal split");
        data[7] = (byte)(WireProtocol.Revision - 1);
        Check(!Valid(data), "old revision refused");
        foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 28; offset <= 52; offset += 4)
            {
                data = BossChildrenWire.Split(Packet(1))[0]; Array.Copy(BitConverter.GetBytes(bad), 0, data, offset, 4);
                Check(!Valid(data), "invalid pose " + offset);
            }
        Check(BossChildrenWire.IsNewer(1, 0), "first");
        Check(!BossChildrenWire.IsNewer(0, 0), "zero");
        Check(!BossChildrenWire.IsNewer(10, 10), "duplicate");
        Check(!BossChildrenWire.IsNewer(9, 10), "reordered");
        Check(BossChildrenWire.IsNewer(1, uint.MaxValue), "wrap");
        Check(!BossChildrenWire.IsNewer(uint.MaxValue, 1), "old before wrap");
        Check(BossChildrenWire.Key("seat[0]/King Sprite[0]/#0")
            != BossChildrenWire.Key("seat[0]/King Sprite[1]/#0"), "sibling identity");
        Check(WireProtocol.ScopeOf(BossChildrenWire.MsgBossChildren) == WireProtocol.ScopeFloor, "floor scoped");
        BossChildrenWire.Assembler pending = new BossChildrenWire.Assembler();
        byte[][] old = BossChildrenWire.Split(Packet(28));
        byte[] newerFrame = Packet(28); newerFrame[8] = 2;
        byte[][] newer = BossChildrenWire.Split(newerFrame);
        Check(pending.Accept(old[0], WireProtocol.Revision) == null, "lost tail");
        Check(pending.Accept(newer[1], WireProtocol.Revision) == null, "newer tail");
        Check(pending.Accept(old[1], WireProtocol.Revision) == null, "old cannot finish new frame");
        Check(pending.Accept(newer[0], WireProtocol.Revision) != null, "new frame completes");
        pending = new BossChildrenWire.Assembler();
        Array.Clear(old[1], 16, 4);
        Check(pending.Accept(old[0], WireProtocol.Revision) == null, "duplicate key first chunk");
        Check(pending.Accept(old[1], WireProtocol.Revision) == null, "cross-chunk duplicate key refused");
        Console.WriteLine("BOSS_CHILDREN_WIRE PASS checks=" + checks);
    }
}
