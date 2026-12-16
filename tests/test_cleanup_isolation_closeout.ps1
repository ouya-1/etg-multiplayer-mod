# Run with pwsh. Project actual cleanup methods in memory; no Unity/Steam runtime.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src/Session'
function ReadUnit($name) {
    Get-Content -Raw -LiteralPath (Join-Path $src "EtgMultiplayer$name.cs")
}
function Method($unit, $name) {
    $m = [regex]::Match($unit, "(?ms)^        private void $name\([^\r\n]*\)\r?\n        \{.*?^        \}")
    if (!$m.Success) { throw "Missing $name" }
    $m.Value
}
function Order($body, [string[]]$steps) {
    $pos = 0
    foreach ($step in $steps) {
        $i = $body.IndexOf($step, $pos, [StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out of order: $step" }
        $pos = $i + $step.Length
    }
}
$life = ReadUnit Lifecycle
$session = ReadUnit Session
$reconnect = ReadUnit Reconnect
$drop = Method $session DropConnection
$reset = Method $reconnect ResetCurrentClientForReconnect
$floor = Method $life PrepareCoopFloorLoad
$shared = 'ClearTransientRevivals','ClearClientLinkEffects','ClearClientLinkPresentation'
foreach ($body in @($drop,$reset)) {
    Order $body @('ClearTransientRevivals(cleanupPhase);','ClearClientLinkEffects(cleanupPhase);',
        'ResetMidRunJoinState(', 'ClearClientLinkPresentation(cleanupPhase);','sessionAuthority.ReleaseSlot();',
        '"ClearPendingEnemyHits"', 'hasRosterRevision = false;', 'link = LinkState.Connecting;')
    if ($body -match 'ClearPeerState\(|PrepareClientRecovery\(|ClearBossRevival\(|ResetMapTeleportPending\(') { throw 'Broad reset or duplicate cleanup' }
}
Order $drop @('admissionAttemptId = Guid.NewGuid()', 'ClearHeroSacrifice();','CancelLocalClone();',
    'RemoveDoctorParticipant(slot);','ClearGhosts();','ClearRemotePlayers();','preserveLocalGhostWait: true','HandleSteamClientPeerTimeout();')
Order $reset @('ClearHeroSacrifice();','CancelLocalClone();','admissionAttemptId = Guid.NewGuid()',
    'ClearClientInventoryPreparation();','peers.Clear();','RemoveRemotePlayer(slot);','ClearGhosts();',
    'localDowned && localMidRunGhostWaiting','sinceLastRx = PeerTimeout;', 'ProtectForRecovery();')
Order $floor @('ClearTransientRevivals(phase);','"rescueChannels"','if (!nextFloor.HasValue) return;',
    'if (IsClient || life.phase == LifePhaseAlive) continue;', 'life.revivedDeaths = life.deaths;',
    'SetLifePhase(life, LifePhaseAlive, LifeReasonFloorLoad);','if (localMidRunGhostWaiting)','SetLocalRecoveryStart(0f);')
$methods = @('RunCleanupStepIsolated') + $shared | ForEach-Object { Method $life $_ }
$rev = 'ClearBossRevival ClearChestRevival ClearCookieRevival SetCoopChestMode'
$effects = 'ClearPlayerShotState ClearCoopPastDuel ClearSuperhotClock ClearNetworkChallengeRooms ClearRoomChallengePlaceables ClearGhostCorpses ClearAuthoredAudioPlayback'
$tail = 'ResetMapTeleportPending EndClientBossIntro ClearClientDisconnectExtras ClearBossDeathView ResetCameraZoomLeases ClearBossMusicState ClearTreadnaughtPresentation'
$floorDomains = 'coopSignals ClearHeroSacrifice ClearGunSoulReset ClearGunSoulRecoveryWorld ClearGhostShots ClearGhostCorpses ReleaseMinimapMarkers ClearGhostExploration ghostExploredRooms ClearRevivalTraversalTrace rescueChannels'
$labels = [regex]::Matches($floor,'RunCleanupStepIsolated\(phase, "(\w+)"') | ForEach-Object { $_.Groups[1].Value }
if (($labels -join ' ') -cne $floorDomains) { throw 'Unprotected or reordered floor domain' }
$expected = "$rev $effects $tail"
$stubs = foreach ($step in $expected.Split(' ')) {
    $arg = if ($step -eq 'SetCoopChestMode') { 'bool enabled' } else { '' }
    'void ' + $step + '(' + $arg + ') { Step("' + $step + '"); }'
}
$code = @"
using System;
using System.Collections.Generic;
public sealed class CleanupCloseoutProbe {
    List<string> trace = new List<string>();
    string fault, diagnostic;
    void Step(string domain) {
        trace.Add(domain);
        if (domain == fault) throw new InvalidOperationException("sentinel");
    }
    void LogBoth(string message) {
        diagnostic = message;
        throw new Exception("logger also failed");
    }
    $($methods -join [Environment]::NewLine)
    $($stubs -join [Environment]::NewLine)
    public int Run() {
        const string expected = "$expected";
        string[] steps = expected.Split(' ');
        foreach (string fail in steps) {
            trace.Clear(); fault = fail; diagnostic = null;
            ClearTransientRevivals("test");
            ClearClientLinkEffects("test");
            ClearClientLinkPresentation("test");
            if (String.Join(" ", trace.ToArray()) != expected || diagnostic == null ||
                !diagnostic.Contains("phase=test domain=" + fail + ":") || !diagnostic.Contains("sentinel"))
                throw new Exception("Bad isolation at " + fail);
        }
        return steps.Length;
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count = [CleanupCloseoutProbe]::new().Run()
"PASS: $count shared fault injections (logger also throws); $($labels.Count) floor-local isolation sites; disconnect/reconnect/floor order."
