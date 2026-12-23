#requires -Version 7.0
# W13-10: actual baseline/current Bro capture and replay against deterministic VFX
# stand-ins. All compilations and mutations stay in memory; no game or sockets.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($dll in Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File) {
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($dll.FullName)
    }
)
function Read-Product([string]$path) {
    [IO.File]::ReadAllText((Join-Path $root $path))
}
function Syntax([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$parse)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree
}
function Class-In($tree,[string]$name) {
    $hits = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($hits.Count -ne 1) { throw "Expected one $name; got $($hits.Count)" }
    $hits[0]
}
function Member-Of($owner,[string]$name) {
    $hits = @($owner.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($hits.Count -ne 1) { throw "Expected one $name on $($owner.Identifier.ValueText)" }
    $hits[0].ToString()
}
function Compile([string[]]$sources) {
    $trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(foreach ($s in $sources) { Syntax $s })
    $opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('BroReplay_' + [Guid]::NewGuid().ToString('N')), $trees, $refs, $opts)
    $stream = [IO.MemoryStream]::new()
    try {
        $result = $comp.Emit($stream)
        if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq 'Error') -join [Environment]::NewLine) }
        [Reflection.Assembly]::Load($stream.ToArray())
    } finally { $stream.Dispose() }
}

$path = 'src/Presentation/EtgMultiplayerBossActorVisuals.cs'
$baseline = 'e6b48d758413'
$oldLines = & git --no-lazy-fetch -C $root show ($baseline + ':' + $path)
if ($LASTEXITCODE -ne 0) { throw "Missing baseline $baseline" }
$old = $oldLines -join [Environment]::NewLine
$domain = Read-Product $path
$domainTree = Syntax $domain
if ((Class-In $domainTree 'BroEnrageVisualReplay').Modifiers.ToString() -cne 'internal static' -or
    $domain.Contains('partial class EtgMultiplayerPlugin')) { throw 'Expected standalone Bro replay owner' }
$owner = Class-In (Syntax (Read-Product 'src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerBeholsterChildren.cs')) 'EtgMultiplayerPlugin'
$facade = @(
    foreach ($name in 'BroEnrageActiveField','BroOverheadInstanceField','BroOverheadTimerField','bossActorVisuals',
        'bossActorVisualSent','bossActorVisualBodySpawned','TickBossActorVisuals','HandleBossActorVisual',
        'TickClientBossActorVisuals','DropBossActorVisual','ClearBossActorVisuals') { Member-Of $owner $name }
)
$binding = "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" +
    [Environment]::NewLine + ($facade -join [Environment]::NewLine) + [Environment]::NewLine + "}}"
$protocol = Class-In (Syntax (Read-Product 'src/Networking/EtgMultiplayerProtocol.cs')) 'WireProtocol'
$constants = 'namespace EtgMultiplayer { public static class WireProtocol {' + (Member-Of $protocol 'Magic') +
    [Environment]::NewLine + (Member-Of $protocol 'Revision') + [Environment]::NewLine + '}}'
$wire = Read-Product 'src/Networking/EtgMultiplayerBossActorVisualWire.cs'
$wireFixture = Read-Product 'etg-test-lab/support/BossActorVisualWireTests.cs'
$context = Read-Product 'src/Runtime/EtgPluginContext.cs'

$stubs = @'
using System;
using System.Reflection;
using UnityEngine;

