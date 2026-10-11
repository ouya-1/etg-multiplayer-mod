param(
    [string]$SourceDirectory = '',
    [string]$Label = 'current',
    [string]$OutputRoot = '',
    [switch]$Equipment,
    [switch]$PostInventory,
    [switch]$HostContinuation
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($PostInventory) { $Equipment = $true }
if ($HostContinuation) { $Equipment = $true }
if ($HostContinuation -and $PostInventory) { throw 'HostContinuation and PostInventory are separate fixtures.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
if (-not $OutputRoot) { $OutputRoot = Join-Path $project 'local/sync-implementation-20261009-084000' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$out = Join-Path (Resolve-Path -LiteralPath $OutputRoot).Path ("recovery-journal-income-$Label-" + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$files = @('EtgMultiplayerProtocol.cs','EtgMultiplayerRecoveryReadiness.cs','EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerIncome.cs','EtgMultiplayerCurrency.cs','EtgMultiplayerMod.cs','EtgMultiplayerRecoveryJournal.cs',
    'EtgMultiplayerRecoveryState.cs','EtgMultiplayerCoinBaselineTransfer.cs','EtgMultiplayerReconnect.cs',
    'EtgMultiplayerNpcHostJournal.cs')
if ($Equipment) { $files += 'EtgMultiplayerHostContinuation.cs' }
$commit = Test-Path -LiteralPath (Join-Path $source 'EtgMultiplayerRecoveryCommit.cs')
if ($commit) { $files += 'EtgMultiplayerRecoveryCommit.cs' }
$identities = @()
foreach ($name in $files) {
    $path = Join-Path $source $name
    $frozen = Join-Path $inputs.FullName $name
    Copy-Item -LiteralPath $path -Destination $frozen
    $identities += @{ path=$path; frozen=$frozen; sha256=(Get-FileHash -LiteralPath $frozen).Hash }
}
$fixtures = @('RecoveryPluginTests.cs','RecoveryIncomePersistenceTests.cs','RecoveryJournalIncomeTests.cs',
    'RecoveryCommitFixture.cs','test_recovery_journal_income.ps1')
if ($Equipment) { $fixtures += 'RecoveryInventoryFailureTests.cs' }
if ($PostInventory) { $fixtures += 'RecoveryPostInventoryTests.cs' }
if ($HostContinuation) { $fixtures += 'RecoveryHostContinuationTests.cs' }
foreach ($name in $fixtures) {
    $path = Join-Path $PSScriptRoot $name
    $frozen = Join-Path $inputs.FullName $name
    Copy-Item -LiteralPath $path -Destination $frozen
    $identities += @{ path=$path; frozen=$frozen; sha256=(Get-FileHash -LiteralPath $frozen).Hash }
}
$members = @{
    'EtgMultiplayerMod.cs' = @('BeginRecoveryBarrier','RecoveryBaselineReady','TickRecoveryBarrier','RecoveryNamespaceMatches')
    'EtgMultiplayerCurrency.cs' = @('IncomeDomainProvider','IncomeDomainReady','OnIncomeRecoveryCancelled',
        'IncomeApplicationReady','InstallIncomeBaseline','InstallBaselineCoinState','baselineIdFrom','SyntheticCommit',
        'CommitContentHash','RequestIncomePersist','TickIncomePersist','WriteIncomeJournal','IncomePersistRetrySeconds',
        'IncomePersistMaxAttempts','RecoveryKindIncome','TryPrepareBaselineCoinState','CoinBaselineCoinSize',
        'AckNeedBaseline','pendingCoinExpirations','ReconcileIncomeJournal')
    'EtgMultiplayerCoinBaselineTransfer.cs' = @('coinSnapshotApplying','coinSnapshotRevisionBoundary')
    'EtgMultiplayerReconnect.cs' = @('PersistClientRecovery')
    'EtgMultiplayerNpcHostJournal.cs' = @('RecoveryKindNpcHost','NpcHostJournalFormat')
    'EtgMultiplayerRecoveryJournal.cs' = @('RecoveryDrop','ClientRecoveryJournal','ValidateClientJournal',
        'EncodeClientJournal','DecodeClientJournal','CaptureClientJournal','RestoreClientJournal','ValidateClientRecoveryAssets')
    'EtgMultiplayerRecoveryState.cs' = @('MaxRecoveryBytes','RecoverySelectedItem','applyingRecovery',
        'RecoveryEquipment','RecoveryInventory','CaptureRecoveryEquipment','CaptureRecoveryInventory',
        'RequireRecovery','ValidateRecoveryInventory','WriteRecoveryEquipment','ReadRecoveryEquipment',
        'EncodeRecoveryInventory','DecodeRecoveryInventory','ValidateRecoveryAssets','ApplyRecoveryInventory',
        'RecoveryMagic','RecoveryFormat','ClientJournalFormat','PackRecoveryFile','UnpackRecoveryFile')
}
if ($Equipment) {
    $members['EtgMultiplayerRecoveryState.cs'] += @('CreateRecoveryItem','RecoveryItemMounted',
        'MountRecoveryItem','MountRecoveryGun','DeserializeRecoveryItem','RestoreFallbackGun')
    $members['EtgMultiplayerReconnect.cs'] += @('PrepareRecoveryForFloorLoad','TickClientRecovery')
    $members['EtgMultiplayerHostContinuation.cs'] = @('RestoreCheckpointPlayer','TickHostContinuation')
    if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerHostContinuation.cs')).Contains('BeginCheckpointNativeRestore')) {
        $members['EtgMultiplayerHostContinuation.cs'] += @('CheckpointNativeRestoreCapacity','checkpointNativeRestores',
            'activeCheckpointNativeRestore','CheckpointNativeRestore','BeginCheckpointNativeRestore',
            'CheckpointNativeRestoreMatches','RequireCheckpointNativeRestore','FailCheckpointNativeRestore')
        if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerHostContinuation.cs')).Contains('ReleaseCheckpointRecoveryProtection')) {
            $members['EtgMultiplayerHostContinuation.cs'] += 'ReleaseCheckpointRecoveryProtection'
        }
    }
    if ($HostContinuation) { $members['EtgMultiplayerHostContinuation.cs'] += 'PrepareHostContinuationForFloorLoad' }
}
# The before source has no quarantine field; bind it when the product owns it.
if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerRecoveryState.cs')).Contains('recoveryInventoryQuarantine')) {
    $members['EtgMultiplayerRecoveryState.cs'] += 'recoveryInventoryQuarantine'
}
if ((Get-Content -Raw -LiteralPath (Join-Path $inputs.FullName 'EtgMultiplayerReconnect.cs')).Contains('ClientInventoryPreparationMatches')) {
    $members['EtgMultiplayerReconnect.cs'] += @('ClientInventoryPreparation','clientInventoryPreparation',
        'ClearClientInventoryPreparation','ClientInventoryPreparationMatches','RequireClientInventoryPreparation')
}
$extracted = Join-Path $inputs.FullName 'JournalProductMembers.cs'
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
Copy-Item -LiteralPath $extractor -Destination (Join-Path $inputs.FullName 'extract_product_members.ps1')
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $inputs.FullName -Out $extracted `
    -Members $members -Usings @('System.IO','System.Net','System.Reflection','System.Security.Cryptography')
$sources = @('EtgMultiplayerProtocol.cs','EtgMultiplayerRecoveryReadiness.cs','EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerIncome.cs','RecoveryPluginTests.cs','RecoveryIncomePersistenceTests.cs',
    'RecoveryJournalIncomeTests.cs','RecoveryCommitFixture.cs','JournalProductMembers.cs') | ForEach-Object { Join-Path $inputs.FullName $_ }
if ($commit) { $sources += Join-Path $inputs.FullName 'EtgMultiplayerRecoveryCommit.cs' }
if ($Equipment) { $sources += Join-Path $inputs.FullName 'RecoveryInventoryFailureTests.cs' }
if ($PostInventory) { $sources += Join-Path $inputs.FullName 'RecoveryPostInventoryTests.cs' }
if ($HostContinuation) { $sources += Join-Path $inputs.FullName 'RecoveryHostContinuationTests.cs' }
$compiler = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $out 'RecoveryJournalIncomeTests.exe'
$arguments = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-target:exe',
    '-main:EtgMultiplayer.RecoveryJournalIncomeTests',"-out:$exe") + $sources
if ($Equipment) {
    $arguments = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-target:exe',
        '-define:RECOVERY_EQUIPMENT','-main:EtgMultiplayer.RecoveryInventoryFailureTests',"-out:$exe") + $sources
}
if ($PostInventory) {
    $arguments = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-target:exe',
        '-define:RECOVERY_EQUIPMENT;RECOVERY_POST_INVENTORY',
        '-main:EtgMultiplayer.RecoveryPostInventoryTests',"-out:$exe") + $sources
}
if ($HostContinuation) {
    $arguments = @('-nologo','-utf8output','-codepage:65001','-langversion:5','-target:exe',
        '-define:RECOVERY_EQUIPMENT;RECOVERY_HOST_CONTINUATION',
        '-main:EtgMultiplayer.RecoveryHostContinuationTests',"-out:$exe") + $sources
}
if ($commit) { $arguments = @('-define:RECOVERY_COMMIT') + $arguments }
$compile = @(& $compiler @arguments 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$testExit = $null
$log = @()
if ($compileExit -eq 0) {
    $log = @(& $exe 2>&1)
    $testExit = $LASTEXITCODE
}
Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $log -Encoding utf8
$outputs = @('compile.log','run.log','inputs/JournalProductMembers.cs','inputs/JournalProductMembers.cs.identity.json')
if (Test-Path -LiteralPath $exe) { $outputs += 'RecoveryJournalIncomeTests.exe' }
$outputHashes = @($outputs | ForEach-Object {
    $path = Join-Path $out $_
    @{ path=$path; size=(Get-Item -LiteralPath $path).Length; sha256=(Get-FileHash -LiteralPath $path).Hash }
})
$result = @{
    status = $(if ($compileExit -eq 0 -and $testExit -eq 0) {'PASS'} else {'FAIL'})
    compileExit=$compileExit; testExit=$testExit; inputs=$identities; compiler=$compiler
    compilerSha256=(Get-FileHash -LiteralPath $compiler).Hash; arguments=$arguments
    productMethods=$members; nativeExecution=$false; equipmentFixture=[bool]$Equipment
    postInventoryFixture=[bool]$PostInventory
    hostContinuationFixture=[bool]$HostContinuation
    recoveryCommitFixture=[bool]$commit
    harmonyExecution=$false
    identityExecution='fixture'
    boundary='projected product journal/inventory/tick; fixture Unity/native, NPC, host admission, vitals and drop codecs; no terminal handshake execution'
    postInventoryCases=$(if ($PostInventory) { @($log | Where-Object { "$_" -match '^(PASS|FAIL) post-' }).Count } else { 0 })
    equipmentCases=$(if ($Equipment) { @($log | Where-Object { "$_" -match '^(PASS|FAIL) equipment-' }).Count } else { 0 })
    outputHashes=$outputHashes
    extractor=@{ path=$extractor; frozen=(Join-Path $inputs.FullName 'extract_product_members.ps1');
        sha256=(Get-FileHash -LiteralPath $extractor).Hash }
}
$result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$compile | Write-Output
$log | Write-Output
Write-Output "RESULT $out"
if ($result.status -ne 'PASS') { throw 'Recovery journal income regression failed; evidence retained' }
