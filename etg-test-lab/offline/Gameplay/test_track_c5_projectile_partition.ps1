# C5 / #2502. No game assemblies or shared build outputs.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile (Join-Path $repo 'src')) { $byLeaf.Add($item.Name, $item.FullName) }
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)

function Read-Class([string]$source, [string]$role) {
    $unit = [CSharpSyntaxTree]::ParseText($source, $options, $role).GetRoot()
    if ($unit.ContainsDiagnostics) { throw ($unit.GetDiagnostics() -join '; ') }
    if ($unit.Members.Count -ne 1 -or $unit.Members[0].Name.ToString() -cne 'EtgMultiplayer' -or
        $unit.Members[0].Members.Count -ne 1) { throw "Unexpected namespace or extra type: $role" }
    $type = $unit.Members[0].Members[0]
    $rules = $role -ceq 'ProjectileCorrectionRules'
    $name = if ($rules) { $role } else { 'EtgMultiplayerPlugin' }
    $modifiers = if ($rules) { 'internal static' } else { 'public partial' }
    if ($type -isnot [ClassDeclarationSyntax] -or $type.Identifier.ValueText -cne $name -or
        $type.Modifiers.ToString() -cne $modifiers -or $type.BaseList -or $type.AttributeLists.Count) {
        throw "Unexpected declaration: $role"
    }
    return $type
}

# Pin the old source, not HEAD (the split may already have been committed).
# The one intentional edit inside a method is qualification of the pure rule.
$old = git -C $repo --no-pager show '68f9f7f9:src/EtgMultiplayerProjectiles.cs'
if ($LASTEXITCODE) { throw 'Missing C5 baseline 68f9f7f9' }
$old = ($old -join [Environment]::NewLine).Replace(
    'float minInterval = HostProjectileMinCorrectionInterval(activeHostProjectileCount);',
    'float minInterval = ProjectileCorrectionRules.HostProjectileMinCorrectionInterval(activeHostProjectileCount);')
$before = Read-Class $old 'baseline'
$roles = [ordered]@{
    Projectiles                = 'InstallProjectileHooks','TickProjectileSync','ClearProjectileState'
    ProjectileCorrectionRules  = 'HostProjectileMinCorrectionInterval'
    ProjectileNativeCapture    = 'EnemyBankProjectileCreated','HostProjectileNeedsSend','NetworkProjectilePoolBoundary'
    ProjectileTrapBridge       = 'HandleTrapBankProjectile','ProjectileTrapFirePrefix','CartTurretUpdatePostfix'
    ProjectileSnapshotRoute    = 'BroadcastProjectileChunk','WriteProjectileRecord','HandleProjectileSnapshot'
    ProjectileReplicaLifecycle = 'TickRemoteProjectiles','CreateRemoteProjectileCore','DestroyRemoteProjectile'
    ProjectileBirthRuntime     = 'CaptureBirthGroupMember','HandleBirthGroupSeal','TickBirthGroups'
}
$types = @{}
$members = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxNode]]::new()
foreach ($role in $roles.Keys) {
    $path = $byLeaf.get_Item("EtgMultiplayer$role.cs")
    $lines = [IO.File]::ReadAllLines($path)
    $limit = if ($role -ceq 'Projectiles') { 899 } else { 1500 }
    if ($lines.Count -gt $limit) { throw "$role exceeds $limit lines" }
    $type = Read-Class ($lines -join [Environment]::NewLine) $role
    $types[$role] = $type
    $methods = @($type.Members | Where-Object { $_ -is [MethodDeclarationSyntax] })
    foreach ($anchor in $roles[$role]) {
        if ($methods.Identifier.ValueText -cnotcontains $anchor) { throw "$role missing $anchor" }
    }
    if ($role -eq 'ProjectileCorrectionRules') {
        if ($type.Members.Count -ne 6 -or $methods.Count -ne 1) { throw 'Expected five constants and one pure method' }
        $rulesPath = $path
    } elseif ($role -ne 'Projectiles' -and $type.Members.Count -ne $methods.Count) {
        throw "Keep all shared declarations and field initializers in the root: $role"
    }
    foreach ($member in $type.Members) { $members.Add($member) }
    Write-Host "$role lines=$($lines.Count) members=$($type.Members.Count)"
}

