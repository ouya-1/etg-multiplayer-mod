#requires -Version 7.0
param([string]$OutputDirectory, [string]$BaselineRevision = 'bc40264b', [switch]$KeepScratch)
$ErrorActionPreference = 'Stop'
$project = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$source = Join-Path $project 'src'
. (Join-Path $PSScriptRoot '../steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-shot-relay-'
try {
    $members = @{
        'EtgMultiplayerMod.cs' = @('Magic','MaxPeers')
        'EtgMultiplayerPlayerShots.cs' = @('MsgPlayerShots','MsgPlayerShotEnds','PlayerShotRecordSize',
            'PlayerShotTerminalReplay','PlayerShotSendDecision','PlayerShotKey','playerShotSequence','teammateShots',
            '?TeammateShotCapacity','?playerShotEndsSent','EndedShotsPerSlotCapacity','SlotEndedShots',
            'endedTeammateShotsBySlot','CreateEndedTeammateShotsBySlot',
            'IsTeammateShotEnded','MarkTeammateShotEnded','ClearEndedTeammateShotsForSlot','shotEndArrivalLogs',
            '?playerShotRelayNewEnds','RelayPlayerShotPacket','HandlePlayerShotEnds','?ClassifyPlayerShotEnds','?scratchShotEndIds')
        'EtgMultiplayerPlayerShotLease.cs' = @('PlayerShotHeaderSize','PlayerShotSourceOffset','PlayerShotOwnerLease',
            'playerShotOwners','playerShotLifetime','localPlayerShotOwner','PlayerShotPeer','IsCompletePlayerShotPacket',
            'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','TryPlayerShotOwner','BuildPlayerShotHeader','?WritePlayerShotHeader')
        'EtgMultiplayerPlayerShotProduction.cs' = @('PlayerShotProductionCapacity','PlayerShotQueuedPoseLifetime',
            'PlayerShotProductionContext','CapturePlayerShotProductionContext','PlayerShotProductionContextCurrent',
            '?PlayerShotRoute','PlayerShotProductionTarget','PlayerShotProductionEntry','playerShotProduction',
            '?playerShotProductionOrder','?playerShotProductionHead','?playerShotProductionTail','playerShotProductionCursor','playerShotLocalReserved',
            '?AddPlayerShotProduction','RemovePlayerShotProduction','playerShotProductionContext','playerShotAcceptedRecipients','playerShotProductionExpired',
            'CapturePlayerShotTarget','CapturePlayerShotTargets','?PlayerShotPeerUnchanged','?AcceptedPlayerShotTarget',
            'PlayerShotTargetIdentityCurrent','PlayerShotProductionEntryCurrent',
            'SamePlayerShotTarget','EnqueuePlayerShotRelay','playerShotEndScratch','playerShotLocalScratch','BuildPlayerShotProductionBatch',
            '?playerShotRelayCounts','?PlayerShotRecipient','?PendingPlayerShotRelayBirth','?UpdatePlayerShotDeliveries',
            '?PendingPlayerShotEnd','?PlayerShotEndQueue','?playerShotEndQueues','?playerShotEndIndices',
            '?PlayerShotEndOwnerCurrent','?PrunePlayerShotEnds','?QueuePlayerShotEnd','?SendPlayerShotEndBatch',
            '?PlayerShotEndBatchLimit','?sendingPlayerShotEnds','?SendPlayerShotEndBatchCore','?playerShotEndBatchIds',
            'PlayerShotEndRepeatWindow','PlayerShotProductionBatchCapacity','playerShotBatchBuffer',
            'playerShotProductionActive','playerShotProductionWouldBlock')
        'EtgMultiplayerProjectiles.cs' = @('ProjectileSnapshotInterval')
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    # Keep the original pooled-entry assertions on the last pre-queue layout too.
    foreach ($side in 'baseline','pooled','candidate') {
        $root = $source
        if ($side -ne 'candidate') {
            $revision = if ($side -eq 'baseline') { $BaselineRevision } else { 'c7be9f94' }
            $root = $run.Scratch
            foreach ($name in $members.Keys) {
                $lines = git -C $project show "${revision}:src/$name"
                if ($LASTEXITCODE) { throw "$revision missing $name" }
                [IO.File]::WriteAllLines((Join-Path $root $name), $lines)
            }
        }
        $slice = Join-Path $run.Scratch "$side.cs"
        & (Join-Path $project 'tools/extract_product_members.ps1') -Source $root -Out $slice -Members $members
        $exe = Join-Path $run.Scratch "$side.exe"
        $layout = if (Select-String -LiteralPath $slice -SimpleMatch 'int TargetCount {' -Quiet) { 'INLINE_TARGETS' } else { 'LIST_TARGETS' }
        if (Select-String -LiteralPath $slice -SimpleMatch 'class PlayerShotEndQueue' -Quiet) { $layout += ',QUEUED_ENDS' }
        $compile = Invoke-OfflineFixtureProcess $run $compiler @('/nologo','/langversion:5','/utf8output','/optimize+',"/define:$layout",
            '/nowarn:0649,0414,0169',"/out:$exe",$slice,(Join-Path $PSScriptRoot '../../offline/Networking/PlayerShotRelayTests.cs'),
            (Join-Path $source 'EtgMultiplayerProjectileWire.cs'),(Join-Path $source 'EtgMultiplayerCompatShotShellWire.cs'),
            (Join-Path $source 'EtgMultiplayerAllocA1Pilot.cs')) "$side-compile"
        if ($compile.ExitCode) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @() $side
        $test.Text
        if ($test.ExitCode) { throw "$side relay behavior failed" }
        $sizes = @{}
        foreach ($row in [regex]::Matches($test.Text, 'ALLOC (\w+)=(\d+)')) { $sizes[$row.Groups[1].Value] = [long]$row.Groups[2].Value }
        foreach ($case in 'update','repeatEnd') {
            if (!$sizes.ContainsKey($case) -or $sizes[$case] -ne 0) { throw "$side $case should remain allocation-free" }
        }
        if ($side -eq 'baseline') { $before = $sizes }
        else {
            foreach ($case in 'birth0','endOnly0','birth1','endOnly1','birth2','endOnly2') {
                if (!$before[$case] -or !$sizes.ContainsKey($case) -or $sizes[$case] -ge $before[$case]) { throw "$side $case allocation did not decrease" }
            }
        }
    }
} finally {
    if (!$KeepScratch) { Remove-OfflineFixtureScratch $run }
}
