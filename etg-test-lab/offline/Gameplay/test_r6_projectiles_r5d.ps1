#requires -Version 7.0
param([switch]$PoolingOnly)
# Offline lifecycle probe. Extract actual map registration, native dispatch through physics,
# destruction, range, and prepared-hide code. Only unrelated presentation/engine calls are stubs.
$ErrorActionPreference = 'Stop'
# Exercise the actual pooling service plus the plugin's production call adapters.
$poolDir = Join-Path $PSScriptRoot '../../../src/Gameplay/Combat'
$poolSource = [IO.File]::ReadAllText((Join-Path $poolDir 'EtgMultiplayerProjectilePooling.cs'))
$projectiles = [IO.File]::ReadAllText((Join-Path $poolDir 'EtgMultiplayerProjectiles.cs'))
$start = $projectiles.IndexOf('        private readonly ProjectilePooling projectilePooling', [StringComparison]::Ordinal)
$end = $projectiles.IndexOf('        // End projectile pooling adapter.', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'Missing projectile pooling adapter' }
$adapter = $projectiles.Substring($start, $end-$start)
$life = [IO.File]::ReadAllText((Join-Path $poolDir 'EtgMultiplayerProjectileReplicaLifecycle.cs'))
if ($life -notmatch 'if\s*\(retired != null && !port\.TryReturnProjectileToPool\(retired\)\)\s*UnityEngine\.Object\.Destroy\(retired\.gameObject\);') { throw 'Lost refused-pool fallback' }
$poolProbe = @'
namespace UnityEngine { internal class MonoBehaviour { public bool enabled; } internal class Rigidbody2D { public bool simulated; } internal struct Vector3 { public float x; } }
namespace EtgMultiplayer {
    internal enum CoreDamageTypes { None, Fire }
    internal class PixelCollider { internal int CollisionLayerIgnoreOverride; }
    internal class SpeculativeRigidbody : MonoBehaviour { internal readonly List<PixelCollider> PixelColliders = new List<PixelCollider>(); }
    internal class Sprite { internal Vector3 scale; internal bool FlipX, FlipY; }
    internal class Projectile : MonoBehaviour {
        internal CoreDamageTypes damageTypes; internal float AdditionalScaleMultiplier;
        internal Sprite sprite = new Sprite(); internal bool IsReflectedBySword; internal int LastReflectedSlashId;
        internal object gameObject = new object(); internal SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
        internal readonly Rigidbody2D child = new Rigidbody2D();
        internal void GetComponentsInChildren<T>(bool all, List<T> output) where T : class { output.Add(child as T); }
    }
    internal static class SpawnManager {
        internal static int mode; internal static bool Despawn(object value) { if(mode < 0) throw new InvalidOperationException(); return mode > 0; }
    }
    internal sealed class EtgMultiplayerProjectilesState {
        internal readonly Dictionary<Projectile,uint> remoteProjectileIds = new Dictionary<Projectile,uint>();
        internal readonly Dictionary<uint,EtgMultiplayerPlugin.NetworkProjectile> remoteProjectiles = new Dictionary<uint,EtgMultiplayerPlugin.NetworkProjectile>();
        internal readonly List<Rigidbody2D> scratchProjectileRigidbodies = new List<Rigidbody2D>();
    }
    internal sealed class EtgMultiplayerPlugin {
        internal class NetworkProjectile { internal Projectile projectile; }
        class Endpoint { internal int closed; internal void Close() { closed++; } }
        class ClientReflectionPending { internal Endpoint endpoint; }
        readonly List<ClientReflectionPending> clientReflectionPending = new List<ClientReflectionPending>();
        readonly EtgMultiplayerProjectilesState projectilesState = new EtgMultiplayerProjectilesState();
        bool visualOnlyReplicas = true;
        string trace = "";
        void StopRemoteProjectilePresentation(Projectile p,bool terminal,byte bits) { if(terminal || bits != 0) throw new Exception("stop"); trace+="S"; }
        void RetireClientReflectionExecution(Projectile p) { trace+="R"; }
        void RetireMineFlayerTrail(uint id) { trace+="T"; }
        void ForgetMeduziProjectileVisual(uint id) { trace+="V"; }
        void RememberClientReflectionProjection(Projectile p,uint id) { trace+="P"; }
        // PRODUCT_ADAPTER
        static int n;
        static void Check(bool ok,string why) { if(!ok) throw new Exception(why); n++; }
        internal static int Exercise() {
            n=0;var a=new EtgMultiplayerPlugin();var b=new EtgMultiplayerPlugin();
            var p=new Projectile(); var old=new NetworkProjectile{projectile=p};
            a.projectilesState.remoteProjectileIds[p]=10; a.projectilesState.remoteProjectiles[10]=old;
            a.ForgetReusedProjectileIdentity(p,10);
            Check(a.trace=="S" && a.projectilesState.remoteProjectiles[10]==old, "same id");
            a.trace="";a.ForgetReusedProjectileIdentity(p,11);
            Check(a.trace=="SRTVP" && !a.projectilesState.remoteProjectileIds.ContainsKey(p) && !a.projectilesState.remoteProjectiles.ContainsKey(10),"same object/new id");
            var replacement=new Projectile();old.projectile=replacement;a.projectilesState.remoteProjectiles[11]=old;a.projectilesState.remoteProjectileIds[p]=11;
            a.trace="";a.ForgetReusedProjectileIdentity(p,12);
            Check(a.trace=="SR" && a.projectilesState.remoteProjectiles[11].projectile==replacement,"replacement belongs to another object");
            p.damageTypes=CoreDamageTypes.Fire;p.AdditionalScaleMultiplier=3;p.sprite.scale=new Vector3{x=2};p.sprite.FlipX=true;
            a.CapturePooledVisualBaseline(p);p.damageTypes=CoreDamageTypes.None;p.AdditionalScaleMultiplier=9;
            p.sprite.FlipX=false;p.sprite.FlipY=true;p.sprite.scale=new Vector3{x=6};a.CapturePooledVisualBaseline(p);
            var left=new PixelCollider{CollisionLayerIgnoreOverride=1}; var right=new PixelCollider{CollisionLayerIgnoreOverride=4};
            p.specRigidbody.PixelColliders.Add(left);p.specRigidbody.PixelColliders.Add(right);
            a.AddTrackedCollisionLayerIgnoreOverride(p,3);a.AddTrackedCollisionLayerIgnoreOverride(p,4);
            left.CollisionLayerIgnoreOverride|=8;right.CollisionLayerIgnoreOverride|=16;
            var disabled=new MonoBehaviour();var prefabDisabled=new MonoBehaviour();a.BeginDisabledComponentTracking(p).Add(disabled);
            b.RestoreReusedComponentState(p);
            Check(!disabled.enabled && left.CollisionLayerIgnoreOverride==15 && p.AdditionalScaleMultiplier==9,"isolated pool state");
            p.enabled=false;p.specRigidbody.enabled=false;p.child.simulated=false;p.IsReflectedBySword=true;p.LastReflectedSlashId=77;
            a.RestoreReusedComponentState(p);
            Check(left.CollisionLayerIgnoreOverride==9 && right.CollisionLayerIgnoreOverride==20,"remove only our accumulated collision delta");
            Check(disabled.enabled && !prefabDisabled.enabled && p.enabled && p.specRigidbody.enabled && p.child.simulated && a.projectilesState.scratchProjectileRigidbodies.Count==0,"restore components");
            Check(p.damageTypes==CoreDamageTypes.Fire && p.AdditionalScaleMultiplier==3 && p.sprite.scale.x==2 && p.sprite.FlipX && !p.sprite.FlipY && !p.IsReflectedBySword && p.LastReflectedSlashId==0,"restore visuals");
            p.AdditionalScaleMultiplier=7;a.RestoreReusedComponentState(p);Check(p.AdditionalScaleMultiplier==7,"baseline consumed once");
            SpawnManager.mode=0;Check(!a.TryReturnProjectileToPool(p),"refusal");
            SpawnManager.mode=-1;Check(!a.TryReturnProjectileToPool(p),"exception");
            SpawnManager.mode=1;Check(a.TryReturnProjectileToPool(p) && !a.TryReturnProjectileToPool(null),"accept / null");
            a.CapturePooledVisualBaseline(p);a.ForgetPooledProjectileState(p);p.AdditionalScaleMultiplier=11;a.RestorePooledVisualBaseline(p);Check(p.AdditionalScaleMultiplier==11,"forget state");
            var end=new Endpoint();a.clientReflectionPending.Add(new ClientReflectionPending{endpoint=end});
            a.clientReflectionPending.Add(new ClientReflectionPending());a.ClearPooledProjectileState();a.ClearPooledProjectileState();
            Check(end.closed==1 && a.clientReflectionPending.Count==0,"pending close once");
            return n;
        }
    }
    public static class W10PoolingProbe { public static int Main(){ Console.WriteLine("W10-11 C#5 pooling: {0} checks passed; destroy fallback verified in production source, native pool not run.", EtgMultiplayerPlugin.Exercise()); return 0; } }
}
'@
$probeDir = Join-Path ([IO.Path]::GetTempPath()) ('.w10-pool-' + [guid]::NewGuid().ToString('N'))
$probeCs = Join-Path $probeDir 'Pooling.cs'
$probeExe = Join-Path $probeDir 'Pooling.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$previousTmp,$previousTemp = $env:TMP,$env:TEMP
$null = New-Item -ItemType Directory -Path $probeDir
try {
    $env:TMP=$env:TEMP=$probeDir
    [IO.File]::WriteAllText($probeCs, $poolSource + [Environment]::NewLine + $poolProbe.Replace('// PRODUCT_ADAPTER', $adapter))
    & "$framework/csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 "/out:$probeExe" $probeCs
    if ($LASTEXITCODE) { throw "W10-11 C#5 compile failed: $LASTEXITCODE" }
    & $probeExe
    if ($LASTEXITCODE) { throw "W10-11 pooling failed: $LASTEXITCODE" }
} finally {
    $env:TMP,$env:TEMP=$previousTmp,$previousTemp
    [IO.File]::Delete($probeCs)
    [IO.File]::Delete($probeExe)
    [IO.Directory]::Delete($probeDir,$false)
}
if ($PoolingOnly) { return }
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
# Select exact methods/fields from their current owners; keep the service-port
# and plug-in-state receivers in all exercised production code.
function Owner($source, [string]$type) {
    $syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot()
    $nodes = @($syntax.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type
    })
    if ($nodes.Count -ne 1) { throw "Expected one owner $type; found $($nodes.Count)" }
    $nodes[0]
}
function CombatOwner([string]$file, [string]$name) {
    Owner ([IO.File]::ReadAllText((Join-Path $poolDir "EtgMultiplayer$file.cs"))) $name
}
function Member($type, [string]$name) {
    $match = @($type.Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
    })
    if ($match.Count -ne 1) { throw "Expected one $($type.Identifier.ValueText).$name; found $($match.Count)" }
    $match[0]
}
function Project([string]$text) {
    # Substitute only namespaces and fixture type aliases, never member receivers.
    $text.Replace('EtgMultiplayerPlugin.', 'Probe.').Replace('EtgMultiplayerPlugin owner', 'Probe owner').Replace(
        'UnityEngine.', '').Replace('EtgMultiplayer.', '').Replace('BirthHost host', 'ProjectileBirthHost host')
}
function Members($type, [string[]]$names) {
    ($names | ForEach-Object { Project ((Member $type $_).ToString()) }) -join [Environment]::NewLine
}
$native = CombatOwner ProjectileNativeCapture EtgMultiplayerPlugin
$root = Owner $projectiles EtgMultiplayerPlugin
$state = CombatOwner ProjectilesState EtgMultiplayerProjectilesState
$birth = CombatOwner ProjectileBirthRuntime ProjectileBirthGroupFlow
$birthHost = CombatOwner EnemyProjectileSpeed ProjectileBirthHost
$birthForward = CombatOwner EnemyProjectileSpeed EtgMultiplayerPlugin
$adapterSource = [IO.File]::ReadAllText((Join-Path $poolDir '../ItemsAndOther/Enemies/EtgMultiplayerBeholsterCharge.cs'))
$portOwner = Owner $adapterSource ProjectileLifecyclePort
$lifecycle = Owner $life ProjectileReplicaLifecycle
$members = (Members $root @('ReplicaRangeOverride','PreparedHideState','projectilesState')) + [Environment]::NewLine +
    (Members $native @('RestoreProjectileRange','ExtendReplicaRange','NetworkProjectilePoolBoundary','NetworkProjectileReused',
        'WatchProjectile','NetworkProjectileDestroyedHandler','OnNetworkProjectileDestroyed')) + [Environment]::NewLine +
    (Members $birthForward @('ApplyPreparedHide','RestorePreparedDestroyedState'))