# One-to-one full syntax matches, including overloaded methods, both nested
# NetworkProjectile declarations and the entire ordered Harmony installation.
foreach ($expected in $before.Members) {
    for ($i = 0; $i -lt $members.Count; $i++) {
        if ([SyntaxFactory]::AreEquivalent($expected, $members[$i], $false)) { break }
    }
    if ($i -eq $members.Count) { throw "Changed/missing member: $($expected.GetLocation().GetLineSpan())" }
    $members.RemoveAt($i)
}
if ($members.Count) { throw "Unexpected member: $($members[0].GetLocation().GetLineSpan())" }

function Runtime-Fields($class) {
    foreach ($m in $class.Members) {
        if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ValueText -cnotcontains 'const') { $m }
    }
}
$prior = @(Runtime-Fields $before)
$now = @(Runtime-Fields $types.Projectiles)
if ($prior.Count -ne $now.Count) { throw 'Field count changed' }
for ($i = 0; $i -lt $prior.Count; $i++) {
    if (-not [SyntaxFactory]::AreEquivalent($prior[$i], $now[$i], $false)) {
        throw "Runtime field order changed at $($prior[$i])"
    }
}

# Count-zero 0x30 must terminate before profiling or source-clock sampling.
$route = $types.ProjectileSnapshotRoute.Members | Where-Object { $_.Identifier.ValueText -ceq 'HandleProjectileSnapshot' }
$seal = $route.Body.Statements[1]
if ($seal.Condition.ToString() -cne 'packet[6] == 0' -or
    $seal.Statement.Statements[0].ToString() -cne 'HandleBirthGroupSeal(packet);' -or
    $seal.Statement.Statements[1] -isnot [ReturnStatementSyntax]) { throw 'Seal must return after the shape gate' }
Write-Host "Roslyn C#5 PASS: $($before.Members.Count) members, $($prior.Count) ordered non-const fields, hooks, seal, 7 line limits"

