#requires -Version 7
# C5 / #2502. Run live C#5 projectile lifecycle code against inert engine ports.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
param([switch]$CheckBorrowMutation)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)

# Select current production declarations by owner and member, not the migration's file layout.
$owners = 'EtgMultiplayerPlugin','EtgMultiplayerProjectilesState','ProjectileLifecyclePort',
    'ProjectileBirthHost','ProjectileReplicaLifecycle','ProjectileBirthGroupFlow','ProjectileSnapshotRouter','ProjectileCorrectionRules'
$types = @{}
$rulesPath = $null
foreach ($item in Get-EtgmSourceFile (Join-Path $repo 'src')) {
    $source = [IO.File]::ReadAllText($item.FullName)
    if ($source -cnotmatch ('\b(?:class|struct)\s+(?:' + ($owners -join '|') + ')\b')) { continue }
    $root = [CSharpSyntaxTree]::ParseText($source, $options, $item.FullName).GetRoot()
    foreach ($node in $root.DescendantNodes()) {
        if ($node -is [TypeDeclarationSyntax] -and $owners -ccontains $node.Identifier.ValueText) {
            $name = $node.Identifier.ValueText
            if ($name -ceq 'ProjectileCorrectionRules') { $rulesPath = $item.FullName }
            if (!$types.ContainsKey($name)) { $types[$name] = [Collections.Generic.List[object]]::new() }
            $types[$name].Add($node)
        }
    }
}

function Get-ProductionNode([string]$owner, [string]$name) {
    $found = @(foreach ($type in $types[$owner]) {
        foreach ($node in $type.Members) {
            if ($node -is [FieldDeclarationSyntax]) {
                if ($node.Declaration.Variables.Identifier.ValueText -ccontains $name) { $node }
            } elseif ($node -is [MethodDeclarationSyntax] -or $node -is [ConstructorDeclarationSyntax] -or
                      $node -is [PropertyDeclarationSyntax] -or $node -is [BaseTypeDeclarationSyntax]) {
                if ($node.Identifier.ValueText -ceq $name) { $node }
            }
        }
    })
    if (!$found.Count -or ($name -ne 'NetworkProjectile' -and $found.Count -ne 1)) {
        throw "Missing or ambiguous C5 product member $owner.$name"
    }
    $found
}
function Get-ProductionText([string]$owner, [string[]]$members) {
    (@(foreach ($name in $members) { Get-ProductionNode $owner $name | ForEach-Object ToString }) -join [Environment]::NewLine)
}

# Assert the actual count-zero wire branch precedes profiling and clock sampling.
$receive = Get-ProductionNode 'ProjectileSnapshotRouter' 'Receive'
$early = @($receive.Body.Statements | Where-Object { $_ -is [IfStatementSyntax] -and
    ($_.Condition.DescendantTokens().Text -join '') -ceq 'packet[6]==0' })
$gate = @($receive.Body.Statements | Where-Object { $_ -is [IfStatementSyntax] -and
    $_.Condition.ToString().Contains('IsCompleteProjectileAt') })
$clockAndProfile = @($receive.Body.DescendantNodes() | Where-Object { $_ -is [InvocationExpressionSyntax] -and
    $_.Expression -is [MemberAccessExpressionSyntax] -and $_.Expression.Name.Identifier.ValueText -cin 'ProfileRecords','ArrivalTime' })
if ($gate.Count -ne 1 -or $early.Count -ne 1 -or $gate[0].SpanStart -ge $early[0].SpanStart -or
    $early[0].Statement -isnot [BlockSyntax] -or ($early[0].Statement.DescendantTokens().Text -join '') -cne '{runtime.Seal(packet);return;}' -or
    @($clockAndProfile | Where-Object {$_.SpanStart -gt $early[0].Span.End}).Count -ne 2 -or $clockAndProfile.Count -ne 2) {
    throw 'A complete count-zero projectile seal must return before profiling or sampling time'
}

# The pool ABI is native OnSpawned/OnDespawned with the same Harmony prefix.
$install = Get-ProductionNode 'EtgMultiplayerPlugin' 'InstallProjectileHooks'
$hook = @($install.Body.DescendantNodes() | Where-Object { $_ -is [VariableDeclaratorSyntax] -and
    $_.Initializer -and $_.Initializer.Value.ToString().Contains('"NetworkProjectilePoolBoundary"') })