$stateMembers = Members $state @('replicaRangeOverrides','watchedProjectiles','cachedOnNetworkProjectileDestroyed',
    'remoteProjectiles','remoteProjectileIds','preparedProjectiles','preparedProjectileIds','removedProjectileIds',
    'preparedHideStates','preparedHidePool','scratchProjectileBehaviours','scratchProjectileRenderers',
    'scratchProjectileColliders','scratchProjectileRigidbodies','hostProjectileIds','unresolvedEnemyProjectiles','projectileCreationFailures')
$birthMembers = Members $birth @('ApplyPreparedHide','RestorePreparedDestroyedState','AbandonPreparedHideState',
    'RestorePreparedHideColliders','RestorePreparedHideRenderers','ReturnPreparedHideState')
$birthPortMembers = Members $birthHost @('owner','ProjectileBirthHost','State','StopPresentation','RestoreReused')
$portMembers = Members $portOwner @('owner','ProjectileLifecyclePort','State','WatchProjectile','ExtendReplicaRange',
    'BeginDisabledComponentTracking','ApplyPreparedHide','AddTrackedCollisionLayerIgnoreOverride',
    'RememberClientReflectionProjection','RestoreProjectileRange','LogBoth','spawningRemoteProjectileReplica',
    'auditNoReplicaProjectile','auditNoReplicaRender','auditNoReplicaAnimator','auditNoReplicaRigidbody','auditLogged')
