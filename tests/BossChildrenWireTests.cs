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
        p[4] = BossChildrenWire.MsgBossChildren; p[6] = (byte)count; p[7] = WireProtocol.Revision; p[8] = 1;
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
        foreach (int offset in new int[] { 0, 4, 5, 7, 14, 15 })
        {
            byte[] p = BossChildrenWire.Split(Packet(1))[0]; p[offset]++;
            Check(!Valid(p), "header/reserved " + offset);
        }
        byte[] badMaterialFlag = BossChildrenWire.Split(Packet(1))[0]; badMaterialFlag[27] = 2;
        Check(!Valid(badMaterialFlag), "unknown material flags");
        byte[] data = BossChildrenWire.Split(Packet(1))[0]; data[26] = 16;
        Check(!Valid(data), "unknown flags");
        data = BossChildrenWire.Split(Packet(1))[0]; data[8] = 0;
        Check(!Valid(data), "zero sequence");
        data = BossChildrenWire.Split(Packet(2))[0]; data[16 + BossChildrenWire.RecordSize] = 0;
        Check(!Valid(data), "duplicate paths");
        data = BossChildrenWire.Split(Packet(1))[0]; data[6] = 0;
        Check(!Valid(data), "tail");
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
        byte[] previousLayout = new byte[16 + 44];
        Array.Copy(data, previousLayout, previousLayout.Length);
        Check(!Valid(previousLayout), "old record layout refused");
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
