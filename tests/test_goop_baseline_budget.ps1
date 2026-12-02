#requires -Version 7.0
<#
.SYNOPSIS
    R1 (lane 252-a1, plan 6.2): offline budget/expiry/integrity contracts for the staged goop
    baseline install, plus source-level assertions for the R1 scope.

.DESCRIPTION
    The pure helper class GoopBaselineBudgetMath is sliced verbatim out of the product source
    and compiled against tests/GoopBaselineBudgetTests.cs. The semantic mutations must each
    make the same test fail (negative controls, same style as test_goop_op_field_width.ps1).

    No Unity reference and no native execution: this is a pure csc offline gate.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = Join-Path $root ('build/goop-baseline-budget-' + $stamp)
New-Item -ItemType Directory -Force $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }
$baseline = Join-Path $root 'src/EtgMultiplayerGoopBaseline.cs'
$test = Join-Path $PSScriptRoot 'GoopBaselineBudgetTests.cs'
$text = [IO.File]::ReadAllText($baseline)
$nl = [Environment]::NewLine

$class = [regex]::Matches($text, '(?ms)^        private static class GoopBaselineBudgetMath\b.*?^        \}')
if ($class.Count -ne 1) { throw 'Expected one GoopBaselineBudgetMath class' }
$wrapper = 'using System;' + $nl + 'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $nl +
    $class[0].Value + $nl + '} }' + $nl

function Run-Case([string]$Name, [string]$SourceText, [bool]$ExpectedPass) {
    $inputPath = Join-Path $out ($Name + '.cs')
    $exe = Join-Path $out ($Name + '.exe')
    [IO.File]::WriteAllText($inputPath, $SourceText)
    & $csc /nologo /langversion:5 /target:exe "/out:$exe" $inputPath $test
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out ($Name + '.log')) | Write-Host
    $code = $LASTEXITCODE
    if (($code -eq 0) -ne $ExpectedPass) {
        throw "Unexpected test result: $Name exit=$code expectedPass=$ExpectedPass"
    }
    return [ordered]@{ name = $Name; exit = $code; expectedPass = $ExpectedPass; matched = $true }
}

$cases = @()
$cases += Run-Case 'current' $wrapper $true
$mutations = @(
    @{ name = 'hard-removed'; old = 'return elapsedMs > hardMs;'; new = 'return false;' },
    @{ name = 'soft-strict'; old = 'return elapsedMs >= softMs;'; new = 'return elapsedMs > softMs;' },
    @{ name = 'margin-ignored'; old = 'return expireAt != float.MaxValue && now >= expireAt + marginSeconds;'; new = 'return expireAt != float.MaxValue && now >= expireAt;' },
    @{ name = 'eternal-accepted'; old = 'return expireAt != float.MaxValue && now >= expireAt + marginSeconds;'; new = 'return expireAt == float.MaxValue || now >= expireAt + marginSeconds;' },
    @{ name = 'coverage-ge'; old = 'return covered + acceptedExpired + acceptedRemoved == wanted;'; new = 'return covered + acceptedExpired + acceptedRemoved >= wanted;' },
    @{ name = 'removed-cap-ignored'; old = '&& acceptedRemoved <= RemovedCap(wanted)'; new = '&& true' },
    @{ name = 'batch-always-full'; old = 'return remainingCells < batchCells ? remainingCells : batchCells;'; new = 'return batchCells;' },
    # A1 (#252b): the manifest-sweep slice ends on EITHER cap (|| -> && must be caught).
    @{ name = 'sweep-and'; old = 'return removedThisStep >= removesPerStep || examinedThisStep >= keysPerStep;'; new = 'return removedThisStep >= removesPerStep && examinedThisStep >= keysPerStep;' }
)
foreach ($m in $mutations) {
    if (([regex]::Matches($wrapper, [regex]::Escape($m.old))).Count -ne 1) {
        throw "Mutation target not unique: $($m.name)"
    }
    $cases += Run-Case $m.name ($wrapper.Replace($m.old, $m.new)) $false
}

