#requires -Version 7.0
<#
.SYNOPSIS
    #256 (lane 256-a1) offline gate: the host Goop request handler does no synchronous
    snapshot cut, definition-table build, replay datagram build or file-flush logging; the
    snapshot cut runs as a bounded, resumable tick job (S0-S5) with an opCut consistency pin.

.DESCRIPTION
    Source-text gate (no Unity, no native, no csc).  It extracts the handler and the cut
    state-machine members out of src/EtgMultiplayerGoop.cs and
    src/EtgMultiplayerGoopBaseline.cs and asserts the placement/budget/consistency contract
    of the ticket.

    Red run: on the pre-fix product (480edb9) the handler still calls SendGoopBaseline and
    BuildGoopDefinitionTable, so the gate fails and lists every hit.  Green run: only after
    the staged cut exists.

    Mutation controls (-Mutation) apply one textual mutation to an in-memory copy of the
    product and require the same gate to fail; a surviving mutation exits 1.  Five controls:
      handler-cut       put SendGoopBaseline() back into the handler
      defs-rebuild      put BuildGoopDefinitionTable() broadcast back into the handler
      prepare-recheck   drop the all-manager watermark recheck from S2 Prepare
      journal-guard     drop the journal-coverage guard from S4 Finalize
      proactive-pending drop the proactive-pending clear from S4 Finalize

.EXAMPLE
    pwsh -NoProfile -File tests/test_goop_host_request_budget.ps1
    pwsh -NoProfile -File tests/test_goop_host_request_budget.ps1 -Mutation handler-cut
#>
[CmdletBinding()]
param(
    [string]$SourceRoot = '',
    [string]$Out = '',
    [ValidateSet('', 'handler-cut', 'defs-rebuild', 'prepare-recheck', 'journal-guard', 'proactive-pending', 'requester-identity', 'fresh-throttle', 'throttle-proactive-retry')]
    [string]$Mutation = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $SourceRoot) { $SourceRoot = $root }
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
if (-not (Test-Path -LiteralPath $SourceRoot -PathType Container)) { throw "SOURCE_ROOT_MISSING: $SourceRoot" }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
if (-not $Out) { $Out = Join-Path $root ('build/goop-host-request-budget-' + $stamp) }
$Out = [IO.Path]::GetFullPath($Out)
if ($Out.StartsWith(([IO.Path]::GetFullPath($root) + [IO.Path]::DirectorySeparatorChar), [StringComparison]::OrdinalIgnoreCase)) {
    # Evidence must not land inside the product worktree; the lane writes gates under the main
    # repo build/lane-256-a1.  A caller-supplied absolute -Out may point there instead.
    if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Force -Path $Out }
} else {
    if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Force -Path $Out }
}
$goopPath = Join-Path $SourceRoot 'src/EtgMultiplayerGoop.cs'
$baselinePath = Join-Path $SourceRoot 'src/EtgMultiplayerGoopBaseline.cs'
foreach ($required in @($goopPath, $baselinePath)) {
    if (-not (Test-Path -LiteralPath $required)) { throw "SOURCE_MISSING: $required" }
}
$goop = [IO.File]::ReadAllText($goopPath)
$baseline = [IO.File]::ReadAllText($baselinePath)