if ($hook.Count -ne 1) { throw 'Missing projectile pool Harmony prefix' }
foreach ($callback in 'OnSpawned','OnDespawned') {
    $patch = 'harmony.Patch(typeof(Projectile).GetMethod("' + $callback + '"),prefix:' + $hook[0].Identifier.ValueText + ')'
    $bound = @($install.Body.DescendantNodes() | Where-Object { $_ -is [InvocationExpressionSyntax] -and
        ($_.DescendantTokens().Text -join '') -ceq $patch })
    if ($bound.Count -ne 1) { throw "Missing or ambiguous projectile pool Harmony binding for $callback" }
}

$plugin = Get-ProductionText 'EtgMultiplayerPlugin' @(
    'ClientReflectionPredictionPhase','ClientReflectionPredictionState','NetworkProjectile',
    'RemoteProjectileCollision','RemoteProjectileExplosion','ReplicaRangeOverride','MaxPooledNetworkProjectiles',
    'projectilesState','projectileReplicaLifecycle','playerShotRangeOverrides','spawningRemoteProjectileReplica',
    'RentHostNetworkProjectile','ReturnHostNetworkProjectile','RecycleHostProjectileStates',
    'RentClientNetworkProjectile','ReturnClientNetworkProjectile','ResetFloorProjectileList',
    'ExtendReplicaRange','RestoreProjectileRange','NetworkProjectilePoolBoundary','ReplicaBorrowCurrent',
    'DestroyRemoteProjectile','AbandonPreparedProjectile','IsProjectileSampleNewer'
)
$state = Get-ProductionText 'EtgMultiplayerProjectilesState' @(
    'hostProjectiles','remoteProjectiles','pendingProjectiles','preparedProjectiles','removedProjectileIds',
    'remoteProjectileIds','preparedProjectileIds','watchedProjectiles','replicaRangeOverrides',
    'cachedOnNetworkProjectileDestroyed','birthGroupLedger','clientProjectileStatePool',
    'hostProjectileStatePool','retiredHostProjectileStates','hostProjectileRetirementFrame',
    'replicaMetrics','ProjectileReplicaMetricsCore','projectileUnknownRemovals','RecordUnknownRemoval')
$lifecycle = Get-ProductionText 'ProjectileReplicaLifecycle' @(
    'RentClientNetworkProjectile','ReturnClientNetworkProjectile','ReplicaBorrowCurrent','DestroyRemoteProjectile',
    'remoteProjectilePresentationIds','ReplayRemoteProjectileTerminal','ReplayPreparedRemoteProjectileTerminal')
$port = Get-ProductionText 'ProjectileLifecyclePort' @(
    'owner','ProjectileLifecyclePort','State','IsClient','MaxPooledNetworkProjectiles','AbandonPreparedProjectile',
    'RetireMineFlayerTrail','ForgetMeduziProjectileVisual','PerfDangerTerminal','RememberClientReflectionProjection',
    'AbortClientReflectionPrediction','RestoreProjectileRange','RestoreReusedComponentState','TryReturnProjectileToPool')
$birth = Get-ProductionText 'ProjectileBirthGroupFlow' 'AbandonPreparedProjectile'
$birthHost = Get-ProductionText 'ProjectileBirthHost' @(
    'owner','ProjectileBirthHost','State','StopPresentation','RestoreRange','RestoreReused','RecycleOrDestroy','ReturnState')
$sequence = Get-ProductionText 'ProjectileSnapshotRouter' 'IsNewer'

$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace UnityEngine {
    struct Vector2 {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 one = new Vector2(1, 1), zero = new Vector2();
    }
    struct Vector3 {}
    static class Object { public static int Destroyed; public static void Destroy(object value) { Destroyed++; } }
}
namespace EtgMultiplayer {
    using Port = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileLifecyclePort;
    using BirthHost = EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost;
    using NetworkProjectile = EtgMultiplayer.EtgMultiplayerPlugin.NetworkProjectile;
    // Inert engine types. The native boundary, presentation and ledger below
    // only record calls; no game code, network traffic or wall-clock timing.
    enum CoreDamageTypes {}
    struct SourceSampleClock {}
    struct ProjectileMotionHistory {}
    struct ProjectileReflectionObservation {}
    class ProjectileReflectionReplicaState {}
    class ProjectileReflectionAgunimState {}
    class ProjectileReflectionLeaseLookup {}
    class ProjectileReflectionMessageDelivery {}
    class tk2dSpriteAnimationClip {}
    class ProjectileData { public float range = 3f; }
    class Projectile {
        public int LastReflectedSlashId;
        public bool IsReflectedBySword, SkipDistanceElapsedCheck, restored;
        public Action<Projectile> OnDestruction;
        public object gameObject = new object(), specRigidbody = new object();
        public ProjectileData baseData = new ProjectileData();
        public void OnSpawned() {}
        public void OnDespawned() {}
    }
    class ArcProjectile : Projectile {}
    static class Time { public static int frameCount; public static float unscaledTime = 1f; }
    static class DrawSmoothing { public static void Clear(Projectile p) {} }
    class BirthGroupLedger {
        public BirthGroupLedger(bool enabled) {}
        public uint released, committed;
        public void NoteReleased(uint group, uint id, float now) { released = id; }
        public void NoteCommitTombstoned(uint group, uint id, float now) { committed = id; }
    }

