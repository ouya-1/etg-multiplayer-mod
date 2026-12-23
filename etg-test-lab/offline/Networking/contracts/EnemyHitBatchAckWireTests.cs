using System;
using EtgMultiplayer;

internal static class EnemyHitBatchAckWireTests
{
    static int checks;
    static void Check(bool ok, string label)
    {
        ++checks;
        if (!ok) throw new Exception(label);
    }
    static byte[] Packet(int n)
    {
        byte[] b = new byte[8 + 14*n];
        b[0]=0x45; b[1]=0x54; b[2]=0x47; b[3]=0x4d; b[4]=0x3a; b[6]=(byte)n; b[7]=255;
        for (int i=0;i<n;++i) {
            int p=8+14*i;
            b[p]=(byte)(i+1);
            BitConverter.GetBytes(-2.5f).CopyTo(b,p+4);
            BitConverter.GetBytes(float.MaxValue).CopyTo(b,p+8);
            b[p+12]=0xf1; b[p+13]=0xff;
        }
        return b;
    }
    static void Case(byte[] b, bool expected)
    {
        foreach(int layout in new int[]{0,1,2}) {
            int off=layout==2?17:0, tail=layout==0?0:11;
            byte[] buf=new byte[off+b.Length+tail];
            for(int i=0;i<buf.Length;i++) buf[i]=0xaf;
            Buffer.BlockCopy(b,0,buf,off,b.Length);
            byte[] old=(byte[])buf.Clone();
            Check(EnemyHitBatchAckWire.ValidRange(buf,off,b.Length)==expected,"layout "+layout+" length "+b.Length);
            for(int i=0;i<buf.Length;i++) if(old[i]!=buf[i]) throw new Exception("input modified");
        }
    }
    public static int Main()
    {
        foreach(int n in new int[]{0,1,64,65}) Case(Packet(n),n==1||n==64);
        foreach(int record in new int[]{0,63}) {
            byte[] z=Packet(64); int p=8+14*record; z[p]=0; Case(z,false);
            // Sequence is the full little-endian UInt32; record tail bytes carry no gate.
            z[p+3]=0x80; z[p+12]=z[p+13]=0; Case(z,true);
            z[p+12]=z[p+13]=0xff; Case(z,true);
            foreach(int k in new int[]{4,8}) foreach(float f in new float[]{0f,-float.MaxValue,float.NaN,float.PositiveInfinity,float.NegativeInfinity}) {
                z=Packet(64); BitConverter.GetBytes(f).CopyTo(z,p+k);
                Case(z,!float.IsNaN(f)&&!float.IsInfinity(f));
            }
        }
        foreach(int h in new int[]{0,4,5,6,7}) {byte[] z=Packet(1); z[h]^=1; Case(z,false);}
        byte[] d=Packet(1); Array.Resize(ref d,21); Case(d,false);
        d=Packet(1); Array.Resize(ref d,23); Case(d,false);
        Check(!EnemyHitBatchAckWire.ValidRange(null,0,0),"null");
        Check(!EnemyHitBatchAckWire.ValidRange(d,-1,22),"negative offset");
        Check(!EnemyHitBatchAckWire.ValidRange(d,Int32.MaxValue,22),"oversize offset");
        Check(!EnemyHitBatchAckWire.ValidRange(d,0,Int32.MaxValue),"oversize length");
        d=Packet(64); int accepted=0;
        for(int i=0;i<8192;i++) if(EnemyHitBatchAckWire.ValidRange(d,0,d.Length)) ++accepted;
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<65536;i++) if(EnemyHitBatchAckWire.ValidRange(d,0,d.Length)) ++accepted;
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(accepted==73728 && bytes==0,"hot calls or allocation");
        Console.WriteLine("ACK wire PASS checks={0}, layouts=whole/0+tail/17, hot=65536, bytes={1}",checks,bytes);
        return 0;
    }
}