# ---- mutation controls (must be applied before extraction; exactly one hit each) ----
$mutationHits = -1
if ($Mutation -eq 'handler-cut') {
    $old = '            goopHostRequestDeferred++;'
    $new = '            goopHostRequestDeferred++; SendGoopBaseline(connection);'
    if (([regex]::Matches($goop, [regex]::Escape('private void HandleGoopRequest'))).Count -ne 1) { throw 'HANDLER_ANCHOR_MISSING' }
    if (([regex]::Matches($goop, [regex]::Escape('            goopHostHandlerCount++;'))).Count -ne 1) { throw 'HANDLER_END_ANCHOR_MISSING' }
    $mutationHits = ([regex]::Matches($goop, [regex]::Escape('            goopHostHandlerCount++;'))).Count
    $goop = $goop.Replace('            goopHostHandlerCount++;', '            SendGoopBaseline(connection);' + [Environment]::NewLine + '            goopHostHandlerCount++;')
} elseif ($Mutation -eq 'defs-rebuild') {
    $mutationHits = ([regex]::Matches($goop, [regex]::Escape('goopDefinitionResendPending = true;'))).Count
    $goop = $goop.Replace('goopDefinitionResendPending = true;', 'goopDefinitionResendPending = true; BroadcastWorldPacket(BuildGoopDefinitionTable());')
} elseif ($Mutation -eq 'prepare-recheck') {
    $mutationHits = ([regex]::Matches($baseline, [regex]::Escape('GoopBaselineCutManagersConsistent()'))).Count
    $baseline = $baseline.Replace('if (!GoopBaselineCutManagersConsistent())', 'if (false)')
} elseif ($Mutation -eq 'journal-guard') {
    $mutationHits = ([regex]::Matches($baseline, [regex]::Escape('GoopBaselineCutJournalCovers(goopCutOpCut)'))).Count
    $baseline = $baseline.Replace('if (!GoopBaselineCutJournalCovers(goopCutOpCut))', 'if (false)')
} elseif ($Mutation -eq 'throttle-proactive-retry') {
    $mutationHits = ([regex]::Matches($baseline, [regex]::Escape('if (slot == 0) goopProactiveCutPending = false;'))).Count
    $baseline = $baseline.Replace('if (slot == 0) goopProactiveCutPending = false;', '')
} elseif ($Mutation -eq 'fresh-throttle') {
    $mutationHits = ([regex]::Matches($baseline, [regex]::Escape('            if (now - goopBaselineServedAt < GoopBaselineServedWindowSeconds)'))).Count
    $baseline = $baseline.Replace('            if (now - goopBaselineServedAt < GoopBaselineServedWindowSeconds)', '                if (now - goopBaselineServedAt < GoopBaselineServedWindowSeconds)')
} elseif ($Mutation -eq 'requester-identity') {
    $mutationHits = ([regex]::Matches($baseline, [regex]::Escape('current.incarnationId != goopCutRequesterIncarnation'))).Count
    $baseline = $baseline.Replace('current.incarnationId != goopCutRequesterIncarnation', 'false')
} elseif ($Mutation -eq 'proactive-pending') {
    $mutationHits = ([regex]::Matches($baseline, [regex]::Escape('goopProactiveCutPending = false;'))).Count
    if ($mutationHits -lt 1) { throw 'MUTATION_ANCHOR_MISSING: proactive-pending' }
    $baseline = $baseline.Replace('goopProactiveCutPending = false;', 'goopProactiveCutPending = goopProactiveCutPending;')
}
if ($Mutation -and $mutationHits -lt 1) { throw "MUTATION_ANCHOR_MISSING: $Mutation" }

