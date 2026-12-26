#requires -Version 7.0
# In-memory C# 5 fixture: real plugin members, no Unity, game, network or build directory.
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
function Read-Plugin([string]$name, $owner = 'EtgMultiplayerPlugin') {
    $code = [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf $src "EtgMultiplayer$name.cs"))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code)
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $owner }
}
function Pick($type, [string[]]$names) {
    foreach ($name in $names) {
        $match = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        })
        if ($match.Count -ne 1) { throw "Missing or ambiguous member: $name" }
        $match[0].ToString()
    }
}
$world = Read-Plugin ProjectileNativeCapture
$lifecycle = Read-Plugin ProjectileReplicaLifecycle ProjectileReplicaLifecycle
$birth = Read-Plugin ProjectileBirthRuntime ProjectileBirthGroupFlow
$shots = Read-Plugin PlayerShots
$motion = [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf $src 'EtgMultiplayerProjectileMotion.cs'))
$members = @(
    Pick (Read-Plugin Projectiles) @('ReplicaRangeOverride','RemoteProjectileExtrapolationLimit')
    Pick (Read-Plugin ProjectilesState EtgMultiplayerProjectilesState) @('replicaRangeOverrides',
        'watchedProjectiles','cachedOnNetworkProjectileDestroyed')
    Pick $world @('RestoreProjectileRange','ExtendReplicaRange','NetworkProjectilePoolBoundary',
        'NetworkProjectileReused','WatchProjectile','NetworkProjectileDestroyedHandler')
    'struct Port {'
    Pick ((Read-Plugin BeholsterCharge).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileLifecyclePort' }) @(
        'owner','RemoteProjectileExtrapolationLimit','spawningRemoteProjectileReplica','RestoreProjectileRange',
        'ExtendReplicaRange','NetworkProjectileReused','WatchProjectile')
    'internal Port(EtgMultiplayerPlugin plugin) { owner = plugin; } } static class BirthHost {'
    Pick ((Read-Plugin EnemyProjectileSpeed).Members | Where-Object { $_.Identifier.ValueText -ceq 'ProjectileBirthHost' }) 'ExtrapolationLimit'
    '}'
    Pick (Read-Plugin PlayerMeshes) @('WeaponOwnerForSlot','RemoteSecondarySample','RemoteWeaponDescriptor',
        'WeaponDescriptorOriginCurrent','DescriptorFor')
    Pick (Read-Plugin Weapons) @('WeaponDescriptorKindGun','FlagFireCaptured','FlagFinalPool','FlagCriticalPool')
    Pick (Read-Plugin WeaponsState EtgMultiplayerWeaponsState) 'remoteGunDescriptors'
    Pick (Read-Plugin PlayerShotProduction PlayerShotProductionFlow) @('ShotCaptureCore','shotCapture')
    Pick $shots @('playerShotRangeOverrides','UncapPlayerShotRange','RemoteCasingTrigger','CaptureCasingTrigger',
        'CasingTriggerCurrent','CasingHands','casingTriggers','lastCasingTime','lastCasingPosition',
        'RemoteCasingVolleyWindow','RemoteCasingVolleyRadiusSqr','SpawnRemoteFireCasing','RemoteCasingRoutine',
        'remoteCasingVolleys','remoteCasingRetiredSkips','remoteCasingsSpawned','TakeRemoteCasingLog',
        'remoteCasingLogs','remoteCasingLogAt','RemoteCasingLogSeconds','RemoteCasingLogLimit',
        'SpawnTeammateTrailZone','TeammateTrailZoneSkip','TakeTeammateTrailZoneLog','TeammateTrailZoneLogLimit',
        'teammateTrailZoneLogs','teammateTrailZoneLogTruncated','teammateTrailZonesSpawned',
        'CaptureLocalPlayerShot','TakeShotDropLog','WriteShotDropLog','shotDropLogAt','shotDropLogSuppressed')
) -join [Environment]::NewLine

# Keep the original relative order of cleanup, registration, override and native dispatch.
$create = $lifecycle.Members | Where-Object { $_.Identifier.ValueText -ceq 'CreateRemoteProjectileCore' }
$init = @($create.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] } |
    ForEach-Object { $_.Block.Statements } | Where-Object {
        $_.ToString() -match '^(port\.(RestoreProjectileRange|ExtendReplicaRange|WatchProjectile)\(|if \(!?deferredReplicaInit\))'
    } | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
