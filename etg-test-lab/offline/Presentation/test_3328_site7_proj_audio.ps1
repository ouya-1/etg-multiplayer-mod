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
internal class PlaybackHarness {
 internal static readonly List<string> posted=new List<string>(); internal static readonly List<uint> stopped=new List<uint>();
 class AkSoundEngine { public static uint PostEvent(string n,GameObject g){posted.Add(n);return (uint)posted.Count;} public static void StopPlayingID(uint id){stopped.Add(id);} }
 class GameObject {public GameObject(string ignored){} public GameObject transform{get{return this;}} public Vector3 position;public void AddComponent<T>(){}}
 class Vector3{public Vector3(float x,float y,float z){}} class AkGameObj{}
 class UnityEngine{public class Object{public static void Destroy(GameObject g,float t){}}}
 class IHost{public Func<int,uint> resolve;public int LocalSlot(){return 3;} public uint ProjectileBinding(int slot){return resolve(slot);}
 public void BeginNative(){} public void EndNative(){} public AuthoredAudioDeliveryInbox Inbox;}
 readonly IHost host=new IHost();
 __LANES__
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
 internal class Dest {public Peer connection;public uint binding;public AuthoredAudioDeliverySender sender;}
 internal class Endpoint {public int handle,slot;public uint binding;}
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
 class ProjectileAudioBorrow {internal uint shot;}
 __HOSTPORT__
 __HOSTMETHODS__
 Dest AddHostTarget(int n,uint binding,bool ready){
   var p=new Peer{handle=n,assignedSlot=n,originBinding=binding,recoveryRequired=!ready};
   var d=new Dest{connection=p,binding=binding,sender=new AuthoredAudioDeliverySender((ulong)(20+n),255,false,true){Site7=authoredAudioTransportState.site7}};
   peers[n]=p;authoredAudioPeers[n]=d;return d;
 }
 public int HostRun(){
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
    slow.binding=500;StageProjectileHost(birth,f,6);slow.connection.recoveryRequired=false;FlushProjectileHost(8);Check(slow.sender.Count==0 && projectileHostPending==0,"deadline inclusive");
    slow.connection.recoveryRequired=true;for(int i=0;i<70;i++)StageProjectileHost(birth,f,9);
    Check(projectileHostPending==64 && authoredAudioTransportState.site7.Count(0,Site7AudioTrace.Stage.Full)==6,"bounded pressure");
    peers.Remove(1);FlushProjectileHost(9.1f);Check(projectileHostPending==0 && slow.sender.Count==0,"leave clears pressure");
    var later=AddHostTarget(1,501,false);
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
 var dst=new Peer{assignedSlot=3,originBinding=55,recoveryRequired=true};
 var d=new Dest{connection=dst,binding=55,sender=new AuthoredAudioDeliverySender(7,255,false,true)};peers[3]=dst;authoredAudioPeers[3]=d;
 var a=new Endpoint{handle=1,slot=1,binding=37};var b=new Endpoint{handle=2,slot=2,binding=42};
 var f=new AuthoredAudioDeliveryWire.Frame{Stream=2,Sequence=1,Site=7,Kind=1,OwnerSlot=1,OwnerLease=37,ShotWireId=11,BorrowGen=1,SourcePostSeq=1,Guid="projectile",Name="Play_a",EventKind=1};
 peers[1]=remotePlayers[1]=new Peer{assignedSlot=1,originBinding=37};bool r;
 Check(Relay(this,a,f,out r)&&r&&d.sender.NextSequence==1,"recovering listener was assigned an unseen source");
 remotePlayers.Remove(1);peers.Remove(1);dst.recoveryRequired=false;peers[2]=remotePlayers[2]=new Peer{assignedSlot=2,originBinding=42};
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
$extra=$extra.Replace('__HOSTPORT__',$hostPort).Replace('__HOSTMETHODS__',$ct.Substring($h0,$h1-$h0).Replace('AuthoredAudioPeerDelivery dst;','Dest dst;'))
$lane=$text.IndexOf('        private sealed class ProjectileLane')
$laneEnd=$text.IndexOf('        private readonly Dictionary<AuthoredAudioUplinkLane,ProjectileLane>',$lane)
$play=$text.IndexOf('                    if (frame.Site==AuthoredAudioDeliveryWire.ProjectileSite)',$text.IndexOf('internal void TickAuthoredAudioPlayback'))
$playEnd=$text.IndexOf('                    if (authoredAudioPlaybackHold.ContainsKey',$play)
$extra=$extra.Replace('__LANES__',$text.Substring($lane,$laneEnd-$lane)).Replace('__PROJECTILE_PLAY__',$text.Substring($play,$playEnd-$play))
$pre='namespace EtgMultiplayer { internal static class WireProtocol { internal const uint Magic=0x4D475445; internal const int MaxInnerPayload=1164; }'
$impactClass='internal static class ImpactContract {private const int TokenMax=48;'+$impact.Substring($i,$j-$i)+'}'
Add-Type -TypeDefinition ($wire+[Environment]::NewLine+$expected+[Environment]::NewLine+$pre+$impactClass+$text.Substring($a,$b-$a)+$fixture+$extra+'}') -CompilerOptions '/langversion:5'
"PASS $(([EtgMultiplayer.EtgMultiplayerPlugin]::new()).Run()) recovery/eviction/disconnect timelines; $(([EtgMultiplayer.EtgMultiplayerPlugin]::new()).HostRun()) H2C direct/retry/FIFO/expiry/rebind/native-ID timeline; $(([EtgMultiplayer.DeliveryEntry]::new()).Run()) downlink entry checks; $(([EtgMultiplayer.BirthCheck]::new()).Run()) audio-identity and silent-1000 checks; $([EtgMultiplayer.Test]::Run()) production-ledger checks; $([EtgMultiplayer.WirePathTest]::Run()) codec/relay/ledger/C9 checks; native callbacks simulated"
