#requires -Version 7
# W19-06: same host calls against the pre-extraction and current sources. The
# stand-ins model Unity objects only. No assemblies or fixtures are written.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$partsPath = 'src/Presentation/EtgMultiplayerReplicaParts.cs'
$hostPath = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterChildren.cs'
$baseline = '214feb739b29827f3142f7563c1ae54fa8b07e12'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Product([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Read-Base([string]$path) {
    $lines = & git --no-lazy-fetch -C $root show ($baseline + ':' + $path)
    if ($LASTEXITCODE -ne 0) { throw "Missing baseline: $path" }
    $lines -join [Environment]::NewLine
}
function Parse-CSharp([string]$source) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $t
}
function Find-Class($tree, [string]$name) {
    $hits = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($hits.Count -ne 1) { throw "Expected one class $name" }
    $hits[0]
}
function Find-Member($owner, [string]$name) {
    $hits = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($hits.Count -ne 1) { throw "Expected one $name on $($owner.Identifier.ValueText)" }
    $hits[0].ToString()
}
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(foreach ($dll in Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName)
})
function Run-Projection([string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) { Parse-CSharp $s })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('Parts_' + [guid]::NewGuid().ToString('N')), $trees, $refs, $opts)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $asm = [Reflection.Assembly]::Load($stream.ToArray())
        $asm.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true).GetMethod('RunW1906').Invoke($null, $null)
    } finally { $stream.Dispose() }
}
$before = Read-Base $partsPath
$parts = Read-Product $partsPath
$domainTree = Parse-CSharp $parts
$domain = Find-Class $domainTree ReplicaPartsOrchestrator
if ($domain.Parent.Name.ToString() -cne 'EtgMultiplayer' -or $domain.Modifiers.ToString() -cne 'internal static' -or
    $parts.Contains('partial class EtgMultiplayerPlugin')) { throw 'Expected namespace-level static replica-parts owner only.' }
$nativeTree = Parse-CSharp (Read-Product $hostPath)
$native = Find-Class $nativeTree EtgMultiplayerPlugin
$oldHostTree = Parse-CSharp (Read-Base $hostPath)
$oldHost = Find-Class $oldHostTree EtgMultiplayerPlugin
if ($nativeTree.GetRoot().Usings.ToString().Replace([string][char]13,'') -cne $oldHostTree.GetRoot().Usings.ToString().Replace([string][char]13,'')) { throw 'Original host usings changed.' }
foreach ($name in 'BeholsterChildBootstrap','InstallBeholsterChildHooks','UninstallBeholsterChildHooks',
    'BeholsterChildHasMirroredPrefix','BeholsterChildSourcesPrefix','BeholsterChildSourcePathPrefix',
    'BeholsterChildGetBossChildrenPrefix','BeholsterChildGetBossChildrenFinalizer','BeholsterChildDropPostfix','BeholsterChildClearPostfix') {
    if ((Find-Member $native $name).Replace([string][char]13,'') -cne (Find-Member $oldHost $name).Replace([string][char]13,'')) {
        throw "Changed native hook or installation: $name"
    }
}
# Compile the real forwarding members as declared, including their namespace aliases.
$members = foreach ($name in 'scratchBossParts','replicaBodyFrames','bossPartsSequence','bossReplicaPartCadence',
    'RefreshReplicaPartContactGates','ScheduleReplicaBodyParts','BroadcastBossParts','HandleBossParts','ReplicaPartsNative',
    'TickReplicaBodyParts','CreateReplicaBodyHitbox','DropReplicaBodyPartsFor','DropReplicaBodyParts','DropAllReplicaBodyParts',
    'BroEnrageActiveField','BroOverheadInstanceField','BroOverheadTimerField','bossActorVisuals','bossActorVisualSent',
    'bossActorVisualBodySpawned','TickBossActorVisuals','HandleBossActorVisual','TickClientBossActorVisuals',
    'DropBossActorVisual','ClearBossActorVisuals') { Find-Member $native $name }
$nl = [Environment]::NewLine
$facade = $nativeTree.GetRoot().Usings.ToString() + $nl + 'namespace EtgMultiplayer {' + $nl +
    $native.Parent.Usings.ToString() + $nl + 'public partial class EtgMultiplayerPlugin {' + $nl + ($members -join $nl) + $nl + '}}'
$proto = Find-Class (Parse-CSharp (Read-Product 'src/Networking/EtgMultiplayerProtocol.cs')) WireProtocol
$constants = 'namespace EtgMultiplayer { public static class WireProtocol {' + $nl +
    ((@('Magic','Revision','CompatibilityRevision') | ForEach-Object { Find-Member $proto $_ }) -join $nl) + $nl + '}}'

$stubs = @'
using System;
using System.Collections.Generic;
using UnityEngine;

