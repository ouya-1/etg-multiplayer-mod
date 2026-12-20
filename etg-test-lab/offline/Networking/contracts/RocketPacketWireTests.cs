using System;
using EtgMultiplayer;

internal static class RocketPacketWireTests
{
    static byte[] Bytes(int op, int n, int g, int length, int offset, byte revision)
    {
        byte[] data = new byte[offset + Math.Max(80, length) + 9];
        // No identity, phase, flags, text, or sequence validation belongs to framing.
        for (int i = 0; i < data.Length; ++i) data[i] = 0xEE;
        data[offset + 4] = (byte)op; data[offset + 7] = revision;
        data[offset + 68] = (byte)n; data[offset + 69] = (byte)(n >> 8);
        data[offset + 70] = (byte)g; data[offset + 71] = (byte)(g >> 8);
        return data;
    }
    public static int Main()
    {
        int cases = 0;
        foreach (int op in new int[] { 0x71, 0x72 })
        foreach (int off in new int[] { 0, 17 })
        foreach (int n in new int[] { 0, 1, 96, 97, 257 })
        foreach (int g in new int[] { 0, 32, 16, 64, 256 })
        foreach (int len in new int[] { 0, 79, 80+n+g-1, 80+n+g, 80+n+g+1 })
        foreach (byte rev in new byte[] { 254, 255 })
        {
            byte[] data = Bytes(op, n, g, len, off, rev);
            bool expected = (n==1 || n==96) && (g==0 || g==32) && rev==255 && len==80+n+g;
            bool actual = RocketPacketWire.IsComplete(new PacketSlice(data,off,len), WireProtocol.Revision);
            if (actual!=expected) throw new Exception(string.Format("op={0:X2} off={1} n={2} g={3} len={4} rev={5}",op,off,n,g,len,rev));
            ++cases;
        }
        PacketSlice view = new PacketSlice(Bytes(0x72,96,32,208,17,255),17,208);
        int accepted=0;
        for (int i=0;i<8192;++i) if (RocketPacketWire.IsComplete(view,WireProtocol.Revision)) ++accepted;
        long before=GC.GetAllocatedBytesForCurrentThread();
        for (int i=0;i<65536;++i) if (RocketPacketWire.IsComplete(view,WireProtocol.Revision)) ++accepted;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        if (accepted!=73728 || bytes!=0) throw new Exception("hot count/allocation: "+accepted+"/"+bytes);
        Console.WriteLine("Rocket packet wire PASS: {0} byte cases, offsets 0/17, hot=65536, bytes={1}",cases,bytes);
        return 0;
    }
}
