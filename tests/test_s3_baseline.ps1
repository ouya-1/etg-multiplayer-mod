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
$typedGoopAdapter = $adapter.Contains('private static bool goopNativeAdapterReady;')
$goopRegistryCut = $baseline.Contains('nativeAll = StaticReferenceManager.AllGoops')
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
[void]$builder.AppendLine((Get-One 'goopBaselineTailPending' $goop ([string]::Format($fieldPattern, 'goopBaselineTailPending')) -Optional))
[void]$builder.AppendLine((Get-One 'PublishGoopBaselineCut' $goop ([string]::Format($methodPattern, 'PublishGoopBaselineCut')) -Optional))
[void]$builder.AppendLine((Get-One 'pendingGoopOps' $goop ([string]::Format($fieldPattern, 'pendingGoopOps')) -Optional))
[void]$builder.AppendLine((Get-One 'PendingGoopOp' $goop '(?ms)^        private struct PendingGoopOp\r?\n        \{.*?^        \}' -Optional))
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
    # #256: the host request outbox and the staged cut.  The extracted host path
    # (SendGoopBaseline fresh entry, ClearGoopBaselineSender) references these members; they exist
    # only after this ticket, so they are appended here and prefix mode never sees them.
    $cutNames = @(
        'QueueGoopProactiveCutOffer',
        'DriveGoopBaselineCutToCompletion',
        'GoopBaselineCutHasPendingWork',
        'TickGoopBaselineCut',
        'TickGoopBaselineCutImpl',
        'GoopBaselineCutSelect',
        'StartGoopCutJob',
        'GoopBaselineCutCollectStep',
        'FinishGoopCutManagerRead',
        'ResetGoopCutManagerStaging',
        'GoopBaselineCutPrepareStep',
        'GoopBaselineChunkKeyParts',
        'GoopBaselineCutManagersConsistent',
        'GoopBaselineCutEncodeStep',
        'GoopBaselineCutFinalizeStep',
        'AbandonGoopBaselineCut',
        'ClearGoopCutJobState',
        'NoteGoopCutManagerOp',
        'NoteGoopHostRequest',
        'ConsumeGoopHostRequest',
        'ClearGoopHostRequestSlots',
        'GoopBaselineCutJournalCovers',
        'GoopHostRequestSlots',
        'GoopPendingLogCapacity',
        'goopHostRequests',
        'goopPendingLogLines',
        'goopDefinitionTableBytes',
        'goopDefinitionResendPending',
        'goopDefinitionTablesBuilt',
        'goopHostRequestQueued',
        'goopHostRequestHandled',
        'goopHostRequestStale',
        'goopHostRequestFloorDrops',
        'goopHostRequestDeferred',
        'goopHostHandlerCount',
        'goopHostHandlerTicks',
        'goopHostHandlerMaxTicks',
        'goopLogRingDrops',
        'goopCutCollecting',
        'goopProactiveCutPending',
        'goopProactiveCutAt',
        'goopProactiveCutFloor',
        'goopReplayJobActive',
        'goopReplayJobSlot',
        'goopReplayJobFloor',
        'goopReplayJobCut',
        'goopReplayJobIndex',
        'goopReplayJobs',
        'goopReplayBuilt',
        'goopSettleJobActive',
        'goopSettleJobSlot',
        'goopSettleJobFirst',
        'goopSettleJobCount',
        'goopSettleJobSent',
        'goopSettleJobSpan',
        'goopSettleJobJournalFirst',
        'goopSettleJobs',
        'goopSettleMarkersBuilt',
        'goopUncoverableReroutes',
        'MaxPeers',
        'ClearGoopResendJobs',
        'goopReplayJobPeer',
        'goopReplayJobIncarnation',
        'goopSettleJobPeer',
        'goopSettleJobIncarnation',
        'goopReplayJobValid',
        'goopResendQueue'
    )
    $cutSource = @{}
    foreach ($name in $cutNames) {
        if ([regex]::IsMatch($baseline, '(?m)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\b')) { $cutSource[$name] = $baseline }
        else { $cutSource[$name] = $goop }
        Set-Variable -Name ('text_' + $name) -Value $cutSource[$name]
    }
    # #256: the host request outbox and the staged cut.  The extracted host path (SendGoopBaseline
    # fresh entry, ClearGoopBaselineSender) now references these members; they exist only after
    # this ticket, so they are appended here and prefix mode never sees them.
    $cutMethods = @(
        @{ label = 'QueueGoopProactiveCutOffer'; text = $text_QueueGoopProactiveCutOffer; name = 'QueueGoopProactiveCutOffer' },
        @{ label = 'DriveGoopBaselineCutToCompletion'; text = $text_DriveGoopBaselineCutToCompletion; name = 'DriveGoopBaselineCutToCompletion' },
        @{ label = 'GoopBaselineCutHasPendingWork'; text = $text_GoopBaselineCutHasPendingWork; name = 'GoopBaselineCutHasPendingWork' },
        @{ label = 'TickGoopBaselineCut'; text = $text_TickGoopBaselineCut; name = 'TickGoopBaselineCut' },
        @{ label = 'TickGoopBaselineCutImpl'; text = $text_TickGoopBaselineCutImpl; name = 'TickGoopBaselineCutImpl' },
        @{ label = 'GoopBaselineCutSelect'; text = $text_GoopBaselineCutSelect; name = 'GoopBaselineCutSelect' },
        @{ label = 'StartGoopCutJob'; text = $text_StartGoopCutJob; name = 'StartGoopCutJob' },
        @{ label = 'GoopBaselineCutCollectStep'; text = $text_GoopBaselineCutCollectStep; name = 'GoopBaselineCutCollectStep' },
        @{ label = 'FinishGoopCutManagerRead'; text = $text_FinishGoopCutManagerRead; name = 'FinishGoopCutManagerRead' },
        @{ label = 'ResetGoopCutManagerStaging'; text = $text_ResetGoopCutManagerStaging; name = 'ResetGoopCutManagerStaging' },
        @{ label = 'GoopBaselineCutPrepareStep'; text = $text_GoopBaselineCutPrepareStep; name = 'GoopBaselineCutPrepareStep' },
        @{ label = 'GoopBaselineChunkKeyParts'; text = $text_GoopBaselineChunkKeyParts; name = 'GoopBaselineChunkKeyParts' },
        @{ label = 'GoopBaselineCutManagersConsistent'; text = $text_GoopBaselineCutManagersConsistent; name = 'GoopBaselineCutManagersConsistent' },
        @{ label = 'GoopBaselineCutEncodeStep'; text = $text_GoopBaselineCutEncodeStep; name = 'GoopBaselineCutEncodeStep' },
        @{ label = 'GoopBaselineCutFinalizeStep'; text = $text_GoopBaselineCutFinalizeStep; name = 'GoopBaselineCutFinalizeStep' },
        @{ label = 'AbandonGoopBaselineCut'; text = $text_AbandonGoopBaselineCut; name = 'AbandonGoopBaselineCut' },
        @{ label = 'ClearGoopCutJobState'; text = $text_ClearGoopCutJobState; name = 'ClearGoopCutJobState' },
        @{ label = 'NoteGoopCutManagerOp'; text = $text_NoteGoopCutManagerOp; name = 'NoteGoopCutManagerOp' },
        @{ label = 'NoteGoopHostRequest'; text = $text_NoteGoopHostRequest; name = 'NoteGoopHostRequest' },
        @{ label = 'ConsumeGoopHostRequest'; text = $text_ConsumeGoopHostRequest; name = 'ConsumeGoopHostRequest' },
        @{ label = 'ClearGoopHostRequestSlots'; text = $text_ClearGoopHostRequestSlots; name = 'ClearGoopHostRequestSlots' },
        @{ label = 'GoopBaselineCutJournalCovers'; text = $text_GoopBaselineCutJournalCovers; name = 'GoopBaselineCutJournalCovers' },
        @{ label = 'ClearGoopResendJobs'; text = $text_ClearGoopResendJobs; name = 'ClearGoopResendJobs' }
    )
    $cutFields = @(
        @{ label = 'GoopHostRequestSlots'; text = $text_GoopHostRequestSlots; name = 'GoopHostRequestSlots' },
        @{ label = 'GoopPendingLogCapacity'; text = $text_GoopPendingLogCapacity; name = 'GoopPendingLogCapacity' },
        @{ label = 'goopHostRequests'; text = $text_goopHostRequests; name = 'goopHostRequests' },
        @{ label = 'goopPendingLogLines'; text = $text_goopPendingLogLines; name = 'goopPendingLogLines' },
        @{ label = 'goopDefinitionTableBytes'; text = $text_goopDefinitionTableBytes; name = 'goopDefinitionTableBytes' },
        @{ label = 'goopDefinitionResendPending'; text = $text_goopDefinitionResendPending; name = 'goopDefinitionResendPending' },
        @{ label = 'goopDefinitionTablesBuilt'; text = $text_goopDefinitionTablesBuilt; name = 'goopDefinitionTablesBuilt' },
        @{ label = 'goopHostRequestQueued'; text = $text_goopHostRequestQueued; name = 'goopHostRequestQueued' },
        @{ label = 'goopHostRequestHandled'; text = $text_goopHostRequestHandled; name = 'goopHostRequestHandled' },
        @{ label = 'goopHostRequestStale'; text = $text_goopHostRequestStale; name = 'goopHostRequestStale' },
        @{ label = 'goopHostRequestFloorDrops'; text = $text_goopHostRequestFloorDrops; name = 'goopHostRequestFloorDrops' },
        @{ label = 'goopHostRequestDeferred'; text = $text_goopHostRequestDeferred; name = 'goopHostRequestDeferred' },
        @{ label = 'goopHostHandlerCount'; text = $text_goopHostHandlerCount; name = 'goopHostHandlerCount' },
        @{ label = 'goopHostHandlerTicks'; text = $text_goopHostHandlerTicks; name = 'goopHostHandlerTicks' },
        @{ label = 'goopHostHandlerMaxTicks'; text = $text_goopHostHandlerMaxTicks; name = 'goopHostHandlerMaxTicks' },
        @{ label = 'goopLogRingDrops'; text = $text_goopLogRingDrops; name = 'goopLogRingDrops' },
        @{ label = 'goopCutCollecting'; text = $text_goopCutCollecting; name = 'goopCutCollecting' },
        @{ label = 'goopProactiveCutPending'; text = $text_goopProactiveCutPending; name = 'goopProactiveCutPending' },
        @{ label = 'goopProactiveCutAt'; text = $text_goopProactiveCutAt; name = 'goopProactiveCutAt' },
        @{ label = 'goopProactiveCutFloor'; text = $text_goopProactiveCutFloor; name = 'goopProactiveCutFloor' },
        @{ label = 'goopReplayJobActive'; text = $text_goopReplayJobActive; name = 'goopReplayJobActive' },
        @{ label = 'goopReplayJobSlot'; text = $text_goopReplayJobSlot; name = 'goopReplayJobSlot' },
        @{ label = 'goopReplayJobFloor'; text = $text_goopReplayJobFloor; name = 'goopReplayJobFloor' },
        @{ label = 'goopReplayJobCut'; text = $text_goopReplayJobCut; name = 'goopReplayJobCut' },
        @{ label = 'goopReplayJobIndex'; text = $text_goopReplayJobIndex; name = 'goopReplayJobIndex' },
        @{ label = 'goopReplayJobs'; text = $text_goopReplayJobs; name = 'goopReplayJobs' },
        @{ label = 'goopReplayBuilt'; text = $text_goopReplayBuilt; name = 'goopReplayBuilt' },
        @{ label = 'goopSettleJobActive'; text = $text_goopSettleJobActive; name = 'goopSettleJobActive' },
        @{ label = 'goopSettleJobSlot'; text = $text_goopSettleJobSlot; name = 'goopSettleJobSlot' },
        @{ label = 'goopSettleJobFirst'; text = $text_goopSettleJobFirst; name = 'goopSettleJobFirst' },
        @{ label = 'goopSettleJobCount'; text = $text_goopSettleJobCount; name = 'goopSettleJobCount' },
        @{ label = 'goopSettleJobSent'; text = $text_goopSettleJobSent; name = 'goopSettleJobSent' },
        @{ label = 'goopSettleJobSpan'; text = $text_goopSettleJobSpan; name = 'goopSettleJobSpan' },
        @{ label = 'goopSettleJobJournalFirst'; text = $text_goopSettleJobJournalFirst; name = 'goopSettleJobJournalFirst' },
        @{ label = 'goopSettleJobs'; text = $text_goopSettleJobs; name = 'goopSettleJobs' },
        @{ label = 'goopSettleMarkersBuilt'; text = $text_goopSettleMarkersBuilt; name = 'goopSettleMarkersBuilt' },
        @{ label = 'goopUncoverableReroutes'; text = $text_goopUncoverableReroutes; name = 'goopUncoverableReroutes' },
        @{ label = 'MaxPeers'; text = $text_MaxPeers; name = 'MaxPeers' },
        @{ label = 'goopReplayJobPeer'; text = $text_goopReplayJobPeer; name = 'goopReplayJobPeer' },
        @{ label = 'goopReplayJobIncarnation'; text = $text_goopReplayJobIncarnation; name = 'goopReplayJobIncarnation' },
        @{ label = 'goopSettleJobPeer'; text = $text_goopSettleJobPeer; name = 'goopSettleJobPeer' },
        @{ label = 'goopSettleJobIncarnation'; text = $text_goopSettleJobIncarnation; name = 'goopSettleJobIncarnation' },
        @{ label = 'goopReplayJobValid'; text = $text_goopReplayJobValid; name = 'goopReplayJobValid' },
        @{ label = 'goopResendQueue'; text = $text_goopResendQueue; name = 'goopResendQueue' }
    )
    foreach ($entry in $cutMethods) {
        [void]$builder.AppendLine((Get-One $entry.label $entry.text ([string]::Format($methodPattern, $entry.name))))
    }
    $cutSeen = New-Object 'System.Collections.Generic.HashSet[string]'
    # MaxPeers is declared in EtgMultiplayerMod.cs, which this witness does not compile; the
    # value is the product's own (host + MaxPeers clients) and is asserted by the source gate.
    [void]$builder.AppendLine('        private const int MaxPeers = 3;')
    foreach ($entry in $cutFields) {
        if ($entry.name -eq 'GoopHostRequestSlots') {
            $cutFieldPattern = '(?m)^        private const int GoopHostRequestSlots[^\r\n]*'
        } else {
            $cutFieldPattern = '(?m)^        private [^\r\n]*\b' + [regex]::Escape($entry.name) + '\b[^\r\n]*'
        }
        # several names share one declaration line (e.g. goopHostRequestQueued, goopHostRequestHandled);
        # extract the line once per distinct declaration, not once per name.
        $declaration = (Get-One $entry.label $entry.text $cutFieldPattern)
        if ($cutSeen.Add($declaration)) { [void]$builder.AppendLine($declaration) }
    }
    [void]$builder.AppendLine((Get-One 'GoopHostRequestWork' $goop '(?ms)^        private struct GoopHostRequestWork.*?^        \}'))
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
# #256: the staged cut reads the peer's incarnation tag and settle-band start from the
# connection.  The witness double (S3BaselineWitnesses.cs:85) declares both fields now
# (sisyphus-approved pure addition), so the extracted production text is compiled verbatim -
# no identity expression is rewritten here.  The identity rules are additionally asserted at
# source level by tests/test_goop_host_request_budget.ps1.
$memberText = $builder.ToString()
$nl2 = [string][char]10
$nl2b = [Environment]::NewLine
$tail = '    }' + $nl2b + '}'
$tailAt = $memberText.LastIndexOf($tail)
if ($tailAt -lt 0) { throw 'ProductMethods tail not found' }
$stubs = '        private Peer FindPeerBySlot(int slot) { return null; }' + $nl2 + '        private struct GoopOp { public ulong opId; public byte op; public float recordedAt; public float lifespanSeconds; }' + $nl2 + '        private List<GoopOp> goopJournal = new List<GoopOp>();' + $nl2
$memberText = $memberText.Substring(0, $tailAt) + $stubs + $tail
$productPath = Join-Path $out 'ProductMethods.cs'
Set-Content -LiteralPath $productPath -Value $memberText -Encoding UTF8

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
if ($typedGoopAdapter) { $compileArgs += '-define:TYPED_GOOP_ADAPTER' }
if ($goopRegistryCut) { $compileArgs += '-define:GOOP_REGISTRY_CUT' }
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