namespace HarmonyLib {
    public static class AccessTools {
        public static System.Reflection.FieldInfo Field(Type type, string name) {
            return type.GetField(name, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        }
    }
}
namespace UnityEngine {
    public class Object {
        static int next; readonly int id = ++next;
        public int destroyed, despawned; public string name;
        public int GetInstanceID() { return id; }
        public static void Destroy(Object obj) { if (obj != null) obj.destroyed++; }
    }
    public struct Vector2 {
        public float x,y; public static readonly Vector2 zero;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public float sqrMagnitude { get { return x*x+y*y; } }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
        public static Vector2 Lerp(Vector2 a,Vector2 b,float t) { return new Vector2(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x,v.y); }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x,v.y,0f); }
    }
    public struct Vector3 {
        public float x,y,z; public static readonly Vector3 zero;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public float sqrMagnitude { get { return x*x+y*y+z*z; } }
        public static Vector3 operator +(Vector3 a,Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
        public static Vector3 operator -(Vector3 a,Vector3 b) { return new Vector3(a.x-b.x,a.y-b.y,a.z-b.z); }
    }
    public struct Quaternion {
        public float x,y,z,w; public static readonly Quaternion identity = new Quaternion { w=1f };
        public static Quaternion Euler(float x,float y,float z) { return new Quaternion {z=(float)Math.Sin(z*Math.PI/360),w=(float)Math.Cos(z*Math.PI/360)}; }
    }
    public struct Color32 {
        public byte r,g,b,a;
        public Color32(byte r,byte g,byte b,byte a) { this.r=r;this.g=g;this.b=b;this.a=a; }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public static float Max(float a,float b) { return Math.Max(a,b); }
        public static float Exp(float v) { return (float)Math.Exp(v); }
        public static float LerpAngle(float a,float b,float t) { return a+((b-a+540f)%360f-180f)*t; }
    }
    public class Transform {
        public Transform parent; public Vector3 position,eulerAngles,localScale=new Vector3(1,1,1);
        public Vector3 lossyScale { get { return localScale; } }
        public Quaternion rotation;
    }
    public class GameObject : Object {
        public bool activeInHierarchy=true; public Transform transform=new Transform();
        readonly List<Component> members=new List<Component>();
        public T AddComponent<T>() where T:Component,new() { var c=new T(); c.gameObject=this;members.Add(c);return c; }
        public T GetComponent<T>() where T:class { foreach(var c in members) { T v=c as T;if(v!=null)return v; } return null; }
    }
    public class Component : Object {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T:class { return gameObject.GetComponent<T>(); }
    }
    public class Shader : Object {}
    public class Material : Object {
        public Shader shader; public readonly Dictionary<string,float> values=new Dictionary<string,float>();
        public Material(Shader s) { shader=s; }
        public Material(Material other) { shader=other.shader; }
        public bool HasProperty(string n) { return true; }
        public void SetFloat(string n,float v) { values[n]=v; }
    }
    public class Renderer {
        public bool enabled=true; public Material sharedMaterial=new Material(new Shader());
    }
}
public class Collection { public object[] spriteDefinitions=new object[8]; }
public class tk2dBaseSprite : Component {
    public Collection Collection=new Collection(); public int spriteId;
    public bool FlipX,FlipY,IsPerpendicular,usesOverrideMaterial; public float HeightOffGround;
    public Renderer renderer=new Renderer(); public Color32 color;
    public void AttachRenderer(tk2dBaseSprite other) {}
    public void SetSprite(int id) { spriteId=id; }
    public void UpdateZDepth() {}
}
public class tk2dSprite : tk2dBaseSprite {}
public class BashelliskSegment : Component { public tk2dBaseSprite sprite; }
public class BashelliskHeadController : BashelliskSegment {
    public readonly List<BashelliskSegment> Body=new List<BashelliskSegment>(),segmentPrefabs=new List<BashelliskSegment>();
}
public class HealthHaver { public bool IsDead; }
public class PhantomProperties { public float GradientScale=3,ContrastPower=4; }
public static class ShaderCache { public static readonly Shader phantom=new Shader(); public static Shader Acquire(string s){return phantom;} }
public class AIActor : Component {
    public HealthHaver healthHaver=new HealthHaver(); public bool IsBlackPhantom;
    public Shader OverrideBlackPhantomShader; public PhantomProperties BlackPhantomProperties=new PhantomProperties();
    public tk2dBaseSprite sprite;
    public GameObject PlayEffectOnActor(GameObject prefab,Vector3 at,bool a,bool b) { return SpawnManager.Copy(prefab); }
}
public enum CollisionLayer { EnemyHitBox, PlayerCollider, EnemyCollider }
public class PixelCollider {
    public bool Enabled,IsTrigger,BagleUseFirstFrameOnly,SpecifyBagelFrame;
    public CollisionLayer CollisionLayer; public tk2dBaseSprite Sprite;
    public int ColliderGenerationMode,BagelColliderNumber,ManualOffsetX,ManualOffsetY,ManualWidth,ManualHeight,
        ManualDiameter,ManualLeftX,ManualLeftY,ManualRightX,ManualRightY;
}
public class SpeculativeRigidbody : Component {
    public bool enabled=true,CollideWithTileMap=true,CollideWithOthers=true,CanPush=true,CanBePushed=true,CanCarry=true,CanBeCarried=true,
        UpdateCollidersOnRotation,UpdateCollidersOnScale;
    public List<PixelCollider> PixelColliders; public tk2dBaseSprite TK2DSprite; public HealthHaver healthHaver;
    public AIActor aiActor,gameActor; public Vector2 Velocity; public int updates,ignored,deregistered;
    public void Reinitialize() { updates++; }
    public void AddCollisionLayerIgnoreOverride(int v) { ignored=v; }
}
public class PhysicsEngine {
    public static bool HasInstance=true; public static readonly PhysicsEngine Instance=new PhysicsEngine();
    public void Deregister(SpeculativeRigidbody body) { body.deregistered++; }
}
public class BroController : Component {
    public bool m_isEnraged; public GameObject m_overheadVfxInstance; public float m_overheadVfxTimer;
    public GameObject enrageVfx,overheadVfx; public Transform enrageVfxTransform;
}
public static class BraveTime { public static float DeltaTime=0.02f; }
public class tk2dSpriteAnimationClip { public string name; public float fps=10f,BaseClipLength=1f; }
public class tk2dSpriteAnimator : Component {
    public bool Playing=true,deferNextStartClip; public int CurrentFrame; public float clipTime;
    public tk2dSpriteAnimationClip CurrentClip=new tk2dSpriteAnimationClip {name="rage_face_vfx"};
    public float ClipTimeSeconds { get { return clipTime/CurrentClip.fps; } }
    public tk2dSpriteAnimationClip GetClipByName(string name) { return new tk2dSpriteAnimationClip {name=name}; }
    public void PlayAndDestroyObject(string name,Action done) {}
    public void SetFrame(int frame,bool events) {}
    public void Play(tk2dSpriteAnimationClip clip,float a,float b,bool c) { CurrentClip=clip; }
}
public static class SpawnManager {
    public static GameObject Copy(GameObject src) {
        var o=new GameObject {name=src.name};
        if(src.GetComponent<tk2dBaseSprite>()!=null)o.AddComponent<tk2dSprite>();
        if(src.GetComponent<tk2dSpriteAnimator>()!=null)o.AddComponent<tk2dSpriteAnimator>();
        return o;
    }
    public static GameObject SpawnVFX(GameObject prefab,Vector3 position,Quaternion rotation) { return Copy(prefab); }
    public static void Despawn(GameObject o) { o.despawned++; }
}
'@

