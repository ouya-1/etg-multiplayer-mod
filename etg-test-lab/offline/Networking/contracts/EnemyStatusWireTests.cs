using System;
using EtgMultiplayer;

internal static class EnemyStatusWireTests
{
    static int cases;
    static byte[] Frame(int count)
    {
        byte[] b = new byte[8 + 17 * count];
        Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), b, 4);
        b[4]=0x8B; b[5]=219; b[6]=(byte)count; b[7]=WireProtocol.Revision;
        int[] colliders = {-1, 0, Int32.MaxValue};
        for(int i=0;i<count;i++)
        {
            int p=8+17*i;
            for(int j=0;j<12;j++) b[p+j]=255; // duplicate IDs and unconstrained bytes
            Array.Copy(BitConverter.GetBytes(colliders[i%3]),0,b,p+12,4);
            b[p+16]=(byte)(i%3);
        }
        return b;
    }
    static void Check(byte[] source,bool expected,string name)
    {
        byte[] wrapped=new byte[source.Length+9];
        for(int i=0;i<wrapped.Length;i++) wrapped[i]=91;
        Array.Copy(source,0,wrapped,4,source.Length);
        byte[] old=(byte[])wrapped.Clone(), original=(byte[])source.Clone();
        if(EnemyStatusWire.Validate(new PacketSlice(source))!=expected ||
           EnemyStatusWire.Validate(new PacketSlice(wrapped,4,source.Length))!=expected) throw new Exception(name);
        for(int i=0;i<wrapped.Length;i++) if(wrapped[i]!=old[i]) throw new Exception("mutated slice "+name);
        for(int i=0;i<source.Length;i++) if(source[i]!=original[i]) throw new Exception("mutated whole "+name);
        cases++;
    }
    public static void Main()
    {
        foreach(int n in new int[]{0,1,59,60,61,68}) Check(Frame(n),n<=60,"count "+n);
        for(int n=0;n<8;n++) Check(new byte[n],false,"short "+n);
        byte[] b=Frame(1);
        foreach(int pos in new int[]{0,4,6,7}) {b[pos]^=1; Check(b,false,"header "+pos); b[pos]^=1;}
        Array.Resize(ref b,24); Check(b,false,"truncated");
        Array.Resize(ref b,26); Check(b,false,"tail");
        b=Frame(60); int p=b.Length-17;
        Array.Copy(BitConverter.GetBytes(-2),0,b,p+12,4); Check(b,false,"last collider");
        Array.Copy(BitConverter.GetBytes(-1),0,b,p+12,4);
        foreach(byte k in new byte[]{3,255}) {b[p+16]=k;Check(b,false,"last elite "+k);}
        b[p+16]=2;
        byte[] padded=new byte[b.Length+6];Array.Copy(b,0,padded,3,b.Length);
        PacketSlice slice=new PacketSlice(padded,3,b.Length);
        for(int i=0;i<2000;i++) if(!EnemyStatusWire.Validate(slice))throw new Exception("warm");
        var meter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
        if(meter==null) throw new Exception("allocation counter unavailable");
        var counter=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),meter);
        counter(); long before=counter(); int accepted=0;
        for(int i=0;i<10000;i++) if(EnemyStatusWire.Validate(slice)) accepted++;
        long delta=counter()-before;
        if(accepted!=10000 || delta!=0) throw new Exception("accepted="+accepted+" allocated="+delta);
        Console.WriteLine("EnemyStatusWire PASS cases="+cases+" warmAccepted="+accepted+" allocatedBytes="+delta);
    }
}