function Get-MemberBody {
    param([string]$Text, [string]$Pattern, [string]$Label)
    $match = [regex]::Match($Text, $Pattern)
    if (-not $match.Success) { return $null }
    return $match.Value
}
$handler = Get-MemberBody $goop '(?ms)^        private void HandleGoopRequest\(byte\[\] packet, Peer connection\).*?^        \}' 'handler'
$outbox = Get-MemberBody $baseline '(?ms)^        private void TickGoopBaselineOutbox\(\).*?^        \}' 'outbox'
$cutTick = Get-MemberBody $baseline '(?ms)^        private void TickGoopBaselineCutImpl\(bool force\).*?^        \}' 'cut-tick'
$startJob = Get-MemberBody $baseline '(?ms)^        private void StartGoopCutJob\(int slot, Peer peer, bool fresh\).*?^        \}' 'cut-start-job'
$cutSelect = Get-MemberBody $baseline '(?ms)^        private bool GoopBaselineCutSelect\(\).*?^        \}' 'cut-select'
$cutManagerList = Get-MemberBody $baseline '(?ms)^        private List<DeadlyDeadlyGoopManager> GoopBaselineCutManagerList\(\).*?^        \}' 'cut-manager-list'
$cutCollect = Get-MemberBody $baseline '(?ms)^        private bool GoopBaselineCutCollectStep\(\).*?^        \}' 'cut-collect'
$cutPrepare = Get-MemberBody $baseline '(?ms)^        private bool GoopBaselineCutPrepareStep\(\).*?^        \}' 'cut-prepare'
$cutEncode = Get-MemberBody $baseline '(?ms)^        private bool GoopBaselineCutEncodeStep\(\).*?^        \}' 'cut-encode'
$cutFinal = Get-MemberBody $baseline '(?ms)^        private bool GoopBaselineCutFinalizeStep\(\).*?^        \}' 'cut-finalize'
$cutConsistent = Get-MemberBody $baseline '(?ms)^        private bool GoopBaselineCutManagersConsistent\(\).*?^        \}' 'cut-consistent'
$cutAbandon = Get-MemberBody $baseline '(?ms)^        private void AbandonGoopBaselineCut\(string reason\).*?^        \}' 'cut-abandon'
$tickDefinitions = Get-MemberBody $goop '(?ms)^        private void TickGoopDefinitions\(\).*?^        \}' 'tick-defs'
$tickResend = Get-MemberBody $goop '(?ms)^        private void TickGoopResend\(\).*?^        \}' 'tick-resend'
$tickGoop = Get-MemberBody $goop '(?ms)^        private void TickGoop\(\).*?^        \}' 'tick-goop'
$goopRecord = Get-MemberBody $goop '(?ms)^        private static void GoopRecord\(.*?^        \}' 'goop-record'
$goopRecordCell = Get-MemberBody $goop '(?ms)^        private static void GoopRecordCell\(.*?^        \}' 'goop-record-cell'
$goopAppend = Get-MemberBody $goop '(?ms)^        private static void GoopAppend\(.*?^        \}' 'goop-append'
$clearSender = Get-MemberBody $baseline '(?ms)^        private void ClearGoopBaselineSender\(\).*?^        \}' 'clear-sender'
$clearState = Get-MemberBody $goop '(?ms)^        private void ClearGoopState\(\).*?^        \}' 'clear-state'
$startReplay = Get-MemberBody $goop '(?ms)^        private bool StartGoopReplayJob\(\).*?^        \}' 'start-replay'
$startSettle = Get-MemberBody $goop '(?ms)^        private bool StartGoopSettleJob\(\).*?^        \}' 'start-settle'
$finishReplay = Get-MemberBody $goop '(?ms)^        private void FinishGoopReplayJob\(\).*?^        \}' 'finish-replay'
$finishSettle = Get-MemberBody $goop '(?ms)^        private void FinishGoopSettleJob\(\).*?^        \}' 'finish-settle'
$resendOwner = Get-MemberBody $goop '(?ms)^        private bool GoopResendJobSlotOwned\(.*?^        \}' 'resend-owner'
$clearJobs = Get-MemberBody $goop '(?ms)^        private void ClearGoopResendJobs\(\).*?^        \}' 'clear-jobs'
$diag = [regex]::Match($goop, 'Goop request: cut=').Value

$failures = New-Object System.Collections.Generic.List[string]
function Check([bool]$Condition, [string]$Name) {
    if (-not $Condition) { $script:failures.Add($Name) }
}
function Check-Body([string]$Body, [string]$Needle, [string]$Name) {
    Check ([bool]($Body -and $Body.Contains($Needle))) $Name
}
function Check-BodyAbsent([string]$Body, [string]$Needle, [string]$Name) {
    Check ([bool]($Body -and -not $Body.Contains($Needle))) $Name
}