if ($init -notmatch '(?s)port\.RestoreProjectileRange\(projectile\).*Port\.NetworkProjectileReused\(projectile\).*port\.WatchProjectile\(projectile\).*port\.ExtendReplicaRange\(projectile\).*projectile\.OnSpawned\(\)') { throw 'Missing or reordered replica initialization' }
$destroy = $world.Members | Where-Object { $_.Identifier.ValueText -ceq 'OnNetworkProjectileDestroyed' }
# Include the full cleanup prefix through the event detach, even if earlier cleanup grows.
$unwatch = $(foreach ($statement in $destroy.Body.Statements) {
    $statement.ToString()
    if ($statement.ToString() -match 'projectile\.OnDestruction\s*-=') { break }
}) -join [Environment]::NewLine
if ($unwatch -notmatch 'projectile\.OnDestruction\s*-=') { throw 'Missing replica watcher detach' }

function Sample-Probes($type, [int]$expected) {
    $calls = @($type.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.Name.Identifier.ValueText -ceq 'SampleTarget'
    })
    if ($calls.Count -ne $expected) { throw "Expected $expected SampleTarget calls; found $($calls.Count)" }
    foreach ($call in $calls) {
        if ($call.ArgumentList.Arguments[0].RefKindKeyword.ValueText -cne 'ref') { throw "Motion copied: $call" }
        'Check(' + $call.ToString() + ' == SourceSampleClock.ModeHold, "empty motion");'
    }
}
$samples = @((Sample-Probes $lifecycle 2); (Sample-Probes $birth 1); (Sample-Probes $shots 1)) -join [Environment]::NewLine

$fixture = @"
$motion
namespace EtgMultiplayer {
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
public class EtgMultiplayerPlugin {
    $members

