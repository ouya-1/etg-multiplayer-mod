#requires -Version 7.0
# 8dfc11ca introduced five-tier priority. Keep the exact TRACE oracle against
# that pre-pool scheduler: bc40264b grouped mixed-window retries differently.
param([string]$OutputDirectory, [string]$BaselineRevision = '994fd833', [switch]$KeepScratch)
$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$source = Join-Path $project 'src'
. (Join-Path $PSScriptRoot '../../support/steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-shot-flush-'
try {
    $members = @{
        'EtgMultiplayerPlayerShotProduction.cs' = @('PlayerShotProductionScanBudget','PlayerShotSendBudget',
            'PlayerShotProductionBatchCapacity','PlayerShotQueuedPoseLifetime','?PlayerShotRenewAge','PlayerShotEndRepeatWindow',
            'PlayerShotProductionContext','?PlayerShotRoute','PlayerShotProductionTarget','PlayerShotProductionEntry',
            'playerShotBatchScratch','playerShotTargetScratch','playerShotEndScratch','playerShotLocalScratch',
            'playerShotVersionScratch','playerShotBatchBuffer','playerShotPreviousBatchBuffer','playerShotPackedBuffer',
            'playerShotProductionWouldBlock','?PlayerShotTargetCurrent','PlayerShotTargetDue','SamePlayerShotTarget','BuildPlayerShotProductionBatch',
            'FlushPlayerShotProduction','PlayerShotModelNextInterval',
            '?PendingPlayerShotRelayBirth','?UpdatePlayerShotDeliveries','?PendingPlayerShotEnd','?PlayerShotEndQueue',
            '?playerShotEndQueues','?playerShotEndIndices','?playerShotEndRetrySlot','?PlayerShotEndOwnerCurrent',
            '?PrunePlayerShotEnds','?QueuePlayerShotEnd','?FlushPlayerShotEnds','?SendPlayerShotEndBatch',
            '?PlayerShotEndBatchLimit','?sendingPlayerShotEnds','?SendPlayerShotEndBatchCore','?playerShotEndBatchIds',
            'playerShotProductionActive','playerShotProductionCapacityDrops')
        'EtgMultiplayerPlayerShots.cs' = @('MsgPlayerShots','MsgPlayerShotEnds','PlayerShotRecordSize',
            'PlayerShotTerminalReplay','PlayerShotSendDecision','PlayerShotModelKeepaliveSeconds','PlayerShotModelWarmupSeconds',
            'PlayerShotHighDensityHighThreshold','PlayerShotHighDensityHighInterval','PlayerShotHighDensityMidThreshold',
            'PlayerShotHighDensityMidInterval','PlayerShotNonModelInterval','playerShotFramesSent','playerShotReplayFramesSent',
            'playerShotModelEncodeTicks')
        'EtgMultiplayerPlayerShotLease.cs' = @('PlayerShotHeaderSize','PlayerShotOwnerLease','PlayerShotSourceOffset','?WritePlayerShotHeader')
        'EtgMultiplayerProjectiles.cs' = @('ProjectileSnapshotInterval')
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    # R32B moved ends off the pose lease; R36B prioritized near-expiry renewals.
    # Preserve the R34C trace check on R35, the last pre-renewal revision.
    # Use R36B for current ordering, still enforcing the R34C dense-check ceilings.
    $revisions = @{baseline=$BaselineRevision; legacy='c7be9f94'; queued='e9717235'; preRenewal='323dd30a'; renewal='5675beb3'}
    foreach ($side in 'baseline','legacy','queued','preRenewal','renewal','candidate') {
        $root = $source
        if ($side -ne 'candidate') {
            if (!$BaselineRevision) { continue }
            $revision = $revisions[$side]
            $root = $run.Scratch
            foreach ($name in $members.Keys) {
                $lines = git --no-lazy-fetch --no-optional-locks -C $project show --no-textconv --no-ext-diff "${revision}:src/$name"
                if ($LASTEXITCODE) { throw "$revision missing $name" }
                [IO.File]::WriteAllLines((Join-Path $root $name), $lines)
            }
        }
        $slice = Join-Path $run.Scratch "$side.cs"
        $fixture = Join-Path $PSScriptRoot 'PlayerShotFlushTests.cs'
        $extra = @()
        if ($side -eq 'candidate') {
            . (Join-Path $project 'tools/test_input_index.ps1')
            $inputs = @(Get-EtgmSourceFile $source | Where-Object Name -in 'EtgMultiplayerPlayerShotProduction.cs',
                'EtgMultiplayerPlayerShotLease.cs','PlayerShotShapeWire.cs')
            $index = New-TestInputIndex -SourceFiles $inputs.FullName
            $types = @{
                PlayerShotProductionFlow = @('Entry','Target','Context','Route','ShotCaptureCore','shotCapture') +
                    @($members['EtgMultiplayerPlayerShotProduction.cs'] -replace '^\?' | Where-Object {
                        $_ -notin 'PlayerShotProductionEntry','PlayerShotProductionContext','PlayerShotProductionTarget','PlayerShotRoute','playerShotProductionCapacityDrops'
                    })
                PlayerShotLeasePolicy = @('PlayerShotHeaderSize','WritePlayerShotHeader')
                PlayerShotShapeWire = @('HeaderSize')
            }
            $body = foreach ($type in $types.Keys) {
                $declaration = (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$type").Node
                $required = $types[$type]
                $selected = foreach ($node in $declaration.Members) {
                    $names = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                        $node.Declaration.Variables.Identifier.ValueText
                    } else { $node.Identifier.ValueText }
                    if (@($names | Where-Object { $_ -cin $required }).Count) { $node.ToString() }
                }
                if ($selected.Count -ne $required.Count) { throw "Missing or ambiguous $type flush dependencies" }
                if ($type -eq 'PlayerShotShapeWire') { 'static class PlayerShotShapeWire {' }
                $selected
                if ($type -eq 'PlayerShotShapeWire') { '}' }
            }
            $flow = Join-Path $run.Scratch 'Flow.cs'
            $code = "using System; using System.Collections.Generic; using UnityEngine;`n" +
                "using Lease = EtgMultiplayer.EtgMultiplayerPlugin.PlayerShotOwnerLease;`n" +
                "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($body -join "`n") + "`n} }"
            [IO.File]::WriteAllText($flow, $code)
            $testSource = [IO.File]::ReadAllText($fixture)
            $shellStart = $testSource.IndexOf('static class CompatShotShell')
            $testSource = $testSource.Remove($shellStart, $testSource.IndexOf('struct PeerHandle') - $shellStart)
            $testSource = "using PlayerShotProductionEntry = EtgMultiplayer.EtgMultiplayerPlugin.Entry;`n" + $testSource.
                Replace('class PlayerController', 'internal class PlayerController').
                Replace('struct PeerHandle', 'internal struct PeerHandle').Replace('class Peer', 'internal class Peer').
                Replace('enum SendResult', 'internal enum SendResult').Replace('bool playerShotShell,', 'bool playerShotShell, associatedMeshes,').
                Replace('= PlayerShotSendDecision.Correction;', '= (byte)PlayerShotSendDecision.Correction;').
                Replace('= (PlayerShotSendDecision)random.Next(5);', '= (byte)(PlayerShotSendDecision)random.Next(5);')
            $fixture = Join-Path $run.Scratch 'Flush.cs'
            [IO.File]::WriteAllText($fixture, ($testSource -creplace '(\w+)\.local\.', '((PlayerShot)$1.local).'))
            $extra = @($flow, (Join-Path $PSScriptRoot 'PlayerShotFlushPort.cs'), (Join-Path $source 'Networking/EtgMultiplayerCompatShotShellWire.cs'))
            $members.Remove('EtgMultiplayerPlayerShotProduction.cs')
            $members.Remove('EtgMultiplayerPlayerShotLease.cs')
            $members['EtgMultiplayerBigShotgun.cs'] = @('PlayerShotOwnerLease')
        }
        & (Join-Path $project 'tools/extract_product_members.ps1') -Source $root -Out $slice -Members $members
        $exe = Join-Path $run.Scratch "$side.exe"
        if ($side -eq 'candidate') {
            $layout = 'SCALAR_RELAY,SHARED_ROUTE,QUEUED_ENDS'
        } else {
            $layout = if (Select-String -LiteralPath $slice -SimpleMatch 'void WritePlayerShotHeader(' -Quiet) { 'SCALAR_RELAY' } else { 'ARRAY_RELAY' }
            if (Select-String -LiteralPath $slice -SimpleMatch 'class PlayerShotRoute' -Quiet) { $layout += ',SHARED_ROUTE' }
            if (Select-String -LiteralPath $slice -SimpleMatch 'int TargetCount {' -Quiet) { $layout += ',INLINE_TARGETS' }
            if (Select-String -LiteralPath $slice -SimpleMatch 'class PlayerShotEndQueue' -Quiet) { $layout += ',QUEUED_ENDS' }
        }
        $arguments = @('/nologo','/langversion:5','/utf8output','/optimize+',"/define:$layout",
            '/nowarn:0649,0414,0169',"/out:$exe",$slice,(Join-Path $source 'Networking/EtgMultiplayerProjectileWire.cs'), $fixture) + $extra
        $compile = Invoke-OfflineFixtureProcess $run $compiler $arguments "$side-compile"
        if ($compile.ExitCode) { throw $compile.Text }
        $test = Invoke-OfflineFixtureProcess $run $exe @() $side
        $test.Text -split '\r?\n' | Where-Object { $_ -and $_ -notlike 'TRACE *' } | Select-Object -Last 12
        if ($test.ExitCode) { throw "$side player shot flush failed" }
        $trace = @($test.Text -split '\r?\n' | Where-Object { $_ -like 'TRACE *' })
        $dense = [regex]::Matches($test.Text, 'DENSE ending=(\w+) attempts=(\d+) entryChecks=(\d+) identityChecks=(\d+)')
        if (!$trace.Count -or $dense.Count -ne 2) { throw "$side missing TRACE or DENSE results" }
        if ($side -in 'baseline','queued','renewal') {
            $original = $trace; $reference = $revision
            if ($side -ne 'renewal') { $before = $dense }
        }
        elseif ($BaselineRevision) {
            if ($trace.Count -ne $original.Count) {
                throw "Different transmission counts ($reference vs $side): $($original.Count) vs $($trace.Count)"
            }
            for ($index = 0; $index -lt $trace.Count; $index++) {
                if ($original[$index] -cne $trace[$index]) { throw "Order/outcome mismatch: $($original[$index]) vs $($trace[$index])" }
            }
            "Transmission traces match: $($trace.Count) attempts ($reference vs $side)"
            foreach ($index in 0,1) {
                if ($dense[$index].Groups[1].Value -cne $before[$index].Groups[1].Value -or
                    $dense[$index].Groups[2].Value -ne $before[$index].Groups[2].Value) { throw 'Different dense send cases' }
                if ([int]$dense[$index].Groups[3].Value -gt [int]$before[$index].Groups[3].Value -or
                    [int]$dense[$index].Groups[4].Value -gt [int]$before[$index].Groups[4].Value) {
                    throw "Dense window checks increased (ending=$($dense[$index].Groups[1].Value))"
                }
            }
        }
    }
} finally {
    if (!$KeepScratch) { Remove-OfflineFixtureScratch $run }
}