    internal sealed class EtgMultiplayerProjectilesState { // STATE
    }
    internal sealed class ProjectileReplicaLifecycle {
        // LIFECYCLE
        void StopRemoteProjectilePresentation(Port port, Projectile projectile, bool terminal, byte effects) {}
    }
    internal static class ProjectileBirthGroupFlow {
        // BIRTH
        static void AbandonPreparedHideState(EtgMultiplayerProjectilesState state, uint id, Projectile projectile) {}
    }
    internal static class ProjectileSnapshotRouter { // SEQUENCE
    }
    static class ReplicaProjectileTrailPresentation {
        public static uint replayed;
        public static void RenderTerminal(Projectile shot, byte effects, NetworkProjectile state) { replayed = state.id; }
    }

    public partial class EtgMultiplayerPlugin {
        // PLUGIN
        internal struct ProjectileLifecyclePort { // PORT
        }
        internal struct ProjectileBirthHost { // BIRTHHOST
        }
        internal const bool birthGroupOff = false;

        static EtgMultiplayerPlugin Instance;
        bool IsClient = true;
        int reused, poolCalls;
        static void NetworkProjectileReused(Projectile p) { Instance.reused++; }
        void RetireMineFlayerTrail(uint id) {}
        void ForgetMeduziProjectileVisual(uint id) {}
        void PerfDangerTerminal(double duration) {}
        void RememberClientReflectionProjection(Projectile p, uint id) {}
        void AbortClientReflectionPrediction(NetworkProjectile s, string why) {}
        void RetireMeduziArc(uint id, Projectile p) {}
        void StopRemoteProjectilePresentation(Projectile p, bool terminal, byte fx, bool nativeDestruction) {}
        void RestoreReusedComponentState(Projectile p) { p.restored = true; }
        bool TryReturnProjectileToPool(Projectile p) {
            poolCalls++;
            Check(p.restored && p.baseData.range == 3f && !projectilesState.watchedProjectiles.Contains(p)
                && !projectilesState.remoteProjectileIds.ContainsKey(p) && !projectilesState.preparedProjectileIds.ContainsKey(p), "clean before pool");
            return true;
        }

