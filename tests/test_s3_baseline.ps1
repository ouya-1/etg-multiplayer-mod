#requires -Version 7.0
<#
.SYNOPSIS
    S3 baseline witnesses: extracts the product's goop-baseline receive path,
    install ledger, wire verification, queue helpers and sent-aggregate
    bookkeeping verbatim, compiles them against tests/S3BaselineWitnesses.cs and
    runs the contracts.

.DESCRIPTION
    Default (no switch) is POST-FIX mode: -define:POST_FIX is passed to csc, which
    enables the positive cases only a corrected implementation can satisfy, and
    every defect case (R301/R302/R303) must pass.

    -Prefix runs the same fixture compiled without POST_FIX: the R-cases must then
    reproduce the third-round review's documented failures, and the C-cases must
    still pass.  Use -SourceRoot to point at a frozen pre-fix snapshot (for
    example build/next-round/s3-baseline-<stamp>) so before/after evidence comes
    from the same runner.

.EXAMPLE
    pwsh -NoProfile -File tests/test_s3_baseline.ps1 -Prefix -SourceRoot build/next-round/s3-baseline-20260928-231211
    pwsh -NoProfile -File tests/test_s3_baseline.ps1 -CandidateManifest build/candidates/<candidate>.json
#>
[CmdletBinding()]
param(
    [switch]$Prefix,
    [string]$SourceRoot = '',
    [string]$OutputDirectory = '',
    [string]$CandidateManifest = '',
    [ValidateSet('', 'leak', 'clear-outer', 'unguarded', 'exception-leak')]
    [string]$GuardMutation = ''
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = if ($SourceRoot) { (Resolve-Path -LiteralPath $SourceRoot).Path } else { $repo }
$mode = if ($Prefix) { 'prefix' } else { 'postfix' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = if ($OutputDirectory) {
    $OutputDirectory
} else {
    Join-Path $repo ('build/next-round/s3-baseline-' + $mode + '-' + $stamp)
}
New-Item -ItemType Directory -Force -Path $out | Out-Null
$frozen = Join-Path $out 'frozen'
New-Item -ItemType Directory -Force -Path $frozen | Out-Null

$freezeList = @(
    'src/EtgMultiplayerGoopBaseline.cs',
    'src/EtgMultiplayerGoop.cs',
    'src/EtgMultiplayerGoopNativeAdapter.cs',
    'src/EtgMultiplayerGoopWire.cs',
    'src/EtgMultiplayerBaselineTransfer.cs',
    'src/EtgMultiplayerWorkScheduler.cs',
    'src/EtgMultiplayerTransport.cs',
    'src/EtgMultiplayerProtocol.cs',
    'src/EtgMultiplayerReliableStream.cs',
    'src/EtgMultiplayerSteamSocketsTransport.cs',
    'src/EtgMultiplayerSteamBridge.cs',
    'native/steamnet_bridge/src/etgm_steamnet_bridge.cpp'
)

# ---- candidate audit: the run is only meaningful against the recorded tree ----
if ($CandidateManifest) {
    $manifest = Get-Content -Raw -LiteralPath $CandidateManifest | ConvertFrom-Json
    $changed = 0
    $count = 0
    foreach ($input in $manifest.inputs) {
        $count++
        $relative = if ($input.path) { $input.path } else { $input.Path }
        $expected = if ($input.sha256) { $input.sha256 } else { $input.Sha256 }
        $path = Join-Path $repo $relative
        if (-not (Test-Path -LiteralPath $path)) { throw "Candidate input missing: $relative" }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        if ($hash -ne $expected) {
            Write-Host "CHANGED $relative"
            $changed++
        }
    }
    if ($changed -ne 0) { throw "Candidate inputs changed before S3 baseline ($changed)" }
    Write-Host "CANDIDATE inputs=$count changed=0"
}

# ---- freeze the sources this run is allowed to depend on ----
$frozenFiles = @{}
foreach ($relative in $freezeList) {
    $source = Join-Path $root $relative
    if (-not (Test-Path -LiteralPath $source) -and $SourceRoot -and $relative.StartsWith('src/')) {
        $source = Join-Path $root (Split-Path -Leaf $relative)
    }
    if (-not (Test-Path -LiteralPath $source)) {
        if ($relative -like 'native/*') { Write-Host "SKIP (not needed to compile): $relative"; continue }
        throw "Frozen input missing: $relative (root=$root)"
    }
    $name = Split-Path -Leaf $relative
    $destination = Join-Path $frozen $name
    Copy-Item -LiteralPath $source -Destination $destination -Force
    $frozenFiles[$name] = $destination
}
(Get-ChildItem -LiteralPath $frozen -File |
    Sort-Object Name |
    ForEach-Object { "{0}  {1}" -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash, $_.Name }) |
    Set-Content -LiteralPath (Join-Path $out 'frozen-inputs.csv') -Encoding UTF8

# ---- extraction ----
function Get-One([string]$label, [string]$text, [string]$pattern, [switch]$Optional) {
    $matches = [regex]::Matches($text, $pattern)
    if ($matches.Count -eq 1) { return $matches[0].Value }
    if ($Optional -and $matches.Count -eq 0) { return '' }
    throw "Extraction mismatch: $label ($($matches.Count))"
}

$baseline = Get-Content -Raw -LiteralPath $frozenFiles['EtgMultiplayerGoopBaseline.cs']
$goop = Get-Content -Raw -LiteralPath $frozenFiles['EtgMultiplayerGoop.cs']
$adapter = Get-Content -Raw -LiteralPath $frozenFiles['EtgMultiplayerGoopNativeAdapter.cs']
if ($GuardMutation) {
    if ($Prefix) { throw 'Guard mutations require postfix witnesses' }
    $restore = 'finally { applyingNetworkGoop = previousApplying; }'
    if ([regex]::Matches($baseline, [regex]::Escape($restore)).Count -ne 2) {
        throw 'Expected exactly two guarded baseline native calls'
    }
    switch ($GuardMutation) {
        'leak' { $baseline = $baseline.Replace($restore, 'finally { }') }
        'clear-outer' { $baseline = $baseline.Replace($restore, 'finally { applyingNetworkGoop = false; }') }
        'unguarded' { $baseline = $baseline.Replace('applyingNetworkGoop = true;', 'applyingNetworkGoop = previousApplying;') }
        'exception-leak' { $baseline = $baseline.Replace($restore, 'finally { } applyingNetworkGoop = previousApplying;') }
    }
}

$fields = Get-One 'baseline fields' $baseline '(?ms)^        private const int GoopBaselineChunkCells.*?(?=^        // The end marker)'
$nativeCell = Get-One 'GoopNativeCell' $adapter '(?ms)^        private struct GoopNativeCell.*?^        \}'

# Methods the fixture always uses: they must exist in the pre-fix tree too.
$requiredMethods = @(
    @{ label = 'ReadGoopBaselineId';            text = $baseline; name = 'ReadGoopBaselineId' },
    @{ label = 'GoopBaselineChunkKey';          text = $baseline; name = 'GoopBaselineChunkKey' },
    @{ label = 'HandleGoopBaselineBegin';       text = $baseline; name = 'HandleGoopBaselineBegin' },
    @{ label = 'HandleGoopChunk';               text = $baseline; name = 'HandleGoopChunk' },
    @{ label = 'GoopBaselineChunkReady';        text = $baseline; name = 'GoopBaselineChunkReady' },
    @{ label = 'HandleGoopBaselineEnd';         text = $baseline; name = 'HandleGoopBaselineEnd' },
    @{ label = 'GoopWireCellToNative';          text = $baseline; name = 'GoopWireCellToNative' },
    @{ label = 'TickGoopBaselineWatchdog';      text = $baseline; name = 'TickGoopBaselineWatchdog' },
    @{ label = 'TickGoopBaselineInstall';       text = $baseline; name = 'TickGoopBaselineInstall' },
    @{ label = 'HandleGoopBaselineApplied';     text = $baseline; name = 'HandleGoopBaselineApplied' },
    @{ label = 'RememberSentBaselineAggregate'; text = $baseline; name = 'RememberSentBaselineAggregate' },
    @{ label = 'CompactGoopInstallQueue';       text = $baseline; name = 'CompactGoopInstallQueue' },
    @{ label = 'EnqueueGoopInstall';            text = $baseline; name = 'EnqueueGoopInstall' },
    @{ label = 'DropSupersededGoopInstall';     text = $baseline; name = 'DropSupersededGoopInstall' },
    @{ label = 'EncodeCellParts';               text = $baseline; name = 'EncodeCellParts' },
    @{ label = 'SortCells';                     text = $baseline; name = 'SortCells' },
    @{ label = 'BuildChunkRaster';              text = $baseline; name = 'BuildChunkRaster' },
    @{ label = 'GoopNativeToWire';              text = $adapter; name = 'GoopNativeToWire' },
    @{ label = 'QuantizeSeconds';               text = $adapter; name = 'QuantizeSeconds' },
    @{ label = 'BaselineStreamPeer';            text = $baseline; name = 'BaselineStreamPeer' },
    @{ label = 'CellsOfPart';                   text = $baseline; name = 'CellsOfPart' },
    @{ label = 'SameCell';                      text = $baseline; name = 'SameCell' },
    @{ label = 'ClearGoopBaselineSender';       text = $baseline; name = 'ClearGoopBaselineSender' },
    @{ label = 'ClearGoopBaselineFloorState';   text = $goop;     name = 'ClearGoopBaselineFloorState' },
    @{ label = 'GoopDefinitionByIndex';         text = $goop;     name = 'GoopDefinitionByIndex' },
    @{ label = 'IsGoopOpApplied';              text = $goop;     name = 'IsGoopOpApplied' },
    @{ label = 'RequestGoopBaseline';           text = $goop;     name = 'RequestGoopBaseline' },
    @{ label = 'RequestGoopReplay';             text = $goop;     name = 'RequestGoopReplay' }
)
$requiredFields = @(
    @{ label = 'GoopBaselineChunkKeyBias';        text = $baseline; name = 'GoopBaselineChunkKeyBias' },
    @{ label = 'GoopBaselineChunkKeyMask';        text = $baseline; name = 'GoopBaselineChunkKeyMask' },
    @{ label = 'GoopBaselineAssemblyTtlSeconds';  text = $baseline; name = 'GoopBaselineAssemblyTtlSeconds' },
    @{ label = 'goopBaselineAssemblyTimeouts';    text = $baseline; name = 'goopBaselineAssemblyTimeouts' },
    @{ label = 'goopBaselineSentAggregates';      text = $baseline; name = 'goopBaselineSentAggregates' },
    @{ label = 'goopBaselineSentOrder';           text = $baseline; name = 'goopBaselineSentOrder' },
    @{ label = 'GoopBaselineSentHistory';         text = $baseline; name = 'GoopBaselineSentHistory' },
    @{ label = 'goopBaselineLastAppliedHash';     text = $baseline; name = 'goopBaselineLastAppliedHash' },
    @{ label = 'goopBaselineLastAppliedCells';    text = $baseline; name = 'goopBaselineLastAppliedCells' },
    @{ label = 'goopBaselineLastAppliedSlot';     text = $baseline; name = 'goopBaselineLastAppliedSlot' },
    @{ label = 'goopBaselineLastAppliedFloor';    text = $baseline; name = 'goopBaselineLastAppliedFloor' },
    @{ label = 'GoopInstallQueued';               text = $baseline; name = 'GoopInstallQueued' },
    # T2 (#252b): #253 C2-C12 repair state-machine fields referenced by the extracted Goop.cs methods.
    @{ label = 'goopUnresolvedAsks';              text = $goop;     name = 'goopUnresolvedAsks' },
    @{ label = 'goopRepairNoProgress';            text = $goop;     name = 'goopRepairNoProgress' },
    @{ label = 'goopRepairSnapshotWait';          text = $goop;     name = 'goopRepairSnapshotWait' }
)
# Post-fix only: the fix must introduce these, so they are required in postfix
# mode and simply skipped in prefix mode.
$postFixMethods = @(
    @{ label = 'GoopBaselineAllChunksReady';        text = $baseline; name = 'GoopBaselineAllChunksReady' },
    @{ label = 'ResetGoopBaselineInstallLedger';    text = $baseline; name = 'ResetGoopBaselineInstallLedger' },
    @{ label = 'AbandonGoopBaselineAssembly';       text = $baseline; name = 'AbandonGoopBaselineAssembly' },
    @{ label = 'MarkGoopBaselineVerified';          text = $baseline; name = 'MarkGoopBaselineVerified' },
    @{ label = 'PruneSentBaselineAggregates';       text = $baseline; name = 'PruneSentBaselineAggregates' },
    # R5: one-time bounded warm-up in the loading/pending window.
    @{ label = 'TryGoopBaselineWarmUp';          text = $baseline; name = 'TryGoopBaselineWarmUp' },
    @{ label = 'GoopBaselineWarmupManager';      text = $baseline; name = 'GoopBaselineWarmupManager' },
    @{ label = 'ReleaseSentBaselineAggregate';      text = $baseline; name = 'ReleaseSentBaselineAggregate' },
    # R1 (plan 4.3/4.5): the staged commit/install state machine.
    @{ label = 'GoopBaselineResetCommit';           text = $baseline; name = 'GoopBaselineResetCommit' },
    @{ label = 'GoopBaselineReleaseClaim';          text = $baseline; name = 'GoopBaselineReleaseClaim' },
    @{ label = 'GoopBaselineBeginCommit';           text = $baseline; name = 'GoopBaselineBeginCommit' },
    @{ label = 'GoopDefinitionByIndexForClaim';     text = $baseline; name = 'GoopDefinitionByIndexForClaim' },
    @{ label = 'GoopManagerForClaim';               text = $baseline; name = 'GoopManagerForClaim' },
    @{ label = 'GoopBaselineCommitStep';            text = $baseline; name = 'GoopBaselineCommitStep' },
    @{ label = 'GoopBaselineCompleteCommit';        text = $baseline; name = 'GoopBaselineCompleteCommit' },
    @{ label = 'GoopBaselineManifestSweepStep';     text = $baseline; name = 'GoopBaselineManifestSweepStep' },
    # H2 (#252b): slice-state advance + key collect for the budgeted manifest sweep.
    @{ label = 'GoopBaselineManifestSweepNextManager'; text = $baseline; name = 'GoopBaselineManifestSweepNextManager' },
    @{ label = 'GoopBaselineDrainStep';             text = $baseline; name = 'GoopBaselineDrainStep' },
    @{ label = 'GoopBaselineCoverStep';             text = $baseline; name = 'GoopBaselineCoverStep' },
    @{ label = 'GoopBaselineReportStep';            text = $baseline; name = 'GoopBaselineReportStep' },
    @{ label = 'GoopBaselineRecordInstallSample';   text = $baseline; name = 'GoopBaselineRecordInstallSample' },
    @{ label = 'GoopBaselineLogInstallSamples';     text = $baseline; name = 'GoopBaselineLogInstallSamples' },
    # R2 (plan 3.2): budgeted Sweep stage (replaces the adapter's per-batch extras scan).
    @{ label = 'GoopBaselineSweepStep';             text = $baseline; name = 'GoopBaselineSweepStep' },
    # R3 (plan 4.4): cut-path manager cache (A9 counts cache-hit enumeration).
    @{ label = 'GoopBaselineCutManagerList';        text = $baseline; name = 'GoopBaselineCutManagerList' },
    @{ label = 'GoopBaselineSweepComplete';         text = $baseline; name = 'GoopBaselineSweepComplete' }
)

$builder = New-Object System.Text.StringBuilder
[void]$builder.AppendLine('using System;')
[void]$builder.AppendLine('using System.Collections.Generic;')
[void]$builder.AppendLine('namespace EtgMultiplayer')
[void]$builder.AppendLine('{')
[void]$builder.AppendLine('    public partial class EtgMultiplayerPlugin')
[void]$builder.AppendLine('    {')
[void]$builder.AppendLine($fields)
[void]$builder.AppendLine($nativeCell)
[void]$builder.AppendLine((Get-One 'SendGoopBaseline fresh' $baseline '(?ms)^        private void SendGoopBaseline\(Peer peer, bool freshSnapshot\).*?^        \}'))
# T2 (#252b): #253 C12 introduced the GoopTransferFloor property (host transfer-floor tag); the
# receive/install path and the cut helpers reference it, so it is extracted verbatim.
[void]$builder.AppendLine((Get-One 'GoopTransferFloor' $baseline '(?ms)^        private int GoopTransferFloor\r?\n        \{.*?^        \}'))
$methodPattern = '(?ms)^        private [^\r\n]*\b{0}\b.*?^        \{{.*?^        \}}'
$fieldPattern = '(?m)^        private [^\r\n]*\b{0}\b[^\r\n]*'
$definitionIdentity = $goop.Contains('private readonly List<GoopDefinitionKey> goopRegisteredDefinitionKeys')
[void]$builder.AppendLine((Get-One 'goopSnapshotRequired' $goop ([string]::Format($fieldPattern, 'goopSnapshotRequired')) -Optional))
[void]$builder.AppendLine((Get-One 'PublishGoopBaselineCut' $goop ([string]::Format($methodPattern, 'PublishGoopBaselineCut')) -Optional))
if ($definitionIdentity) {
    [void]$builder.AppendLine((Get-One 'GoopDefinitionKey' $goop '(?ms)^        private struct GoopDefinitionKey[^\r\n]*\r?\n        \{.*?^        \}'))
    foreach ($name in @('goopReceivedDefinitionKeys', 'goopRegisteredDefinitionKeys')) {
        [void]$builder.AppendLine((Get-One $name $goop ([string]::Format($fieldPattern, $name))))
    }
}
foreach ($entry in $requiredMethods) {
    [void]$builder.AppendLine((Get-One $entry.label $entry.text ([string]::Format($methodPattern, $entry.name))))
}
foreach ($entry in $requiredFields) {
    [void]$builder.AppendLine((Get-One $entry.label $entry.text ([string]::Format($fieldPattern, $entry.name))))
}
if (-not $Prefix) {
    foreach ($entry in $postFixMethods) {
        [void]$builder.AppendLine((Get-One $entry.label $entry.text ([string]::Format($methodPattern, $entry.name))))
    }
    $postFixFields = @(
        @{ label = 'GoopBaselinePhaseIdle';              text = $baseline; name = 'GoopBaselinePhaseIdle' },
        @{ label = 'GoopBaselinePhaseAwaitingParts';     text = $baseline; name = 'GoopBaselinePhaseAwaitingParts' },
        @{ label = 'GoopBaselinePhaseAwaitingEnd';       text = $baseline; name = 'GoopBaselinePhaseAwaitingEnd' },
        @{ label = 'GoopBaselinePhaseInstalling';        text = $baseline; name = 'GoopBaselinePhaseInstalling' },
        @{ label = 'clientGoopBaselinePhase';            text = $baseline; name = 'clientGoopBaselinePhase' },
        @{ label = 'clientGoopBaselineInstallId';        text = $baseline; name = 'clientGoopBaselineInstallId' },
        @{ label = 'clientGoopBaselineInstallExpected';  text = $baseline; name = 'clientGoopBaselineInstallExpected' },
        @{ label = 'clientGoopBaselineInstallSeen';      text = $baseline; name = 'clientGoopBaselineInstallSeen' },
        @{ label = 'clientGoopBaselineInstallWritten';   text = $baseline; name = 'clientGoopBaselineInstallWritten' },
        @{ label = 'clientGoopBaselineInstallDropped';   text = $baseline; name = 'clientGoopBaselineInstallDropped' },
        @{ label = 'clientGoopBaselineInstallWanted';    text = $baseline; name = 'clientGoopBaselineInstallWanted' },
        @{ label = 'clientGoopBaselineInstallCovered';   text = $baseline; name = 'clientGoopBaselineInstallCovered' },
        @{ label = 'goopBaselineInstallTimeouts';        text = $baseline; name = 'goopBaselineInstallTimeouts' },
        # T2 (#252b): #253 repair state-machine fields (declared in Goop.cs, extracted above).
        @{ label = 'goopUnresolvedAsks';              text = $goop;     name = 'goopUnresolvedAsks' },
        @{ label = 'goopRepairNoProgress';            text = $goop;     name = 'goopRepairNoProgress' },
        @{ label = 'goopRepairSnapshotWait';          text = $goop;     name = 'goopRepairSnapshotWait' }
    )
    # These declarations sit inside the field block extracted above, so they are already part
    # of the compiled fixture; each entry only asserts that the corrected tree declares it -
    # `Get-One` throws unless there is exactly one such declaration.
    foreach ($entry in $postFixFields) {
        [void](Get-One $entry.label $entry.text ([string]::Format($fieldPattern, $entry.name)))
    }
}
[void]$builder.AppendLine('    }')
[void]$builder.AppendLine('}')
$productPath = Join-Path $out 'ProductMethods.cs'
Set-Content -LiteralPath $productPath -Value $builder.ToString() -Encoding UTF8

# ---- fixture inputs ----
@(
    (Get-FileHash -LiteralPath (Join-Path $repo 'tests/S3BaselineWitnesses.cs') -Algorithm SHA256).Hash + '  S3BaselineWitnesses.cs',
    (Get-FileHash -LiteralPath (Join-Path $repo 'tests/S3GoopSenderTests.cs') -Algorithm SHA256).Hash + '  S3GoopSenderTests.cs',
    (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash + '  test_s3_baseline.ps1'
) | Set-Content -LiteralPath (Join-Path $out 'fixture-inputs.csv') -Encoding UTF8

# ---- compile ----
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }
$exe = Join-Path $out 'S3BaselineWitnesses.exe'
$compileArgs = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe', "-out:$exe")
if (-not $Prefix) { $compileArgs += '-define:POST_FIX' }
if ($definitionIdentity) { $compileArgs += '-define:GOOP_DEFINITION_IDENTITY' }
$compileSources = @(
    $frozenFiles['EtgMultiplayerGoopWire.cs'],
    $frozenFiles['EtgMultiplayerBaselineTransfer.cs'],
    $frozenFiles['EtgMultiplayerWorkScheduler.cs'],
    $frozenFiles['EtgMultiplayerTransport.cs'],
    $frozenFiles['EtgMultiplayerProtocol.cs'],
    $frozenFiles['EtgMultiplayerReliableStream.cs'],
    $productPath,
    (Join-Path $repo 'tests/S3GoopSenderTests.cs'),
    (Join-Path $repo 'tests/S3BaselineWitnesses.cs')
)
$compileLog = Join-Path $out 'compile.log'
& $csc @compileArgs @compileSources 2>&1 | Tee-Object -FilePath $compileLog
if ($LASTEXITCODE -ne 0) { throw "Compile failed (exit $LASTEXITCODE); see $compileLog" }

# ---- run ----
$runLog = Join-Path $out 'run.log'
$runArgs = @()
if ($Prefix) { $runArgs += '--prefix' }
& $exe @runArgs 2>&1 | Tee-Object -FilePath $runLog
$code = $LASTEXITCODE

$summary = Select-String -LiteralPath $runLog -Pattern '^WITNESSES mode=(\S+) checks=(\d+) harnessMismatches=(\d+)' |
    Select-Object -Last 1
if (-not $summary) { throw "Witness summary missing from $runLog" }
$observedMode = $summary.Matches[0].Groups[1].Value
$checks = [int]$summary.Matches[0].Groups[2].Value
$harnessMismatches = [int]$summary.Matches[0].Groups[3].Value
if ($observedMode -ne $mode) { throw "Mode mismatch: expected $mode, log says $observedMode" }
if ($GuardMutation) {
    $failures = @(Select-String -LiteralPath $runLog -Pattern 'HARNESS_FAIL')
    $guardFailures = @(Select-String -LiteralPath $runLog -Pattern '^goop_install_guard_\d+ HARNESS_FAIL')
    if ($code -eq 0 -or $harnessMismatches -eq 0 -or
        $guardFailures.Count -ne $harnessMismatches -or $failures.Count -ne $guardFailures.Count) {
        throw "Guard mutant escaped: $GuardMutation"
    }
    Write-Host "S3BASELINE_MUTANT_CAUGHT $GuardMutation mismatches=$harnessMismatches output=$out"
    return
}
if ($code -ne 0) { throw "S3 baseline witnesses failed (exit $code, harnessMismatches=$harnessMismatches); see $runLog" }
if ($harnessMismatches -ne 0) { throw "Harness mismatches: $harnessMismatches; see $runLog" }

Write-Host "S3BASELINE mode=$mode checks=$checks harnessMismatches=$harnessMismatches root=$root"
Write-Host "S3BASELINE_OUTPUT $out"
