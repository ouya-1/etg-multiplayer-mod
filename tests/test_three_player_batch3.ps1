#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('All','None','SkipAtlasSync','AllowPitWhenRecorded','AllowPitInScan','SkipFallbackFalse','ReintroduceDefaultFontOverride','BlockSettleOnLootFail','SkipPunchoutRetryThrottle','OxAdvanceState3OnFail','GunslingThrowOnNoFloor','PunchoutRawFallback','PunchoutCacheWithoutData','PunchoutCacheNullRoom','PunchoutNoResetWarning','PunchoutOverwritePending','PunchoutRetryWhilePaused','PunchoutOtherRoomFloor')]
    [string]$NegativeControl = 'All'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')

$controls = if ($NegativeControl -eq 'All') {
    @('None','SkipAtlasSync','AllowPitWhenRecorded','AllowPitInScan','SkipFallbackFalse','ReintroduceDefaultFontOverride','BlockSettleOnLootFail','SkipPunchoutRetryThrottle','OxAdvanceState3OnFail','GunslingThrowOnNoFloor','PunchoutRawFallback','PunchoutCacheWithoutData','PunchoutCacheNullRoom','PunchoutNoResetWarning','PunchoutOverwritePending','PunchoutRetryWhilePaused','PunchoutOtherRoomFloor')
} else {
    @($NegativeControl)
}

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Members([string]$Path, [string]$TypeName, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path))
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw "Parse error in ${Path}: $($errors[0])" }
    $emitted = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq $TypeName -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($nodes.Count -ne 1) { throw "Expected one $TypeName.$name in $Path; found $($nodes.Count)" }
        if ($emitted.Add($nodes[0].SpanStart)) { $nodes[0].ToFullString() }
    }
}

$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$run = New-OfflineFixture $OutputDirectory 'etgm-batch3-2142-2143-'
$results = [Collections.Generic.List[object]]::new()

