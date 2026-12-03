#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$CloneRecovery,
    [ValidateSet('none', 'capture-waiting', 'capture-invents', 'publish-waiting', 'same-floor',
        'before-death', 'after-death', 'host-death', 'revived-death', 'host-lag', 'journal-bit',
        'next-downed', 'snapshot-alias', 'vitals-waiting', 'clone-consumer', 'early-publish', 'old-damage-order',
        'old-special-heal', 'missing-revival-kind')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
if (-not $CloneRecovery -and $NegativeControl -notin @('none', 'old-damage-order', 'old-special-heal', 'missing-revival-kind')) { throw 'Clone negative controls require -CloneRecovery.' }
if ($CloneRecovery -and $NegativeControl -in @('old-damage-order', 'old-special-heal', 'missing-revival-kind')) { throw 'Completion negative control requires the completion suite.' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child; existing evidence is never overwritten.'
}
function No-Reparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
function Write-NewText([string]$Path, [string]$Text) {
    $stream = [IO.FileStream]::new($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes($Text)
        $stream.Write($bytes, 0, $bytes.Length)
    } finally { $stream.Dispose() }
}
function Replace-Once([string]$Text, [string]$Before, [string]$After) {
    if ([regex]::Matches($Text, [regex]::Escape($Before)).Count -ne 1) { throw "Mutation target missing or ambiguous: $Before" }
    return $Text.Replace($Before, $After)
}
$members = @{
    'EtgMultiplayerMod.cs' = @('Magic')
    'EtgMultiplayerIdentity.cs' = @('ProtocolRevision')
    'EtgMultiplayerReconnect.cs' = @('MsgRecoveryHandshake', 'RecoveryHandshakeSize', 'RecoveryInput',
        'RecoveryHandshakeNonceOffset', 'ClientRecoveryHandshake', 'clientRecoveryHandshake',
        'ClientInventoryPreparation', 'ClearClientInventoryPreparation', 'ReleaseRecoveryProtection',
        'RecoveryHandshakeOwnerReady', 'ClientRecoveryHandshakeCurrent', 'SendClientRecoveryHandshake',
        'ClientRecoveryHandshakeMatches', 'BuildRecoveryHandshake', 'HandleRecoveryHandshake',
        'TickClientRecovery', 'ResetCurrentClientForReconnect', 'TickPendingRecoveryHandshake')
    'EtgMultiplayerHostContinuation.cs' = @('TickClientHostContinuation', 'ResetClientHostContinuation')
    'EtgMultiplayerLifecycle.cs' = @('CoopDownInput', 'CoopResultsInput', 'LifePhaseAlive', 'LifePhaseDowned',
        'LifePhaseRecovering', 'LifeReasonNone', 'LifeReasonFloorLoad', 'LifeProfileNone', 'CoopLife', 'ProtectCoopPlayer',
        'ApplyLocalDowning', 'RestoreCoopPlayer', 'ValidateCoopNative', 'ApplyCoopDowningNative', 'RestoreCoopPlayerNative')
    'EtgMultiplayerRecoveryCommit.cs' = @('CopyRecoveryVitals', 'RecoveryVitalsSame')
    'EtgMultiplayerVitals.cs' = @('VitalsCoreSize', 'RecoveryHandshakeVitalsOffset', 'RecoveryHandshakeTailOffset',
        'PlayerVitals', 'WriteVitalsCoreRecord', 'WriteVitalsCore', 'ReadVitalsCoreRecord', 'ReadVitalsCore')
}
if (-not $CloneRecovery) {
    $members['EtgMultiplayerLifecycle.cs'] += @('LifePhaseReviveCommitted', 'ApplyLocalCoopRevival')
}
if ($CloneRecovery) {
    $members['EtgMultiplayerMod.cs'] += 'MaxPeers'
    $members['EtgMultiplayerLifecycle.cs'] += @('CoopSlotConnected', 'LifeReasonRecovered')
    $members['EtgMultiplayerRecoveryJournal.cs'] = @('RecoveryDrop', 'ClientRecoveryJournal', 'ValidateClientJournal',
        'CaptureClientJournal', 'EncodeClientJournal', 'DecodeClientJournal')
    $members['EtgMultiplayerRecoveryState.cs'] = @('MaxRecoveryBytes')
    $members['EtgMultiplayerWorld.cs'] = @('WorldEnvelopeSize', 'MsgWorldEnvelope')
    $members['EtgMultiplayerPickups.cs'] = @('MsgPickupDrop', 'PickupSpawnLength', 'PickupHeaderSize', 'PickupGrantJournalCapacity', 'PickupDropJournalCapacity')
    $members['EtgMultiplayerPickupState.cs'] = @('PickupStateMinimum')
    $members['EtgMultiplayerRecoveryCommit.cs'] += @('ClientJournalRestore', 'CaptureClientJournalRestore',
        'CopyRecoveryWallet', 'InstallRecoveryWallet', 'RecoveryBytesSame', 'ClientJournalRestoreIdentified',
        'ClientJournalRestoreOwned', 'ClientJournalRestoreCurrent', 'ClientJournalRestoreCommitted',
        'ClientJournalRestoreRenewable', 'RenewClientJournalRestore')
    $members['EtgMultiplayerVitals.cs'] += @('VitalsEquipBytes', 'VitalsRecordSize', 'MsgVitalsReport',
        'PendingProjectileContact', 'pendingProjectileContacts', 'WriteVitalsRecord', 'ReadVitalsRecord',
        'LocalVitalsReady', 'TickPlayerVitals', 'BuildVitalsReportPacket', 'AcceptVitalsReport', 'AcceptPlayerVitals',
        'WriteVitalsNetworkRecord', 'ReadVitalsNetworkRecord', 'AssembleVitalsEquipment', 'vitalsEquipment',
        'vitalsSendEquipment', 'vitalsReportPage', 'VitalsPagesPerTick')
    $members['EtgMultiplayerRecoveryRecordRefs.cs'] = @('ReadRecoveryVitalsRecord', 'ReadRecoveryEquipmentText')
    $members['EtgMultiplayerClone.cs'] = @('TryBeginTeamClone')
}
$expected = @{
    'capture-waiting' = 'clone-capture-True-True'; 'capture-invents' = 'clone-capture-True-False'
    'publish-waiting' = 'clone-same-floor-same-death'; 'same-floor' = 'clone-cross-floor-renew'
    'before-death' = 'clone-before-old-death'; 'after-death' = 'clone-ack-new-death'
    'host-death' = 'clone-host-life-new-death'; 'revived-death' = 'clone-revived-ordinal'
    'host-lag' = 'clone-host-life-lagging'; 'journal-bit' = 'clone-no-bit'
    'next-downed' = 'clone-native-alive'; 'snapshot-alias' = 'clone-snapshot-not-journal'
    'vitals-waiting' = 'clone-same-floor-same-death'; 'clone-consumer' = 'clone-same-floor-same-death'
    'early-publish' = 'clone-failure-does-not-publish-health'
    'old-damage-order' = 'completion-damage-order-revive-journal-normal'
    'old-special-heal' = 'special-pending-Chest-revive-4'
    'missing-revival-kind' = 'special-pending-Chest-revive-4'
}
$mutations = @{
    'capture-waiting' = @('if ((journal.vitals.flags & 1) != 0 && localCloneWaiting) journal.vitals.flags |= 4;', '')
    'capture-invents' = @('if ((journal.vitals.flags & 1) != 0 && localCloneWaiting) journal.vitals.flags |= 4;', 'if ((journal.vitals.flags & 1) != 0) journal.vitals.flags |= 4;')
    'publish-waiting' = @('if (completion.journalReceipt != null) localCloneWaiting = (completion.after.flags & 4) != 0;', '')
    'same-floor' = @('&& journal.floor == completion.handshake.floor', '')
    'before-death' = @('&& completion.before.deaths == journal.vitals.deaths', '')
    'after-death' = @('&& completion.after.deaths == journal.vitals.deaths', '')
    'host-death' = @('&& life.deaths <= journal.vitals.deaths', '')
    'revived-death' = @('&& life.revivedDeaths < journal.vitals.deaths', '')
    'host-lag' = @('life.deaths <= journal.vitals.deaths', 'life.deaths == journal.vitals.deaths')
    'journal-bit' = @('&& (journal.vitals.flags & 5) == 5', '')
    'next-downed' = @('bool cloneWaiting = completion.nextDowned &&', 'bool cloneWaiting =')
    'snapshot-alias' = @('ClientRecoveryJournal journal = completion.handshake.journal;', 'ClientRecoveryJournal journal = completion.journalReceipt.snapshot;')
    'vitals-waiting' = @('if (localCloneWaiting) flags |= 4;', '')
    'clone-consumer' = @('playerVitals.TryGetValue(slot, out vitals) && (vitals.flags & 4) != 0', 'playerVitals.TryGetValue(slot, out vitals) && false')
    'early-publish' = @('completion.started = true;', 'completion.started = true; localCloneWaiting = true;')
}
No-Reparse $output
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$result = [ordered]@{
    status = 'INCOMPLETE'; issue = $(if ($CloneRecovery) { 1085 } else { 1098 }); suite = $(if ($CloneRecovery) { 'clone' } else { 'completion' })
    relatedIssues = $(if ($CloneRecovery) { @(1085) } else { @(1098, 1215) })
    sourceDirectory = $source; negativeControl = $NegativeControl; compileExit = $null; testExit = $null
    checks = 0; failures = @(); businessStatus = 'NOT_RUN'; observations = @(); observationFailures = 0
    cleanup = 'NOT_RUN'; nativeUnityExecution = $false; harmonyExecution = $false
    projection = @(); compiledInputs = @(); boundaries = @(
        'Full RecoveryCompletion.cs; complete selected handshake and lifecycle members; Unity calls are fault-injectable stubs.',
        'Clone suite uses complete CaptureClientJournal/Validate/Encode/Decode, Vitals Tick/build/read/accept and TryBeginTeamClone.',
        'Inventory, wallet environment, empty NPC sections, admission, file persistence, transport and PrepareLocalClone coroutine are endpoints.',
        'Initial native journal installation is fixture setup; original journal and real frozen snapshot vitals are separate.',
        'Renewal uses complete real receipt capture/identity/current/renewable/renew methods and a named existing-receipt branch projection.',
        'No historical format12 file-envelope sample; no claim of format12 disk-file compatibility or real restart/network/Unity execution.',
        'Damage protection and collisions are native fields; fixture property callbacks/faults are simulated endpoints, not native setter callbacks.',
        'Five old immediate-stop assertions still execute as observations; they are not PASS or SKIP. No-publication and no-replay remain checked.',
        'Ghost entry is observed through the ClearGhostShots endpoint; the complete actual helper and completion ordering remain unmodified.',
        'Special revival cases execute the real completion and ApplyLocalCoopRevival; dedicated native coroutine entry points record owner, kind and destination without running Unity.',
        'Gun Soul and NPC dependencies provide empty-world boundaries; active Gun Soul revival is unsupported by this fixture.')
}
try {
    $extractor = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/extract_product_members.ps1'
    $projectionPath = Join-Path $output 'CompletionMembers.cs'
    $scratch.Add($projectionPath)
    & $extractor -Source $source -Out $projectionPath -Members $members -Usings @('System.IO', 'System.Net', 'System.Reflection', 'Dungeonator')
    $projection = [IO.File]::ReadAllText($projectionPath)
    $completion = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerRecoveryCompletion.cs'))
    if ($NegativeControl -eq 'old-special-heal') {
        $completion = Replace-Once $completion 'heal = heal && !pendingRevival;' 'heal = heal;'
        $result.mutation = 'Restore pre-1215 ordinary-heal consumption while keeping the corrected snapshot.'
    }
    if ($NegativeControl -eq 'missing-revival-kind') {
        $completion = Replace-Once $completion 'revival = source.revival, ' ''
        $result.mutation = 'Restore pre-1215 snapshot kind omission.'
    }
    if ($NegativeControl -eq 'old-damage-order') {
        $completion = Replace-Once $completion 'RestoreCoopPlayerNative(player, false, ownsSnapshot, completion.nativeDamage,' (
            'if (ownsSnapshot) completion.nativeDamage = completion.coopDamage;' + "`n                " +
            'RestoreCoopPlayerNative(player, false, ownsSnapshot, completion.coopDamage,')
        $result.mutation = 'Restore exactly the pre-1098 expected-value assignment and helper argument in generated completion only.'
    }
    if ($CloneRecovery) {
        $commitPath = Join-Path $source 'EtgMultiplayerRecoveryCommit.cs'
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($commitPath))
        $method = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'RestoreClientJournalTransaction'
        })
        if ($method.Count -ne 1) { throw 'Missing restore transaction.' }
        $existing = @($method[0].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -eq 'clientJournalRestores.TryGetValue(player, out previous)'
        })
        if ($existing.Count -ne 1) { throw 'Missing existing-receipt branch.' }
        $projection += "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private void FixtureRenewCompletedJournal(ClientRecoveryJournal journal) { PlayerController player = GameManager.Instance.PrimaryPlayer; ClientJournalRestore previous; " +
            $existing[0].ToString() + ' throw new InvalidOperationException("Fixture requires an existing receipt."); } } }'
        $result.projection = @(@{ name = 'FixtureRenewCompletedJournal'; source = $commitPath;
            line = $tree.GetLineSpan($existing[0].Span).StartLinePosition.Line + 1;
            boundary = 'Only existing-receipt branch; transaction wrapper and first installation excluded.' })
        if ($NegativeControl -ne 'none') {
            $mutation = $mutations[$NegativeControl]
            if ($NegativeControl -in @('capture-waiting', 'capture-invents', 'vitals-waiting', 'clone-consumer')) {
                $projection = Replace-Once $projection $mutation[0] $mutation[1]
            } else { $completion = Replace-Once $completion $mutation[0] $mutation[1] }
        }
    }
    $generated = Join-Path $output 'RecoveryProduct.cs'
    $completionPath = Join-Path $output 'RecoveryCompletion.cs'
    $exe = Join-Path $output 'RecoveryTests.exe'
    $scratch.Add($generated); $scratch.Add($completionPath); $scratch.Add($exe)
    Write-NewText $generated $projection
    Write-NewText $completionPath $completion
    foreach ($path in @($generated, $completionPath)) {
        $parsed = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
        $parseErrors = @($parsed.GetDiagnostics() | Where-Object { $_.Severity.ToString() -eq 'Error' })
        if ($parseErrors.Count) { throw "Generated source parse failed: $path $parseErrors" }
    }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compiled = @($generated, $completionPath, (Join-Path $PSScriptRoot 'RecoveryCompletionTests.cs')) +
        @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerMeterWire.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerReliableStream.cs',
            'EtgMultiplayerVitalsEquipmentWire.cs', 'EtgMultiplayerPacketSlice.cs',
            'EtgMultiplayerCompatEquipmentRefs.cs' | ForEach-Object { Join-Path $source $_ })
    $define = 'RECOVERY_COMPLETION'
    $main = 'RecoveryCompletionMain'
    if ($CloneRecovery) {
        $compiled += @('CloneRecoveryBoundaries.cs', 'CloneRecoveryTests.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ })
        $define += ';CLONE_RECOVERY'; $main = 'CloneRecoveryMain'
    } else {
        $compiled += Join-Path $PSScriptRoot 'SpecialRevivalRecoveryTests.cs'
    }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.dll')",
        "/reference:$(Join-Path (Split-Path -Parent $compiler) 'System.Core.dll')",
        "/define:$define", "/main:$main", "/out:$exe") + $compiled
    $result.compiledInputs = $compiled
    $compileLog = @(& $compiler @arguments 2>&1 | ForEach-Object { [string]$_ })
    $result.compileExit = $LASTEXITCODE
    Write-NewText (Join-Path $output 'compile.log') ($compileLog -join "`n")
    if ($result.compileExit -ne 0) { throw 'Compilation failed; not negative-control evidence.' }
    $testLog = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.testExit = $LASTEXITCODE
    Write-NewText (Join-Path $output 'tests.log') ($testLog -join "`n")
    $testLog | Write-Output
    $result.checks = @($testLog | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($testLog | Where-Object { $_ -match '^FAIL ' })
    $result.executionErrors = @($testLog | Where-Object { $_ -match '^ERROR ' })
    if ($result.executionErrors.Count) { throw 'Unexpected fixture exception; not negative-control evidence.' }
    $result.observations = @($testLog | Where-Object { $_ -match '^OBSERVATION ' })
    if (-not $CloneRecovery) {
        $observationSummary = @($testLog | Where-Object { $_ -match '^RECOVERY-OBSERVATIONS count=(\d+) failures=(\d+) ' })
        if ($observationSummary.Count -ne 1) { throw 'Missing unique observation summary.' }
        [void]($observationSummary[0] -match '^RECOVERY-OBSERVATIONS count=(\d+) failures=(\d+) ')
        $result.observationFailures = [int]$Matches[2]
        if ([int]$Matches[1] -ne $result.observations.Count -or $result.observations.Count -ne 5) { throw 'Observation count mismatch.' }
        foreach ($name in @('boundary-down-collisions', 'boundary-down-flat-color', 'boundary-down-shader-flag',
            'boundary-down-animation-stop', 'boundary-revive-hand-render')) {
            $rows = @($result.observations | Where-Object { $_.StartsWith('OBSERVATION completion-retire-' + $name + ' ', [StringComparison]::Ordinal) })
            if ($rows.Count -ne 1) { throw "Observation missing or duplicated: $name" }
        }
        $unexpectedObservations = @($result.observations | Where-Object { $_ -match 'status=UNEXPECTED_FAILURE' })
        if ($unexpectedObservations.Count -ne $result.observationFailures -or $result.observationFailures) {
            throw 'Synthetic observation lost reachability, publication safety or no-replay behavior.'
        }
    } elseif ($result.observations.Count) { throw 'Clone suite unexpectedly reported completion observations.' }
    $prefix = if ($CloneRecovery) { 'CLONE-RECOVERY' } else { 'RECOVERY-COMPLETION' }
    $summaries = @($testLog | Where-Object { $_ -match "^$prefix checks=(\d+) failures=(\d+) " })
    if ($summaries.Count -ne 1) { throw 'Missing unique summary.' }
    [void]($summaries[0] -match "^$prefix checks=(\d+) failures=(\d+) ")
    if ([int]$Matches[1] -ne $result.checks -or [int]$Matches[2] -ne $result.failures.Count -or $result.checks -eq 0) { throw 'Summary/count mismatch.' }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures.Count) { throw 'Positive behavioral counterexample.' }
        $result.businessStatus = 'PASS_OFFLINE_ONLY'
        $result.status = if ($result.observations.Count) { 'PASS_OFFLINE_WITH_REPORTED_LIMITATIONS' } else { 'PASS_OFFLINE_ONLY' }
    } else {
        $result.expectedFailure = $expected[$NegativeControl]
        $named = @($result.failures | Where-Object { $_.StartsWith('FAIL ' + $result.expectedFailure + ' ', [StringComparison]::Ordinal) })
        if ($result.testExit -ne 1 -or $named.Count -ne 1) { throw 'Expected named behavioral failure not reached.' }
        if ($NegativeControl -eq 'old-damage-order' -and
            -not $named[0].Contains('Recovery native state changed during completion.')) {
            throw 'Old-order control failed for a different reason.'
        }
        $result.businessStatus = 'EXPECTED_BEHAVIOR_FAILURE'
        $result.status = 'EXPECTED_BEHAVIOR_FAILURE'
    }
} catch {
    if ($null -ne $result.testExit) { $result.businessStatus = 'FAIL' }
    $result.status = 'FAIL'; $result.error = $_.Exception.ToString(); $result.scriptStackTrace = $_.ScriptStackTrace
    throw
} finally {
    try {
        No-Reparse $output
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'Output has an active consumer.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            No-Reparse $path
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path).PSIsContainer -or (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Scratch owner/type changed.' }
            }
        }
        foreach ($path in $scratch) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        Write-NewText (Join-Path $output 'result.json') ($result | ConvertTo-Json -Depth 10)
        Write-Output "RESULT $output"
    }
}
