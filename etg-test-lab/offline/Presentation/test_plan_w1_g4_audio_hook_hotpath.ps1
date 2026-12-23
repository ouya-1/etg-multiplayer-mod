# Run in a fresh pwsh process. Compile the actual client branches and owner lookup,
# replacing Unity and native calls with deterministic in-memory doubles.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$src = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerAuthoredAudioCapture.cs')
$scriptAudio = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerEnemyScriptAudio.cs')
if (!$scriptAudio.Contains('CaptureAuthoredAudioEnemyOwner(actor, 3)')) { throw 'Script path changed' }
function Extract([string]$start, [string]$end) {
    $i = $src.IndexOf($start, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $start" }
    $j = $src.IndexOf($end, $i, [StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $end" }
    $src.Substring($i, $j - $i)
}
$flag = Extract 'private static readonly bool authoredAudioFastClient' ';'
$hook = Extract 'public static uint PostAuthoredAudio(' 'AuthoredAudioOrigin origin ='
$owner = Extract 'private struct AuthoredAudioEnemyOwner' 'private struct AuthoredAudioGunSource'
. (Join-Path $PSScriptRoot '../World/test_v8_c1_environment_attribution.ps1')
$world = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerWorld.cs')
$hooks = Get-Content -Raw -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerAllocHooks.cs')
$lookup = Get-C1Members $src @('CaptureAuthoredAudioEnemyOwner','TryGetUniqueAudioEnemy')
$native = Get-C1Members $src @('ProjectileAnimationCall','projectileAnimationCall','authoredAudioNativePlaybackDepth','AuthoredAudioBeginNativePlayback','AuthoredAudioEndNativePlayback','PostAuthoredAudioNative')
$lookup += Get-C1Members $world @('EnemyActorIdentity','enemyStatesByActor','TryGetEnemyStateByActor')
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
namespace AudioG4 {
public class UnityEngine { public class Object {} }
class tk2dSpriteAnimator : UnityEngine.Object {}
class AIActor : UnityEngine.Object { public object CompanionOwner { get; set; } }
class Transform {}
public class GameObject {}
static class Environment {
    public static int reads;
    public static string GetEnvironmentVariable(string key) {
        if (key != "ETGM_AUDIO_FAST") throw new Exception(key);
        reads++;
        return "1";
    }
}
static class AkSoundEngine {
    public static int posts;
    public static uint PostEvent(string name, GameObject emitter) { posts++; return 17; }
}
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin() {}
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    bool IsClient = true;
    $((Get-C1Members $hooks @('AuthoredAudioHookSampleCore','authoredAudioHookSample')) -join "`n")
    static bool quarantine = true;
    static bool IsQuarantinedAuthoredAudioSource(UnityEngine.Object source) {
        return quarantine;
    }
    class EnemyState {
        public AIActor actor;
        public ushort wireId;
        public int floor = 5;
        public string guid = "abc";
        public object authoredAudioLease = new object();
    }
    int hostFloorCounter = 5;
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    static int resolutions;
    static AIActor AuthoredAudioSourceActor(UnityEngine.Object source, int site,
        out Transform parent, out string slot) {
        resolutions++;
        parent = null;
        slot = null;
        return source as AIActor;
    }
    $flag;
    $owner
    $($lookup -join "`n")
    $($native -join "`n")
    $hook
        throw new Exception("Unexpected slow path");
    }
    static int passed;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception("FAIL: " + label);
        passed++;
    }
    public static string Run() {
        const int n = 100000;
        EtgMultiplayerPlugin p = Instance;
        AIActor actor = new AIActor();
        GameObject emitter = new GameObject();
        for (int i=0; i<n; i++)
            if (PostAuthoredAudio("test", emitter, actor, 3) != 0) throw new Exception("quarantine");
        Check(p.authoredAudioHookSample.Calls == n && p.authoredAudioHookSample.Ticks > 0 && AkSoundEngine.posts == 0, "quarantine counters");
        quarantine = false;
        Check(Environment.reads == 1, "startup");
        int before = Environment.reads;
        for (int i=0; i<n; i++) Environment.GetEnvironmentVariable("ETGM_AUDIO_FAST");
        int baseline = Environment.reads - before;
        before = Environment.reads;
        for (int i=0; i<n; i++) p.CaptureAuthoredAudioEnemyOwner(actor, 3);
        Check(resolutions == 0, "empty roster");
        EnemyState state = new EnemyState { actor = actor, wireId = 9 };
        p.enemyStates.Add(9, state);
        p.enemyStatesByActor.Add(actor, state);
        AuthoredAudioEnemyOwner o = p.CaptureAuthoredAudioEnemyOwner(actor, 3);
        Check(o.state == state && o.id == 9 && o.actor == actor && o.source == actor &&
            o.lease == state.authoredAudioLease && o.floor == 5 && o.guid == "abc" &&
            o.rosterCount == 1 && o.site == 3, "exact owner");
        EnemyState other = new EnemyState { actor = actor };
        p.enemyStates.Add(10, other);
        Check(p.CaptureAuthoredAudioEnemyOwner(actor, 3).state == null, "ambiguous");
        other.floor = 4;
        Check(p.CaptureAuthoredAudioEnemyOwner(actor, 3).state == state, "floor");
        state.actor = new AIActor();
        Check(p.CaptureAuthoredAudioEnemyOwner(actor, 3).state == null, "reassigned");
        state.actor = actor;
        p.enemyStates.Remove(10);
        // Restoration must preserve the previous thread-local value, not just clear it.
        projectileAnimationCall.consumed = true;
        for (int i=0; i<1000; i++) PostAuthoredAudio("test", emitter, actor, 3);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<n; i++) {
            if (PostAuthoredAudio("test", emitter, actor, 3) != 17 ||
                p.CaptureAuthoredAudioEnemyOwner(actor, 3).state != state) throw new Exception("hot path");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(Environment.reads == before && AkSoundEngine.posts == n+1000, "cached flag");
        Check(projectileAnimationCall.consumed && !projectileAnimationCall.active && authoredAudioNativePlaybackDepth == 0, "restored wrapper context");
        Check(bytes == 0, "allocated bytes: " + bytes);
        return "PASS " + passed + " failed 0; n=" + n + "; env reads (legacy loop -> client): " +
            baseline + " -> " + (Environment.reads-before) + "; client+lookup bytes=" + bytes;
    }
}
}
"@
[AudioG4.EtgMultiplayerPlugin]::Run()