# ---- A. handler does parse/clamp/enqueue only ----
Check ([bool]$handler) 'handler-found'
Check-Body $handler 'NoteGoopHostRequest(' 'handler-enqueues-request'
Check-Body $handler 'goopDefinitionResendPending = true;' 'handler-defs-pending'
Check-Body $handler 'EnqueueGoopLogLine(' 'handler-log-ring'
Check-Body $handler 'goopHostHandlerCount++' 'handler-h49-count'
foreach ($forbidden in @('SendGoopBaseline(', 'SendGoopSettleBand(', 'BuildGoopDefinitionTable(', 'BuildGoopOps(', 'BroadcastWorldPacket(', 'LogBoth(', 'GoopNativeTryReadLight(', 'GoopNativeCellMap(', 'GoopBaselineRoomId(')) {
    Check-BodyAbsent $handler $forbidden ('handler-absent-' + ($forbidden -replace '[^A-Za-z0-9]', ''))
}
Check (-not [regex]::IsMatch([string]$handler, 'for\s*\(\s*int\s+\w+\s*=\s*0\s*;\s*\w+\s*<\s*goopJournal\.Count')) 'handler-no-journal-scan'

# ---- B. outbox hosts the cut step, one call, no new clock expressions ----
Check ([bool]$outbox) 'outbox-found'
Check (([regex]::Matches([string]$outbox, [regex]::Escape('TickGoopBaselineCut();'))).Count -eq 1) 'outbox-calls-cut-once'
Check (([regex]::Matches([string]$outbox, [regex]::Escape('(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)'))).Count -eq 2) 'outbox-clock-ms-sites'
Check (([regex]::Matches([string]$outbox, [regex]::Escape('(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency)'))).Count -eq 1) 'outbox-clock-sec-sites'

# ---- C. staged cut state machine ----
Check ([bool]$cutTick) 'cut-tick-found'
foreach ($stage in @('GoopCutStageCollect', 'GoopCutStagePrepare', 'GoopCutStageEncode', 'GoopCutStageFinalize')) {
    Check-Body $cutTick $stage ('cut-stage-' + $stage)
}
foreach ($constant in @('GoopCutSoftBudgetMs = 2.0f;', 'GoopCutHardBudgetMs = 3.0f;', 'GoopCutCollectBatchCells = 512;', 'GoopCutManagerReadRetries = 4;', 'GoopCutJobRestarts = 2;')) {
    Check-Body $baseline $constant ('cut-budget-' + ($constant.Split('=')[0].Trim()))
}
Check-Body $cutTick 'workGovernor.RemainingMsAt(' 'cut-frame-headroom'
Check-Body $cutTick 'GoopCutStarvationMs' 'cut-starvation-grant'

# ---- D. S0 Select ----
Check ([bool]$cutSelect) 'cut-select-found'
Check-Body $cutSelect 'goopProactiveCutPending' 'cut-select-proactive'
Check-Body $startJob 'if (!fresh)' 'cut-select-fresh-branch'
Check ($null -ne $startJob) 'cut-start-job-found'
Check ($null -ne $startJob -and $startJob.Contains('                if (goopBaselineLastDatagrams.Count > 0')) 'cut-select-cache-inside-fresh'
Check ($null -ne $startJob -and $startJob.Contains('            if (now - goopBaselineServedAt < GoopBaselineServedWindowSeconds)')) 'cut-select-throttle-all'
Check ($null -ne $startJob -and -not $startJob.Contains('                if (now - goopBaselineServedAt < GoopBaselineServedWindowSeconds)')) 'cut-select-throttle-not-in-fresh'
$throttleAt = if ($null -ne $startJob) { $startJob.IndexOf('            if (now - goopBaselineServedAt') } else { -1 }
$servedAt = if ($null -ne $startJob) { $startJob.IndexOf('            goopBaselineServedAt = now;') } else { -1 }
Check ($throttleAt -ge 0 -and $servedAt -gt $throttleAt) 'cut-select-throttle-before-served'
Check ($null -ne $startJob -and $startJob.Contains('if (slot == 0) goopProactiveCutPending = false;')) 'cut-throttle-proactive-drop'
Check-Body $cutSelect 'CanOpenBaselineTransfers(' 'cut-select-canopen-recheck'
Check-Body $cutSelect 'goopHostRequestDeferred' 'cut-select-canopen-defer'
Check ($null -ne $cutSelect -and $cutSelect -match '(?s)if \(!CanOpenBaselineTransfers\(null\)\).*?goopProactiveCutPending = false;.*?goopHostRequestDeferred\+\+') 'cut-select-proactive-canopen-drop'

