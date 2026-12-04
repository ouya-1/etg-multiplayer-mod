#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory,
    [ValidateSet('All', 'None', 'UnsafeFallback', 'ThrowOnNoFloor', 'DropPending', 'DuplicateSpawn',
        'SkipFloorCheck', 'SkipDungeonCheck', 'SkipAbandonLog', 'SkipRollback',
        'SkipCapture', 'SkipThrottle', 'SkipCommitCheck', 'SkipDeferredRollback')]
    [string]$NegativeControl = 'All'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Get-Members([string]$Text, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $type = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    if ($type.Count -ne 1) { throw 'Plugin class must be unique.' }
    foreach ($name in $Names) {
        $matches = @($type[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($matches.Count -ne 1) { throw "Expected one product member: $name" }
        $matches[0].ToFullString()
    }
}

$members = @(
    'NpcGunslingPhase', 'NpcGunslingTask', 'NpcGunslingGroundContext', 'npcGunslingRewardLedger',
    'npcGunslingLastWakeRoom', 'npcGunslingDeliverDelegate', 'npcGunslingLogDelegate', 'npcGunslingTasks',
    'NpcGunslingAction', 'CaptureNpcGunslingTasks', 'FindNpcGunslingMachine', 'RestoreNpcGunslingTasks',
    'NpcGunslingFsmEnabled', 'NpcGunslingFsmDestroyed', 'LogNpcGunslingDeferred', 'DeliverNpcGunslingEntry',
    'TickNpcGunslingGroundRecovery', 'FindNpcGunslingPendingEntry',
    'AbandonNpcGunslingGround', 'RestoreNpcGunslingGround', 'CleanupNpcGunslingRestore'
)
$product = Get-Members ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerNpcGunslingTaskRecovery.cs'))) $members
$product += Get-Members ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerRecoveryCommit.cs'))) @(
    'RestoreClientJournalTransaction', 'CleanupClientRecoveryStage')
$product += Get-Members ([IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerRecoveryState.cs'))) @('RequireRecovery')
$reconnectText = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'EtgMultiplayerReconnect.cs'))
$reconnectTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($reconnectText)
$reconnectTick = @($reconnectTree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'TickClientRecovery'
})
if ($reconnectTick.Count -ne 1) { throw 'TickClientRecovery must be unique.' }
$reconnectBody = $reconnectTick[0].ToFullString()
$runtimeGate = $reconnectBody.IndexOf('if (!recoveryRuntimeEnabled) return;', [StringComparison]::Ordinal)
$clientGate = $reconnectBody.IndexOf('if (!IsClient || !sessionStarted)', [StringComparison]::Ordinal)
$dropTick = $reconnectBody.IndexOf('TickNpcGunslingGroundRecovery();', [StringComparison]::Ordinal)
$journalWait = $reconnectBody.IndexOf('if (clientRecoveryRequired)', [StringComparison]::Ordinal)
if ($runtimeGate -lt 0 -or $clientGate -le $runtimeGate -or $dropTick -le $clientGate -or $journalWait -le $dropTick) {
    throw 'Deferred Gunsling tick must run after runtime/client gates and before recovery-wait returns.'
}
Write-Host 'PASS TickClientRecovery runtime/client gates precede deferred drops and transaction wait follows'
$text = 'using System; using System.Collections.Generic; using System.IO; using Dungeonator; using UnityEngine; using HutongGames.PlayMaker; using HutongGames.PlayMaker.Actions; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($product -join "`n") + '} }'
$controls = if ($NegativeControl -eq 'All') {
    @('None', 'UnsafeFallback', 'ThrowOnNoFloor', 'DropPending', 'DuplicateSpawn', 'SkipFloorCheck',
        'SkipDungeonCheck', 'SkipAbandonLog', 'SkipRollback', 'SkipCapture',
        'SkipThrottle', 'SkipCommitCheck', 'SkipDeferredRollback')
} else { @($NegativeControl) }
$run = New-OfflineFixture $OutputDirectory 'etgm-gunsling-deferred-'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$results = [Collections.Generic.List[object]]::new()
try {
    foreach ($control in $controls) {
        $source = $text
        $expected = $null
        $old = $null
        $replacement = $null
        switch ($control) {
            'UnsafeFallback' {
                $old = 'if (!GroundDropPosition.TryResolve(playerRoom != null ? playerRoom : room, fallback, true, out position))'
                $replacement = 'if (false)'
                $expected = 'FAIL no_floor_commits_other_state'
            }
            'ThrowOnNoFloor' {
                $old = 'if (!GroundDropPosition.TryResolve(room, task.groundPosition, true, out position))'
                $replacement = 'RequireRecovery(GroundDropPosition.TryResolve(room, task.groundPosition, true, out position), "no floor"); if (false)'
                $expected = 'FAIL no_floor_commits_other_state'
            }
            'DropPending' {
                $old = 'task.groundDeliveryState = DeferredRewardDeliveryState.Pending;'; $replacement = ''
                $expected = 'FAIL no_floor_commits_other_state'
            }
            'DuplicateSpawn' {
                $old = "ApplyPickupState(task.ground, task.groundState, false);`r`n                task.groundDeliveryState = DeferredRewardDeliveryState.Spawned;"
                $replacement = 'ApplyPickupState(task.ground, task.groundState, false);'
                $expected = 'FAIL valid_floor_spawns_once'
            }
            'SkipFloorCheck' {
                $old = 'ctx.restore.floor != myFloor'; $replacement = 'false'
                $expected = 'FAIL floor_exit_abandons'
            }
            'SkipDungeonCheck' {
                $old = '!ReferenceEquals(ctx.restore.dungeon, gm.Dungeon)'; $replacement = 'false'
                $expected = 'FAIL dungeon_exit_abandons'
            }
            'SkipAbandonLog' {
                $old = 'NPC-GUNSLING-RECOVERY-DROP-ABANDONED:'; $replacement = 'silenced:'
                $expected = 'FAIL floor_exit_abandons'
            }
            'SkipRollback' {
                $old = 'AbandonNpcGunslingGround(task, "rollback");'
                $replacement = ''
                $expected = 'FAIL rollback_removes_pending'
            }
            'SkipCapture' {
                $old = 'else if (task.groundDeliveryState == DeferredRewardDeliveryState.Pending)'; $replacement = 'else if (false)'
                $expected = 'FAIL pending_capture_preserves_reward'
            }
            'SkipThrottle' {
                $old = 'entry.retryAt = Time.unscaledTime + DeferredRewardLedger.FastRetrySeconds;'; $replacement = 'entry.retryAt = 0f;'
                $expected = 'FAIL retry_uses_existing_throttle'
            }
            'SkipCommitCheck' {
                $old = 'if (!restore.completed || restore.failed) return false;'; $replacement = ''
                $expected = 'FAIL pending_waits_for_commit'
            }
            'SkipDeferredRollback' {
                $old = 'if (restore.completed && !applied)'; $replacement = 'if (false)'
                $expected = 'FAIL deferred_apply_failure_retires_and_cleans_spawn'
            }
        }
        if ($null -ne $old) {
            $source = $source.Replace("`r`n", "`n")
            $old = $old.Replace("`r`n", "`n")
            if ([regex]::Matches($source, [regex]::Escape($old)).Count -ne 1) { throw "MUTATION_TARGET_NOT_UNIQUE $control" }
            $source = $source.Replace($old, $replacement)
        }
        $caseDirectory = Join-Path $run.Scratch $control
        $null = New-Item -ItemType Directory -Path $caseDirectory
        $generated = Join-Path $caseDirectory 'Product.cs'
        [IO.File]::WriteAllText($generated, $source)
        $exe = Join-Path $caseDirectory 'GunslingDeferredDropTests.exe'
        $compile = Invoke-OfflineFixtureProcess $run $compiler @('/nologo', '/langversion:5', '/nowarn:0169,0414,0649,0162',
            "/out:$exe", $generated,
            (Join-Path $SourceDirectory 'EtgMultiplayerDeferredRewardLedger.cs'),
            (Join-Path $SourceDirectory 'EtgMultiplayerGroundDropPosition.cs'),
            (Join-Path $PSScriptRoot 'GunslingDeferredDropTests.cs')) "compile_$control"
        if ($compile.ExitCode -ne 0) { throw "COMPILE_FAILED ${control}: $($compile.Text)" }
        $test = Invoke-OfflineFixtureProcess $run $exe @() "test_$control"
        if ($control -eq 'None') {
            Write-Host $test.Text.TrimEnd()
            if ($test.ExitCode -ne 0) { throw "POSITIVE_FAILED: $($test.Text)" }
        } elseif ($test.ExitCode -ne 1 -or !$test.Text.Contains($expected)) {
            throw "NEGATIVE_NOT_REJECTED ${control}: expected $expected; $($test.Text)"
        }
        $results.Add([ordered]@{ control = $control; status = 'PASS'; testExit = $test.ExitCode; expected = $expected })
    }
    [ordered]@{
        status = 'PASS'; controls = $results; nativeUnity = $false; window = 'NOT_USED'
        boundaries = 'Actual recovery transaction, task install/capture/cleanup, ground resolver and throttled deferred tick; recovery caller ordering checked statically. Unity, FSM execution, inventory apply and unrelated NPC mechanisms are fixture adapters.'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
    Write-Host "ALL_GUNSLING_DEFERRED_CONTROLS_PASSED count=$($results.Count)"
} finally { Remove-OfflineFixtureScratch $run }