    static EtgMultiplayerPlugin Instance;
    EtgMultiplayerPlugin projectilesState { get { return this; } }
    EtgMultiplayerPlugin weaponsState { get { return this; } }
    static int checks;
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); checks++; }
    static class Time { public static float unscaledTime; public static int frameCount; }
    bool verboseLogs;
    int lines;
    void LogBoth(string text) { lines++; }

    public class ProjectileData { public float range = 17; }
    public class Projectile {
        public ProjectileData baseData = new ProjectileData();
        public bool SkipDistanceElapsedCheck, enabled = true;
        public Action<Projectile> OnDestruction;
        public Action duringStart;
        public void OnSpawned() { NetworkProjectilePoolBoundary(this, MethodBase.GetCurrentMethod()); Start(); }
        public void OnDespawned() { NetworkProjectilePoolBoundary(this, MethodBase.GetCurrentMethod()); }
        public void Start() { if (duringStart != null) duringStart(); }
    }
    int spawningRemoteProjectileReplica, destroyed;
    HashSet<Projectile> firedShotSources = new HashSet<Projectile>(), unresolvedEnemyProjectiles = new HashSet<Projectile>();
    Dictionary<Projectile,uint> hostProjectileIds = new Dictionary<Projectile,uint>();
    static void ForgetShadowProjectile(Projectile p) { }
    void ProjectileAudioRetire(Projectile projectile) { }
    void ProjectileAudioDestroyGrace(Projectile projectile) { }
    void RetireProjectileReflectionLease(Projectile p) { }
    void RetireHostProjectileReflection(Projectile p, bool flag) { }
    void ForgetLocalPlayerShot(Projectile p, bool flag) { }
    void ForgetReusedPlayerMeshes(Projectile p) { }
    void RemoveHostProjectile(uint id) { }
    void SeedReplicaSubclassState(object state, Projectile p, Vector3 pos, bool owner) { }
    void OnNetworkProjectileDestroyed(Projectile projectile) {
        $unwatch
        destroyed++;
    }
    void Borrow(Projectile projectile, bool deferredReplicaInit) {
        var port = new Port(this);
        object state = null; Vector3 spawnPosition = new Vector3(); bool liveOwner = false;
        $init
    }
    void Lifetimes() {
        var p = new Projectile();
        var old = p.baseData;
        UncapPlayerShotRange(p); ExtendReplicaRange(p, false); WatchProjectile(p);
        p.baseData = new ProjectileData { range = 31 };
        var other = new Projectile();
        Borrow(other, false); UncapPlayerShotRange(other);
        p.duringStart = delegate {
            Check(!p.SkipDistanceElapsedCheck && old.range == 17 && p.baseData.range == 10000, "old vs new borrow");
            Check(watchedProjectiles.Contains(p) && p.OnDestruction.GetInvocationList().Length == 1, "watch during Start");
            other.OnSpawned();
            Check(!other.SkipDistanceElapsedCheck && other.baseData.range == 17 && other.OnDestruction == null, "nested other");
            p.OnDestruction(p);
        };
        Borrow(p, true);
        Check(destroyed == 1 && p.OnDestruction == null && !watchedProjectiles.Contains(p), "destroy during Start");
        Check(p.baseData.range == 31 && spawningRemoteProjectileReplica == 0, "range after destroy");
        p.duringStart = delegate { p.duringStart = null; p.OnSpawned(); };
        Borrow(p, true);
        Check(p.OnDestruction == null && p.baseData.range == 31, "same object reentry consumes only once");
        p.duringStart = p.OnDespawned;
        Borrow(p, true);
        Check(p.OnDestruction == null && p.baseData.range == 31 && replicaRangeOverrides.Count == 0, "nested despawn");
    }

    const int MaxPeers = 3;
    const ushort NoRemoteGun = ushort.MaxValue;
    internal struct Vector2 {
        public float x;
        public float sqrMagnitude { get { return x*x; } }
        public static implicit operator Vector2(Vector3 v) { return new Vector2 { x = v.x }; }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2 { x = a.x-b.x }; }
    }
    internal struct Vector3 { public float x, y; }
    internal class Peer { public int assignedSlot = 1; public uint originBinding = 3; public ushort remoteGunId = 7, remoteOperationId = 1; }
    class PlayerShotOwnerLease { public int slot = 1, floor = 1; public uint binding = 3; public Peer owner = new Peer(); }
    readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
    bool sessionStarted = true, IsClient;
    int myFloor = 1, hostFloorCounter = 1;
    uint sessionEpoch = 2;
    Guid wireSessionId = Guid.NewGuid();
    struct RemoteGunVisual { public GameObject go; public ushort gunId; }
    Dictionary<int,RemoteGunVisual> remoteGunVisuals = new Dictionary<int,RemoteGunVisual>(), remoteSecondaryGunVisuals = new Dictionary<int,RemoteGunVisual>();
    Dictionary<int,RemoteSecondarySample> remoteSecondarySamples = new Dictionary<int,RemoteSecondarySample>();
    Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();
    bool PlayerShotOwnerCurrent(PlayerShotOwnerLease owner) { return true; }
    ushort FromWireGunId(ushort id) { return id; }
    class Frame {
        public int owner = 1; public uint id; public ushort template;
        public Vector3 position, velocity; public float angle;
        public SourceSampleClock clock; public ProjectileMotionHistory motion;
    }
    class PlayerShot : Frame {
        public Frame frame = new Frame();
        public PlayerShotOwnerLease ownerLease = new PlayerShotOwnerLease();
        public GameObject trailZonePrefab = new GameObject(); public int trailZoneSpawns;
    }
    class Gun {
        public GameObject shellCasing = new GameObject();
        public int shellsToLaunchOnFire = 1, shellCasingOnFireFrameDelay = 2; public string shootAnimation;
    }
    class Map {
        public int lookups;
        public Gun ShadowGun(ushort id) { lookups++; return id == 9 ? null : new Gun(); }
    }
    Map pickupWireMap = new Map();
    float RemoteGunClipFps(Gun gun, string clip, out bool fallback) { fallback = false; return 15; }
    class WaitForSeconds { public WaitForSeconds(float seconds) { } }
    Queue<IEnumerator> waiting = new Queue<IEnumerator>();
    void StartCoroutine(IEnumerator routine) { Check(routine.MoveNext(), "expected delay"); waiting.Enqueue(routine); }
    bool RemoteCasingWorldPosition(int slot, ushort gun, string socket, float angle, out Vector3 pos, out string source, out bool fallback, bool? second) {
        pos = new Vector3(); source = socket; fallback = false; return true;
    }
    void SpawnRemoteShellCasing(GameObject prefab, Vector3 pos, float angle) { remoteCasingsSpawned++; }
    void Casings() {
        var shot = new PlayerShot();
        Peer body = remotePlayers[1] = shot.ownerLease.owner;
        remoteGunDescriptors[1] = new RemoteWeaponDescriptor {
            present=true, kind=WeaponDescriptorKindGun, owner=body, originBinding=body.originBinding,
            wireSession=wireSessionId, epoch=sessionEpoch, floor=hostFloorCounter,
            equipmentRevision=2, gunId=7, secondaryFlags=1, secondaryGunId=8 };
        remoteSecondarySamples[1] = new RemoteSecondarySample {
            present=true, operationId=1, owner=body, binding=body.originBinding, wire=wireSessionId,
            epoch=sessionEpoch, floor=hostFloorCounter, versioned=true, equipmentRevision=2, gunId=8 };
        Time.unscaledTime = 10;
        shot.frame.template = 7; SpawnRemoteFireCasing(shot);
        shot.frame.template = 8; SpawnRemoteFireCasing(shot);
        int second = 1 + MaxPeers + 1;
        var main = casingTriggers[1]; var off = casingTriggers[second];
        Time.unscaledTime += 0.01f;
        shot.frame.position.x = 9;
        shot.frame.template = 9; SpawnRemoteFireCasing(shot); // no config
        shot.frame.template = 10; SpawnRemoteFireCasing(shot); // has config, but neither hand
        Check(pickupWireMap.lookups == 2 && waiting.Count == 2, "reject before config");
        Check(CasingTriggerCurrent(main) && CasingTriggerCurrent(off), "both generations preserved");
        Check(lastCasingTime[1] == 10 && lastCasingTime[second] == 10 && lastCasingPosition[1].x == 0 && lastCasingPosition[second].x == 0, "volley unchanged");
        shot.frame.position.x = 0; shot.frame.template = 7; SpawnRemoteFireCasing(shot);
        Check(waiting.Count == 2 && remoteCasingVolleys == 2, "pellet still grouped");
        while (waiting.Count > 0) Check(!waiting.Dequeue().MoveNext(), "resume");
        Check(remoteCasingsSpawned == 2, "both valid delays complete");
    }

    class GameObject {
        public int reads;
        public string name { get { reads++; return "test"; } }
        public T GetComponent<T>() where T : new() { return new T(); }
    }
    class ProjectileTrailDamageZone { public float damageToDeal; public bool AppliesFire; }
    class Quaternion { public static Quaternion identity; }
    static class SpawnManager {
        public static GameObject SpawnVFX(GameObject prefab, Vector3 pos, Quaternion rot, bool flag) { return prefab; }
        public static void Despawn(GameObject zone) { }
    }
    class ProbeError : Exception {
        public int reads;
        public override string Message { get { reads++; return "fixture"; } }
    }
    ProbeError errorProbe = new ProbeError();
    class PlayerShotProductionContext { }
    bool BeginPlayerShotCapture(Projectile p, out PlayerShotProductionContext context) { context = null; return shotCapture.TryEnter(1); }
    void CapturePlayerShotNative(Projectile p, PlayerShotProductionContext context) { throw errorProbe; }
    void Logs() {
        var shot = new PlayerShot();
        var pos = new Vector3();
        SpawnTeammateTrailZone(shot, pos); CaptureLocalPlayerShot(null);
        Check(!shotCapture.Active, "capture left busy after exception");
        Check(lines == 0 && errorProbe.reads == 0 && shot.trailZonePrefab.reads == 0 && shot.trailZoneSpawns == 1, "quiet");
        verboseLogs = true;
        CaptureLocalPlayerShot(null); CaptureLocalPlayerShot(null);
        Check(errorProbe.reads == 1 && shotDropLogSuppressed == 1 && lines == 1, "exception read only when due");
        for (int i = 0; i < 10; i++) TeammateTrailZoneSkip(shot, "no-modifier", "");
        Check(teammateTrailZoneLogs == 2, "sample skips");
        teammateTrailZoneLogs = TeammateTrailZoneLogLimit - 1;
        SpawnTeammateTrailZone(shot, pos); SpawnTeammateTrailZone(shot, pos); SpawnTeammateTrailZone(shot, pos);
        Check(shot.trailZonePrefab.reads == 1 && teammateTrailZoneLogTruncated && lines == 5, "bounded formatting");
        Check(shot.trailZoneSpawns == 4 && teammateTrailZonesFailed == 0, "logging never gates visuals");
    }
    void Samples(bool terminal) {
        var state = new Frame(); var shot = new PlayerShot();
        float x, y, z, spawnX, spawnY, spawnZ;
        $samples
    }
    public static int Run() {
        Instance = new EtgMultiplayerPlugin(); checks = 0;
        Instance.Lifetimes(); Instance.Casings(); Instance.Logs();
        Instance.Samples(false); Instance.Samples(true);
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"R4_SHOTS_PROJECTILES checks=$count failures=0 watcher=preserved casings=2 logGuards=pass refCalls=4 native=false"