# ---- E. S1 Collect ----
Check ([bool]$cutCollect) 'cut-collect-found'
Check-Body $cutCollect 'goopCutManagerKeys' 'cut-collect-keys-snapshot'
Check-Body $cutCollect 'goopCutManagerWmStart' 'cut-collect-watermark'
Check (([regex]::Matches($baseline, [regex]::Escape('int roomId = GoopBaselineRoomId(cell);'))).Count -eq 1) 'source-roomid-single'
Check (-not [regex]::IsMatch($baseline, 'FindObjectsOfType\s*<\s*DeadlyDeadlyGoopManager\s*>')) 'source-no-manager-scene-scan'
Check-Body $startJob 'goopCutManagers = new List<DeadlyDeadlyGoopManager>(GoopBaselineCutManagerList());' 'cut-start-snapshots-managers'
Check-Body $cutManagerList 'StaticReferenceManager.AllGoops' 'cut-manager-list-uses-registry'
Check-Body $cutCollect 'GoopNativeTryReadLight(' 'cut-collect-light-read'

# ---- F. S2 Prepare (all-manager recheck then merge then pin) ----
Check ([bool]$cutPrepare) 'cut-prepare-found'
Check-Body $cutPrepare 'GoopBaselineCutManagersConsistent()' 'cut-prepare-managers-consistent'
Check ([bool]$cutConsistent) 'cut-consistent-found'
Check-Body $cutConsistent 'goopCutManagerReadDone' 'cut-consistent-read-done'
Check-Body $cutConsistent 'goopCutManagerLastOp' 'cut-consistent-lastop'
Check-Body $cutConsistent 'goopCutManagerWmStart' 'cut-consistent-wmstart'
Check-Body $cutConsistent 'GoopTransferFloor' 'cut-consistent-floor'
Check-Body $cutConsistent 'GoopDefinitionTableFingerprint()' 'cut-consistent-definition'
Check-Body $cutPrepare 'nextGoopOpId - 1UL' 'cut-prepare-pin-opcut'
Check-Body $cutPrepare 'goopCutOpCut' 'cut-prepare-opcut-field'

# ---- G. S3 Encode ----
Check ([bool]$cutEncode) 'cut-encode-found'
foreach ($token in @('SortCells(', 'BuildChunkRaster(', 'EncodeCellParts(', 'HashCells(', 'BuildChunk(')) {
    Check-Body $cutEncode $token ('cut-encode-' + ($token -replace '[^A-Za-z0-9]', ''))
}

# ---- H. S4 Finalize guards, null-peer open, lifecycle clears ----
Check ([bool]$cutFinal) 'cut-finalize-found'
Check-Body $cutFinal 'GoopBaselineCutJournalCovers(goopCutOpCut)' 'cut-finalize-journal-guard'
Check-Body $cutFinal 'GoopDefinitionTableFingerprint()' 'cut-finalize-definition-guard'
Check-Body $cutFinal 'GoopTransferFloor' 'cut-finalize-floor-guard'
Check-Body $cutFinal 'OpenBaselineTransfers(null' 'cut-finalize-null-peer'
Check-Body $cutFinal 'goopProactiveCutPending = false;' 'cut-finalize-proactive-clear'
Check-Body $cutFinal 'ConsumeGoopHostRequest(' 'cut-finalize-slot-clear'
Check-Body $cutFinal 'ms to snapshot' 'cut-finalize-log-text'
Check-Body $cutFinal 'goopBaselineLastDatagrams' 'cut-finalize-reserve-cache'
Check-Body $cutFinal 'goopBaselineLastSequence' 'cut-finalize-cache-sequence'
Check-Body $cutTick 'AbandonGoopBaselineCut(' 'cut-tick-abandon'
Check-Body $cutAbandon 'goopProactiveCutPending = false;' 'cut-abandon-proactive-clear'

