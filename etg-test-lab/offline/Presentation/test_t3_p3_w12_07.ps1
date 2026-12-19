#Requires -Version 7
# No game or build: compile the pre-extraction and current production slices side by side in memory.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Src([string]$path) { [IO.File]::ReadAllText((Join-Path $root ('src/' + $path))) }
function Types([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    if (@($tree.GetDiagnostics()).Count) { throw ($tree.GetDiagnostics() -join '; ') }
    $tree.GetRoot().Members[0].Members
}
function Slice([string]$source,[string]$type,[string[]]$names) {
    $types = @(Types $source | Where-Object { $_.Identifier.ValueText -ceq $type })
    if ($types.Count -ne 1) { throw "Expected exactly one $type" }
    $taken = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($node in $types[0].Members) {
        $keys = if ($node.Kind() -eq 'FieldDeclaration') { @($node.Declaration.Variables.Identifier.ValueText) } else { @($node.Identifier.ValueText) }
        if (!@($keys | Where-Object { $_ -cin $names }).Count) { continue }
        foreach ($key in $keys) {
            if ($key -cnotin $names -or !$taken.Add($key)) { throw "$type unexpected or duplicate: $key" }
        }
        $node.ToString()
    }
    foreach ($key in $names) { if (!$taken.Contains($key)) { throw "$type is missing $key" } }
}

$path = 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerGullOutro.cs'
$before = git --no-optional-locks -C $root show "53747c4af228bde4b0094274b124a6658ddeb8fd:src/$path"
if ($LASTEXITCODE) { throw 'Missing pre-extraction W12 source' }
$before = $before -join [Environment]::NewLine
$current = Read-Src $path
$types = @(Types $current)
if ($types.Count -ne 1 -or $types[0].Identifier.Text -cne 'GullOutroPlayback' -or $types[0].Modifiers.ToString() -cne 'internal static') { throw 'GullOutro must contain only the standalone playback class' }
$bridge = Slice (Read-Src 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMeduziCorpse.cs') EtgMultiplayerPlugin @(
    'GullOutroTailState','gullOutroTailState','gullOutroSources','gullOutroReplicas','gullOutroFinished','VisualWireScratch',
    'gullOutroSequence','gullOutroErrors','gullOutroFrames','GullOutroCrowSnapshot','GullOutroPort','GullSpriteTemplate',
    'RegisterGullOutroSource','RegisterGullOutroReplica','TickGullOutro','HandleGullOutro','ClearGullOutro','SnapshotGullOutroCrowForActor')
$charge = Slice (Read-Src 'Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterCharge.cs') EtgMultiplayerPlugin @('ChargeTemplate','AddChargeCollection','ChargeCreatesCollider','DestroyChargeSprite')
$shared = Slice (Read-Src 'Networking/EtgMultiplayerBossChildrenWire.cs') BossChildrenWire @('Key','IsNewer')
$const = Slice (Read-Src 'Networking/EtgMultiplayerProtocol.cs') WireProtocol @('Revision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload')
$wire = Read-Src 'Networking/EtgMultiplayerGullOutroWire.cs'
$life = Read-Src 'Gameplay/Combat/EtgMultiplayerBossPresentationLifetime.cs'
$mesh = Read-Src 'Gameplay/ItemsAndOther/Runtime/EtgMultiplayerReplaySpriteMesh.cs'

$native = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine {
public struct Vector3 {
    public float x,y,z;
    public Vector3(float x,float y,float z) { this.x=x;this.y=y;this.z=z; }
    public static Vector3 one { get { return new Vector3(1,1,1); } }
    public static Vector3 zero { get { return new Vector3(); } }
}
public struct Quaternion { public float x,y,z,w; public static Quaternion Euler(float x,float y,float z){return new Quaternion{x=x,y=y,z=z,w=1};} }
public struct Color32 { public byte r,g,b,a; public Color32(byte r,byte g,byte b,byte a){this.r=r;this.g=g;this.b=b;this.a=a;} }
public static class Time { public static float unscaledTime; }
public static class Mathf { public static float Abs(float f){return Math.Abs(f);} }
public class Object {
    public static int destroys;
    public static void Destroy(GameObject g){ if(g.destroyed)throw new Exception("double destruction");g.destroyed=true;destroys++; }
}
public class Component : Object {
    public GameObject gameObject;
    public Transform transform {get{return gameObject.transform;}}
    public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
}
public class Transform {
    readonly List<Transform> children = new List<Transform>(); public Transform parent;
    public GameObject gameObject; public Vector3 position,eulerAngles,localScale=Vector3.one; public Quaternion rotation;
    public Vector3 lossyScale { get {return localScale;} }
    public Transform(GameObject go){gameObject=go;} public int childCount { get { return children.Count; } }
    public Transform GetChild(int i){return children[i];} public void Add(GameObject child){children.Add(child.transform);child.transform.parent=this;}
}
public class Renderer {public bool enabled=true; public object sharedMaterial;}
public class GameObject : Object {
    readonly Dictionary<Type,Component> components=new Dictionary<Type,Component>();
    public string name; public bool activeInHierarchy=true,destroyed; public int layer; public Transform transform;
    public GameObject(string n){name=n;transform=new Transform(this);}
    public T GetComponent<T>() where T:class {Component c;return components.TryGetValue(typeof(T),out c)?c as T:null;}
    public T AddComponent<T>() where T:Component,new(){var c=new T();c.gameObject=this;components.Add(typeof(T),c);return c;}
}
}
public static class BraveTime {public static float ScaledTimeSinceStartup;}
public class tk2dSpriteCollectionData {public string name; public tk2dSpriteDefinition[] spriteDefinitions;}
public class tk2dSpriteDefinition {
    public enum PhysicsEngine { None,Physics2D } public enum ColliderType { None,Box }
    public PhysicsEngine physicsEngine;public ColliderType colliderType;
}
public class tk2dBaseSprite : Component {
    public Renderer renderer=new Renderer();public tk2dSpriteCollectionData Collection;public int spriteId,SortingOrder;
    public Vector3 scale=Vector3.one;public Color32 color;public float HeightOffGround;
    public bool FlipX,FlipY,IsPerpendicular,usesOverrideMaterial,ignoresTiltworldDepth;
    public void SetSprite(tk2dSpriteCollectionData c,int i){Collection=c;spriteId=i;}
    public void ForceUpdateMaterial(){} public void UpdateZDepthAttached(float z,float y,bool perpendicular){}
}
public class tk2dSprite : tk2dBaseSprite {}
public class tk2dSpriteAnimator : Component {public tk2dSpriteAnimation Library;}
public class tk2dSpriteAnimation {public tk2dSpriteAnimationClip[] clips;}
public class tk2dSpriteAnimationClip {public tk2dSpriteAnimationFrame[] frames;}
public class tk2dSpriteAnimationFrame {public tk2dSpriteCollectionData spriteCollection;}
public class GatlingGullCrowController : Component {public tk2dSprite sprite;}
public class GatlingGullOutroDoer : Component {
    public GameObject CrowVFX;public tk2dSprite sprite;public bool enabled=true;
    private List<GatlingGullCrowController> m_extantCrows;
    public void NativeBirds(List<GatlingGullCrowController> birds){m_extantCrows=birds;}
}
public static class BossKillCam {public static GatlingGullOutroDoer hackGatlingGullOutroDoer;}
public class AIActor {public int id;}
public class VFXPool {}
public static class AkSoundEngine {
    public static int posts;
    public static void PostEvent(string sound,GameObject target){if(sound!="Play_ANM_Gull_Outro_01"||target==null)throw new Exception("audio");posts++;}
}
public sealed class W12GullResult {
    public int checks;public long sampleBytes,drawBytes,snapshotBytes;
    public List<byte[]> first = new List<byte[]>();
}
'@

$hostFixture = @'
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    const byte ProtocolRevision=WireProtocol.Revision;
    bool IsClient, sessionStarted=true, hosting, retain=true;
    Dictionary<int,GameObject> corpseObjectByEntity=new Dictionary<int,GameObject>();
    List<byte[]> packets=new List<byte[]>(); int sends,logs;
    bool BroadcastWorldPacket(byte[] packet){if(retain)packets.Add(packet);sends++;return true;}
    void LogBoth(string text){logs++;}
    int SnapshotBossIntroIdForActor(AIActor actor){return actor==null?-1:actor.id;}
    /* CHARGE */
    /* BRIDGE */

    static void Check(W12GullResult result,bool ok,string label){if(!ok)throw new Exception(label);result.checks++;}
    static void Now(float t,float game){Time.unscaledTime=t;BraveTime.ScaledTimeSinceStartup=game;}
    static tk2dSprite MakeSprite(GameObject go,tk2dSpriteCollectionData c,int id) {
        tk2dSprite s=go.AddComponent<tk2dSprite>();s.Collection=c;s.spriteId=id%4;s.color=new Color32(11,22,33,244);
        s.HeightOffGround=id*0.25f;s.FlipX=(id&1)!=0;s.IsPerpendicular=(id&2)!=0;
        s.transform.position=new Vector3(id,id+0.5f,-id);s.transform.eulerAngles=new Vector3(0,0,id*2);
        s.transform.localScale=new Vector3(2,3,1);s.scale=new Vector3(0.5f,1,1);return s;
    }
    static GameObject MakeCorpse(tk2dSpriteCollectionData c) {
        GameObject go=new GameObject("Gull");var outro=go.AddComponent<GatlingGullOutroDoer>();outro.sprite=MakeSprite(go,c,0);
        GameObject shade=new GameObject("native sHaDoW");MakeSprite(shade,c,1);go.transform.Add(shade);
        outro.CrowVFX=new GameObject("Crow prefab");MakeSprite(outro.CrowVFX,c,2);outro.CrowVFX.layer=7;
        return go;
    }
    static byte[][] Empty(ushort enemy,uint sequence) {
        return GullOutroWire.Encode(new GullOutroWire.Frame{Enemy=enemy,Sequence=sequence,Parts=new GullOutroWire.Part[0]},ProtocolRevision);
    }
    public static W12GullResult Exercise() {
        var r=new W12GullResult();UnityEngine.Object.destroys=0;AkSoundEngine.posts=0;
        var collection=new tk2dSpriteCollectionData{name="gull",spriteDefinitions=new tk2dSpriteDefinition[4]};
        for(int k=0;k<4;k++)collection.spriteDefinitions[k]=new tk2dSpriteDefinition();
        var h=new EtgMultiplayerPlugin{hosting=true};var c=new EtgMultiplayerPlugin{IsClient=true};
        var root=typeof(EtgMultiplayerPlugin).GetField("gullOutroTailState",BindingFlags.Instance|BindingFlags.NonPublic);
        Check(r,root!=null&&root.IsInitOnly&&root.FieldType.IsNestedPrivate&&root.FieldType.Name=="GullOutroTailState"&&root.FieldType.DeclaringType==typeof(EtgMultiplayerPlugin),"cache census root");
        foreach(string field in new[]{"gullOutroWaiting","gullOutroPending","gullPartBuffer","gullSampleParts","gullBirdKeys","gullUsedBirds","gullOutroIds","gullOutroAt"}) {
            var member=root.FieldType.GetField(field,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly);
            Check(r,member!=null&&(field=="gullOutroAt"||!ReferenceEquals(member.GetValue(root.GetValue(h)),member.GetValue(root.GetValue(c)))),"dedicated tail: "+field);
        }
        Check(r,typeof(VisualWireScratch<>).DeclaringType==typeof(EtgMultiplayerPlugin)&&
            ReferenceEquals(h.gullOutroTailState.gullPartBuffer.Get(102),h.gullOutroTailState.gullPartBuffer.Get(102))&&
            !ReferenceEquals(h.gullOutroTailState.gullPartBuffer.Get(102),c.gullOutroTailState.gullPartBuffer.Get(102)),"shared scratch type, no cross-plugin storage");
        GameObject hostCorpse=MakeCorpse(collection);var native=hostCorpse.GetComponent<GatlingGullOutroDoer>();const int id=42;
        Now(0,0);h.corpseObjectByEntity.Add(id,hostCorpse);
        Check(r,!h.RegisterGullOutroSource(43,new GameObject("ordinary"))&&h.RegisterGullOutroSource(id,hostCorpse),"classify native corpse only");
        h.TickGullOutro();Check(r,h.sends==0&&h.gullOutroTailState.gullOutroWaiting.Count==1,"wait for native crows");
        var birds=new List<GatlingGullCrowController>();
        for(int i=0;i<100;i++) {
            var go=new GameObject("host bird");var crow=go.AddComponent<GatlingGullCrowController>();crow.sprite=MakeSprite(go,collection,i+2);
            if(i==99)crow.sprite.renderer.enabled=false;birds.Add(crow);
        }
        native.NativeBirds(birds);Now(.049f,0);h.TickGullOutro();Check(r,h.sends==0,"sample before due");
        h.gullOutroSequence=uint.MaxValue;Now(.05f,0);h.TickGullOutro();r.first.AddRange(h.packets);
        Check(r,h.sends==5&&h.gullOutroSources.Count==1&&h.gullOutroTailState.gullOutroWaiting.Count==0&&h.gullOutroSequence==1,"body + shadow + 100; sequence skips zero");
        for(int i=0;i<r.first.Count;i++) {
            var p=r.first[i];int count=i==4?10:23;
            Check(r,p[4]==0xB7&&p[5]==102&&p[6]==count&&p[7]==255&&p[14]==i&&p[15]==5&&p.Length==16+48*count&&GullOutroWire.Valid(p,255),"wire chunk");
            for(int j=0;j<count;j++){int part=p[16+48*j];Check(r,part==i*23+j&&Math.Abs(BitConverter.ToSingle(p,16+48*j+8)-part)<0.00001f,"part identity/position");}
        }
        var bad=(byte[])r.first[0].Clone();bad[7]--;c.HandleGullOutro(bad);Check(r,c.gullOutroTailState.gullOutroPending.Count==0,"wrong revision");
        for(int i=4;i>=1;i--){c.HandleGullOutro(r.first[i]);c.HandleGullOutro(r.first[i]);}
        Check(r,c.gullOutroTailState.gullOutroPending[id].frame==null,"no part visibility before atomic assembly");
        c.HandleGullOutro(r.first[0]);c.TickGullOutro();
        Check(r,c.gullOutroReplicas.Count==0&&c.gullOutroTailState.gullOutroPending[id].frame.Parts.Length==102&&AkSoundEngine.posts==0,"complete frame before replica");
        GameObject clientCorpse=MakeCorpse(collection);var clientDoer=clientCorpse.GetComponent<GatlingGullOutroDoer>();BossKillCam.hackGatlingGullOutroDoer=clientDoer;
        c.RegisterGullOutroReplica(-1,clientCorpse);c.RegisterGullOutroReplica(65536,clientCorpse);
        Check(r,c.gullOutroReplicas.Count==0&&clientDoer.enabled,"invalid replica ids rejected");
        Now(.1f,.1f);c.RegisterGullOutroReplica(id,clientCorpse);c.RegisterGullOutroReplica(id,clientCorpse);
        Check(r,!clientDoer.enabled&&BossKillCam.hackGatlingGullOutroDoer==null&&c.gullOutroReplicas[id].birds.Count==0,"registration alone does not trigger or draw");
        c.TickGullOutro();var replica=c.gullOutroReplicas[id];var snap=c.SnapshotGullOutroCrowForActor(null);
        Check(r,snap.found&&snap.id==id&&snap.crows==100&&snap.visible==99&&snap.firstSprite==2&&snap.sequence==1&&AkSoundEngine.posts==1,"fallback read-only crow snapshot");
        for(byte key=2;key<=101;key++){
            var s=replica.birds[key];Check(r,s.transform.position.x==key&&s.spriteId==key%4&&s.FlipX==((key&1)!=0)&&s.IsPerpendicular==((key&2)!=0)&&s.renderer.enabled==(key!=101)&&s.gameObject.layer==7,"replayed bird pose");
        }
        var firstBird=replica.birds[2];c.TickGullOutro();Check(r,c.gullOutroFrames==1&&ReferenceEquals(firstBird,replica.birds[2])&&AkSoundEngine.posts==1,"duplicate frame not redrawn");
        // Isolate draw work from packet construction/assembly by reusing one accepted immutable parts array.
        var frame=c.gullOutroTailState.gullOutroPending[id].frame;
        for(int i=0;i<64;i++){frame.Sequence++;c.TickGullOutro();c.SnapshotGullOutroCrowForActor(null);}
        long at=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<256;i++){frame.Sequence++;c.TickGullOutro();}
        r.drawBytes=GC.GetAllocatedBytesForCurrentThread()-at;
        int seen=0;at=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<4096;i++)seen+=c.SnapshotGullOutroCrowForActor(null).crows;
        r.snapshotBytes=GC.GetAllocatedBytesForCurrentThread()-at;
        Check(r,r.drawBytes==0&&r.snapshotBytes==0&&seen==409600&&ReferenceEquals(firstBird,replica.birds[2])&&AkSoundEngine.posts==1,"warm draw/snapshot and stable views");

        // Real sampling + real encoding + a counting outbound sink, not a claim of zero wire allocation.
        h.retain=false;for(int i=0;i<64;i++){Now(1+i*.1f,1);h.TickGullOutro();}
        int sent=h.sends;at=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<128;i++){Now(12+i*.1f,1);h.TickGullOutro();}
        r.sampleBytes=GC.GetAllocatedBytesForCurrentThread()-at;
        Check(r,h.sends-sent==128*5&&r.sampleBytes>0,"full host samples include owned output");
        h.retain=true;h.packets.Clear();Now(25,46);h.TickGullOutro();
        Check(r,h.packets.Count==1&&h.packets[0][5]==0,"final empty frame");
        var terminal=h.packets[0];Now(.2f,.2f);c.HandleGullOutro(terminal);c.TickGullOutro();
        Check(r,c.gullOutroFinished.Contains(id)&&c.gullOutroReplicas.Count==0&&c.gullOutroTailState.gullOutroPending.Count==0&&UnityEngine.Object.destroys==100,"retirement frees each bird once");
        c.HandleGullOutro(terminal);c.HandleGullOutro(r.first[0]);c.RegisterGullOutroReplica(id,clientCorpse);c.TickGullOutro();
        Check(r,c.gullOutroFinished.Count==1&&c.gullOutroReplicas.Count==0&&c.gullOutroTailState.gullOutroPending.Count==0&&UnityEngine.Object.destroys==100&&AkSoundEngine.posts==1,"retired id cannot replay");
        Now(26.99f,46);h.TickGullOutro();Check(r,h.gullOutroSources.ContainsKey(id),"terminal repeats before deadline");
        Now(27.1f,46);h.TickGullOutro();Check(r,h.gullOutroFinished.Contains(id)&&h.gullOutroSources.Count==0,"source retires after terminal repeat");
        Check(r,h.RegisterGullOutroSource(id,hostCorpse)&&h.gullOutroTailState.gullOutroWaiting.Count==0,"retired native corpse classified but not rearmed");
        c.ClearGullOutro();c.ClearGullOutro();Check(r,c.gullOutroFinished.Count==0&&UnityEngine.Object.destroys==100,"idempotent reset");

        var orphan=new EtgMultiplayerPlugin{IsClient=true};Now(0,0);
        orphan.HandleGullOutro(r.first[4]);for(ushort i=1;i<=7;i++)orphan.HandleGullOutro(Empty(i,2)[0]);
        orphan.HandleGullOutro(Empty(8,2)[0]);Check(r,orphan.gullOutroTailState.gullOutroPending.Count==8&&!orphan.gullOutroTailState.gullOutroPending.ContainsKey(8),"pending cap covers partial and complete frames");
        Now(10,0);orphan.TickGullOutro();Check(r,orphan.gullOutroTailState.gullOutroPending.Count==8,"exactly 10s kept");
        Now(10.001f,0);orphan.TickGullOutro();Check(r,orphan.gullOutroTailState.gullOutroPending.Count==0&&orphan.gullOutroFinished.Count==0,"over 10s expired without tombstone");
        orphan.RegisterGullOutroReplica(id,MakeCorpse(collection));orphan.TickGullOutro();
        Check(r,orphan.gullOutroReplicas[id].birds.Count==0&&AkSoundEngine.posts==1,"late registration cannot consume expired frame");
        Now(55.001f,0);orphan.TickGullOutro();Check(r,orphan.gullOutroFinished.Contains(id),"no-frame replica times out");

        // A non-native count and a bad resource fail closed without partial crow playback.
        var wrong=new EtgMultiplayerPlugin{hosting=true};birds.RemoveAt(99);wrong.corpseObjectByEntity[id]=hostCorpse;
        Now(0,0);wrong.RegisterGullOutroSource(id,hostCorpse);wrong.TickGullOutro();
        Check(r,wrong.gullOutroErrors==1&&wrong.gullOutroFinished.Contains(id)&&wrong.packets.Count==0,"99 is not a 100-crow native sample");
        var reject=new EtgMultiplayerPlugin{IsClient=true};GameObject blocked=MakeCorpse(collection);reject.RegisterGullOutroReplica(id,blocked);
        collection.spriteDefinitions[3].physicsEngine=tk2dSpriteDefinition.PhysicsEngine.Physics2D;collection.spriteDefinitions[3].colliderType=tk2dSpriteDefinition.ColliderType.Box;
        foreach(var packet in r.first)reject.HandleGullOutro(packet);reject.TickGullOutro();
        Check(r,reject.gullOutroErrors==1&&reject.gullOutroFinished.Contains(id)&&UnityEngine.Object.destroys==100&&AkSoundEngine.posts==1,"whole frame rejects collider before creating any birds");
        return r;
    }
}
}
'@

