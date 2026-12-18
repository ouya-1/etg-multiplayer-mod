#requires -Version 7
using namespace Microsoft.CodeAnalysis
using namespace Microsoft.CodeAnalysis.CSharp

# #3070: run both versions' actual private entry points with the same isolated native objects.
# All compilations and mutation controls stay in memory. No legacy entry points or game files.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$baseCommit = '482c1432bffd7eaccc80d90e00412cb94ef2818b'
$exitPath = 'src/Presentation/EtgMultiplayerEnemyVisuals.cs'
$hostPath = 'src/Presentation/EtgMultiplayerWeaponNativeVfx.cs'
function Source([string]$rel) { [IO.File]::ReadAllText((Join-Path $root $rel)) }
function Original([string]$rel) {
    $out = & git --no-optional-locks -C $root show ($baseCommit + ':' + $rel)
    if ($LASTEXITCODE) { throw "Missing immutable baseline: $rel" }
    $out -join [char]10
}
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
function Tree([string]$s) {
    $t = [CSharpSyntaxTree]::ParseText($s, $parse)
    $bad = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($bad.Count) { throw ($bad -join [Environment]::NewLine) }
    $t
}
function TypeIn([string]$rel,[string]$name) {
    $types = @((Tree (Source $rel)).GetRoot().DescendantNodes() | Where-Object {
        $_.Identifier.ValueText -ceq $name -and $_.Kind() -in 'ClassDeclaration','StructDeclaration' })
    if ($types.Count -ne 1) { throw "Expected one $name in $rel" }
    $types[0]
}
function Pick($type,[string[]]$names) {
    foreach ($name in $names) {
        $m = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if (!$m.Count) { throw "Missing $name on $($type.Identifier.ValueText)" }
        $m | ForEach-Object { $_.ToString() }
    }
}
function NL([string]$s) { $s.Replace([string][char]13,'') }
$oldFlow = Original $exitPath
$flow = Source $exitPath
$oldHostRoot = (Tree (Original $hostPath)).GetRoot()
$hostRoot = (Tree (Source $hostPath)).GetRoot()
$oldFlowRoot = (Tree $oldFlow).GetRoot()
$flowRoot = (Tree $flow).GetRoot()
foreach ($pair in @(@($oldHostRoot,$hostRoot),@($oldFlowRoot,$flowRoot))) {
    if ((NL $pair[0].Usings.ToFullString()) -cne (NL $pair[1].Usings.ToFullString())) { throw 'Using context changed.' }
}
$defs = $flowRoot.Members[0].Members
if ($flowRoot.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $defs.Count -ne 1 -or
    $defs[0].Identifier.Text -cne 'EnemyReplicaVisualFlow' -or $defs[0].Modifiers.ToString() -cne 'internal sealed') {
    throw 'Expected one standalone EnemyReplicaVisualFlow.'
}
$priorHost = $oldHostRoot.Members[0].Members[0]
$nextHost = $hostRoot.Members[0].Members[0]
if ($nextHost.BaseList.ToString() -cne $priorHost.BaseList.ToString()) { throw 'Native host interface changed.' }
for ($i=0; $i -lt $priorHost.Members.Count; $i++) {
    if ((NL $nextHost.Members[$i].ToString()) -cne (NL $priorHost.Members[$i].ToString())) {
        throw "Existing host/Harmony member changed: $i"
    }
}
$newMembers = @($nextHost.Members | Select-Object -Skip $priorHost.Members.Count)
function DirectFields($members) {
    @($members | Where-Object { $_.Kind() -eq 'FieldDeclaration' -and $_.Modifiers.ToString() -notmatch 'static|const' } |
        ForEach-Object { $_.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText } } | Sort-Object) -join ','
}
if ((DirectFields $newMembers) -cne (DirectFields $oldFlowRoot.Members[0].Members[0].Members)) { throw 'Direct plugin instance storage changed.' }
$bridges = @($newMembers | ForEach-Object {$_.ToString()}) -join [char]10
$combat = 'src/Gameplay/Combat/'
$net = 'src/Networking/'
$enemy = TypeIn ($combat+'EtgMultiplayerModEnemyLifecycle.cs') 'EnemyState'
$poseOwner = TypeIn ($combat+'EtgMultiplayerEnemyGunPose.cs') 'EtgMultiplayerPlugin'
$projectileRegions = (Tree (Source ($combat+'EtgMultiplayerProjectiles.cs'))).GetRoot().Members[0].Members[0].Members
$projectile = @($projectileRegions | Where-Object { $_.Identifier.ValueText -ceq 'NetworkProjectile' -and
    $_.Members.Declaration.Variables.Identifier.ValueText -ccontains 'projectile' })
