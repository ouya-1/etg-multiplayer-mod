param([switch]$Mutations, [switch]$Persistence)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/crest-offering-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @{}
foreach ($name in @('EtgMultiplayerCrestState.cs','EtgMultiplayerCrestWire.cs','EtgMultiplayerCrestOfferingWire.cs',
    'EtgMultiplayerCrestOffering.cs','EtgMultiplayerCrestRecovery.cs','EtgMultiplayerTransactionLedger.cs','EtgMultiplayerPacketSlice.cs')) {
    $sources[$name] = [IO.File]::ReadAllText((Join-Path $project "src/$name"))
}
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrestOfferingTests.cs'))
$environmentSource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerEnvironment.cs'))
$conversationSource = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerCrestConversation.cs'))
function Read-Member([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing production member: $signature" }
    $opening = $source.IndexOf('{', $start)
    $depth = 0
    for ($position = $opening; $position -lt $source.Length; $position++) {
        if ($source[$position] -eq '{') { $depth++ }
        if ($source[$position] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $source.Substring($start, $position - $start + 1) }
        }
    }
    throw "Unterminated production member: $signature"
}
$members = @{
    '/*PENDING_REQUEST*/' = 'private sealed class PendingEnvironmentRequest'
    '/*HOST_QUEUE*/' = 'private sealed class HostEnvironmentQueue'
    '/*QUEUE_FOR*/' = 'private HostEnvironmentQueue HostEnvironmentQueueFor('
    '/*HOST_TICK*/' = 'private void TickHostEnvironmentRequests('
}
foreach ($marker in $members.Keys) { $fixture = $fixture.Replace($marker, (Read-Member $environmentSource $members[$marker])) }
$fixture = $fixture.Replace('/*CONVERSATION_OFFERING*/', (Read-Member $conversationSource 'private static bool CrestConversationOfferingCurrent('))
if ($Persistence) {
    foreach ($signature in @('private bool PersistNpcContributionState(', 'private bool EnsureNpcHostTransactions(')) {
        $fixture = $fixture.Replace((Read-Member $fixture $signature), '')
    }
    $sources['EtgMultiplayerNpcHostJournal.cs'] = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerNpcHostJournal.cs'))
    $sources['CrestPersistenceTests.cs'] = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrestPersistenceTests.cs'))
    $sources['CrestCheckpointContinuationTests.cs'] = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CrestCheckpointContinuationTests.cs'))
    $members = [ordered]@{
        'EtgMultiplayerRecoveryJournal.cs' = @('private sealed class RecoveryDrop', 'private sealed class ClientRecoveryJournal',
            'private static void ValidateClientJournal(', 'private static byte[] EncodeClientJournal(', 'private static ClientRecoveryJournal DecodeClientJournal(')
        'EtgMultiplayerHostCheckpointState.cs' = @('private sealed class CheckpointPlayer', 'private sealed class HostCheckpoint',
            'private static byte[] EncodeCheckpointPlayer(', 'private static CheckpointPlayer DecodeCheckpointPlayer(', 'private static byte[] ReadCheckpointBytes(',
            'private static byte[] EncodeHostCheckpoint(', 'private static HostCheckpoint DecodeHostCheckpoint(',
            'private static void WriteCheckpointString(', 'private static string ReadCheckpointString(', 'private static bool ReadCheckpointBool(')
        'EtgMultiplayerNpcCheckpoint.cs' = @('private static void ValidateNpcCheckpoint(', 'private static void RebaseNpcCheckpoint(')
        'EtgMultiplayerNpcTradeStorage.cs' = @('private bool EnsureNpcHostTransactions(')
        'EtgMultiplayerRecoveryCommit.cs' = @('private void RestoreClientJournalTransaction(')
    }
    foreach ($name in $members.Keys) {
        $source = [IO.File]::ReadAllText((Join-Path $project "src/$name"))
        $body = foreach ($signature in $members[$name]) { Read-Member $source $signature }
        $sources[$name] = "using System; using System.IO; using System.Net; using System.Text; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($body -join "`n") + "`n} }"
    }
}
$sources['CrestOfferingTests.cs'] = $fixture
$cases = @(@{name='baseline'; file=''; from=''; to=''; expected=''})
if ($Mutations) {
    $cases += @(
        @{name='NoQueueDeadline'; file='EtgMultiplayerCrestOffering.cs'; from='transaction.cancelled || Time.unscaledTime >= transaction.expiresAt || frame.floor'; to='transaction.cancelled || frame.floor'; expected='expired queued request never begins collection'},
        @{name='NoCollectionDeadline'; file='EtgMultiplayerCrestOffering.cs'; from='if (Time.unscaledTime >= transaction.expiresAt || transaction.frame.floor'; to='if (transaction.frame.floor'; expected='collection deadline does not renew'},
        @{name='NoDialogDrain'; file='EtgMultiplayerCrestOffering.cs'; from='TickHostEnvironmentRequests(true);'; to=''; expected='host dialog does not block crest queue'},
        @{name='NoQualification'; file='EtgMultiplayerCrestOffering.cs'; from='if (transaction.frame.offerings[transaction.frame.requester] != transaction.frame.token)'; to='if (false)'; expected='replacement cannot qualify original confirmation'},
        @{name='NoCommitJournal'; file='EtgMultiplayerCrestOffering.cs'; from='if (!PersistNpcContributionState()) { transaction.committed = false; return; }'; to=''; expected='failed host journal cannot authorize open'},
        @{name='NoExactReference'; file='EtgMultiplayerCrestOffering.cs'; from='&& crestOfferingItems.TryGetValue(token, out item) && item != null && player.passiveItems.Contains(item)'; to='&& (item = player.passiveItems.Find(value => value is CathedralCrestItem)) != null'; expected='concurrent rejection never recaptures replacement'},
        @{name='NoNonrequester'; file='EtgMultiplayerCrestOffering.cs'; from='if (owner != participantId) SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);'; to='if (owner == transaction.frame.requester) SendCrestOffering(transaction, owner, CrestOfferingCommand.Commit);'; expected='requester and nonrequester consume at commit'},
        @{name='NoRecoveryBinding'; file='EtgMultiplayerCrestRecovery.cs'; from='bindings.Add(item.Key, player.passiveItems[item.Value]);'; to=''; expected='recovery binds old token to restored exact inventory'}
    )
}
if ($Persistence -and $Mutations) {
    $cases = @($cases[0]) + @(
        @{name='NoClientTail'; file='EtgMultiplayerRecoveryJournal.cs'; from='if (journal.crest != null) WriteCrestRecovery(writer, journal.crest);'; to=''; expected='client carrier retains exact token and cross-floor commit'},
        @{name='NoHostTail'; file='EtgMultiplayerNpcHostJournal.cs'; from='if (journal.crest != null) WriteCrestRecovery(writer, journal.crest);'; to=''; expected='host carrier retains exact token and cross-floor commit'},
        @{name='NoCheckpointTail'; file='EtgMultiplayerHostCheckpointState.cs'; from='if (player.crest != null) WriteCrestRecovery(writer, player.crest);'; to=''; expected='checkpoint carrier retains exact token and cross-floor commit'},
        @{name='NoHostRead'; file='EtgMultiplayerNpcTradeStorage.cs'; from='RestoreCrestTransactions(journal.crest);'; to=''; expected='host restart loads durable commit without rebinding inventory'},
        @{name='NoCommitBinding'; file='EtgMultiplayerRecoveryCommit.cs'; from='RestoreCrestRecovery(restore.snapshot.crest, player);'; to=''; expected='client restore installs exact saved binding'},
        @{name='NoFailureCleanup'; file='EtgMultiplayerRecoveryCommit.cs'; from='RetainMountedCrestBindings(restore.player);'; to=''; expected='failed native replacement removes dead old bindings'},
        @{name='NoCrestCheckpointRebase'; file='EtgMultiplayerNpcCheckpoint.cs'; from='frame.epoch = epoch;'; to=';'; expected='rebased crest checkpoint encodes before native restore'},
        @{name='HostOnlyCrestCheckpointRebase'; file='EtgMultiplayerNpcCheckpoint.cs'; from='if (pair.Key.crest != null)'; to='if (pair.Key.slot == 0 && pair.Key.crest != null)'; expected='rebased crest checkpoint encodes before native restore'},
        @{name='ChangeCrestSourceFloor'; file='EtgMultiplayerNpcCheckpoint.cs'; from='frame.epoch = epoch;'; to='{ frame.epoch = epoch; frame.floor++; }'; expected='checkpoint migration preserves crest operation source floor owner and token'}
    )
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$results = foreach ($case in $cases) {
    $directory = Join-Path $out $case.name
    $null = New-Item -ItemType Directory -Path $directory
    $paths = foreach ($name in $sources.Keys) {
        $text = $sources[$name]
        if ($case.file -eq $name) {
            if (!$text.Contains($case.from)) { throw "Missing mutation anchor: $($case.name)" }
            $text = $text.Replace($case.from, $case.to)
        }
        $path = Join-Path $directory $name
        [IO.File]::WriteAllText($path, $text)
        $path
    }
    $executable = Join-Path $directory 'test.exe'
    $entry = if ($Persistence) { 'EtgMultiplayer.CrestPersistenceTests' } else { 'EtgMultiplayer.EtgMultiplayerPlugin' }
    $compile = & $compiler /nologo /utf8output /langversion:5 "/main:$entry" "/out:$executable" $paths 2>&1
    $compile | Set-Content -LiteralPath (Join-Path $directory 'compile.log') -Encoding utf8
    if ($LASTEXITCODE -ne 0) { $compile | Write-Output; throw "Compile failed: $($case.name)" }
    $lines = & $executable 2>&1
    $exit = $LASTEXITCODE
    $lines | Set-Content -LiteralPath (Join-Path $directory 'result.log') -Encoding utf8
    $passed = if ($case.expected) { $exit -ne 0 -and ($lines -join "`n").Contains('FAIL: ' + $case.expected) } else { $exit -eq 0 }
    if (!$passed) { $lines | Write-Output; throw "Crest offering check failed: $($case.name)" }
    [ordered]@{name=$case.name; passed=$passed; exitCode=$exit; expected=$case.expected}
}
[ordered]@{nativeUnityExecution=$false; results=@($results)} | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PASS crest-offering evidence=$out"