        static int checks;
        static void Check(bool result, string name) {
            if (!result) throw new Exception("Failed: " + name);
            checks++;
        }
        static void Rules() {
            int[] counts = { 0, 60, 61, 140, 141, int.MaxValue };
            float[] seconds = { .0329f, .0329f, .050f, .050f, .066f, .066f };
            for (int i = 0; i < counts.Length; i++)
                Check(ProjectileCorrectionRules.HostProjectileMinCorrectionInterval(counts[i]) == seconds[i],
                    "correction " + counts[i]);
            Check(IsProjectileSampleNewer(0, uint.MaxValue), "wrap");
            Check(!IsProjectileSampleNewer(uint.MaxValue, 0), "old");
            Check(!IsProjectileSampleNewer(4, 4), "duplicate");
            Check(!IsProjectileSampleNewer(0x80000000u, 0), "half ring");
        }
        void Pools() {
            Time.frameCount = 20;
            NetworkProjectile s = RentHostNetworkProjectile();
            s.id = 7; s.birthGroupKey = 42; s.projectile = new Projectile(); s.replicaGeneration = 99;
            ReturnHostNetworkProjectile(s);
            Check(s.id == 7 && projectilesState.retiredHostProjectileStates.Count == 1, "retirement deferred");
            Check(!ReferenceEquals(s, RentHostNetworkProjectile()), "no same-frame reissue");
            Time.frameCount++;
            Check(ReferenceEquals(s, RentHostNetworkProjectile()), "recycle next frame");
            Check(s.id == 0 && s.birthGroupKey == 0 && s.projectile == null && s.replicaGeneration == 99, "pool reset");
            for (int i = 0; i < 513; i++) ReturnHostNetworkProjectile(new NetworkProjectile());
            Check(projectilesState.retiredHostProjectileStates.Count == 512, "bounded host retirement");
            Time.frameCount++;
            RecycleHostProjectileStates();
            Check(projectilesState.hostProjectileStatePool.Count == 512 && projectilesState.retiredHostProjectileStates.Count == 0, "bounded host pool");

            s.id = 8;
            IsClient = false;
            ReturnClientNetworkProjectile(s);
            Check(s.id == 8 && projectilesState.clientProjectileStatePool.Count == 0, "not a client");
            IsClient = true;
            foreach (var map in new [] { projectilesState.remoteProjectiles, projectilesState.pendingProjectiles, projectilesState.preparedProjectiles, projectilesState.hostProjectiles }) {
                map.Add(8, s);
                ReturnClientNetworkProjectile(s);
                Check(s.id == 8 && projectilesState.clientProjectileStatePool.Count == 0, "still bound");
                map.Clear();
            }
            ReturnClientNetworkProjectile(s);
            Check(ReferenceEquals(s, RentClientNetworkProjectile()) && s.id == 0, "client recycle");
            for (int i = 0; i < 513; i++) ReturnClientNetworkProjectile(new NetworkProjectile());
            Check(projectilesState.clientProjectileStatePool.Count == 512, "bounded client pool");
            var list = new List<uint>(256) { 1 };
            ResetFloorProjectileList(list);
            Check(list.Count == 0 && list.Capacity == 256, "warm floor");
            list.Capacity = 257;
            ResetFloorProjectileList(list);
            Check(list.Capacity == 128, "trim floor");
        }
        NetworkProjectile Pair(uint id, bool staged) {
            var p = new Projectile();
            var state = new NetworkProjectile { id = id, projectile = p, replicaGeneration = 2 };
            (staged ? projectilesState.preparedProjectiles : projectilesState.remoteProjectiles).Add(id, state);
            (staged ? projectilesState.preparedProjectileIds : projectilesState.remoteProjectileIds).Add(p, id);
            projectilesState.watchedProjectiles.Add(p);
            ExtendReplicaRange(p);
            return state;
        }
        void Borrows() {
            Instance = this;
            spawningRemoteProjectileReplica = 1;
            var shot = new Projectile();
            ProjectileData data = shot.baseData;
            ExtendReplicaRange(shot);
            MethodInfo spawn = typeof(Projectile).GetMethod("OnSpawned");
            NetworkProjectilePoolBoundary(shot, spawn);
            Check(reused == 0 && data.range == 10000f && !projectilesState.replicaRangeOverrides[shot].PendingSpawn, "manual spawn once");
            shot.baseData = new ProjectileData { range = 9f };
            NetworkProjectilePoolBoundary(shot, spawn);
            Check(reused == 1 && data.range == 3f && shot.baseData.range == 9f, "restore original data");
            ExtendReplicaRange(shot);
            NetworkProjectilePoolBoundary(shot, typeof(Projectile).GetMethod("OnDespawned"));
            Check(reused == 2 && shot.baseData.range == 9f, "despawn is a real boundary");
            foreach (bool staged in new [] { false, true }) {
                var s = Pair(9, staged);
                var p = s.projectile;
                Check(ReplicaBorrowCurrent(s, 9, 2, p, staged), "current borrow");
                Check(!ReplicaBorrowCurrent(s, 9, 1, p, staged) && s.projectile == p, "generation changed");
                projectilesState.watchedProjectiles.Remove(p);
                Check(!ReplicaBorrowCurrent(s, 9, 2, p, staged) && s.projectile == null
                    && !(staged ? projectilesState.preparedProjectiles : projectilesState.remoteProjectiles).ContainsKey(9)
                    && !(staged ? projectilesState.preparedProjectileIds : projectilesState.remoteProjectileIds).ContainsKey(p), "unlinked stale pair");
            }
        }
        void Tombstones() {
            DestroyRemoteProjectile(1, false);
            Check(projectilesState.removedProjectileIds.Count == 0 && projectilesState.projectileUnknownRemovals == 0, "local expiry");
            DestroyRemoteProjectile(1, true);
            Check(projectilesState.removedProjectileIds.Contains(1) && projectilesState.projectileUnknownRemovals == 1, "#920 unknown remove");
            DestroyRemoteProjectile(1, true);
            Check(projectilesState.removedProjectileIds.Count == 1 && poolCalls == 0, "duplicate does not re-pool");
            projectilesState.pendingProjectiles[2] = new NetworkProjectile { id = 2, birthGroupKey = 70 };
            DestroyRemoteProjectile(2, true);
            Check(projectilesState.removedProjectileIds.Contains(2) && !projectilesState.pendingProjectiles.ContainsKey(2)
                && projectilesState.birthGroupLedger.released == 2 && projectilesState.clientProjectileStatePool.Count == 1, "pending release");
            Pair(3, true).birthGroupKey = 71;
            DestroyRemoteProjectile(3, true, 1);
            Check(projectilesState.removedProjectileIds.Contains(3) && !projectilesState.preparedProjectiles.ContainsKey(3)
                && projectilesState.birthGroupLedger.committed == 3 && ReplicaProjectileTrailPresentation.replayed == 3 && poolCalls == 1, "prepared terminal");
            Pair(4, false);
            DestroyRemoteProjectile(4, true);
            Check(projectilesState.removedProjectileIds.Contains(4) && !projectilesState.remoteProjectiles.ContainsKey(4) && poolCalls == 2, "live terminal");
            var returns = projectilesState.clientProjectileStatePool.Count;
            DestroyRemoteProjectile(4, true);
            Check(poolCalls == 2 && projectilesState.clientProjectileStatePool.Count == returns, "duplicate live terminal does not return twice");
            Pair(5, false);
            DestroyRemoteProjectile(5, false);
            Check(!projectilesState.removedProjectileIds.Contains(5) && !projectilesState.remoteProjectiles.ContainsKey(5) && poolCalls == 3, "live expiry");
            Check(UnityEngine.Object.Destroyed == 0 && projectilesState.clientProjectileStatePool.Count == 4, "no double return or destroy");
        }
        public static int Main() {
            Rules();
            new EtgMultiplayerPlugin().Pools();
            new EtgMultiplayerPlugin().Borrows();
            new EtgMultiplayerPlugin().Tombstones();
            Console.WriteLine("C5 /langversion:5 offline PASS: {0} checks, 0 failures", checks);
            return 0;
        }
    }
}
'@

