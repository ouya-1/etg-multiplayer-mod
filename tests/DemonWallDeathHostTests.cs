using System;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public void WallHostPeer(int id, int slot = 1, float age = 0)
        { peers[new PeerHandle { id = id }] = new Peer { assignedSlot = slot, lastRx = age }; }
        public void WallHostRemove(int id) { peers.Remove(new PeerHandle { id = id }); }
        public void WallHostTick() { TickDemonWallDeathSender(); }
        public void WallHostFrame(float now, bool spent = false, bool finish = true)
        {
            Time.unscaledTime = Time.realtimeSinceStartup = now;
            workGovernor.BeginFrame(now * 1000.0);
            if (spent) {
                workGovernor.Enter(FrameWorkGovernor.PhaseControl, now * 1000.0 - 10);
                workGovernor.Exit(now * 1000.0);
            }
            WallHostTick();
            if (finish) workGovernor.EndFrame(Time.realtimeSinceStartup * 1000.0, 16);
        }
        public bool WallHostReserve() { double e,s; return ReserveDemonWallSendWork(out e,out s); }
        public int WallSendErrors { get { return demonWallSendErrors; } }
        public float WallSendClock { get { return demonWallSendClock; } }
        public long WallAdapterPackets { get { return demonWallAdapterPackets; } }
        public long WallAdapterBytes { get { return demonWallAdapterBytes; } }
        public byte[] WallCached(int id) { return demonWallDeathCaptures[id].packet; }
        public float WallUpdated(int id) { return demonWallDeathCaptures[id].updatedAt; }
        public bool WallSendReleased { get {
            return demonWallSendOrder.Count == 0 && demonWallSendPeers.All(x => !x.IsValid)
                && demonWallNextPeers.All(x => !x.IsValid) && !demonWallSentFrame && demonWallSendClock == -1;
        } }
        public bool WallResourcesReleased(int id) {
            return demonWallDeathCaptures[id].resources == null && demonWallDeathCaptures[id].materialKey == null;
        }
    }
}
public static partial class DemonWallDeathTests
{
    private static EtgMultiplayerPlugin WallSending(out Fixture f)
    {
        var h = Host(); f = new Fixture(); h.Enroll(7, f.actor); h.WallHostPeer(1);
        h.Begin(f.death); h.Frame(1); return h;
    }
    private static DemonWallDeathWire.Frame WallSent(EtgMultiplayerPlugin h, int at = -1)
    {
        DemonWallDeathWire.Frame f;
        if (at < 0) at = h.sentWall.Count - 1;
        return at >= 0 && at < h.sentWall.Count
            && DemonWallDeathWire.TryRead(h.sentWall[at], WireProtocol.Revision, out f) ? f : null;
    }
    private static bool WallHasParts(EtgMultiplayerPlugin h, int at = -1)
    {
        var frame = WallSent(h, at);
        return frame != null && !frame.Ended && frame.Parts != null && frame.Parts.Length == 7;
    }
    private static void WallHostCases()
    {
        Fixture f; var h = WallSending(out f);
        h.WallHostFrame(1.01f);
        var frame = WallSent(h);
        Check(frame != null && frame.Enemy == 7 && frame.Sequence == 1 && !frame.Ended
            && frame.Parts[5].SpriteId == 5 && frame.Parts.Take(6).All(p => p.MaterialKey == 1)
            && !frame.Parts[6].Present && frame.Parts[6].MaterialKey == 0,
            "host actual capture and material roundtrip");
        Check(h.WallAdapterPackets == 1 && h.WallAdapterBytes == DemonWallDeathWire.FrameSize
            && h.workGovernor.WorkGranted(FrameWorkGovernor.WorkClassBulk) == 2,
            "host encoding and send reserve actual governor");
        h.WallHostFrame(1.02f); Check(h.sentWall.Count == 1, "host same sample sent once");
        var first = h.sentWall.FirstOrDefault();
        f.sprites[0].spriteId = 41; h.Frame(1.06f); h.WallHostFrame(1.07f);
        Check(WallHasParts(h) && WallHasParts(h,0) && WallSent(h).Parts[0].SpriteId == 41
            && !ReferenceEquals(first,h.sentWall.LastOrDefault()) && WallSent(h,0).Parts[0].SpriteId == 0,
            "host borrowed sample encoding owned");
        h.Forget(7); U.Destroy(f.actor); U.Destroy(f.death); f.sprites[0].spriteId = 42;
        h.Frame(30); h.WallHostFrame(30.01f);
        Check(WallHasParts(h) && WallSent(h).Parts[0].SpriteId == 42,
            "host material resolver survives native actor removal");
        U.Destroy(f.root); h.Frame(31); h.WallHostFrame(31.01f);
        Check(WallSent(h) != null && WallSent(h).Ended && h.Released(7) && h.WallResourcesReleased(7)
            && h.WallUpdated(7) == 31, "host end uses actual terminal clock and releases resources");

        foreach (SendResult result in new[] {SendResult.WouldBlock, SendResult.NotConnected, SendResult.Dropped,
            SendResult.Failed, SendResult.BufferConsumed, SendResult.InvalidPacket}) {
            h = WallSending(out f); h.adapter = (p,b) => result;
            h.WallHostFrame(1.01f, false, false); h.WallHostTick();
            Check(h.sentWall.Count == 1 && h.WallAdapterPackets == 0, "host receipt and once per frame " + result);
            h.workGovernor.EndFrame(1010,16);
            first = h.sentWall.FirstOrDefault(); h.adapter = null; h.WallHostFrame(1.02f);
            Check(h.sentWall.Count == 2 && ReferenceEquals(first,h.sentWall.LastOrDefault())
                && h.WallAdapterPackets == 1, "host failed receipt retains exact packet " + result);
        }
        h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.01f);
        f.sprites[0].spriteId = 23; h.Frame(1.06f); h.adapter = null; h.WallHostFrame(1.07f);
        Check(WallHasParts(h) && WallSent(h).Sequence == 2 && WallSent(h).Parts[0].SpriteId == 23,
            "host latest single packet supersedes backpressure");
        h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.19f);
        h.WallHostFrame(1.201f);
        Check(h.sentWall.Count == 1 && h.WallCached(7) == null, "host deadline uses sample not encode clock");
        h = WallSending(out f); h.WallHostFrame(1.21f);
        Check(h.sentWall.Count == 0 && h.WallCached(7) == null, "host stale sample never encoded");

        h = WallSending(out f); h.WallHostFrame(1.01f,true);
        Check(h.sentWall.Count == 0 && h.WallCached(7) == null
            && h.workGovernor.WorkDeferredCount(FrameWorkGovernor.WorkClassBulk) > 0, "host budget defers encoding");
        h.WallHostFrame(1.02f); Check(h.WallAdapterPackets == 1, "host deferred sample resumes");
        h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.01f);
        h.WallHostFrame(1.02f,true);
        Check(h.sentWall.Count == 1, "host budget defers cached send");
        h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.01f);
        h.WallHostFrame(1.02f);
        Check(h.sentWall.Count==2,"host cached failure attempted once per frame");
        h.Frame(1.20f); h.adapter=null; h.WallHostFrame(1.201f);
        Check(h.sentWall.Count==3 && WallSent(h)!=null && WallSent(h).Sequence==2,
            "host new sample cannot renew cached deadline");
        h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.01f);
        h.Frame(1.06f); h.adapter=null;
        try { Time.readStep=.00006f; h.WallHostFrame(1.07f); }
        finally { Time.readStep=0; }
        Check(h.sentWall.Count==2 && WallSent(h)!=null && WallSent(h).Sequence==1,
            "host pending packet precedes newer encoding");
        h.WallHostFrame(1.08f);
        Check(h.sentWall.Count==3 && WallSent(h)!=null && WallSent(h).Sequence==2,
            "host cached receipt cannot consume newer sample");
        h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.01f);
        U.Destroy(f.root); h.Frame(1.06f); h.adapter=null;
        h.WallHostFrame(1.07f);
        Check(h.sentWall.Count==2 && WallSent(h)!=null && WallSent(h).Ended,
            "host terminal cancels unsent live packet");
        h = Host(); h.workGovernor.BeginFrame(1000); h.workGovernor.Enter(FrameWorkGovernor.PhaseControl,1000);
        Time.realtimeSinceStartup = 1.01f;
        Check(!h.WallHostReserve(), "host reservation measures open phase milliseconds");
        h.workGovernor.EndFrame(1010,16);

        for (int i=0;i<14;i++) {
            h = WallSending(out f); h.adapter = (p,b) => SendResult.WouldBlock; h.WallHostFrame(1.01f);
            if (i==0) h.IsClient=true; if (i==1) h.hosting=false; if (i==2) h.sessionStarted=false;
            if (i==3) h.ready=false; if (i==4) GameManager.Instance=null;
            if (i==5) GameManager.Instance.IsLoadingLevel=true; if (i==6) GameManager.Instance.Dungeon=null;
            if (i==7) h.sessionEpoch=0; if (i==8) h.wireSessionId=Guid.Empty;
            if (i==9) h.sessionEpoch++; if (i==10) h.wireSessionId=Guid.NewGuid();
            if (i==11) h.hostFloorCounter++; if (i==12) GameManager.Instance.Dungeon=new Dungeonator.Dungeon();
            if (i==13) U.Destroy(GameManager.Instance.Dungeon);
            h.WallHostFrame(1.02f);
            Check(h.Count==0 && h.sentWall.Count==1 && h.WallAdapterPackets==0, "host scope cannot rewrap stale packet " + i);
        }
        foreach (float now in new[] {-1,float.NaN,float.PositiveInfinity,float.NegativeInfinity,.5f}) {
            h=WallSending(out f); h.WallHostFrame(1.01f); h.WallHostFrame(now);
            Check(h.sentWall.Count==1 && h.WallSendClock==1.01f, "host invalid clock " + now);
        }
        for (int i=0;i<4;i++) {
            h=WallSending(out f);
            h.WallHostPeer(1,i==0?0:i==1?4:1,i==2?8:0);
            if (i==3) { h.WallHostRemove(1); h.WallHostPeer(0); }
            h.WallHostFrame(1.01f);
            Check(h.sentWall.Count==0 && h.WallCached(7)==null,"host peer admission " + i);
        }
        h=WallSending(out f); h.WallHostPeer(2,2); h.WallHostPeer(3,3);
        h.adapter=(p,b)=>p.id==2?SendResult.WouldBlock:SendResult.Sent; h.WallHostFrame(1.01f);
        Check(h.sentWall.Count==3 && h.WallAdapterPackets==2,"host independent three peer receipts");
        h.adapter=null; h.WallHostFrame(1.02f);
        Check(h.sentWall.Count==4 && h.sentWallPeers.Last().id==2,"host retries only unsent peer");
        h.WallHostRemove(2); h.WallHostPeer(4,2); h.WallHostFrame(1.03f);
        Check(h.sentWall.Count==5 && h.sentWallPeers.Last().id==4,"host replaced peer gets current sample");
        h.Clear();
        Check(h.WallSendReleased && h.WallAdapterPackets==0 && h.WallSendErrors==0,"host clear releases send state");

        h=WallSending(out f); h.WallHostPeer(2,2); h.WallHostPeer(3,3);
        h.adapter=(p,b)=> { Time.realtimeSinceStartup+=.01f; throw new InvalidOperationException("adapter"); };
        h.WallHostFrame(1.01f);
        Check(h.sentWall.Count==1 && h.WallSendErrors==1 && h.WallAdapterPackets==0
            && Math.Abs(h.workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBulk)
                - (.01*.75+FrameWorkGovernor.BulkSoftShareMs*.25)) < .000001,
            "host exception settles measured milliseconds");
        for(int i=0;i<10;i++) h.WallHostFrame(1.02f+i*.001f);
        Check(h.messages.Count==8 && h.WallSendErrors>8,"host errors bounded");

        // 原生 HealthHaver.FlashOnHit（HealthHaver.cs:1123）读 renderer.material，Unity 会克隆出
        // 一份无表身份的 "(Instance)"。它不再关闭通道，而是按 sprite 定义的槽位继续发；
        // 真正的拒绝（表外集合）仍由 DemonWallDeathVisualTests 的 foreign collection/part bounds 覆盖。
        h=WallSending(out f); f.sprites[0].renderer.sharedMaterial=new Material(); h.Frame(1.06f);
        h.WallHostFrame(1.07f);
        Check(h.WallSendErrors==0 && WallHasParts(h) && WallSent(h).Parts[0].MaterialKey==1,
            "host cloned material keeps the authored slot instead of closing");
        h=WallSending(out f); h.WallHostFrame(1.01f); U.Destroy(f.root);
        Time.unscaledTime=1.02f; h.Frame(1.06f); h.WallHostFrame(1.07f);
        Check(h.sentWall.Count==2 && WallSent(h)!=null && WallSent(h).Ended,"host terminal replaces cached live packet");

        h=Host();
        for(int i=0;i<32;i++) { f=new Fixture(); h.Enroll(i,f.actor); h.Begin(f.death); }
        h.Frame(1); for(int i=1;i<=3;i++) h.WallHostPeer(i,i);
        h.WallHostFrame(1.01f);
        Check(h.sentWall.Count==32,"host hard packet limit");
        h.WallHostFrame(1.02f); h.WallHostFrame(1.03f);
        Check(h.sentWall.Count==96 && h.WallAdapterBytes==96L*DemonWallDeathWire.FrameSize,
            "host round robin reaches every bounded owner peer");
        h.Clear();

        h=WallSending(out f);
        int completed=0;
        var sustained = new DemonWallDeathReplay();
        h.adapter=(p,b)=> {
            DemonWallDeathWire.Frame sample;
            if (sustained.Receive(b,WireProtocol.Revision,Time.unscaledTime,out sample)) completed++;
            return SendResult.Sent;
        };
        try {
            Time.readStep=.00006f;
            for(int tick=0;tick<12;tick++) {
                float now=1.01f+tick*.06f;
                if(tick!=0) h.Frame(now-.01f);
                h.WallHostFrame(now);
            }
        }
        finally { Time.readStep=0; }
        Check(completed>=5 && h.WallSendErrors==0,"host sustained captures cannot starve queued sends");
        h.Clear();

        h=WallSending(out f);
        var gm=GameManager.Instance;
        var client=WallClient(); var replica=WallEnroll(client,7);
        GameManager.Instance=gm;
        gm.PrimaryPlayer=new PlayerController { CurrentRoom=gm.Dungeon.data.room };
        h.adapter=(p,b)=> { client.WallReceive(b,Time.unscaledTime); return SendResult.Sent; };
        h.WallHostFrame(1.01f); client.WallTick(1.01f);
        Check(WallViews().Length==0 && replica.root!=null,"host to client no preterminal view");
        client.WallTerminal(7,1.02f); client.WallTick(1.02f);
        Check(WallViews().Length==6 && client.WallErrors==0,"host capture through receiver to pure view");
        h.Forget(7); U.Destroy(f.actor); U.Destroy(f.death); h.Frame(2); h.WallHostFrame(2.01f); client.WallTick(2.01f);
        Check(WallViews().Length==6 && !client.WallClosed(7),"host retained corpse keeps receiver fresh");
        U.Destroy(f.root); h.Frame(3); h.WallHostFrame(3.01f); client.WallTick(3.01f);
        Check(WallViews().Length==0 && client.WallReleased(7),"host end retires client pure view");
        client.WallClear(); h.Clear();
    }
}
