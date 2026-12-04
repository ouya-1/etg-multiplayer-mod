param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [string]$OutputDirectory,
    [switch]$NoMutations,
    [ValidateNotNullOrEmpty()][string[]]$Mutation = @(),
    [ValidateSet('Transactions','ResultRegressions')][string]$Suite = 'Transactions',
    [switch]$NoBaseline
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; no Windows PowerShell fallback.' }
$project = Split-Path -Parent $PSScriptRoot
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($NoBaseline -and $Suite -ne 'ResultRegressions') { throw 'NO_BASELINE_REQUIRES_RESULT_SUITE' }
$selectedMutations = @($Mutation | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Select-Object -Unique)
if ($selectedMutations.Count -and ($NoMutations -or $Suite -ne 'Transactions')) { throw 'MUTATION_FILTER_REQUIRES_TRANSACTIONS_WITH_MUTATIONS' }

function Assert-Under([string]$path,[string]$root,[string]$label) {
    $full = [System.IO.Path]::GetFullPath($path); $rootFull = [System.IO.Path]::GetFullPath($root)
    if (-not $full.StartsWith($rootFull + [System.IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
        throw "PATH_ESCAPES_ROOT ${label}: $full"
    }
    $full
}
function Assert-NoReparseAncestors([string]$path,[string]$label) {
    $current = [System.IO.Path]::GetFullPath($path)
    while (-not [string]::IsNullOrEmpty($current)) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { throw "REPARSE_ANCESTOR ${label}: $current" }
        }
        $parent = [System.IO.Path]::GetDirectoryName($current)
        if ($parent -eq $current) { break }
        $current = $parent
    }
}
function Assert-TreeNoReparse([string]$path,[string]$label) {
    if (-not (Test-Path -LiteralPath $path)) { return }
    foreach ($item in Get-ChildItem -LiteralPath $path -Recurse -Force) {
        if (($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0) { throw "REPARSE_DESCENDANT ${label}: $($item.FullName)" }
    }
}
function Invoke-RoundProcess([string]$FilePath,[string[]]$Arguments,[string]$WorkDirectory,[string]$LogPath) {
    $out = $LogPath + '.out'; $err = $LogPath + '.err'
    $quoted = @($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } })
    $process = Start-Process -FilePath $FilePath -ArgumentList $quoted -WorkingDirectory $WorkDirectory -WindowStyle Hidden -PassThru `
        -RedirectStandardOutput $out -RedirectStandardError $err
    $processes.Add($process)
    $exited = $process.WaitForExit(60000)
    if (-not $exited) { $process.Kill(); $process.WaitForExit() }
    $text = (Get-Content -LiteralPath $out -Raw -ErrorAction SilentlyContinue) + "`n" +
            (Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue)
    Set-Content -LiteralPath $LogPath -Value $text -Encoding utf8NoBOM
    $script:roundProcessLedger += [pscustomobject]@{
        name = [IO.Path]::GetFileName($FilePath); pid = $process.Id; exitCode = $process.ExitCode
        waited = $true; timeout = -not $exited; path = $FilePath }
    if (-not $exited) { throw "CHILD_TIMEOUT: $FilePath" }
    $process.ExitCode
}
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$output = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') } else {
    Join-Path $tempRoot ('etgm-npc-transactions-' + [guid]::NewGuid().ToString('N'))
}
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
    -not [IO.Path]::GetFileName($output).StartsWith('etgm-npc-transactions-', [StringComparison]::Ordinal)) {
    throw 'OUTPUT_MUST_BE_EXCLUSIVE_TEMP_CHILD'
}
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
Assert-NoReparseAncestors $output 'OUTPUT'
$fixture = Join-Path $output 'scratch'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$resultPath = Join-Path $output 'result.json'
$processes = [Collections.Generic.List[Diagnostics.Process]]::new()
$state = @{
    sourceDirectory = $sourceRoot; suite = $Suite; outputDirectory = $output
    status = 'NOT_RUN'; testPassed = $false; cleanupOk = $false; runnerExit = 1; error = $null
    fixtureRoot = $fixture; fixtureRootCreated = $false
    cleanup = 'NOT_RUN'; cleanupDetail = @(); residual = @(); residualPaths = @()
    nativeUnityExecution = $false; realTransport = $false; storageCodecFixture = $true; roundProcesses = @()
    mutationRun = ($Suite -eq 'Transactions' -and -not $NoMutations); cases = @(); mutantsKilled = 0; mutantsRequested = 0
    selectedMutations = $selectedMutations; baselineRun = (-not $NoBaseline -and $selectedMutations.Count -eq 0)
    mutantsMissing = @(); mutantsCompileFailed = @()
    tickEntry = $null; memberSignatures = 0; cscArguments = $null
    coverageLimits = @(
        '原生 Unity/FSM/物理/渲染未运行'
        '四 lane 与 Steam 网络未运行'
        '客户端磁盘封装为内存替身，主机文件封装为私有夹具；不证明生产日志格式'
        '原生服务解析、距离、资产和掉落动作有替身，不能替代合法客户端实机场景'
        '真实入口 TickNpcTransactions -> RetryNpcTrade -> RetryNpcTradePayments 已纳入夹具；维护节流与网络分片预算为夹具字段/替身')
    resultPath = $resultPath
}
$results = [System.Collections.Generic.List[object]]::new()
$script:roundProcessLedger = @()
$ok = $false

