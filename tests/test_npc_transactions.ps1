param([switch]$NoMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; no Windows PowerShell fallback.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build/npc-transactions-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$paths = @('src/NpcTradeLedger.cs','src/NpcTradeWire.cs','src/EtgMultiplayerNpcTradeNetwork.cs',
    'src/EtgMultiplayerNpcTradeStorage.cs','src/EtgMultiplayerNpcTradeDelivery.cs','src/EtgMultiplayerNpcTradeAdmission.cs',
    'src/EtgMultiplayerPickupAcquisition.cs','src/EtgMultiplayerPickups.cs','src/EtgMultiplayerPickupState.cs',
    'tests/NpcTradeLedgerTests.cs','tests/NpcTradeAdapterTests.cs','tests/test_npc_transactions.ps1')
$manifest = @($paths | ForEach-Object {
    $source = Join-Path $project $_; $snapshot = Join-Path $out ('inputs/' + (Split-Path -Leaf $_))
    Copy-Item -LiteralPath $source -Destination $snapshot
    [pscustomobject]@{path=$source;snapshot=$snapshot;sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
})
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8NoBOM
function Input-Text([string]$name) { Get-Content -LiteralPath (Join-Path $out "inputs/$name") -Raw }
function Member([string]$name,[string]$signature,[bool]$type=$false) {
    $text = Input-Text $name; $start = $text.IndexOf($signature,[StringComparison]::Ordinal)
    if ($start -lt 0 -or $text.IndexOf($signature,$start+1,[StringComparison]::Ordinal) -ge 0) { throw "MEMBER_NOT_UNIQUE: $name $signature" }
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
$adapter='using System;using System.Collections.Generic;using System.IO;using UnityEngine;using HutongGames.PlayMaker;namespace EtgMultiplayer {public partial class EtgMultiplayerPlugin {'
$adapter+=Region 'EtgMultiplayerNpcTradeNetwork.cs' 'private const byte MsgNpcTradeRequest' 'private bool QueueNpcTradeMessage('
$adapter+=Region 'EtgMultiplayerNpcTradeStorage.cs' 'private List<NpcTrade> npcTrades' 'private static void ValidateNpcTradeEquipment('
$adapter+=Member 'EtgMultiplayerNpcTradeDelivery.cs' 'private sealed class NpcTradeReward' $true
$adapter+=Member 'EtgMultiplayerPickupAcquisition.cs' 'private sealed class PickupAcquisition' $true
$members=[ordered]@{
    'EtgMultiplayerNpcTradeNetwork.cs'=@('private bool QueueNpcTradeMessage(','private bool QueueNpcTradeRequest(',
        'private void TickNpcTradeNetwork(','private static bool SameNpcRequestPayments(','private NpcTrade ProcessNpcTradeCommand(',
        'private void HandleNpcTradeRequest(','private void HandleNpcTradeReply(')
    'EtgMultiplayerNpcTradeStorage.cs'=@('private static void ValidateNpcTradeEquipment(','private static byte[] EncodeNpcTradeEquipment(','private static RecoveryEquipment DecodeNpcTradeEquipment(',
        'private Guid NpcAuthorityBranch(','private bool NpcTradeStorageReady(','private void AssertNpcTradeInventoryCapture(',
        'private byte[] CaptureLocalNpcTrades(','private void ValidateNpcTradeAssets(','private void RestoreLocalNpcTrades(',
        'private static void MergeNpcTradeLocalEvidence(','private bool EnsureNpcHostTransactions(',
        'private bool PersistLocalNpcTrades(','private bool CommitNpcHostTransactions(')
    'EtgMultiplayerNpcTradeAdmission.cs'=@('private void SubmitNpcTradeAction(','private void SetNpcTradeAdmission(','partial void ResumeAuthorizedNpcAction(',
        'partial void AuthorizeNpcActionDebit(','partial void RequireNpcPaymentAuthority(',
        'partial void BindAuthorizedNpcContribution(','partial void EnterNpcPaymentNativeScope(',
        'partial void CompleteNpcPaymentNativeScope(','private void CancelNpcTradeAction(','private void TickNpcTradeActions(')
    'EtgMultiplayerNpcTradeDelivery.cs'=@('private NpcTradeReward CreateNpcTradeReward(','private bool NpcTradeRewardCurrent(',
        'partial void AuthorizeNpcNestedPickup(','partial void ObserveNpcAcquisitionObject(','partial void HandleAuthorizedNpcGrounded(',
        'private PickupObject CreateNpcTradeRecoveryItem(','private static void RestoreNpcMergedResult(',
        'private bool PrepareNpcMergedClaimSource(','private bool FinishNpcTradeClaim(','private bool RetryNpcTradePayments(')
    'EtgMultiplayerPickupAcquisition.cs'=@('private bool PickupAcquisitionCurrent(','private static bool PickupAcquisitionOwned(',
        'private bool TryAcquireSharedEquipment(','private static void RecordPickupGun(','public static void PickupGunInserted(')
    'EtgMultiplayerPickupState.cs'=@('private static void ReconstructMergedVolley(')
    'EtgMultiplayerPickups.cs'=@('public static bool EquipmentPickupPrefix(')
}
foreach($file in $members.Keys){foreach($signature in $members[$file]){$adapter+=Member $file $signature}}
if ((Input-Text 'EtgMultiplayerNpcTradeStorage.cs').Contains('private sealed class PreparedNpcTradeRestore')) {
    $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private sealed class PreparedNpcTradeRestore' $true
    $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private PreparedNpcTradeRestore PrepareLocalNpcTrades('
    $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private void InstallLocalNpcTrades('
}
$adapter+='}}'
$adapter | Set-Content -LiteralPath (Join-Path $out 'production-adapters.cs') -Encoding utf8NoBOM
$core=Input-Text 'NpcTradeLedger.cs';$wire=Input-Text 'NpcTradeWire.cs'
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if(-not(Test-Path -LiteralPath $csc)){throw 'C# 5 compiler is required.'}
$results=[System.Collections.Generic.List[object]]::new()
function Run-Case([string]$name,[string]$coreText,[string]$wireText,[string]$adapterText,[bool]$isAdapter,[bool]$mutant) {
    $dir=Join-Path $out $name;$null=New-Item -ItemType Directory -Path $dir
    $corePath=Join-Path $dir 'NpcTradeLedger.cs';$wirePath=Join-Path $dir 'NpcTradeWire.cs';$sourcePath=Join-Path $dir 'adapters.cs'
    $coreText|Set-Content -LiteralPath $corePath -Encoding utf8NoBOM
    $wireText|Set-Content -LiteralPath $wirePath -Encoding utf8NoBOM
    $adapterText|Set-Content -LiteralPath $sourcePath -Encoding utf8NoBOM
    $exe=Join-Path $dir 'test.exe'
    $test=Join-Path $out $(if($isAdapter){'inputs/NpcTradeAdapterTests.cs'}else{'inputs/NpcTradeLedgerTests.cs'})
    $sources=@($corePath,$wirePath,$test);if($isAdapter){$sources+=$sourcePath}
    & $csc -nologo -langversion:5 -target:exe -optimize+ "-out:$exe" @sources *> (Join-Path $dir 'compile.log')
    if($LASTEXITCODE -ne 0){throw "FIXTURE_COMPILE_FAILED (not a killed mutant): $dir/compile.log"}
    & $exe (Join-Path $dir 'private-fixture') *> (Join-Path $dir 'run.log');$exit=$LASTEXITCODE
    $log=Get-Content -LiteralPath (Join-Path $dir 'run.log') -Raw
    $count=if($log -match 'PASS checks=(\d+)'){[int]$Matches[1]}else{0}
    $valid=if($mutant){$exit -ne 0}else{$exit -eq 0 -and $count -gt 0}
    $result=[pscustomobject]@{name=$name;mutant=$mutant;passed=$valid;exit=$exit;checks=$count;directory=$dir}
    $results.Add($result);Write-Output ("{0} {1} exit={2} checks={3}" -f $(if($valid){'PASS'}else{'FAIL'}),$name,$exit,$count)
    if(-not$valid){throw "TRANSACTION_CASE_FAILED: $name; $dir/run.log"}
}
function Change([string]$text,[string]$before,[string]$after) {
    $first=$text.IndexOf($before,[StringComparison]::Ordinal)
    if($first -lt 0 -or $text.IndexOf($before,$first+1,[StringComparison]::Ordinal) -ge 0){throw "MUTATION_NOT_UNIQUE: $before"}
    $text.Replace($before,$after)
}
$ok=$false
try {
    Run-Case 'ledger-wire' $core $wire '' $false $false
    Run-Case 'native-boundary-adapters' $core $wire $adapter $true $false
    if(-not$NoMutations) {
        $mutations=@(
            @('receipt-cannot-lock-service','core','if (trade.result != null) return !trade.reusable;',
                'if (trade.result != null) return !trade.reusable || trade.claim != NpcTradeClaim.Acknowledged;'),
            @('one-shot-service-consumed','core','if (trade.result != null) return !trade.reusable;',
                'if (trade.result != null) return false;'),
            @('byte-capacity','core','encodedBytes <= MaxBytes - 16','true'),
            @('authorization-required','core','payment.authorized || ((payment.stage','true || ((payment.stage'),
            @('normal-two-guns','core','paid == 2','paid >= 1'),
            @('global-payment-id','core','payment.id != Guid.Empty && payments.Add(payment.id)','payment.id != Guid.Empty'),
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
        foreach($mutation in $mutations) {
            $c=$core;$w=$wire
            if($mutation[1] -eq 'core'){$c=Change $core $mutation[2] $mutation[3]}else{$w=Change $wire $mutation[2] $mutation[3]}
            Run-Case ('mutant-'+$mutation[0]) $c $w '' $false $true
        }
        $adapterMutations=@(
            @('wait-before-enter','ticket.local != NpcTradeLocalPayment.Prepared','false'),
            @('host-write-before-publish','if (!PersistNpcContributionState()) return false;','if (false) return false;'),
            @('atomic-applied-marker','trade.localClaim = NpcTradeLocalClaim.Applied; npcTradeGeneration++;','trade.localClaim = NpcTradeLocalClaim.Prepared; npcTradeGeneration++;'),
            @('unknown-inventory-capture','npcTradeNativePayments.Count == 0 && !npcTradeGrantActive && npcTradeClaimInFlight == null','true'),
            @('native-acquisition-once','if (!attempt.attempted)','if (true)'),
            @('post-write-generation',"if (!PersistNpcContributionState()) return false;`n                if (!NpcTradeStorageReady() || sessionEpoch != epoch || CurrentBranchId() != branch`n                    || hostFloorCounter != floor || generation != npcTradeGeneration", "if (!PersistNpcContributionState()) return false;`n                if (!NpcTradeStorageReady() || sessionEpoch != epoch || CurrentBranchId() != branch`n                    || hostFloorCounter != floor || false"),
            @('prepared-before-native','if (!PersistLocalNpcTrades() || !NpcTradeRewardCurrent(runtime, trade)) return false;','if (!NpcTradeRewardCurrent(runtime, trade)) return false;'),
            @('early-native-instance-tag','attempt.plugin.ObserveNpcAcquisitionObject(attempt, result);','// early mapping omitted by mutant'),
            @('merged-once','if (gun.DuctTapeMergedGunIDs == null || gun.DuctTapeMergedGunIDs.Count == 0)','if (true)'),
            @('receipt-retry-fairness','if (queued >= 4) break;','if (unresolved) break;'),
            @('transient-pose-refusal','if (command == NpcTradeCommand.Deferred) return;','if (command == NpcTradeCommand.Deferred) command = NpcTradeCommand.Rejected;'),
            @('host-authority-fallback','return IsClient ? incomeBranchAuthority : CurrentBranchId();','return IsClient ? (incomeBranchAuthority == Guid.Empty ? CurrentBranchId() : incomeBranchAuthority) : CurrentBranchId();'),
            @('nested-private-claim',"admitted = npcTradeGrantActive && ReferenceEquals(npcTradeClaimInFlight, runtime)`n                    && pickupAcquisition != null && ReferenceEquals(pickupAcquisition.state, runtime.state)`n                    && ReferenceEquals(pickupAcquisition.player, player)`n                    && ReferenceEquals(pickupAcquisition.source, pickup);",'admitted = true;')
        )
        foreach($mutation in $adapterMutations) {
            Run-Case ('mutant-'+$mutation[0]) $core $wire (Change $adapter $mutation[1] $mutation[2]) $true $true
        }
    }
    $ok=$true
} catch {
    $_|Out-String|Set-Content -LiteralPath (Join-Path $out 'failure.txt') -Encoding utf8NoBOM
    throw
} finally {
    [pscustomobject]@{status=$(if($ok){'PASS'}else{'FAIL'});nativeUnityExecution=$false;realTransport=$false;
        storageCodecFixture=$true;nativePredicatesFixture=$true;sourceMethodsExecuted=($members.Values|ForEach-Object{$_}).Count;
        mutationRun=(-not$NoMutations);cases=@($results.ToArray());
        coverageLimits=@('原生 Unity/FSM/物理/渲染未运行','四 lane 与 Steam 网络未运行','客户端磁盘封装为内存替身，主机文件封装为私有夹具；生产日志格式由集中旧回归另验','原生服务解析、距离、资产和掉落动作有替身，不能替代合法客户端实机场景');
        inputs=$manifest}|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TRANSACTIONS_RESULT=$out/result.json"
}
