param([string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) ('build/recovery-20261201-' + [guid]::NewGuid().ToString('N'))))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$source = Join-Path $project 'src'
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $output.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be inside this worktree build directory.'
}
if (Test-Path -LiteralPath $output) { throw 'Output must be a new directory.' }
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "RECOVERY_OUTPUT $output"
try {
$members = [ordered]@{
    'EtgMultiplayerRecoveryState.cs' = @('RecoveryPersistSeconds', 'RecoveryMagic', 'RecoveryFormat',
        'ClientJournalFormat', 'HostCheckpointFormat', 'MaxRecoveryBytes', 'RecoveryBodyFormat',
        'PackRecoveryFile', 'UnpackRecoveryFile', 'WriteRecoveryFileCore', 'WriteRecoveryFile', 'ReadRecoveryFile')
    'EtgMultiplayerReconnect.cs' = @('PersistClientRecovery', 'MarkClientRecoveryDirty', 'SaveClientRecovery',
        'ClientRecoverySaveResult', 'ClientRecoveryBlocked', 'CompleteClientRecoveryWrite', 'TickClientRecoveryPersistence',
        'FlushRecoveryWrites', 'ShutdownRecoveryWriter', 'TickPendingRecoveryHandshake', 'RefreshRecoverySaveSlot',
        'RecoverySlotPath', 'PrepareClientRecovery', 'RetryFailedClientRecoveryWrite',
        'LoadBufferedClientJournal', 'TryLoadBufferedClientJournal')
    'EtgMultiplayerCurrency.cs' = @('RequestIncomePersist', 'TickIncomePersist', 'CompleteIncomeRecoveryWrite',
        'WaitForIncomeRecoveryWrite', 'ReconcileIncomeJournal', 'ResetIncomeState', 'AdoptIncomeContinuation',
        'InstallLocalIncomeBaseline', 'baselineIdFrom',
        'WriteIncomeJournal', 'RequestIncomeBaseline', 'IncomePersistRetrySeconds', 'IncomePersistMaxAttempts',
        'RecoveryKindIncome', 'CoinBaselineRequestSeconds', 'AckDurable', 'AckNeedBaseline')
    'EtgMultiplayerPickups.cs' = @('AcknowledgeDurablePickupGrants', 'HandlePickupRemove', 'HandlePickupDropAck', 'SendPendingDrop')
    'EtgMultiplayerFloors.cs' = @('QueueRecoveryFloor', 'TickRecoveryFloor', 'ApplyRecoveryFloor', 'BeginHostFloor')
    'EtgMultiplayerMod.cs' = @('OnApplicationQuit', 'OnDestroy', 'CanCreateEnemyDummies')
    'EtgMultiplayerRecoveryCommit.cs' = @('ClientJournalRestore', 'CaptureClientJournalRestore',
        'CopyRecoveryWallet', 'InstallRecoveryWallet', 'RecoveryWalletSame')
    'EtgMultiplayerMenu.cs' = @('LeaveMultiplayerToMainMenu')
    'EtgMultiplayerSessionLeave.cs' = @('HandleRemoteLeave', 'TickRemoteLeave')
    'EtgMultiplayerSession.cs' = @('TickPeerMaintenance', 'PeerTimeout')
    'EtgMultiplayerNpcTradeNetwork.cs' = @('MsgNpcTradeRequest', 'MsgNpcTradeReply', 'NpcTradeNativeNotReadyException',
        'NpcTradeOutbound', 'HandleNpcTradeRequest', 'HandleNpcTradeReply', 'ProcessReceivedNpcTradeRequest',
        'ProcessReceivedNpcTradeReply', 'ProcessNpcTradeCommand', 'SameNpcRequestPayments', 'QueueNpcTradeMessage')
    'EtgMultiplayerNpcTradeStorage.cs' = @('CommitNpcHostTransactions', 'PersistLocalNpcTrades', 'MergeNpcTradeLocalEvidence')
    'EtgMultiplayerNpcHostJournal.cs' = @('PersistNpcContributionState', 'PersistNpcHostJournal', 'SameNpcHostPayload')
    'EtgMultiplayerCrestOffering.cs' = @('CrestOfferingTransaction', 'HandleCrestOfferingPacket', 'ProcessReceivedCrestOffering',
        'PrepareLocalCrestOffering', 'SendLocalCrestOffer', 'TryCommitCrestOffering', 'ApplyCrestOffering', 'AcknowledgeCrestOffering')
    'EtgMultiplayerNpcOxSources.cs' = @('HandleNpcOxSource', 'ProcessReceivedNpcOxSource')
    'EtgMultiplayerGunSoulReset.cs' = @('HandleGunSoulAck')
}
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.IO; using System.Text; using System.Security.Cryptography; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($file in $members.Keys) {
    $text = [IO.File]::ReadAllText((Join-Path $source $file))
    foreach ($name in $members[$file]) {
        $pattern = '(?ms)^        private (?:static )?(?:const [^\r\n]*\b' + $name + ' = [^\r\n]*;|(?:(?:sealed class |enum |bool )' + $name + '\b[^\r\n]*|[^\r\n]*\b' + $name + '\([^\{]*?\))\r?\n        \{.*?^        \})'
        $found = [regex]::Matches($text, $pattern)
        if ($found.Count -ne 1) { throw "Production member mismatch: $file $name" }
        $pieces.Add($found[0].Value)
    }
}
$mod = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerMod.cs'))
$clearReadiness = [regex]::Match($mod, '(?ms)^        private void ClearEnemyDummiesRoomCache\(\)\r?\n        \{.*?^        \}')
if ($clearReadiness.Success) { $pieces.Add($clearReadiness.Value) }
$readinessFields = [regex]::Matches($mod, '(?m)^        private (?:int enemyDummiesFrame|RoomHandler enemyDummiesRoom|List<RoomHandler> enemyDummiesRooms|bool canCreateEnemyDummiesThisFrame)\b[^;]*;')
if ($readinessFields.Count -ne 4) { throw 'Enemy readiness cache fields missing.' }
foreach ($field in $readinessFields) { $pieces.Add($field.Value) }
$currency = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerCurrency.cs'))
$baseline = [regex]::Match($currency, '(?s)            if \(IsClient && !incomeBaselineInstalled && mySlot > 0\s+&& [^;]+RequestIncomeBaseline\("retry"\);')
if (-not $baseline.Success) { throw 'TickCurrency baseline branch missing.' }
$pieces.Add('private void TickBaselineRetry(float now) {' + $baseline.Value + '}')
$predicate = [regex]::Match($baseline.Value, '(?s)if \((.*?)\)\s+RequestIncomeBaseline').Groups[1].Value
$pieces.Add('private bool BaselineRetryDue(float now) { return ' + $predicate + '; }')
$walletStart = $currency.IndexOf('            if (IsClient && sessionStarted && GameManager.HasInstance)', [StringComparison]::Ordinal)
if ($walletStart -lt 0) { throw 'TickCurrency wallet change branch missing.' }
$walletBlock = [regex]::Match($currency.Substring($walletStart), '(?s)^.*?\r?\n            \}').Value
$pieces.Add('private void TickWalletChange() {' + $walletBlock + '}')
$pieces.Add('} }')
$generated = Join-Path $output 'ProductMembers.cs'
[IO.File]::WriteAllText($generated, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $output 'RecoveryTests.exe'
$inputs = @($generated, (Join-Path $PSScriptRoot 'Test20261201_recovery.cs'), (Join-Path $PSScriptRoot 'Lifecycle20261201_recovery.cs'),
    (Join-Path $PSScriptRoot 'Receive20261201_recovery.cs'), (Join-Path $PSScriptRoot 'Review2074_20261201_recovery.cs'),
    (Join-Path $PSScriptRoot 'Review2076_20261201_recovery.cs'))
foreach ($file in @('EtgMultiplayerRecoveryFileWriter.cs', 'EtgMultiplayerRecoveryReceive.cs',
    'EtgMultiplayerIncome.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'NpcTradeWire.cs', 'NpcTradeLedger.cs', 'EtgMultiplayerCrestOfferingWire.cs', 'EtgMultiplayerNpcOxSourceWire.cs')) {
    $inputs += Join-Path $source $file
}
& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @inputs 2>&1 | Tee-Object -FilePath (Join-Path $output 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'RECOVERY_COMPILE_FAILED' }
& $exe $output 2>&1 | Tee-Object -FilePath (Join-Path $output 'tests.log')
if ($LASTEXITCODE -ne 0) { throw 'RECOVERY_TEST_FAILED' }
} finally {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Cleanup blocked: reparse ancestor.'
        }
    }
    $generatedFiles = @(Get-ChildItem -LiteralPath $output -File | Where-Object { $_.Extension -in '.cs', '.exe', '.bin', '.bak', '.tmp' })
    foreach ($file in $generatedFiles) {
        if ($file.DirectoryName -ne $output -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Acl -LiteralPath $file.FullName).Owner -ne $owner) { throw 'Cleanup blocked: output ownership/path.' }
    }
    foreach ($process in @(Get-Process)) {
        if ($process.Path -and $process.Path.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw 'Cleanup blocked: output process remains active.'
        }
    }
    foreach ($file in $generatedFiles) { Remove-Item -LiteralPath $file.FullName -Force }
    'Removed owned generated source, executable and synthetic recovery files; retained compile/test logs.' |
        Set-Content -LiteralPath (Join-Path $output 'cleanup.log')
}