$driver = @'
using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin : IEtgDiagnosticsSink {
        private sealed class EnemyState { public AIActor actor; public bool hittable=true; }
        const uint Magic=WireProtocol.Magic; const byte ProtocolRevision=WireProtocol.Revision;
        const int ReplicaPlayerBodyIgnoreMask=37;
        static EtgMultiplayerPlugin Instance;
        bool IsClient,hosting,sessionStarted,allowSend=true; int attempts,gateCalls;
        readonly Dictionary<int,EnemyState> hostBossCandidates=new Dictionary<int,EnemyState>(),enemyStates=new Dictionary<int,EnemyState>();
        readonly HashSet<int> tombstones=new HashSet<int>();
        readonly List<byte[]> published=new List<byte[]>();
        readonly List<string> messages=new List<string>();
        bool HasLiveBosses { get { return hostBossCandidates.Count!=0; } }
        bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        bool BroadcastWorldPacket(byte[] packet) { attempts++; if(allowSend)published.Add(packet); return allowSend; }
        public void LogBoth(string msg) { messages.Add(msg); }
        void SyncReplicaContactGateForBody(SpeculativeRigidbody body) { gateCalls++; body.ignored=-1; }
        static tk2dSprite CreateRocketSprite(tk2dBaseSprite source,string name) {
            var sprite=new GameObject {name=name}.AddComponent<tk2dSprite>();
            sprite.Collection=source.Collection; sprite.spriteId=source.spriteId; sprite.renderer.sharedMaterial=source.renderer.sharedMaterial;
            return sprite;
        }
        static int checks;
        static void Check(bool ok,string why) { if(!ok)throw new Exception("CHECK: "+why); checks++; }
        static AIActor NewActor() {
            var actor=new GameObject().AddComponent<AIActor>();
            actor.transform.position=new Vector3(10,5,0);actor.sprite=actor.gameObject.AddComponent<tk2dSprite>();
            return actor;
        }
        static BashelliskSegment Segment(string name) {
            var seg=new GameObject().AddComponent<BashelliskSegment>();
            seg.name=name;seg.sprite=seg.gameObject.AddComponent<tk2dSprite>(); return seg;
        }
        static AIActor Snake(out BashelliskHeadController head,out BashelliskSegment live) {
            var actor=NewActor(); head=actor.gameObject.AddComponent<BashelliskHeadController>();
            var prefab=Segment("part"); var template=prefab.gameObject.AddComponent<SpeculativeRigidbody>();
            template.UpdateCollidersOnRotation=template.UpdateCollidersOnScale=true;
            template.PixelColliders=new List<PixelCollider> {
                new PixelCollider {CollisionLayer=CollisionLayer.PlayerCollider},
                new PixelCollider {CollisionLayer=CollisionLayer.EnemyHitBox,Enabled=true,IsTrigger=true,
                    ColliderGenerationMode=3,BagleUseFirstFrameOnly=true,SpecifyBagelFrame=true,BagelColliderNumber=4,
                    ManualOffsetX=-5,ManualOffsetY=6,ManualWidth=7,ManualHeight=8,ManualDiameter=9,
                    ManualLeftX=10,ManualLeftY=11,ManualRightX=12,ManualRightY=13,Sprite=prefab.sprite}
            };
            head.segmentPrefabs.Add(prefab);
            live=Segment("part(Clone)"); var sprite=live.sprite;
            sprite.spriteId=3; sprite.HeightOffGround=0.75f;sprite.color=new Color32(10,20,30,40);
            sprite.FlipX=sprite.IsPerpendicular=true;sprite.transform.position=new Vector3(13,7,0);
            sprite.transform.eulerAngles=new Vector3(0,0,45);sprite.transform.localScale=new Vector3(2,0.5f,1);
            head.Body.Add(null); head.Body.Add(head); head.Body.Add(new GameObject().AddComponent<BashelliskSegment>()); head.Body.Add(live);
            return actor;
        }
        static byte[] Frame(byte[] sample,uint seq,int id) {
            var p=(byte[])sample.Clone(); Array.Copy(BitConverter.GetBytes(seq),0,p,8,4);
            Array.Copy(BitConverter.GetBytes((ushort)id),0,p,12,2); return p;
        }
        static byte[] HostCapture() {
            var h=new EtgMultiplayerPlugin(); BashelliskHeadController head; BashelliskSegment live;
            var actor=Snake(out head,out live);var e=new EnemyState {actor=actor};
            h.enemyStates[7]=e; h.hosting=h.sessionStarted=true; h.BroadcastBossParts();
            Check(h.attempts==0 && h.bossPartsSequence==0,"no live boss");
            h.hostBossCandidates[0x1234]=e; h.IsClient=true;h.BroadcastBossParts();
            Check(h.attempts==0 && h.bossPartsSequence==0,"client cannot publish");
            h.IsClient=false;h.hosting=false;h.BroadcastBossParts(); Check(h.attempts==0,"non-host cannot publish");
            h.hosting=true;h.sessionStarted=false;h.BroadcastBossParts();Check(h.attempts==0,"unstarted host cannot publish");
            h.sessionStarted=true;e.actor=null;h.BroadcastBossParts();e.actor=NewActor();h.BroadcastBossParts();
            Check(h.attempts==0 && h.bossPartsSequence==0,"no head or no actor");
            Check(!h.ScheduleReplicaBodyParts(null) && !h.ScheduleReplicaBodyParts(e.actor) && h.ScheduleReplicaBodyParts(actor),"schedule only a Bashellisk head");
            e.actor=actor;h.bossPartsSequence=uint.MaxValue;h.BroadcastBossParts();
            Check(h.published.Count==1 && h.bossPartsSequence==1,"host wrap skips zero");
            byte[] p=h.published[0];
            Check(p.Length==48 && BitConverter.ToUInt32(p,0)==0x4d475445 && p[4]==0xac && p[5]==0 && p[6]==1 &&
                p[7]==255 && BitConverter.ToUInt32(p,8)==1 && BitConverter.ToUInt16(p,12)==0x1234 && p[14]==0 && p[15]==0,"header and entity id");
            Check(p[16]==0 && p[17]==11 && BitConverter.ToUInt16(p,18)==3 && BitConverter.ToSingle(p,20)==3f &&
                BitConverter.ToSingle(p,24)==2f && BitConverter.ToSingle(p,28)==45f && BitConverter.ToSingle(p,32)==2f &&
                BitConverter.ToSingle(p,36)==0.5f && BitConverter.ToSingle(p,40)==0.75f && p[44]==10 && p[45]==20 &&
                p[46]==30 && p[47]==40 && BossPartsWire.Valid(p,255),"complete little-endian segment");
            var scratch=h.scratchBossParts; Check(scratch.Count==1 && scratch[0]==live,"scratch skips null head and sprite-less body");
            live.name="no match";h.BroadcastBossParts();Check(h.attempts==1 && h.bossPartsSequence==2,"unmapped prefab consumes sequence, no send");
            var prefab=head.segmentPrefabs[0];live.sprite.Collection=prefab.sprite.Collection;
            h.BroadcastBossParts();Check(h.attempts==2 && h.bossPartsSequence==3 && h.published[1][16]==0,"collection fallback");
            live.name="part(Clone)";var filler=Segment("other");head.segmentPrefabs.Clear();
            for(int i=0;i<256;i++)head.segmentPrefabs.Add(filler);head.segmentPrefabs.Add(prefab);
            h.BroadcastBossParts();Check(h.attempts==2 && h.bossPartsSequence==4,"prefab index 256 rejected before narrowing");
            head.segmentPrefabs.Clear();head.segmentPrefabs.Add(prefab);head.Body.Clear();
            for(int i=0;i<32;i++)head.Body.Add(live);h.BroadcastBossParts();
            Check(h.attempts==3 && h.published[2].Length==1040 && h.published[2][6]==32 && BossPartsWire.Valid(h.published[2],255),"maximum 32 parts");
            head.Body.Add(live);h.BroadcastBossParts();Check(h.attempts==3 && h.bossPartsSequence==5 && scratch==h.scratchBossParts,"33 parts rejected before sequence");
            head.Body.Clear();h.BroadcastBossParts();Check(h.attempts==4 && h.published[3].Length==16 && h.published[3][6]==0,"empty frame is valid");
            var other=new EtgMultiplayerPlugin();
            Check(other.scratchBossParts!=scratch && other.replicaBodyFrames!=h.replicaBodyFrames && other.bossReplicaPartCadence!=h.bossReplicaPartCadence,"per-plugin frame, scratch and cadence");
            Check(h.bossReplicaPartCadence.AdvanceIfDue(0) && !h.bossReplicaPartCadence.AdvanceIfDue(0.049f) &&
                h.bossReplicaPartCadence.AdvanceIfDue(0.002f) && other.bossReplicaPartCadence.AdvanceIfDue(0),"independent 50 ms cadence");
            h.DropAllReplicaBodyParts();Check(h.bossPartsSequence==0 && h.bossReplicaPartCadence.AdvanceIfDue(0) && !other.bossReplicaPartCadence.AdvanceIfDue(0),"clear resets only owner");
            return p;
        }
        static void Admission(byte[] sample) {
            Time.unscaledTime=0;
            var c=new EtgMultiplayerPlugin(); c.HandleBossParts(Frame(sample,1,0)); Check(c.replicaBodyFrames.Count==0,"host rejects ingress");
            c.IsClient=true; var bad=Frame(sample,1,0);bad[6]=33;c.HandleBossParts(bad);
            bad=Frame(sample,1,0);bad[7]--;c.HandleBossParts(bad);c.HandleBossParts(Frame(sample,0,0));
            Check(c.replicaBodyFrames.Count==0,"bad count revision or zero sequence rejected");
            c.tombstones.Add(0);c.HandleBossParts(Frame(sample,1,0));Check(c.replicaBodyFrames.Count==0,"tombstone before frame allocation");c.tombstones.Clear();
            for(int i=0;i<32;i++)c.HandleBossParts(Frame(sample,1,i));
            c.HandleBossParts(Frame(sample,1,32));
            Check(c.replicaBodyFrames.Count==32 && !c.replicaBodyFrames.ContainsKey(32),"frame cap");
            c.HandleBossParts(Frame(sample,2,31)); Check(c.replicaBodyFrames[31].sequence==2,"existing entry updates at cap");
            Time.unscaledTime=10f;c.TickReplicaBodyParts();Check(c.replicaBodyFrames.Count==32,"pending through exactly 10 seconds");
            Time.unscaledTime=10.25f;c.TickReplicaBodyParts();Check(c.replicaBodyFrames.Count==0,"missing heads expire");
            var first=Frame(sample,uint.MaxValue,7);c.HandleBossParts(first);
            Time.unscaledTime=11f;var fresh=Frame(sample,1,7);c.HandleBossParts(fresh);
            var f=c.replicaBodyFrames[7];Check(f.sequence==1 && f.packet==fresh && f.receivedAt==11f && f.resetPose,"wrapped receive accepted");
            f.resetPose=false; Time.unscaledTime=12f;c.HandleBossParts(Frame(sample,1,7));c.HandleBossParts(first);
            Check(f.packet==fresh && f.receivedAt==11f && !f.resetPose,"stale and duplicate preserve last accepted frame");
            Time.unscaledTime=11.25f;c.HandleBossParts(Frame(sample,2,7));Check(!f.resetPose,"quarter-second boundary not stale");
            Time.unscaledTime=11.51f;c.HandleBossParts(Frame(sample,3,7));Check(f.resetPose,"gap over quarter-second resets pose");
            f.resetPose=false;var empty=Frame(sample,4,7);Array.Resize(ref empty,16);empty[6]=0;c.HandleBossParts(empty);
            Check(f.resetPose && f.sequence==4,"size change resets pose");c.tombstones.Add(7);c.TickReplicaBodyParts();
            Check(!c.replicaBodyFrames.ContainsKey(7),"tombstone removes pending frame");
        }
        static void Replay(byte[] sample) {
            Time.unscaledTime=20;
            var c=new EtgMultiplayerPlugin {IsClient=true}; Instance=c;
            BashelliskHeadController head; BashelliskSegment live; var actor=Snake(out head,out live);
            var enemy=new EnemyState {actor=actor};c.enemyStates[7]=enemy;
            var invalid=Frame(sample,1,7);invalid[16]=2;c.HandleBossParts(invalid);c.TickReplicaBodyParts();
            Check(c.replicaBodyFrames[7].parts.Count==0 && c.gateCalls==0,"unknown client prefab creates nothing");
            var prefab=head.segmentPrefabs[0];var template=prefab.GetComponent<SpeculativeRigidbody>();
            var original=template.PixelColliders[1];var templateMaterial=prefab.sprite.renderer.sharedMaterial;
            c.HandleBossParts(Frame(sample,2,7));c.TickReplicaBodyParts();
            var f=c.replicaBodyFrames[7];var part=f.parts[0];var sprite=part.sprite;var body=part.body;var material=part.ownedMaterial;
            Check(f.actor==actor && sprite.gameObject.name=="EtgmBossPart_7_0" && sprite.spriteId==3 &&
                sprite.FlipX && !sprite.FlipY && sprite.IsPerpendicular && sprite.renderer.enabled,"bind and sprite flags");
            Check(sprite.transform.position.x==13 && sprite.transform.position.y==7 && part.angle==45 &&
                sprite.transform.localScale.x==2 && sprite.HeightOffGround==0.75f && sprite.color.a==40,"head-relative pose");
            Check(body.PixelColliders.Count==1 && body.PixelColliders[0]!=original && body.PixelColliders[0].CollisionLayer==CollisionLayer.EnemyHitBox &&
                body.PixelColliders[0].Sprite==sprite && original.Sprite==prefab.sprite,"only own enemy-hitbox clone");
            var pc=body.PixelColliders[0];Check(pc.Enabled && pc.IsTrigger && pc.ColliderGenerationMode==3 && pc.BagleUseFirstFrameOnly &&
                pc.SpecifyBagelFrame && pc.BagelColliderNumber==4 && pc.ManualOffsetX==-5 && pc.ManualOffsetY==6 && pc.ManualWidth==7 &&
                pc.ManualHeight==8 && pc.ManualDiameter==9 && pc.ManualLeftX==10 && pc.ManualLeftY==11 && pc.ManualRightX==12 && pc.ManualRightY==13,"collider geometry copied");
            Check(body.TK2DSprite==sprite && body.healthHaver==actor.healthHaver && body.gameActor==actor && body.aiActor==actor &&
                !body.CollideWithTileMap && body.CollideWithOthers && !body.CanPush && !body.CanBePushed && !body.CanCarry && !body.CanBeCarried &&
                body.UpdateCollidersOnRotation && body.UpdateCollidersOnScale && body.updates==1 && c.gateCalls==1 && body.ignored==-1,"native binding and first physics update");
            c.RefreshReplicaPartContactGates(); Check(c.gateCalls==2,"refresh existing part body");
            Time.unscaledTime+=0.02f;c.TickReplicaBodyParts(); Check(body.updates==1 && part.sprite==sprite,"unchanged pose does not rebuild hitbox");
            actor.IsBlackPhantom=true;enemy.hittable=false;c.TickReplicaBodyParts();
            Check(!body.CollideWithOthers && body.updates==2 && material!=templateMaterial && material.shader==ShaderCache.phantom &&
                material.values["_ApplyFade"]==0 && material.values["_PhantomGradientScale"]==3 && material.values["_PhantomContrastPower"]==4,
                "live hittable and private jam shader");
            actor.IsBlackPhantom=false;enemy.hittable=true;actor.healthHaver.IsDead=true;c.TickReplicaBodyParts();
            Check(!body.CollideWithOthers && material.shader==templateMaterial.shader,"dead head ignores hits and normal shader restored");
            actor.healthHaver.IsDead=false;actor.gameObject.activeInHierarchy=false;c.TickReplicaBodyParts();
            Check(!sprite.renderer.enabled && !body.CollideWithOthers,"inactive head suppresses part collisions");
            actor.gameObject.activeInHierarchy=true;
            var moving=Frame(sample,3,7);Array.Copy(BitConverter.GetBytes(4f),0,moving,20,4);
            Time.unscaledTime+=0.05f;c.HandleBossParts(moving);c.TickReplicaBodyParts();
            Check(sprite.transform.position.x>13 && sprite.transform.position.x<14,"nearby frame blends relative offset");
            actor.transform.position=new Vector3(30,5,0);c.TickReplicaBodyParts();Check(sprite.transform.position.x==34,"teleport snaps relative pose");
            c.DropReplicaBodyPartsFor(null);c.DropReplicaBodyPartsFor(NewActor());Check(f.parts[0].sprite==sprite,"unrelated retirement leaves parts");
            BashelliskHeadController otherHead;BashelliskSegment otherLive;enemy.actor=Snake(out otherHead,out otherLive);
            c.TickReplicaBodyParts();c.TickReplicaBodyParts();c.DropReplicaBodyParts(7);
            Check(!c.replicaBodyFrames.ContainsKey(7) && sprite.gameObject.destroyed==1 && material.destroyed==1 && body.deregistered==1 &&
                !body.enabled && !body.CollideWithOthers && part.sprite==null && part.body==null && part.ownedMaterial==null && part.phantomRestore==null &&
                !part.posePrimed && !part.collisionPrimed,"replaced actor releases owned objects once");
            var otherTemplate=otherHead.segmentPrefabs[0].GetComponent<SpeculativeRigidbody>();otherTemplate.PixelColliders.RemoveAt(1);
            c.HandleBossParts(Frame(sample,4,7));c.TickReplicaBodyParts();var wrong=c.replicaBodyFrames[7].parts[0];
            Check(wrong.sprite!=null && wrong.body==null,"wrong layer has no replica rigidbody");
            var second=wrong.sprite.gameObject;c.DropReplicaBodyPartsFor(actor);Check(second.destroyed==0,"old actor cannot retire replacement");
            c.DropReplicaBodyPartsFor(enemy.actor);c.DropReplicaBodyPartsFor(enemy.actor);
            Check(second.destroyed==1 && !c.replicaBodyFrames.ContainsKey(7),"explicit actor retirement is idempotent");
            Instance=null;var bare=new GameObject().AddComponent<tk2dSprite>();
            Check(CreateReplicaBodyHitbox(new GameObject(),bare,actor)==null,"missing source has no body");
            var fallback=CreateReplicaBodyHitbox(prefab.gameObject,bare,actor);
            Check(fallback.ignored==ReplicaPlayerBodyIgnoreMask && !fallback.CollideWithOthers,"no singleton uses original ignore mask");
            c.enemyStates[7].actor=actor; Instance=c;c.HandleBossParts(Frame(sample,5,7));c.TickReplicaBodyParts();
            var terminal=c.replicaBodyFrames[7].parts[0];var deadGO=terminal.sprite.gameObject;var deadBody=terminal.body;
            c.tombstones.Add(7);c.TickReplicaBodyParts();c.HandleBossParts(Frame(sample,6,7));c.DropAllReplicaBodyParts();
            Check(c.replicaBodyFrames.Count==0 && deadGO.destroyed==1 && deadBody.deregistered==1,"tombstone wins over late frame and repeated clear");
        }
        static AIActor Twin(out BroController bro) {
            var actor=NewActor();bro=actor.gameObject.AddComponent<BroController>();bro.m_isEnraged=true;
            bro.enrageVfx=new GameObject {name="body"};bro.enrageVfx.AddComponent<tk2dSprite>();bro.enrageVfxTransform=actor.transform;
            bro.overheadVfx=new GameObject {name="face"};bro.overheadVfx.AddComponent<tk2dSpriteAnimator>();
            bro.m_overheadVfxInstance=SpawnManager.Copy(bro.overheadVfx);bro.m_overheadVfxTimer=0.25f;
            bro.m_overheadVfxInstance.GetComponent<tk2dSpriteAnimator>().clipTime=2f;return actor;
        }
        static byte[] BroReplay() {
            Check(BroEnrageActiveField!=null && BroEnrageActiveField.Name=="m_isEnraged" &&
                BroOverheadInstanceField!=null && BroOverheadInstanceField.Name=="m_overheadVfxInstance" &&
                BroOverheadTimerField!=null && BroOverheadTimerField.Name=="m_overheadVfxTimer","Bro reflection handles");
            Time.unscaledTime=30f;var host=new EtgMultiplayerPlugin();BroController bro;var actor=Twin(out bro);
            var entry=new EnemyState {actor=actor};host.enemyStates[0]=entry;host.TickBossActorVisuals(0);
            Check(host.attempts==0 && host.bossActorVisuals.Count==0,"no live boss means no Bro capture");
            host.hostBossCandidates[0]=entry;host.TickBossActorVisuals(0);byte[] p=host.published[0];
            Check(host.bossActorVisualSent==1 && p.Length==24 && p[4]==0xd0 && BossActorVisualWire.Valid(p,255) &&
                BossActorVisualWire.ReadId(p)==0 && BossActorVisualWire.ReadSequence(p)==1 && BossActorVisualWire.IsActive(p) &&
                BossActorVisualWire.ReadFacePhase(p)==BossActorVisualWire.FaceHold && BossActorVisualWire.ReadFaceElapsed(p)==0.25f &&
                BossActorVisualWire.ReadFaceClipTime(p)==0.2f,"Bro active wire and send counter");
            host.TickBossActorVisuals(0);Check(host.attempts==1,"unchanged Bro before cadence");
            host.allowSend=false;Time.unscaledTime=31;host.TickBossActorVisuals(0);
            Check(host.attempts==2 && host.bossActorVisualSent==1,"unsent Bro not counted");
            host.bossActorVisuals[0].sequence=uint.MaxValue;bro.m_isEnraged=false;host.allowSend=true;host.TickBossActorVisuals(0);
            Check(host.bossActorVisualSent==2 && BossActorVisualWire.ReadSequence(host.published[1])==1 &&
                !BossActorVisualWire.IsActive(host.published[1]),"Bro wrap skips zero on deactivate");
            var c=new EtgMultiplayerPlugin();c.HandleBossActorVisual(p);Check(c.bossActorVisuals.Count==0,"non-client ignores Bro ingress");
            c.IsClient=true;c.tombstones.Add(0);c.HandleBossActorVisual(p);Check(c.bossActorVisualReceived==0 && c.bossActorVisuals.Count==0,"tombstone before Bro allocation");
            c.tombstones.Clear();var bad=(byte[])p.Clone();bad[7]--;c.HandleBossActorVisual(bad);
            Check(c.bossActorVisualReceived==0 && c.bossActorVisuals.Count==0,"invalid Bro wire ignored");
            c.HandleBossActorVisual(p);var state=c.bossActorVisuals[0];c.HandleBossActorVisual(p);c.TickBossActorVisuals(0);
            Check(c.bossActorVisualReceived==1 && state.body==null && state.overhead==null && c.bossActorVisuals.ContainsKey(0),"duplicate Bro ignored and unbound active state waits");
            BroController clientBro;c.enemyStates[0]=new EnemyState {actor=Twin(out clientBro)};c.TickBossActorVisuals(0);c.TickBossActorVisuals(0);
            var body=state.body;var face=state.overhead;
            Check(body!=null && face!=null && state.actorBound && c.bossActorVisualBodySpawned==1 && c.bossActorVisualOverheadSpawned==1,"Bro spawns each effect once");
            c.DropBossActorVisual(0);c.DropBossActorVisual(0);c.ClearBossActorVisuals();
            Check(body.despawned==1 && face.destroyed==1 && c.bossActorVisualDropped==1 && c.bossActorVisuals.Count==0 &&
                host.bossActorVisuals.Count==1 && host.bossActorVisualDropped==0,"Bro idempotent retirement and independent stats");
            host.ClearBossActorVisuals(); Check(host.bossActorVisualSent==2 && host.bossActorVisuals.Count==0,"clear preserves cumulative counts");
            return p;
        }
        public static string RunW1906() {
            checks=0;Check(WireProtocol.Revision==255 && WireProtocol.CompatibilityRevision==412,"wire revision and compatibility");
            byte[] sample=HostCapture();Admission(sample);Replay(sample);byte[] bro=BroReplay();
            return checks+"|"+Convert.ToBase64String(sample)+"|"+Convert.ToBase64String(bro);
        }
    }
}
'@

