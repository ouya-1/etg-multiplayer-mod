using System;
using EtgMultiplayer;
internal static class StatueEyeWireTests
{
    private static int checks;
    private static void Check(bool value, string label)
    { if (!value) throw new Exception(label); checks++; Console.WriteLine("PASS " + label); }
    public static int Main()
    {
        try
        {
            var frame = new BeholsterChargeWire.Frame { Enemy=51, Sequence=1,
                Sprites=new [] { new BeholsterChargeWire.Sprite {Id=1, Collection=123, Kind=1, Frame=48, X=11, Y=12} } };
            byte[] data=StatueEyeWire.Encode(frame,97); BeholsterChargeWire.Frame decoded;
            Check(data[4]==0xB6 && StatueEyeWire.TryRead(data,97,out decoded) && decoded.Sprites[0].Frame==48,"eye opcode roundtrip");
            Check(!BeholsterChargeWire.Valid(data,97),"charge path rejects eyes");
            byte[] charge=BeholsterChargeWire.Encode(frame,97);
            Check(!StatueEyeWire.Valid(charge,97),"eye path rejects charge");
            Check(!StatueEyeWire.Valid(data,96),"mixed revision rejected");
            byte saved=data[4]; StatueEyeWire.Valid(data,97); Check(data[4]==saved,"parser never mutates received packet");
            frame.Sprites[0].Kind=2; Check(StatueEyeWire.Encode(frame,97)==null,"combat kind rejected"); frame.Sprites[0].Kind=1;
            frame.Sprites[0].X=float.NaN; Check(StatueEyeWire.Encode(frame,97)==null,"NaN rejected"); frame.Sprites[0].X=11;
            var replay=new BeholsterChargeWire.Replay();
            Check(replay.Accept(frame,1,false),"first intro frame");
            Check(!replay.Accept(frame,1.1f,false),"duplicate rejected");
            frame=new BeholsterChargeWire.Frame {Enemy=51,Sequence=2};
            Check(replay.Accept(frame,1.2f,false),"empty end frame removes sprites");
            Check(!BeholsterChargeWire.Fresh(1,2),"stale expires");
            frame.Sequence=3; Check(!replay.Accept(frame,2,true),"tombstone rejected");
            byte[] reserved=(byte[])data.Clone(); reserved[15]=1;
            Check(!StatueEyeWire.Valid(reserved,97),"reserved byte rejected");
            Console.WriteLine("STATUE-EYE-WIRE PASS checks="+checks+" (offline only)"); return 0;
        }
        catch(Exception e) {Console.WriteLine("FAIL "+e);return 1;}
    }
}
