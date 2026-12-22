#requires -Version 7
# #3039: execute the original and extracted Spectre paths with the same native/transport observations.
# No game, network, external fixtures, or on-disk compiler outputs.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base = '214feb739b29827f3142f7563c1ae54fa8b07e12'
$flowFile = 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerSpectres.cs'
$bridgeFile = 'src/World/EtgMultiplayerNativeEnemyPlacement.cs'
$lf = [char]10
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function OldSource([string]$path) {
    $rows = git --no-optional-locks -C $root show ($base + ':' + $path)
    if ($LASTEXITCODE) { throw "Missing baseline $path" }
    $rows -join $lf
}
function Parse([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join '; ') }
    $tree.GetRoot()
}
function One($parent, [string]$name) {
    $found = @($parent.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $name -cin @($_.Declaration.Variables.Identifier.ValueText)
    })
    if ($found.Count -ne 1) { throw "Expected one $name, found $($found.Count)" }
    $found[0]
}
function SelectType([string]$path, [string]$name) {
    One (Parse (Source $path)).Members[0] $name
}
function Pieces($parent, [string[]]$names) {
    @($names | ForEach-Object { (One $parent $_).ToString() }) -join $lf
}
$old = OldSource $flowFile
$new = Source $flowFile
$flow = Parse $new
$oldFlow = Parse $old
$bridge = Parse (Source $bridgeFile)
$oldBridge = Parse (OldSource $bridgeFile)
if ($flow.Usings.ToString() -cne $oldFlow.Usings.ToString() -or $bridge.Usings.ToString() -cne $oldBridge.Usings.ToString() -or
    $flow.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or $flow.Members[0].Members.Count -ne 1 -or
    (One $flow.Members[0] 'SpectrePhaseFlow').Modifiers.ToString() -cne 'internal static') { throw 'Flow/using contract' }
$before = One $oldBridge.Members[0] 'EtgMultiplayerPlugin'
$after = One $bridge.Members[0] 'EtgMultiplayerPlugin'
# All original placement members (including installer and every hook) must survive in the original order.
$previous = @($before.Members | ForEach-Object ToString)
$existing = @($after.Members | Where-Object { $_.ToString() -cin $previous } | ForEach-Object ToString)
if (($previous -join '|') -cne ($existing -join '|')) { throw 'Native placement hooks or registrations changed' }
$bindings = @($after.Members | Where-Object { $_.ToString() -cnotin $previous })
$newFields = @($bindings | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Modifiers.ToString() -notmatch '\b(const|static)\b' } | ForEach-Object { $_.Declaration.Variables.Identifier.ValueText })
if (($newFields -join ',') -cne 'spectreState,clientSpectreViews,spectrePhasesReceived,spectreHauntPhasesReceived') {
    throw "Unexpected plugin instance fields: $newFields"
}
$glue = ($bindings | ForEach-Object ToString) -join $lf
$runtime = SelectType 'src/Runtime/EtgMultiplayerMod.cs' EtgMultiplayerPlugin
$identity = SelectType 'src/Session/EtgMultiplayerSessionAuthorityAccess.cs' EtgMultiplayerPlugin
$identityFlow = SelectType 'src/Session/EtgMultiplayerIdentity.cs' ParticipantIdentityFlow
$heartbeat = SelectType 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs' EtgMultiplayerPlugin
$lifecycle = SelectType 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs' EtgMultiplayerPlugin
$children = SelectType 'src/Gameplay/Combat/EtgMultiplayerEnemyChildAnimator.cs' EtgMultiplayerPlugin
$combat = SelectType 'src/Gameplay/Combat/EtgMultiplayerCombat.cs' EtgMultiplayerPlugin
$protocol = SelectType 'src/Networking/EtgMultiplayerProtocol.cs' WireProtocol
$active = SelectType 'src/Gameplay/ItemsAndOther/Items/EtgMultiplayerActiveEffectFeedback.cs' EtgMultiplayerPlugin
$shape = SelectType 'src/Networking/EtgMultiplayerPlayerPacketRules.cs' PlayerPacketRules
$constants = Pieces $runtime ('Magic','PacketSize')
$revision = Pieces $identity 'ProtocolRevision'
$identityRevision = Pieces $identityFlow 'ProtocolRevision'
$role = Pieces $heartbeat 'IsClient'
$finite = Pieces $combat 'IsFinite'
$wire = Pieces $protocol ('Revision','CompatibilityRevision','Magic','BasePacketSize')
$validation = Pieces (One $active 'PacketValidationValues') ('Magic','ProtocolRevision','PacketSize','IsFinite')
$sizeCheck = Pieces $shape 'IsCompleteSpectrePhasePacket'
$record = Pieces (One $lifecycle 'EnemyState') ('actor','clipIndex','frameIndex','flip')
$maps = (Pieces $lifecycle 'enemyStates') + $lf + (Pieces $children 'enemyChildPresentedSprites')