$shared = [string[]]@($constants, (Read-Product 'src/Networking/EtgMultiplayerBossPartsWire.cs'),
    (Read-Product 'src/Networking/EtgMultiplayerBossActorVisualWire.cs'), (Read-Product 'src/Presentation/EtgMultiplayerBossActorVisuals.cs'),
    (Read-Product 'src/Gameplay/ItemsAndOther/Runtime/EtgMultiplayerReplaySpriteMesh.cs'), (Read-Product 'src/Runtime/EtgPluginContext.cs'),
    $stubs, $driver)
$old = Run-Projection ($shared + @($before))
$new = Run-Projection ($shared + @($parts,$facade))
if ($new -cne $old) { throw 'Baseline and extracted owner differ in check count or transmitted example.' }

# Each negative control must compile and fail the intended behavioral check.
$controls = @(
    @('domain','if (++bossPartsSequence == 0) bossPartsSequence++;','bossPartsSequence++;','host wrap skips zero'),
    @('domain','if (replicaBodyFrames.Count >= 32) return;','if (replicaBodyFrames.Count > 32) return;','frame cap'),
    @('domain','(sequence - frame.sequence)) <= 0','(sequence - frame.sequence)) < 0','stale and duplicate preserve last accepted frame'),
    @('native','original.CollisionLayer != CollisionLayer.EnemyHitBox','original.CollisionLayer == CollisionLayer.EnemyHitBox','only own enemy-hitbox clone'),
    @('domain','foreach (ReplicaBodyPart old in frame.parts) DestroyBodySprite(old);','frame.parts.Clear();','replaced actor releases owned objects once'),
    @('native','IsClient || !hosting || !sessionStarted || !HasLiveBosses','IsClient || !sessionStarted || !HasLiveBosses','non-host cannot publish')
)
foreach ($m in $controls) {
    $d=$parts; $n=$facade
    if ($m[0] -ceq 'native') { $n=$facade.Replace($m[1],$m[2]) } else { $d=$parts.Replace($m[1],$m[2]) }
    if ($d -ceq $parts -and $n -ceq $facade) { throw "Absent control: $($m[1])" }
    try { $null = Run-Projection ($shared + @($d,$n)); throw 'Control survived' }
    catch { if ($_.Exception.GetBaseException().Message -cne ('CHECK: ' + $m[3])) { throw } }
}
$count=($new -split '\|')[0]
Write-Output "W19-06 PASS: C#5 in-memory baseline $count/$count, current $count/$count; $($controls.Count)/$($controls.Count) mutation controls; unchanged Beholster hook/installation source; 0xAC 16+32n B, 0xD0 24 B; wire 255 / compat 412."