// Native stand-ins only. The two runs use the real wire, capture and replay code.
public static class AccessTools
{
    public static FieldInfo Field(Type t, string name)
    { return t.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name) { return global::AccessTools.Field(t, name); }
    }
}
namespace UnityEngine
{
    public class Object
    {
        private static int next;
        private readonly int id = ++next;
        public string name;
        public int destroyed, despawned;
        public int GetInstanceID() { return id; }
        public static void Destroy(Object value) { if (value != null) value.destroyed++; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
    }
    public struct Quaternion { public static readonly Quaternion identity = new Quaternion(); }
    public sealed class Transform { public Transform parent; public Vector3 position; }
    public sealed class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public tk2dBaseSprite sprite;
        public tk2dSpriteAnimator animator;
        public T GetComponent<T>() where T : class
        { return typeof(T) == typeof(tk2dBaseSprite) ? sprite as T : animator as T; }
        public GameObject Copy()
        {
            return new GameObject { name=name + "(Clone)",
                sprite=sprite == null ? null : new tk2dBaseSprite(),
                animator=animator == null ? null : new tk2dSpriteAnimator() };
        }
    }
    public static class Time { public static float unscaledTime; }
}
public static class BraveTime { public static float DeltaTime; }
public sealed class tk2dBaseSprite
{
    public Transform transform = new Transform();
    public float HeightOffGround;
    public tk2dBaseSprite attached;
    public void AttachRenderer(tk2dBaseSprite child) { attached = child; }
}
public sealed class tk2dSpriteAnimationClip
{ public string name; public float fps, BaseClipLength; }
public sealed class tk2dSpriteAnimator
{
    private readonly tk2dSpriteAnimationClip hold = new tk2dSpriteAnimationClip { name="rage_face_vfx", fps=8f, BaseClipLength=2f };
    private readonly tk2dSpriteAnimationClip exit = new tk2dSpriteAnimationClip { name="rage_face_vfx_out", fps=4f, BaseClipLength=.5f };
    public bool Playing, deferNextStartClip;
    public tk2dSpriteAnimationClip CurrentClip;
    public float ClipTimeSeconds, clipTime;
    public int CurrentFrame, plays, finishes, frames;
    public Action onDone;
    public tk2dSpriteAnimationClip GetClipByName(string name)
    { if (name == hold.name) return hold; if (name == exit.name) return exit; throw new ArgumentException(name); }
    public void PlayAndDestroyObject(string name, Action done) { GetClipByName(name); onDone=done; finishes++; }
    public void Play(tk2dSpriteAnimationClip clip,float start,float fps,bool force)
    { if (start != 0 || clip.fps != fps || !force) throw new ArgumentException("clip"); CurrentClip=clip; Playing=true; plays++; }
    public void SetFrame(int frame,bool trigger) { if (trigger || frame != CurrentFrame) throw new ArgumentException("frame"); frames++; }
}
public static class SpawnManager
{
    public static GameObject last;
    public static bool failDespawn;
    public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation)
    { last = prefab.Copy(); return last; }
    public static void Despawn(GameObject go)
    { if (failDespawn) throw new InvalidOperationException(); go.despawned++; }
}
public sealed class BroController
{
    public bool m_isEnraged;
    public float m_overheadVfxTimer;
    public GameObject m_overheadVfxInstance, enrageVfx, overheadVfx;
    public Transform enrageVfxTransform = new Transform();
}
public sealed class AIActor
{
    public BroController bro;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public int resolves;
    public bool failEffect;
    public Vector3 offset;
    public bool parent, ignoreTime;
    public T GetComponent<T>() where T : class { resolves++; return bro as T; }
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 where, bool a, bool b)
    { if (failEffect) throw new InvalidOperationException(); offset=where; parent=a; ignoreTime=b; return prefab.Copy(); }
}
'@

