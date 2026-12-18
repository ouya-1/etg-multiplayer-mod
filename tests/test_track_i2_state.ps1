#requires -Version 7.0
# #2530: exercise production reset methods in memory without Unity.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/../tools/test_input_index.ps1"
$expected = [ordered]@{
    Combat=21; PlayerShots=22; Companions=10; MimicBeam=49; EnemyHealth=30
    EnemyDeathDrop=20; EnemyShardFx=6; ProjectileReflectionReplicas=5
    OrbitalsCompanionsDot=8; CombatProfile=6
}
$paths = foreach ($name in $expected.Keys) { "$PSScriptRoot/../src/Gameplay/Combat/EtgMultiplayer$name.cs" }
$paths += "$PSScriptRoot/../src/Gameplay/Combat/EtgMultiplayerPlayerShotLifecycleCountersCore.cs"
$paths += "$PSScriptRoot/../src/Diagnostics/EtgMultiplayerProfiler.cs"
$paths += "$PSScriptRoot/../src/Gameplay/Combat/EtgMultiplayerBossRevival.cs"
$paths += "$PSScriptRoot/../src/Gameplay/Combat/EtgMultiplayerProjectileReflectionCallers.cs"
$index = New-TestInputIndex -SourceFiles $paths
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
function Member($kind, $name) {
    Get-TestMember -Index $index -Id ($kind + ':' + $owner + '.' + $name)
}
$parts = foreach ($name in $expected.Keys) {
    if ($name -ceq 'CombatProfile') {
        # W6 promoted this field-only box to the behavior owner, without adding a second state object.
        $box = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CombatProfile'
        $holder = Member F combatProfile
        $labels = Get-TestMember -Index $index -Id 'F:EtgMultiplayer.CombatProfile.Names'
        $storage = @($box.Node.Members.Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }))
        $instance = @($storage.Where({ $_.Modifiers.Text -cnotcontains 'static' }) | ForEach-Object ToString)
        $layout = @(foreach ($item in 'double frameMs','double totalMs','double maxMs','long count','int peakFrame') {
            $t,$n = $item.Split(' ')
            "private readonly ${t}[] $n = new ${t}[(int)CombatProfilePart.Count];"
        }) + 'private long markTicks;'
        if ($instance.Count -ne $expected[$name] -or ($instance -join '|') -cne ($layout -join '|') -or
            $storage.Count -ne $instance.Count + 1 -or $labels.Node.Modifiers.ToString() -cne 'private static readonly' -or
            $labels.Node.Declaration.Type.ToString() -cne 'string[]' -or $box.Node.Modifiers.ToString() -cne 'internal sealed' -or
            $holder.Source -cne 'private readonly CombatProfile combatProfile = new CombatProfile();' -or
            [IO.Path]::GetFileName($box.Path) -cne 'EtgMultiplayerCombatProfile.cs' -or
            [IO.Path]::GetFileName($holder.Path) -cne 'EtgMultiplayerProfiler.cs') { throw 'Invalid standalone CombatProfile state' }
        continue
    }
    $type = $name + 'State'
    $field = [char]::ToLowerInvariant($type[0]).ToString() + $type.Substring(1)
    $box = Member T $type
    $holder = Member F $field
    $count = 0
    foreach ($m in $box.Node.Members) {
        if ($m -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { throw "$type must only store fields" }
        $count += $m.Declaration.Variables.Count
    }
    $visibility = if ($name -ceq 'EnemyHealth') { 'internal' } else { 'private' }
    $file = if ($name -ceq 'EnemyHealth') { 'EtgMultiplayerBossRevival.cs' } elseif ($name -ceq 'ProjectileReflectionReplicas') { 'EtgMultiplayerProjectileReflectionCallers.cs' } else { "EtgMultiplayer$name.cs" }
    if ($count -ne $expected[$name] -or $box.Source -cnotmatch "^$visibility sealed class $type\b" -or
        $holder.Source -cne "private readonly $type $field = new $type();" -or
        $box.Path -ne $holder.Path -or [IO.Path]::GetFileName($box.Path) -cne $file) {
        throw "Invalid $type ($count)"
    }
    if ($name -in 'EnemyHealth','PlayerShots','EnemyDeathDrop','EnemyShardFx') { $box.Source; $holder.Source }
}
$parts += (Member T 'EnemyShardBurstRecord').Source
$healthParts = @(foreach ($name in 'EnemyHealthLast','PendingEnemyHealth','EnemyHealthBatch') {
    (Get-TestMember -Index $index -Id ("T:EtgMultiplayer.EnemyHealthReplication." + $name)).Source
})
$healthParts += (Get-TestMember -Index $index -Id ("M:EtgMultiplayer.EnemyHealthReplication.Reset($owner.EnemyHealthState)")).Source
$parts += foreach ($name in 'deathDropBeforeIds','deathDropCaptureDepth','deathDropDeathIds','deathDropDeathIdAt',
    'shardComponentScratch','shardPrefabFlatClusters','shardDeathWireIds','shardCaptureBeforeIds','shardBurstBatch',
    'shardCaptureOwner','shardCaptureActive','teammateShotPool','TeammateShotPoolCapacity') {
    (Member F $name).Source
}
$parts += foreach ($name in 'ResetEnemyHealthState','ClearEnemyDeathDrop','ClearEnemyShardFx',
    'ClearPlayerShotState(System.Boolean)',"ReleaseTeammateShotToPool($owner.PlayerShot)") {
    (Member M $name).Source
}
$fixture = @'
using System;
using System.Collections.Generic;
namespace TrackI2Verification {
using HealthState = TrackI2Verification.EtgMultiplayerPlugin.EnemyHealthState;
public class EtgMultiplayerPlugin {
    // Stand-ins for Unity and collaborators outside the reset paths.
    class EnemyDeathDropWire { public class Record {} }
    class SpawnShardsOnDeath {}
    class ShardCluster {}
    class Projectile { public bool SkipDistanceElapsedCheck; }
    class PlayerShot {}
    class Collider {}
    class Clock { public void Reset() {} }
    Clock[] playerShotSourceOffset = new Clock[0];
    sealed class ClockBoundary { public int revokes; public void RevokeLocalLease() { revokes++; } }
    readonly ClockBoundary playerShotSourceClock = new ClockBoundary();
    object playerShotLifetime;
    object[] casingTriggers = new object[2];
    List<Projectile> playerShotRangeOverrides = new List<Projectile>();
    Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
    List<int> playerShotOwners = new List<int>(), localPlayerShots = new List<int>(),
        pendingPlayerShotReplays = new List<int>(), pendingPlayerShotEnds = new List<int>(),
        playerShotTemplates = new List<int>(), unresolvedPlayerShotKeys = new List<int>();
    int shotDropLogSuppressed, shotEndArrivalLogs, teammateTrailZoneLogs;
    readonly PlayerShotLifecycleCountersCore playerShotLifecycleCounters = new PlayerShotLifecycleCountersCore();
    string calls = "";
    void ClearPlayerShotProduction() {}
    void ClearChallengeFriendlyFire() {}
    void ClearAllEndedTeammateShots() {}
    void ReleaseTeammateShotVisual(PlayerShot shot) { calls += "release "; }
    void ResetTeammateShot(PlayerShot shot, object lease, int clock) { calls += "reset "; }
    void DestroyPlayerShotVisual(PlayerShot shot) { calls += "destroy "; }
    void ClearTeammateShotVisualPool() { calls += "pool "; }
    void DrainDeferredShotDestroys(int count) { calls += "drain "; }
    void ClearPlayerMeshState() { calls += "mesh "; }
    void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }

