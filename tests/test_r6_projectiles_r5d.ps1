#requires -Version 7.0
# Offline lifecycle probe. Extract actual map registration, native dispatch through physics,
# destruction, range, and prepared-hide code. Only unrelated presentation/engine calls are stubs.
$ErrorActionPreference = 'Stop'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$source = & (Join-Path $PSScriptRoot '../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../src') -Domain Projectiles
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
$plugin = $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
function Member([string]$name) {
    $match = @($plugin.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($match.Count -ne 1) { throw "Missing or ambiguous member $name" }
    $match[0]
}
$members = @(
    foreach ($name in @('ReplicaRangeOverride','replicaRangeOverrides','RestoreProjectileRange','ExtendReplicaRange',
        'NetworkProjectilePoolBoundary','NetworkProjectileReused','watchedProjectiles','WatchProjectile',
        'NetworkProjectileDestroyedHandler','cachedOnNetworkProjectileDestroyed','OnNetworkProjectileDestroyed',
        'ReplicaBorrowCurrent','remoteProjectiles','remoteProjectileIds','preparedProjectiles','preparedProjectileIds',
        'removedProjectileIds','PreparedHideState','preparedHideStates','preparedHidePool','ApplyPreparedHide',
        'RestorePreparedDestroyedState','AbandonPreparedHideState','RestorePreparedHideColliders',
        'RestorePreparedHideRenderers','ReturnPreparedHideState','scratchProjectileBehaviours',
        'scratchProjectileRenderers','scratchProjectileColliders','scratchProjectileRigidbodies')) {
        (Member $name).ToString()
    }
) -join [Environment]::NewLine
$core = (Member 'CreateRemoteProjectileCore').Body.ToString()
function Span([string]$start,[string]$end) {
    $a = $core.IndexOf($start,[StringComparison]::Ordinal)
    $b = $core.IndexOf($end,$a,[StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -le $a) { throw "Missing spawn span $start ... $end" }
    $core.Substring($a,$b-$a)
}
$locals = Span 'uint spawnId' 'try'
$register = Span 'state.projectile = projectile;' 'if (!corpse && IsTrapOwner'
$dispatch = Span 'WatchProjectile(projectile);' '// #13:'
$failure = Span 'projectileCreationFailures++;' 'RestoreProjectileRange(state.projectile);'
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
class Probe {
    $members
    static Probe Instance;
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    static class Time { public static float unscaledTime; }
    static class DrawSmoothing { public static void Clear(Projectile p) {} }
    class Ledger { public void NotePrepareFailed(uint key, uint id, float t) {} }
    Ledger birthGroupLedger = new Ledger();
    int birthGroupPrepareFailures, spawningRemoteProjectileReplica, projectileCreationFailures;
    bool auditNoReplicaProjectile, auditNoReplicaRender, auditNoReplicaAnimator, auditNoReplicaRigidbody, auditLogged;
    HashSet<Projectile> playerShotRangeOverrides = new HashSet<Projectile>();
    HashSet<Projectile> firedShotSources = new HashSet<Projectile>(), unresolvedEnemyProjectiles = new HashSet<Projectile>();
    HashSet<uint> localProjectileContacts = new HashSet<uint>();
    Dictionary<Projectile,uint> hostProjectileIds = new Dictionary<Projectile,uint>();
    static void ForgetShadowProjectile(Projectile p) {}
    void RetireProjectileReflectionLease(Projectile p) {}
    void RetireHostProjectileReflection(Projectile p, bool flag) {}
    void ForgetLocalPlayerShot(Projectile p, bool flag = true) {}
    void ForgetReusedPlayerMeshes(Projectile p) {}
    void RemoveHostProjectile(uint id) {}
    void SeedReplicaSubclassState(NetworkProjectile state, Projectile p, int pos, bool owner) {}
    void QueueProjectileContact(uint id, bool early) { throw new Exception("unexpected contact"); }
    void RetireMineFlayerTrail(uint id) {}
    void ForgetMeduziProjectileVisual(uint id) {}
    void RetireMeduziArc(uint id, Projectile p) {}
    void RememberClientReflectionProjection(Projectile p, uint id) {}
    void StopRemoteProjectilePresentation(Projectile p, bool end, int fx, bool destroying = false) {}
    void RestoreReusedComponentState(Projectile p) {}
    void StartRemoteProjectilePresentation(Projectile p) { p.presentations++; }
    List<MonoBehaviour> BeginDisabledComponentTracking(Projectile p) { p.tracking++; return null; }
    void AddTrackedCollisionLayerIgnoreOverride(Projectile p, int mask) {}
    void LogBoth(string s) {}
    enum CollisionLayer { HighObstacle, LowObstacle, EnemyCollider, EnemyHitBox, PlayerHitBox }
    static class CollisionMask {
        public static int LayerToMask(CollisionLayer a) { return 0; }
        public static int LayerToMask(CollisionLayer a, CollisionLayer b, CollisionLayer c, CollisionLayer d) { return 0; }
    }
    class NetworkProjectile { public uint id=7, birthGroupKey, replicaGeneration; public Projectile projectile; public byte terminalEffects; }
    public class MonoBehaviour { public bool enabled; }
    class Renderer : MonoBehaviour {}
    class Collider : MonoBehaviour {}
    class tk2dBaseSprite : MonoBehaviour {}
    class tk2dSpriteAnimator : MonoBehaviour {}
    class Rigidbody2D { public bool simulated; }
    public struct Vector2 { public static Vector2 zero; }
    public class SpeculativeRigidbody : MonoBehaviour {
        public bool CollideWithTileMap;
        public Vector2 Velocity;
        public int resets;
        public void Reinitialize() { resets++; }
    }
    class GameObject { public void GetComponentsInChildren<T>(bool all, List<T> output) { output.Clear(); } }
    public class ProjectileData { public float range = 17; }
    public enum Event { Normal, Destroy, DestroyAtStart, Despawn, Reborrow, ReborrowThrow, Mask }
    static readonly MethodInfo spawn = typeof(Projectile).GetMethod("OnSpawned");
    static readonly MethodInfo despawn = typeof(Projectile).GetMethod("OnDespawned");
    public class Projectile : MonoBehaviour {
        public bool SkipDistanceElapsedCheck, collidesWithPlayer;
        public ProjectileData baseData = new ProjectileData();
        public Action<Projectile> OnDestruction;
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        public Event mode;
        public int starts, tracking, presentations;
        public void Retire() { enabled = false; OnDestruction(this); }
        public void OnDespawned() { NetworkProjectilePoolBoundary(this, despawn); }
        public void OnSpawned() {
            NetworkProjectilePoolBoundary(this, spawn);
            Check(baseData.range == 10000 && OnDestruction != null, "native entry");
            if (mode == Event.Destroy) { Retire(); return; }
            if (mode == Event.Despawn) { enabled = false; OnDespawned(); return; }
            if (mode == Event.Reborrow || mode == Event.ReborrowThrow) {
                bool fail = mode == Event.ReborrowThrow;
                Retire();
                Instance.removedProjectileIds.Clear();
                mode = Event.Normal;
                Check(Instance.Borrow(Instance.staged), "recursive borrow");
                if (fail) throw new InvalidOperationException("retired callback");
                return;
            }
            if (enabled) Start();
        }
        public void Start() { starts++; if (mode == Event.DestroyAtStart) Retire(); }
        public void UpdateCollisionMask() { if (mode == Event.Mask) Retire(); }
    }
    readonly Projectile p = new Projectile();
    readonly NetworkProjectile state = new NetworkProjectile();
    readonly GameObject go = new GameObject();
    bool staged;
    bool Borrow(bool prepare) {
        staged = prepare;
        Projectile projectile = p;
        bool deferredReplicaInit = true, liveOwner = false;
        int spawnPosition = 0;
        $locals
        RestoreProjectileRange(projectile);
        NetworkProjectileReused(projectile);
        $register
        try {
            $dispatch
            return true;
        } catch (InvalidOperationException) {
            $failure
            throw;
        }
    }
    void Clean() {
        Check(remoteProjectiles.Count == 0 && remoteProjectileIds.Count == 0 &&
              preparedProjectiles.Count == 0 && preparedProjectileIds.Count == 0, "leaked mapping");
        Check(preparedHideStates.Count == 0 && watchedProjectiles.Count == 0 &&
              p.OnDestruction == null && spawningRemoteProjectileReplica == 0, "hide/watch leak");
        Check(replicaRangeOverrides.Count == 0 && p.baseData.range == 17, "range leaked");
        removedProjectileIds.Clear();
    }
    void Cycle(bool prepare, Event mode) {
        p.starts = p.tracking = p.presentations = p.specRigidbody.resets = 0;
        p.specRigidbody.enabled = false;
        p.enabled = mode != Event.DestroyAtStart;
        p.mode = mode;
        Check(!Borrow(prepare), "retired spawn succeeded");
        bool replaced = mode == Event.Reborrow || mode == Event.ReborrowThrow;
        int expectedStarts = mode == Event.DestroyAtStart || mode == Event.Mask || replaced ? 1 : 0;
        Check(p.starts == expectedStarts, "fallback restarted retired object");
        if (!replaced) {
            Check(!p.specRigidbody.enabled && p.specRigidbody.resets == 0, "retired physics");
            if (mode != Event.Mask) Check(p.tracking == 0 && p.presentations == 0, "retired presentation");
            if (mode != Event.Despawn) Check(removedProjectileIds.Contains(state.id) != prepare, "tombstone policy");
            Clean();
            p.mode = Event.Normal;
            p.enabled = false;
            p.starts = p.tracking = p.presentations = 0;
            Check(Borrow(prepare), "clean reuse");
        }
        Check(p.starts == 1 && p.tracking == 1 && p.baseData.range == 10000, "fresh initialization");
        Check(prepare ? preparedProjectiles[state.id] == state && preparedProjectileIds[p] == state.id &&
              preparedHideStates[state.id].projectile == p && !p.specRigidbody.enabled && p.presentations == 0 :
              remoteProjectiles[state.id] == state && remoteProjectileIds[p] == state.id &&
              p.specRigidbody.enabled && p.specRigidbody.resets == 1 && p.presentations == 1, "fresh ownership");
        p.Retire();
        Clean();
    }
    void Batch() {
        for (int i=0; i<2; i++) {
            bool prepare = i != 0;
            Cycle(prepare, Event.Destroy);
            Cycle(prepare, Event.DestroyAtStart);
            Cycle(prepare, Event.Despawn);
            Cycle(prepare, Event.Reborrow);
        }
        Cycle(false, Event.Mask);
    }
    static void Run() {
        Instance = new Probe();
        Instance.Cycle(true, Event.ReborrowThrow);
        Instance.Cycle(false, Event.ReborrowThrow);
        for (int i=0; i<64; i++) Instance.Batch();
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i=0; i<1000; i++) Instance.Batch();
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, "warm allocation: " + bytes);
        Console.WriteLine("R6_PROJECTILES_R5D checks={0} failures=0 warmCycles=9000 warmBytes={1} mappings=0 hide=0 native=false", checks, bytes);
    }
    static int Main() {
        try { Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
"@
$fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-r6-projectiles-' + [guid]::NewGuid().ToString('N'))
$cs = Join-Path $dir 'Probe.cs'
$exe = Join-Path $dir 'Probe.exe'
$null = New-Item -ItemType Directory -Path $dir
try {
    [IO.File]::WriteAllText($cs,$fixture)
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 '/nowarn:0649,0414,0169' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs
    if ($LASTEXITCODE) { throw "R6 compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "R6 test failed: $LASTEXITCODE" }
} finally {
    [IO.File]::Delete($exe)
    [IO.File]::Delete($cs)
    [IO.Directory]::Delete($dir,$false)
}