# Compile whole product declarations, not test copies of the decision logic.
$select = @(
    'ClientReflectionPredictionPhase','ClientReflectionPredictionState','NetworkProjectile',
    'RemoteProjectileCollision','RemoteProjectileExplosion','ReplicaRangeOverride',
    'hostProjectiles','remoteProjectiles','pendingProjectiles','preparedProjectiles','removedProjectileIds',
    'remoteProjectileIds','preparedProjectileIds','watchedProjectiles','replicaRangeOverrides',
    'cachedOnNetworkProjectileDestroyed','projectileUnknownRemovals','MaxPooledNetworkProjectiles',
    'clientProjectileStatePool','hostProjectileStatePool','retiredHostProjectileStates','hostProjectileRetirementFrame',
    'RentHostNetworkProjectile','ReturnHostNetworkProjectile','RecycleHostProjectileStates',
    'RentClientNetworkProjectile','ReturnClientNetworkProjectile','ResetFloorProjectileList',
    'ExtendReplicaRange','RestoreProjectileRange','NetworkProjectilePoolBoundary','ReplicaBorrowCurrent',
    'DestroyRemoteProjectile','AbandonPreparedProjectile','IsProjectileSampleNewer'
)
$extract = foreach ($type in $types.Values) {
    foreach ($m in $type.Members) {
        $name = if ($m -is [FieldDeclarationSyntax]) { $m.Declaration.Variables[0].Identifier.ValueText }
                else { $m.Identifier.ValueText }
        if ($select -ccontains $name) { $m.ToString() }
    }
}
if ($extract.Count -ne ($select.Count + 1)) { throw 'Incomplete fixture (NetworkProjectile has two parts)' }
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
namespace UnityEngine {
    static class Object { public static int Destroyed; public static void Destroy(object value) { Destroyed++; } }
}
namespace EtgMultiplayer {
    // Inert engine types. The native boundary, presentation and ledger below
    // only record calls; no game code, network traffic or wall-clock timing.
    struct Vector2 {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 one = new Vector2(1, 1), zero = new Vector2();
    }
    struct Vector3 {}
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
        public object gameObject = new object();
        public ProjectileData baseData = new ProjectileData();
        public void OnSpawned() {}
        public void OnDespawned() {}
    }
    class ArcProjectile : Projectile {}
    static class Time { public static int frameCount; public static float unscaledTime = 1f; }
    static class DrawSmoothing { public static void Clear(Projectile p) {} }
    class Ledger {
        public uint released, committed;
        public void NoteReleased(uint group, uint id, float now) { released = id; }
        public void NoteCommitTombstoned(uint group, uint id, float now) { committed = id; }
    }

    public partial class EtgMultiplayerPlugin {
        // PRODUCT_MEMBERS

        static EtgMultiplayerPlugin Instance;
        bool IsClient = true;
        int spawningRemoteProjectileReplica, reused, poolCalls;
        uint replayed;
        Ledger birthGroupLedger = new Ledger();
        HashSet<Projectile> playerShotRangeOverrides = new HashSet<Projectile>();
        static void NetworkProjectileReused(Projectile p) { Instance.reused++; }
        void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile s, byte fx) { replayed = id; }
        void RetireMineFlayerTrail(uint id) {}
        void ForgetMeduziProjectileVisual(uint id) {}
        void PerfDangerTerminal(double duration) {}
        void RememberClientReflectionProjection(Projectile p, uint id) {}
        void AbortClientReflectionPrediction(NetworkProjectile s, string why) {}
        void AbandonPreparedHideState(uint id, Projectile p) {}
        void RetireMeduziArc(uint id, Projectile p) {}
        void StopRemoteProjectilePresentation(Projectile p, bool terminal, byte fx) {}
        void RestoreReusedComponentState(Projectile p) { p.restored = true; }
        bool TryReturnProjectileToPool(Projectile p) {
            poolCalls++;
            Check(p.restored && p.baseData.range == 3f && !watchedProjectiles.Contains(p)
                && !remoteProjectileIds.ContainsKey(p) && !preparedProjectileIds.ContainsKey(p), "clean before pool");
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
            Check(s.id == 7 && retiredHostProjectileStates.Count == 1, "retirement deferred");
            Check(!ReferenceEquals(s, RentHostNetworkProjectile()), "no same-frame reissue");
            Time.frameCount++;
            Check(ReferenceEquals(s, RentHostNetworkProjectile()), "recycle next frame");
            Check(s.id == 0 && s.birthGroupKey == 0 && s.projectile == null && s.replicaGeneration == 99, "pool reset");
            for (int i = 0; i < 513; i++) ReturnHostNetworkProjectile(new NetworkProjectile());
            Check(retiredHostProjectileStates.Count == 512, "bounded host retirement");
            Time.frameCount++;
            RecycleHostProjectileStates();
            Check(hostProjectileStatePool.Count == 512 && retiredHostProjectileStates.Count == 0, "bounded host pool");

            s.id = 8;
            IsClient = false;
            ReturnClientNetworkProjectile(s);
            Check(s.id == 8 && clientProjectileStatePool.Count == 0, "not a client");
            IsClient = true;
            foreach (var map in new [] { remoteProjectiles, pendingProjectiles, preparedProjectiles, hostProjectiles }) {
                map.Add(8, s);
                ReturnClientNetworkProjectile(s);
                Check(s.id == 8 && clientProjectileStatePool.Count == 0, "still bound");
                map.Clear();
            }
            ReturnClientNetworkProjectile(s);
            Check(ReferenceEquals(s, RentClientNetworkProjectile()) && s.id == 0, "client recycle");
            for (int i = 0; i < 513; i++) ReturnClientNetworkProjectile(new NetworkProjectile());
            Check(clientProjectileStatePool.Count == 512, "bounded client pool");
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
            (staged ? preparedProjectiles : remoteProjectiles).Add(id, state);
            (staged ? preparedProjectileIds : remoteProjectileIds).Add(p, id);
            watchedProjectiles.Add(p);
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
            Check(reused == 0 && data.range == 10000f && !replicaRangeOverrides[shot].PendingSpawn, "manual spawn once");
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
                watchedProjectiles.Remove(p);
                Check(!ReplicaBorrowCurrent(s, 9, 2, p, staged) && s.projectile == null
                    && !(staged ? preparedProjectiles : remoteProjectiles).ContainsKey(9)
                    && !(staged ? preparedProjectileIds : remoteProjectileIds).ContainsKey(p), "unlinked stale pair");
            }
        }
        void Tombstones() {
            DestroyRemoteProjectile(1, false);
            Check(removedProjectileIds.Count == 0 && projectileUnknownRemovals == 0, "local expiry");
            DestroyRemoteProjectile(1, true);
            Check(removedProjectileIds.Contains(1) && projectileUnknownRemovals == 1, "#920 unknown remove");
            DestroyRemoteProjectile(1, true);
            Check(removedProjectileIds.Count == 1 && poolCalls == 0, "duplicate does not re-pool");
            pendingProjectiles[2] = new NetworkProjectile { id = 2, birthGroupKey = 70 };
            DestroyRemoteProjectile(2, true);
            Check(removedProjectileIds.Contains(2) && !pendingProjectiles.ContainsKey(2)
                && birthGroupLedger.released == 2 && clientProjectileStatePool.Count == 1, "pending release");
            Pair(3, true).birthGroupKey = 71;
            DestroyRemoteProjectile(3, true);
            Check(removedProjectileIds.Contains(3) && !preparedProjectiles.ContainsKey(3)
                && birthGroupLedger.committed == 3 && replayed == 3 && poolCalls == 1, "prepared terminal");
            Pair(4, false);
            DestroyRemoteProjectile(4, true);
            Check(removedProjectileIds.Contains(4) && !remoteProjectiles.ContainsKey(4) && poolCalls == 2, "live terminal");
            Pair(5, false);
            DestroyRemoteProjectile(5, false);
            Check(!removedProjectileIds.Contains(5) && !remoteProjectiles.ContainsKey(5) && poolCalls == 3, "live expiry");
            Check(UnityEngine.Object.Destroyed == 0 && clientProjectileStatePool.Count == 4, "no double return or destroy");
        }
        public static int Main() {
            try {
                Rules();
                new EtgMultiplayerPlugin().Pools();
                new EtgMultiplayerPlugin().Borrows();
                new EtgMultiplayerPlugin().Tombstones();
                Console.WriteLine("C5 /langversion:5 offline PASS: {0} checks, 0 failures", checks);
                return 0;
            } catch (Exception e) {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
'@
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'Missing .NET Framework 4.x csc.exe' }
$dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-c5-491f2544-{0}-{1:N}' -f $PID, [guid]::NewGuid())
$source = Join-Path $dir 'Fixture.cs'
$exe = Join-Path $dir 'C5.exe'
$previousTmp, $previousTemp = $env:TMP, $env:TEMP
$null = New-Item -Path $dir -ItemType Directory
try {
    $env:TMP = $env:TEMP = $dir
    [IO.File]::WriteAllText($source, $fixture.Replace('// PRODUCT_MEMBERS', ($extract -join [Environment]::NewLine)))
    & $csc /nologo /langversion:5 /codepage:65001 /target:exe /nowarn:0649,0169 "/out:$exe" $rulesPath $source
    if ($LASTEXITCODE) { throw "Framework C#5 compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "Offline fixture failed: $LASTEXITCODE" }
} finally {
    $env:TMP, $env:TEMP = $previousTmp, $previousTemp
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($dir)
}
