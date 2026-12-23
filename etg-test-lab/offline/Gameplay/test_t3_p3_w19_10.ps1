# T3-P3-W19-10: compile each production file in its own C#5 scope, with offline native doubles.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
$combat = 'src/Gameplay/Combat/'
$flow = Source ($combat + 'EtgMultiplayerProjectileBirthRuntime.cs')
$speed = Source ($combat + 'EtgMultiplayerEnemyProjectileSpeed.cs')
$state = Source ($combat + 'EtgMultiplayerProjectilesState.cs')
$projectiles = Source ($combat + 'EtgMultiplayerProjectiles.cs')
if ($flow -match 'partial class EtgMultiplayerPlugin' -or $flow -notmatch 'internal static class ProjectileBirthGroupFlow') { throw 'birth owner' }
if ($speed -notmatch 'harmony\.Patch\(' -or $speed -notmatch 'public static void EnemyProjectileSpeedPostfix\(ref float __result\)') { throw 'speed hook' }

# Import the real field declarations referenced by the flow; do not shadow a production alias.
$keys = [regex]::Matches($flow,'\bprojectilesState\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$stateRows = @($state -split '\r?\n' | Where-Object {
    if ($_ -match '^\s*internal (?!.*\{ get\b).*;') {
        $line = $_
        foreach ($key in $keys) { if ($line -match ("\b" + $key + "\b")) { return $true } }
    }
    return $false
})
function Decl([string]$body, [string]$pattern) {
    $match = [regex]::Match($body,$pattern)
    if (!$match.Success) { throw "production declaration missing: $pattern" }
    $match.Value
}
$member = Decl $projectiles '(?ms)^        internal sealed class BirthBatchMember\b.*?^        \}'
$hide = Decl $projectiles '(?ms)^        internal sealed class PreparedHideState\b.*?^        \}'
$netKeys = [regex]::Matches(($flow + $speed),'\b(?:state|live)\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
$netRows = foreach ($key in $netKeys) { Decl $projectiles ("(?m)^            public [^\r\n;]+ " + $key + "(?: = [^;]+)?;") }
$physical = @('ProjectileHeaderSize','ProjectileSourceOffset','ProjectileRecordSize','MaxProjectileSnapshotRecords','RemoteProjectileExtrapolationLimit','BirthGroupTraceCapacity','MsgProjectileSnapshot')
$constants = foreach ($key in $physical) { Decl $projectiles ("(?m)^        (?:private|internal) const \w+ " + $key + " = [^;]+;") }
$wire = Source 'src/Networking/EtgMultiplayerProtocol.cs'
$rev = Decl $wire 'public const byte Revision = \d+;'
$flag = Decl $wire 'internal const byte BirthMemberPacket = [\w]+;'
$magic = Decl (Source 'src/Runtime/EtgMultiplayerMod.cs') 'private const uint Magic = [\w]+;'
$identityRevision = Decl (Source 'src/Session/EtgMultiplayerIdentity.cs') 'internal const byte ProtocolRevision = WireProtocol\.Revision;'
$revisionBinding = Decl (Source 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs') 'private const byte ProtocolRevision = EtgMultiplayer\.ParticipantIdentityFlow\.ProtocolRevision;'
$projection = @"
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
 internal sealed class EtgMultiplayerProjectilesState {
$($stateRows -join [Environment]::NewLine)
 }
 internal static class WireProtocol { $rev }
 internal sealed class ParticipantIdentityFlow { $identityRevision }
 internal static class ShotRecordLayout { $flag }
 public partial class EtgMultiplayerPlugin {
 $magic $revisionBinding
 $($constants -join [Environment]::NewLine)
 $member
 $hide
 internal sealed partial class NetworkProjectile {
 $($netRows -join [Environment]::NewLine)
 }
 }
}
"@
$doubles = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace HarmonyLib {
 public class Harmony { public void Patch(MethodInfo method, HarmonyMethod postfix) {} }
 public class HarmonyMethod { public HarmonyMethod(Type t, string name) {} }
 public static class AccessTools {
  public static FieldInfo Field(Type t, string name) { return null; }
  public static MethodInfo Method(Type t, string name) { return null; }
 }
}
namespace UnityEngine {
 public class Object { public bool destroyed; public static void Destroy(Object o) { o.destroyed = true; } }
 public class GameObject : Object {
  public List<object> parts = new List<object>();
  public void GetComponentsInChildren<T>(bool inactive, List<T> dst) where T:class {
   dst.Clear(); foreach(object p in parts) if(p is T) dst.Add((T)p);
  }
 }
 public class Renderer { public bool enabled; }
 public class Collider { public bool enabled; }
 public class Rigidbody2D { public bool simulated; }
 public struct Vector2 { public float x,y; public static Vector2 zero {get{return new Vector2();}} }
 public struct Vector3 { public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;} }
 public class Transform { public Vector3 position; }
 public static class Time { public static int frameCount=12; public static float unscaledTime=1f,unscaledDeltaTime=.02f; }
}
public static class BraveTime { public static float DeltaTime=.02f; }
public class ForgeHammerController {}
public class BossStatuesController { public AIBulletBank bulletBank; }
public class AIBulletBank { public T GetComponent<T>() where T:class { return null; } }
public class SpeculativeRigidbody { public bool enabled=true,CollideWithTileMap; public Vector2 Velocity; public void Reinitialize() {} }
public class Projectile {
 public bool enabled=true,collidesWithPlayer,IsReflectedBySword;
 public Transform transform=new Transform(); public GameObject gameObject=new GameObject();
 public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody(); public event Action<Projectile> OnDestruction;
 public void UpdateCollisionMask() {} public void OnDespawned() {}
}
public class ArcProjectile : Projectile {}
public enum CollisionLayer { HighObstacle,LowObstacle,EnemyCollider,EnemyHitBox,PlayerHitBox }
public static class CollisionMask { public static int LayerToMask(params CollisionLayer[] ls){return 1;} }
public class PlayerStats {}
public class PlayerController {}
namespace EtgMultiplayer {
 internal interface IEtgSessionRoleView {bool SessionStarted{get;} bool Hosting{get;} bool IsClient{get;}}
 internal static class PlayerStatsWire {public const int EnemyProjectileSpeedPosition=0;}
 public partial class EtgMultiplayerPlugin {
  private static EtgMultiplayerPlugin Instance;
  public const int MaxPeers=3;
  private class Peer {} private class Stats {public float ValueFor(int s,int p,float d){return d;}}
  private Stats statsTable; private Dictionary<int,Peer> statsReportOwners; private Peer FindPeerBySlot(int s){return null;}
  private bool CoopSlotConnected(int s){return false;} private void RefreshPlayerStatsFloor(){}
  private IEtgSessionRoleView CreateSessionRoleView(){return null;}
  internal static readonly bool birthGroupOff=false;
  private static readonly bool birthGroupTrace=true,birthGroupDiag=false;
  private readonly EtgMultiplayerProjectilesState projectilesState=new EtgMultiplayerProjectilesState();
  private readonly Dictionary<int,byte[]> scratch=new Dictionary<int,byte[]>();
  private readonly List<byte[]> attempts=new List<byte[]>(); private int failOn,started,returned,leaseSends;
  private byte[] ProjectileChunkScratch(int n){byte[] b;if(!scratch.TryGetValue(n,out b))scratch[n]=b=new byte[ProjectileHeaderSize+n*ProjectileRecordSize];return b;}
  private void WriteProjectileRecord(byte[] b,int off,NetworkProjectile s){ProjectileWire.WriteUInt32(b,off,s.id);}
  private bool BroadcastProjectilePacket(byte[] b){attempts.Add((byte[])b.Clone());return attempts.Count!=failOn;}
  private bool CreateRemoteProjectileCore(NetworkProjectile s,bool staged){
   if(!staged)throw new Exception("not staged"); var p=s.projectile=new Projectile();
   p.gameObject.parts.Add(new Renderer{enabled=true});p.gameObject.parts.Add(new Collider{enabled=true});
   p.gameObject.parts.Add(new Rigidbody2D{simulated=true});
   projectilesState.preparedProjectiles.Add(s.id,s);projectilesState.preparedProjectileIds.Add(p,s.id);
   ApplyPreparedHide(s,p,p.gameObject);return true;
  }
  private void ReturnClientNetworkProjectile(NetworkProjectile s){returned++;}
  private class ReflectionTransportPeer { public int handle; }
  private class Deferred { public ReflectionTransportPeer peer;public ReflectionTransportPeer CaptureAfterCommit(){return peer;}
   public void LeaveBirthBatch(bool nested){if(!nested)peer=null;} }
  private readonly Deferred tier0LeaseFlush=new Deferred(); private bool deferTier0LeaseFlush;
  private bool ReflectionTransportPeerCurrent(ReflectionTransportPeer p){return true;}
  private int FlushReflectionTransportBatch(int h,int n){if(deferTier0LeaseFlush||projectilesState.birthGroupLedger.CommittedGroups!=1)throw new Exception("premature lease flush");leaseSends++;return n;}
  private static Vector2 InitialRemoteProjectileVelocity(NetworkProjectile s,Vector3 p){return s.velocity;}
  private void AddTrackedCollisionLayerIgnoreOverride(Projectile p,int mask){}
  private void ApplyProjectileVisual(NetworkProjectile s){} private void RememberClientReflectionProjection(Projectile p,uint id){}
  private void StartRemoteProjectilePresentation(Projectile p){started++;}
  private void PerfDangerSpawn(double ms){} private void PerfRemoteProjectileSpawn(){}
  private void NoteProjectileReflectionLeaseDemand(uint id,Projectile p){}
  private void TryEnqueueImmediateTier0LeaseQuery(NetworkProjectile s){tier0LeaseFlush.peer=new ReflectionTransportPeer();}
  private void RetireMeduziArc(uint id,Projectile p){} private void StopRemoteProjectilePresentation(Projectile p,bool terminal,byte effects,bool native=false){}
  private void RestoreProjectileRange(Projectile p){} private void RestoreReusedComponentState(Projectile p){}
  private bool TryReturnProjectileToPool(Projectile p){return true;} private void LogBoth(string m){}
 }
}
'@
$checks = @'
using System;
using UnityEngine;
namespace EtgMultiplayer {
 public partial class EtgMultiplayerPlugin {
  static int checks;
  static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
  private NetworkProjectile Capture(uint id){var n=new NetworkProjectile{id=id,projectile=new Projectile()};
   projectilesState.hostProjectiles[id]=n;CaptureBirthGroupMember(n,900);return n;}
  private void Sender(){
   var st=projectilesState;var first=Capture(1);var slot=st.birthSlots[0];
   CaptureBirthGroupMember(first,999);Check(st.birthBatchMembers.Count==1&&st.birthBatchPlan.DuplicateMembers==1,"duplicate pending");
   NetworkProjectile last=null;for(uint i=2;i<=512;i++)last=Capture(i);
   CaptureBirthGroupMember(last,999);Check(attempts.Count==0&&st.birthGroupOversizeSplits==0&&st.birthBatchMembers.Count==512,"duplicate at capacity");
   Capture(513);Check(attempts.Count==25&&st.birthGroupOversizeSplits==1&&st.birthGroupMaxBatch==512&&st.birthBatchMembers.Count==1,"512/513 split");
   int ordinal=0;for(int chunk=0;chunk<24;chunk++){var b=attempts[chunk];int n=chunk==23?6:22;
    Check(b.Length==16+52*n&&b[4]==0x30&&b[5]==255&&b[6]==n&&b[7]==1&&BitConverter.ToUInt32(b,0)==0x4d475445&&BitConverter.ToUInt32(b,8)==(uint)(chunk+1)&&BitConverter.ToUInt32(b,12)==900,"wire chunk");
    for(int i=0;i<n;i++){ordinal++;Check(BitConverter.ToUInt32(b,16+52*i)==ordinal,"capture order");}}
   uint k;int total;Check(BirthGroupPolicy.TryDecodeSeal(attempts[24],255,out k,out total)&&k==900&&total==512,"seal");
   Check(object.ReferenceEquals(slot,st.birthSlots[0])&&!first.birthBatchPending&&st.birthBatchPlan.BatchKey==901,"slot reuse");
   Check(FlushBirthGroupBatch(false)&&!FlushBirthGroupBatch(false)&&st.birthGroupSealsSent==2,"flush once");
  }
  private void SendFailure(){
   var st=projectilesState;for(uint i=1;i<=24;i++)Capture(i);
   st.hostProjectiles[24].projectile=null;failOn=2;
   Check(!FlushBirthGroupBatch(true)&&attempts.Count==2&&attempts[0][6]==22&&attempts[1][6]==1,"partial send no seal attempt");
   Check(st.birthGroupBatchesSent==0&&st.birthGroupSealsSent==0&&st.birthGroupPacketsSent==0&&st.birthGroupFlushFailures==1&&st.birthGroupFlushAbandoned==1&&st.birthGroupFallbackFlushes==1,"failed batch not charged");
   foreach(var s in st.hostProjectiles.Values)Check(!s.birthBatchPending,"pending cleared");
   Check(st.birthBatchMembers.Count==0&&st.scratchBirthBatchMembers.Count==0&&st.birthBatchPlan.IsEmpty&&!FlushBirthGroupBatch(false),"no retry or leaked batch");
   Capture(50);failOn=4;Check(!FlushBirthGroupBatch(false)&&attempts[3][6]==0&&st.birthGroupSealsSent==0&&st.birthGroupFlushFailures==2,"seal refused");
  }
  private void Receiver(){
   var st=projectilesState;const uint id=80,key=700;var s=new NetworkProjectile{id=id,birthGroupKey=key};
   st.pendingProjectiles.Add(id,s);st.birthGroupLedger.NoteMember(key,id,Time.unscaledTime,true);
   TickBirthGroups();var p=s.projectile;
   Check(p!=null&&!p.enabled&&st.preparedProjectiles.Count==1&&st.remoteProjectiles.Count==0&&started==0,"prepared only");
   p.IsReflectedBySword=true;
   byte[] seal=new byte[16];BirthGroupPolicy.WriteSealPacket(seal,255,key,1);HandleBirthGroupSeal(seal);TickBirthGroups();
   Check(s.birthGroupKey==0&&s.committedFrame==Time.frameCount&&st.remoteProjectiles[id]==s&&st.remoteProjectileIds[p]==id&&p.enabled,"first visibility");
   Check(st.preparedHideStates.Count==0&&st.preparedHidePool.Count==1&&st.preparedProjectiles.Count==0&&st.preparedProjectileIds.Count==0&&started==1&&leaseSends==1,"commit cleanup before reentrant send");
   HandleBirthGroupSeal(seal);TickBirthGroups();Check(started==1&&leaseSends==1&&st.birthGroupLedger.CommittedMembers==1&&st.birthGroupLedger.CommittedGroups==1,"no duplicate commit");
  }
  private void Abandon(){
   var st=projectilesState;var p=new Projectile();var a=new Renderer{enabled=true};var b=new Renderer();var c=new Collider{enabled=true};var d=new Collider();var r=new Rigidbody2D{simulated=true};
   p.gameObject.parts.AddRange(new object[]{a,b,c,d,r});var s=new NetworkProjectile{id=6,projectile=p};ApplyPreparedHide(s,p,p.gameObject);
   Check(!p.enabled&&!p.specRigidbody.enabled&&!a.enabled&&!c.enabled&&!r.simulated,"hide before abandon");
   st.preparedProjectiles[6]=s;st.preparedProjectileIds[p]=6;AbandonPreparedProjectile(s,false);
   Check(p.enabled&&p.specRigidbody.enabled&&a.enabled&&c.enabled&&r.simulated&&!b.enabled&&!d.enabled,"restore only what was hidden");
   Check(st.preparedHidePool.Count==1&&st.preparedHideStates.Count==0&&s.projectile==null&&returned==1,"abandon returns state");
   s.projectile=p;ApplyPreparedHide(s,p,p.gameObject);var replacement=new Projectile{enabled=false};replacement.specRigidbody.enabled=false;
   AbandonPreparedHideState(6,replacement);Check(!a.enabled&&!c.enabled&&!replacement.enabled&&!replacement.specRigidbody.enabled&&st.preparedHidePool.Count==0,"replacement must not restore old borrow");
  }
  public static int W1910Test(){
   checks=0;Check(ProjectileBirthGroupCounters()==null,"null diagnostic");
   var sender=new EtgMultiplayerPlugin();sender.Sender();var receiver=new EtgMultiplayerPlugin();receiver.Receiver();
   new EtgMultiplayerPlugin().SendFailure();new EtgMultiplayerPlugin().Abandon();
   Instance=receiver;Check(ProjectileBirthGroupCounters().Contains(";committedMembers=1;")&&sender.projectilesState.remoteProjectiles.Count==0,"instance isolation");
   return checks;
  }
 }
}
'@
# Each source retains its own usings, aliases and accessibility. The output assembly is memory-only.
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach($source in @($flow,$speed,$projection,$doubles,$checks,(Source ($combat+'EtgMultiplayerProjectileMotion.cs')),(Source ($combat+'EtgMultiplayerProjectileCaptureLedgerCore.cs')),(Source 'src/Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBirthGroupPolicy.cs'),(Source 'src/Networking/EtgMultiplayerProjectileWire.cs'))) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options))
}
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($assembly in @([object].Assembly, [Collections.Generic.Stack[int]].Assembly, [Reflection.Assembly]::Load('System.Runtime')) | Sort-Object FullName -Unique) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($assembly.Location))
}
$compiler = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('W1910BirthTest',$trees,$refs,[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
$ms = [IO.MemoryStream]::new()
try {
    $emit = $compiler.Emit($ms)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $test = [Reflection.Assembly]::Load($ms.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('W1910Test')
    $count = $test.Invoke($null,@())
    Write-Output "PASS W19-10: $count runtime checks; C#5 in-memory, nine syntax trees; no game/build/deploy."
} finally { $ms.Dispose() }