. (Join-Path $PSScriptRoot 'helpers/TrackFixtureHarness.ps1')
if ($types.ProjectileCorrectionRules.Count -ne 1) { throw 'Missing or ambiguous correction rule owner' }
function Invoke-C5([string]$replica) {
    $source = $fixture.Replace('// PLUGIN',$plugin).Replace('// STATE',$state).
        Replace('// LIFECYCLE',$replica).Replace('// PORT',$port).Replace('// BIRTHHOST',$birthHost).
        Replace('// BIRTH',$birth).Replace('// SEQUENCE',$sequence)
    Invoke-P2Fixture $source @($rulesPath) 'EtgMultiplayer.EtgMultiplayerPlugin'
}
Invoke-C5 $lifecycle
Write-Host 'C5 contracts PASS: early 0x30 seal and two Harmony pool bindings'

if ($CheckBorrowMutation) {
    $borrow = Get-ProductionNode 'ProjectileReplicaLifecycle' 'ReplicaBorrowCurrent'
    $condition = $borrow.Body.Statements[0].Condition
    $guard = 'state.replicaGeneration != generation || '
    $text = $condition.ToString()
    if (!$text.StartsWith($guard,[StringComparison]::Ordinal)) { throw 'Missing generation guard for C5 negative control' }
    $original = $borrow.ToString()
    $offset = $condition.SpanStart - $borrow.SpanStart
    $mutant = $lifecycle.Replace($original, $original.Remove($offset, $guard.Length))
    if ($mutant -ceq $lifecycle) { throw 'C5 negative control did not change the projected method' }
    try {
        Invoke-C5 $mutant
    } catch {
        $cause = $_.Exception.GetBaseException()
        if ($cause.Message -cne 'Failed: generation changed') { throw }
        Write-Host 'C5 negative PASS: removing real borrow generation guard failed the generation changed assertion'
        return
    }
    throw 'C5 negative control unexpectedly passed'
}