# ---- source-level assertions (R1 scope) ----
$failures = @()
function Check([bool]$Condition, [string]$Name) {
    if (-not $Condition) { $script:failures += $Name }
}
Check ([regex]::IsMatch($text, 'private const float GoopBaselineInstallSoftBudgetMs = 3\.0f;')) 'soft-budget-constant'
Check ([regex]::IsMatch($text, 'private const float GoopBaselineInstallHardBudgetMs = 4\.5f;')) 'hard-budget-constant'
Check ([regex]::IsMatch($text, 'private const int GoopBaselineInstallBatchCells = 16;')) 'batch-cells-16'
$softMatch = [regex]::Match($text, 'GoopBaselineInstallSoftBudgetMs = ([0-9.]+)f;')
$hardMatch = [regex]::Match($text, 'GoopBaselineInstallHardBudgetMs = ([0-9.]+)f;')
if ($softMatch.Success -and $hardMatch.Success) {
    $soft = [double]$softMatch.Groups[1].Value
    $hard = [double]$hardMatch.Groups[1].Value
    Check (($soft -lt $hard) -and ($hard -le 8) -and ($soft -le 5)) 'budget-relation'
} else {
    $failures += 'budget-relation'
}
$endMatch = [regex]::Match($text, '(?ms)^        private void HandleGoopBaselineEnd\(byte\[\] packet\).*?^        \}')
Check $endMatch.Success 'end-handler-found'
if ($endMatch.Success) {
    Check (-not $endMatch.Value.Contains('EnqueueGoopInstall')) 'end-no-enqueue'
    Check (-not $endMatch.Value.Contains('GoopWireCellToNative')) 'end-no-convert'
    Check (-not $endMatch.Value.Contains('HashCells')) 'end-no-hashcells'
    Check ($endMatch.Value.Contains('GoopBaselineBeginCommit')) 'end-hands-commit'
}
$beginMatch = [regex]::Match($text, '(?ms)^        private void HandleGoopBaselineBegin\(byte\[\] packet\).*?^        \}')
Check $beginMatch.Success 'begin-handler-found'
if ($beginMatch.Success) { Check (-not $beginMatch.Value.Contains('WarmUp')) 'begin-no-warmup' }
Check (-not $endMatch.Value.Contains('WarmUp')) 'end-no-warmup'
# R5: the one-time warm-up sits before the install timing/counters (it is not an install sample).
$tickMatch = [regex]::Match($text, '(?ms)^        private void TickGoopBaselineInstall\(\).*?^        \}')
Check $tickMatch.Success 'tick-install-found'
if ($tickMatch.Success) {
    $tick = $tickMatch.Value
    $warmPos = $tick.IndexOf('TryGoopBaselineWarmUp();')
    $startedPos = $tick.IndexOf('float started = Time.realtimeSinceStartup;')
    $ticksPos = $tick.IndexOf('goopBaselineInstallTicksTotal++;')
    Check ($warmPos -ge 0) 'warmup-call'
    Check (($warmPos -ge 0) -and ($startedPos -gt $warmPos)) 'warmup-before-timing'
    Check (($warmPos -ge 0) -and ($ticksPos -gt $warmPos)) 'warmup-before-tick-counters'
    Check ($text.Contains('private void TryGoopBaselineWarmUp()')) 'warmup-method'
}
$warmupMethod = [regex]::Match($text, '(?ms)^        private void TryGoopBaselineWarmUp\(\).*?^        \}')
Check $warmupMethod.Success 'warmup-method-body'
if ($warmupMethod.Success) {
    Check ($warmupMethod.Value.Contains('null, false);')) 'warmup-empty-batch-sweep-false'
    Check (-not $warmupMethod.Value.Contains('null, true);')) 'warmup-no-sweep-true'
}
$warmupManager = [regex]::Match($text, '(?ms)^        private DeadlyDeadlyGoopManager GoopBaselineWarmupManager\(\).*?^        \}')
Check $warmupManager.Success 'warmup-manager-body'
if ($warmupManager.Success) {
    Check ($warmupManager.Value.Contains('GetGoopManagerForGoopType(')) 'warmup-manager-cold-path'
    Check (-not $warmupManager.Value.Contains('GoopBaselineCutManagerList(')) 'warmup-no-host-cut-path'
}
Check (-not [regex]::IsMatch($text, '\.definitionFingerprint\s*=')) 'no-per-cell-fingerprint'
Check (-not [regex]::IsMatch($text, '\.definitionName\s*=')) 'no-per-cell-definition-name'
Check (-not [regex]::IsMatch($text, '(?m)^\s*private const byte \w*Op\w*\s*=')) 'no-opcode-const-in-baseline'
foreach ($token in @(':eg', ':eq', ':bm', ':gcf', ':cf', ':er', ':ers')) {
    Check ($text.Contains('"' + $token + '"')) ('describe-token-' + $token.TrimStart(':'))
}
$srcFiles = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File)
Check (-not (Select-String -LiteralPath $srcFiles.FullName -Pattern 'GoopBaselineCutBuild' -Quiet)) 'no-async-cut-builder'
# R2 (plan 3.2): adapter cost refactor + budgeted Sweep source assertions.
$adapter = Join-Path $root 'src/EtgMultiplayerGoopNativeAdapter.cs'
$adapterText = [IO.File]::ReadAllText($adapter)
Check ($adapterText.Contains('bool sweepExtras')) 'adapter-sweep-param'
$adapterBatch = [regex]::Match($adapterText, '(?ms)^        private int GoopNativeRestoreBatch\(DeadlyDeadlyGoopManager manager, List<IntVector2> cells,\s*\r?\n            List<GoopNativeCell> records, bool authoritative, int sourceId, int sourceFrameCount,\s*\r?\n            HashSet<IntVector2> keep, bool sweepExtras\).*?^        \}')
Check $adapterBatch.Success 'adapter-batch-found'
if ($adapterBatch.Success) {
    Check (([regex]::Matches($adapterBatch.Value, 'manager\.m_goopedCells')).Count -eq 1) 'adapter-one-map-per-batch'
    Check ($adapterBatch.Value.Contains('if (map != null && sweepExtras)')) 'adapter-sweep-guard'
    Check ($adapterBatch.Value.Contains('MarkGoopCellDirty(manager, pair.Key)')) 'adapter-native-dirty'
}
Check (-not [regex]::IsMatch($adapterText, '\.definitionName\s*=')) 'adapter-no-dead-name'
Check (-not [regex]::IsMatch($adapterText, '\.definitionFingerprint\s*=')) 'adapter-no-dead-fingerprint'
Check ($adapterText.Contains('GoopNativeCollectCells') -and $adapterText.Contains('GoopNativeRemoveCell')) 'adapter-sweep-api'
Check ($adapterText.Contains('GoopNativeTryReadLight')) 'adapter-light-read'
Check ($text.Contains('GoopBaselineSweepKeysPerStep = 512')) 'sweep-keys-constant'
Check ($text.Contains('GoopBaselineSweepRemovesPerStep = 128')) 'sweep-removes-constant'
$drainMatch = [regex]::Match($text, '(?ms)^        private void GoopBaselineDrainStep\(\).*?^        \}')
Check ($drainMatch.Success -and $drainMatch.Value.Contains(', false);')) 'drain-sweep-false'
foreach ($token in @(':swk', ':swr', ':swm')) {
    Check ($text.Contains('"' + $token + '"')) ('describe-token-' + $token.TrimStart(':'))
}
# R3 (plan 4.4 / N9): A8 cut cost + A9 manager cache source assertions.
# #256: the synchronous cut moved out of the request handler into a staged tick job
# (TickGoopBaselineCut: S0 Select / S1 Collect / S2 Prepare / S3 Encode / S4 Finalize).  Each
# assertion keeps its meaning and is re-anchored to the stage that owns the rule; the handler
# placement rule (no cut/build/flush in the pump) is asserted by
# tests/test_goop_host_request_budget.ps1.
$cut = [regex]::Match($text, '(?ms)^        private void SendGoopBaseline\(Peer peer, bool freshSnapshot\).*?^        \}')
Check $cut.Success 'cut-found'
$startJob = [regex]::Match($text, '(?ms)^        private void StartGoopCutJob\(int slot, Peer peer, bool fresh\).*?^        \}')
$collect = [regex]::Match($text, '(?ms)^        private bool GoopBaselineCutCollectStep\(\).*?^        \}')
$encode = [regex]::Match($text, '(?ms)^        private bool GoopBaselineCutEncodeStep\(\).*?^        \}')
$final = [regex]::Match($text, '(?ms)^        private bool GoopBaselineCutFinalizeStep\(\).*?^        \}')
Check $startJob.Success 'cut-start-job-found'
Check $collect.Success 'cut-collect-found'
Check $encode.Success 'cut-encode-found'
Check $final.Success 'cut-finalize-found'
if ($startJob.Success) {
    Check ($startJob.Value.Contains('GoopBaselineCutManagerList()')) 'a9-manager-cache-used'
    Check (-not $startJob.Value.Contains('FindObjectsOfType')) 'a9-no-scene-enumeration-in-cut'
}
if ($collect.Success) {
    $collectLoopAt = $collect.Value.IndexOf('while (goopCutManagerKeyIndex')
    $collectMapAt = $collect.Value.IndexOf('GoopNativeCells(manager)')
    Check ($collectMapAt -ge 0 -and $collectMapAt -lt $collectLoopAt -and
        ([regex]::Matches($collect.Value, 'GoopNativeCells\(')).Count -eq 1) 'a8-no-per-cell-map-fetch'
    Check ($collect.Value.Contains('new List<IntVector2>(map.Keys)')) 'a8-typed-key-snapshot'
    Check ($collect.Value.Contains('GoopNativeTryReadLight(map')) 'a8-light-read-with-held-map'
    Check ($collect.Value.Contains('GoopNativeLightToWire(')) 'a8-light-wire-projection'
}
if ($encode.Success) {
    Check ($encode.Value.Contains('goopBaselinePartCellCounts')) 'a8-encode-part-spans'
}
if ($final.Success) {
    Check ($final.Value.Contains('goopBaselineCutFresh++')) 'a8-cut-counter'
}
if ($startJob.Success -and $collect.Success -and $encode.Success -and $final.Success) {
    $cutText = $startJob.Value + $collect.Value + $encode.Value + $final.Value
    # #256 review P4: the negations are checked over the whole cut, not per stage, so a forbidden
    # call cannot hide in a stage that happens not to be searched.
    Check (-not $cutText.Contains('GoopNativeTryRead(')) 'a8-no-full-read'
    Check (-not $cutText.Contains('CellsOfPart(')) 'a8-no-part-decode-after-encode'
    Check (-not ($cutText -match '\b(async|await)\b')) 'a8-no-async-state-machine'
}

