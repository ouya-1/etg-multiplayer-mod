using System;
using EtgMultiplayer;

public static class RoomLightingWireTests
{
    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + name);
    }
    private static byte[] Packet(uint seq, byte flags)
    {
        return RoomLightingWire.Encode(WireProtocol.Revision, seq, 64, 82, flags,
            new float[] { 0.10f, 7.25f, 4.25f, 0f, 1f, 1f, 1f, 1f });
    }
    public static int Main()
    {
        byte rev = WireProtocol.Revision;
        byte[] p = Packet(1, 7);
        Check(RoomLightingWire.Valid(p, rev), "R84 dark plateau");
        Check(BitConverter.ToSingle(p, 20) == 0.10f && BitConverter.ToSingle(p, 28) == 4.25f,
            "native values retained");
        float[] lighting = { .25f, 31.5f, 6.75f, .5f, .125f, .375f, .625f, .875f };
        byte[] sampled = RoomLightingWire.Encode(rev, 2, 64, 82, 7, lighting);
        for (int i = 0; i < lighting.Length; i++)
        {
            float original = lighting[i];
            lighting[i] = 0f;
            Check(BitConverter.ToSingle(sampled, 20 + i * 4) == original, "sampled light field " + i);
        }
        Check(RoomLightingWire.Valid(Packet(1, 5), rev), "brightening tail can retain ownership");
        Check(RoomLightingWire.Valid(Packet(1, 4), rev), "release can retain native player light");
        Check(Packet(0, 7) == null && Packet(1, 2) == null && Packet(1, 8) == null,
            "invalid sequence and flags rejected");
        Check(!RoomLightingWire.Valid(null, rev) && !RoomLightingWire.Valid(new byte[51], rev)
            && !RoomLightingWire.Valid(new byte[53], rev), "exact length");
        Check(!RoomLightingWire.Valid(p, (byte)(rev + 1)), "revision mismatch");
        foreach (int at in new int[] { 0, 4, 6 })
        {
            byte[] bad = (byte[])p.Clone(); bad[at] ^= 0x80;
            Check(!RoomLightingWire.Valid(bad, rev), "invalid header " + at);
        }
        foreach (int at in new int[] { 12, 16 })
            foreach (int value in new int[] { -1, 10001 })
            {
                byte[] bad = (byte[])p.Clone();
                Array.Copy(BitConverter.GetBytes(value), 0, bad, at, 4);
                Check(!RoomLightingWire.Valid(bad, rev), "invalid room " + at + "/" + value);
            }
        for (int at = 20; at < RoomLightingWire.Size; at += 4)
            foreach (float value in new float[] { float.NaN, float.PositiveInfinity,
                float.NegativeInfinity, -0.01f, 129f })
            {
                byte[] bad = (byte[])p.Clone();
                Array.Copy(BitConverter.GetBytes(value), 0, bad, at, 4);
                Check(!RoomLightingWire.Valid(bad, rev), "invalid light " + at + "/" + value);
            }
        for (int i = 0; i < 8; i++)
        {
            float limit = i == 1 ? 128f : i == 2 ? 64f : i < 4 ? 8f : 16f;
            byte[] boundary = (byte[])p.Clone();
            Array.Copy(BitConverter.GetBytes(limit), 0, boundary, 20 + i * 4, 4);
            Check(RoomLightingWire.Valid(boundary, rev), "inclusive light bound " + i);
            Array.Copy(BitConverter.GetBytes(limit + 0.01f), 0, boundary, 20 + i * 4, 4);
            Check(!RoomLightingWire.Valid(boundary, rev), "per-field light bound " + i);
        }
        Check(RoomLightingWire.Encode(rev, 1, 64, 82, 1, null) == null
            && RoomLightingWire.Encode(rev, 1, 64, 82, 1, new float[7]) == null, "value count");
        var stream = new RoomLightingStream(64, 82);
        byte[] output;
        Check(!stream.TryGet(0f, out output), "no frame before receipt");
        Check(stream.Accept(p, rev, 1f), "first dark frame");
        p[20] ^= 0x80;
        Check(stream.TryGet(1f, out output) && BitConverter.ToSingle(output, 20) == 0.10f,
            "ingress buffer cannot mutate state");
        byte[] second;
        Check(stream.TryGet(1.5f, out second)
            && object.ReferenceEquals(output, second)
            && BitConverter.ToSingle(second, 20) == 0.10f
            && second[5] == 7,
            "repeated TryGet borrows same snapshot without reallocating");
        Check(!stream.Accept(Packet(1, 7), rev, 2f), "duplicate cannot extend lease");
        byte[] expired;
        Check(!stream.TryGet(3f, out expired) && expired == null, "expired snapshot unavailable");
        Check(!stream.Accept(Packet(1, 7), rev, 4f), "expired high water retained");
        Check(stream.Accept(Packet(3, 4), rev, 4f), "release repairs lost brightening");
        byte[] replaced;
        Check(stream.TryGet(4f, out replaced) && replaced[5] == 4
            && !object.ReferenceEquals(output, replaced)
            && output[5] == 7,
            "terminal values retained and new accept replaces buffer");
        Check(!stream.Accept(Packet(2, 7), rev, 5f), "reordered dark cannot undo release");
        Check(!stream.Accept(Packet(4, 7), rev, 3f), "clock rollback rejected");
        Check(stream.Accept(Packet(4, 7), rev, 5f), "new attack after release");
        Check(!new RoomLightingStream(65, 82).Accept(Packet(4, 7), rev, 5f)
            && !new RoomLightingStream(64, 83).Accept(Packet(4, 7), rev, 5f), "foreign room");
        foreach (float now in new float[] { -1f, float.NaN, float.PositiveInfinity })
        {
            Check(!stream.Accept(Packet(5, 7), rev, now), "invalid receive time");
            Check(!stream.TryGet(now, out output), "invalid render time");
        }
        var wrap = new RoomLightingStream(64, 82);
        Check(wrap.Accept(Packet(uint.MaxValue, 7), rev, 1f)
            && wrap.Accept(Packet(1, 4), rev, 2f), "sequence wrap skips zero");
        Check(!wrap.Accept(Packet(uint.MaxValue, 7), rev, 3f), "pre-wrap replay rejected");
        Console.WriteLine("PASS room lighting wire checks=" + checks + " nativeUnityExecution=False");
        return 0;
    }
}
