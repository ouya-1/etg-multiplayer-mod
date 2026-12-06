#requires -Version 7.0
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$srcDir = Join-Path $project 'src'
$rulesPath = Join-Path $srcDir 'EtgMultiplayerSettlementFlowRules.cs'
$summaryPath = Join-Path $srcDir 'EtgMultiplayerDeathSummary.cs'
$exitPath = Join-Path $srcDir 'EtgMultiplayerResultExit.cs'
$modPath = Join-Path $srcDir 'EtgMultiplayerMod.cs'
$scoreboardPath = Join-Path $srcDir 'EtgMultiplayerScoreboard.cs'
$termPath = Join-Path $srcDir 'EtgMultiplayerTerminalCoordination.cs'
$guidePath = Join-Path $srcDir 'EtgMultiplayerGuideDeathReplay.cs'
$convictPath = Join-Path $srcDir 'EtgMultiplayerConvictDeathReplay.cs'
$teamPath = Join-Path $srcDir 'EtgMultiplayerTeamSettlement.cs'
$fixturePath = Join-Path $PSScriptRoot 'SettlementFlowRulesTests.cs'

$summaryText = [IO.File]::ReadAllText($summaryPath)
foreach ($needle in @(
    'SettlementFlowRules.ResolveLocalSlot(',
    'SettlementFlowRules.ResolveDefaultSummarySlot(',
    'SettlementFlowRules.ComputeNextSummarySlot(',
    'SettlementFlowRules.ShouldIncludeSummarySlot(',
    'SettlementFlowRules.ShouldRefreshMissingEquipment(',
    'RefreshMissingTeammateEquipment(',
    'deathSummaryAppliedPage',
    'PollDeathSummarySwitchInput(',
    'HandleDeathSummarySwitch(',
    'ProcessMarkup = true',
    'GetAutosizeWidth()',
    'Quantize(4f)',
    'DeathSummaryStats(slot)'
)) {
    if ($summaryText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_DEATH_SUMMARY_FIX_$needle"
    }
}

$exitText = [IO.File]::ReadAllText($exitPath)
foreach ($needle in @(
    'InitializeLeftPage',
    'DoQuickRestart',
    'DoMainMenu',
    'CloseAmmonomiconForFoyerExit',
    'LeaveMultiplayerToMainMenu',
    'RestartToFoyer',
    'SUPERBOSSRUSH',
    'SettlementFlowRules.IsCoordinatedFoyerRestart',
    'ApplyClientCoopPastDuelSettlement',
    'SettlementFlowRules.ShouldApplyClientCoopPastDuelSettlement',
    'TeamSettlementCursorPrefix',
    'GameCursorController',
    'ShouldForceCustomSettlementSystemCursor',
    'CursorLockMode.None'
)) {
    if ($exitText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_RESULT_EXIT_HOOK_$needle"
    }
}

$scoreboardText = [IO.File]::ReadAllText($scoreboardPath)
if ($scoreboardText.IndexOf('ApplyClientCoopPastDuelSettlement();', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_SCOREBOARD_COOP_DUEL_CALL'
}

$termText = [IO.File]::ReadAllText($termPath)
foreach ($needle in @('clientEndingReplayAborted', 'if (clientEndingReplayAborted) return false;')) {
    if ($termText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_TERMINAL_ABORT_UNBLOCK_$needle"
    }
}
foreach ($replayPath in @($guidePath, $convictPath)) {
    $replayText = [IO.File]::ReadAllText($replayPath)
    if ($replayText.IndexOf('clientEndingReplayAborted = true;', [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_REPLAY_ABORT_UNBLOCK_$replayPath"
    }
}

$teamText = [IO.File]::ReadAllText($teamPath)
foreach ($needle in @('"解散房间"', '"退出房间"', 'LeaveMultiplayerToMainMenu();', 'Cursor.visible = true;', 'CursorLockMode.None;')) {
    if ($teamText.IndexOf($needle, [StringComparison]::Ordinal) -lt 0) {
        throw "MISSING_TEAM_SETTLEMENT_EXIT_$needle"
    }
}

$modText = [IO.File]::ReadAllText($modPath)
if ($modText.IndexOf('InstallResultExitHooks(', [StringComparison]::Ordinal) -lt 0) {
    throw 'MISSING_INSTALL_RESULT_EXIT_HOOKS_CALL'
}
Write-Output 'PASS source-wiring-contracts'

$tempOut = Join-Path ([IO.Path]::GetTempPath()) ('etgm-settlement-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $tempOut
try {
    $exePath = Join-Path $tempOut 'SettlementFlowRulesTests.exe'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $out = @(& $compiler /nologo /noconfig /utf8output /langversion:5 /debug- /target:exe "/out:$exePath" /reference:System.dll $rulesPath $fixturePath 2>&1 | ForEach-Object { "$_" })
    if ($LASTEXITCODE -ne 0) {
        $out | ForEach-Object { Write-Output $_ }
        throw 'SETTLEMENT_TEST_COMPILE_FAILED'
    }
    $run = @(& $exePath 2>&1 | ForEach-Object { "$_" })
    foreach ($line in $run) { Write-Output $line }
    if ($LASTEXITCODE -ne 0 -or -not ($run -contains 'SUMMARY PASS')) {
        throw 'SETTLEMENT_TESTS_FAILED'
    }
} finally {
    if (Test-Path -LiteralPath $tempOut) { Remove-Item -LiteralPath $tempOut -Recurse -Force }
}
