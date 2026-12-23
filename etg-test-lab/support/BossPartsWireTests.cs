using System;
using EtgMultiplayer;

public static class BossPartsWireTests
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception(name);
    }

    private static byte[] Packet(int count)
    {
        byte[] p = new byte[BossPartsWire.HeaderSize + count * BossPartsWire.RecordSize];
        p[4] = BossPartsWire.MsgBossParts;
        p[6] = (byte)count;
        p[7] = WireProtocol.Revision;
        p[8] = 1;
        p[12] = 1;
        return p;
    }

    public static void Main()
    {
        Check(!BossPartsWire.Valid(null, WireProtocol.Revision), "null");
        Check(!BossPartsWire.Valid(new byte[15], WireProtocol.Revision), "short");
        for (int count = 0; count <= 32; count++)
            Check(BossPartsWire.Valid(Packet(count), WireProtocol.Revision), "complete body " + count);
        Check(!BossPartsWire.Valid(Packet(33), WireProtocol.Revision), "bounded body");
        byte[] p = Packet(1);
        Check(!BossPartsWire.Valid(p, (byte)(WireProtocol.Revision - 1)), "revision");
        p[6] = 2;
        Check(!BossPartsWire.Valid(p, WireProtocol.Revision), "truncated");
        p[6] = 0;
        Check(!BossPartsWire.Valid(p, WireProtocol.Revision), "tail");
        p = Packet(1); p[17] = 16;
        Check(!BossPartsWire.Valid(p, WireProtocol.Revision), "flags");
        p = Packet(1); p[8] = 0;
        Check(!BossPartsWire.Valid(p, WireProtocol.Revision), "sequence zero");
        p = Packet(1); p[12] = 0;
        Check(BossPartsWire.Valid(p, WireProtocol.Revision), "head zero is the first allocated enemy");
        p[12] = 255; p[13] = 255;
        Check(BossPartsWire.Valid(p, WireProtocol.Revision), "full enemy ID range");
        p = Packet(1); p[14] = 1;
        Check(!BossPartsWire.Valid(p, WireProtocol.Revision), "reserved");
        foreach (float invalid in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 10001f })
            for (int offset = 20; offset <= 40; offset += 4)
            {
                p = Packet(1);
                Array.Copy(BitConverter.GetBytes(invalid), 0, p, offset, 4);
                Check(!BossPartsWire.Valid(p, WireProtocol.Revision), "finite pose");
            }
        Console.WriteLine("BOSS_PARTS_WIRE PASS checks=" + checks);
    }
}