$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : IEtgDiagnosticsSink
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
        private readonly Dictionary<int,EnemyState> hostBossCandidates = new Dictionary<int,EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private bool IsClient, sendOK = true;
        private bool HasLiveBosses { get { return hostBossCandidates.Count != 0; } }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private bool BroadcastWorldPacket(byte[] packet)
        { packets.Add(packet); trace.Add("tx " + BitConverter.ToString(packet) + " " + sendOK); return sendOK; }
        private void LogBoth(string value) { logs.Add(value); trace.Add(value); }
        void IEtgDiagnosticsSink.LogBoth(string value) { LogBoth(value); }
        private static readonly List<string> trace = new List<string>();
        private static int checks;
        private static void Check(bool ok, string label)
        { if (!ok) throw new InvalidOperationException(label); checks++; }
        private static AIActor NewBro()
        {
            return new AIActor { bro=new BroController {
                enrageVfx=new GameObject { name="body", sprite=new tk2dBaseSprite() },
                overheadVfx=new GameObject { name="head", animator=new tk2dSpriteAnimator() }
            }};
        }
        private static byte[] P(ushort id, uint seq, bool active, byte phase, float elapsed, float clip)
        { return BossActorVisualWire.Build(BossActorVisualWire.BroEnrage, active, id, seq, ProtocolRevision, phase, elapsed, clip); }
        private static void CheckPacket(byte[] got, byte[] expected, string label)
        { Check(BitConverter.ToString(got) == BitConverter.ToString(expected), label); }
        private static void HostCases()
        {
            var h = new EtgMultiplayerPlugin();
            Time.unscaledTime = 0f;
            h.TickBossActorVisuals(0f);
            Check(h.bossActorVisuals.Count == 0 && h.packets.Count == 0, "idle host");
            var plain = new AIActor();
            h.hostBossCandidates[12] = null;
            h.hostBossCandidates[13] = new EnemyState { actor=plain };
            h.TickBossActorVisuals(0f); h.TickBossActorVisuals(0f);
            Check(!h.bossActorVisuals.ContainsKey(12) && plain.resolves == 1 && h.packets.Count == 0, "negative component cache");
            var a = NewBro(); h.hostBossCandidates[77] = new EnemyState { actor=a };
            h.TickBossActorVisuals(0f);
            Check(h.bossActorVisuals[77].sequence == 0 && h.packets.Count == 0, "initial inactive never sent");
            var face = a.bro.overheadVfx.Copy();
            face.animator.CurrentClip = face.animator.GetClipByName("rage_face_vfx"); face.animator.Playing = true;
            face.animator.ClipTimeSeconds = .375f;
            a.bro.m_isEnraged = true; a.bro.m_overheadVfxInstance = face; a.bro.m_overheadVfxTimer = .75f;
            h.sendOK = false; h.TickBossActorVisuals(0f);
            Check(h.packets.Count == 1 && h.bossActorVisualSent == 0 && h.logs[0].EndsWith("sent=0"), "failed broadcast not counted");
            CheckPacket(h.packets[0], P(77,1,true,1,.75f,.375f), "initial hold packet");
            h.sendOK = true; Time.unscaledTime = .499f; h.TickBossActorVisuals(0f);
            Check(h.packets.Count == 1, "active not due");
            Time.unscaledTime = .5f; h.TickBossActorVisuals(0f);
            Check(h.packets.Count == 2 && h.bossActorVisualSent == 1 && a.resolves == 1, "host due + positive cache");
            CheckPacket(h.packets[1], h.packets[0], "unchanged refresh reuses serial");
            a.bro.m_overheadVfxInstance = null; face.animator.CurrentClip = face.animator.GetClipByName("rage_face_vfx_out");
            face.animator.ClipTimeSeconds = .125f; Time.unscaledTime = .55f; h.TickBossActorVisuals(0f);
            CheckPacket(h.packets[2], P(77,2,true,2,.75f,.125f), "sampled exiting face survives native pointer clear");
            face.animator.Playing = false; Time.unscaledTime = .56f; h.TickBossActorVisuals(0f);
            CheckPacket(h.packets[3], P(77,3,true,0,0,0), "face ends before enrage");
            h.bossActorVisuals[77].sequence = uint.MaxValue;
            a.bro.m_isEnraged = false; Time.unscaledTime = .57f; h.TickBossActorVisuals(0f);
            Check(h.packets.Count == 5 && h.bossActorVisuals[77].sequence == 1, "host wrap skips zero");
            CheckPacket(h.packets[4], P(77,1,false,0,0,0), "inactive wrap packet");
            float deadline = h.bossActorVisuals[77].nextSendAt;
            Check(deadline == Time.unscaledTime + 2f, "inactive cadence");
            Time.unscaledTime = deadline - .001f; h.TickBossActorVisuals(0f); Check(h.packets.Count == 5, "inactive not due");
            Time.unscaledTime = deadline; h.TickBossActorVisuals(0f); CheckPacket(h.packets[5],h.packets[4],"inactive due");
            var noBro = new AIActor(); h.hostBossCandidates[77].actor = noBro; h.TickBossActorVisuals(0f); h.TickBossActorVisuals(0f);
            Check(noBro.resolves == 1 && a.resolves == 1 && h.packets.Count == 6, "cache key is actor reference");
            var replacement = NewBro(); replacement.bro.m_isEnraged=true;
            h.hostBossCandidates[77].actor = replacement; h.TickBossActorVisuals(0f);
            CheckPacket(h.packets[6],P(77,2,true,0,0,0),"same id new actor resampled");
            h.DropBossActorVisual(77);
            Check(!h.bossActorVisuals.ContainsKey(77) && h.bossActorVisualDropped == 0, "drop removes serial without fake effects");
            h.TickBossActorVisuals(0f); CheckPacket(h.packets[7],P(77,1,true,0,0,0),"host reuse starts fresh");
            h.ClearBossActorVisuals();
            Check(h.bossActorVisuals.Count == 0 && h.bossActorVisualSent == 7, "host clear retains cumulative stats");
        }
        private static void ClientCases()
        {
            var p = new EtgMultiplayerPlugin();
            p.HandleBossActorVisual(P(0,1,true,1,0,0));
            Check(p.bossActorVisuals.Count == 0, "non-client ignores ingress");
            p.IsClient = true; BraveTime.DeltaTime = 0f;
            p.HandleBossActorVisual(null); p.HandleBossActorVisual(P(0,0,true,1,0,0));
            byte[] bad = P(0,1,true,1,0,0); bad[7]--; p.HandleBossActorVisual(bad);
            Check(p.bossActorVisualReceived == 0 && p.bossActorVisuals.Count == 0, "invalid wire cannot allocate");
            p.tombstones.Add(7); p.HandleBossActorVisual(P(7,4,true,1,0,0));
            Check(p.bossActorVisuals.Count == 0 && p.bossActorVisualReceived == 0, "tombstone before allocation");
            const uint first = uint.MaxValue - 1;
            p.HandleBossActorVisual(P(0,first,true,1,1f,.25f));
            p.TickBossActorVisuals(0f); p.TickBossActorVisuals(0f);
            Check(p.bossActorVisuals.ContainsKey(0), "pending packet survives absent actor");
            var s = p.bossActorVisuals[0];
            p.enemyStates[0] = new EnemyState(); p.TickBossActorVisuals(0f);
            Check(!s.actorBound && s.active && s.sequence == first && s.body == null && s.overhead == null, "pending packet survives null binding");
            p.tombstones.Add(0); p.HandleBossActorVisual(P(0,uint.MaxValue,false,0,0,0)); p.tombstones.Remove(0);
            Check(s.sequence == first && p.bossActorVisualReceived == 1, "tombstone preserves existing state");
            var a = NewBro(); p.enemyStates[0].actor = a; p.TickBossActorVisuals(0f);
            Check(s.actorBound && s.body != null && s.overhead != null, "late bind spawns both effects");
            Check(a.sprite.attached == s.body.sprite && a.sprite.attached.HeightOffGround == .5f
                && a.sprite.attached.transform.parent == a.bro.enrageVfxTransform,"body renderer placement");
            Check(a.offset.x == 0f && a.offset.y == 1.375f && a.offset.z == 0f && a.parent && a.ignoreTime, "overhead placement");
            Check(s.overhead.animator.CurrentClip.name == "rage_face_vfx" && s.overhead.animator.clipTime == 2f
                && s.overhead.animator.deferNextStartClip && s.overhead.animator.frames == 1, "hold frame and fps");
            Check(!a.bro.m_isEnraged && a.bro.m_overheadVfxInstance == null && a.bro.m_overheadVfxTimer == 0f, "native enrage untouched");
            var body = s.body; var head = s.overhead;
            p.HandleBossActorVisual(P(0,first,false,0,0,0));
            p.HandleBossActorVisual(P(0,first - 1,false,0,0,0));
            p.HandleBossActorVisual(P(0,0x7ffffffeu,false,0,0,0));
            Check(s.active && s.sequence == first && p.bossActorVisualReceived == 1 && s.body == body, "duplicate, older and half-range serials ignored");
            p.HandleBossActorVisual(P(0,uint.MaxValue,true,1,1.5f,.25f));
            p.HandleBossActorVisual(P(0,1,true,1,1.5f,.375f));
            p.HandleBossActorVisual(P(0,uint.MaxValue,false,0,0,0));
            Check(s.sequence == 1 && p.bossActorVisualReceived == 3 && s.active, "client accepts forward wrap and rejects old cycle");
            BraveTime.DeltaTime = .25f; p.TickBossActorVisuals(0f);
            Check(s.overheadElapsed == 1.5f && s.overheadPhase == 1 && head.animator.clipTime == 3f && s.overhead == head,
                "authoritative tick does not also advance time");
            BraveTime.DeltaTime = 0f; p.TickBossActorVisuals(0f);
            Check(s.overheadPhase == 1, "hold exactly 1.5 seconds");
            BraveTime.DeltaTime = .125f; p.TickBossActorVisuals(0f);
            Check(s.overheadPhase == 2 && s.overheadClipTime == 0 && s.overheadOut && head.animator.finishes == 1
                && head.animator.CurrentClip.name == "rage_face_vfx_out","hold crosses into out");
            p.TickBossActorVisuals(0f); Check(head.animator.finishes == 1 && s.body == body, "no repeated exit scheduling");
            head.animator.onDone(); p.TickBossActorVisuals(0f);
            Check(s.overhead == null && !s.overheadOut && s.overheadPlayed && p.bossActorVisualOverheadSpawned == 1,
                "completed exit is not resurrected");
            p.HandleBossActorVisual(P(0,2,true,2,2f,.5f)); p.TickBossActorVisuals(0f);
            Check(s.overhead == null && s.overheadPhase == 0 && s.body == body, "expired exit not spawned at clip endpoint");
            BraveTime.DeltaTime = 0f;
            p.HandleBossActorVisual(P(0,3,true,2,2f,.25f)); p.TickBossActorVisuals(0f);
            var oldHead = s.overhead; Action oldCallback = oldHead.animator.onDone;
            Check(oldHead.animator.clipTime == 1f && p.bossActorVisualBodySpawned == 1, "fresh exit seeks to native clip time");
            p.DropBossActorVisual(0); p.DropBossActorVisual(0);
            Check(body.despawned == 1 && oldHead.destroyed == 1 && p.bossActorVisualDropped == 1 && !p.bossActorVisuals.ContainsKey(0),
                "explicit drop is idempotent");
            p.tombstones.Add(0); p.HandleBossActorVisual(P(0,4,true,1,0,0));
            Check(!p.bossActorVisuals.ContainsKey(0), "late packet cannot restore retired id");
            p.tombstones.Remove(0);
            var b = NewBro(); p.enemyStates[0].actor = b;
            p.TickBossActorVisuals(0f); Check(p.bossActorVisuals.Count == 0, "new actor does not inherit old state");
            p.HandleBossActorVisual(P(0,1,true,1,.25f,.25f)); p.TickBossActorVisuals(0f);
            var live = p.bossActorVisuals[0]; var liveHead = live.overhead;
            oldCallback(); Check(liveHead != null && live.overhead == liveHead && live.body != body && live.sequence == 1,
                "retired callback cannot clear new actor");
            var other = NewBro(); p.enemyStates[2] = new EnemyState {actor=other};
            p.HandleBossActorVisual(P(2,89,true,0,0,0)); p.TickBossActorVisuals(0f);
            var otherBody = p.bossActorVisuals[2].body;
            Check(otherBody != null && otherBody != live.body && p.bossActorVisuals[2].sequence == 89 && live.sequence == 1,
                "actors have independent state");
            var q = new EtgMultiplayerPlugin(); q.IsClient=true;
            q.enemyStates[0] = new EnemyState {actor=NewBro()}; q.HandleBossActorVisual(P(0,200,true,0,0,0)); q.TickBossActorVisuals(0f);
            var qBody = q.bossActorVisuals[0].body;
            p.HandleBossActorVisual(P(0,2,false,0,0,0));
            Check(live.body == null && live.overhead == null && liveHead.destroyed == 1 && !live.active && live.sequence == 2,
                "inactive frame drops objects synchronously, preserves watermark");
            Check(p.bossActorVisuals[2].body == otherBody && p.bossActorVisualDropped == 1, "inactive frame leaves sibling and explicit-drop counter alone");
            p.ClearBossActorVisuals(); p.ClearBossActorVisuals();
            Check(otherBody.despawned == 1 && p.bossActorVisuals.Count == 0 && p.bossActorVisualDropped == 1, "clear releases once");
            Check(q.bossActorVisuals.Count == 1 && q.bossActorVisuals[0].body == qBody && qBody.despawned == 0
                && q.bossActorVisuals[0].sequence == 200, "plugin instances isolated");
            q.ClearBossActorVisuals();
        }

        private static void UnbindAndErrorCases()
        {
            var p = new EtgMultiplayerPlugin(); p.IsClient = true; BraveTime.DeltaTime = 0f;
            var a = NewBro(); p.enemyStates[5] = new EnemyState {actor=a};
            p.HandleBossActorVisual(P(5,11,true,1,0,0)); p.TickBossActorVisuals(0f);
            var old = p.bossActorVisuals[5]; var body = old.body; var head = old.overhead;
            p.enemyStates[5] = null; p.TickBossActorVisuals(0f);
            Check(!old.active && old.body == null && old.overhead == null && body.despawned == 1 && head.destroyed == 1,
                "bound key loses actor, effects released");
            Check(p.bossActorVisuals.ContainsKey(5) && old.sequence == 11 && p.bossActorVisualDropped == 0, "extant key retains inactive watermark");
            p.enemyStates[5] = new EnemyState {actor=NewBro()}; p.HandleBossActorVisual(P(5,10,true,1,0,0)); p.TickBossActorVisuals(0f);
            Check(old.body == null && p.bossActorVisualReceived == 1, "old packet cannot reanimate retained id");
            p.enemyStates.Remove(5); p.TickBossActorVisuals(0f);
            Check(!p.bossActorVisuals.ContainsKey(5), "missing key purges watermark");
            p.HandleBossActorVisual(P(5,1,true,1,0,0)); p.enemyStates[5] = new EnemyState {actor=new AIActor()}; p.TickBossActorVisuals(0f);
            Check(p.bossActorVisuals[5].actorBound && p.bossActorVisuals[5].body == null, "non-Bro actor bound without spawning");
            p.enemyStates.Remove(5); p.TickBossActorVisuals(0f); Check(!p.bossActorVisuals.ContainsKey(5), "non-Bro remove cleans binding");
            a = NewBro(); a.bro.enrageVfx.sprite = null;
            p.enemyStates[6] = new EnemyState {actor=a}; p.HandleBossActorVisual(P(6,1,true,0,0,0)); p.TickBossActorVisuals(0f);
            Check(SpawnManager.last.destroyed == 1 && p.bossActorVisuals[6].body == null, "sprite-less spawn destroyed");
            a.bro.enrageVfx.sprite = new tk2dBaseSprite(); a.failEffect = true;
            p.HandleBossActorVisual(P(6,2,true,1,0,0)); SpawnManager.failDespawn=true; p.TickBossActorVisuals(0f); SpawnManager.failDespawn=false;
            Check(SpawnManager.last.destroyed == 1 && p.bossActorVisuals[6].body == null && !p.bossActorVisuals[6].active
                && p.logs[p.logs.Count-1] == "BOSS-ACTOR-VISUAL apply failed id=6 error=InvalidOperationException",
                "apply error releases body, fallback destroys failed despawn");
        }

        public static string[] RunReplayFixture()
        {
            HostCases(); ClientCases(); UnbindAndErrorCases();
            return new string[] { checks.ToString(), trace.Count.ToString(), string.Join("\n",trace.ToArray()) };
        }
    }
}
'@

