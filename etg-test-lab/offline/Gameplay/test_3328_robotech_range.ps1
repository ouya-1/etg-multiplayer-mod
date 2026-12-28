#requires -Version 7.0
# Compile the current range decision, override ledger and pool-boundary methods.
# Native types and the unrelated pool notification are fixtures; this does not run Unity.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$dir = Join-Path $root 'src/Gameplay/Combat'
# Bind the native parameter name without loading any game assembly.
$inputs = @(@{Path='NativeSignatures.cs'; Text='public class Projectile {}'})
foreach ($name in 'EtgMultiplayerPlayerShots.cs','EtgMultiplayerProjectileNativeCapture.cs') {
    $file = Get-TestInputPlainItem (Join-Path $dir $name)
    $inputs += @{Path=$file.FullName; Text=[IO.File]::ReadAllText($file.FullName)}
}
$index = New-TestInputIndex -VirtualSource $inputs
function Member([string]$kind, [string]$name) {
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.EtgMultiplayerPlugin -Kind $kind -Name $name).Source
}
$cs = @(
    'using System; using System.Reflection; using System.Collections.Generic;'
    'public sealed class RangeProbe3328 {'
    Member Field playerShotRangeOverrides
    Member Field ShortPlayerShotRange
    Member Method UncapPlayerShotRange
    Member Method ApplyPlayerShotRange
    Member Method RestoreProjectileRange
    Member Method NetworkProjectilePoolBoundary
    @'
    class Curve { public float Evaluate(float t) { return 0f; } }
    class ProjectileData {
        public float range, damping;
        public bool UsesCustomAccelerationCurve { get; set; }
        public Curve AccelerationCurve { get; set; }
    }
    class BeamController {}
    class SpawnProjModifier { public bool spawnProjecitlesOnDieInAir = false; }
    class Projectile {
        public ProjectileData baseData = new ProjectileData();
        public bool SkipDistanceElapsedCheck, ManualControl, IsBulletScript;
        public object OverrideMotionModule { get; set; }
        public object PreMoveModifiers { get; set; }
        public object ModifyVelocity { get; set; }
        public enum ProjectileDestroyMode { Destroy, Other }
        public ProjectileDestroyMode DestroyMode { get; set; }
        public T GetComponent<T>() where T : class { return null; }
        public void OnSpawned() {}
        public void OnDespawned() {}
    }
    class RobotechProjectile : Projectile {}
    sealed class Child : RobotechProjectile {}
    struct ReplicaRangeOverride { public ProjectileData Data; public float Range; public bool PendingSpawn; }
    class State {
        public Dictionary<Projectile,ReplicaRangeOverride> replicaRangeOverrides = new Dictionary<Projectile,ReplicaRangeOverride>();
    }
    readonly State projectilesState = new State();
    static RangeProbe3328 Instance;
    int spawningRemoteProjectileReplica { get; set; }
    static void NetworkProjectileReused(Projectile p) {}
    static void Boundary(Projectile p, string method) {
        NetworkProjectilePoolBoundary(p, typeof(Projectile).GetMethod(method));
    }
    int checks;
    void Check(bool condition, string label) {
        if (!condition) throw new Exception(label);
        checks++;
    }
    void Cases() {
        var direct = new RobotechProjectile();
        direct.baseData.range = 90f;
        Check(!ApplyPlayerShotRange(direct) && !direct.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(direct) && direct.baseData.range == 90f, "finite direct uses native distance");
        var child = new Child();
        child.baseData.range = 90f;
        child.ManualControl = true; child.IsBulletScript = true; child.OverrideMotionModule = new object();
        Check(!ApplyPlayerShotRange(child) && !child.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(child), "derived finite uses native distance despite ordinary motion exceptions");
        child.SkipDistanceElapsedCheck = true;
        Check(!ApplyPlayerShotRange(child) && child.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(child), "native/other mod true is not claimed");
        Boundary(child, "OnDespawned");
        Check(child.SkipDistanceElapsedCheck, "unowned true survives pool release");
        child.SkipDistanceElapsedCheck = false;
        child.baseData.range = float.PositiveInfinity;
        Check(ApplyPlayerShotRange(child) && child.SkipDistanceElapsedCheck &&
            playerShotRangeOverrides.Contains(child), "prior nonfinite borrow acquires real override");
        Check(!ApplyPlayerShotRange(child) && playerShotRangeOverrides.Count == 1, "duplicate callback does not double claim");
        child.baseData.range = 90f;
        projectilesState.replicaRangeOverrides[child] = new ReplicaRangeOverride { Data = child.baseData, Range = 12f };
        Check(!ApplyPlayerShotRange(child) && !child.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(child), "finite reclassification releases our bit");
        Check(child.baseData.range == 90f && projectilesState.replicaRangeOverrides.ContainsKey(child),
            "reclassification does not restore independent replica data");
        child.SkipDistanceElapsedCheck = true;
        Check(!ApplyPlayerShotRange(child) && child.SkipDistanceElapsedCheck, "external true after release is left alone");
        Boundary(child, "OnDespawned");
        Check(child.SkipDistanceElapsedCheck && child.baseData.range == 12f &&
            !projectilesState.replicaRangeOverrides.ContainsKey(child), "only real pool boundary restores replica data");
        child.SkipDistanceElapsedCheck = false;
        child.baseData.range = float.PositiveInfinity;
        Check(ApplyPlayerShotRange(child), "same object can acquire another borrow");
        Boundary(child, "OnDespawned");
        Check(!child.SkipDistanceElapsedCheck && !playerShotRangeOverrides.Contains(child), "no ownership leaks across borrows");
        child.SkipDistanceElapsedCheck = true; child.baseData.range = 90f;
        Boundary(child, "OnSpawned");
        Check(!ApplyPlayerShotRange(child) && child.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(child), "new borrow's preexisting true is preserved");

        var ordinary = new Projectile();
        ordinary.baseData.range = 90f;
        Check(ApplyPlayerShotRange(ordinary) && ordinary.SkipDistanceElapsedCheck &&
            playerShotRangeOverrides.Contains(ordinary) && ordinary.baseData.range == 90f, "ordinary long still extended");
        ordinary.baseData.range = 2f;
        Check(!ApplyPlayerShotRange(ordinary) && !ordinary.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(ordinary), "ordinary short still restores its own override");
        ordinary.SkipDistanceElapsedCheck = true;
        Check(!ApplyPlayerShotRange(ordinary) && ordinary.SkipDistanceElapsedCheck &&
            !playerShotRangeOverrides.Contains(ordinary), "ordinary native true remains unowned");
        ordinary.SkipDistanceElapsedCheck = false; ordinary.baseData.range = 90f; ordinary.baseData.damping = 2f;
        Check(!ApplyPlayerShotRange(ordinary) && !ordinary.SkipDistanceElapsedCheck, "ordinary damping still preserves native range");
        ordinary.ManualControl = true;
        Check(ApplyPlayerShotRange(ordinary) && ordinary.SkipDistanceElapsedCheck, "ordinary manual motion exception unchanged");
        Boundary(ordinary, "OnSpawned");
        Check(!ordinary.SkipDistanceElapsedCheck && playerShotRangeOverrides.Count == 0, "ordinary pool cleanup intact");
    }
    public static int Run() {
        Instance = new RangeProbe3328();
        Instance.Cases();
        return Instance.checks;
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5' -ErrorAction Stop
Write-Output ("PASS #3328 Robotech native range: {0} offline C#5 checks" -f [RangeProbe3328]::Run())