$portMembers = $portMembers.Replace('ProjectileLifecyclePort(', 'Port(')
$borrowCurrent = Members $lifecycle @('ReplicaBorrowCurrent')
$core = (Member $lifecycle 'CreateRemoteProjectileCore').Body.ToString()
function Span([string]$start,[string]$end) {
    $a = $core.IndexOf($start,[StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing spawn anchor $start" }
    $b = $core.IndexOf($end,$a + $start.Length,[StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing spawn terminator $end" }
    Project ($core.Substring($a,$b-$a))
}
$locals = Span 'uint spawnId' 'try'
$register = Span 'state.projectile = projectile;' 'if (!corpse && Port.IsTrapOwner'
$dispatch = Span 'port.WatchProjectile(projectile);' '// #13:'
$failure = Span 'port.State.projectileCreationFailures++;' 'port.RestoreProjectileRange(state.projectile);'
$fixture = @"
using System;
using System.Collections.Generic;
using System.Reflection;
class Probe {
    internal sealed class EtgMultiplayerProjectilesState {
        $stateMembers
        public readonly Ledger birthGroupLedger = new Ledger();
        public readonly CaptureLedger captureLedger = new CaptureLedger();
    }
    struct ProjectileBirthHost { $birthPortMembers }
    static class ProjectileBirthGroupFlow { $birthMembers }
    internal struct Port { $portMembers }
    $borrowCurrent
    $members
    static Probe Instance;
    static int checks;
    static void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
    static class Time { public static float unscaledTime; }
    static class DrawSmoothing { public static void Clear(Projectile p) {} }
    internal class Ledger { public void NotePrepareFailed(uint key, uint id, float t) {} }
    internal class CaptureLedger { public void RecordPrepareFailure() {} }
    int spawningRemoteProjectileReplica;
    static bool auditNoReplicaProjectile, auditNoReplicaRender, auditNoReplicaAnimator, auditNoReplicaRigidbody, auditLogged;
    HashSet<Projectile> playerShotRangeOverrides = new HashSet<Projectile>();
    HashSet<Projectile> firedShotSources = new HashSet<Projectile>();
    HashSet<uint> localProjectileContacts = new HashSet<uint>();
    void StopRemoteProjectilePresentation(uint id, Projectile p, bool native) {}
    static void ForgetShadowProjectile(Projectile p) {}
    // No Site7 audio borrow in this projectile lifecycle fixture.
    void ProjectileAudioRetire(Projectile p) {}
    void ProjectileAudioDestroyGrace(Projectile p) {}
    void RetireProjectileReflectionLease(Projectile p) {}
    void RetireHostProjectileReflection(Projectile p, bool flag) {}
    // This pool fixture owns no player-shot or detached-trail registrations.
    void ForgetDestroyedPlayerShot(Projectile p) {}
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
    void StartRemoteProjectilePresentation(Port port, Projectile p) { p.presentations++; }
    List<MonoBehaviour> BeginDisabledComponentTracking(Projectile p) { p.tracking++; return null; }
    void AddTrackedCollisionLayerIgnoreOverride(Projectile p, int mask) {}
    void LogBoth(string s) {}
    enum CollisionLayer { HighObstacle, LowObstacle, EnemyCollider, EnemyHitBox, PlayerHitBox }
    static class CollisionMask {
        public static int LayerToMask(CollisionLayer a) { return 0; }
        public static int LayerToMask(CollisionLayer a, CollisionLayer b, CollisionLayer c, CollisionLayer d) { return 0; }
    }
    internal class NetworkProjectile { public uint id=7, birthGroupKey, replicaGeneration; public Projectile projectile; public object loopBlocked; public byte terminalEffects; }
    public class MonoBehaviour { public bool enabled; }
    internal class Renderer : MonoBehaviour {}
    internal class Collider : MonoBehaviour {}
    class tk2dBaseSprite : MonoBehaviour {}
    class tk2dSpriteAnimator : MonoBehaviour {}
    internal class Rigidbody2D { public bool simulated; }
    public struct Vector2 { public static Vector2 zero; }
    public class SpeculativeRigidbody : MonoBehaviour {
        public bool CollideWithTileMap;
        public Vector2 Velocity;
        public int resets;
        public void Reinitialize() { resets++; }
    }
    internal class GameObject { public void GetComponentsInChildren<T>(bool all, List<T> output) { output.Clear(); } }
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
                Instance.projectilesState.removedProjectileIds.Clear();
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
        this.staged = prepare;
        Projectile projectile = p;
        bool deferredReplicaInit = true, liveOwner = false;
        int spawnPosition = 0;
        Port port = new Port(this);
        bool staged = prepare;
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
        Check(projectilesState.remoteProjectiles.Count == 0 && projectilesState.remoteProjectileIds.Count == 0 &&
              projectilesState.preparedProjectiles.Count == 0 && projectilesState.preparedProjectileIds.Count == 0, "leaked mapping");
        Check(projectilesState.preparedHideStates.Count == 0 && projectilesState.watchedProjectiles.Count == 0 &&
              p.OnDestruction == null && spawningRemoteProjectileReplica == 0, "hide/watch leak");
        Check(projectilesState.replicaRangeOverrides.Count == 0 && p.baseData.range == 17, "range leaked");
        projectilesState.removedProjectileIds.Clear();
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
            if (mode != Event.Despawn) Check(projectilesState.removedProjectileIds.Contains(state.id) != prepare, "tombstone policy");
            Clean();
            p.mode = Event.Normal;
            p.enabled = false;
            p.starts = p.tracking = p.presentations = 0;
            Check(Borrow(prepare), "clean reuse");
        }
        Check(p.starts == 1 && p.tracking == 1 && p.baseData.range == 10000, "fresh initialization");
        Check(prepare ? projectilesState.preparedProjectiles[state.id] == state && projectilesState.preparedProjectileIds[p] == state.id &&
              projectilesState.preparedHideStates[state.id].projectile == p && !p.specRigidbody.enabled && p.presentations == 0 :
              projectilesState.remoteProjectiles[state.id] == state && projectilesState.remoteProjectileIds[p] == state.id &&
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