$common = [string[]]@($constants,$wire,$wireFixture,$context,$stubs,$fixture)
function Run-Cases($assembly) {
    $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunReplayFixture').Invoke($null,$null)
}
$baseResult = @(Run-Cases (Compile ($common + $old)))
$assembly = Compile ($common + @($domain,$binding))
$liveResult = @(Run-Cases $assembly)
if ($baseResult.Count -ne 3 -or $liveResult.Count -ne 3 -or $baseResult[0] -cne $liveResult[0] -or
    $baseResult[1] -cne $liveResult[1] -or $baseResult[2] -cne $liveResult[2]) { throw 'Baseline/live replay trace mismatch' }

# The pre-existing wire runner writes MagicStub.cs and an executable. Run its
# unchanged test entry point here with the actual protocol constants and no files.
if ($assembly.GetType('BossActorVisualWireTests').GetMethod('Main').Invoke($null,$null) -ne 0) { throw 'Wire fixture failed' }

$controls = @(
    @('serial','domain','(int)(sequence - state.sequence) <= 0','sequence == state.sequence','duplicate, older and half-range serials ignored'),
    @('wrap','domain','if (++state.sequence == 0) state.sequence++;','state.sequence++;','host wrap skips zero'),
    @('tombstone','binding','if (IsEnemyTombstoned(id)) return;','','tombstone before allocation'),
    @('pending','domain','if (!state.actorBound && state.active) return false;','if (!state.actorBound && state.active) return true;','pending packet survives absent actor')
)
foreach ($c in $controls) {
    $d=$domain; $b=$binding; $which = if ($c[1] -eq 'domain') { $d } else { $b }
    if ([regex]::Matches($which,[regex]::Escape($c[2])).Count -ne 1) { throw "Missing mutation: $($c[0])" }
    if ($c[1] -eq 'domain') { $d=$d.Replace($c[2],$c[3]) } else { $b=$b.Replace($c[2],$c[3]) }
    $mutant = Compile ($common + @($d,$b))
    try { $null=Run-Cases $mutant; throw "Mutant survived: $($c[0])" }
    catch { if ($_.Exception.GetBaseException().Message -cne $c[4]) { throw } }
}
"PASS W13-10: baseline $baseline and current each passed $($liveResult[0]) checks; $($liveResult[1]) identical packet/log events; $($controls.Count) mutants rejected; C#5, in-memory VFX stand-ins."