$hostFixture = $hostFixture.Replace('/* CHARGE */', ($charge -join [Environment]::NewLine))
function Variant($ns,$gull,$adapters) {
    # Preserve each file's own using/alias context. Only the enclosing test namespace differs.
    $shell = $hostFixture.Replace('/* BRIDGE */', ($adapters -join [Environment]::NewLine))
    $constants = 'namespace EtgMultiplayer { public static class WireProtocol {' + ($const -join [Environment]::NewLine) + '} public static class BossChildrenWire {' + ($shared -join [Environment]::NewLine) + '} }'
    foreach ($unit in @($constants,$wire,$life,$mesh,$gull,$shell)) { "namespace $ns {"; $unit; '}' }
}
$code = $native + [Environment]::NewLine + ((Variant BeforeW1207 $before @()) -join [Environment]::NewLine) +
    [Environment]::NewLine + ((Variant CurrentW1207 $current $bridge) -join [Environment]::NewLine)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414' -ErrorAction Stop
$old = [BeforeW1207.EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
$new = [CurrentW1207.EtgMultiplayer.EtgMultiplayerPlugin]::Exercise()
if ($new.checks -ne $old.checks -or $new.first.Count -ne $old.first.Count) { throw 'Baseline/current execution counts differ' }
for ($i=0; $i -lt $old.first.Count; $i++) {
    if (![Linq.Enumerable]::SequenceEqual[byte]($old.first[$i], $new.first[$i])) { throw "Changed packet $i" }
}
if ($old.sampleBytes -ne $new.sampleBytes -or $old.drawBytes -ne $new.drawBytes -or $old.snapshotBytes -ne $new.snapshotBytes) { throw "Warm allocation drift: sampling $($old.sampleBytes)/$($new.sampleBytes), drawing $($old.drawBytes)/$($new.drawBytes), snapshot $($old.snapshotBytes)/$($new.snapshotBytes)" }
"W12-07 PASS: $($new.checks) checks per variant; 100 crows / 102 parts, all 5 wire chunks identical; frame-before-replica, strict >10s eviction, tombstones. CoreCLR warm: 128 full samples $($old.sampleBytes) -> $($new.sampleBytes) B, 256 redraws $($new.drawBytes) B, 4096 snapshots $($new.snapshotBytes) B (Unity stubs)."