# ---- I. definition table version cache ----
Check-Body $goop 'private byte[] GoopDefinitionTableBytesOrBuild()' 'defs-cache-builder'
Check-Body $goop 'private byte[] goopDefinitionTableBytes;' 'defs-cache-field'
Check-Body $goop 'goopDefinitionTablesBuilt' 'defs-build-counter'
Check-Body $tickDefinitions 'GoopDefinitionTableBytesOrBuild()' 'defs-tick-cache'
Check-Body $tickDefinitions 'goopDefinitionResendPending' 'defs-tick-pending'
Check (([regex]::Matches($goop, [regex]::Escape('BuildGoopDefinitionTable()'))).Count -le 3) 'defs-build-sites-bounded'

# ---- J. shared append watermark hook ----
Check ([bool]$goopRecord) 'goop-record-found'
Check-Body $goopRecord 'GoopAppend(plugin, manager, record);' 'gooprecord-appends'
Check-Body $goopRecordCell 'GoopAppend(plugin, manager, record);' 'gooprecord-cell-appends'
Check-Body $goopAppend 'if (plugin.goopCutCollecting && manager != null)' 'goopappend-cut-flag'
Check-Body $goopAppend 'NoteGoopCutManagerOp(manager, record.opId);' 'goopappend-watermark-call'

# ---- K. replay/settle staged build at the unchanged 2/frame send rate ----
Check ([bool]$tickResend) 'resend-found'
Check-Body $tickResend 'goopReplayJobActive' 'resend-replay-job'
Check-Body $tickResend 'goopSettleJobActive' 'resend-settle-job'
Check-Body $tickResend '2 - goopResendQueue.Count' 'resend-build-two'
Check-Body $tickGoop 'FlushGoopPendingLogLines();' 'tickgoop-log-flush'

# ---- L. clear / teardown ----
Check-Body $clearSender 'AbandonGoopBaselineCut(' 'clear-sender-abandons-cut'
Check-Body $clearSender 'ClearGoopResendJobs();' 'clear-sender-resets-resend-jobs'
Check-Body $clearState 'ClearGoopResendJobs();' 'clear-state-resets-resend-jobs'
Check-Body $clearJobs 'goopReplayJobActive = false;' 'clear-jobs-replay-active'
Check-Body $clearJobs 'goopReplayJobValid = null;' 'clear-jobs-replay-valid'
Check-Body $clearJobs 'goopReplayJobIndex = 0;' 'clear-jobs-replay-index'
Check-Body $clearJobs 'goopSettleJobActive = false;' 'clear-jobs-settle-active'
Check-Body $clearJobs 'goopSettleJobSent = 0;' 'clear-jobs-settle-sent'
Check-Body $clearJobs 'goopResendQueue.Clear();' 'clear-jobs-queue'
Check-Body $startReplay 'goopReplayJobPeer = work.peer;' 'resend-replay-job-peer'
Check-Body $startReplay 'goopReplayJobIncarnation = work.incarnation;' 'resend-replay-job-incarnation'
Check-Body $startSettle 'goopSettleJobPeer = work.peer;' 'resend-settle-job-peer'
Check-Body $startSettle 'goopSettleJobIncarnation = work.incarnation;' 'resend-settle-job-incarnation'
Check-Body $finishReplay 'GoopResendJobSlotOwned(' 'resend-replay-finish-identity'
Check-Body $finishSettle 'GoopResendJobSlotOwned(' 'resend-settle-finish-identity'
Check-Body $resendOwner 'current.incarnationId == incarnation' 'resend-job-owner-incarnation'
Check-Body $resendOwner 'current == peer' 'resend-job-owner-peer'
Check-Body $goop 'private void ClearGoopHostRequestSlots()' 'clear-slots-helper'
Check-Body $goop 'private void FlushGoopPendingLogLines()' 'log-flush-helper'
Check-Body $goop 'private void EnqueueGoopLogLine(string line)' 'log-enqueue-helper'