if ($projectile.Count -ne 1) { throw 'Missing native projectile identity.' }
$logging = TypeIn 'src/Diagnostics/EtgMultiplayerPerfSwitches.cs' 'EtgMultiplayerPlugin'
$logFlow = TypeIn 'src/Runtime/EtgMultiplayerModLoggingShutdown.cs' 'ShutdownLogFlow'
$identity = TypeIn 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs' 'EtgMultiplayerPlugin'
$identityFlow = TypeIn 'src/Session/EtgMultiplayerIdentity.cs' 'ParticipantIdentityFlow'
$wire = TypeIn ($net+'EtgMultiplayerProtocol.cs') 'WireProtocol'
$tags = @('Magic','Revision','CompatibilityRevision','DatagramBudget','EnvelopeSize','MaxInnerPayload')
$sample = TypeIn 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMineFlayerTrailSampler.cs' 'MineFlayerTrailSampler'
$sampleMembers = Pick $sample @('MaxVertices','Snapshot','Valid','Finite')
$enemyFields = Pick $enemy @('actor','guid','wireId','visible','hittable','gunHidden','handHidden','sampleSeq','clipIndex','shadowSprite','animator','gunPose','touchDamageNeutralized','hostWeaponCache')
$projectileFields = Pick $projectile[0] @('id','projectile','owner','template','kind','module','variant')
$poseMethods = Pick $poseOwner @('NativeEnemyGun','NativeEnemyGuns','EnemyGunNormalPosition','EnemyGunFlippedPosition',
    'EnemyGunCache','ResolveEnemyGun','SampleEnemyGunPose','ApplyReplicaEnemyGunPose')
$hostExtras = @((Pick $identity @('ProtocolRevision')); (Pick $logging @('StatusLogSample','LogStatusSample')); $poseMethods)
$logProjection = 'namespace EtgMultiplayer { internal sealed class ShutdownLogFlow { ' + (Pick $logFlow @('ShouldLog')) + ' } }'