$helper = [regex]::Match($text, '(?ms)^        private List<DeadlyDeadlyGoopManager> GoopBaselineCutManagerList\(\).*?^        \}')
Check $helper.Success 'a9-cache-helper'
if ($helper.Success) {
    # T1 (#252b): #253 C12 replaced the host-side myFloor comparison with GoopTransferFloor;
    # the cache-before-rebuild semantics are unchanged, only the member name moved.
    $cacheAt = $helper.Value.IndexOf('goopBaselineCutManagerFloor == GoopTransferFloor')
    $rebuildAt = $helper.Value.IndexOf('new List<DeadlyDeadlyGoopManager>(allGoops)')
    Check ($cacheAt -ge 0 -and $rebuildAt -gt $cacheAt) 'a9-cache-check-before-rebuild'
    Check ($helper.Value.Contains('goopBaselineCutManagerAllGoops == allGoops')) 'a9-population-key'
}
Check ($helper.Value.Contains('nativeAll = StaticReferenceManager.AllGoops') -and
    -not $text.Contains('FindObjectsOfType<DeadlyDeadlyGoopManager>')) 'a9-native-registry-discovery'
Check ($text.Contains('goopBaselineRasterScratch') -and -not $text.Contains('new List<GoopCellRecord>(slots)')) 'a8-raster-buffer-reuse'
Check ($text.Contains('goopBaselinePartCellCounts.Add')) 'a8-part-counts-recorded'
Check (-not [regex]::IsMatch($text, '\.definitionName\s*=')) 'baseline-no-dead-definition-name'
Check ([regex]::IsMatch($text, 'if \(GoopNativeRemoveCell\([^)]*\)\)\s*\{\s*removed\+\+;\s*goopBaselineSweepRemoves\+\+;')) 'sweep-counter-only-on-remove'
Check ($text.Contains('":cf"') -and $text.Contains('":bm"')) 'cut-counters-present'
$analyzer = Join-Path $root 'tests/analyze_goop_baseline_frames.py'
Check (Test-Path -LiteralPath $analyzer) 'analyzer-present'
Check ((Get-Content -Raw -LiteralPath $analyzer).Contains('--self-test')) 'analyzer-self-test'
Check ($text.Contains('goopBaselineClaimAcceptedRemoved')) 'accepted-removed-counter'
Check ($text.Contains('GoopBaselineRemovalSampleLogs = 8')) 'removal-sample-cap'
Check ($text.Contains('accepted-removed pos=')) 'accepted-removed-log'
Check ($text.Contains('removal-cap-exceeded')) 'removal-cap-reason'
Check ($text.Contains('RemovedCap(')) 'removed-cap-helper'
Check (-not [regex]::IsMatch($text, 'written >= seen')) 'no-written-gate'

