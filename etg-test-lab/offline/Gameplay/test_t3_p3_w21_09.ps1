#requires -Version 7.0
# Compile the complete remote-visual, bridge and presentation sources in memory, with
# recording stand-ins for Unity, the native asset catalogue and unrelated plugin ports.
param([string]$Scenario)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) src
$weapons = 'Gameplay/ItemsAndOther/Weapons'
function ReadUnit([string]$rel) {
    $path = Join-Path $src $rel
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $c5, $rel)
    $bad = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad) { throw ($bad -join [Environment]::NewLine) }
    $tree
}
function One($owner, [string]$name) {
    $hits = @($owner.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
    if ($hits.Count -ne 1) { throw "Missing or ambiguous production member: $name" }
    $hits[0]
}
function Members($owner, [string]$names) {
    $seen = @{}
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) {
        $m = One $owner $name
        if (!$seen.ContainsKey($m.SpanStart)) { $m.ToString(); $seen[$m.SpanStart] = $true }
    }
}
function Owner([string]$file, [string]$name = 'EtgMultiplayerPlugin') {
    One (ReadUnit $file).GetRoot().Members[0] $name
}
$runtime = ReadUnit 'Presentation/EtgMultiplayerWeaponRemoteVisual.cs'
$hostTree = ReadUnit "$weapons/EtgMultiplayerShooterContactCue.cs"
$ns = $runtime.GetRoot().Members[0]
$visual = One $ns RemoteWeaponVisualRuntime
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or ($visual.Modifiers.Text -join ' ') -cne 'internal sealed') { throw 'Expected one namespace-level sealed visual runtime' }
$hostRoot = $hostTree.GetRoot()
if (($hostRoot.Usings.Name -join ',') -cne 'System.Collections.Generic,System.Reflection,System.Reflection.Emit,HarmonyLib,UnityEngine') { throw 'Host using context changed' }
$plug = One $hostRoot.Members[0] EtgMultiplayerPlugin
$mount = One $plug InstallShooterContactHook
$body = $mount.Body.Statements.ToString()
if ($mount.Body.Statements.Count -ne 1 -or $body -notmatch 'AccessTools\.Method\(typeof\(Projectile\), "OnRigidbodyCollision"\)' -or $body -notmatch 'new HarmonyMethod\(typeof\(EtgMultiplayerPlugin\), "ShooterContactTranspiler"\)') { throw 'Shooter hook target or registration changed' }
$proto = (ReadUnit 'Networking/EtgMultiplayerProtocol.cs').GetRoot().Members[0]
$wp = Owner "$weapons/EtgMultiplayerWeapons.cs"
$mesh = Owner 'Presentation/EtgMultiplayerPlayerMeshes.cs'
$peer = One (Owner 'Session/EtgMultiplayerModNetworkHeartbeat.cs') Peer
$parts = @(
    'using System; using System.Collections.Generic; using System.Globalization; using UnityEngine; namespace EtgMultiplayer {'
    (One $proto WireSessionKey).ToString()
    'internal static class WireProtocol {'
    Members (One $proto WireProtocol) 'MaxPeers'
    '}'
    'internal static class WeaponDescriptorFlow {'
    Members (Owner 'Networking/EtgMultiplayerWeaponDescriptorWire.cs' WeaponDescriptorFlow) 'CollectionHash'
    '} internal static class RemoteGunOperationPlayback {'
    Members (Owner "$weapons/EtgMultiplayerWeaponRemoteOperation.cs" RemoteGunOperationPlayback) 'MirrorGun BrakeAngle180'
    '} internal static class PlayerStatsWire {'
    Members (Owner 'Networking/EtgMultiplayerStatsWire.cs' PlayerStatsWire) 'ChargeAmountPosition'
    '} public partial class EtgMultiplayerPlugin {'
    Members $wp 'NoRemoteGun PhaseFire PhaseThrownOut PhaseIdle WeaponDescriptorKindGun FlagFireCaptured FlagFinalPool FlagCriticalPool GunVisualCacheCapacity ChargeCloneCapacity GunAtlasRetrySeconds GunAtlasPositiveRecheckSeconds RemoteAimFlipDebounceSeconds DescriptorRefusal WeaponDescriptorSize weaponsState ResetLocalAimDeadzoneState InvalidateLocalWeaponDescriptorPublication'
    Members (Owner 'Runtime/EtgMultiplayerMod.cs') 'MaxPeers'
    Members $mesh 'RemoteWeaponDescriptor RemoteSecondarySample DescriptorFor WeaponOwnerForSlot WeaponDescriptorOriginCurrent CollectionHash'
    Members (Owner "$weapons/EtgMultiplayerBigShotgun.cs") 'BrakeAngle180'
    'internal sealed class Peer {'
    Members $peer 'assignedSlot originBinding remoteGunId remoteGunSprite remoteGunAngle remoteGunState remoteGunOffset remotePhase remoteOperationId remoteOperationFlags presGunPlayed presGunId presGunOffset remoteGunGated'
    '} } }'
) -join [Environment]::NewLine