try {
    foreach ($control in $controls) {
        $caseDir = Join-Path $run.Scratch $control
        $caseSrc = Join-Path $caseDir 'src'
        $null = New-Item -ItemType Directory -Path $caseSrc -Force

        $files = @(
            'EtgMultiplayerLabelFont.cs',
            'EtgMultiplayerGroundDropPosition.cs',
            'EtgMultiplayerPacketSlice.cs',
            'EtgMultiplayerMinigameAuthorityWire.cs',
            'EtgMultiplayerMinigameAuthorityState.cs',
            'EtgMultiplayerParallelPunchoutState.cs',
            'EtgMultiplayerNpcOxSourceWire.cs',
            'EtgMultiplayerProtocol.cs',
            'EtgMultiplayerMinigameAuthority.cs',
            'EtgMultiplayerMenu.cs',
            'EtgMultiplayerPersonalPause.cs',
            'EtgMultiplayerMidRunJoin.cs',
            'EtgMultiplayerNpcOxSources.cs',
            'EtgMultiplayerNpcGunslingTaskRecovery.cs',
            'EtgMultiplayerRecoveryState.cs'
        )
        foreach ($file in $files) {
            Copy-Item -LiteralPath (Join-Path $SourceDirectory $file) -Destination (Join-Path $caseSrc $file) -Force
        }

        $expectedFail = $null
        if ($control.StartsWith('Punchout')) {
            $target = Join-Path $caseSrc 'EtgMultiplayerMinigameAuthority.cs'
            $content = [IO.File]::ReadAllText($target)
            $old = ''; $replacement = ''
            switch ($control) {
                'PunchoutRawFallback' {
                    $old = 'out parallelPunchoutLootPositions[6 + index], ref fallbackCount)) return false;'
                    $replacement = 'out parallelPunchoutLootPositions[6 + index], ref fallbackCount)) parallelPunchoutLootPositions[6 + index] = fallbackPos;'
                    $content = $content.Replace('out parallelPunchoutLootPositions[index], ref fallbackCount)) return false;',
                        'out parallelPunchoutLootPositions[index], ref fallbackCount)) parallelPunchoutLootPositions[index] = fallbackPos;')
                    $expectedFail = 'FAIL punchout_no_floor_preserves_pending_then_spawns_once'
                }
                'PunchoutCacheWithoutData' {
                    $old = 'if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;'
                    $replacement = 'if (gm == null || gm.Dungeon == null) return false;'
                    $expectedFail = 'FAIL punchout_anchor_requires_data_and_room_before_caching'
                }
                'PunchoutCacheNullRoom' {
                    $old = 'if (targetRoom == null) return false;'
                    $expectedFail = 'FAIL punchout_anchor_requires_data_and_room_before_caching'
                }
                'PunchoutNoResetWarning' {
                    $old = 'PARALLEL-PUNCHOUT-LOOT-ABANDONED:'
                    $replacement = 'MUTATED-RESET:'
                    $expectedFail = 'FAIL punchout_reset_warns_about_settled_unpaid_loot'
                }
                'PunchoutOverwritePending' {
                    $old = "if (parallelPunchoutLootPending)`r`n            {"
                    if (!$content.Contains($old)) { $old = "if (parallelPunchoutLootPending)`n            {" }
                    $replacement = 'if (false) {'
                    $expectedFail = 'FAIL punchout_new_session_resolves_or_warns_previous_loot'
                }
                'PunchoutRetryWhilePaused' {
                    $old = 'if ((gm != null && gm.IsPaused) || Time.timeScale <= 0f) return;'
                    $expectedFail = 'FAIL punchout_pending_retry_pauses'
                }
                'PunchoutOtherRoomFloor' {
                    $old = '&& data[Mathf.FloorToInt(resolved.x), Mathf.FloorToInt(resolved.y)].parentRoom == targetRoom'
                    $expectedFail = 'FAIL punchout_other_room_floor_keeps_pending'
                }
            }
            if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
            [IO.File]::WriteAllText($target, $content.Replace($old, $replacement))
        }
        switch ($control) {
            'SkipAtlasSync' {
                $target = Join-Path $caseSrc 'EtgMultiplayerLabelFont.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (bitmap != null) label.Atlas = bitmap.Atlas;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'if (false) label.Atlas = bitmap.Atlas;'))
                $expectedFail = 'FAIL label_font_syncs_bitmap_atlas'
            }
            'AllowPitWhenRecorded' {
                $target = Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (recorded && cell.type == CellType.FLOOR) return true;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'if (recorded && cell.type != CellType.WALL) return true;'))
                $expectedFail = 'FAIL drop_pit_and_covered_pit_relocate_to_nearest_floor'
            }
            'AllowPitInScan' {
                $target = Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (cell.type != CellType.FLOOR || cell.isOccupied || cell.containsTrap'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'if (cell.type == CellType.WALL || cell.isOccupied || cell.containsTrap'))
                $expectedFail = 'FAIL drop_pit_and_covered_pit_relocate_to_nearest_floor'
            }
            'SkipFallbackFalse' {
                $target = Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'return found;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'return true;'))
                $expectedFail = 'FAIL drop_no_valid_floor_falls_back_false'
            }
            'ReintroduceDefaultFontOverride' {
                $target = Join-Path $caseSrc 'EtgMultiplayerMinigameAuthority.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'label.name = "EtgmPunchoutResult";'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, $old + "`n            label.Font = manager.DefaultFont;"))
                $expectedFail = 'FAIL punchout_hud_font_atlas_paired'
            }
            'BlockSettleOnLootFail' {
                $target = Join-Path $caseSrc 'EtgMultiplayerMinigameAuthority.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (SpawnParallelPunchoutLoot(terminal.TeamKeys, terminal.Rewards))'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                $mutated = $content.Replace(
                    'ParallelPunchoutTerminal terminal = parallelPunchoutState.ComputeTerminal();',
                    'ParallelPunchoutTerminal terminal = parallelPunchoutState.ComputeTerminal(); if (!SpawnParallelPunchoutLoot(terminal.TeamKeys, terminal.Rewards)) return;'
                )
                [IO.File]::WriteAllText($target, $mutated)
                $expectedFail = 'FAIL punchout_settle_missing_anchor_settles_once_and_throttles_retry'
            }
            'SkipPunchoutRetryThrottle' {
                $target = Join-Path $caseSrc 'EtgMultiplayerMinigameAuthority.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (now < parallelPunchoutLootRetryAt) return;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, ''))
                $expectedFail = 'FAIL punchout_settle_missing_anchor_settles_once_and_throttles_retry'
            }
            'OxAdvanceState3OnFail' {
                $target = Join-Path $caseSrc 'EtgMultiplayerNpcOxSources.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'source.State = 1;'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'source.State = 3;'))
                $expectedFail = 'FAIL ox_death_unresolved_holds_pending_not_state3'
            }
            'GunslingThrowOnNoFloor' {
                $target = Join-Path $caseSrc 'EtgMultiplayerNpcGunslingTaskRecovery.cs'
                $content = [IO.File]::ReadAllText($target)
                $old = 'if (!GroundDropPosition.TryResolve(room, task.groundPosition, true, out position))'
                if (!$content.Contains($old)) { throw "MUTATION_TARGET_MISSING: $control" }
                [IO.File]::WriteAllText($target, $content.Replace($old, 'RequireRecovery(GroundDropPosition.TryResolve(room, task.groundPosition, true, out position), "Gunsling ground reward has no floor cell."); if (false)'))
                $expectedFail = 'FAIL gunsling_recovery_no_floor_retains_pending'
            }
        }

        $minigameMembers = Get-Members (Join-Path $caseSrc 'EtgMultiplayerMinigameAuthority.cs') 'EtgMultiplayerPlugin' @(
            'PunchoutPart', 'PunchoutView',
            'ParallelPunchoutLootRetrySeconds', 'parallelPunchoutLootPositions', 'parallelPunchoutLootPending',
            'parallelPunchoutLootTerminal', 'parallelPunchoutLootRetryAt', 'parallelPunchoutCachedRoom',
            'parallelPunchoutCachedBasePos', 'parallelPunchoutHasCachedAnchor',
            'parallelPunchoutMode', 'parallelPunchoutState', 'parallelPunchoutLocal', 'parallelPunchoutPendingOutcome',
            'parallelPunchoutActiveSessionId', 'parallelPunchoutStartFlags', 'parallelPunchoutStartResendTimer',
            'parallelPunchoutSyncTimer', 'parallelPunchoutPitfallHeld', 'parallelPunchoutSpawningOutcome',
            'parallelPunchoutPostFightSpawned', 'parallelPunchoutClientFinished', 'parallelPunchoutClientFinalReport',
            'parallelPunchoutSettledSessionId', 'parallelPunchoutHasLastTerminal', 'parallelPunchoutLastTerminal',
            'parallelPunchoutSessionCounter', 'StartHostParallelPunchout',
            'parallelPunchoutTerminalRetryAt', 'parallelPunchoutLastStatus', 'parallelWaitingLabel',
            'minigameView', 'minigameResultLabel', 'minigameResultTimer', 'minigameTerminalOutcome',
            'minigameTerminalWinner', 'minigameTerminalKeys', 'minigameTerminalRewards', 'minigameSequence',
            'minigameAuthority', 'minigameSourcePrefab', 'ParallelPunchoutMaxTotalSeconds', 'ParallelPunchoutMaxWaitAfterFirstSeconds',
            'TickParallelPunchout', 'TickPendingParallelPunchoutLoot', 'SettleHostParallelPunchout',
            'SpawnParallelPunchoutLoot', 'TryResolveParallelPunchoutAnchor', 'ResolveParallelPunchoutDrop',
            'ClearParallelPunchoutRuntime', 'ApplyPunchoutHud', 'CreatePunchoutHudLabel',
            'UpdateParallelPunchoutWaitingHud', 'ShowParallelMinigameResult', 'HideParallelWaitingHud',
            'HideMinigameHud', 'ClearMinigameResult', 'FindPunchoutHudSprite', 'FindPunchoutHudLabel',
            'HidePunchoutHudExtras', 'PathFrom', 'ClampPhase', 'ClampHealthPct', 'CopyPunchoutRewards',
            'SetParallelPunchoutPitfallHeld', 'BroadcastParallelPunchoutStatus',
            'SampleLocalParallelProgress', 'SendClientParallelProgress'
        )
        $oxMembers = Get-Members (Join-Path $caseSrc 'EtgMultiplayerNpcOxSources.cs') 'EtgMultiplayerPlugin' @(
            'NpcOxPendingDropTimeoutSeconds', 'PendingNpcOxDrop', 'NpcOxOwner',
            'npcOxOwners', 'npcOxLocal', 'npcOxArmDrop', 'npcOxBalloonDrop',
            'npcOxCarrierBalloon', 'npcOxShownCarrier', 'npcOxSendTimer', 'npcOxAwaitingSnapshot', 'npcOxAllocating',
            'NpcOxDeathPostfix', 'ResolvePendingNpcOxDrops', 'AssignNpcOxCarriers',
            'ShowNpcOxSources', 'ObserveNpcOxSourceLoss', 'AcceptNpcOxReport', 'NpcOxTileset'
        )
        $gunslingMembers = Get-Members (Join-Path $caseSrc 'EtgMultiplayerNpcGunslingTaskRecovery.cs') 'EtgMultiplayerPlugin' @(
            'NpcGunslingPhase', 'NpcGunslingTask', 'RestoreNpcGunslingGround', 'NpcGunslingGroundTimeoutSeconds', 'NpcGunslingGroundRetrySeconds',
            'npcGunslingTasks', 'TickNpcGunslingGroundRecovery', 'AbandonNpcGunslingGround'
        )
        $recoveryMembers = Get-Members (Join-Path $caseSrc 'EtgMultiplayerRecoveryState.cs') 'EtgMultiplayerPlugin' @(
            'RequireRecovery'
        )
        $wireMembers = Get-Members (Join-Path $caseSrc 'EtgMultiplayerProtocol.cs') 'WireProtocol' @(
            'Magic', 'DatagramBudget', 'EnvelopeSize', 'MaxInnerPayload'
        )

        $generatedPath = Join-Path $caseDir 'ExtractedBatch3Members.cs'
        $generatedSource = "using System;`nusing System.Collections.Generic;`nusing System.IO;`nusing Dungeonator;`nusing UnityEngine;`nnamespace EtgMultiplayer { public static class WireProtocol {`n" +
            ($wireMembers -join "`n") + "`n} public partial class EtgMultiplayerPlugin {`n" +
            ($minigameMembers -join "`n") + "`n" +
            ($oxMembers -join "`n") + "`n" +
            ($gunslingMembers -join "`n") + "`n" +
            ($recoveryMembers -join "`n") + "`n} }`n"
        [IO.File]::WriteAllText($generatedPath, $generatedSource, [Text.UTF8Encoding]::new($false))

        $exePath = Join-Path $caseDir 'ThreePlayerBatch3Tests.exe'
        $compile = Invoke-OfflineFixtureProcess $run $compiler @(
            '/nologo',
            '/langversion:5',
            '/nowarn:0169,0414,0649',
            "/out:$exePath",
            (Join-Path $caseSrc 'EtgMultiplayerLabelFont.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerGroundDropPosition.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerPacketSlice.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerMinigameAuthorityWire.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerMinigameAuthorityState.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerParallelPunchoutState.cs'),
            (Join-Path $caseSrc 'EtgMultiplayerNpcOxSourceWire.cs'),
            $generatedPath,
            (Join-Path $PSScriptRoot 'ThreePlayerBatch3Tests.cs')
        ) ("compile_$control")
        if ($compile.ExitCode -ne 0) { throw "COMPILE_FAILED ($control):`n$($compile.Text)" }

        $test = Invoke-OfflineFixtureProcess $run $exePath @($caseSrc) ("test_$control")
        Write-Host "=== CONTROL: $control ==="
        Write-Host $test.Text.TrimEnd()

        if ($control -eq 'None') {
            if ($test.ExitCode -ne 0) { throw "POSITIVE_CONTROL_FAILED:`n$($test.Text)" }
        } else {
            if ($test.ExitCode -ne 1 -or !$test.Text.Contains($expectedFail)) {
                throw "NEGATIVE_CONTROL_NOT_REJECTED ($control): expected '$expectedFail', exit=$($test.ExitCode)`n$($test.Text)"
            }
        }
        $results.Add([ordered]@{
            control = $control
            compileExit = $compile.ExitCode
            testExit = $test.ExitCode
            expectedFail = $expectedFail
            status = 'PASS'
        })
    }

    [ordered]@{
        issues = @('#2142', '#2143')
        status = 'PASS'
        controls = $results
        nativeUnityExecution = $false
        window = 'NOT_USED'
    } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
    Write-Host "ALL_BATCH3_CONTROLS_PASSED count=$($results.Count)"
} finally {
    Remove-OfflineFixtureScratch $run
}