    public void Run() {
        var h = enemyHealthState;
        h.enemyHealthSent.Add(1, new EnemyHealthReplication.EnemyHealthLast());
        h.enemyHealthMirrored.Add(1, new EnemyHealthReplication.EnemyHealthLast());
        h.enemyHealthSeqSeen.Add(1, 5);
        h.enemyHealthPending.Add(1, new EnemyHealthReplication.PendingEnemyHealth());
        h.enemyHealthLogAt.Add(1, 2);
        h.enemyHealthLoggedOnce.Add(1);
        h.enemyHealthPendingScratch.Add(1);
        h.enemyHealthScratchIds.Add(1);
        h.enemyHealthTimer = h.enemyHealthSnapshotTimer = h.enemyHealthPendingTimer = 3;
        h.enemyHealthReceived = 7;
        var batches = new [] { h.enemyHealthSpawnBatch, h.enemyHealthDeltaBatch, h.enemyHealthSnapshotBatch };
        foreach (var batch in batches) batch.Add(1, 3, 4, 1);
        ResetEnemyHealthState();
        ResetEnemyHealthState();
        foreach (var batch in batches)
            Check(batch.Count + batch.current.Count + batch.max.Count + batch.seq.Count == 0, "health batch");
        Check(h.enemyHealthSent.Count + h.enemyHealthMirrored.Count + h.enemyHealthPending.Count +
            h.enemyHealthSeqSeen.Count + h.enemyHealthLogAt.Count + h.enemyHealthLoggedOnce.Count +
            h.enemyHealthPendingScratch.Count + h.enemyHealthScratchIds.Count == 0, "health caches");
        Check(h.enemyHealthTimer == 0 && h.enemyHealthSnapshotTimer == 0 && h.enemyHealthPendingTimer == 0
            && h.enemyHealthReceived == 7, "health timers and totals");

        var d = enemyDeathDropState;
        Check(d.deathDropLoggedRecv == -1 && d.deathDropLoggedShardReplay == -1, "drop sentinels");
        d.deathDropBatch.Add(new EnemyDeathDropWire.Record());
        d.deathDropPending.Add(new EnemyDeathDropWire.Record());
        d.deathDropPendingAt.Add(3);
        deathDropBeforeIds.Add(1);
        deathDropDeathIds.Add(1, 0);
        deathDropDeathIdAt.Add(1, 1);
        deathDropCaptureDepth = 1;
        ClearEnemyDeathDrop();
        ClearEnemyDeathDrop();
        Check(d.deathDropBatch.Count + d.deathDropPending.Count + d.deathDropPendingAt.Count +
            deathDropBeforeIds.Count + deathDropDeathIds.Count + deathDropDeathIdAt.Count +
            deathDropCaptureDepth == 0, "drop cleanup");

        var s = enemyShardFxState;
        var scratch = s.shardBurstScratch;
        s.shardBurstPending.Add(scratch);
        shardBurstBatch.Add(scratch);
        shardCaptureActive = true;
        shardCaptureOwner = new SpawnShardsOnDeath();
        shardComponentScratch.Add(shardCaptureOwner);
        shardPrefabFlatClusters.Add(1, new ShardCluster[0]);
        shardDeathWireIds.Add(1, 1);
        shardCaptureBeforeIds.Add(1);
        ClearEnemyShardFx();
        ClearEnemyShardFx();
        Check(!shardCaptureActive && shardCaptureOwner == null && scratch != null && scratch == s.shardBurstScratch &&
            s.shardBurstPending.Count + shardBurstBatch.Count + shardComponentScratch.Count +
            shardPrefabFlatClusters.Count + shardDeathWireIds.Count + shardCaptureBeforeIds.Count == 0, "shard cleanup");

        var shot = new PlayerShot();
        teammateShots.Add(1, shot);
        playerShotsState.loggedEndedLatchIds.Add(1);
        ClearPlayerShotState(true);
        Check(teammateShotPool.Count == 1 && teammateShotPool.Peek() == shot && teammateShots.Count == 0 &&
            playerShotsState.loggedEndedLatchIds.Count == 0 && calls == "release reset mesh ", "retain pool");
        calls = "";
        teammateShots.Add(2, new PlayerShot());
        playerShotsState.loggedEndedLatchIds.Add(2);
        ClearPlayerShotState();
        Check(teammateShotPool.Count == 0 && teammateShots.Count == 0 && playerShotLifecycleCounters.EndedCount == 2 && playerShotSourceClock.revokes == 2 &&
            playerShotsState.loggedEndedLatchIds.Count == 0 && calls == "destroy pool drain mesh ", "release pool");
    }
'@
$counter = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PlayerShotLifecycleCountersCore'
$source = (@($fixture) + $parts + @('}', $counter.Source, 'internal static class EnemyHealthReplication {') + $healthParts + @('}', '}')) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[TrackI2Verification.EtgMultiplayerPlugin]::new().Run()
'PASS Track I2: 10 states; health, drop, shards, pool retained/released (C# 5, in memory)'