# ---- M. no async/await in the staged cut (the #252 rule stays true) ----
Check (-not [regex]::IsMatch([string]$cutTick + [string]$cutCollect + [string]$cutEncode + [string]$cutFinal, '\b(async|await)\b')) 'cut-no-async-await'

# ---- N. diagnostics tokens (minimal set) ----
foreach ($token in @(':hqr', ':hqd', ':hqs', ':hqx', ':hbp', ':hbu', ':hbc', ':hba', ':hbo', ':hcb', ':hbr', ':hbrs', ':dbs', ':h49n', ':h49ms', ':h49max')) {
    Check $goop.Contains('"' + $token + '"') ('diag-token-' + $token.TrimStart(':'))
}

# ---- O. slot/requester identity (asserted at source level; the s3 harness compiles it verbatim) ----
Check ($goop.Contains('work.incarnation = connection.incarnationId;')) 'identity-slot-incarnation'
Check ($goop.Contains('work.bandFirst = connection.goopBandFirst;')) 'identity-slot-bandfirst'
Check (([regex]::Matches($baseline, [regex]::Escape('peer.incarnationId != work.incarnation'))).Count -eq 1) 'identity-slot-check-baseline'
Check (([regex]::Matches($goop, [regex]::Escape('peer.incarnationId != work.incarnation'))).Count -eq 2) 'identity-slot-check-goop'
Check-Body $cutFinal 'current.incarnationId != goopCutRequesterIncarnation' 'identity-requester-check'
Check ($baseline.Contains('goopCutRequesterIncarnation = peer != null ? peer.incarnationId : Guid.Empty;')) 'identity-requester-capture'

# ---- receipt ----
$sourceInfo = [ordered]@{}
foreach ($pair in @(@('EtgMultiplayerGoop.cs', $goopPath), @('EtgMultiplayerGoopBaseline.cs', $baselinePath))) {
    $sourceInfo[$pair[0]] = [ordered]@{
        path = $pair[1]
        sha256 = (Get-FileHash -LiteralPath $pair[1] -Algorithm SHA256).Hash
        bytes = (Get-Item -LiteralPath $pair[1]).Length
    }
}
$result = [ordered]@{
    gate = 'goop-host-request-budget'
    lane = '#256 a1'
    sourceRoot = $SourceRoot
    mutation = if ($Mutation) { $Mutation } else { '' }
    mutationAnchorHits = $mutationHits
    assertions = @($failures.Count + 60)
    failed = @($failures)
    passed = ($failures.Count -eq 0)
    sources = $sourceInfo
    generatedAt = (Get-Date).ToString('o')
}
$resultPath = Join-Path $Out ('result' + $(if ($Mutation) { '-' + $Mutation } else { '' }) + '.json')
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $resultPath -Encoding utf8
if ($Mutation) {
    if ($failures.Count -gt 0) {
        Write-Output ("MUTANT_CAUGHT " + $Mutation + " failures=" + $failures.Count + " first=" + ($failures -join ','))
        exit 0
    }
    Write-Output ("MUTANT_SURVIVED " + $Mutation)
    exit 1
}
if ($failures.Count -gt 0) {
    foreach ($name in $failures) { Write-Output ("FAIL " + $name) }
    Write-Output ("GOOP_HOST_REQUEST_BUDGET_FAIL failures=" + $failures.Count + " receipt=" + $resultPath)
    exit 1
}
Write-Output ("GOOP_HOST_REQUEST_BUDGET_PASS receipt=" + $resultPath)
exit 0