$engine = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
namespace Dungeonator { internal class Stub {} }
namespace HarmonyLib {
    public class Harmony { public void Patch(MethodInfo original, HarmonyMethod transpiler) { throw new NotSupportedException(); } }
    public class HarmonyMethod { public HarmonyMethod(Type t, string name) {} }
    public static class AccessTools { public static MethodInfo Method(Type t, string name) { throw new NotSupportedException(); } }
    public class CodeInstruction {
        public CodeInstruction(OpCode op) {} public CodeInstruction(OpCode op, object value) {}
        public bool Calls(MethodInfo m) { throw new NotSupportedException(); }
        public CodeInstruction MoveLabelsFrom(CodeInstruction i) { return this; } public CodeInstruction MoveBlocksFrom(CodeInstruction i) { return this; }
    }
}
namespace UnityEngine {
    public class Object {
        public int destroyCalls;
        // Model delayed Unity destruction: destroying an object must NOT hide its renderer for the test.
        public static void Destroy(Object o) { if (o != null) o.destroyCalls++; }
    }
    public class Component : Object {
        public Component[] GetComponents(Type t) { return new Component[0]; }
        public T GetComponentInParent<T>() where T:class { throw new NotSupportedException(); }
    }
    public class GameObject : Object {
        public string name; public readonly Transform transform = new Transform(); public bool activeSelf = true;
        public GameObject(string n) { name = n; } public void SetActive(bool on) { activeSelf = on; }
        public T AddComponent<T>() where T:Component,new() { return new T(); }
    }
    public class Transform : Component { public Transform parent; public Vector3 position, localPosition, localScale; public Quaternion localRotation; }
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y) { this.x=x; this.y=y; }
        public float sqrMagnitude { get { return x*x+y*y; } } public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 one { get { return new Vector3(1,1,1); } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
    }
    public struct Quaternion { public float z; public static Quaternion identity { get { return new Quaternion(); } } public static Quaternion Euler(float x,float y,float z) { return new Quaternion { z = z }; } }
    public static class Mathf {
        public const float Deg2Rad = (float)(Math.PI / 180); public static float Abs(float x) { return Math.Abs(x); }
        public static float Cos(float x) { return (float)Math.Cos(x); } public static float Sin(float x) { return (float)Math.Sin(x); }
        public static float DeltaAngle(float a,float b) { float d=(b-a)%360f; return d>180f?d-360f:d < -180f?d+360f:d; }
        public static float Min(float a,float b) { return Math.Min(a,b); } public static float Round(float v) { return (float)Math.Round(v); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Resources { public static Object[] loaded = new Object[0]; public static Object[] FindObjectsOfTypeAll(Type t) { return loaded; } }
    public class Renderer { public bool enabled = true; }
    public class Camera {} public enum EventType { Repaint } public class Event { public static Event current; public EventType type; }
    public struct Rect { public Rect(float x,float y,float w,float h) {} public bool Contains(Vector2 v) { throw new NotSupportedException(); } }
}
public class tk2dSpriteDefinition {
    public enum PhysicsEngine { Normal, Physics2D } public enum ColliderType { None, Box }
    public PhysicsEngine physicsEngine; public ColliderType colliderType;
}
public class tk2dSpriteCollectionData : UnityEngine.Object { public string spriteCollectionName; public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite : Component {
    public readonly Renderer renderer = new Renderer(); public bool FlipY; public int spriteId; public tk2dSpriteCollectionData Collection;
    public void SetSprite(tk2dSpriteCollectionData c,int id) { Collection = c; spriteId = id; } public void UpdateZDepth() {}
}
public class tk2dSprite : tk2dBaseSprite {}
public enum VFXPoolType { None, All }
public class VFXComplex { public object[] effects; }
public class VFXPool {
    public VFXPoolType type; public VFXComplex[] effects;
    public int spawns, destroyCalls, live, released; public bool visible; public Transform anchor;
    public void SpawnAtPosition(Vector3 p,float z,Transform a,Vector2 first,Vector2 second,float depth,bool remember) { anchor=a; spawns++; live++; }
    public void ToggleRenderers(bool on) { visible=on; }
    public void DestroyAll() { destroyCalls++; released+=live; live=0; visible=false; }
}
public static class BraveTime { public static float DeltaTime; }
public class ProjectileModule {
    public enum ShootStyle { Default, Charged, Beam }
    public class ChargeProjectile { public bool DelayedVFXDestruction, UsesVfx; public VFXPool VfxPool; }
    public ShootStyle shootStyle; public List<ChargeProjectile> chargeProjectiles = new List<ChargeProjectile>();
    public ChargeProjectile GetChargeProjectile(float elapsed) { return chargeProjectiles[elapsed>=0.5f && chargeProjectiles.Count>1?1:0]; }
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles; }
public class Gun : Component {
    public int PickupObjectId, DefaultSpriteID; public bool PreventOutlines, preventRotation, usesDirectionalIdleAnimations, forceFlat, usesContinuousMuzzleFlash, IsTrickGun;
    public ProjectileModule DefaultModule; public ProjectileVolleyData Volley, alternateVolley; public VFXPool muzzleFlashEffects;
    public readonly tk2dSprite sprite = new tk2dSprite(); public tk2dBaseSprite GetSprite() { return sprite; }
}
public static class PickupObjectDatabase { public static Dictionary<int,Gun> guns = new Dictionary<int,Gun>(); public static object GetById(int id) { Gun g; return guns.TryGetValue(id,out g)?g:null; } }
public class PlayerController {} public class Projectile { public PlayerController Owner; }
public class CollisionData { public SpeculativeRigidbody OtherRigidbody; public Vector2 Contact; }
public class SpeculativeRigidbody : Component { public AIActor aiActor; } public class AIActor : Component {}
public class CameraController { public Camera Camera; }
public class GameManager { public static GameManager Instance; public bool IsLoadingLevel; public PlayerController PrimaryPlayer; public CameraController MainCameraController; }
'@

$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer {
    internal sealed class NetworkEnemyReplica : Component { internal int wireId; }
    internal static class UiTheme { internal static int BrassBright; internal static void Frame(Rect r,int c,float unit) { throw new NotSupportedException(); } }
    internal sealed class CompatPickupWireMap {
        internal Gun ShadowGun(int id) { return PickupObjectDatabase.GetById(id) as Gun; }
    }
    internal sealed class TestStats {
        internal float multiplier = 2f;
        internal float ValueFor(int slot,int index,float fallback) { return slot==1 && index==PlayerStatsWire.ChargeAmountPosition ? multiplier : fallback; }
    }
    internal sealed class RemoteLifeOrbDisplay { internal string DescribeLifeOrb() { return ""; } }
    internal static class ProjectileWire {
        internal static void WriteUInt16(byte[] b,int offset,ushort v) { throw new NotSupportedException(); }
        internal static void WriteUInt32(byte[] b,int offset,uint v) { throw new NotSupportedException(); }
    }
    public partial class EtgMultiplayerPlugin {
        // Unrelated send, HUD and contact-hook surfaces; none is used to drive a visual.
        internal sealed class RemoteGunOperation {} internal sealed class RemoteReloadOrigin {}
        internal struct GunVfxEvent {} internal sealed class RemoteReloadSceneEntry {} internal sealed class RemoteGunVfxLease {}
        internal struct ShadowShotHand { internal byte Sample(Gun g,byte p,ref ushort id,ushort before) { throw new NotSupportedException(); } }
        internal static byte UpdateOperation(byte phase,Gun g,ref ushort id,ref byte last,ref float at) { throw new NotSupportedException(); }
        internal void BuildWeaponDescriptor(byte[] packet) { throw new NotSupportedException(); }
        internal static bool SameWeaponIdentity(byte[] a,byte[] b) { throw new NotSupportedException(); }
        internal bool BroadcastDescriptor(byte[] b) { throw new NotSupportedException(); }
        internal void LogDescriptor(string s) { throw new NotSupportedException(); }
        internal void LogDescriptorFailure(Exception e) { throw new NotSupportedException(); }
        internal static EtgMultiplayerPlugin Instance;
        internal bool hosting,IsClient,verboseLogs,sessionStarted=true; internal int mySlot=1,myFloor=2,hostFloorCounter=2;
        internal class EnemyState { internal NetworkEnemyReplica replica; internal int floor; }
        internal readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        internal bool PlayerShotTrackedByWorld(Projectile p) { throw new NotSupportedException(); } internal bool SessionOverlayAllowed() { throw new NotSupportedException(); }
        internal static bool WorldToHud(Camera c,Vector2 w,out Vector2 h) { throw new NotSupportedException(); }
        internal static Rect CameraHudRect(Camera c) { throw new NotSupportedException(); } internal float HudScale() { throw new NotSupportedException(); }

        internal Guid wireSessionId = Guid.NewGuid(); internal uint sessionEpoch=7;
        internal readonly CompatPickupWireMap pickupWireMap=new CompatPickupWireMap();
        internal readonly TestStats statsTable=new TestStats();
        internal readonly Dictionary<int,GameObject> ghosts=new Dictionary<int,GameObject>();
        internal readonly Dictionary<int,Peer> remotePlayers=new Dictionary<int,Peer>();
        internal readonly List<int> replays=new List<int>(), retires=new List<int>();
        internal readonly List<string> decisions=new List<string>();
        internal int requests, consumes, prunes;
        internal void LogBoth(string m) { decisions.Add(m); }
        internal void LogRemoteGun(int s,Peer p,string reason) { decisions.Add(reason); }
        internal bool IsWorldSessionEnvelopeReady() { return sessionStarted; }
        internal void RequestWeaponDescriptor(Peer peer) { requests++; }
        internal void ConsumeRemoteGunOperation(Peer peer) { consumes++; } internal void PruneRemoteGunOperations() { prunes++; }

        internal EtgMultiplayerWeaponsState State { get { return weaponsState; } }
        internal Peer Player { get { return remotePlayers[1]; } }
        internal RemoteGunVisual Primary { get { return State.remoteGunVisuals[1]; } }
        internal RemoteGunVisual Secondary { get { return State.remoteSecondaryGunVisuals[1]; } }
        internal RemoteChargeState Charge { get { return State.remoteChargeStates[1]; } }
        internal GameObject Body { get { return ghosts[1]; } }
        internal void Draw() { UpdateRemoteGunVisual(Player,Body); }
        internal bool Show(GameObject body,bool on) { return SetRemoteGunVisualsVisible(Player,body,on); }
        internal void Sweep() { PruneRemoteGunVisuals(); }
        internal void Close() { DisposeAllRemoteGunVisuals("clear"); }
        internal void DropSecond() { DisposeRemoteSecondaryGunVisual(1,"duplicate"); }
        internal string Stats() { return DescribeRemoteGuns(); }
        internal bool SameRuntime(EtgMultiplayerPlugin other) { return ReferenceEquals(remoteWeaponVisuals,other.remoteWeaponVisuals); }
        internal GunVisualResource ByAtlas(tk2dSpriteCollectionData c,ushort id) { return ResolveGunVisualByHash(CollectionHash(c),id); }
        internal void Prepare(float centre) {
            remotePlayers[1]=new Peer { assignedSlot=1,originBinding=6,remoteGunId=21,remoteGunSprite=1,remotePhase=PhaseCharge,remoteOperationId=12,remoteOperationFlags=1,
                presGunPlayed=true,presGunId=21,presGunAngle=32768,presGunOffset=new Vector2(4,5) };
            ghosts[1]=new GameObject("body"); Body.transform.position=new Vector3(centre,2,3);
            State.operationReplay.BindReplay(replays.Add); State.remoteGunVfxRetire=retires.Add; Publish(21,10);
        }
        internal void Publish(ushort primary,ushort revision) {
            RemoteWeaponDescriptor d=new RemoteWeaponDescriptor { present=true,kind=WeaponDescriptorKindGun,owner=Player,originBinding=Player.originBinding,
                wireSession=wireSessionId,epoch=sessionEpoch,floor=hostFloorCounter,gunId=primary,baseSpriteId=0,equipmentRevision=revision,
                handAnchor=new Vector2(2,3),muzzleAnchor=new Vector2(9,6),collectionHash=CollectionHash(PickupObjectDatabase.guns[primary].sprite.Collection),
                secondaryFlags=1,secondaryGunId=72,secondaryCollectionHash=CollectionHash(PickupObjectDatabase.guns[72].sprite.Collection),secondaryHandAnchor=new Vector2(-2,-3) };
            State.remoteGunDescriptors[1]=d; SetSample(revision,2);
        }
        internal void SetSample(ushort revision,ushort sprite) {
            var d=State.remoteGunDescriptors[1];
            State.remoteSecondarySamples[1]=new RemoteSecondarySample { present=true,versioned=true,owner=Player,wire=d.wireSession,epoch=d.epoch,
                floor=d.floor,binding=d.originBinding,equipmentRevision=revision,gunId=d.secondaryGunId,spriteId=sprite,angle=0,phase=2,operationId=34 };
        }
    }
}
'@

$caseHeader = @'
using System;
using UnityEngine;
namespace EtgMultiplayer {
    public static class RemoteVisualCases {
        private static int positive, negative;
        private static void P(bool ok,string name) { if (!ok) throw new Exception(name); positive++; }
        private static void N(bool ok,string name) { if (!ok) throw new Exception(name); negative++; }
        private static bool Near(float a,float b) { return Math.Abs(a-b)<0.001f; }
        private static VFXPool Pool() { return new VFXPool { type=VFXPoolType.All,effects=new VFXComplex[]{new VFXComplex { effects=new object[]{new object()} }} }; }
        private static Gun Register(int id,string name) {
            var defs=new tk2dSpriteDefinition[5];
            for (int i=0;i<defs.Length;i++) defs[i]=new tk2dSpriteDefinition();
            defs[4].physicsEngine=tk2dSpriteDefinition.PhysicsEngine.Physics2D; defs[4].colliderType=tk2dSpriteDefinition.ColliderType.Box;
            var gun=new Gun { PickupObjectId=id,DefaultModule=new ProjectileModule() };
            gun.sprite.Collection=new tk2dSpriteCollectionData {spriteCollectionName=name,spriteDefinitions=defs}; PickupObjectDatabase.guns[id]=gun; return gun;
        }
        public static string Run() {
'@
$label = 'Remote visual'
if (!$Scenario) {
    $label = 'W21-09'
    $Scenario = @'
            var main=Register(21,"charged"); var off=Register(72,"offhand"); var beam=Register(43,"beam");
            main.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Charged;
            var template=Pool(); var upper=Pool();
            main.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile{UsesVfx=true,DelayedVFXDestruction=true,VfxPool=template});
            main.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile{UsesVfx=true,VfxPool=upper});
            beam.DefaultModule.shootStyle=ProjectileModule.ShootStyle.Beam; beam.usesContinuousMuzzleFlash=true; beam.muzzleFlashEffects=Pool();
            Resources.loaded=new UnityEngine.Object[]{main.sprite.Collection,off.sprite.Collection,beam.sprite.Collection};
            var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin(); a.Prepare(10); b.Prepare(90);
            a.Draw(); b.Draw();
            var x=a.Primary; var y=a.Secondary; var charge=a.Charge; var first=charge.levels[0].clone; var other=b.Charge.levels[0].clone;
            P(x.drawReady && y.drawReady && x.sprite.renderer.enabled && y.sprite.renderer.enabled,"both renderers ready");
            P(x.gunId==21 && x.spriteId==1 && x.sprite.Collection==main.sprite.Collection,"primary atlas");
            P(y.gunId==72 && y.spriteId==2 && y.sprite.Collection==off.sprite.Collection,"secondary atlas");
            P(x.body==a.Body && y.body==a.Body && x.origin==y.origin && ReferenceEquals(x.origin.owner,a.Player),"both leases bound to correct body and peer");
            P(Near(x.go.transform.position.x,14) && Near(x.go.transform.position.y,7) && x.sprite.FlipY && !x.footerMirrored,"primary played pose and footer mirror distinct");
            P(Near(y.go.transform.position.x,8) && Near(y.go.transform.position.y,-1) && !y.sprite.FlipY && y.lastOperationId==34,"independent secondary fallback anchor and operation");
            P(charge.anchor.transform.parent==x.go.transform && Near(charge.anchorOffset.x,7) && Near(charge.anchorOffset.y,3),"charge uses current footer anchor, not delayed body aim");
            P(first.live==1 && first.visible && first.anchor==charge.anchor.transform && x.lastPhase==3,"owned charge clone active");
            N(!a.SameRuntime(b) && x.go!=b.Primary.go && y.go!=b.Secondary.go && charge.anchor!=b.Charge.anchor,"plugin instances do not share body/sprite/charge owners");
            N(first!=other && first!=template && first.effects[0]!=template.effects[0] && first.effects[0].effects==template.effects[0].effects,"isolated pool wrappers, shared prefab assets only");
            P(a.replays.Count==2 && a.replays[0]==1 && a.replays[1]==~1 && b.replays.Count==2,"per-hand replay order and complement lease key");
            N(template.spawns==0 && template.destroyCalls==0 && upper.destroyCalls==0,"no action on native template");
            // Same gun, different sprite: re-sprite both in place, don't start a second charge.
            a.Player.remoteGunSprite=2; a.SetSample(10,3); a.Draw();
            P(a.Primary.go==x.go && a.Secondary.go==y.go && x.sprite.spriteId==2 && y.sprite.spriteId==3,"both planes update in place");
            P(a.State.remoteGunSpriteUpdates==1 && a.State.remoteSecondarySpriteUpdates==1 && b.State.remoteGunSpriteUpdates==0,"sprite counters isolated");
            N(a.Charge.anchor==charge.anchor && first.spawns==1 && a.State.remoteChargeStarts==1,"same operation is not a second lease");
            P(a.Show(a.Body,false) && !x.sprite.renderer.enabled && !y.sprite.renderer.enabled,"hide both hands together");
            N(!a.Show(new GameObject("stale body"),true) && !x.sprite.renderer.enabled && !y.sprite.renderer.enabled,"replaced body cannot reshow either renderer");
            P(a.Show(a.Body,true) && x.sprite.renderer.enabled && y.sprite.renderer.enabled,"current body can restore both hands");
            BraveTime.DeltaTime=0.25f; a.Draw(); BraveTime.DeltaTime=0;
            var second=charge.levels[1].clone;
            P(charge.level==1 && Near(charge.elapsed,0.5f) && a.State.remoteChargeLevelChanges==1 && second.live==1,"slot stat advances charge level");
            N(first.live==1 && first.destroyCalls==0 && b.Charge.level==0 && other.live==1,"delayed lower level retained only by its own state");
            a.SetSample(9,3); a.Draw();
            N(!a.State.remoteSecondaryGunVisuals.ContainsKey(1) && !y.sprite.renderer.enabled && y.go.destroyCalls==1 && a.requests==1,"old equipment revision cannot draw");
            P(a.Primary.go==x.go && x.sprite.renderer.enabled && a.Charge==charge && first.live==1,"secondary rejection leaves primary and charge intact");
            int leases=a.retires.Count; a.DropSecond();
            N(a.retires.Count==leases && y.go.destroyCalls==1 && a.retires[leases-1]==~1,"duplicate secondary stop is inert");
            a.SetSample(10,3); a.Draw(); var recovered=a.Secondary;
            P(recovered.go!=y.go && recovered.drawReady && recovered.sprite.renderer.enabled,"current secondary can rebind");
            var anchor=charge.anchor; a.ghosts[1]=new GameObject("replacement"); a.Sweep();
            N(!a.State.remoteGunVisuals.ContainsKey(1) && !a.State.remoteSecondaryGunVisuals.ContainsKey(1) && !a.State.remoteSecondarySamples.ContainsKey(1),"replacing body prunes both hands and its sample");
            N(!x.sprite.renderer.enabled && !recovered.sprite.renderer.enabled && x.go.destroyCalls==1 && recovered.go.destroyCalls==1,"retired renderers hidden before deferred destroy");
            N(!a.State.remoteChargeStates.ContainsKey(1) && anchor.destroyCalls==1 && !anchor.activeSelf && charge.anchor==null,"retired body cannot retain its charge anchor");
            N(first.released==1 && second.released==1 && first.destroyCalls==1 && second.destroyCalls==1 && !first.visible && !second.visible,"release both active charge levels exactly once");
            int stops=a.retires.Count; a.Sweep(); a.DropSecond();
            N(a.retires.Count==stops && first.destroyCalls==1 && second.destroyCalls==1 && anchor.destroyCalls==1,"duplicate sweep cannot release again");
            P(b.Primary.drawReady && b.Secondary.sprite.renderer.enabled && other.live==1 && b.retires.Count==0,"same slot on other instance survives");
            a.SetSample(10,2); a.Draw();
            P(a.Primary.body==a.Body && a.Charge.anchor!=anchor && a.Charge.levels[0].clone==first && first.live==1,"new body uses a new anchor but reuses its scoped cache");
            a.Player.remoteGunSprite=4; var rejected=a.Primary; a.Draw();
            N(!a.State.remoteGunVisuals.ContainsKey(1) && !rejected.sprite.renderer.enabled && !a.State.remoteChargeStates.ContainsKey(1),"collidable primary frame cannot render or sustain charge");
            P(a.Secondary.drawReady && a.Secondary.sprite.renderer.enabled,"retiring primary does not suppress secondary");
            a.Player.remoteGunSprite=1; a.Draw(); var old=a.Primary; var oldOff=a.Secondary; a.sessionEpoch++;
            P(a.Show(a.Body,true) && !old.sprite.renderer.enabled && !oldOff.sprite.renderer.enabled,"stale run hides existing visuals");
            a.Draw();
            N(!a.State.remoteGunVisuals.ContainsKey(1) && !a.State.remoteSecondaryGunVisuals.ContainsKey(1) && !a.State.remoteChargeStates.ContainsKey(1),"old run descriptor and secondary sample cannot recreate visuals");
            N(other.live==1 && b.Player.remoteGunId==21 && b.State.remoteGunVisualsDisposed==0,"other run unaffected");
            // A new run has its own continuous-presentation record; duplicate start must not respawn it.
            a.Player.remoteGunId=43; a.Player.remotePhase=1; a.Player.remoteOperationId=15; a.Player.remoteOperationFlags=1; a.Publish(43,11); a.Draw(); a.Draw();
            string loop=a.DescribeRemoteGunPresentation(1);
            P(loop.StartsWith("gunloop=on gun=43 op=15 starts=1 retires=0") && loop.Contains("dup=1"),"single continuous presentation owns duplicate fire edge");
            N(b.DescribeRemoteGunPresentation(1).StartsWith("gunloop=off") && other.live==1,"same slot cannot observe another instance's continuous effect");
            P(a.ByAtlas(off.sprite.Collection,1).fromHash && a.ByAtlas(off.sprite.Collection,1).collection==off.sprite.Collection,"ported atlas lookup uses current resources");
            P(a.Stats().Contains("guns=vis1/") && a.Stats().Contains(":sec=vis1/"),"diagnostics read both actual tables");
            var lastA=a.Primary; var lastOff=a.Secondary; a.Close(); a.Close();
            N(a.DescribeRemoteGunPresentation(1)=="gunloop=none" && a.State.remoteChargePools.Count==0 && a.State.remoteGunDescriptors.Count==0,"repeated close leaves no ordering or cache state");
            N(!lastA.sprite.renderer.enabled && !lastOff.sprite.renderer.enabled && lastA.go.destroyCalls==1 && lastOff.go.destroyCalls==1,"close hides each remaining renderer once");
            N(template.destroyCalls==0 && upper.destroyCalls==0 && beam.muzzleFlashEffects.destroyCalls==0 && other.live==1,"closing A does not release B or any native pool");
            b.Close(); N(other.released==1 && b.State.remoteChargePools.Count==0,"B releases its own lease on its own close");
'@
}
$cases = @"
$caseHeader
$Scenario
            return "positive="+positive+" negative="+negative+" total="+(positive+negative);
        }
    }
}
"@

$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($tree in @($runtime, $hostTree, (ReadUnit 'Presentation/EtgMultiplayerGunPresentation.cs'), (ReadUnit "$weapons/EtgMultiplayerWeaponsState.cs"), (ReadUnit "$weapons/EtgMultiplayerWeaponOperationReplayCore.cs"))) { $trees.Add($tree) }
foreach ($k in @{'host-members'=$parts; 'engine-boundary'=$engine; 'fixture'=$fixture; 'cases'=$cases}.GetEnumerator()) {
    $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($k.Value, $c5, $k.Key+'.cs'))
}
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($p in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES')).Split([IO.Path]::PathSeparator)) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)) }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('RemoteVisualW2109', $trees, $refs, $options)
$image = [IO.MemoryStream]::new()
try {
    $result = $comp.Emit($image)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $asm = [Reflection.Assembly]::Load($image.ToArray())
    $counts = $asm.GetType('EtgMultiplayer.RemoteVisualCases',$true).GetMethod('Run').Invoke($null,$null)
    Write-Output "$label PASS C#5 offline; $counts"
} finally { $image.Dispose() }