$native = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HarmonyLib {
    public static class AccessTools {
        public static FieldInfo Field(Type t,string key) { return t.GetField(key, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); }
    }
}
namespace UnityEngine {
    public class Object {
        public static T Instantiate<T>(T original) where T:class { return original; } // native spawn is not exercised
    }
    public struct Vector2 { public float x,y; public Vector2(float x,float y) {this.x=x;this.y=y;} }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z) {this.x=x;this.y=y;this.z=z;}
        public static Vector3 zero {get {return new Vector3();}}
        public static bool operator ==(Vector3 a,Vector3 b) {return a.x==b.x && a.y==b.y && a.z==b.z;}
        public static bool operator !=(Vector3 a,Vector3 b) {return !(a==b);}
        public override bool Equals(object o) {return o is Vector3 && this==(Vector3)o;}
        public override int GetHashCode() {return x.GetHashCode()^y.GetHashCode()^z.GetHashCode();}
    }
    public struct Quaternion {public static Quaternion Euler(float a,float b,float c){return new Quaternion();}}
    public struct Color {
        public float r,g,b,a; public Color(float r,float g,float b,float a){this.r=r;this.g=g;this.b=b;this.a=a;}
        public static Color black {get{return new Color(0,0,0,1);}}
    }
    public static class Time {public static float unscaledTime;}
    public static class Mathf {public static int RoundToInt(float n){return (int)Math.Round(n);} public static float DeltaAngle(float a,float b){return b-a;}}
    public class Component : Object {
        public GameObject gameObject; public bool enabled=true;
        public Transform transform {get{return gameObject.transform;}} public Renderer renderer {get{return GetComponent<Renderer>();}}
        public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
        public T GetComponentInChildren<T>() where T:class {return GetComponent<T>();}
        public T[] GetComponentsInChildren<T>(bool inactive) where T:class {return gameObject.All<T>();}
    }
    public class Renderer : Component {}
    public class Transform : Component {
        public Transform parent; public string name; public int childCount; public Vector3 localPosition,position,localEulerAngles;
        public Quaternion localRotation; public Transform Find(string key){return null;}
    }
    public class GameObject : Object {
        public bool activeInHierarchy=true,activeSelf=true; public Transform transform;
        public Renderer renderer {get{return GetComponent<Renderer>();}}
        private readonly List<Component> parts=new List<Component>();
        private readonly Dictionary<Type,Array> descendants=new Dictionary<Type,Array>();
        public int childQueries;
        public GameObject(string name) {transform=Add(new Transform());transform.name=name;}
        public T Add<T>(T x) where T:Component {parts.Add(x);x.gameObject=this;return x;}
        public T GetComponent<T>() where T:class {for(int i=0;i<parts.Count;i++){T part=parts[i] as T;if(part!=null)return part;}return null;}
        public void Children<T>(params T[] items) where T:class {descendants[typeof(T)]=items;}
        public T[] All<T>() where T:class {childQueries++;Array a;return descendants.TryGetValue(typeof(T),out a)?(T[])a:Empty<T>.Value;}
        private static class Empty<T> {public static readonly T[] Value=new T[0];}
        public void SetActive(bool v){activeSelf=activeInHierarchy=v;}
    }
}
public class SpriteCollection {public object[] spriteDefinitions=new object[16];}
public class tk2dBaseSprite : Component {
    public SpriteCollection Collection=new SpriteCollection(); public int spriteId; public bool FlipY;
    public float HeightOffGround; public tk2dSprite[] outlines;
    public void SetSprite(int value){spriteId=value;} public void AttachRenderer(tk2dBaseSprite r){}
    public void UpdateZDepth(){} public void ForceRotationRebuild(){}
}
public class tk2dSprite : tk2dBaseSprite {}
public class tk2dSpriteAnimationClip {public string name;}
public class tk2dSpriteAnimation {public tk2dSpriteAnimationClip[] clips;}
public class tk2dSpriteAnimator : Component {public tk2dSpriteAnimation Library;}
public static class SpriteOutlineManager {
    private static readonly tk2dSprite[] empty=new tk2dSprite[4];
    public static tk2dSprite[] GetOutlineSprites(tk2dBaseSprite s){return s.outlines ?? empty;}
    public static bool HasOutline(tk2dBaseSprite s){return s.outlines!=null && s.outlines.Length>0 && s.outlines[0]!=null;}
    public static void AddOutlineToSprite(tk2dBaseSprite s,Color c,float depth){
        GameObject go=new GameObject("outline");go.transform.parent=s.transform;go.Add(new Renderer());s.outlines=new[]{go.Add(new tk2dSprite())};
    }
}
public class HealthHaver {public void RegisterBodySprite(tk2dBaseSprite sprite){}}
public class AIAnimator : Component {
    public AIAnimator ChildAnimator;public bool IsBodySprite;public tk2dBaseSprite sprite;public HealthHaver healthHaver;
    public class NamedDirectionalAnimation {public string name;public DirectionalAnimation anim;}
    public List<NamedDirectionalAnimation> OtherAnimations;
}
public class DirectionalAnimation {
    public enum DirectionType{None,Single} public DirectionType Type; public class Info{public string name;}
    public Info GetInfo(float angle){return null;}
}
public class AttackBehaviorBase {}
public class BulletBroRepositionBehavior : AttackBehaviorBase {public bool HideGun;public string primeAnim,chargeAnim,hitAnim;}
public class SpawnReinforcementsBehavior : AttackBehaviorBase {public bool HideGun;public string DirectionalAnimation;}
public interface IAttackBehaviorGroup {int Count {get;} AttackBehaviorBase GetAttackBehavior(int i);}
public class BehaviorSpeculator {public List<AttackBehaviorBase> AttackBehaviors;}
public class GenericIntroDoer : Component {public bool HideGunAndHand;}
public class BulletBrosIntroDoer : Component {public GameObject shadowDummy;}
public class BroController : Component {public string enrageAnim;public AIActor aiActor;}
public static class StaticReferenceManager {public static readonly List<BroController> AllBros=new List<BroController>();}
public class CollisionData {}
public class SpeculativeRigidbody : Component {public object PixelColliders=new object();public Action<CollisionData> OnCollision;public int gate;}
public enum CollisionLayer{PlayerHitBox=1,PlayerCollider=3}
public static class CollisionMask {public static int LayerToMask(CollisionLayer a,CollisionLayer b){return (1<<(int)a)|(1<<(int)b);}}
public class PlayerHandController : Component {public tk2dSprite sprite;public Transform attachPoint;public float handHeightFromGun;}
public class Gun : Component {
    public tk2dSprite model;public Transform PrimaryHandAttachPoint;public bool NoOwnerOverride;
    public tk2dBaseSprite GetSprite(){return model;} public void HandleSpriteFlip(bool flipped){} public void Initialize(AIActor actor){}
    public void ToggleRenderers(bool on){
        if(model==null)return;model.renderer.enabled=on;
        foreach(tk2dSprite s in SpriteOutlineManager.GetOutlineSprites(model))if(s!=null)s.renderer.enabled=on;
    }
}
public class AIShooter : Component {
    public Gun CurrentGun; public Transform gunAttachPoint;
    public Vector3 attachPointCachedPosition,attachPointCachedFlippedPosition;
    public List<PlayerHandController> m_attachedHands;
}
public class GunHandController : Component {public Gun Gun;public object GunFlipMaster;public int GunId;public PlayerHandController handObject;}
public static class PickupObjectDatabase {public static object GetById(int id){return null;}}
public static class BraveUtility {public static Vector3 QuantizeVector(Vector3 x,float scale){return x;}}
public static class DepthLookupManager {public static void ProcessRenderer(Renderer r){}}
public class Projectile : Component {}
public class AIBulletBank {public class Entry{public string Name;public GameObject BulletObject;} public List<Entry> Bullets=new List<Entry>();}
public class AIActor : Component {
    public AIShooter aiShooter;public AIAnimator aiAnimator;public HealthHaver healthHaver;public tk2dSprite sprite;public SpeculativeRigidbody specRigidbody;
    public GameObject ShadowObject;public BehaviorSpeculator behaviorSpeculator;public float CollisionDamage=5f;public AIBulletBank bulletBank;
    public void OnNativeCollision(CollisionData hit){}
}
namespace EtgMultiplayer {
    public static class WireProtocol { __WIRE__ }
    public sealed class MineFlayerTrailSampler { __SAMPLER__ }
    public sealed class MineFlayerTrailResources {
        public const string Guid="8b0dd96e2fe74ec7bebc1bc689c0008a"; public readonly Projectile Template;
        public MineFlayerTrailResources(AIActor actor){Template=actor.bulletBank.Bullets[0].BulletObject.GetComponent<Projectile>();}
    }
    internal sealed class MineFlayerTrailVisual {
        internal int applies,disposes;
        internal MineFlayerTrailVisual(MineFlayerTrailResources resources){}
        internal bool Apply(MineFlayerTrailSampler.Snapshot mesh){applies++;return mesh!=null;}
        internal void Dispose(){disposes++;}
    }
}
'@
$native = $native.Replace('__WIRE__',((Pick $wire $tags) -join [char]10)).Replace('__SAMPLER__',($sampleMembers -join [char]10))

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using HarmonyLib;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        __BRIDGES__
        __EXTERNAL__
        private sealed class EnemyState { __ENEMY__ }
        internal sealed partial class NetworkProjectile { __PROJECTILE__ }
        private sealed class BossFrame {public byte flags;}
        private sealed class ProjectileState {
            internal readonly HashSet<uint> removedProjectileIds=new HashSet<uint>();
            internal readonly Dictionary<uint,NetworkProjectile> remoteProjectiles=new Dictionary<uint,NetworkProjectile>();
        }
        private readonly ProjectileState projectilesState=new ProjectileState();
        private readonly Dictionary<int,EnemyState> enemyStates=new Dictionary<int,EnemyState>();
        private readonly Dictionary<int,object> clientSpectreViews=new Dictionary<int,object>();
        private readonly Dictionary<int,BossFrame> bossFrames=new Dictionary<int,BossFrame>();
        private readonly HashSet<tk2dBaseSprite> enemyChildPresentedSprites=new HashSet<tk2dBaseSprite>();
        private float bossReceivedAt=-100f; private long replicaShadowReflectionOk,replicaShadowReflectionMissing,replicaShadowFallbackOk,
            replicaShadowFallbackFailed,replicaShadowSkippedNoHasShadow,replicaShadowInnateFlight,replicaOutlinesRestored,replicaOutlineFailures,replicaOutlineExceptions;
        private bool IsClient=true,sessionStarted=true,hosting,verboseLogs,canCreate=true,trailScope=true;
        private int hostFloorCounter=2; private string lastLog; private int statusSyncs,captureFailures;
        private sealed class MineFlayerTrailCapture {internal uint id;internal int floor;}
        private readonly Dictionary<uint,MineFlayerTrailCapture> mineFlayerTrailPending=new Dictionary<uint,MineFlayerTrailCapture>();
        private AIActor trailTemplate;
        private void SyncRegisteredEnemyStatusBodies(AIActor actor){statusSyncs++;}
        private void SyncReplicaContactGateForBody(SpeculativeRigidbody body){body.gate=ReplicaPlayerBodyIgnoreMask;}
        private void LogBoth(string line){lastLog=line;}
        private bool MineFlayerTrailHostScope(){return trailScope;}
        private bool CanCreateEnemyDummies(){return canCreate;}
        private string ResourceGuidFor(int id){return id==3?MineFlayerTrailResources.Guid:"other";}
        private AIActor ResolveEnemyTemplate(int id){return id==3?trailTemplate:null;}
        private void MineFlayerTrailCaptureFailed(object error){captureFailures++;}

        private static int checks;
        private static void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);checks++;}
        private sealed class NativeObserver {internal void Collision(CollisionData hit){}}
        private static GameObject Node(string name){GameObject go=new GameObject(name);go.Add(new Renderer());return go;}
        private static AIActor Actor(bool withGun,bool withHand) {
            GameObject body=Node("body");AIActor a=body.Add(new AIActor());
            a.sprite=body.Add(new tk2dSprite());a.healthHaver=new HealthHaver();a.specRigidbody=body.Add(new SpeculativeRigidbody());
            a.specRigidbody.OnCollision+=a.OnNativeCollision;a.specRigidbody.OnCollision+=new NativeObserver().Collision;
            a.ShadowObject=Node("shadow");a.ShadowObject.Add(new tk2dSprite());a.ShadowObject.transform.parent=a.transform;
            if(withGun||withHand){
                a.aiShooter=body.Add(new AIShooter());a.aiShooter.gunAttachPoint=new GameObject("mount").transform;
                a.aiShooter.m_attachedHands=new List<PlayerHandController>();
                if(withGun){GameObject g=Node("gun");g.transform.parent=a.aiShooter.gunAttachPoint;Gun gun=g.Add(new Gun());
                    gun.model=g.Add(new tk2dSprite());a.aiShooter.CurrentGun=gun;SpriteOutlineManager.AddOutlineToSprite(gun.model,Color.black,0.35f);}
                if(withHand){GameObject h=Node("hand");h.transform.parent=a.transform;PlayerHandController hand=h.Add(new PlayerHandController());
                    hand.sprite=h.Add(new tk2dSprite());hand.attachPoint=new GameObject("anchor").transform;
                    a.aiShooter.m_attachedHands.Add(hand);a.aiShooter.m_attachedHands.Add(null);}
            }
            return a;
        }
        private static EnemyState EnemyFor(AIActor actor){
            return new EnemyState{actor=actor,guid="visual",wireId=7,sampleSeq=1,visible=true,hittable=true,shadowSprite=3};
        }
        private static EtgMultiplayerPlugin Client(){var c=new EtgMultiplayerPlugin();c.visualState.replicaFirstWindowPending=false;return c;}
        private static void ReflectionSurface(EtgMultiplayerPlugin a) {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            Type t=typeof(EtgMultiplayerPlugin);FieldInfo state=t.GetField("visualState",flags);
            Check(state!=null && state.IsInitOnly && state.FieldType.FullName=="EtgMultiplayer.EtgMultiplayerPlugin+EnemyVisualsState","nested census owner");
            foreach(string key in new[]{"replicaTouchCalls","replicaTouchSkipHost","replicaTouchSkipNoBody"})
                Check(t.GetField(key,flags)!=null && t.GetField(key,flags).FieldType==typeof(long),"native counter "+key);
            foreach(string key in new[]{"mineFlayerTrails","replicaStackViews","scratchReplicaStackIds"})
                Check(state.FieldType.GetField(key,flags|BindingFlags.Public)!=null,"declared census field "+key);
            Check(a.visualState.replicaDiagTimer==30f && a.visualState.replicaLastId==-1 && new ReplicaStackView().handCount==-1,"initializer values");
            Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==410 && ProtocolRevision==255,"protocol constants");
        }
        private static void Sampling() {
            bool gun,hand;var st=new EnemyState();var pose=SampleAuthorityWeaponRenderBits(st,null,out gun,out hand);
            Check(gun && hand && pose.IsEmpty && st.hostWeaponCache==null,"null actor default");
            AIActor noGun=Actor(false,false);pose=SampleAuthorityWeaponRenderBits(noGun,out gun,out hand);
            Check(gun && hand && pose.IsEmpty,"missing shooter default");
            AIActor actor=Actor(true,false);actor.aiShooter.m_attachedHands=null;
            actor.aiShooter.CurrentGun.model.renderer.enabled=false;pose=SampleAuthorityWeaponRenderBits(st,actor,out gun,out hand);
            Check(!gun && hand && (pose.flags&EnemyGunPose.Present)!=0,"missing hands preserve default; sample actual gun renderer");
            object cache=st.hostWeaponCache;int queries=actor.gameObject.childQueries;
            SampleAuthorityWeaponRenderBits(st,actor,out gun,out hand);
            Check(object.ReferenceEquals(cache,st.hostWeaponCache) && actor.gameObject.childQueries==queries,"stable actor reuses sampling cache");
            AIActor swap=Actor(true,true);swap.aiShooter.m_attachedHands[0].renderer.enabled=false;
            SampleAuthorityWeaponRenderBits(st,swap,out gun,out hand);
            Check(gun && !hand && swap.gameObject.childQueries==1,"reused state samples replacement actor not old hands");
            AIActor pair=Actor(false,false);GameObject gh=Node("pair");var ctl=gh.Add(new GunHandController());
            ctl.Gun=swap.aiShooter.CurrentGun;ctl.GunFlipMaster=new object();gh.Children<PlayerHandController>(swap.aiShooter.m_attachedHands[0]);
            pair.gameObject.Children<GunHandController>(ctl);NativeEnemyGuns[ctl.Gun]=new NativeEnemyGun();
            pose=SampleAuthorityWeaponRenderBits(st,pair,out gun,out hand);
            Check(pose.flags==EnemyGunPose.Pair && gun && !hand && (pose.left&(EnemyGunPose.NodeActive|EnemyGunPose.GunDrawn|EnemyGunPose.Positioned))
                ==(EnemyGunPose.NodeActive|EnemyGunPose.GunDrawn|EnemyGunPose.Positioned) && pose.right==0,"paired renderer and positioned bits");
            gh.SetActive(false);pose=SampleAuthorityWeaponRenderBits(st,pair,out gun,out hand);
            Check(!gun && !hand && (pose.left&EnemyGunPose.NodeActive)==0,"inactive hand-node bits");
        }
        private static void Visuals(EtgMultiplayerPlugin a,EtgMultiplayerPlugin b) {
            AIActor actor=Actor(true,true);var st=EnemyFor(actor);a.enemyStates.Add(7,st);
            AIActor other=Actor(true,true);var otherState=EnemyFor(other);b.enemyStates.Add(7,otherState);
            var gun=actor.aiShooter.CurrentGun.model;var hand=actor.aiShooter.m_attachedHands[0];
            st.sampleSeq=0;a.TickReplicaVisualStack(0f);b.TickReplicaVisualStack(0f);
            Check(!gun.renderer.enabled && !hand.renderer.enabled && !actor.ShadowObject.renderer.enabled,"unposed stack stays dark");
            Check(other.aiShooter.CurrentGun.model.renderer.enabled && b.visualState.replicaStackViews.Count==1,"equal ids isolated");
            Check(st.touchDamageNeutralized && actor.CollisionDamage==0f && a.replicaTouchCalls==1 && a.visualState.replicaTouchDetached==1 &&
                actor.specRigidbody.gate==ReplicaPlayerBodyIgnoreMask && actor.specRigidbody.OnCollision.GetInvocationList().Length==1 &&
                actor.specRigidbody.OnCollision.Target is NativeObserver,"detach only actor collision and keep separate native gate");
            Check(a.visualState.replicaStackViews[7].hands.Length==1 && a.visualState.replicaHandOutlinesCreated==1,"null hand skipped and outline cached");
            var old=a.visualState.replicaStackViews[7];var cachedHands=old.hands;var cachedOutline=old.gunOutlines;
            st.sampleSeq=1;st.gunHidden=true;st.handHidden=false;st.hittable=false;a.TickReplicaVisualStack(0f);
            Check(!gun.renderer.enabled && hand.renderer.enabled && actor.ShadowObject.renderer.enabled,"gun only hidden; ordinary nonhittable actor still visible");
            Check(actor.ShadowObject.GetComponent<tk2dBaseSprite>().spriteId==3,"authored shadow sprite");
            gun.renderer.enabled=true;gun.outlines[0].renderer.enabled=true;a.TickReplicaRenderReassert();
            Check(!gun.renderer.enabled && !gun.outlines[0].renderer.enabled && hand.renderer.enabled && a.visualState.replicaRenderReasserted==2,"reassert only hidden gun and outline");
            st.gunHidden=false;st.handHidden=true;st.sampleSeq++;a.TickReplicaVisualStack(0f);
            hand.renderer.enabled=true;hand.sprite.outlines[0].renderer.enabled=true;a.TickReplicaRenderReassert();
            Check(gun.renderer.enabled && !hand.renderer.enabled && !hand.sprite.outlines[0].renderer.enabled,"hand-only reassert leaves visible gun");
            st.handHidden=false;st.sampleSeq++;a.TickReplicaVisualStack(0f);a.TickReplicaRenderReassert();
            Check(gun.renderer.enabled && hand.renderer.enabled && object.ReferenceEquals(cachedHands,old.hands) &&
                object.ReferenceEquals(cachedOutline,old.gunOutlines),"reshow uses same cached renderers");
            st.gunPose.flags=EnemyGunPose.Present|EnemyGunPose.HandsHigh;st.gunPose.rotation=32;st.sampleSeq++;a.TickReplicaVisualStack(0f);
            Check(old.posedGun==actor.aiShooter.CurrentGun && hand.sprite.HeightOffGround==0.15f && hand.renderer.enabled,"native gun pose and live hand anchor");
            hand.attachPoint.gameObject.SetActive(false);a.TickReplicaVisualStack(0f);
            Check(!hand.renderer.enabled && gun.renderer.enabled,"inactive pose anchor hides only hand");
            a.enemyChildPresentedSprites.Add(actor.ShadowObject.GetComponent<tk2dBaseSprite>());st.shadowSprite=5;st.sampleSeq++;a.TickReplicaVisualStack(0f);
            Check(actor.ShadowObject.GetComponent<tk2dBaseSprite>().spriteId==3,"child sprite presentation takes precedence");
            Time.unscaledTime=10;a.bossReceivedAt=10;a.bossFrames[7]=new BossFrame{flags=0};a.TickReplicaVisualStack(0f);
            Check(!actor.ShadowObject.renderer.enabled && gun.renderer.enabled,"fresh boss bit gates shadow independently");
            Time.unscaledTime=14;a.TickReplicaVisualStack(0f);Check(actor.ShadowObject.renderer.enabled,"stale shadow falls back");
            AIActor replacement=Actor(true,false);st.actor=replacement;st.gunPose=new EnemyGunPose();st.sampleSeq++;st.gunHidden=true;a.TickReplicaVisualStack(0f);
            Check(!object.ReferenceEquals(old,a.visualState.replicaStackViews[7]) && a.visualState.replicaStackViews[7].actor==replacement &&
                a.visualState.replicaStackViews[7].hands.Length==0 && !replacement.aiShooter.CurrentGun.model.renderer.enabled,"numeric id rebuilds actor and missing hands");
            Check(gun.renderer.enabled && other.aiShooter.CurrentGun.model.renderer.enabled,"replacement never writes retired or foreign renderer");
            a.NeutralizeReplicaTouchDamage(st);Check(a.replicaTouchCalls==3 && a.visualState.replicaTouchDetached==1,"touch gate repeats without duplicate detach");
            var spectator=Actor(false,false);a.enemyStates[8]=EnemyFor(spectator);a.clientSpectreViews[8]=new object();
            a.TickReplicaVisualStack(2f);Check(!a.visualState.replicaStackViews.ContainsKey(8) && spectator.CollisionDamage==5f,"spectre stays on its own path");
            a.enemyStates.Remove(7);a.TickReplicaVisualStack(2f);Check(a.visualState.replicaStackViews.Count==0 && b.visualState.replicaStackViews.Count==1,"prune local absence only");
            b.ClearReplicaStackViews();Check(b.visualState.replicaStackViews.Count==0 && b.visualState.scratchReplicaStackIds.Count==0 &&
                b.visualState.replicaStackPruneTimer==0f && b.enemyStates.Count==1,"clear stack does not clear authoritative enemy table");
            var authority=Client();authority.IsClient=false;var native=EnemyFor(Actor(true,true));authority.enemyStates[7]=native;
            authority.NeutralizeReplicaTouchDamage(null);authority.NeutralizeReplicaTouchDamage(native);authority.TickReplicaVisualStack(0f);
            Check(authority.replicaTouchSkipHost==2 && authority.replicaTouchCalls==0 && authority.visualState.replicaStackViews.Count==0 &&
                native.actor.CollisionDamage==5f && native.actor.specRigidbody.OnCollision.GetInvocationList().Length==2,"authority never detaches native collision");
            var missing=EnemyFor(null);a.NeutralizeReplicaTouchDamage(missing);missing.actor=Actor(false,false);missing.actor.specRigidbody.PixelColliders=null;
            a.NeutralizeReplicaTouchDamage(missing);Check(a.replicaTouchSkipNoBody==2 && !missing.touchDamageNeutralized,"missing body safe");
            a.visualState.replicaDiagTimer=0f;a.TickReplicaVisualStack(0f);
            Check(a.lastLog.Contains("touch=calls:3/detached:1/skipHost:0/skipNoBody:2") && a.replicaTouchCalls==0 &&
                a.visualState.replicaDiagTimer==30f,"diagnostics report and reset original reflection counters");
        }

        private static void Silhouette() {
            var c=Client();var bro=Actor(true,true);var dummy=Node("intro dummy");bro.gameObject.Add(new BulletBrosIntroDoer{shadowDummy=dummy});
            var st=EnemyFor(bro);st.animator=bro.gameObject.Add(new tk2dSpriteAnimator{Library=new tk2dSpriteAnimation{clips=new[]{
                new tk2dSpriteAnimationClip{name="intro"},new tk2dSpriteAnimationClip{name="idle"}}}});
            c.enemyStates[7]=st;c.TickReplicaVisualStack(0f);
            Check(dummy.renderer.enabled && !bro.ShadowObject.renderer.enabled && !bro.aiShooter.CurrentGun.renderer.enabled,"twin intro silhouette");
            st.clipIndex=1;st.sampleSeq++;st.hittable=false;c.TickReplicaVisualStack(0f);
            Check(!dummy.renderer.enabled && bro.ShadowObject.renderer.enabled && bro.aiShooter.CurrentGun.renderer.enabled,"twin clip end restores without hittable proxy");
        }
        private static byte[] TrailPacket(uint id,uint seq,bool ended) {
            var mesh=new MineFlayerTrailSampler.Snapshot {Visible=true,Count=4,Positions=new Vector3[4],UV=new Vector2[4],Colors=new Color[4]};
            var frame=new MineFlayerTrailWire.Frame{ProjectileId=id,Sequence=seq,Owner=3,Template=0,Ended=ended,Mesh=ended?null:mesh};
            byte[][] outbox;
            Check(MineFlayerTrailWire.TryEncode(frame,ProtocolRevision,out outbox) && outbox.Length==1 && outbox[0][4]==0xBC &&
                outbox[0][5]==255 && outbox[0].Length==(ended?32:176),"trail record wire length and bytes");
            return outbox[0];
        }
        private static NetworkProjectile Bind(EtgMultiplayerPlugin host,uint id) {
            host.trailTemplate=Actor(false,false);host.trailTemplate.bulletBank=new AIBulletBank();
            var template=new GameObject("bounce");template.Add(new Projectile());
            host.trailTemplate.bulletBank.Bullets.Add(new AIBulletBank.Entry{Name="bounce",BulletObject=template});
            var p=new NetworkProjectile{id=id,owner=3,template=0,projectile=new GameObject("live").Add(new Projectile())};
            host.projectilesState.remoteProjectiles[id]=p;return p;
        }
        private static void Trails() {
            var a=Client();var b=Client();uint id=82;byte[] one=TrailPacket(id,1,false);Time.unscaledTime=20;
            a.canCreate=false;a.HandleMineFlayerTrail(one);a.canCreate=true;a.sessionStarted=false;a.HandleMineFlayerTrail(one);a.sessionStarted=true;
            a.IsClient=false;a.HandleMineFlayerTrail(one);a.IsClient=true;Check(a.visualState.mineFlayerTrails.Replay.Count==0,"trail admissions");
            var broken=(byte[])one.Clone();broken[5]--;a.HandleMineFlayerTrail(broken);
            Check(a.visualState.mineFlayerTrails.Streams.Count==0,"foreign revision rejected");
            a.HandleMineFlayerTrail(one);a.TickMineFlayerTrailStreams();var stream=a.visualState.mineFlayerTrails.Streams[id];
            Check(stream.View==null && stream.Replica==null,"unbound descriptor waits");
            var p=Bind(a,id);Bind(b,id);b.HandleMineFlayerTrail(one);a.TickMineFlayerTrailStreams();b.TickMineFlayerTrailStreams();
            var view=stream.View;var foreign=b.visualState.mineFlayerTrails.Streams[id].View;
            Check(view!=null && view.applies==1 && stream.Drawn==1 && object.ReferenceEquals(stream.Replica,p) &&
                foreign!=null && foreign!=view,"bind stream exact replica independently");
            a.TickMineFlayerTrailStreams();Check(view.applies==1,"same frame never redrawn");
            a.projectilesState.remoteProjectiles[id]=new NetworkProjectile{id=id,owner=3,template=0,projectile=p.projectile};
            a.TickMineFlayerTrailStreams();Check(view.disposes==1 && !a.visualState.mineFlayerTrails.Streams.ContainsKey(id),"same id and projectile with new descriptor retires exact old stream");
            a.RetireMineFlayerTrail(id);a.RetireMineFlayerTrail(id);a.HandleMineFlayerTrail(TrailPacket(id,2,false));
            Check(view.disposes==1 && a.visualState.mineFlayerTrails.Streams.Count==0 && foreign.disposes==0,"repeated retire and tombstone isolation");
            b.RetireMineFlayerTrail(id);b.RetireMineFlayerTrail(id);
            Check(foreign.disposes==1 && b.visualState.mineFlayerTrails.Streams.Count==0,"explicit retire once");
            a.ClearMineFlayerTrailStreams();a.HandleMineFlayerTrail(one);a.TickMineFlayerTrailStreams();var reborn=a.visualState.mineFlayerTrails.Streams[id].View;
            Check(reborn!=null && reborn!=view && a.visualState.mineFlayerTrails.Replay.Count==1,"full clear admits new lifetime");
            a.HandleMineFlayerTrail(TrailPacket(id,2,true));Check(reborn.disposes==1 && a.visualState.mineFlayerTrails.Streams.Count==0,"end frame disposes");
            a.ClearMineFlayerTrailStreams();a.HandleMineFlayerTrail(one);a.TickMineFlayerTrailStreams();var last=a.visualState.mineFlayerTrails.Streams[id].View;
            a.sessionStarted=false;a.TickMineFlayerTrailStreams();a.TickMineFlayerTrailStreams();
            Check(last.disposes==1 && a.visualState.mineFlayerTrails.Resource==null && a.visualState.mineFlayerTrails.Replay.Count==0,"stopped session clears only once");
            var capture=new MineFlayerTrailCapture{id=9,floor=2};var h=Client();h.PublishMineFlayerTrailCapture(capture);
            h.IsClient=false;h.hosting=true;h.trailScope=false;h.PublishMineFlayerTrailCapture(capture);h.trailScope=true;
            capture.floor=3;h.PublishMineFlayerTrailCapture(capture);Check(h.mineFlayerTrailPending.Count==0,"host capture role scope and floor");
            capture.floor=2;h.PublishMineFlayerTrailCapture(capture);
            Check(h.mineFlayerTrailPending.Count==1 && object.ReferenceEquals(h.mineFlayerTrailPending[9],capture),"host publishes original capture");
        }
        private static void HotPath() {
            var c=Client();var state=EnemyFor(Actor(true,true));state.visible=false;c.enemyStates[1]=state;
            for(int i=0;i<8192;i++){c.TickReplicaVisualStack(0f);c.TickReplicaRenderReassert();}
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<32768;i++){c.TickReplicaVisualStack(0f);c.TickReplicaRenderReassert();}
            long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
            Check(allocated==0 && !state.actor.aiShooter.CurrentGun.model.renderer.enabled,"warmed traversal and reassert allocate zero bytes");
        }
        public static int RunW2011() {
            checks=0;var a=Client();var b=Client();ReflectionSurface(a);Sampling();Visuals(a,b);Silhouette();Trails();HotPath();return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('__EXTERNAL__',($hostExtras -join [char]10)).Replace('__ENEMY__',($enemyFields -join [char]10)).Replace('__PROJECTILE__',($projectileFields -join [char]10))

$refs = [MetadataReference[]]@([IO.Directory]::GetFiles("$PSHOME/ref",'*.dll') | ForEach-Object { [MetadataReference]::CreateFromFile($_) })
$identityProjection = 'namespace EtgMultiplayer { internal sealed class ParticipantIdentityFlow { ' + (Pick $identityFlow @('ProtocolRevision')) + ' } }'
$trees = [SyntaxTree[]]@((Tree $native)
    (Tree $logProjection)
    (Tree $identityProjection)
    (Tree (Source ($net+'EtgMultiplayerEnemyGunPoseWire.cs')))
    (Tree (Source ($net+'EtgMultiplayerMineFlayerTrailWire.cs')))
    (Tree (Source ($net+'EtgMultiplayerMineFlayerTrailTransport.cs')))
    (Tree (Source 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMineFlayerTrailReplay.cs')))
$opts = [CSharpCompilationOptions]::new([OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([OptimizationLevel]::Release)
$shared = [CSharpCompilation]::Create('W2011',$trees,$refs,$opts)
function Run-Version([string]$label,[string]$subject,[string]$adapters,[string]$failure) {
    $stream = [IO.MemoryStream]::new()
    try {
        $compiled = $shared.WithAssemblyName("EnemyVisual_$label").AddSyntaxTrees((Tree $subject),(Tree $fixture.Replace('__BRIDGES__',$adapters))).Emit($stream)
        if (!$compiled.Success) { throw (($compiled.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true)
        try { $count = $type::RunW2011() }
        catch { if (!$failure -or $_.Exception.GetBaseException().Message -cne $failure) { throw }; return }
        if ($failure) { throw "Undetected mutation $label" }
        $count
    } finally { $stream.Dispose() }
}
$old = Run-Version baseline $oldFlow '' ''
$now = Run-Version current $flow $bridges ''
if ($old -ne $now -or $now -lt 50) {throw "Baseline/candidate evidence mismatch: $old / $now"}
$controls = @(
    ,@('identity',' || view.actor != actor','','numeric id rebuilds actor and missing hands')
    ,@('reassert','if (view.gunShown && view.handShown) continue;','if (view.gunShown || view.handShown) continue;','reassert only hidden gun and outline')
    ,@('gunbit','bool gunVisible = visible && !st.gunHidden;','bool gunVisible = visible;','gun only hidden; ordinary nonhittable actor still visible')
    ,@('retire','MineFlayerTrailTransport.Retire(visualState.mineFlayerTrails, id);','return;','explicit retire once')
    ,@('collision','if (RemoveActorCollisionHandlers(body))','if (false && RemoveActorCollisionHandlers(body))','detach only actor collision and keep separate native gate')
    ,@('twin','bool dummyOn = introWindow;','bool dummyOn = false;','twin intro silhouette')
)
foreach($m in $controls) {
    if ([regex]::Matches($flow,[regex]::Escape($m[1])).Count -ne 1) { throw "Ambiguous mutation $($m[0])" }
    Run-Version $m[0] ($flow.Replace($m[1],$m[2])) $bridges $m[3]
}
"W20-11 PASS: baseline $old/$old, current $now/$now, $($controls.Count)/$($controls.Count) named negative controls; C# 5 in memory, 32768 warmed stack/reassert cycles 0 B."
"Wire 255 / compat 410; trail 0xBC = 32 + 36n B, n=0/4 -> 32/176 B. No full plugin, native Harmony, Unity or peer run."
