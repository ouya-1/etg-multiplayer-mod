# Execute the production selector, gun address readers, impact writer and receiver pool resolver.
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$impact=[IO.File]::ReadAllText((Join-Path $root 'src/Presentation/EtgMultiplayerCompatProjectileImpactVfx.cs'))
$shots=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs'))
function Segment($s,$a,$b) { $i=$s.IndexOf($a); if($i -lt 0){throw $a}; $j=$s.IndexOf($b,$i); if($j -lt 0){throw $b}; $s.Substring($i,$j-$i) }
$wire=Segment $impact 'internal static class CompatProjectileImpactVfxKind' 'internal sealed class CompatProjectileImpactVfxSenderState'
$recvState=Segment $impact 'internal sealed class CompatProjectileImpactVfxReceiverState' 'public partial class EtgMultiplayerPlugin'
$receive=Segment $impact 'private void HandleCompatProjectileImpactVfxUplink' 'private static bool DescribeImpactSource'
$select=Segment $impact 'private static bool DescribeImpactSource' '// Pure visual-only replay'
$at=Segment $shots 'private static bool TryGunShotModule' 'private NetworkProjectile DescribeGunShot'
$versions=Get-Content -Raw -LiteralPath (Join-Path $root 'src/Networking/EtgMultiplayerProtocol.cs')
$plug=Get-Content -Raw -LiteralPath (Join-Path $root 'src/Runtime/EtgMultiplayerMod.cs')
if($versions -notmatch 'const byte Revision = 255;' -or $versions -notmatch 'const int CompatibilityRevision = 411;' -or $plug -notmatch 'PluginVersion = "0\.411\.0"'){throw 'admission/version mismatch'}
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace Impact3328 {
static class WireProtocol { public const uint Magic=0x47324554U; }
$wire
$recvState
class GameObject {}
class ProjectileImpactVFXPool {}
class Projectile { public GameObject gameObject=new GameObject(); public ProjectileImpactVFXPool hitEffects=new ProjectileImpactVFXPool(); }
class ProjectileModule {
 public enum ShootStyle { Single,Charged } public ShootStyle shootStyle;
 public class Charge { public Projectile Projectile; }
 public List<Projectile> projectiles=new List<Projectile>(); public List<Charge> chargeProjectiles=new List<Charge>();
 public Projectile finalProjectile=null; public ProjectileVolleyData finalVolley=null;
 public Projectile GetCurrentProjectile() { return shootStyle==ShootStyle.Charged ? chargeProjectiles[0].Projectile : projectiles[0]; }
}
class ProjectileVolleyData {public List<ProjectileModule> projectiles=new List<ProjectileModule>();}
class Gun { public ProjectileVolleyData RawSourceVolley=new ProjectileVolleyData(), alternateVolley=null;
 public ProjectileModule singleModule=null; public ProjectileVolleyData Volley {get {return RawSourceVolley;} }
 public ProjectileModule DefaultModule {get {return RawSourceVolley.projectiles[0];}} }
public class Regression {
 const ushort NoRemoteGun=65535; Gun gun=new Gun();
 Gun ResolveWireGun(ushort id){return id==7 ? gun:null;}
 $at
 $select
 $receive
 const byte ProtocolRevision=255, mySlot=2;
 const int hostFloorCounter=1;
 const uint currentEnvelopeBinding=17;
 bool IsClient {get {return false;}}
 class Peer {public uint originBinding=17; public byte assignedSlot=1;}
 readonly Peer peer=new Peer();
 Peer PlayerShotPeer(byte slot){return slot==peer.assignedSlot ? peer:null;}
 readonly CompatProjectileImpactVfxReceiverState compatProjectileImpactReceiver=new CompatProjectileImpactVfxReceiverState();
 readonly CompatProjectileImpactVfxBurstLimiter compatProjectileImpactReceiverLimiter=new CompatProjectileImpactVfxBurstLimiter(16);
 static float ImpactVfxNowSeconds(){return 10f;}
 int relays,plays; ProjectileImpactVFXPool lastPool;
 void RelayWrappedPoseForOrigin(byte[] packet,ushort floor,Peer owner){relays++;}
 void PlayCompatProjectileImpactVfxVisual(ref CompatProjectileImpactVfxEvent ev,Projectile p,ProjectileImpactVFXPool pool){
   plays++; lastPool=pool;
 }
 int checks; void Check(bool b,string s){if(!b)throw new Exception(s); checks++;}
 void Case(Projectile p,byte k,byte m,byte v) {
   var e=new CompatProjectileImpactVfxEvent{Kind=3,Sequence=1,ProjectileEventKey=1,WireGunId=7};
   Check(DescribeImpactSource(gun,p.gameObject,ref e),"source");
   var packet=CompatProjectileImpactVfxWire.Build(ref e,255);
   Check(packet!=null && packet.Length==51 && packet[19]==0 && packet[48]==k && packet[49]==m && packet[50]==v,"address");
   var copy=new byte[56]; Array.Copy(packet,0,copy,3,51);
   Check(CompatProjectileImpactVfxWire.TryReadRange(copy,3,51,255,out e),"slice");
   Projectile actual; Check(ResolveCompatImpactVfxPool(ref e,out actual)==p.hitEffects && actual==p,"wrong impact");
 }
 public static string Run(){var t=new Regression(); t.Test(); return "PASS checks="+t.checks+" failures=0; wire=255 compat=411; nativeGame=false"; }
 void Test(){
   var low=new Projectile(); var high=new Projectile(); var ordinary=new Projectile(); var c=new ProjectileModule{shootStyle=ProjectileModule.ShootStyle.Charged};
   c.chargeProjectiles.Add(new ProjectileModule.Charge{Projectile=low});c.chargeProjectiles.Add(new ProjectileModule.Charge{Projectile=high});
   gun.RawSourceVolley.projectiles.Add(c);var other=new ProjectileModule();other.projectiles.Add(ordinary);gun.RawSourceVolley.projectiles.Add(other);
   Check(c.GetCurrentProjectile()==low && low.hitEffects!=high.hitEffects,"negative: old selector returns wrong pool for high shot");
   Case(low,2,0,0);Case(high,2,0,1);Case(ordinary,1,1,0);
   // In-process uplink, fixed clock and cell. Only the render and transport sinks are doubles.
   var hit=new CompatProjectileImpactVfxEvent{Slot=1,Kind=3,Sequence=2,ProjectileEventKey=2,WireGunId=7,SourceKind=2,SourceVariant=2};
   HandleCompatProjectileImpactVfxUplink(CompatProjectileImpactVfxWire.Build(ref hit,255),peer);
   Check(plays==0 && relays==0 && compatProjectileImpactReceiver.TrackedKeyCount==0,"unknown tier changed receipt state");
   hit.SourceVariant=1;var good=CompatProjectileImpactVfxWire.Build(ref hit,255);
   HandleCompatProjectileImpactVfxUplink(good,peer);
   Check(plays==1 && lastPool==high.hitEffects && relays==1 && compatProjectileImpactReceiver.TrackedKeyCount==1,
     "same-cell corrected hit must present high-tier pool and relay once");
   HandleCompatProjectileImpactVfxUplink(good,peer);
   Check(plays==1 && relays==1,"valid duplicate still ignored");
   var e=new CompatProjectileImpactVfxEvent{Kind=3,SourceKind=2,Sequence=1,ProjectileEventKey=1,WireGunId=7};
   Projectile p; e.SourceVariant=254;Check(ResolveCompatImpactVfxPool(ref e,out p)==null,"bad tier guesses default");
   e.SourceVariant=0;e.SourceModule=250;Check(ResolveCompatImpactVfxPool(ref e,out p)==null,"bad module");
   e.SourceModule=0;e.WireGunId=65535;Check(ResolveCompatImpactVfxPool(ref e,out p)==null,"unbound gun");e.WireGunId=7;
   Check(!DescribeImpactSource(gun,new GameObject(),ref e),"foreign prefab");
   Check(!DescribeImpactSource(gun,null,ref e),"missing birth");
   e.SourceKind=9;Check(CompatProjectileImpactVfxWire.Build(ref e,255)==null,"invalid kind");
   e.SourceKind=2;var b=CompatProjectileImpactVfxWire.Build(ref e,255);b[48]=0;
   Check(!CompatProjectileImpactVfxWire.TryRead(b,255,out e),"empty selector");
   b[48]=2;b[19]=1;Check(!CompatProjectileImpactVfxWire.TryRead(b,255,out e),"old reserved byte");
   b[19]=0;Check(!CompatProjectileImpactVfxWire.TryReadRange(b,0,48,255,out e),"old generic packet");
   b[6]=1;Check(!CompatProjectileImpactVfxWire.TryRead(b,255,out e),"trailing data on non-enemy impact");
   Check(CompatProjectileImpactVfxWire.TryReadRange(b,0,48,255,out e),"other kinds retain 48 bytes");
 }
}}
"@
[Impact3328.Regression]::Run()