$paths = @('src/NpcTradeLedger.cs','src/NpcTradeWire.cs','src/EtgMultiplayerNpcTradeNetwork.cs',
    'src/EtgMultiplayerNpcTradeStorage.cs','src/EtgMultiplayerNpcTradeDelivery.cs','src/EtgMultiplayerNpcTradeAdmission.cs',
    'src/EtgMultiplayerPickupAcquisition.cs','src/EtgMultiplayerPickups.cs','src/EtgMultiplayerPickupState.cs',
    'src/EtgMultiplayerNpcRewardOrigin.cs','src/EtgMultiplayerNpcHostJournal.cs','src/EtgMultiplayerNpcCheckpoint.cs',
    'src/EtgMultiplayerNpcGunPayment.cs',
    'tests/NpcTradeLedgerTests.cs','tests/NpcTradeAdapterTests.cs','tests/PickupFixtureWireMap.cs','tests/test_npc_transactions.ps1')
if ($Suite -eq 'ResultRegressions') { $paths += 'tests/NpcTransactionResultRegressions.cs' }

function Input-Text([string]$name) { ([IO.File]::ReadAllText((Join-Path $fixture "inputs/$name"))).Replace("`r`n","`n") }
function Member([string]$name,[string]$signature,[bool]$type=$false) {
    $text = Input-Text $name; $start = $text.IndexOf($signature,[StringComparison]::Ordinal)
    if ($start -lt 0) { throw "MEMBER_NOT_FOUND: $name $signature" }
    if ($text.IndexOf($signature,$start+1,[StringComparison]::Ordinal) -ge 0) { throw "MEMBER_NOT_UNIQUE: $name $signature" }
    $brace=$text.IndexOf('{',$start); $depth=1
    for($end=$brace+1;$end -lt $text.Length -and $depth -gt 0;$end++) {
        if($text[$end] -eq '{'){$depth++};if($text[$end] -eq '}'){$depth--}
    }
    if($depth -ne 0){throw "UNBALANCED_MEMBER: $name $signature"}
    $prefix=if($type){''}else{'[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]'}
    $prefix+$text.Substring($start,$end-$start)
}
function Region([string]$name,[string]$startText,[string]$endText) {
    $text=Input-Text $name; $start=$text.IndexOf($startText,[StringComparison]::Ordinal);$end=$text.IndexOf($endText,[StringComparison]::Ordinal)
    if($start -lt 0 -or $end -le $start){throw "BAD_REGION: $name"};$text.Substring($start,$end-$start)
}
function Run-Case([string]$name,[string]$coreText,[string]$wireText,[string]$adapterText,[bool]$isAdapter,[bool]$mutant) {
    $dir=Join-Path $fixture $name;$null=New-Item -ItemType Directory -Path $dir
    $corePath=Join-Path $dir 'NpcTradeLedger.cs';$wirePath=Join-Path $dir 'NpcTradeWire.cs';$sourcePath=Join-Path $dir 'adapters.cs'
    $coreText|Set-Content -LiteralPath $corePath -Encoding utf8NoBOM
    $wireText|Set-Content -LiteralPath $wirePath -Encoding utf8NoBOM
    $adapterText|Set-Content -LiteralPath $sourcePath -Encoding utf8NoBOM
    $exe=Join-Path $dir 'test.exe'
    $test=Join-Path $fixture $(if($isAdapter){'inputs/NpcTradeAdapterTests.cs'}else{'inputs/NpcTradeLedgerTests.cs'})
    $sources=@($corePath,$wirePath,$test);if($isAdapter){$sources+=@($sourcePath,(Join-Path $fixture 'inputs/PickupFixtureWireMap.cs'))}
    $cscArgs=@('-nologo','-noconfig','-utf8output','-codepage:65001','-r:System.dll','-r:System.Core.dll','-langversion:5','-target:exe','-optimize+',"-out:$exe")
    if ($isAdapter -and $usesDeferredReceive) { $cscArgs += '-define:NPC_DEFERRED_RECEIVE_FIXTURE' }
    if ($name -eq 'regressions') {
        $sources += Join-Path $fixture 'inputs/NpcTransactionResultRegressions.cs'
        $cscArgs += '-main:NpcTransactionResultRegressionMain'
    }
    $result=[pscustomobject]@{name=$name;mutant=$mutant;passed=$false;compileExit=$null;testExit=$null;
        compilerErrors=$null;compilerWarnings=$null;checks=$null;failures=$null;errors=$null;scenarios=@()}
    $results.Add($result)
    $compilePath = Join-Path $output "$name-compile.log"
    $result.compileExit=Invoke-RoundProcess $csc ($cscArgs+$sources) $dir $compilePath
    $compileLog = [IO.File]::ReadAllText($compilePath)
    $result.compilerErrors = [regex]::Matches($compileLog,'error CS\d+:').Count
    $result.compilerWarnings = [regex]::Matches($compileLog,'warning CS\d+:').Count
    if ($result.compileExit -ne 0) { throw "FIXTURE_COMPILE_FAILED: $name (not behavioral red)" }
    $runPath = Join-Path $output "$name-run.log"
    $result.testExit=Invoke-RoundProcess $exe @((Join-Path $dir 'private-fixture')) $dir $runPath
    $log=[IO.File]::ReadAllText($runPath)
    $summary=[regex]::Match($log,'(?m)^NPC_(?:TRADE_ADAPTER|TRADE_LEDGER|TRANSACTION_RESULT) checks=(\d+) failures=(\d+) errors=(\d+) ')
    if (-not $summary.Success) { throw "SUMMARY_MISSING: $name" }
    $result.checks=[int]$summary.Groups[1].Value
    $result.failures=[int]$summary.Groups[2].Value
    $result.errors=[int]$summary.Groups[3].Value
    if ($name -eq 'regressions') {
        $result.scenarios=@([regex]::Matches($log,'(?m)^(PASS|FAIL|ERROR) case=([^ ]+) checks=(\d+)') | ForEach-Object {
            [pscustomobject]@{name=$_.Groups[2].Value;status=$_.Groups[1].Value;checks=[int]$_.Groups[3].Value}
        })
        if ($result.scenarios.Count -ne 7) { throw 'RESULT_SCENARIOS_INCOMPLETE' }
    }
    if ($result.errors -ne 0 -or $result.testExit -notin @(0,1) -or
        (($result.testExit -eq 0) -ne ($result.failures -eq 0))) { throw "FIXTURE_ERROR: $name" }
    $result.passed = if ($mutant) { $result.testExit -eq 1 -and $result.failures -gt 0 } else {
        $result.testExit -eq 0 -and $result.checks -gt 0
    }
    Write-Output "NPC_TRANSACTION_CASE=$name compile=$($result.compileExit) test=$($result.testExit) checks=$($result.checks) failures=$($result.failures) errors=$($result.errors)"
    if (-not $result.passed) { $state.status='FAIL'; throw "BEHAVIORAL_EXPECTATION_FAILED: $name" }
}
function Change([string]$text,[string]$before,[string]$after) {
    $first=$text.IndexOf($before,[StringComparison]::Ordinal)
    if($first -lt 0 -or $text.IndexOf($before,$first+1,[StringComparison]::Ordinal) -ge 0){throw "MUTATION_NOT_UNIQUE: $before"}
    $text.Replace($before,$after)
}

