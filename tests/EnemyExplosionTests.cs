using System;
using System.Collections;
using EtgMultiplayer;

internal static class EnemyExplosionTests
{
    private static int count;
    private static void Check(bool ok, string name)
    { if (!ok) throw new Exception("FAIL " + name); count++; Console.WriteLine("PASS " + name); }
    private static EnemyExplosionWire.Frame Frame(uint id, byte kind)
    { return new EnemyExplosionWire.Frame { Sequence=id, Kind=kind, Enemy=new Guid("c0260c286c8d4538a697c5bf24976ccf"),
        RoomX=13, RoomY=42, CreatedMs=100, SentMs=110, Fps=20, X=12.5f, ScaleX=-1 }; }
    private static string active;
    private sealed class Source : IEnumerator, IDisposable
    {
        public bool fail, disposed; public object Current { get { return null; } }
        public bool MoveNext() { Check(active=="source", "native resume scoped"); if(fail) throw new InvalidOperationException("native"); return true; }
        public void Reset() { throw new NotSupportedException(); }
        public void Dispose() { Check(active=="source", "native disposal scoped"); disposed=true; }
    }
    public static int Main()
    {
        try
        {
            uint age; var f=Frame(1,EnemyExplosionWire.Warning); EnemyExplosionWire.Frame decoded;
            byte[] packet=EnemyExplosionWire.Encode(f,96);
            Check(EnemyExplosionWire.TryRead(packet,96,out decoded) && decoded.Enemy==f.Enemy
                && decoded.RoomY==42 && decoded.ScaleX==-1 && decoded.X==12.5f, "wire roundtrip");
            Check(!EnemyExplosionWire.Valid(packet,95), "mixed revision rejected");
            byte[] shortPacket=new byte[packet.Length-1]; Array.Copy(packet,shortPacket,shortPacket.Length);
            Check(!EnemyExplosionWire.Valid(shortPacket,96), "truncated rejected");
            packet[35]=2; Check(!EnemyExplosionWire.Valid(packet,96), "noncanonical boolean rejected");
            f.X=float.NaN; Check(!EnemyExplosionWire.ValidFrame(f), "NaN rejected"); f.X=1;
            f.RoomX=int.MinValue; Check(!EnemyExplosionWire.ValidFrame(f), "room overflow rejected"); f.RoomX=13;
            f.Fps=0; Check(!EnemyExplosionWire.ValidFrame(f), "warning zero fps rejected"); f.Fps=20;
            var replay=new EnemyExplosionWire.Replay();
            Check(replay.Accept(f,1010,out age) && age==10, "first receive age uses sender duration");
            Check(!replay.Accept(f,1020,out age), "duplicate suppressed");
            var end=Frame(3,EnemyExplosionWire.End); end.Target=2;
            Check(replay.Accept(end,1010,out age), "end before start consumed");
            Check(!replay.Accept(Frame(2,EnemyExplosionWire.Warning),1020,out age), "late warning never revives ended view");
            var newer=Frame(5000,EnemyExplosionWire.Blast); Check(replay.Accept(newer,1010,out age), "new sequence");
            Check(!replay.Accept(Frame(4,EnemyExplosionWire.Blast),1010,out age), "outside replay window rejected");
            replay.Clear(); var pulse=new EnemyExplosionWire.Frame{Kind=0,CreatedMs=100,SentMs=100};
            Check(!replay.Accept(pulse,1000,out age), "clock pulse never renders");
            var stale=Frame(1,EnemyExplosionWire.Blast);
            Check(!replay.Accept(stale,2000,out age) && age>800, "late packet rejected against clock anchor");
            Check(!replay.Accept(stale,1010,out age), "expired consumption prevents replay");
            replay.Clear(); var wrapped=Frame(uint.MaxValue,EnemyExplosionWire.Blast);
            wrapped.CreatedMs=uint.MaxValue-10; wrapped.SentMs=5;
            Check(replay.Accept(wrapped,100,out age) && age==16, "tick wrap handled");
            var next=Frame(1,EnemyExplosionWire.Blast); next.CreatedMs=6;next.SentMs=8;
            Check(replay.Accept(next,103,out age), "sequence wrap handled");
            var src=new Source(); active="outer"; int observed=0;
            var iterator=new ScopedNativeIterator<string>(src,"source",delegate{return active;},delegate(string s){active=s;},delegate(string s){Check(active=="source","observer scoped");observed++;});
            iterator.MoveNext(); Check(active=="outer" && observed==1,"normal restore");
            src.fail=true;
            try { iterator.MoveNext(); throw new Exception("native exception lost"); }
            catch(InvalidOperationException e) { Check(e.Message=="native" && active=="outer", "native exception preserved and scope restored"); }
            iterator.Dispose(); Check(src.disposed && active=="outer", "disposal restore");
            src.fail=false;
            var failing=new ScopedNativeIterator<string>(src,"source",delegate{return active;},delegate(string s){active=s;},delegate(string s){throw new ApplicationException("observer");});
            try { failing.MoveNext(); throw new Exception("observer exception lost"); }
            catch(ApplicationException) { Check(active=="outer", "observer failure restores scope"); }
            Console.WriteLine("ENEMY-EXPLOSION-REGRESSION PASS checks="+count); return 0;
        }
        catch(Exception e) { Console.WriteLine(e); return 1; }
    }
}
