#requires -Version 7
$ErrorActionPreference='Stop'
# Compile the production ledger, not a duplicated model of it. Native callbacks are fakes.
$p=Join-Path $PSScriptRoot '../../../src/Presentation/EtgMultiplayerAuthoredAudioPlayback.cs'
$text=[IO.File]::ReadAllText($p)
$a=$text.IndexOf('        internal sealed class ProjectileAudioLedger')
$b=$text.IndexOf('        // End Site7 ledger',$a)
if ($a -lt 0 -or $b -le $a) {throw 'Production ledger missing'}
$fixture=@'
public static class Test {
    static int n, calls; static List<uint> stopped=new List<uint>();
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);n++;}
    public static int Run(){
        var s=new ProjectileAudioLedger(3,-1); Action<uint> stop=id=>stopped.Add(id);
        Func<uint> post=delegate { return (uint)++calls; };
        uint big=0xfee12345;
        Check(!s.Post(1,big,7,1,true,post,stop),"unbound");
        Check(!s.Bind(4,big,7)&&!s.Bind(1,0,7)&&!s.Bind(1,big,0),"invalid identity");
        Check(s.Bind(1,big,7)&&s.Bind(1,big,7)&&!s.Bind(1,big,8),"stable full-width identity");
        Check(!s.Post(0,big,7,1,true,post,stop)&&!s.Post(1,big,8,1,true,post,stop),"wrong slot or generation");
        Check(s.Post(1,big,7,1,true,post,stop)&&!s.Post(1,big,7,1,true,post,stop)&&calls==1,"retransmit");
        Check(s.Post(1,big,7,2,true,post,stop)&&calls==2,"two real posts");
        Check(s.Post(1,big,7,3,false,post,stop),"destruction one-shot");
        Check(s.Bind(1,big+1,8)&&s.Post(1,big+1,8,1,true,post,stop),"other shot same gun");
        Check(s.Stop(1,big,7,2,stop)&&!s.Stop(1,big,7,2,stop)&&stopped.Count==1&&stopped[0]==2,"paired ID only");
        Check(!s.End(1,big,8,stop)&&s.End(1,big,7,stop)&&stopped.Count==2&&stopped[1]==1,"End stops remaining loop only");
        Check(!s.Bind(1,big,7)&&!s.Post(1,big,7,4,false,post,stop),"late post tombstone");
        Check(s.End(1,big+2,10,stop)&&!s.Bind(1,big+2,10),"End before bind");
        Check(!s.End(1,big+1,7,stop)&&stopped.Count==2,"old end cannot stop new borrow");
        Check(!s.Post(1,big+1,8,2,true,()=>0U,stop)&&!s.Stop(1,big+1,8,2,stop),"zero Wwise ID");
        s.Reset(stop); Check(stopped.Count==3&&stopped[2]==4,"disconnect remaining loop");
        Check(s.Bind(1,big,7),"scope reset");
        Check(s.Post(1,big,7,1,true,delegate{s.End(1,big,7,stop);return 71U;},stop)&&stopped[3]==71,"reentrant End");
        Check(s.Bind(2,37,4)&&s.Post(2,37,4,2,true,delegate{s.Stop(2,37,4,2,stop);return 72U;},stop)&&stopped[4]==72,"reentrant Stop");
        Check(s.End(0,1,1,stop)&&s.End(0,2049,2,stop)&&s.End(0,1,1,stop)&&!s.Bind(0,2049,2)&&!s.Bind(0,1,1),"late tombstone collision");
        Check(!s.Bind(3,16,2)&&!s.End(3,16,2,stop),"source echo");
        var up=new ProjectileAudioLedger(0,2);
        Check(!up.Bind(0,10,1)&&!up.Bind(1,10,1)&&up.Bind(2,10,1)&&!up.End(1,10,1,stop),"authenticated endpoint");
        Check(up.Post(2,10,1,99,false,post,stop)&&up.Post(2,10,1,97,false,post,stop)&&!up.Post(2,10,1,97,false,post,stop),"out-of-order distinct vs replay");
        Check(!up.Post(2,10,1,20,false,post,stop),"outside replay window");
        Check(up.End(2,10,1,stop)&&stopped.Count==5,"one-shots finish naturally");
        return n;
    }
}
'@
$wire=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs'))
$impact=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Networking/EtgMultiplayerAuthoredAudioPlayerImpactWire.cs'))
$i=$impact.IndexOf('        private static bool IsTokenChar')
$j=$impact.IndexOf('        internal static string BuildEventName',$i)
if ($i -lt 0 -or $j -le $i) {throw 'Production C9 matcher missing'}
$expected=(& git -C (Join-Path $PSScriptRoot '../../..') show '707553a38ed010458c5e2fbaa3c85d4bba66872e:src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs') -join [Environment]::NewLine
if ($LASTEXITCODE -ne 0) {throw 'Frozen pre-Site7 codec unavailable'}
$expected=$expected.Substring($expected.IndexOf('namespace EtgMultiplayer')).Replace('namespace EtgMultiplayer','namespace PreSite7')
$expected+='namespace PreSite7 { internal static class WireProtocol {internal const uint Magic=0x4D475445; internal const int MaxInnerPayload=1164;} }'
$extra=@'
public static class WirePathTest {
    static int count;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);count++;}
    public static int Run(){
        var f=new AuthoredAudioDeliveryWire.Frame {Kind=1,Site=7,OwnerSlot=1,Stream=2,Sequence=1,
            Guid="projectile",Name="Play_WPN_engine",OwnerLease=123,ShotWireId=0xfee12345u,BorrowGen=0x87654321u,SourcePostSeq=0xabcdef01u,EventKind=1};
        for (byte site=1;site<=6;site++) foreach (byte k in new byte[]{1,3,4,5}) {
            byte slot=(byte)(site>4?2:0); string guid=site>4?"s2:g5:t7":"enemy";
            var old=new PreSite7.AuthoredAudioDeliveryWire.Frame {Kind=k,Stream=12,Sequence=2,Site=site,OwnerSlot=slot,OwnerId=5,Guid=guid,Name="Play_ref",CaptureSequence=1,OwnerLease=2,EmitterLease=3};
            var cur=new AuthoredAudioDeliveryWire.Frame {Kind=k,Stream=12,Sequence=2,Site=site,OwnerSlot=slot,OwnerId=5,Guid=guid,Name="Play_ref",CaptureSequence=1,OwnerLease=2,EmitterLease=3};
            for(int variant=0;variant<2;variant++){
                cur.Name=old.Name=variant==0?"Play_ref":"Stop_ref";
                cur.X=old.X=variant==0?-1.75f:713.5f;
                var frozen=PreSite7.AuthoredAudioDeliveryWire.Encode(old,255);
                var current=AuthoredAudioDeliveryWire.Encode(cur,255);
                Check(frozen!=null && current!=null && AuthoredAudioDeliveryWire.Equal(frozen,current),"nonempty frozen bytes site "+site+" kind "+k);
            }
        }
        var s=new ProjectileAudioLedger(3,-1); var ids=new List<uint>();
        AuthoredAudioDeliveryWire.Frame g;
        byte[] p=AuthoredAudioDeliveryWire.Encode(f,255);int t=p.Length-14;
        Check(p[4]==0xbf && BitConverter.ToString(p,t)=="01-45-23-E1-FE-21-43-65-87-01-EF-CD-AB-01","LE tail");
        Check(AuthoredAudioDeliveryWire.TryInspect(p,255,out g)&&g.Name==null&&g.ShotWireId==f.ShotWireId,"allocation-free inspect");
        Check(AuthoredAudioDeliveryWire.TryRead(p,255,out g)&&g.BorrowGen==f.BorrowGen,"decode");
        Check(AuthoredAudioDeliveryWire.RelayProjectile(g,2,3,20,1,255)==null&&AuthoredAudioDeliveryWire.RelayProjectile(g,1,1,20,1,255)==null,"forged source or echo");
        var relay=AuthoredAudioDeliveryWire.RelayProjectile(g,1,3,20,1,255);
        Check(AuthoredAudioDeliveryWire.TryRead(relay,255,out g)&&g.Stream==20&&g.OwnerSlot==1&&g.SourcePostSeq==f.SourcePostSeq&&g.Name==f.Name,"destination stream only");
        Check(s.Bind(g.OwnerSlot,g.ShotWireId,g.BorrowGen)&&s.Post(g.OwnerSlot,g.ShotWireId,g.BorrowGen,g.SourcePostSeq,true,()=>181U,ids.Add),"relayed Start");
        Check(!s.Post(g.OwnerSlot,g.ShotWireId,g.BorrowGen,g.SourcePostSeq,true,()=>182U,ids.Add),"replica dedup");
        var bad=(byte[])p.Clone();bad[t]=2;Check(!AuthoredAudioDeliveryWire.TryRead(bad,255,out g),"slot disagreement");
        foreach(int off in new int[]{1,5,9}){bad=(byte[])p.Clone();Array.Clear(bad,t+off,4);Check(!AuthoredAudioDeliveryWire.TryInspect(bad,255,out g),"zero tuple field");}
        bad=(byte[])p.Clone();bad[t+13]=4;Check(!AuthoredAudioDeliveryWire.TryInspect(bad,255,out g),"unknown kind");
        bad=(byte[])p.Clone();bad[4]=0xc0;Check(!AuthoredAudioDeliveryWire.TryInspect(bad,255,out g),"event opcode mismatch");
        var cut=new byte[p.Length-1];Array.Copy(p,cut,cut.Length);Check(!AuthoredAudioDeliveryWire.TryInspect(cut,255,out g),"truncation");
        var extra=new byte[p.Length+1];Array.Copy(p,extra,p.Length);Check(!AuthoredAudioDeliveryWire.TryInspect(extra,255,out g),"trailing");
        var slice=new byte[p.Length+4];Array.Copy(p,0,slice,3,p.Length);Check(AuthoredAudioDeliveryWire.Validate(slice,3,p.Length,255),"slice");
        Check(AuthoredAudioDeliveryWire.MatchesProjectileOrigin(f,1,123) && !AuthoredAudioDeliveryWire.MatchesProjectileOrigin(f,1,124) && !AuthoredAudioDeliveryWire.MatchesProjectileOrigin(f,2,123),"current binding only");
        var mismatch=f; mismatch.EventKind=2;Check(AuthoredAudioDeliveryWire.Encode(mismatch,255)==null,"Play cannot encode Stop");
        mismatch=f; mismatch.Name="Unrelated";Check(AuthoredAudioDeliveryWire.Encode(mismatch,255)==null,"unknown event shape");
        mismatch=f; mismatch.Guid="unknown";Check(AuthoredAudioDeliveryWire.Encode(mismatch,255)==null,"unknown emitter identity");
        mismatch=f; mismatch.Kind=4;mismatch.EventKind=2;Check(AuthoredAudioDeliveryWire.Encode(mismatch,255)==null,"End must have literal name");
        var malformed=(byte[])p.Clone(); malformed[t+13]=2; Check(!AuthoredAudioDeliveryWire.TryInspect(malformed,255,out g),"inconsistent named event");
        f.Kind=4;f.Name="End";f.Sequence++;f.SourcePostSeq++;f.EventKind=2;p=AuthoredAudioDeliveryWire.Encode(f,255);
        Check(p[4]==0xc0&&AuthoredAudioDeliveryWire.TryRead(p,255,out g)&&g.Kind==4,"C0 End not Ack");
        Check(s.End(g.OwnerSlot,g.ShotWireId,g.BorrowGen,ids.Add)&&ids.Count==1&&ids[0]==181,"End exact playing ID");
        f.Kind=1;f.EventKind=3;f.Name="Play_WPN_rocket_impact_01";string token;
        Check(ImpactContract.TryExtractToken(f.Name,out token)&&token=="rocket"&&AuthoredAudioDeliveryWire.Encode(f,255)==null,"C9 sole owner");
        f.Name="Play_WPN_rocket_destroy";Check(!ImpactContract.TryExtractToken(f.Name,out token)&&AuthoredAudioDeliveryWire.Encode(f,255)!=null,"non-impact destruction");
        f.Name="Play_WPN_bad-token_impact_01";
        Check(!ImpactContract.TryExtractToken(f.Name,out token)&&AuthoredAudioDeliveryWire.Encode(f,255)!=null,"invalid C9 token is not stolen");
        var ack=AuthoredAudioDeliveryWire.Encode(new AuthoredAudioDeliveryWire.Frame{Kind=2,Stream=3,Sequence=1},255);
        Check(AuthoredAudioDeliveryWire.IsStorageAck(ack,255)&&!AuthoredAudioDeliveryWire.IsProjectileEnd(ack,255),"true ACK only");
        var dl=new ProjectileAudioLedger(3,-1); int posts=0; var stops=new List<uint>();
        f.Kind=1; f.EventKind=1; f.Name="Play_loop"; f.Guid="Stop_loop"; f.SourcePostSeq=1;
        Check(dl.Dispatch(f,()=> (uint)++posts,stops.Add)&&!dl.Dispatch(f,()=>99,stops.Add),"production playback dispatch and duplicate");
        f.SourcePostSeq++; f.EventKind=2; f.Name="Stop_loop";
        Check(dl.Dispatch(f,()=>99,stops.Add)&&stops.Count==1&&stops[0]==1,"production named Stop targets playing ID");
        f.SourcePostSeq++; f.EventKind=3; f.Name="Play_destroy"; f.Guid="projectile";
        Check(dl.Dispatch(f,()=> (uint)++posts,stops.Add)&&posts==2,"actual destruction dispatch");
        f.SourcePostSeq++; f.Kind=4;f.EventKind=2; f.Name="End";
        var end=AuthoredAudioDeliveryWire.Encode(f,255);
        Check(AuthoredAudioDeliveryWire.IsProjectileEnd(end,255)&&!AuthoredAudioDeliveryWire.IsStorageAck(end,255),"gameplay End only");
        end[end.Length-1]=3;
        Check(!AuthoredAudioDeliveryWire.IsProjectileEnd(end,255)&&!AuthoredAudioDeliveryWire.IsStorageAck(end,255),"malformed C0 neither lane");
        Check(dl.Dispatch(f,()=>99,stops.Add)&&stops.Count==1,"End cannot kill one-shot");
        f.Kind=1; f.EventKind=1; f.SourcePostSeq++;
        Check(!dl.Dispatch(f,()=>99,stops.Add),"delayed post cannot revive");
        return count;
    }
}
'@
$ct=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs'))
$at=$ct.IndexOf('        private uint ProjectileAudioReservedWire('); $until=$ct.IndexOf('        private void ProjectileAudioDestroyGrace(',$at)
$counter=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Gameplay/Combat/EtgMultiplayerPlayerShotLifecycleCountersCore.cs'))
$wire+=$counter
$extra+=@'
public class BirthCheck {
 bool IsClient=true;class Time{internal static readonly float realtimeSinceStartup=0;}
 class Counts{internal readonly Site7AudioTrace site7=new Site7AudioTrace();} readonly Counts authoredAudioTransportState=new Counts();
 void StageProjectileHost(ProjectileAudioBorrow b,AuthoredAudioDeliveryWire.Frame f,float now){throw new Exception("unexpected host fanout on client");}
 class Projectile{} class ProjectileAudioBorrow {public object scope; public uint binding,shot; public List<AuthoredAudioDeliveryWire.Frame> pending;}
 Dictionary<Projectile,ProjectileAudioBorrow> projectileAudioBorrows=new Dictionary<Projectile,ProjectileAudioBorrow>();
 Stack<List<AuthoredAudioDeliveryWire.Frame>> projectileAudioPendingPool=new Stack<List<AuthoredAudioDeliveryWire.Frame>>();
 PlayerShotLifecycleCountersCore playerShotLifecycleCounters=new PlayerShotLifecycleCountersCore();
 class Scope {public object lease=new object();} Scope origin=new Scope(); Scope CaptureAuthoredAudioOrigin(){return origin;} uint binding=77;uint LocalOriginBinding(){return binding;}
 Queue<AuthoredAudioDeliveryWire.Frame> projectileAudioOutgoing=new Queue<AuthoredAudioDeliveryWire.Frame>(); int sent {get{return projectileAudioOutgoing.Count;}}
 uint Visual(Projectile projectile){__VISUAL__}
 bool Current(AuthoredAudioDeliveryWire.Frame frame){int mySlot=1;bool IsClient=true;uint origin=LocalOriginBinding();return __MATCH__;}
 public int Run(){ for(int i=0;i<1000;i++)ProjectileAudioBirth(new Projectile(),0);
 if(projectileAudioBorrows.Count!=0 || playerShotLifecycleCounters.CurrentId!=0 || projectileAudioPendingPool.Count!=0)throw new Exception("silent-1000");
 var p=new Projectile();var b=new ProjectileAudioBorrow{scope=origin.lease,binding=binding,pending=new List<AuthoredAudioDeliveryWire.Frame>{new AuthoredAudioDeliveryWire.Frame()}};projectileAudioBorrows.Add(p,b);ProjectileAudioBirth(p,0);ProjectileAudioBirth(p,0);
 if(sent!=1 || b.shot!=1 || projectileAudioPendingPool.Count!=1)throw new Exception("audio-only identity and pending flush");
 var late=Visual(p);if(late!=1 || playerShotLifecycleCounters.CurrentId!=1)throw new Exception("same instance delayed visual allocated twice");
 var f=new AuthoredAudioDeliveryWire.Frame{Site=7,OwnerSlot=1};ProjectileAudioQueue(b,f);projectileAudioOutgoing.Dequeue();f=projectileAudioOutgoing.Dequeue();
 if(f.OwnerLease!=77 || !Current(f))throw new Exception("capture stamp"); binding=88;if(Current(f)||f.OwnerLease!=77||ProjectileAudioReservedWire(p)!=0)throw new Exception("restamped same slot");
 p=new Projectile();b=new ProjectileAudioBorrow();projectileAudioBorrows.Add(p,b);ProjectileAudioBirth(p,playerShotLifecycleCounters.AllocateShotId());if(b.shot!=2)throw new Exception("real visual wire collision");return 6;}
'@
$shots=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs'))
$resolve=[regex]::Match($shots,'uint reservedAudioWire=[^;]+;').Value + 'return ' + [regex]::Match($shots,'shot.frame.id = (reservedAudioWire[^;]+);').Groups[1].Value+';'
$match=[regex]::Match($ct,'if\(!([^
]+?MatchesProjectileOrigin\(frame,IsClient\?mySlot:0,origin\))\)').Groups[1].Value
$extra=$extra.Replace('__VISUAL__',$resolve).Replace('__MATCH__',$match)
$q=$ct.IndexOf('        private void ProjectileAudioQueue(')
$extra+=$ct.Substring($q,$until-$q)+'}'
$transport=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Networking/EtgMultiplayerAuthoredAudioTransport.cs'))
$start=$transport.IndexOf('        private static bool ProjectileAudioFrame(');$end=$transport.IndexOf('        internal void FlushAuthoredAudioAck(',$start)
$extra+=@'
public class PlaybackHarness {
 internal static readonly List<string> posted=new List<string>(); internal static readonly List<uint> stopped=new List<uint>();
 class AkSoundEngine { public static uint PostEvent(string n,GameObject g){posted.Add(n);return (uint)posted.Count;} public static void StopPlayingID(uint id){stopped.Add(id);} }
 class GameObject {public GameObject(string ignored){} public GameObject transform{get{return this;}} public Vector3 position;public void AddComponent<T>(){}}
 class Vector3{public Vector3(float x,float y,float z){}} class AkGameObj{}
 class UnityEngine{public class Object{public static void Destroy(GameObject g,float t){}}}
 class IHost{public Func<int,uint> resolve;public int LocalSlot(){return 3;} public uint ProjectileBinding(int slot){return resolve(slot);}
 public void BeginNative(){} public void EndNative(){} public AuthoredAudioDeliveryInbox Inbox;}
 readonly IHost host=new IHost();
 __LANES__
 public static int VerifyEvidence(){
 var x=new PlaybackHarness();var t=new Site7AudioTrace();t.BeginDetails(delegate{return "fixture";});x.host.Inbox=new AuthoredAudioDeliveryInbox{Site7=t};
 var lane=new ProjectileLane(3,-1);var f=new AuthoredAudioDeliveryWire.Frame{Site=7,Kind=1,EventKind=1,OwnerSlot=0,OwnerLease=77,
 ShotWireId=9,BorrowGen=4,SourcePostSeq=1,Stream=7,Sequence=1,Name="Play_motor_loop",Guid="Stop_motor_loop"};
 int pc=posted.Count,sc=stopped.Count;lane.Apply(x.host,f);lane.Apply(x.host,f);f.SourcePostSeq++;f.Sequence++;lane.Apply(x.host,f);
 f.EventKind=2;f.Guid="projectile";f.Name="Stop_motor_loop";f.SourcePostSeq++;f.Sequence++;lane.Apply(x.host,f);
 f.EventKind=3;f.Name="Play_destroy";f.SourcePostSeq++;f.Sequence++;lane.Apply(x.host,f);
 f.Kind=4;f.EventKind=2;f.Name="End";f.SourcePostSeq++;f.Sequence++;lane.Apply(x.host,f);
 string rows=String.Join("|",t.EndDetails());
 if(posted.Count-pc!=3||stopped.Count-sc!=2||t.Count(0,Site7AudioTrace.Stage.Played)!=3||
 !rows.Contains("kind=StartPlay")||!rows.Contains("kind=DestroyPlay")||!rows.Contains("kind=StopLoop")||!rows.Contains("kind=End")||
 !rows.Contains("stage=StopPlayingID playingId="+(pc+1)+" startSeq=1")||!rows.Contains("stage=StopPlayingID playingId="+(pc+2)+" startSeq=2")||
 !rows.Contains("stage=PostEvent playingId="+(pc+3)+" startSeq=4")||!rows.Contains("reason=no-match name=End")||
 !rows.Contains("postSeq=5 stream:seq=7:5 kind=End"))throw new Exception("bad playback evidence: "+rows);
 t.BeginDetails(null);for(int i=0;i<2050;i++)t.Detail(true,f,"overflow-check");var overflow=t.EndDetails();
 if(overflow.Length!=2049||overflow[2048]!="overflow=2"||t.Detailed)throw new Exception("unbounded evidence");
 return 13;
 }
 internal void Clear(){RefreshProjectileDown(host,true);}
 internal void Tick(AuthoredAudioDeliveryInbox box,Func<int,uint> live){
 host.Inbox=box;host.resolve=live;RefreshProjectileDown(host,false);
 for(int i=0;i<32;i++){byte[] packet;AuthoredAudioDeliveryWire.Frame frame;
 if(!box.TryBorrowHead(out packet)||!AuthoredAudioDeliveryWire.TryRead(packet,255,out frame))break;
 __PROJECTILE_PLAY__
 }}
}
public class DeliveryEntry {
 internal class Peer {public uint originBinding;}
 internal class Debt {public void ObserveSource(bool needed){}}
 internal class TransportPort {
  internal class Stats {internal readonly Site7AudioTrace site7=new Site7AudioTrace();} internal readonly Stats authoredAudioTransportState=new Stats();
  public byte ProtocolRevision=255;public bool IsClient=true,authoredAudioSackEnabled=false;public object authoredAudioDeliveryLease=new object();
  public AuthoredAudioDeliveryInbox authoredAudioInbox=new AuthoredAudioDeliveryInbox();public int manualPeer=1;
  public Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();public Debt authoredAudioBaselineDebt=new Debt();
  public bool RetiredProjectile(int slot,ulong binding){return slot==1 && binding==37;}
  public bool RemoteIdentityAdmitted(int slot,uint binding,Peer peer){return slot==2 && binding==42;}
  readonly PlaybackHarness audio=new PlaybackHarness(); public void ClearAuthoredAudioPlayback(){audio.Clear();}
  public void TickAuthoredAudioPlayback(){audio.Tick(authoredAudioInbox,s=>{Peer peer;return remotePlayers.TryGetValue(s,out peer)&&RemoteIdentityAdmitted(s,peer.originBinding,peer)?peer.originBinding:0u;});}
 }
 bool EnsureAuthoredAudioDeliveryScope(TransportPort p){return p.IsClient;}
 ulong lastAck;void TrySendAuthoredAudioAck(TransportPort p,AuthoredAudioDeliveryInbox i,ulong sequence,int dst){lastAck=sequence;}
 public int Run(){var p=new TransportPort();p.remotePlayers[2]=new Peer{originBinding=42};
 var f=new AuthoredAudioDeliveryWire.Frame{Stream=7,Kind=AuthoredAudioDeliveryWire.Open};
 HandleAuthoredAudioDelivery(p,AuthoredAudioDeliveryWire.Encode(f,255));
 f.OwnerSlot=1;f.Site=7;f.Kind=1;f.Sequence=1;f.OwnerLease=91;f.Name="Play_demo";f.Guid="projectile";f.EventKind=1;f.BorrowGen=1;f.ShotWireId=11;f.SourcePostSeq=1;
 HandleAuthoredAudioDelivery(p,AuthoredAudioDeliveryWire.Encode(f,255));if(p.authoredAudioInbox.Count!=0||lastAck!=0)throw new Exception("unverified accepted");
 f.OwnerLease=37;var bytes=AuthoredAudioDeliveryWire.Encode(f,255);var broken=(byte[])bytes.Clone();broken[broken.Length-1]=99;
 HandleAuthoredAudioDelivery(p,broken);if(p.authoredAudioInbox.Count!=0||lastAck!=0)throw new Exception("malformed accepted");
 HandleAuthoredAudioDelivery(p,bytes);if(lastAck!=1)throw new Exception("stale not acknowledged");
 f.Sequence=2;f.OwnerSlot=2;f.OwnerLease=42;HandleAuthoredAudioDelivery(p,AuthoredAudioDeliveryWire.Encode(f,255));
 if(lastAck!=2 || p.authoredAudioInbox.Count!=2)throw new Exception("live frame blocked");
 int posts=0;byte[] head;while(p.authoredAudioInbox.TryBorrowHead(out head)){AuthoredAudioDeliveryWire.Frame frame;AuthoredAudioDeliveryWire.TryRead(head,255,out frame);
 if(!p.authoredAudioInbox.Retire(7,frame.Sequence))throw new Exception("retirement failed");
 int source=frame.OwnerSlot;uint[] projectileOrigins={0,0,42,0};if(__PLAYGATE__)continue;
 posts++;if(frame.Sequence!=2)throw new Exception("stale posted");}
 if(posts!=1)throw new Exception("live source never posted");return 5;}
'@
$gate=[regex]::Match($text,'if\((source==host.LocalSlot\(\)[^
]+?)\) \{').Groups[1].Value.Replace('host.LocalSlot()','3')
$extra=$extra.Replace('__PLAYGATE__',$gate)+$transport.Substring($start,$end-$start)+'}' 
# Project the production relay Site7 arm and retirement bookkeeping into a small connected host/client.
$authority=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Session/EtgMultiplayerSessionAuthorityAccess.cs'))
$relay=$transport.Substring($transport.IndexOf('            relayed = false;', $transport.IndexOf('internal bool TryRelayAuthoredAudioFrame(')))
$relay=$relay.Substring(0,$relay.IndexOf('            AuthoredAudioRelayKey key'))
$state=$authority.Substring($authority.IndexOf('        // Record exact'),$authority.IndexOf('        private void HandleIdentityAnnouncement')-$authority.IndexOf('        // Record exact'))
$reset=$authority.Substring($authority.IndexOf('        private void ResetIdentityAnnouncements()'),$authority.IndexOf('        private bool EnsureIdentityAnnouncementNamespace()')-$authority.IndexOf('        private void ResetIdentityAnnouncements()'))
$reopen=$transport.Substring($transport.IndexOf('                    AuthoredAudioDeliveryWire.Frame stale;'))
$reopen=$reopen.Substring(0,$reopen.IndexOf('                    if (!TryFlushAuthoredAudioPacket'))
$extra+=@'
public partial class EtgMultiplayerPlugin {
 internal class Peer { public int loadedFloor=2; public int handle,assignedSlot; public uint originBinding; public bool recoveryRequired=false,transportRecoveryPending=false,contentVerified=true;public float lastRx=0; }
 internal class Dest {public Peer connection;public uint binding;public AuthoredAudioDeliverySender sender;
 const int AuthoredAudioPlaybackEmitterLimit=128;const string AuthoredAudioDuckStop="stop_state_volume_lower_01"; __ARBITER__}
 internal class Endpoint {public int handle,slot;public uint binding;internal readonly Dictionary<ulong,object> projectileAudience=new Dictionary<ulong,object>();internal readonly uint[] projectileRetired=new uint[512];internal uint projectileHigh;internal object projectileEpoch=new object();public Peer connection;public bool Matches(Peer p){return Object.ReferenceEquals(p,connection)&&p.assignedSlot==slot&&p.originBinding==binding;}}
 static class Time {public static float realtimeSinceStartup=0;}
 class State {public readonly Site7AudioTrace site7=new Site7AudioTrace();public readonly List<Dest> authoredAudioDestinations=new List<Dest>();public readonly List<byte[]> authoredAudioPackets=new List<byte[]>();public readonly List<Dest> authoredAudioSendPeers=new List<Dest>();public ulong authoredAudioNextStream=7;}
 class Debt { public void RequireBaseline(){} public void ObserveSource(bool need){} }
 readonly Debt authoredAudioBaselineDebt=new Debt();readonly State authoredAudioTransportState=new State();
 readonly Dictionary<int,Dest> authoredAudioPeers=new Dictionary<int,Dest>();
 readonly Dictionary<int,Peer> peers=new Dictionary<int,Peer>(),remotePlayers=new Dictionary<int,Peer>();
 const int MaxPeers=3,mySlot=3;__SESSION_TIMERS__readonly byte ProtocolRevision=255;readonly uint localOriginBinding=456; bool IsClient=true;
 Guid wireSessionId=Guid.NewGuid();uint sessionEpoch=2;
 class CursorBox { public Guid wire;public uint epoch,binding; }
 CursorBox[] identityAnnouncements=new CursorBox[4];uint[] retiredIdentityBindings=new uint[4];object rosterAnnouncements=new object();
 class Admission {public void Reset(Guid w,object r){}}
 Admission identityAdmission=new Admission();
 class IdentityAnnouncementAccess {public EtgMultiplayerPlugin h; public IdentityAnnouncementAccess(EtgMultiplayerPlugin h){this.h=h;}}
 class IdentityAnnouncementAdmission {public static void Retire(IdentityAnnouncementAccess a,int s,Peer p){a.h.retiredIdentityBindings[s]=a.h.identityAnnouncements[s].binding;}}
 partial void LookupRetiredProjectile(int slot,ulong binding,ref bool retired);
 static partial void CheckProjectileRecipient(Peer peer,float timeout,ref bool ready);
 internal static bool ProjectileRecipientReady(Peer peer,float timeout){bool b=false;CheckProjectileRecipient(peer,timeout,ref b);return b;}
 bool RemoteIdentityAdmitted(int slot,uint bind,Peer p){return p!=null && p.assignedSlot==slot && p.originBinding==bind;}
 bool Retired(int slot,ulong b){bool ok=false;LookupRetiredProjectile(slot,b,ref ok);return ok;}
 void Depart(int slot,uint b){identityAnnouncements[slot]=new CursorBox{wire=wireSessionId,epoch=sessionEpoch,binding=b};RetireRemoteIdentity(slot,null);}
 bool Relay(EtgMultiplayerPlugin port,Endpoint endpoint,AuthoredAudioDeliveryWire.Frame frame,out bool relayed){
    Peer current;if(peers.TryGetValue(endpoint.handle,out current)&&endpoint.connection==null)endpoint.connection=current;
    bool result=StageRelay(port,endpoint,frame,out relayed); FlushProjectileHost(Time.realtimeSinceStartup);return result;}
 bool StageRelay(EtgMultiplayerPlugin port,Endpoint endpoint,AuthoredAudioDeliveryWire.Frame frame,out bool relayed){
__RELAY__ return false;}
 void Reopen(EtgMultiplayerPlugin port,Dest peer){__REOPEN__}
 int AuthoredAudioPeerLimit {get{return MaxPeers;}}
 internal class GameManager {public static bool HasInstance{get{return false;}}public static GameManager Instance{get{return null;}}public bool IsLoadingLevel=false;}
 internal class Dungeonator {internal class Dungeon {internal static bool IsGenerating=false;}}
 bool sessionStarted=true,hosting=true,hostFloorLoading=false,pendingStartSeen=false;int hostFloorCounter=2;object clientLoadingFloor=null;float followLoadTimer=-1f;
 __SESSION_TIMEOUT__
 __PORT_TIMEOUT__
 void MaintainDest(){var port=this;var expired=new List<int>();__EXPIRE__
 port.authoredAudioTransportState.authoredAudioSendPeers.Clear();__SENDABLE__}
 EtgMultiplayerPlugin Plugin{get{return this;}}
 uint hostOrigin=77;uint LocalOriginBinding(){return IsClient?localOriginBinding:hostOrigin;}
 partial void ReadProjectileHostBinding(ref uint binding);
 partial void ReadProjectileSessionTimeout(Peer peer,ref float timeout);
 class ProjectileAudioBorrow {internal uint shot;internal bool audienceFrozen;}
 __HOSTPORT__
 __HOSTMETHODS__
 Dest AddHostTarget(int n,uint binding,bool ready){
   var p=new Peer{handle=n,assignedSlot=n,originBinding=binding,recoveryRequired=!ready};
   var d=new Dest{connection=p,binding=binding,sender=new AuthoredAudioDeliverySender((ulong)(20+n),255,false,true){Site7=authoredAudioTransportState.site7}};
   peers[n]=p;authoredAudioPeers[n]=d;return d;
 }
 void RelayTerminal(int mode){
    IsClient=false;var source=AddHostTarget(1,37,true);
    remotePlayers[1]=source.connection;var a=new Endpoint{handle=1,slot=1,binding=37};
    var dst=AddHostTarget(2,42,true);
    var client=new EtgMultiplayerPlugin();client.remotePlayers[1]=source.connection;
    var box=new AuthoredAudioDeliveryInbox();bool r;ulong seq,ack=0;byte[] bytes;
    var f=new AuthoredAudioDeliveryWire.Frame{Site=7,Kind=1,EventKind=1,Stream=2,Sequence=1,SourcePostSeq=1,
       OwnerSlot=1,OwnerLease=37,ShotWireId=41,BorrowGen=11,Guid="Stop_relay_loop",Name="Play_relay_loop"};
    int posts=PlaybackHarness.posted.Count,stops=PlaybackHarness.stopped.Count;
    Check(Relay(this,a,f,out r)&&r,"stage relay start");FlushProjectileHost(0);
    for(int i=0;i<2;i++){
       Check(dst.sender.TryBeginSend(i,out seq,out bytes)&&client.Receive(box,bytes,out ack),"relay open/start");
       dst.sender.Sent(seq,i,true);Check(dst.sender.Acknowledge(dst.sender.Stream,ack),"relay start ACK");client.TickAuthoredAudioPlayback();}
    Check(PlaybackHarness.posted.Count==posts+1 && source.sender.Count==0,"one remote start/no echo");
    var late=AddHostTarget(3,55,true);dst.connection.loadedFloor=1;
    var end=f;end.Sequence=2;end.SourcePostSeq=2;end.Kind=AuthoredAudioDeliveryWire.End;end.EventKind=AuthoredAudioDeliveryWire.StopLoop;end.Name="End";end.Guid="projectile";
    var wrong=end;wrong.BorrowGen++;Check(Relay(this,a,wrong,out r)&&!r&&projectileHostPending==0&&dst.sender.Count==0,"wrong borrow cannot claim terminal");
    wrong=f;wrong.BorrowGen++;Check(Relay(this,a,wrong,out r)&&!r&&late.sender.Count==0,"wrong-generation ordinary Start cannot refreeze audience");
    wrong=end;wrong.OwnerLease++;Check(!Relay(this,a,wrong,out r)&&!r,"forged source refused");
    if(mode==1 || mode==9){
       Check(Relay(this,a,end,out r)&&r,"handoff before quiet");
       Check(dst.sender.TryBeginSend(2,out seq,out bytes)&&seq==2,"unacked relay terminal");dst.sender.Sent(seq,2,true);
       dst.connection.lastRx=9;if(mode==9)RetireProjectileRelay(a);FlushProjectileHost(9);MaintainDest();
       Check(dst.sender.Count==1 && projectileHostPending==0 && !authoredAudioTransportState.authoredAudioSendPeers.Contains(dst),"quiet sender retains handed End");
    } else {
       dst.connection.lastRx=9;
       if(mode==10)RetireProjectileRelay(a);else Check(Relay(this,a,end,out r)&&r,"staged End");FlushProjectileHost(9);
    Check(late.sender.Count==0 && dst.sender.Count==0 && projectileHostPending==1,"relay: late listener excluded, original End held");
       if(mode==7){RetireProjectileRelay(a);}
       else if(mode>=2 && mode<=8){
          if(mode==2)peers.Remove(2);else if(mode==3)dst.connection.originBinding++;
          else if(mode==4)AddHostTarget(2,42,true);else if(mode==5)dst.connection.lastRx=30;
          else if(mode==6){dst.connection.loadedFloor=hostFloorCounter;dst.connection.lastRx=8;}
          else if(mode==8){source.connection.originBinding++;dst.connection.lastRx=0;}
          FlushProjectileHost(10);MaintainDest();
          Check(projectileHostPending==0&&dst.sender.Count==0&&late.sender.Count==0&&PlaybackHarness.stopped.Count==stops,"true departure/rebind/stream replacement discards old terminal");client.audio.Clear();return;
       }
    }
    Check(Relay(this,a,f,out r)&&!r&&late.sender.Count==0,"retired ordinary frame cannot reach late listener");
    dst.connection.lastRx=0;FlushProjectileHost(10);
    Check(dst.sender.TryBeginSend(10,out seq,out bytes)&&client.Receive(box,bytes,out ack),"resumed original End");
    dst.sender.Sent(seq,10,true);client.TickAuthoredAudioPlayback();
    Check(client.Receive(box,bytes,out ack)&&dst.sender.Acknowledge(dst.sender.Stream,ack),"duplicate stored End");
    client.TickAuthoredAudioPlayback();Check(PlaybackHarness.stopped.Count==stops+1&&PlaybackHarness.stopped[stops]==(uint)(posts+1),"relay original ID exactly once before cleanup");
 }
 void RelayPressure(){
    IsClient=false;var src=AddHostTarget(1,37,true);remotePlayers[1]=src.connection;
    var slow=AddHostTarget(2,42,true);var quick=AddHostTarget(3,55,true);
    var a=new Endpoint{handle=1,slot=1,binding=37,connection=src.connection};
    var f=new AuthoredAudioDeliveryWire.Frame{Site=7,Kind=1,EventKind=1,Stream=2,Sequence=1,SourcePostSeq=1,
       OwnerSlot=1,OwnerLease=37,ShotWireId=41,BorrowGen=11,Guid="Stop_pressure",Name="Play_pressure"};
    bool r;Check(StageRelay(this,a,f,out r)&&r,"freeze both");FlushProjectileHost(0);
    Check(slow.sender.Count==1&&quick.sender.Count==1,"both got original");
    slow.connection.recoveryRequired=true;
    for(int i=0;i<64;i++){f.SourcePostSeq++;Check(StageRelay(this,a,f,out r)&&r,"slow target does not pin uplink");}
    FlushProjectileHost(0);
    Check(quick.sender.Count==5 && slow.sender.Count==1,"healthy target makes bounded progress independent of slow target");
    for(int tick=0;tick<18;tick++)FlushProjectileHost(0);
    Check(quick.sender.Count==62 && slow.sender.Count==1,"ordinary Site7 cannot monopolize sender");
    var gun=new AuthoredAudioDeliveryWire.Frame{Kind=1,Site=5,Stream=quick.sender.Stream,Sequence=quick.sender.NextSequence,
       CaptureSequence=1,OwnerSlot=1,OwnerId=1,OwnerLease=37,EmitterLease=1,Guid="s1:g1:t1",Name="Play_gun"};
    Check(quick.sender.EnqueueOwned(AuthoredAudioDeliveryWire.Encode(gun,255)),"ordinary Site5 uses its reserved opening");
    var end=f;end.Kind=AuthoredAudioDeliveryWire.End;end.EventKind=AuthoredAudioDeliveryWire.StopLoop;end.SourcePostSeq++;end.Guid="projectile";end.Name="End";
    Check(StageRelay(this,a,end,out r)&&r,"full lane keeps debt");
    FlushProjectileHost(3);FlushProjectileHost(3);FlushProjectileHost(3);
    Check(projectileHostPending==1&&quick.sender.Count==64&&slow.sender.Count==1,"slow debt survives full ordinary queue and TTL; healthy End took remaining seat");
    slow.connection.recoveryRequired=false;FlushProjectileHost(4);
    Check(slow.sender.Count==2&&projectileHostPending==0&&src.sender.Count==0,"both original terminal handoffs, no echo");
    Time.realtimeSinceStartup=5;
    for(int i=0;i<512;i++){
       f.ShotWireId=(uint)(50+i);f.BorrowGen=(uint)(50+i);f.SourcePostSeq=1;
       Check(StageRelay(this,a,f,out r)&&r,"reserve fresh");FlushProjectileHost(5);
       // Simulate storage ACK after handoff below without filling shared sender.
       if(i==0){ulong seq;byte[] bytes;foreach(var d in new Dest[]{quick,slow}){Check(d.sender.TryBeginSend(5,out seq,out bytes)&&seq==0,"open quota lane");d.sender.Sent(seq,5,true);d.sender.Acknowledge(d.sender.Stream,0);}}
       foreach(var d in new Dest[]{quick,slow}){ulong seq;byte[] bytes;while(d.sender.TryBeginSend(6,out seq,out bytes)){d.sender.Sent(seq,6,true);d.sender.Acknowledge(d.sender.Stream,seq);}}
    }
    Time.realtimeSinceStartup=7;f.ShotWireId++;f.BorrowGen++;Check(StageRelay(this,a,f,out r)&&!r,"reject overflow without blocking uplink");FlushProjectileHost(7);
    Check(quick.sender.Count==0&&slow.sender.Count==0&&projectileHostLanes[2].reserved.Count==512,"terminal quota rejects new, original debt kept");
    end.ShotWireId=50;end.BorrowGen=50;end.SourcePostSeq=2;
    Check(StageRelay(this,a,end,out r)&&r,"old End accepted at quota");FlushProjectileHost(7);
    Check(quick.sender.Count==1&&slow.sender.Count==1,"old End survived quota");Time.realtimeSinceStartup=0;
 }
 void OneAckFair(){
    IsClient=false;var dst=AddHostTarget(2,42,true);var quick=AddHostTarget(3,55,true);
    var borrow=new ProjectileAudioBorrow{shot=40};
    var start=new AuthoredAudioDeliveryWire.Frame{Kind=1,Site=7,OwnerSlot=0,OwnerLease=77,SourcePostSeq=1,BorrowGen=8,EventKind=1,Name="Play_fair",Guid="Stop_fair"};
    Action<Dest,float> drain=delegate(Dest target,float t){ulong n;byte[] p;while(target.sender.TryBeginSend(t,out n,out p)){target.sender.Sent(n,t,true);Check(target.sender.Acknowledge(target.sender.Stream,n),"fair opening");}};
    StageProjectileHost(borrow,start,0);FlushProjectileHost(0);drain(dst,0);drain(quick,0);
    var gun=new AuthoredAudioDeliveryWire.Frame{Kind=1,Site=5,Stream=dst.sender.Stream,CaptureSequence=1,OwnerSlot=1,OwnerId=1,OwnerLease=37,EmitterLease=1,Guid="s1:g1:t1",Name="Play_WPN_gun"};
    for(int i=0;i<128;i++){gun.Sequence=dst.sender.NextSequence;Check(dst.HandoffOrdinary(gun,AuthoredAudioDeliveryWire.Encode(gun,255)),"both layers fill");}
    Check(dst.sender.Count==64&&dst.ordinary.Count==64,"saturated both layers");
    var end=start;end.Kind=AuthoredAudioDeliveryWire.End;end.EventKind=AuthoredAudioDeliveryWire.StopLoop;end.Name="End";end.Guid="projectile";end.SourcePostSeq=2;
    StageProjectileHost(borrow,end,0);
    int ordinary=0,starts=0,ends=0,healthy=0,firstStart=-1,firstEnd=-1;
    for(int i=0;i<160;i++){
       float t=(i+1)*.016f;var next=new ProjectileAudioBorrow{shot=(uint)i+100};StageProjectileHost(next,start,t);
       ulong n;byte[] p;AuthoredAudioDeliveryWire.Frame read;
       Check(dst.sender.TryBeginSend(t,out n,out p)&&AuthoredAudioDeliveryWire.TryRead(p,255,out read),"one ACK available");
       AuthoredAudioDeliveryWire.TryRead(p,255,out read);dst.sender.Sent(n,t,true);Check(dst.sender.Acknowledge(dst.sender.Stream,n),"one ACK");
       if(i>=64){if(read.Site==5)ordinary++;else if(read.Kind==AuthoredAudioDeliveryWire.End){ends++;if(firstEnd<0)firstEnd=i;}else {starts++;if(firstStart<0)firstStart=i;}}
       FlushProjectileHost(t);dst.FlushOrdinary(255);gun.Sequence=dst.sender.NextSequence;dst.HandoffOrdinary(gun,AuthoredAudioDeliveryWire.Encode(gun,255));
       healthy+=quick.sender.Count;drain(quick,t);
       Check(dst.sender.Count==64,"never batch ACK or drain receiver");
    }
    Check(ends==1&&firstEnd>=64&&firstEnd<=66&&firstStart>=64&&firstStart<=68&&starts>=44&&ordinary>=45&&healthy==161,"bounded End/Start/ordinary and healthy flow");
    Console.WriteLine("single-ACK 160 ticks: ordinary={0} starts={1} ends={2} firstEnd={3} firstStart={4} healthy={5}",ordinary,starts,ends,firstEnd,firstStart,healthy);
 }
 public int HostRun(){
    (new EtgMultiplayerPlugin()).OneAckFair();
    for(int mode=0;mode<=10;mode++)(new EtgMultiplayerPlugin()).RelayTerminal(mode);
    (new EtgMultiplayerPlugin()).RelayPressure();
    IsClient=false;authoredAudioTransportState.authoredAudioNextStream=30;
    var slow=AddHostTarget(1,21,false);var fast=AddHostTarget(2,22,true);
    var birth=new ProjectileAudioBorrow();var f=new AuthoredAudioDeliveryWire.Frame{Kind=1,Site=7,OwnerSlot=0,OwnerLease=77,SourcePostSeq=1,BorrowGen=8,EventKind=1,Name="Play_site7_loop",Guid="Stop_site7_loop"};
    StageProjectileHost(birth,f,0);f.SourcePostSeq++;f.EventKind=2;f.Name="Stop_site7_loop";
    // Buffered fixtures use the same per-callback identity as ProjectileAudioBefore: a stop is not a start with a stop alias.
    var malformed=f;malformed.ShotWireId=17;Check(!AuthoredAudioDeliveryWire.ValidEvent(malformed),"stop retaining start alias must stay invalid");
    f.Guid="projectile";StageProjectileHost(birth,f,0);
    var newcomer=AddHostTarget(3,23,true);birth.shot=17;FlushProjectileHost(.25f);
    Check(slow.sender.Count==0 && fast.sender.Count==2 && newcomer.sender.Count==0 && projectileHostPending==2,"frozen audience / independent ready target");
    slow.connection.recoveryRequired=false;FlushProjectileHost(.5f);FlushProjectileHost(.5f);
    Check(slow.sender.Count==2 && fast.sender.Count==2 && newcomer.sender.Count==0 && projectileHostPending==0,"FIFO recovery/no duplicate");
    var client=new EtgMultiplayerPlugin();var box=new AuthoredAudioDeliveryInbox{Site7=client.authoredAudioTransportState.site7};ulong seq,ack=0;byte[] bytes;
    Check(slow.sender.TryBeginSend(0,out seq,out bytes) && client.Receive(box,bytes,out ack),"host Open");slow.sender.Sent(seq,0,true);Check(slow.sender.Acknowledge(21,ack),"host Open ack");
    for(int n=1;n<=3;n++){Check(slow.sender.TryBeginSend(n,out seq,out bytes) && seq==1 && !client.Receive(box,bytes,out ack),"not admitted before roster");slow.sender.Sent(seq,n,true);}
    hostOrigin=0;Reopen(this,slow);Check(slow.sender.Stream==21 && slow.sender.Count==2,"unknown host binding is not a departure");hostOrigin=77;
    Reopen(this,slow);Check(slow.sender.Stream==21 && slow.sender.Count==2 && ProjectileHostBinding()!=localOriginBinding,"own authoritative origin survived 3 retries");
    client.remotePlayers[0]=new Peer{assignedSlot=0,originBinding=77};int posts=PlaybackHarness.posted.Count,stops=PlaybackHarness.stopped.Count;
    for(int n=1;n<=2;n++){Check(slow.sender.TryBeginSend(3+n,out seq,out bytes)&&seq==(ulong)n,"FIFO sequence");AuthoredAudioDeliveryWire.Frame decoded;
      Check(AuthoredAudioDeliveryWire.TryRead(bytes,255,out decoded)&&decoded.ShotWireId==17&&decoded.BorrowGen==8&&decoded.SourcePostSeq==(uint)n,"source tuple");
      Check(client.Receive(box,bytes,out ack)&&ack==seq,"accepted direct");slow.sender.Sent(seq,3+n,true);Check(slow.sender.Acknowledge(21,ack),"storage ack");
      client.TickAuthoredAudioPlayback();Check(client.Receive(box,bytes,out ack),"repeat ack");client.TickAuthoredAudioPlayback();}
    Check(PlaybackHarness.posted.Count==posts+1 && PlaybackHarness.stopped.Count==stops+1 && PlaybackHarness.stopped[stops]==(uint)(posts+1),"one native post, exact playing id stop");
    Check(authoredAudioTransportState.site7.Count(0,Site7AudioTrace.Stage.Acked)==2 && box.Site7.Count(0,Site7AudioTrace.Stage.Accepted)==2 && box.Site7.Count(0,Site7AudioTrace.Stage.Played)==1 && box.Site7.Count(0,Site7AudioTrace.Stage.Origin)==3,"correlated H2C boundaries");
    Check(authoredAudioTransportState.site7.Count(0,Site7AudioTrace.Stage.Dequeued)==4 && box.Site7.Rejected(0)==3,"destination handoffs and counted rejections");
    peers.Remove(2);peers.Remove(3);slow.connection.recoveryRequired=true;StageProjectileHost(birth,f,5);
    slow.connection.originBinding=500;FlushProjectileHost(5.1f);Check(projectileHostPending==0 && slow.sender.Count==0,"same object rebound");
    slow.binding=500;StageProjectileHost(birth,f,6);Check(projectileHostPending==0,"old borrow excludes rebound target");
    birth=new ProjectileAudioBorrow{shot=17};f.EventKind=1;f.Name="Play_site7_loop";f.Guid="Stop_site7_loop";
    StageProjectileHost(birth,f,6);slow.connection.recoveryRequired=false;FlushProjectileHost(8);Check(slow.sender.Count==0 && projectileHostPending==0,"deadline inclusive");
    birth=new ProjectileAudioBorrow{shot=17};
    slow.connection.recoveryRequired=true;for(int i=0;i<70;i++)StageProjectileHost(birth,f,9);
    Check(projectileHostPending==64 && authoredAudioTransportState.site7.Count(0,Site7AudioTrace.Stage.Full)==6,"bounded pressure");
    peers.Remove(1);FlushProjectileHost(9.1f);Check(projectileHostPending==0 && slow.sender.Count==0,"leave clears pressure");
    var later=AddHostTarget(1,501,false);birth=new ProjectileAudioBorrow{shot=17};
    for(int n=0;n<64;n++)StageProjectileHost(birth,f,10);
    f.SourcePostSeq++;StageProjectileHost(birth,f,12);later.connection.recoveryRequired=false;
    hostOrigin=0;FlushProjectileHost(12);FlushProjectileHost(12);Check(projectileHostPending==1 && later.sender.Count==0,"expire original debt; hold unknown authority");
    hostOrigin=77;FlushProjectileHost(12);Check(projectileHostPending==0 && later.sender.Count==1 && authoredAudioTransportState.site7.Count(0,Site7AudioTrace.Stage.Full)==6,"fresh event survives expired capacity without restamping");
    Check(later.sender.TryBeginSend(12,out seq,out bytes) && seq==0,"replacement stream Open");later.sender.Sent(seq,12,true);Check(later.sender.Acknowledge(21,0),"replacement Open ack");
    AuthoredAudioDeliveryWire.Frame survivor;
    Check(later.sender.TryBeginSend(13,out seq,out bytes) && AuthoredAudioDeliveryWire.TryRead(bytes,255,out survivor) && survivor.SourcePostSeq==f.SourcePostSeq && survivor.OwnerLease==77,"original frozen source only");
    var trace=new Site7AudioTrace();f.ShotWireId=17;f.Stream=22;f.Sequence=1;var sample=AuthoredAudioDeliveryWire.Encode(f,255);
    Check(sample!=null,"counter sample wire");
    for(int n=0;n<512;n++){trace.Record(true,f,Site7AudioTrace.Stage.Captured);trace.RecordPacket(true,sample,255,Site7AudioTrace.Stage.Acked);}
    long before=GC.GetAllocatedBytesForCurrentThread();
    for(int n=0;n<8192;n++){trace.Record(true,f,Site7AudioTrace.Stage.Captured);trace.RecordPacket(true,sample,255,Site7AudioTrace.Stage.Acked);}
    long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
    Check(allocated==0 && trace.Count(0,Site7AudioTrace.Stage.Captured)==8704 && trace.Count(0,Site7AudioTrace.Stage.Acked)==8704,"trace hot path allocation/count: "+allocated);
    for(int mode=0;mode<11;mode++) (new EtgMultiplayerPlugin()).TerminalRun(mode);
    return 12;
 }
 void TerminalRun(int mode){
    IsClient=false;var dst=AddHostTarget(1,21,true);var client=new EtgMultiplayerPlugin();
    client.remotePlayers[0]=new Peer{assignedSlot=0,originBinding=77};
    var box=new AuthoredAudioDeliveryInbox();var borrow=new ProjectileAudioBorrow{shot=40};
    var f=new AuthoredAudioDeliveryWire.Frame{Kind=1,Site=7,OwnerSlot=0,OwnerLease=77,SourcePostSeq=1,BorrowGen=9,EventKind=1,Name="Play_tail_loop",Guid="Stop_tail_loop"};
    int posts=PlaybackHarness.posted.Count,stops=PlaybackHarness.stopped.Count;
    StageProjectileHost(borrow,f,0);FlushProjectileHost(0);
    ulong seq,ack=0;byte[] bytes;
    for(int n=0;n<2;n++){
      Check(dst.sender.TryBeginSend(n,out seq,out bytes)&&seq==(ulong)n&&client.Receive(box,bytes,out ack),"terminal fixture open/start");
      dst.sender.Sent(seq,n,true);Check(dst.sender.Acknowledge(21,ack),"start stored");client.TickAuthoredAudioPlayback();}
    Check(PlaybackHarness.posted.Count==posts+1 && PlaybackHarness.stopped.Count==stops,"one original loop active");
    if(mode!=0){
      bool unacked=mode>5;int leave=(mode-1)%5;
      var terminal=f;terminal.Kind=AuthoredAudioDeliveryWire.End;terminal.EventKind=AuthoredAudioDeliveryWire.StopLoop;terminal.Name="End";terminal.Guid="projectile";terminal.SourcePostSeq=2;
      if(unacked){StageProjectileHost(borrow,terminal,2);FlushProjectileHost(2);Check(dst.sender.TryBeginSend(2,out seq,out bytes)&&seq==2,"sent End before quiet");dst.sender.Sent(seq,2,true);}
      dst.connection.loadedFloor=1;dst.connection.lastRx=9;
      if(!unacked)StageProjectileHost(borrow,terminal,9);FlushProjectileHost(9);MaintainDest();
      Check(authoredAudioPeers.ContainsKey(1)&&Object.ReferenceEquals(authoredAudioPeers[1],dst)&&authoredAudioTransportState.authoredAudioSendPeers.Count==0&&projectileHostPending==(unacked?0:1)&&dst.sender.Count==(unacked?1:0)&&PlaybackHarness.stopped.Count==stops,"retain both stages without sending at 9s");
      if(leave!=0){
        if(leave==1)peers.Remove(1);else if(leave==2)dst.connection.lastRx=30;else if(leave==3)dst.connection.originBinding++;else {dst.connection.loadedFloor=hostFloorCounter;dst.connection.lastRx=8;}
        FlushProjectileHost(9.1f);MaintainDest();Check(projectileHostPending==0&&!authoredAudioPeers.ContainsKey(1)&&authoredAudioTransportState.authoredAudioSendPeers.Count==0,"true departure clears retained state");client.audio.Clear();return;
      }
      dst.connection.lastRx=0;dst.connection.loadedFloor=hostFloorCounter;FlushProjectileHost(10);MaintainDest();
      Check(authoredAudioTransportState.authoredAudioSendPeers.Count==1&&Object.ReferenceEquals(authoredAudioTransportState.authoredAudioSendPeers[0],dst),"same sender resumes");
      AuthoredAudioDeliveryWire.Frame stop;
      Check(dst.sender.TryBeginSend(10,out seq,out bytes)&&seq==2&&AuthoredAudioDeliveryWire.TryRead(bytes,255,out stop)&&stop.Kind==terminal.Kind&&client.Receive(box,bytes,out ack),"original End delivered at 10s");
      dst.sender.Sent(seq,10,true);Check(dst.sender.Acknowledge(21,ack),"End ACK");client.TickAuthoredAudioPlayback();
      Check(PlaybackHarness.stopped.Count==stops+1&&PlaybackHarness.stopped[stops]==(uint)(posts+1),"End stops original playing ID before cleanup");
      Check(client.Receive(box,bytes,out ack),"duplicate End");client.TickAuthoredAudioPlayback();client.audio.Clear();
      Check(projectileHostPending==0&&box.Count==0&&dst.sender.Count==0&&PlaybackHarness.stopped.Count==stops+1,"no residual, no duplicate stop");return;
    }
    dst.connection.recoveryRequired=true;
    var filler=new ProjectileAudioBorrow{shot=41};var noise=f;noise.BorrowGen=10;
    for(int i=0;i<64;i++){noise.SourcePostSeq=(uint)i+1;StageProjectileHost(filler,noise,2);}
    var end=f;end.Kind=AuthoredAudioDeliveryWire.End;end.EventKind=AuthoredAudioDeliveryWire.StopLoop;end.Name="End";end.Guid="projectile";end.SourcePostSeq=2;
    var late=AddHostTarget(2,22,true);
    var wrong=end;wrong.BorrowGen++;StageProjectileHost(borrow,wrong,2);
    wrong=end;wrong.OwnerLease++;StageProjectileHost(borrow,wrong,2);
    StageProjectileHost(borrow,end,2);StageProjectileHost(borrow,end,2);
    Check(projectileHostPending==65,"full lane admits only one matching terminal");
    FlushProjectileHost(5);FlushProjectileHost(5);FlushProjectileHost(5);
    Check(projectileHostPending==1&&dst.sender.Count==0&&PlaybackHarness.stopped.Count==stops,"ordinary TTL expired, original terminal retained under congestion");
    dst.connection.recoveryRequired=false;FlushProjectileHost(6);
    AuthoredAudioDeliveryWire.Frame wire;
    Check(dst.sender.TryBeginSend(6,out seq,out bytes)&&seq==2&&AuthoredAudioDeliveryWire.TryRead(bytes,255,out wire)&&wire.Kind==end.Kind&&wire.BorrowGen==9&&wire.ShotWireId==40&&client.Receive(box,bytes,out ack),"matching end delivered after TTL");
    dst.sender.Sent(seq,6,true);Check(dst.sender.Acknowledge(21,ack),"end ACK");client.TickAuthoredAudioPlayback();
    Check(PlaybackHarness.stopped.Count==stops+1&&PlaybackHarness.stopped[stops]==(uint)(posts+1),"End itself stopped original playing ID before any reset");
    Check(client.Receive(box,bytes,out ack),"duplicate End ACK");client.TickAuthoredAudioPlayback();client.audio.Clear();
    Check(projectileHostPending==0&&box.Count==0&&late.sender.Count==0&&dst.sender.Count==0&&PlaybackHarness.posted.Count==posts+1&&PlaybackHarness.stopped.Count==stops+1&&PlaybackHarness.stopped[stops]==(uint)(posts+1),"original playing ID stopped exactly once, even at cleanup");
    peers.Remove(2);dst.connection.recoveryRequired=true;
    var other=new ProjectileAudioBorrow{shot=50};f.BorrowGen=11;end.BorrowGen=11;
    StageProjectileHost(other,f,7);StageProjectileHost(other,end,7);dst.connection.originBinding=121;FlushProjectileHost(10);
    Check(projectileHostPending==0&&dst.sender.Count==0,"rebound recipient cannot inherit protected terminal");
 }
__STATE__
__RESET__
 static void Check(bool b,string m){if(!b)throw new Exception(m);}
 // Only the outer origin/scope and ACK transport are substituted: use the real receive entry.
 AuthoredAudioDeliveryInbox authoredAudioInbox;readonly object authoredAudioDeliveryLease=new object();
 readonly int manualPeer=1,myFloor=2;readonly bool authoredAudioSackEnabled=false;bool didAck;ulong acceptedSequence;
 bool RetiredProjectile(int s,ulong binding){return Retired(s,binding);}
 bool EnsureAuthoredAudioDeliveryScope(EtgMultiplayerPlugin p){return p.IsClient;}
 readonly PlaybackHarness audio=new PlaybackHarness();
 void TickAuthoredAudioPlayback(){audio.Tick(authoredAudioInbox,s=>{Peer peer;return remotePlayers.TryGetValue(s,out peer)&&RemoteIdentityAdmitted(s,peer.originBinding,peer)?peer.originBinding:0u;});}
 void ClearAuthoredAudioPlayback(){audio.Clear();}
 void RunCleanupStepIsolated(string phase,string name,Action action){action();}
 void ClearPlayerShotState(){} void ClearCoopPastDuel(){} void ClearSuperhotClock(){}
 void ClearNetworkChallengeRooms(){} void ClearRoomChallengePlaceables(){} void ClearGhostCorpses(){}
__DISCONNECT__
 void TrySendAuthoredAudioAck(EtgMultiplayerPlugin p,AuthoredAudioDeliveryInbox i,ulong n,int target){didAck=true;acceptedSequence=n;}
 internal bool Receive(AuthoredAudioDeliveryInbox box,byte[] p,out ulong ack){authoredAudioInbox=box;didAck=false;acceptedSequence=0;
 HandleAuthoredAudioDelivery(this,p);ack=acceptedSequence;return didAck;}
__RECEIVE_ENTRY__
 public int Run(){
 var dst=new Peer{handle=3,assignedSlot=3,originBinding=55,recoveryRequired=true};
 var d=new Dest{connection=dst,binding=55,sender=new AuthoredAudioDeliverySender(7,255,false,true)};peers[3]=dst;authoredAudioPeers[3]=d;
 var a=new Endpoint{handle=1,slot=1,binding=37};var b=new Endpoint{handle=2,slot=2,binding=42};
 var f=new AuthoredAudioDeliveryWire.Frame{Stream=2,Sequence=1,Site=7,Kind=1,OwnerSlot=1,OwnerLease=37,ShotWireId=11,BorrowGen=1,SourcePostSeq=1,Guid="projectile",Name="Play_a",EventKind=1};
 peers[1]=remotePlayers[1]=new Peer{assignedSlot=1,originBinding=37};bool r;
 Check(Relay(this,a,f,out r)&&r&&d.sender.NextSequence==1,"recovering listener was assigned an unseen source");
 remotePlayers.Remove(1);peers.Remove(1);RetireProjectileRelay(a);a=new Endpoint{handle=1,slot=1,binding=37};dst.recoveryRequired=false;peers[2]=remotePlayers[2]=new Peer{handle=2,assignedSlot=2,originBinding=42};
 var g=f;g.OwnerSlot=2;g.OwnerLease=42;g.SourcePostSeq=2;g.Name="Play_b";
 Check(Relay(this,b,g,out r)&&r&&d.sender.NextSequence==2,"ready live source missing");
 var box=new AuthoredAudioDeliveryInbox();ulong seq,ack=0;byte[] bytes,head;
 for(int i=0;i<2;i++){Check(d.sender.TryBeginSend(i,out seq,out bytes)&&Receive(box,bytes,out ack)&&ack==seq,"ready receive");d.sender.Sent(seq,i,true);Check(d.sender.Acknowledge(7,ack),"ready ACK");}
 AuthoredAudioDeliveryWire.Frame got;Check(box.TryBorrowHead(out head)&&AuthoredAudioDeliveryWire.TryRead(head,255,out got)&&got.Name=="Play_b"&&box.Retire(7,1)&&!box.TryBorrowHead(out head),"only live event delivered");
 // A ready listener may see a frame after its exact retired identity has been evicted. Old packet must remain unacknowledged.
 d.sender=new AuthoredAudioDeliverySender(8,255,false,true){Site7=authoredAudioTransportState.site7};authoredAudioTransportState.authoredAudioNextStream=8;
 peers[1]=remotePlayers[1]=new Peer{assignedSlot=1,originBinding=37};
 Check(d.sender.TryBeginSend(0,out seq,out bytes)&&Receive(box,bytes,out ack),"stream eight open");d.sender.Sent(seq,0,true);d.sender.Acknowledge(8,0);
 var loop=g;loop.Guid="Stop_bloop";loop.Name="Play_bloop";loop.SourcePostSeq=10;
 var prefix=g;prefix.Name="Play_bprefix";prefix.SourcePostSeq=11;
 var tail=g;tail.Name="Play_btail";tail.SourcePostSeq=12;
 Check(Relay(this,b,loop,out r)&&Relay(this,b,prefix,out r)&&Relay(this,a,f,out r)&&Relay(this,b,tail,out r),"stage loop,prefix,departing head,tail");
 Check(d.sender.TryBeginSend(1,out seq,out bytes)&&seq==1&&Receive(box,bytes,out ack)&&ack==seq,"loop storage");d.sender.Sent(seq,1,true);Check(d.sender.Acknowledge(8,ack),"loop ACK");TickAuthoredAudioPlayback();
 Check(PlaybackHarness.posted.Count==1&&PlaybackHarness.posted[0]=="Play_bloop"&&PlaybackHarness.stopped.Count==0,"B loop active");
 Check(d.sender.TryBeginSend(2,out seq,out bytes)&&seq==2&&Receive(box,bytes,out ack)&&ack==seq,"prefix storage");byte[] oldPrefix=bytes;d.sender.Sent(seq,2,true);Check(d.sender.Acknowledge(8,ack)&&box.Count==1&&PlaybackHarness.posted.Count==1,"B storage-ACKed but not played");
 remotePlayers.Remove(1);peers.Remove(1);Depart(1,37);Check(Retired(1,37)&&!Retired(2,37),"exact prior binding");
 for(uint i=100;i<165;i++)Depart(1,i);
 Check(retiredProjectileOrigins.Count==64&&!Retired(1,37)&&Retired(1,164),"bounded and evicted");
 for(int i=3;i<6;i++){Check(d.sender.TryBeginSend(i,out seq,out bytes)&&seq==3&&!Receive(box,bytes,out ack),"old unproven accepted");d.sender.Sent(seq,i,true);Check(!d.sender.TryBeginSend(i,out seq,out bytes),"later frame escaped fence");}
 Check(authoredAudioTransportState.site7.Count(2,Site7AudioTrace.Stage.Dequeued)==4,"four original destination handoffs");
 peers[1]=new Peer{assignedSlot=1,originBinding=999};Reopen(this,d);Check(d.sender.Stream==9&&d.sender.Count==1,"stalled old source rebase");
 Check(d.sender.Site7==authoredAudioTransportState.site7 && d.sender.Site7.Count(2,Site7AudioTrace.Stage.Dequeued)==4,"rebasing unsent tail is not another first handoff");
 for(int i=0;i<2;i++){Check(d.sender.TryBeginSend(i,out seq,out bytes)&&Receive(box,bytes,out ack),"new open/data");d.sender.Sent(seq,i,true);Check(d.sender.Acknowledge(9,ack),"rebased ACK");Check(Receive(box,bytes,out ack),"duplicate open/data ACK");}
 Check(!Receive(box,oldPrefix,out ack),"old stream replay");TickAuthoredAudioPlayback();TickAuthoredAudioPlayback();
 Check(String.Join(",",PlaybackHarness.posted)=="Play_bloop,Play_bprefix,Play_btail"&&box.Count==0,"B prefix and new tail once, no A or loop restart");
 Check(PlaybackHarness.stopped.Count==0,"live playing ID stopped during repair");
 // Keep B admitted, the same handle/wire/epoch/floor, and one storage-ACKed old frame not yet played.
 int handleBefore=manualPeer,floorBefore=myFloor;Guid wireBefore=wireSessionId;uint epochBefore=sessionEpoch;
 var stale=g;stale.Name="Play_before_disconnect";stale.SourcePostSeq=13;
 Check(Relay(this,b,stale,out r)&&r&&d.sender.TryBeginSend(3,out seq,out bytes)&&seq==2&&Receive(box,bytes,out ack)&&ack==seq,"old B frame accepted before disconnect");
 d.sender.Sent(seq,3,true);Check(d.sender.Acknowledge(9,ack)&&box.Count==1&&box.TryBorrowHead(out head)&&AuthoredAudioDeliveryWire.TryRead(head,255,out got)&&got.Name==stale.Name&&PlaybackHarness.posted.Count==3,"old B frame storage-ACKed but unplayed");
 ClearClientLinkEffects("disconnect");
 Check(PlaybackHarness.stopped.Count==1&&PlaybackHarness.stopped[0]==1,"only real cleanup stops original B playing ID");
 d.sender=new AuthoredAudioDeliverySender(10,255,false,true);
 Check(IsClient&&manualPeer==handleBefore&&myFloor==floorBefore&&wireSessionId==wireBefore&&sessionEpoch==epochBefore&&d.sender.TryBeginSend(0,out seq,out bytes)&&seq==0&&Receive(box,bytes,out ack)&&ack==0,"same-handle reconnect Open");
 d.sender.Sent(seq,0,true);Check(d.sender.Acknowledge(10,ack)&&box.Stream==10&&box.Count==0&&!box.TryBorrowHead(out head)&&PlaybackHarness.posted.Count==3,"old B crossed disconnect as prefix/playback");
 var fresh=g;fresh.Name="Play_after_reconnect";fresh.SourcePostSeq=14;
 Check(Relay(this,b,fresh,out r)&&r&&d.sender.TryBeginSend(1,out seq,out bytes)&&seq==1&&Receive(box,bytes,out ack)&&ack==seq,"new B receipt");
 d.sender.Sent(seq,1,true);Check(d.sender.Acknowledge(10,ack),"new B storage ACK");TickAuthoredAudioPlayback();TickAuthoredAudioPlayback();
 Check(String.Join(",",PlaybackHarness.posted)=="Play_bloop,Play_bprefix,Play_btail,Play_after_reconnect"&&box.Count==0&&PlaybackHarness.stopped.Count==1,"new B only, exactly once");
 sessionEpoch++;Check(!Retired(1,164),"epoch spill");Depart(1,999);Check(retiredProjectileOrigins.Count==1,"epoch replaced");ResetIdentityAnnouncements();
 Check(retiredProjectileOrigins.Count==0&&retiredProjectileOrder.Count==0&&!Retired(1,999),"reset clears");
 return 3;}
}
'@
$extra=$extra.Replace('__RELAY__',$relay).Replace('__REOPEN__',$reopen).Replace('__STATE__',$state).Replace('__RESET__',$reset).Replace('__RECEIVE_ENTRY__',$transport.Substring($start,$end-$start).Replace('TransportPort','EtgMultiplayerPlugin'))
# Project production session liveness and sender retirement/send eligibility.
$session=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Session/EtgMultiplayerSession.cs'))
$timers=[regex]::Match($session,'(?ms)private const float PeerTimeout =[^;]+;\s*private const float FloorLoadPeerTimeout =[^;]+;').Value.Replace('private const float PeerTimeout','private readonly float PeerTimeout')
$timeout=[regex]::Match($session,'(?ms)private float EffectivePeerTimeout\(Peer peer\).*?^        \}').Value
$portTimeout=[regex]::Match($ct,'internal float SessionPeerTimeout\(Peer peer\)[^\r\n]+').Value
$e0=$transport.IndexOf('            foreach (KeyValuePair<PeerHandle, AuthoredAudioPeerDelivery> pair in port.authoredAudioPeers)')
$e1=$transport.IndexOf('            foreach (KeyValuePair<PeerHandle, Peer> pair in port.peers)',$e0)
$s0=$transport.IndexOf('            foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioPeers.Values)',$transport.IndexOf('            float now = Time.realtimeSinceStartup;',$e1))
$s1=$transport.IndexOf('            foreach (AuthoredAudioPeerDelivery peer in port.authoredAudioTransportState.authoredAudioSendPeers)',$s0)
if(!$timers -or !$timeout -or !$portTimeout -or $e0 -lt 0 -or $s0 -lt 0){throw 'Peer liveness projection missing'}
$extra=$extra.Replace('__SESSION_TIMERS__',$timers).Replace('__SESSION_TIMEOUT__',$timeout).Replace('__PORT_TIMEOUT__',$portTimeout).Replace('__EXPIRE__',$transport.Substring($e0,$e1-$e0).Replace('PeerHandle','int').Replace('AuthoredAudioPeerDelivery','Dest')).Replace('__SENDABLE__',$transport.Substring($s0,$s1-$s0).Replace('AuthoredAudioPeerDelivery','Dest'))
# Exercise the actual common Session.Disconnect / ReconnectCurrentClient cleanup, not a fixture-only inbox reset.
$lifecycle=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Session/EtgMultiplayerLifecycle.cs'))
$disconnect=[regex]::Match($lifecycle,'(?ms)^        private void ClearClientLinkEffects\(string phase\)\r?\n        \{.*?^        \}').Value
if(!$disconnect){throw 'Production disconnect cleanup missing'}
$extra=$extra.Replace('__DISCONNECT__',$disconnect)
$h0=$ct.IndexOf('        private sealed class ProjectileHostLane');$h1=$ct.IndexOf('        private void ProjectileAudioTick()',$h0)
$hostPort=[regex]::Match($ct,'internal uint ProjectileHostBinding\(\)[^\r\n]+').Value
if($h0 -lt 0 -or $h1 -le $h0 -or !$hostPort){throw 'Host fanout or authority adapter missing'}
$extra=$extra.Replace('__HOSTPORT__',$hostPort).Replace('__HOSTMETHODS__',$ct.Substring($h0,$h1-$h0).Replace('AuthoredAudioPeerDelivery dst;','Dest dst;').Replace('AuthoredAudioUplinkEndpoint','Endpoint'))
$arbStart=$ct.IndexOf('            internal readonly Queue<AuthoredAudioDeliveryWire.Frame> ordinary=')
$arbEnd=$ct.IndexOf('        internal sealed class AuthoredAudioTrackedEmitter',$arbStart)
$extra=$extra.Replace('__ARBITER__',($ct.Substring($arbStart,$arbEnd-$arbStart) -replace '\s*\}\s*$',''))
$lane=$text.IndexOf('        private sealed class ProjectileLane')
$laneEnd=$text.IndexOf('        private readonly Dictionary<AuthoredAudioUplinkLane,ProjectileLane>',$lane)
$play=$text.IndexOf('                    if (frame.Site==AuthoredAudioDeliveryWire.ProjectileSite)',$text.IndexOf('internal void TickAuthoredAudioPlayback'))
$playEnd=$text.IndexOf('                    if (authoredAudioPlaybackHold.ContainsKey',$play)
$extra=$extra.Replace('__LANES__',$text.Substring($lane,$laneEnd-$lane)).Replace('__PROJECTILE_PLAY__',$text.Substring($play,$playEnd-$play))
# Project the actual wrapper (both fast paths), one-use token, Source/Before/After, queue and birth.
$cap=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../../src/Presentation/EtgMultiplayerAuthoredAudioCapture.cs'))
$c0=$cap.IndexOf('        private struct ProjectileAnimationCall');$c1=$cap.IndexOf('        private static bool IsQuarantinedAuthoredAudioSource',$c0)
$i0=$ct.IndexOf('        private sealed class ProjectileAudioBorrow');$i1=$ct.IndexOf('        // Audience is frozen',$i0)
if($c0 -lt 0 -or $c1 -le $c0 -or $i0 -lt 0 -or $i1 -le $i0){throw 'Production wrapper/capture projection missing'}
$extra+=@'
public class WrappedCase {
 public class UnityEngine {public class Object {public int GetInstanceID(){return GetHashCode();}}}
 public struct Vector3 {public float x,y,z;}
 public class GameObject:UnityEngine.Object {public object component;public GameObject parent;public Vector3 position;
 public GameObject transform{get{return this;}} public T GetComponent<T>() where T:class{return component as T;}
 public T GetComponentInParent<T>() where T:class{return GetComponent<T>()??(parent==null?null:parent.GetComponentInParent<T>());}}
 public class Gun:UnityEngine.Object {} public class PlayerController:UnityEngine.Object {}
 public class Projectile:UnityEngine.Object {public bool shadow;public GameObject gameObject=new GameObject(); public UnityEngine.Object Owner;
 public tk2dSpriteAnimator spriteAnimator; public string additionalStartEventName="Play_motor_loop",onDestroyEventName="Stop_motor_loop";}
 public class tk2dSpriteAnimator:UnityEngine.Object {public GameObject gameObject,AudioBaseObject;public T GetComponentInParent<T>() where T:class{return gameObject.GetComponentInParent<T>();}}
 public class EtgMultiplayerPlugin {
 class AkSoundEngine {internal static uint PostEvent(string n,GameObject e){ProjectileAudioPost state;ProjectileAudioBefore(n,e,run,out state);
 uint v=run?id:0;if(run)native++;Action inner=callback;callback=null;if(inner!=null)inner();ProjectileAudioAfter(v,run,state);return v;}}
 static class PlayerImpactAudioWire{public static bool TryExtractToken(string s,out string t){return ImpactContract.TryExtractToken(s,out t);}}
 static bool IsShadowPlayer(UnityEngine.Object p){return false;}static bool IsShadowProjectile(Projectile p){return p.shadow;}
 static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object s){return false;}
 static int authoredAudioNativePlaybackDepth=0,playerImpactNativePlaybackDepth=0;static bool authoredAudioFastClient,authoredAudioGunHooksReady=false;
 static void AuthoredAudioBeginNativePlayback(){authoredAudioNativePlaybackDepth++;}static void AuthoredAudioEndNativePlayback(){authoredAudioNativePlaybackDepth--;}
 class Hook {public void RecordCall(long t){} public ulong NextSequence(){return 1;} public void BeginPost(){}public void EndPost(){}public bool HasPostsInFlight{get{return false;}}}
 Hook authoredAudioHookSample=new Hook(),authoredAudioPostScope=new Hook();const int AuthoredAudioNameLimit=256;
 struct AuthoredAudioEnemyOwner {public object state{get{return null;}}}struct AuthoredAudioEmitterOwner{public object lease{get{return null;}}}
 AuthoredAudioEnemyOwner CaptureAuthoredAudioEnemyOwner(UnityEngine.Object s,int t){return new AuthoredAudioEnemyOwner();}
 static AuthoredAudioEmitterOwner CaptureAuthoredAudioEmitterOwner(GameObject g){return new AuthoredAudioEmitterOwner();}
 class AuthoredAudioObservation{} class AuthoredAudioJournal<T>{public void Reserve(ulong s){}public void Cancel(ulong s){}}
 AuthoredAudioJournal<AuthoredAudioObservation> authoredAudioJournal=null;
 void ObserveAuthoredAudio(AuthoredAudioOrigin o,string n,GameObject e,UnityEngine.Object s,int t,uint id,AuthoredAudioEnemyOwner a,AuthoredAudioEmitterOwner b,ulong seq){}
 void AuthoredAudioObserveGunPost(string n,GameObject e){}
 static PlayerController primary=new PlayerController();static PlayerController AuthoredAudioPrimaryPlayer(){return primary;}
 struct AuthoredAudioOrigin{public EtgMultiplayerPlugin plugin;public object lease;public uint createdMs;public float x,y,z;public bool positionKnown;}
 object scope=new object();uint binding=37;uint LocalOriginBinding(){return binding;}AuthoredAudioOrigin CaptureAuthoredAudioOrigin(){return new AuthoredAudioOrigin{plugin=this,lease=scope};}
 class Stats{public Site7AudioTrace site7=new Site7AudioTrace();}Stats authoredAudioTransportState=new Stats();
 static class Time{public const int frameCount=1;public const float unscaledTime=1,realtimeSinceStartup=1;}
 class PlayerShot{public Shot frame=new Shot();}class Shot{public uint id=77;}Dictionary<Projectile,PlayerShot> localPlayerShots=new Dictionary<Projectile,PlayerShot>();
 PlayerShotLifecycleCountersCore playerShotLifecycleCounters=new PlayerShotLifecycleCountersCore(); bool IsClient;int mySlot=1;
 List<AuthoredAudioDeliveryWire.Frame> hostQueue=new List<AuthoredAudioDeliveryWire.Frame>();
 void StageProjectileHost(ProjectileAudioBorrow b,AuthoredAudioDeliveryWire.Frame f,float t){b.audienceFrozen=true;hostQueue.Add(f);}
 static EtgMultiplayerPlugin Instance;static Action callback;static bool run=true;static uint id=31;static int native;
 internal static int Verify(){int checks=0;
 foreach(bool client in new[]{false,true})foreach(bool fast in new[]{false,true})foreach(int site in new[]{1,2}){
 var m=new EtgMultiplayerPlugin();Instance=m;m.IsClient=client;authoredAudioFastClient=fast;
 var p=new Projectile{Owner=primary};p.gameObject.component=p;
 var a=new tk2dSpriteAnimator();a.gameObject=new GameObject{parent=p.gameObject,component=a};a.AudioBaseObject=a.gameObject;p.spriteAnimator=a;
 var trace=m.authoredAudioTransportState.site7;trace.BeginDetails(delegate{return "fixture";});int d=client?1:0;
 Action<int,int> step=delegate(int want,int posts){long before=trace.Count(d,Site7AudioTrace.Stage.Captured);int n=native;
 PostAuthoredAudio("Play_motor_loop",a.AudioBaseObject,a,site);if(trace.Count(d,Site7AudioTrace.Stage.Captured)-before!=want||native-n!=posts)
 throw new Exception("wrapped capture/client="+client+" fast="+fast+" site="+site+" index="+checks);checks++;};
 step(1,1);run=false;step(0,0);run=true;id=0;step(0,1);id=31;
 AuthoredAudioBeginNativePlayback();step(0,1);AuthoredAudioEndNativePlayback();
 p.Owner=null;step(0,1);p.Owner=primary;p.shadow=true;step(0,1);p.shadow=false;
 callback=delegate{PostAuthoredAudio("Play_motor_loop",a.AudioBaseObject,a,site);};step(1,2);
 callback=delegate{AkSoundEngine.PostEvent("Play_motor_loop",a.AudioBaseObject);};step(1,2);
 callback=delegate{m.binding++;};step(0,1);m.binding--;
 callback=delegate{m.scope=new object();};object old=m.scope;step(0,1);m.scope=old;
 p.spriteAnimator=new tk2dSpriteAnimator();step(0,1);p.spriteAnimator=a;
 long count=trace.Count(d,Site7AudioTrace.Stage.Captured);
 foreach(object component in new object[]{new Gun(),new PlayerController(),new PlayerController()})
 AkSoundEngine.PostEvent("Play_environment",new GameObject{component=component});
 AkSoundEngine.PostEvent("Play_WPN_rocket_impact_01",p.gameObject);
 if(trace.Count(d,Site7AudioTrace.Stage.Captured)!=count)throw new Exception("negative controls admitted");
 m.ProjectileAudioBirth(p,77);AkSoundEngine.PostEvent("Stop_motor_loop",p.gameObject);m.ProjectileAudioRetire(p);
 var frames=client?m.projectileAudioOutgoing.ToArray():m.hostQueue.ToArray();
 if(frames.Length!=5||frames[0].EventKind!=1||frames[3].EventKind!=2||frames[4].Kind!=4)throw new Exception("root stop/end or duplicate capture");
 string all=String.Join("|",trace.EndDetails());
 if(!all.Contains("pending-birth")||!all.Contains("zero-id")||!all.Contains("scope-or-binding-changed")||
 !all.Contains("stage=After playingId=31")||!all.Contains("kind=End")||!all.Contains("overflow=0"))throw new Exception("missing case evidence "+all);
 checks+=3;
 }return checks;}
'@
$extra+=$cap.Substring($c0,$c1-$c0)+$ct.Substring($i0,$i1-$i0)+'} public static int Run(){return EtgMultiplayerPlugin.Verify();}}'
# Exercise the real case-end hook and real 2048-row trace together. Substitute an
# in-memory destination for disk; a full ordinary queue must not be touched once.
$probeCode = [IO.File]::ReadAllText((Join-Path $PSScriptRoot '../../probes/RuntimeDiffProbe.cs'))
$probeRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($probeCode).GetRoot()
$probeMembers = ($probeRoot.Members | Where-Object { $_.Identifier.ValueText -ceq 'RuntimeDiffProbe' }).Members
$sideMethods = foreach ($name in 'TrySite7AudioSummary','Read','Member','ParseJsonString','ParseJsonInt','Num','Quote') {
    $m = @($probeMembers | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($m.Count -ne 1) { throw "Missing or ambiguous probe member: $name" }
    $m[0].ToString()
}
$extra+=@'
}
namespace EtgMultiplayer {
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
public class SidecarPressure {
    static StringBuilder disk = new StringBuilder();
    static string path = @"C:\fixture\events.ndjson";
    const BindingFlags InstanceFields = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    bool running=true; string role="host",roomName="test"; int frame=90,floor=1;
    static UTF8Encoding Utf8=new UTF8Encoding(false);
    static string EventPath(string dir,string file){return file == path+".site7_summary.ndjson" ? file : null;}
    class StreamWriter : StringWriter {
        public StreamWriter(string file,bool append,Encoding enc):base(disk) {
            if(file!=path+".site7_summary.ndjson" || !append || enc!=Utf8)throw new Exception("wrong detail destination");
        }
    }
    class File {public static void AppendAllText(string file,string data,Encoding enc) {
        if(file!=path+".site7_summary.ndjson" || enc!=Utf8)throw new Exception("wrong summary destination");
        disk.Append(data);
    }}
    class Logger { public static void LogWarning(string message){throw new Exception(message);} }
    Queue<int> rows=new Queue<int>(); int dropped;
    void Add(string kind,string payload){if(rows.Count==8192){dropped++;return;}rows.Enqueue(0);}
    class State {public Site7AudioTrace site7=new Site7AudioTrace();}
    class Mod {public State authoredAudioTransportState=new State();}
    static Mod mod=new Mod();
    static MemberInfo syncModInst=typeof(SidecarPressure).GetField("mod",BindingFlags.Static|BindingFlags.NonPublic);
    public static string Run(){
        var p=new SidecarPressure();for(int i=0;i<8192;i++)p.rows.Enqueue(i);
        var t=mod.authoredAudioTransportState.site7;t.BeginDetails(null);
        var f=new AuthoredAudioDeliveryWire.Frame{Site=7,Name=new string('x',1600)+"\"\\\nTAIL"};
        for(int i=0;i<2050;i++)t.Detail(true,f,"row"+i);
        disk.Length=0;p.TrySite7AudioSummary("{\"caseId\":\"s7\",\"actorSlot\":2}");
        if(p.dropped!=0||p.rows.Count!=8192||t.Detailed)throw new Exception("ordinary queue touched or batch not drained");
        return disk.ToString();
    }
'@
$extra+=($sideMethods -join [Environment]::NewLine)+'}'
$pre='namespace EtgMultiplayer { internal static class WireProtocol { internal const uint Magic=0x4D475445; internal const int MaxInnerPayload=1164; }'
$impactClass='internal static class ImpactContract {private const int TokenMax=48;'+$impact.Substring($i,$j-$i)+'}'
Add-Type -TypeDefinition ($wire+[Environment]::NewLine+$expected+[Environment]::NewLine+$pre+$impactClass+$text.Substring($a,$b-$a)+$fixture+$extra+'}') -CompilerOptions '/langversion:5'
"PASS $([EtgMultiplayer.WrappedCase]::Run()) wrapped source/evidence checks; $(([EtgMultiplayer.EtgMultiplayerPlugin]::new()).Run()) recovery/eviction/disconnect timelines; $(([EtgMultiplayer.EtgMultiplayerPlugin]::new()).HostRun()) H2C direct/retry/FIFO/expiry/rebind/native-ID timeline; $(([EtgMultiplayer.DeliveryEntry]::new()).Run()) downlink entry checks; $(([EtgMultiplayer.BirthCheck]::new()).Run()) audio-identity and silent-1000 checks; $([EtgMultiplayer.Test]::Run()) production-ledger checks; $([EtgMultiplayer.WirePathTest]::Run()) codec/relay/ledger/C9 checks; $([EtgMultiplayer.PlaybackHarness]::VerifyEvidence()) playback evidence checks; native callbacks simulated"


$caseRows = @([EtgMultiplayer.SidecarPressure]::Run().TrimEnd().Split([char]10) | ConvertFrom-Json)
if ($caseRows.Count -ne 2050) {throw "Wrong sidecar row count: $($caseRows.Count)"}
for ($k=0;$k -lt 2048;$k++) {
    $r=$caseRows[$k]
    if ($r.type -cne 'site7_audio_detail' -or $r.payload.caseId -cne 's7' -or $r.payload.actorSlot -ne 2 -or
        !$r.payload.detail.Contains("stage=row$k playingId=") -or !$r.payload.detail.EndsWith(('"'+'\'+[char]10+'TAIL'))) {
        throw "Truncated, misordered or misattributed sidecar detail $k"
    }
}
if ($caseRows[2048].type -cne 'site7_audio_detail' -or $caseRows[2048].payload.detail -cne 'overflow=2' -or
    $caseRows[2049].type -cne 'site7_audio_summary') {throw 'Final overflow or summary missing'}
'PASS Site7 sidecar: ordinary=8192 unchanged, details=2048 ordered, overflow=2, summary=1; long escaped tails retained'

# Reuse the World test's C#5 projection of the complete ordinary journal, relay,
# host playback and inbox. Only the network/Unity boundaries are fixture seams.
& {
 . (Join-Path $PSScriptRoot '../World/test_r24_a_pickups.ps1') -ProjectionOnly
 $pressure=@'
        void RelayDuckTenure(){
            var c=new EtgMultiplayerPlugin(true);var rx=new EtgMultiplayerPlugin(true);
            var player=GameManager.Instance.PrimaryPlayer;var manager=GameManager.Instance.gameObject;
            var oldGun=new Gun{CurrentOwner=player,gameObject=new GameObject()};
            var gun=new Gun{CurrentOwner=player,gameObject=new GameObject()};
            Peer a=Attach(c,Guid.NewGuid());
            var b=new Peer{handle=new PeerHandle{id=2},assignedSlot=2,originBinding=42};
            peers.Add(b.handle,b);Tick();audio.Clear();var dst=authoredAudioPeers[b.handle];
            rx.mySlot=(byte)b.assignedSlot;rx.localOriginBinding=b.originBinding;
            Action<byte[]> receive=delegate(byte[] packet){
                Instance=rx;rx.HandleAuthoredAudioDelivery(packet);rx.TickAuthoredAudioPlayback();
                Instance=this;HandleAuthoredAudioDeliveryAck(rx.Only(A.Ack),b);
            };
            receive(A.Encode(new A.Frame{Kind=A.Open,Stream=dst.sender.Stream},ProtocolRevision));
            c.Tick();c.Ack(Accept(a,c.Only(A.Open)));var ep=authoredAudioUplinks[a.handle];
            Instance=c;player.CurrentGun=oldGun;AuthoredAudioOrigin origin;
            var old=c.AuthoredAudioTenureForGun(oldGun,out origin);player.CurrentGun=gun;
            authoredAudioDuckReady=true;
            Func<string,A.Frame> capture=delegate(string name){
                Instance=c;AuthoredAudioGunPostPrefix(name,manager,true);c.Tick();A.Frame f;
                if(!A.TryRead(c.Only(A.Event),ProtocolRevision,out f) || f.Site!=6 || f.Name!=name)
                    throw new Exception("missing captured Site6 "+name);
                return f;
            };
            Func<A.Frame> deliver=delegate{
                ulong n;byte[] packet;A.Frame f;
                if(!dst.sender.TryBeginSend(Time.realtimeSinceStartup,out n,out packet) || !A.TryRead(packet,ProtocolRevision,out f))
                    throw new Exception("missing B handoff");
                dst.sender.Sent(n,Time.realtimeSinceStartup,true);receive(packet);return f;
            };
            int start=manager.posts;
            var lower=capture(AuthoredAudioDuckLower);c.Ack(Accept(a,A.Encode(lower,ProtocolRevision)));
            Check(manager.posts==start+1 && ep.lane.emitters[lower.EmitterLease].duckLowered,"Host lowered once");
            var rel=deliver();var target=rx.authoredAudioPlaybackEmitters[rel.EmitterLease];
            Check(rel.Name==AuthoredAudioDuckLower && target.duckLowered && manager.posts==start+2,"B lowered once via relay");
            var live=capture(AuthoredAudioDuckStop);var stale=live;stale.Guid=old.guid;
            Check(old.gunId==live.OwnerId && stale.Guid!=live.Guid && A.ValidEvent(stale) &&
                ep.binding==a.originBinding && live.OwnerSlot==lower.OwnerSlot && live.OwnerId==lower.OwnerId &&
                live.OwnerLease==lower.OwnerLease && live.EmitterLease==lower.EmitterLease && live.Guid==lower.Guid,
                "same source binding, slot, gun id and leases; only stale tenure differs");
            Accept(a,A.Encode(stale,ProtocolRevision));
            Check(ep.inbox.Count==0 && ep.stalledCount==0 && dst.sender.Count==0 && dst.ordinary.Count==0 &&
                manager.posts==start+2 && ep.lane.emitters[live.EmitterLease].duckLowered && target.duckLowered,
                "old tenure retired without host restore, B handoff or change to either Lower");
            live.Sequence++;live.CaptureSequence++;Accept(a,A.Encode(live,ProtocolRevision));
            Check(manager.posts==start+3 && manager.lastPosted==AuthoredAudioDuckStop && !ep.lane.emitters[live.EmitterLease].duckLowered &&
                target.duckLowered,"correct Stop restores Host exactly once before B receives");
            var end=deliver();
            Check(end.Guid==live.Guid && end.Name==AuthoredAudioDuckStop && end.EmitterLease==rel.EmitterLease &&
                manager.posts==start+4 && manager.lastPosted==AuthoredAudioDuckStop && !target.duckLowered &&
                dst.sender.Count==0 && rx.authoredAudioInbox.Count==0,"correct Stop restores B exactly once");
            live.Sequence++;live.CaptureSequence++;Accept(a,A.Encode(live,ProtocolRevision));
            Check(manager.posts==start+4 && dst.sender.Count==0 && dst.ordinary.Count==0 && ep.inbox.Count==0,"repeat Stop restores neither");
            Console.WriteLine("A->Host->B Site6 same binding/leases/gun, old tenure: stale restores Host=0 B=0 relay=0; correct Host=1 B=1; repeat=0");
        }
        void UplinkStops(){
            var c=new EtgMultiplayerPlugin(true);var player=GameManager.Instance.PrimaryPlayer;
            var gun=new Gun{CurrentOwner=player,gameObject=new GameObject()};gun.gameObject.component=gun;player.CurrentGun=gun;
            Peer a=Attach(c,Guid.NewGuid());Tick();audio.Clear();c.Tick();c.Ack(Accept(a,c.Only(A.Open)));
            c.GunEvent("Play_WPN_gun_shot_01");c.Tick();A.Frame gunFrame;
            Check(A.TryRead(c.Only(A.Event),ProtocolRevision,out gunFrame),"actual A gun identity");
            var ep=authoredAudioUplinks[a.handle];ulong seq=0;
            Action<A.Frame> send=delegate(A.Frame x){x.Sequence=++seq;x.CaptureSequence=seq;Accept(a,A.Encode(x,ProtocolRevision));
                Check(ep.inbox.Count==0 && ep.stalledCount==0,"actual uplink retired without retry");};
            var other=gunFrame;other.Site=6;other.Name=AuthoredAudioPlaybackLower;other.EmitterLease+=100;other.OwnerLease+=100;
            other.Guid="s"+other.OwnerSlot+":g"+other.OwnerId+":t999";
            var manager=GameManager.Instance.gameObject;int before=manager.posts;
            send(other);Check(manager.posts==before+1 && ep.lane.emitters[other.EmitterLease].duckLowered,"control gun lowered");
            var duck=gunFrame;duck.Site=6;duck.Name=AuthoredAudioDuckStop;
            send(duck);Check(manager.posts==before+1 && ep.lane.emitters.Count==1 && !ep.lane.emitters.ContainsKey(duck.EmitterLease)
                && ep.lane.emitters[other.EmitterLease].duckLowered,"absent gun: no manager post, allocation or cross-gun restore");
            send(gunFrame);var target=ep.lane.emitters[gunFrame.EmitterLease];
            send(duck);Check(manager.posts==before+1 && ep.lane.emitters.Count==2 && !target.duckLowered &&
                ep.lane.emitters[other.EmitterLease].duckLowered,"existing unlowered gun: no restore");
            duck.Name=AuthoredAudioPlaybackLower;send(duck);
            Check(manager.posts==before+2 && manager.lastPosted==AuthoredAudioPlaybackLower && target.duckLowered,"matching Lower on manager");
            duck.Name=AuthoredAudioDuckStop;var stale=duck;stale.OwnerLease++;send(stale);
            Check(manager.posts==before+2 && target.duckLowered,"same emitter id, mismatched owner cannot restore");
            send(duck);Check(manager.posts==before+3 && manager.lastPosted==AuthoredAudioDuckStop && !target.duckLowered,"matching Stop exactly once");
            send(duck);Check(manager.posts==before+3 && !target.duckLowered && ep.lane.emitters.Count==2 &&
                ep.lane.emitters[other.EmitterLease].duckLowered,"repeat Stop consumed without disturbing other lease");
            Console.WriteLine("A->Host Site6 manager Stop posts: absent=0 unlowered=0 stale=0 matched=1 repeat=0; other lease stays lowered");
        }
        void Pressure(){
            var c=new EtgMultiplayerPlugin(true);var player=GameManager.Instance.PrimaryPlayer;
            var gun=new Gun{CurrentOwner=player,gameObject=new GameObject()};gun.gameObject.component=gun;player.CurrentGun=gun;
            Peer a=Attach(c,Guid.NewGuid());
            var b=new Peer{handle=new PeerHandle{id=2},assignedSlot=2,originBinding=42};
            var q=new Peer{handle=new PeerHandle{id=3},assignedSlot=3,originBinding=55};
            peers.Add(b.handle,b);peers.Add(q.handle,q);Tick();audio.Clear();
            var slow=authoredAudioPeers[b.handle];var quick=authoredAudioPeers[q.handle];
            foreach(var d in authoredAudioPeers.Values)Check(d.sender.Acknowledge(d.sender.Stream,0),"open listener");
            var f=new A.Frame{Site=7,Kind=A.Event,EventKind=A.StartPlay,OwnerSlot=1,OwnerLease=a.originBinding,
                Guid="Stop_pressure",Name="Play_pressure",SourcePostSeq=1,BorrowGen=1,ShotWireId=1,Stream=slow.sender.Stream};
            for(int i=0;i<64;i++){f.Sequence=slow.sender.NextSequence;f.ShotWireId=(uint)(i%62+1);
                if(i>=62){f.Kind=A.End;f.EventKind=A.StopLoop;f.Name="End";f.Guid="projectile";f.SourcePostSeq=2;}
                Check(slow.sender.EnqueueOwned(A.Encode(f,ProtocolRevision)),"slow B final two End slots");}
            c.Tick();c.Ack(Accept(a,c.Only(A.Open)));c.GunEvent("Play_WPN_gun_shot_01");c.Tick();var packet=c.Only(A.Event);
            c.Ack(Accept(a,packet));var ep=authoredAudioUplinks[a.handle];
            Check(ep.inbox.Count==0 && ep.lane.emitters.Count==1 && Relay(quick.sender,A.Event).Site==5 && slow.ordinary.Count==1,
                "full B cannot pin A's Site5 at host or C");
            A.Frame duck;if(!A.TryRead(packet,ProtocolRevision,out duck))throw new Exception("gun fixture");
            duck.Sequence++;duck.CaptureSequence++;duck.EmitterLease++;duck.Site=6;duck.Name=AuthoredAudioPlaybackLower;
            Accept(a,A.Encode(duck,ProtocolRevision));Check(ep.inbox.Count==0 && Relay(quick.sender,A.Event).Site==6 && slow.ordinary.Count==2,
                "full B cannot pin A's Site6 at host or C");
            GunEvent();Tick();Time.realtimeSinceStartup+=5;
            Check(slow.sender.Count==64 && slow.ordinary.Count==3 && Relay(quick.sender,A.Event).OwnerSlot==0,
                "full B remains online without ACK while real host gun reaches C");
            audio.Clear();Relay(authoredAudioPeers[a.handle].sender,A.Event);
            A.Frame play;Check(A.TryRead(packet,ProtocolRevision,out play),"decode real captured gun");
            ulong seq=duck.Sequence;
            for(int i=3;i<64;i++){
                play.Sequence=++seq;play.CaptureSequence=seq;
                Accept(a,A.Encode(play,ProtocolRevision));
                Check(Relay(quick.sender,A.Event).Name=="Play_WPN_gun_shot_01","healthy relay while secondary fills");
            }
            Check(slow.ordinary.Count==64 && slow.sender.Count==64,"both slow buffers full with no ACK");
            // Project the Unity ownership boundary, not the transport: use the production shared
            // reserve/complete journal ahead of a real Host gun callback.
            for(byte site=1;site<=4;site++){
                var go=new GameObject();var enemy=new EnemyState{authoredAudioLease=new object(),guid="enemy"};
                ulong id=authoredAudioPostScope.NextSequence();
                var ob=new AuthoredAudioObservation{sequence=id,site=site,source=go,emitter=go,positionKnown=true,
                    eventName="Play_Enemy",owner=new AuthoredAudioEnemyOwner{id=site,site=site,guid="enemy",source=go,
                    state=enemy,lease=enemy.authoredAudioLease},emitterOwner=new AuthoredAudioEmitterOwner{lease=go,emitter=go}};
                enemyStates.Add(site,enemy);
                Check(authoredAudioJournal.Reserve(id)&&authoredAudioJournal.Complete(id,ob),"actual shared journal admission");
            }
            GunEvent();Tick();Time.realtimeSinceStartup+=1;audio.Clear();
            for(byte site=1;site<=5;site++){
                Check(Relay(quick.sender,A.Event).Site==site && Relay(authoredAudioPeers[a.handle].sender,A.Event).Site==site,
                    "mixed journal head advances for both healthy listeners");
            }
            var lost=duck;lost.EmitterLease=play.EmitterLease;lost.Sequence=++seq;lost.CaptureSequence=seq;
            Accept(a,A.Encode(lost,ProtocolRevision));Check(Relay(quick.sender,A.Event).Name==lost.Name && slow.ordinary.Count==64,"missed Lower on B's existing Site5 gun, C got it");
            lost.Name=AuthoredAudioDuckStop;lost.Sequence=++seq;lost.CaptureSequence=seq;
            Accept(a,A.Encode(lost,ProtocolRevision));Check(Relay(quick.sender,A.Event).Name==lost.Name && slow.ordinary.Count==64,"orphan inverse cannot become B terminal");
            b.loadedFloor=0;b.lastRx=9;Time.realtimeSinceStartup=9;
            c.GunEvent("Stop_WPN_gun_loop_01");c.Tick();A.Frame cease;
            Check(A.TryRead(c.Only(A.Event),ProtocolRevision,out cease) && cease.Name=="Stop_WPN_gun_loop_01" &&
                cease.OwnerLease==play.OwnerLease && cease.EmitterLease==play.EmitterLease && cease.Guid==play.Guid,"actual captured Cease on same gun tenure");
            Time.realtimeSinceStartup=9;
            var noPlay=cease;noPlay.EmitterLease=duck.EmitterLease;noPlay.Sequence=++seq;noPlay.CaptureSequence=seq;
            Accept(a,A.Encode(noPlay,ProtocolRevision));Check(quick.sender.Count==0 && slow.ordinary.Count==64,"duck-only gun never earned a Site5 Cease");
            play=cease;play.Sequence=++seq;play.CaptureSequence=seq;
            Accept(a,A.Encode(play,ProtocolRevision));Check(Relay(quick.sender,A.Event).Name==play.Name,"C gun Stop");
            play.Sequence=++seq;play.CaptureSequence=seq;Accept(a,A.Encode(play,ProtocolRevision));
            Check(quick.sender.Count==0 && slow.ordinary.Count==65,"one Cease discharges that firing cycle on B and C");
            duck.Sequence=++seq;duck.CaptureSequence=seq;duck.Name=AuthoredAudioDuckStop;
            Accept(a,A.Encode(duck,ProtocolRevision));Check(Relay(quick.sender,A.Event).Name==duck.Name,"C duck restore");
            play.Sequence=++seq;play.CaptureSequence=seq;play.Kind=A.End;
            Accept(a,A.Encode(play,ProtocolRevision));Check(Relay(quick.sender,A.End).Site==5,"C End");
            Check(ep.inbox.Count==0 && slow.ordinary.Count==67 && slow.sender.Count==64,"ingress retired, three ordered debts above full FIFO");
            Tick();Check(object.ReferenceEquals(slow,authoredAudioPeers[b.handle]) && slow.ordinary.Count==67,"9s loading retains B sender, no handoffs while quiet");
            b.lastRx=0;b.loadedFloor=hostFloorCounter;Time.realtimeSinceStartup=10;
            for(int i=0;i<64;i++)Relay(slow.sender,i<62?A.Event:A.End);
            var got=new List<A.Frame>();
            while(slow.ordinary.Count!=0){
                slow.FlushOrdinary(ProtocolRevision);
                while(slow.sender.Count!=0)got.Add(Relay(slow.sender,got.Count==66?A.End:A.Event));
            }
            Check(got.Count==67 && got[64].Name=="Stop_WPN_gun_loop_01" && got[65].Name==AuthoredAudioDuckStop &&
                got[66].Kind==A.End && got[66].EmitterLease==got[64].EmitterLease,"B ACK recovery preserves order and exact lease");
            var rx=new EtgMultiplayerPlugin(true);rx.mySlot=2;rx.localOriginBinding=42;
            rx.HandleAuthoredAudioDelivery(A.Encode(new A.Frame{Kind=A.Open,Stream=81},ProtocolRevision));
            ulong order=0;
            Action<A.Frame> pump=delegate(A.Frame x){x.Stream=81;x.Sequence=++order;var bytes=A.Encode(x,ProtocolRevision);
                rx.HandleAuthoredAudioDelivery(bytes);rx.TickAuthoredAudioPlayback();rx.HandleAuthoredAudioDelivery(bytes);rx.TickAuthoredAudioPlayback();};
            var manager=GameManager.Instance.gameObject;int before=manager.posts;
            pump(got[0]);pump(got[1]);var activeGun=rx.authoredAudioPlaybackEmitters[got[0].EmitterLease].gameObject;
            Check(activeGun.posts==1 && activeGun.lastPosted=="Play_WPN_gun_shot_01" && manager.posts==before+1 && manager.lastPosted==AuthoredAudioPlaybackLower,"real playback posts to gun and manager");
            var orphan=got[0];orphan.Site=6;orphan.Name=AuthoredAudioDuckStop;pump(orphan);orphan.EmitterLease+=800;pump(orphan);
            Check(rx.authoredAudioPlaybackEmitters.Count==2 && manager.posts==before+1 && activeGun.posts==1 &&
                rx.authoredAudioPlaybackEmitters[got[1].EmitterLease].duckLowered,"two orphan stops: zero native calls, no emitter, other duck alive");
            pump(got[64]);pump(got[65]);pump(got[66]);
            Check(activeGun.lastPosted=="Stop_WPN_gun_loop_01" && activeGun.posts==2 && manager.lastPosted==AuthoredAudioDuckStop &&
                manager.posts==before+2 && rx.authoredAudioInbox.Count==0,"real matched restores once despite duplicates; correct native targets");
            Console.WriteLine("9s grace/10s resume: Play_WPN_gun_shot_01 -> Stop_WPN_gun_loop_01 once; no-Play/repeat Cease=0; Site6 Restore=1 manager, End=1; orphan Restore=0 manager");
        }
'@
 # Bind only the explicit fixture enemy/source and emitter identity at the Unity seam.
 $cs=$cs.Replace('AuthoredAudioEnemyOwner owner,UnityEngine.Object source,int site){return false;}',
   'AuthoredAudioEnemyOwner owner,UnityEngine.Object source,int site){return owner.state!=null && owner.site==site && object.ReferenceEquals(owner.state.authoredAudioLease,owner.lease) && object.ReferenceEquals(owner.source,source);}')
 $cs=$cs.Replace('AuthoredAudioEmitterOwner owner,GameObject go){return false;}',
   'AuthoredAudioEmitterOwner owner,GameObject go){return go!=null && object.ReferenceEquals(owner.emitter,go) && object.ReferenceEquals(owner.lease,go);}')
 $cs=$cs.Replace('public int posts, stops;','public int posts, stops; public string lastPosted;').Replace('go.posts++;return 1;','go.lastPosted=name;go.posts++;return 1;')
 $cs=$cs.Replace('        static void Run(Action test){',([regex]::Match($ct,'partial void ReadProjectileSessionTimeout\(Peer peer,ref float timeout\) \{[^}]+\}').Value)+[Environment]::NewLine+'        static void Run(Action test){')
 $cs=$cs.Replace('        static void Run(Action test){',$pressure+[Environment]::NewLine+'        static void Run(Action test){')
 $start=$cs.IndexOf('            Run(delegate {new EtgMultiplayerPlugin().Rejoin(1);});')
 $stop=$cs.IndexOf('            Console.WriteLine("R24A checks=', $start)
 if($start -lt 0 -or $stop -lt 0){throw 'ordinary pressure entry not found'}
 $cs=$cs.Remove($start,$stop-$start).Insert($start,'            Run(delegate {new EtgMultiplayerPlugin().UplinkStops();}); Run(delegate {new EtgMultiplayerPlugin().RelayDuckTenure();}); Run(delegate {new EtgMultiplayerPlugin().Pressure();});'+[Environment]::NewLine)
 Invoke-H2Fixture Site7OrdinaryPressure $cs $files
}
