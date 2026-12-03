param([switch]$Mutations, [string[]]$OnlyMutation, [string]$DecompiledRoot)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root ('build/door-state-replay-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw 'Preserving existing evidence' }
$null = New-Item -ItemType Directory -Path $out
foreach ($relative in @('src/EtgMultiplayerDoorLock.cs', 'src/EtgMultiplayerDoorLockWire.cs',
    'src/EtgMultiplayerTransactionLedger.cs', 'src/EtgMultiplayerEnvironment.cs',
    'tests/DoorStateReplayTests.cs', 'tests/test_door_state_replay.ps1')) {
    $path = Join-Path $root $relative
    $snapshot = Join-Path $out ([IO.Path]::GetFileName($path))
    Copy-Item -LiteralPath $path -Destination $snapshot
}
$source = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerDoorLock.cs'))
function Method([string]$Signature, [string]$Text = $source) {
    $start = $Text.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing method: $Signature" }
    $open = $Text.IndexOf('{', $start)
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $Text.Length) {
        if ($Text[$end] -eq '{') { $depth++ }
        if ($Text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw 'Unbalanced method' }
    $Text.Substring($start, $end - $start)
}
$start = $source.IndexOf('        private const float DoorLockInteractRange')
$end = $source.IndexOf('        private int LocalDoorSlot')
if ($start -lt 0 -or $end -le $start) { throw 'Missing declarations' }
$declarations = $source.Substring($start, $end - $start)
$methods = @(
    'private void HandleDoorLockState(', 'private PendingDoorLockRequest TakePendingDoorRequest(',
    'private void SettleDoorKey(', 'private void SendDoorLockRequest(',
    'private byte[] BuildDoorRequest(', 'private void TickDoorLock(', 'private void TickDoorLockRequests('
) | ForEach-Object { Method $_ }
foreach ($signature in @('private bool DoorLockSceneReady(', 'private bool TryApplyDoorState(',
    'private void DrainDoorStates(', 'private void ClearDoorLockState(',
    'private void HandleDoorLockRequest(', 'private void ApplyDoorLockRequest(',
    'private void CollectDoorSnapshotTargets(', 'private void CollectDoorSnapshotTargetsInto(',
    'private void ReplayDoorLockSnapshotsTo(', 'private void PublishSnapshotFor(',
    'private bool TryRefundRatKey(', 'private byte RatRejectRefundFlags(',
    'private bool TryRelockRatDoor(', 'private void RebuildDoorIndex(', 'private bool DoorIndexIsCurrent(',
    'private void IndexDoorLock(', 'private bool DoorInIndexScene(', 'private string DoorMissDetails(')) {
    if ($source.Contains($signature)) { $methods += Method $signature }
}
$template = [IO.File]::ReadAllText((Join-Path $out 'DoorStateReplayTests.cs'))
$harness = $template.Replace('// SOURCE_DECLARATIONS', $declarations).Replace('// SOURCE_METHODS', ($methods -join "`n"))
$defines = 'DOOR_KEY_RESERVATION'
if ($DecompiledRoot) {
    $chest = [IO.File]::ReadAllText((Join-Path $DecompiledRoot 'Chest.cs'))
    $harness = $harness.Replace('// NATIVE_CHEST_INTERACT', (Method 'public void Interact(PlayerController player)' $chest))
    $defines += ',DOOR_KEY_NATIVE_CHEST'
}
$results = [Collections.Generic.List[object]]::new()
function Invoke-Case([string]$Name, [string]$Code, [string]$ExpectedFailure = '') {
    $cs = Join-Path $out ($Name + '.cs')
    $exe = Join-Path $out ($Name + '.exe')
    [IO.File]::WriteAllText($cs, $Code)
    $compiler = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 "-define:$defines" "-out:$exe" $cs (Join-Path $out 'EtgMultiplayerDoorLockWire.cs') (Join-Path $out 'EtgMultiplayerTransactionLedger.cs'))
    $compiler | Set-Content -LiteralPath (Join-Path $out ($Name + '-compile.txt')) -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name ($out)" }
    $lines = @(& $exe)
    $exitCode = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $out ($Name + '-result.txt')) -Encoding utf8
    $passed = if ($ExpectedFailure) { $exitCode -eq 1 -and $lines -contains "FAIL: $ExpectedFailure" } else { $exitCode -eq 0 }
    $results.Add([ordered]@{ name = $Name; exitCode = $exitCode; passed = $passed; output = $lines })
    if (!$passed) { throw "Regression failed: $Name ($($lines -join '; '))" }
}
try {
    Invoke-Case 'baseline' $harness
    $environment = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerEnvironment.cs'))
    if ($environment -notmatch '(?ms)private void ClearEnvironmentState\(\)\s*\{[^}]*?\bClearDoorLockState\(\);') {
        throw 'Door state is not connected to world cleanup'
    }
    if ((Method 'private bool TryResolveDoorObject(') -notmatch 'target = null;\s*if \(!DoorLockSceneReady\(\)\) return false;') {
        throw 'Native resolver lacks scene readiness gate'
    }
    if ($Mutations -or $OnlyMutation.Count) {
        $cases = @(
            @('preload', 'if (!DoorLockSceneReady()) return false;', 'if (false) return false;', 'preload does not resolve or mutate old scene'),
            @('scene', '|| IsHostOrClientLoading()', '|| false', 'preload does not resolve or mutate old scene'),
            @('follow-delay', '|| followLoadTimer >= 0f', '|| false', 'client floor readiness gate 1'),
            @('pending-start', '(pendingStartSeen ||', '(false ||', 'client floor readiness gate 0'),
            @('native-load', '|| clientLoadingFloor != null', '|| false', 'client floor readiness gate 2'),
            @('floor-ready', '|| lastFollowedFloor != myFloor', '|| false', 'client floor readiness gate 3'),
            @('generation', 'generationAssemblyOpen ||', 'false ||', 'structural scene gate 0'),
            @('dungeon-generating', '|| Dungeon.IsGenerating', '|| false', 'structural scene gate 2'),
            @('descriptor-epoch', 'currentFloorDescriptor.epoch != sessionEpoch', 'false', 'structural scene gate 3'),
            @('descriptor-floor', 'currentFloorDescriptor.generation != (IsClient ? myFloor : hostFloorCounter)', 'false', 'structural scene gate 4'),
            @('native-scene', 'definition.dungeonSceneName == currentFloorDescriptor.scene', 'true', 'structural scene gate 10'),
            @('room-membership', 'gm.Dungeon.data.rooms.Contains(player.CurrentRoom)', 'true', 'structural scene gate 12'),
            @('epoch', 'pending.epoch != sessionEpoch', 'false', 'stale replay identity 0'),
            @('floor', 'pending.floor != myFloor', 'false', 'stale replay identity 1'),
            @('revision-clear', 'doorRevisionById.Clear();', '', 'world clear drops state revisions'),
            @('queue-limit', 'pendingDoorStates.Count >= DoorLockQueueLimit', 'false', 'queue cap does not consume rejected revision'),
            @('drain-budget', 'Math.Min(DoorLockAppliesPerFrame, doorStateOrder.Count)', 'doorStateOrder.Count', 'drain native work bounded per frame'),
            @('request-wait', 'if (pending.want != DoorLockWire.WantKey && pendingDoorStates.ContainsKey(pending.id)) continue;', '', 'accepted state suppresses request timeout fallback'),
            @('key-reservation', 'payer.KeyBullets--;', '', 'one key reserved before a second door or chest can spend it'),
            @('key-refund', 'payer.KeyBullets++;', '', 'timeout returns the key without opening locally'),
            @('key-in-flight-duplicate', 'if (queued.ledger == ledger && queued.txn == txn) return;', 'if (false) return;', 'queued duplicate cannot send an early locked refusal'),
            @('rat-locked-ignore', 'if (state == DoorLockWire.StateLocked', 'if (false', 'rat lock ignores authoritative LOCKED without relocking mode=1'),
            @('rat-snapshot-locked-skip', '&& state == DoorLockWire.StateLocked) return;', '&& false) return;', 'snapshot skips LOCKED for rat lock mode=1'),
            @('validate-state-gate', 'if (!DoorLockWire.ValidateState(packet))', 'if (false)', 'ValidateState gate drops illegal unlockedBy=4 without mutating state'),
            @('rat-refund-host-flag', '? DoorLockWire.StateFlagRefund : (byte)0;', '? (byte)0 : (byte)0;', 'rat_refund_host_marks_late_client_want_unlocked mode=1'),
            @('rat-refund-local-unlocker-guard', '&& unlockedBy != (byte)LocalDoorSlot', '&& true', 'rat_refund_skipped_when_unlocked_by_local_slot mode=1'),
            @('rat-refund-acquire-passive', 'player.AcquirePassiveItem(keyItem);', '', 'rat_refund_special_key_item_via_acquire_passive'),
            @('rat-refund-picked-up', 'PassiveItemPickedUp.SetValue(keyItem, true);', '', 'rat_refund_special_key_item_sets_picked_up_before_acquire'),
            @('rat-refund-ledger-dedup', 'known == DoorLockLedgerRefund', 'false', 'rat_refund_ledger_dedup_resends_flag_and_refunds_once mode=1'),
            @('rat-refund-clear', 'ratRefundPendingById.Clear();', '', 'rat_refund_world_clear_drops_pending_refund'),
            @('rat-reject-relock', 'TryRelockRatDoor(id, doorClass, lockMode, new Vector2(x, y), txn, revision);', '', 'rat_reject_out_of_range_relocks_and_refunds mode=1'),
            @('rat-reject-refund-ledger', 'if (ledger != null) ledger.Update(txn, DoorLockLedgerRejected);', '', 'rat_reject_lookup_miss_ledger_dedup_resends_refund mode=1'),
            @('rat-reject-timeout-relock', 'TryRelockRatDoor(pending.id, pending.doorClass, pending.lockMode, pending.position,', 'if (false) TryRelockRatDoor(pending.id, pending.doorClass, pending.lockMode, pending.position,', 'rat_reject_timeout_after_epoch_floor_drop_relocks mode=1')
        )
        foreach ($name in $OnlyMutation) {
            if (-not ($cases | Where-Object { $_[0] -ceq $name })) { throw "Unknown mutation: $name" }
        }
        foreach ($case in $cases) {
            if ($OnlyMutation.Count -and $case[0] -cnotin $OnlyMutation) { continue }
            $target = if ($case[0] -eq 'preload') { Method 'private bool TryApplyDoorState(' } else { $harness }
            if (!$target.Contains($case[1])) { throw "Missing mutation target: $($case[0])" }
            $mutation = $harness.Replace($target, $target.Replace($case[1], $case[2]))
            if ($case[0] -eq 'epoch') { $mutation = $mutation.Replace('pending.epoch == sessionEpoch', 'true') }
            if ($case[0] -eq 'floor') { $mutation = $mutation.Replace('pending.floor == myFloor', 'true') }
            if ($case[0] -eq 'rat-locked-ignore') {
                $handler = Method 'private void HandleDoorLockState('
                $mutation = $harness.Replace($handler, [regex]::new([regex]::Escape($case[1])).Replace($handler, $case[2], 1))
            }
            Invoke-Case $case[0] $mutation $case[3]
        }
    }
} finally {
    [ordered]@{ nativeUnityExecution = $false; results = @($results.ToArray())
        scope = 'Extracted current handler, state queue, key debit and request tick; native objects, transport and scene readiness substituted.' } |
        ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    Write-Output "Evidence: $out"
}
$results | ConvertTo-Json -Depth 5