Write-Output "NPC_TRANSACTIONS_OUTPUT=$output"
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
try {
    if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw "COMPILER_MISSING: $csc" }
    $null = New-Item -ItemType Directory -Path (Join-Path $fixture 'inputs')
    $state.fixtureRootCreated = $true
    Assert-TreeNoReparse $fixture 'FIXTURE_ROOT'
    foreach ($relative in $paths) {
        $source = if ($relative.StartsWith('src/')) { Join-Path $sourceRoot $relative.Substring(4) } else { Join-Path $project $relative }
        $snapshot = Join-Path $fixture ('inputs/' + (Split-Path -Leaf $relative))
        Copy-Item -LiteralPath $source -Destination $snapshot
    }

    # The single real retry entry under test must be unique, and the tick entry must route to it.
    $deliveryText = Input-Text 'EtgMultiplayerNpcTradeDelivery.cs'
    $entryCount = ([regex]::Matches($deliveryText,'private void RetryNpcTrade\(')).Count
    $tickCalls = ([regex]::Matches($deliveryText,'RetryNpcTrade\(trade\);')).Count
    $state.tickEntry = [pscustomobject]@{retryEntryDeclarations=$entryCount;tickCallSites=$tickCalls}
    if ($entryCount -ne 1 -or $tickCalls -ne 1) { throw "RETRY_ENTRY_SHAPE: declarations=$entryCount tickCalls=$tickCalls" }

    $adapter='using System;using System.Collections.Generic;using System.IO;using UnityEngine;using HutongGames.PlayMaker;namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {'
    $adapter+=Region 'EtgMultiplayerNpcTradeNetwork.cs' 'private const byte MsgNpcTradeRequest' 'private bool QueueNpcTradeMessage('
    $adapter+=Region 'EtgMultiplayerNpcTradeStorage.cs' 'private List<NpcTrade> npcTrades' 'private static void ValidateNpcTradeEquipment('
    $adapter+=Member 'EtgMultiplayerNpcTradeDelivery.cs' 'private sealed class NpcTradeReward' $true
    $adapter+=Member 'EtgMultiplayerPickupAcquisition.cs' 'private sealed class PickupAcquisition' $true
    $adapter+=Member 'EtgMultiplayerNpcGunPayment.cs' 'private sealed class NpcGunPayment' $true
    $members=[ordered]@{
        'EtgMultiplayerNpcTradeNetwork.cs'=@('private bool QueueNpcTradeMessage(','private bool QueueNpcTradeRequest(',
            'private void TickNpcTradeNetwork(','private static bool SameNpcRequestPayments(','private NpcTrade ProcessNpcTradeCommand(',
            'private void HandleNpcTradeRequest(','private void HandleNpcTradeReply(')
        'EtgMultiplayerNpcTradeStorage.cs'=@('private static void ValidateNpcTradeEquipment(','private static byte[] EncodeNpcTradeEquipment(','private static RecoveryEquipment DecodeNpcTradeEquipment(',
            'private Guid NpcAuthorityBranch(','private bool NpcTradeStorageReady(','private void AssertNpcTradeInventoryCapture(',
            'private byte[] CaptureLocalNpcTrades(','private void ValidateNpcTradeAssets(','private void RestoreLocalNpcTrades(',
            'private static void MergeNpcTradeLocalEvidence(','private bool EnsureNpcHostTransactions(',
            'private bool PersistLocalNpcTrades(','private bool CommitNpcHostTransactions(','private byte[] CaptureHostNpcTrades(','private void RestoreHostNpcTrades(')
        'EtgMultiplayerNpcTradeAdmission.cs'=@('private void SubmitNpcTradeAction(','private void SetNpcTradeAdmission(','partial void ResumeAuthorizedNpcAction(',
            'partial void AuthorizeNpcActionDebit(','partial void RequireNpcPaymentAuthority(',
            'partial void BindAuthorizedNpcContribution(','partial void EnterNpcPaymentNativeScope(',
            'partial void CompleteNpcPaymentNativeScope(','private void CancelNpcTradeAction(','private void TickNpcTradeActions(')
        'EtgMultiplayerNpcTradeDelivery.cs'=@('private NpcTradeReward CreateNpcTradeReward(','private bool NpcTradeRewardCurrent(',
            'partial void AuthorizeNpcNestedPickup(','partial void ObserveNpcAcquisitionObject(','partial void HandleAuthorizedNpcGrounded(',
            'private PickupObject CreateNpcTradeRecoveryItem(','private static void RestoreNpcMergedResult(',
            'private bool PrepareNpcMergedClaimSource(','private bool FinishNpcTradeClaim(','private bool RetryNpcTradePayments(',
            'private void RetryNpcTrade(','private void TickNpcTransactions(','private void MaterializeNpcTradeReward(',
            'partial void AuthorizedNpcRewardGate(','partial void FilterAuthorizedNpcPickup(','private void ResetNpcTradeRuntime(')
        'EtgMultiplayerNpcHostJournal.cs'=@('private bool NpcHostJournalCurrent(')
        'EtgMultiplayerNpcCheckpoint.cs'=@('private static bool HarmlessUnreservedNpcTrade(')
        'EtgMultiplayerNpcGunPayment.cs'=@('private static bool NpcGunPaymentCurrent(')
        'EtgMultiplayerPickupAcquisition.cs'=@('private bool PickupAcquisitionCurrent(','private static bool PickupAcquisitionOwned(',
            'private bool TryAcquireSharedEquipment(','private static void RecordPickupGun(','public static void PickupGunInserted(')
        'EtgMultiplayerPickupState.cs'=@('private static void ReconstructMergedVolley(')
        'EtgMultiplayerPickups.cs'=@('public static bool EquipmentPickupPrefix(')
    }
    $usesDeferredReceive = (Input-Text 'EtgMultiplayerNpcTradeNetwork.cs').Contains('private void ProcessReceivedNpcTradeRequest(')
    if ($usesDeferredReceive) {
        $members['EtgMultiplayerNpcTradeNetwork.cs'] += @('private void ProcessReceivedNpcTradeRequest(', 'private void ProcessReceivedNpcTradeReply(')
    }
    foreach($file in $members.Keys){foreach($signature in $members[$file]){$adapter+=Member $file $signature}}
    if ((Input-Text 'EtgMultiplayerNpcRewardOrigin.cs').Contains('private sealed class NpcRewardOrigin')) {
        $adapter+=Member 'EtgMultiplayerNpcRewardOrigin.cs' 'private sealed class NpcRewardOrigin' $true
        $adapter+=Member 'EtgMultiplayerNpcRewardOrigin.cs' 'private bool NpcRewardOriginCurrent('
    }
    if ((Input-Text 'EtgMultiplayerNpcTradeStorage.cs').Contains('private sealed class PreparedNpcTradeRestore')) {
        $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private sealed class PreparedNpcTradeRestore' $true
        $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private PreparedNpcTradeRestore PrepareLocalNpcTrades('
        $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private void InstallLocalNpcTrades('
    }
    $adapter+='}}'
    $adapter | Set-Content -LiteralPath (Join-Path $fixture 'production-adapters.cs') -Encoding utf8NoBOM
    $state.memberSignatures = ($members.Values | ForEach-Object { $_ }).Count
    $core=Input-Text 'NpcTradeLedger.cs';$wire=Input-Text 'NpcTradeWire.cs'

        $mutations=@(
            @('receipt-cannot-lock-service','core','if (trade.result != null) return !trade.reusable;',
                'if (trade.result != null) return !trade.reusable || trade.claim != NpcTradeClaim.Acknowledged;'),
            @('one-shot-service-consumed','core','if (trade.result != null) return !trade.reusable;',
                'if (trade.result != null) return false;'),
            @('byte-capacity','core','encodedBytes <= MaxBytes - 16','true'),
            @('authorization-required','core','payment.authorized || ((payment.stage','true || ((payment.stage'),
            @('normal-two-guns','core','paid == 2','paid >= 1'),
            @('global-payment-id','core','payment.id != Guid.Empty && payments.Add(payment.id)','payment.id != Guid.Empty'),
            @('payment-resolution-removed','core','if (current == NpcTradePaymentStage.Uncertain && next == NpcTradePaymentStage.Paid) return true;','if (false) return true;'),
            @('payment-advance-widened','core','if (current == NpcTradePaymentStage.Uncertain && next == NpcTradePaymentStage.Paid) return true;','if (current != NpcTradePaymentStage.Reserved) return true;'),
            @('recipient-binding','core','trade.participant == participant && trade.epoch == epoch','true && trade.epoch == epoch'),
            @('validate-before-result','core','Validate(new List<NpcTrade> { candidate });','// validation omitted by mutant'),
            @('applied-monotonicity','core','next.claim >= old.claim && next.localClaim >= old.localClaim','next.claim >= old.claim'),
            @('proposal-immutable','core','if (old.proposedResult != null) Require','if (false && old.proposedResult != null) Require'),
            @('local-terminal','core',"if (before == NpcTradeLocalPayment.Paid || before == NpcTradeLocalPayment.Cancelled`n                || before == NpcTradeLocalPayment.Uncertain) return false;",'if (false) return false;'),
            @('binding-isolation','wire','value.binding == binding && value.transfer == transfer','true && value.transfer == transfer'),
            @('participant-isolation','wire','value.sender == sender && value.binding == binding','true && value.binding == binding'),
            @('whole-payload-hash','wire','if (!NpcTradeCodec.Same(actual, current.hash)) return null;','if (false) return null;'),
            @('assembly-capacity','wire','MaxAssemblies = 8','MaxAssemblies = 9'),
            @('buffer-capacity','wire','MaxBufferedBytes = 2 * NpcTradeCodec.MaxBytes','MaxBufferedBytes = 3 * NpcTradeCodec.MaxBytes'),
            @('datagram-budget','wire','Chunk = 1100','Chunk = 1101'),
            @('request-cannot-deny','wire','&& (type != Request || command < NpcTradeCommand.Rejected)','&& true')
        )
        $adapterMutations=@(
            @('wait-before-enter','ticket.local != NpcTradeLocalPayment.Prepared','false'),
            @('host-write-before-publish','if (!PersistNpcContributionState()) return false;','if (false) return false;'),
            @('atomic-applied-marker','trade.localClaim = NpcTradeLocalClaim.Applied; npcTradeGeneration++;','trade.localClaim = NpcTradeLocalClaim.Prepared; npcTradeGeneration++;'),
            @('unknown-inventory-capture','npcTradeNativePayments.Count == 0 && !npcTradeGrantActive && npcTradeClaimInFlight == null','true'),
            @('native-acquisition-once','if (!attempt.attempted)','if (true)'),
            @('post-write-generation',"if (!PersistNpcContributionState()) return false;`n                if (!NpcHostJournalCurrent(player, host, branch, epoch, floor) || generation != npcTradeGeneration",
                "if (!PersistNpcContributionState()) return false;`n                if (!NpcHostJournalCurrent(player, host, branch, epoch, floor) || false"),
            @('prepared-before-native','if (!PersistLocalNpcTrades() || !NpcTradeRewardCurrent(runtime, trade)) return false;','if (!NpcTradeRewardCurrent(runtime, trade)) return false;'),
            @('early-native-instance-tag','attempt.plugin.ObserveNpcAcquisitionObject(attempt, result);','// early mapping omitted by mutant'),
            @('merged-once','if (gun.DuctTapeMergedGunIDs == null || gun.DuctTapeMergedGunIDs.Count == 0)','if (true)'),
            @('receipt-retry-fairness','if (queued >= 4) break;','if (unresolved) break;'),
            @('payer-retry-query-only','? NpcTradeCommand.Payment : NpcTradeCommand.Query','? NpcTradeCommand.Query : NpcTradeCommand.Query'),
            @('stale-receipt-raises','if (known == null || !NpcTradeCodec.CanAdvancePayment(known.stage, stage)) return null;','if (known == null) return null;'),
            @('retry-entry-skips-payments','if (!RetryNpcTradePayments(trade)) return;','if (false) return;'),
            @('transient-pose-refusal','if (command == NpcTradeCommand.Deferred) return;','if (command == NpcTradeCommand.Deferred) command = NpcTradeCommand.Rejected;'),
            @('host-authority-fallback','return IsClient ? incomeBranchAuthority : CurrentBranchId();','return IsClient ? (incomeBranchAuthority == Guid.Empty ? CurrentBranchId() : incomeBranchAuthority) : CurrentBranchId();'),
            @('nested-private-claim',"admitted = npcTradeGrantActive && ReferenceEquals(npcTradeClaimInFlight, runtime)`n                    && pickupAcquisition != null && ReferenceEquals(pickupAcquisition.state, runtime.state)`n                    && ReferenceEquals(pickupAcquisition.player, player)`n                    && ReferenceEquals(pickupAcquisition.source, pickup);",'admitted = true;')
        )
    $mutationNames = @($mutations + $adapterMutations | ForEach-Object { $_[0] })
    foreach ($name in $selectedMutations) {
        if ($mutationNames -cnotcontains $name) { throw "UNKNOWN_MUTATION: $name" }
    }
    if ($state.mutationRun) {
        $state.mutantsRequested = if ($selectedMutations.Count) { $selectedMutations.Count } else { $mutationNames.Count }
    }
    if ($Suite -eq 'Transactions' -and $selectedMutations.Count -eq 0) { Run-Case 'ledger-wire' $core $wire '' $false $false }
    if ($state.baselineRun) { Run-Case 'native-boundary-adapters' $core $wire $adapter $true $false }
    if ($Suite -eq 'ResultRegressions') { Run-Case 'regressions' $core $wire $adapter $true $false }
    if ($state.mutationRun) {
        foreach($mutation in $mutations) {
            if ($selectedMutations.Count -and $selectedMutations -cnotcontains $mutation[0]) { continue }
            $c=$core;$w=$wire
            if($mutation[1] -eq 'core'){$c=Change $core $mutation[2] $mutation[3]}else{$w=Change $wire $mutation[2] $mutation[3]}
            Run-Case ('mutant-'+$mutation[0]) $c $w '' $false $true
        }
        foreach($mutation in $adapterMutations) {
            if ($selectedMutations.Count -and $selectedMutations -cnotcontains $mutation[0]) { continue }
            Run-Case ('mutant-'+$mutation[0]) $core $wire (Change $adapter $mutation[1] $mutation[2]) $true $true
        }
    }
    $ok = $true
    $state.status = 'PASS'
} catch {
    if ($state.status -ne 'FAIL') { $state.status = 'ERROR' }
    $state.error = $_.Exception.Message
    Write-Output "NPC_TRANSACTIONS_ERROR=$($state.error)"
} finally {
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($output)) -ine $tempRoot -or
            [IO.Path]::GetFullPath($fixture) -ine (Join-Path $output 'scratch')) { throw 'CLEANUP_OUTSIDE_OUTPUT' }
        Assert-NoReparseAncestors $fixture 'FIXTURE_ROOT'
        Assert-TreeNoReparse $fixture 'FIXTURE_ROOT'
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        foreach ($process in $processes) { if (-not $process.HasExited) { throw 'OWNED_PROCESS_RUNNING' } }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output+'\',[StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($output,[StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        if (Test-Path -LiteralPath $fixture) {
            foreach ($item in @((Get-Item -LiteralPath $fixture)) + @(Get-ChildItem -LiteralPath $fixture -Recurse -Force)) {
                $null = Assert-Under $item.FullName $output 'SCRATCH'
                if ((Get-Acl -LiteralPath $item.FullName).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
            Remove-Item -LiteralPath $fixture -Recurse -Force
        }
        $state.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $state.cleanup = 'BLOCKED'; $state.cleanupDetail = $_.Exception.Message
    }
    $state.roundProcesses = @($script:roundProcessLedger)
    $state.testPassed = [bool]$ok
    $state.cleanupOk = ($state.cleanup -eq 'SCRATCH_REMOVED_LOGS_RETAINED')
    $state.runnerExit = if ($ok -and $state.cleanupOk) { 0 } else { 1 }
    $state.cases = @($results.ToArray())
    $state.mutantsKilled = @($results.ToArray() | Where-Object { $_.mutant -and $_.passed }).Count
    $state.mutantsCompileFailed = @($results.ToArray() | Where-Object { $_.mutant -and $null -ne $_.compileExit -and $_.compileExit -ne 0 } | ForEach-Object { $_.name })
    $state.mutantsMissing = $state.mutantsRequested - $state.mutantsKilled
    $state | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
    Write-Output "NPC_TRANSACTIONS_RESULT=$resultPath status=$($state.status) cleanup=$($state.cleanup) exit=$($state.runnerExit)"
}
exit $state.runnerExit