# ---- A1 (#252b): the new install sub-budgets.  These are RED on the pre-fix product and GREEN
# only after commit C (H1 CommitStep sub-budget + H2 budgeted manifest sweep); the before-B
# receipt keeps the red run so the after-green is not self-affirming.
$commitStep = [regex]::Match($text, '(?ms)^        private bool GoopBaselineCommitStep\(\).*?^        \}')
Check ($commitStep.Success) 'commit-step-found'
Check ($text.Contains('private const float GoopBaselineCommitUnitBudgetMs = 1.5f;')) 'commit-sub-budget'
Check ($text.Contains('private const int GoopBaselineCommitBudgetCheckCells = 64;')) 'commit-budget-cells'
Check ($text.Contains('if (goopBaselineInstallYield) break;')) 'commit-yield-break'
Check (($commitStep.Success) -and ($commitStep.Value.Contains('goopBaselineInstallYield = true;')) -and ($text.Contains('if (goopBaselineInstallYield) break;'))) 'commit-yield'
if ($commitStep.Success) {
    Check ($commitStep.Value.Contains('GoopBaselineCommitUnitBudgetMs')) 'commit-yield-check'
    Check ($commitStep.Value.Contains('goopBaselineInstallYield = true;')) 'commit-yield-set'
}
$manifestStep = [regex]::Match($text, '(?ms)^        private void GoopBaselineManifestSweepStep\(\).*?^        \}')
$manifestNext = [regex]::Match($text, '(?ms)^        private bool GoopBaselineManifestSweepNextManager\(\).*?^        \}')
# The slice is split across the step and its advance helper; assert over both.
$manifestText = $manifestStep.Value + $(if ($manifestNext.Success) { $manifestNext.Value } else { '' })
Check ($manifestStep.Success) 'manifest-sweep-found'
if ($manifestStep.Success) {
    Check (($manifestText.Contains('GoopNativeCollectCells(')) -and ($manifestText.Contains('GoopNativeRemoveCell(')) -and (-not $manifestText.Contains('GoopNativeRestoreBatch('))) 'manifest-sweep-budgeted'
    Check ($manifestStep.Value.Contains('goopNativeInstalling')) 'manifest-native-installing-guard'
    Check ($manifestStep.Value.Contains('goopBaselineInstallYield = true;')) 'manifest-sweep-yield'
    Check (($manifestText.Contains('ManifestSweepRemoves')) -and ($manifestText.Contains('ManifestSweepKeys'))) 'manifest-sweep-counters'
    Check ($manifestStep.Value.Contains('try')) 'manifest-sweep-exception-guard'
}
$remMatch = [regex]::Match($text, 'private const int GoopBaselineManifestSweepRemovesPerStep = (\d+);')
$keyMatch = [regex]::Match($text, 'private const int GoopBaselineManifestSweepKeysPerStep = (\d+);')
Check (($remMatch.Success) -and ($keyMatch.Success) -and ([int]$keyMatch.Groups[1].Value -ge [int]$remMatch.Groups[1].Value) -and ([int]$remMatch.Groups[1].Value -gt 0)) 'manifest-cap-relation'
Check ($text.Contains('GoopBaselineBudgetMath.SweepStepFull(')) 'manifest-sweep-step-full-helper-used'
Check ($text.Contains('map == null || map.Count != 0')) 'manifest-sweep-terminal-verify'
foreach ($token in @(':msk', ':msr')) { Check ($text.Contains('"' + $token + '"')) ('describe-token-' + $token.TrimStart(':')) }
$status = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
[ordered]@{
    status = $status
    nativeUnityExecution = $false
    source = $baseline
    cases = $cases
    mutations = $mutations.Count
    staticFailures = $failures
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_BUDGET_RESULT $status $out"
if ($status -ne 'PASS') { exit 1 }
exit 0