# Stand-ins only at reflection, engine and transport boundaries.
$engine = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace HarmonyLib {
    public static class AccessTools {
        public static FieldInfo Field(Type t, string name) {
            return t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}
namespace UnityEngine {
    public class Object {
        public static T Instantiate<T>(T original) where T : Object {
            tk2dBaseSprite src = (tk2dBaseSprite)(Object)original;
            tk2dBaseSprite clone = new GameObject().Add(new tk2dBaseSprite());
            clone.color = src.color;
            clone.renderer.enabled = src.renderer.enabled;
            return (T)(Object)clone;
        }
    }
    public sealed class GameObject {
        public Transform transform = new Transform(); public bool activeSelf = true;
        readonly Dictionary<Type, object> parts = new Dictionary<Type, object>();
        public void SetActive(bool value) { activeSelf = value; }
        public T Add<T>(T part) where T : Component { part.gameObject = this; parts[typeof(T)] = part; return part; }
        public T GetComponent<T>() where T : class { object v; return parts.TryGetValue(typeof(T), out v) ? (T)v : null; }
    }
    public class Component : Object {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public sealed class Transform { public Transform parent; public Vector3 position, localPosition; }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
    }
    public struct Vector2 {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 operator -(Vector2 a,Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
    }
    public struct Color {
        public float r,g,b,a;
        public Color(float r,float g,float b,float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
    }
    public sealed class Renderer { public bool enabled = true; }
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public static float Abs(float v) { return Math.Abs(v); }
        public static float Clamp01(float v) { return Math.Max(0f,Math.Min(v,1f)); }
        public static int Clamp(int v,int low,int high) { return Math.Max(low,Math.Min(v,high)); }
    }
}
public static class BraveMathCollege {
    public static Vector2 DegreesToVector(float a,float distance) {
        double r=a*Math.PI/180.0;
        return new Vector2((float)Math.Cos(r)*distance,(float)Math.Sin(r)*distance);
    }
}
public class AttackBehaviorBase {}
public interface IAttackBehaviorGroup { int Count {get;} AttackBehaviorBase GetAttackBehavior(int i); }
public sealed class AttackGroup : AttackBehaviorBase, IAttackBehaviorGroup {
    public AttackBehaviorBase[] items;
    public int Count { get { return items.Length; } }
    public AttackBehaviorBase GetAttackBehavior(int i) { return items[i]; }
}
public sealed class BehaviorSpeculator { public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>(); }
public sealed class SpectreTeleportBehavior : AttackBehaviorBase {
    public enum ShadowSupport { None, Fade }
    private int m_state; private float m_hauntAngle;
    public int NativePhase { get { return m_state; } set { m_state=value; } }
    public float NativeAngle { get { return m_hauntAngle; } set { m_hauntAngle=value; } }
    public float HauntDistance = 5f; public ShadowSupport shadowSupport = ShadowSupport.Fade;
    public List<AIAnimator> HauntCopies = new List<AIAnimator>();
}
public sealed class AIShooter {
    public bool drawn; public int calls; public Action onToggle;
    public void ToggleGunAndHandRenderers(bool enabled, string reason) {
        drawn=enabled; calls++; if (onToggle!=null) onToggle();
    }
}
public class GameActor : Component {
    public GameObject ShadowObject; public bool HasShadow=true; public float shadowHeightOffset=1.25f;
    public int shadowBuilds; public float builtAt;
    private void GenerateDefaultBlobShadow(float height) {
        shadowBuilds++; builtAt=height; ShadowObject=new GameObject();
        ShadowObject.Add(new tk2dBaseSprite());
        ShadowObject.transform.localPosition=new Vector3(0,height,0);
    }
}
public sealed class AIActor : GameActor {
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator(); public AIShooter aiShooter = new AIShooter();
}
public sealed class AIAnimator : Component { public tk2dBaseSprite sprite; }
public sealed class tk2dBaseSprite : Component {
    public Renderer renderer=new Renderer(); public int spriteId, depthCalls; public bool FlipX;
    public Color color=new Color(.2f,.4f,.6f,1f); public tk2dBaseSprite attached;
    public void UpdateZDepth() { depthCalls++; }
    public void AttachRenderer(tk2dBaseSprite child) { attached=child; }
}
public sealed class tk2dSpriteAnimator : Component { public tk2dSpriteAnimation Library; }
public sealed class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public sealed class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public sealed class tk2dSpriteAnimationFrame { public int spriteId; }
'@

$cases = @'
private bool hosting, sessionStarted, HasManualPeer;
private readonly HashSet<int> tombstones = new HashSet<int>();
private readonly List<byte[]> sent = new List<byte[]>();
private readonly List<string> logs = new List<string>();
private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
private bool BroadcastWorldPacket(byte[] p) { sent.Add(p); return true; }
private void LogBoth(string s) { logs.Add(s); }
private static int checks;
private static void Check(bool ok, string label) {
    if (!ok) throw new Exception(label);
    checks++;
}
private static bool Near(float x,float y) { return Math.Abs(x-y)<.0001f; }
private static tk2dSpriteAnimator BindAnimator(GameObject o) {
    tk2dSpriteAnimationFrame[] f = new tk2dSpriteAnimationFrame[4];
    for (int i=0; i<f.Length; i++) f[i]=new tk2dSpriteAnimationFrame {spriteId=70+i};
    return o.Add(new tk2dSpriteAnimator { Library=new tk2dSpriteAnimation {
        clips=new tk2dSpriteAnimationClip[] { new tk2dSpriteAnimationClip { frames=f } } } });
}
private static AIActor Actor(SpectreTeleportBehavior source) {
    GameObject o=new GameObject(); AIActor a=o.Add(new AIActor());
    BindAnimator(o);
    if (source!=null) a.behaviorSpeculator.AttackBehaviors.Add(new AttackGroup {
        items=new AttackBehaviorBase[] { new AttackBehaviorBase(),
            new AttackGroup {items=new AttackBehaviorBase[] {source}} } });
    a.transform.position=new Vector3(12,7,99);
    return a;
}
private static AIAnimator Copy() {
    GameObject o=new GameObject(); BindAnimator(o);
    o.SetActive(false);
    return o.Add(new AIAnimator { sprite=o.Add(new tk2dBaseSprite()) });
}
private static byte[] Packet(int id,byte phase,byte count,float angle,uint rev) {
    byte[] p=new byte[24];
    p[0]=0x45; p[1]=0x54; p[2]=0x47; p[3]=0x4d; p[4]=0x81; p[7]=255;
    p[8]=(byte)id; p[9]=(byte)(id>>8); p[10]=phase; p[11]=count;
    Buffer.BlockCopy(BitConverter.GetBytes(angle),0,p,12,4);
    for (int k=0;k<4;k++) p[16+k]=(byte)(rev>>(8*k));
    return p;
}
private static bool EqualWire(byte[] a,byte[] b) {
    if (a.Length!=b.Length) return false;
    for (int k=0;k<a.Length;k++) if(a[k]!=b[k]) return false;
    return true;
}
private static void Tick(EtgMultiplayerPlugin p,float now,float dt) {
    Time.unscaledTime=now; p.TickSpectrePhase(dt);
}
private static void HostCases() {
    const int id=0xA142;
    var h=new EtgMultiplayerPlugin {hosting=true};
    var native=new SpectreTeleportBehavior {NativePhase=0,NativeAngle=-90};
    h.enemyStates[id]=new EnemyState {actor=Actor(native)};
    Tick(h,0,1); Check(h.sent.Count==0 && h.spectreState.spectreBehaviors.Count==0,"inactive host");
    h.HandleSpectrePhase(Packet(id,4,2,0,99));
    Check(h.clientSpectreViews.Count==0 && h.spectrePhasesReceived==0,"host cannot ingest presentation");
    h.sessionStarted=true;
    Tick(h,0,0);
    Check(h.sent.Count==1 && EqualWire(h.sent[0],Packet(id,0,1,-90,1)),"first idle wire/LE/reserved");
    Tick(h,.25f,.25f); Check(h.sent.Count==1,"resend before 0.5s");
    Tick(h,.5f,.25f); Check(h.sent.Count==2 && h.sent[0]!=h.sent[1] && EqualWire(h.sent[0],h.sent[1]),"idle resend owns buffer");
    Tick(h,2.5f,2f); Check(h.sent.Count==3,"idle cutoff inclusive");
    Tick(h,3f,.5f); Check(h.sent.Count==3,"idle cutoff age");
    for (byte phase=1; phase<=7; phase++) {
        int copies=phase==7?20:phase;
        native.HauntCopies.Clear();
        for(int k=0;k<copies;k++) native.HauntCopies.Add(null);
        native.NativePhase=phase; native.NativeAngle=phase*10;
        int prior=h.sent.Count;
        Tick(h,4f+phase,.2f);
        Check(h.sent.Count==prior+1 && EqualWire(h.sent[prior],
            Packet(id,phase,(byte)Math.Min(copies+1,16),phase*10,(uint)(phase+1))),"host phase/count/clamp "+phase);
    }
    int n=h.sent.Count;
    native.NativeAngle=70.005f; native.HauntCopies.Clear();
    Tick(h,11.25f,.25f); Check(h.sent.Count==n,"unchanged sub-threshold angle and count-only change");
    Tick(h,11.5f,.25f); Check(h.sent.Count==n+1 && EqualWire(h.sent[n],Packet(id,7,16,70,8)),"active repeat retains sampled count");
    native.NativeAngle=70.02f;
    Tick(h,11.51f,.01f); Check(h.sent.Count==n+1,"poll interval");
    Tick(h,11.62f,.11f); Check(h.sent.Count==n+2 && EqualWire(h.sent[n+1],Packet(id,7,1,70.02f,9)),"angle transition");
    h.enemyStates.Remove(id);
    Tick(h,12,1); Check(!h.spectreState.spectrePhaseLedger.ContainsKey(id) && !h.spectreState.spectreBehaviors.ContainsKey(id)
        && h.sent.Count==n+2,"host prunes removed positive entry before publishing");
    var next=new SpectreTeleportBehavior {NativePhase=8,NativeAngle=12.5f,HauntCopies=null};
    h.enemyStates[id]=new EnemyState {actor=Actor(next)};
    Tick(h,13,1); next.NativePhase=-1;
    Tick(h,14,1); Check(h.sent.Count==n+2 && h.spectreState.spectrePhaseLedger.Count==0,"host rejects -1 and 8");
    next.NativePhase=5;
    Tick(h,15,1); Check(EqualWire(h.sent[h.sent.Count-1],Packet(id,5,1,12.5f,1))
        && object.ReferenceEquals(h.spectreState.spectreBehaviors[id],next),"rebound host starts revision 1");
    h.RemoveSpectreView(id);
    Check(h.spectreState.spectrePhaseLedger.Count==0 && h.spectreState.spectreBehaviors.Count==0,"explicit host retire");
    h.enemyStates[id]=new EnemyState {actor=Actor(null)};
    Tick(h,16,1); n=h.sent.Count;
    h.enemyStates[id].actor=Actor(next);
    Tick(h,17,1); Check(h.spectreState.spectreBehaviors.ContainsKey(id) && h.spectreState.spectreBehaviors[id]==null
        && h.sent.Count==n,"negative lookup remains cached until retire");
    h.RemoveSpectreView(id);
    Tick(h,18,1); Check(h.sent.Count==n+1 && EqualWire(h.sent[n],Packet(id,5,1,12.5f,1)),"explicit rebind clears negative cache");
    float timer=h.spectreState.spectrePollTimer;
    h.ClearSpectreState(); Check(h.spectreState.spectrePhaseLedger.Count==0 && h.spectreState.spectreBehaviors.Count==0
        && h.spectreState.spectrePollTimer==timer,"clear preserves original poll cadence");
}
private static void ReceiveCases() {
    const int id=65535;
    var c=new EtgMultiplayerPlugin {HasManualPeer=true,sessionStarted=true};
    long haunt=0; uint rev=0;
    for(byte phase=0;phase<=7;phase++) for(byte count=1;count<=16;count++) {
        rev++; float a=rev-100f;
        c.HandleSpectrePhase(Packet(id,phase,count,a,rev));
        var v=c.clientSpectreViews[id];
        if(phase>=3 && phase<=5) haunt++;
        Check(v.phase==phase && v.count==count && v.angle==a && v.revision==rev
            && c.spectrePhasesReceived==rev && c.spectreHauntPhasesReceived==haunt,"receive 8x16 "+rev);
    }
    var invalid=new byte[][] {Packet(10,8,1,0,1),Packet(10,255,1,0,1),Packet(10,0,0,0,1),
        Packet(10,7,17,0,1),Packet(10,7,255,0,1),Packet(10,4,2,float.NaN,1),
        Packet(10,4,2,float.PositiveInfinity,1),Packet(10,4,2,float.NegativeInfinity,1),
        new byte[0],new byte[8],new byte[19],new byte[23]};
    foreach(byte[] bad in invalid) {
        c.HandleSpectrePhase(bad);
        Check(c.clientSpectreViews.Count==1 && !c.clientSpectreViews.ContainsKey(10)
            && c.spectrePhasesReceived==rev && c.spectreHauntPhasesReceived==haunt,"rejected payload");
    }
    c.HandleSpectrePhase(Packet(id,3,1,4000,rev-1));
    c.HandleSpectrePhase(Packet(id,7,1,4000,rev));
    Check(c.clientSpectreViews[id].count==16 && c.clientSpectreViews[id].angle==28 && c.clientSpectreViews[id].revision==rev
        && c.spectrePhasesReceived==rev,"older revision or equal revision/same phase ignored");
    c.HandleSpectrePhase(Packet(id,3,5,-20,rev));
    Check(c.clientSpectreViews[id].phase==3 && c.clientSpectreViews[id].revision==rev
        && c.clientSpectreViews[id].angle==-20 && c.clientSpectreViews[id].count==5
        && c.spectrePhasesReceived==rev+1 && c.spectreHauntPhasesReceived==haunt+1,"equal revision/different phase accepted");
    c.HandleSpectrePhase(Packet(0,0,16,360,0));
    Check(c.clientSpectreViews.ContainsKey(0) && c.clientSpectreViews[0].count==0 && c.spectrePhasesReceived==rev+1,
        "fresh rev0/phase0 remains a default view");
    c.HandleSpectrePhase(Packet(0,1,16,360,0));
    Check(c.clientSpectreViews[0].phase==1 && c.clientSpectreViews[0].count==16 && c.spectrePhasesReceived==rev+2,
        "fresh rev0/different phase");
    var other=new EtgMultiplayerPlugin {HasManualPeer=true,sessionStarted=true};
    other.HandleSpectrePhase(Packet(id,1,1,0,1));
    Check(other.clientSpectreViews[id].phase==1 && c.clientSpectreViews[id].phase==3 && other.spectrePhasesReceived==1
        && !object.ReferenceEquals(other.spectreState,c.spectreState),"per-instance views/caches/counters");
    c.ClearSpectreState();
    Check(c.clientSpectreViews.Count==0 && other.clientSpectreViews.Count==1 && c.spectrePhasesReceived==rev+2
        && c.spectreHauntPhasesReceived==haunt+1 && c.sent.Count==0,"clear retains counters; no client publication");
}

private static void ReplayCases() {
    const int id=97;
    var c=new EtgMultiplayerPlugin {HasManualPeer=true};
    c.HandleSpectrePhase(Packet(id,3,2,0,33)); // receive is independently gated by client role, not sessionStarted
    Tick(c,0,0);
    Check(c.clientSpectreViews[id].appliedPhase==255 && !c.clientSpectreViews[id].resolved,"not started: no presentation");
    c.sessionStarted=true;
    Tick(c,1,1); Check(!c.clientSpectreViews[id].resolved,"missing actor is retained until tombstone");
    var native=new SpectreTeleportBehavior {HauntDistance=float.NaN};
    AIAnimator copy=Copy(); native.HauntCopies.Add(copy);
    AIActor a=Actor(native);
    var st=new EnemyState {actor=a,clipIndex=0};
    // Renderer callbacks may update the live pose: the replay must not read a stale snapshot.
    a.aiShooter.onToggle=delegate {st.frameIndex=2; st.flip=true;};
    c.enemyStates[id]=st;
    Tick(c,2,.1f);
    var v=c.clientSpectreViews[id];
    Check(v.resolved && v.appliedPhase==3 && v.behavior==native && copy.gameObject.activeSelf
        && a.aiShooter.calls==1 && !a.aiShooter.drawn,"bound haunt visibility");
    Check(a.shadowBuilds==1 && a.builtAt==a.shadowHeightOffset && v.mainShadow==a.ShadowObject.GetComponent<tk2dBaseSprite>()
        && v.copyShadows.Length==1 && v.copyShadows[0].transform.parent==copy.transform
        && v.copyShadows[0].transform.localPosition.y==a.shadowHeightOffset && copy.sprite.attached==v.copyShadows[0],"native and copy shadow binding");
    Check(copy.sprite.FlipX && copy.sprite.spriteId==72 && copy.sprite.renderer.enabled && copy.sprite.depthCalls==2
        && Near(copy.transform.position.x,2) && Near(copy.transform.position.y,7) && Near(copy.transform.position.z,7),
        "fallback distance, relative orbit, double drive on first haunt, live pose");
    Check(Near(v.mainShadow.color.a,.75f) && Near(v.copyShadows[0].color.a,.75f) && Near(v.copyShadows[0].color.g,.4f),
        "fade in both shadows without replacing their tint");
    var firstShadow=v.copyShadows[0];
    Tick(c,3,1); Check(copy.sprite.depthCalls==3 && a.aiShooter.calls==1 && c.logs.Count==1 && v.copyShadows[0]==firstShadow,
        "same phase drives without reapplying/resolving");
    copy.gameObject.SetActive(false); copy.sprite.spriteId=901; copy.sprite.FlipX=false;
    c.enemyChildPresentedSprites.Add(copy.sprite);
    c.HandleSpectrePhase(Packet(id,4,2,90,34)); Tick(c,4,1);
    Check(!copy.gameObject.activeSelf && copy.sprite.spriteId==901 && !copy.sprite.FlipX
        && Near(copy.transform.position.x,12) && Near(copy.transform.position.y,-3) && copy.sprite.depthCalls==5,
        "other child presenter wins animation/visibility but not orbit/depth");
    c.enemyChildPresentedSprites.Clear();
    uint rev=34;
    for(byte phase=0; phase<=7; phase++) {
        c.HandleSpectrePhase(Packet(id,phase,2,0,++rev)); Tick(c,5+phase,1);
        bool haunt=phase>=3 && phase<=5, open=phase!=2 && phase!=6;
        Check(v.appliedPhase==phase && a.aiShooter.drawn==(phase==0) && copy.gameObject.activeSelf==haunt
            && v.mainShadow.renderer.enabled==open && firstShadow.renderer.enabled==open,"visual phase "+phase);
        if(phase==0 || phase==1 || phase==3 || phase==5 || phase==7) {
            float alpha=phase==0 ? 1f : phase==1 || phase==5 ? .25f : .75f;
            Check(Near(v.mainShadow.color.a,alpha) && Near(firstShadow.color.a,alpha),"fade direction "+phase);
        }
    }
    Check(a.shadowBuilds==1 && c.logs.Count==10 && c.sent.Count==0 && c.spectreState.spectrePhaseLedger.Count==0
        && c.spectreState.spectreBehaviors.Count==0 && c.spectreState.spectrePollTimer==0,"replay never samples or publishes");
    int oldToggles=a.aiShooter.calls; long accepted=c.spectrePhasesReceived;
    c.RemoveSpectreView(id); Check(c.clientSpectreViews.Count==0 && c.spectrePhasesReceived==accepted,"explicit retire drops watermark only");
    var rebound=new SpectreTeleportBehavior(); var fresh=Actor(rebound);
    c.enemyStates[id]=new EnemyState {actor=fresh};
    c.HandleSpectrePhase(Packet(id,3,1,25,1)); Tick(c,15,.2f);
    Check(c.clientSpectreViews[id].behavior==rebound && c.clientSpectreViews[id].revision==1
        && fresh.aiShooter.calls==1 && a.aiShooter.calls==oldToggles,"same ID after retire resolves the replacement only");
    c.HandleSpectrePhase(Packet(98,1,1,0,1));
    c.enemyStates[98]=new EnemyState();
    Tick(c,16,.2f); Check(c.clientSpectreViews.Count==2,"null actor retained before tombstone");
    c.tombstones.Add(98); c.tombstones.Add(id); c.enemyStates.Remove(id);
    Tick(c,17,.2f); Check(c.clientSpectreViews.Count==0,"tombstones remove both missing and null bodies");
    c.HandleSpectrePhase(Packet(98,3,1,0,2)); Tick(c,18,.2f);
    Check(c.clientSpectreViews.Count==0,"late packet after tombstone evicted on tick");
    c.enemyStates[55]=new EnemyState {actor=Actor(null)};
    c.HandleSpectrePhase(Packet(55,2,1,0,1)); Tick(c,19,.2f);
    Check(!c.clientSpectreViews.ContainsKey(55) && c.sent.Count==0,"non-Spectre drops without publishing");
}
public static long[] Run() {
    checks=0;
    Check(PacketSize==24 && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==411
        && MsgSpectrePhase==0x81 && BitConverter.IsLittleEndian,"canonical protocol");
    Check(PlayerPacketRules.IsCompleteSpectrePhasePacket(24,255,PacketSize)
        && !PlayerPacketRules.IsCompleteSpectrePhasePacket(23,255,PacketSize)
        && !PlayerPacketRules.IsCompleteSpectrePhasePacket(25,255,PacketSize)
        && !PlayerPacketRules.IsCompleteSpectrePhasePacket(24,254,PacketSize),"exact ingress size and revision");
    HostCases(); ReceiveCases(); ReplayCases();
    var h=new EtgMultiplayerPlugin {hosting=true, sessionStarted=true};
    var c=new EtgMultiplayerPlugin {HasManualPeer=true, sessionStarted=true};
    c.enemyStates[1]=new EnemyState {actor=Actor(new SpectreTeleportBehavior())};
    c.HandleSpectrePhase(Packet(1,2,1,0,1));
    const int reps=16384;
    for(int i=0;i<reps;i++) { h.TickSpectrePhase(.2f); c.TickSpectrePhase(.2f); }
    long start=GC.GetAllocatedBytesForCurrentThread();
    for(int i=0;i<reps;i++) { h.TickSpectrePhase(.2f); c.TickSpectrePhase(.2f); }
    long allocated=GC.GetAllocatedBytesForCurrentThread()-start;
    Check(allocated==0 && h.sent.Count==0 && c.sent.Count==0,"idle poll/replay allocation or publication: "+allocated);
    return new long[] {checks,allocated};
}
'@

function Variant([string]$name, [string]$production, [string]$adapters) {
    @"
namespace $name {
$production
}
namespace $name.EtgMultiplayer {
    using Values = EtgMultiplayerPlugin.PacketValidationValues;
    public static class WireProtocol { $wire }
    internal sealed class ParticipantIdentityFlow { $identityRevision }
    internal static class PlayerPacketRules { $sizeCheck }
    public partial class EtgMultiplayerPlugin {
        $constants
        $revision
        $role
        $finite
        internal static class PacketValidationValues { $validation }
        private sealed class EnemyState { $record }
        $maps
        $adapters
        $cases
    }
}
"@
}
$code = $engine + $lf + (Variant 'Before3039' $old '') + $lf + (Variant 'After3039' $new $glue)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
$first = [Before3039.EtgMultiplayer.EtgMultiplayerPlugin]::Run()
$last = [After3039.EtgMultiplayer.EtgMultiplayerPlugin]::Run()
if ($first[0] -ne $last[0]) { throw 'Case count differs between baseline and extraction' }
Write-Output ("PASS W18-04 C#5 in-memory baseline={0}/{0} extracted={1}/{1}; 0x81=24B wire=255 compat=411; idle 16384 host+client pairs={2}/{3}B" -f $first[0],$last[0],$first[1],$last[1])
