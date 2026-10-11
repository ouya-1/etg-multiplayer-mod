param(
    [string]$SourceDirectory = '',
    [string]$Label = 'current',
    [switch]$NoBaseline
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; no profile or Windows PowerShell fallback.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[a-zA-Z0-9-]+$') { throw 'Label must be a simple evidence label.' }
$out = Join-Path $project ('build/npc-transaction-result-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$names = @('NpcTradeLedger.cs','NpcTradeWire.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerNpcTradeNetwork.cs',
    'EtgMultiplayerNpcTradeStorage.cs','EtgMultiplayerNpcTradeDelivery.cs','EtgMultiplayerNpcTradeAdmission.cs',
    'EtgMultiplayerPickupAcquisition.cs','EtgMultiplayerPickups.cs','EtgMultiplayerPickupState.cs')
$manifest = [System.Collections.Generic.List[object]]::new()
foreach ($name in $names) {
    $source = Join-Path $SourceDirectory $name
    # The before-src snapshot is deliberately NPC-only; unchanged integration members are read from current src.
    if (-not (Test-Path -LiteralPath $source)) {
        if ($name -match '^NpcTrade|^EtgMultiplayerNpc') { throw "MISSING_NPC_SNAPSHOT: $source" }
        $source = Join-Path $project ('src/' + $name)
    }
    $copy = Join-Path $out ('inputs/' + $name)
    Copy-Item -LiteralPath $source -Destination $copy
    $manifest.Add([pscustomobject]@{path=$source;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash})
}
foreach ($name in @('NpcTradeAdapterTests.cs','NpcTransactionResultRegressions.cs','test_npc_transaction_result_regressions.ps1')) {
    $source = Join-Path $PSScriptRoot $name; $copy = Join-Path $out ('inputs/' + $name)
    Copy-Item -LiteralPath $source -Destination $copy
    $manifest.Add([pscustomobject]@{path=$source;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash})
}
function Text([string]$name) { Get-Content -LiteralPath (Join-Path $out "inputs/$name") -Raw }
function Member([string]$name,[string]$signature,[bool]$type=$false) {
    $text = Text $name; $start = $text.IndexOf($signature,[StringComparison]::Ordinal)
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
    $text=Text $name; $start=$text.IndexOf($startText,[StringComparison]::Ordinal);$end=$text.IndexOf($endText,[StringComparison]::Ordinal)
    if($start -lt 0 -or $end -le $start){throw "BAD_REGION: $name"};$text.Substring($start,$end-$start)
}
function Replace-Once([string]$text,[string]$before,[string]$after) {
    $first=$text.IndexOf($before,[StringComparison]::Ordinal)
    if($first -lt 0 -or $text.IndexOf($before,$first+1,[StringComparison]::Ordinal) -ge 0){throw "FIXTURE_ADAPTATION_NOT_UNIQUE: $before"}
    $text.Replace($before,$after)
}
$revisions = [regex]::Matches((Text 'EtgMultiplayerProtocol.cs'), 'public\s+const\s+byte\s+Revision\s*=\s*(\d+)\s*;')
if ($revisions.Count -ne 1) { throw 'SOURCE_PROTOCOL_REVISION_NOT_UNIQUE' }
$sourceProtocol = [int]$revisions[0].Groups[1].Value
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
        'partial void AuthorizedNpcRewardGate(','partial void FilterAuthorizedNpcPickup(',
        'partial void AuthorizeNpcNestedPickup(','partial void ObserveNpcAcquisitionObject(','partial void HandleAuthorizedNpcGrounded(',
        'private PickupObject CreateNpcTradeRecoveryItem(','private static void RestoreNpcMergedResult(',
        'private bool PrepareNpcMergedClaimSource(','private bool FinishNpcTradeClaim(','private bool RetryNpcTradePayments(',
        'private void MaterializeNpcTradeReward(','private void RetryNpcTrade(','private void TickNpcTransactions(',
        'private void ResetNpcTradeRuntime(')
    'EtgMultiplayerPickupAcquisition.cs'=@('private bool PickupAcquisitionCurrent(','private static bool PickupAcquisitionOwned(',
        'private bool TryAcquireSharedEquipment(','private static void RecordPickupGun(','public static void PickupGunInserted(')
    'EtgMultiplayerPickupState.cs'=@('private static void ReconstructMergedVolley(')
    'EtgMultiplayerPickups.cs'=@('public static bool EquipmentPickupPrefix(')
}
foreach($file in $members.Keys){foreach($signature in $members[$file]){$adapter+=Member $file $signature}}
if ((Text 'EtgMultiplayerNpcTradeStorage.cs').Contains('private sealed class PreparedNpcTradeRestore')) {
    $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private sealed class PreparedNpcTradeRestore' $true
    $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private PreparedNpcTradeRestore PrepareLocalNpcTrades('
    $adapter+=Member 'EtgMultiplayerNpcTradeStorage.cs' 'private void InstallLocalNpcTrades('
}
$adapter+='}}'
$adapter | Set-Content -LiteralPath (Join-Path $out 'production-adapters.cs') -Encoding utf8NoBOM
# Only fixture declarations are adapted; every extracted product body is byte-identical to its input member.
$fixture=Text 'NpcTradeAdapterTests.cs'
$fixture=Replace-Once $fixture 'private sealed class NpcRewardOrigin { }' 'private sealed partial class NpcRewardOrigin { }'
$fixture=Replace-Once $fixture 'private sealed class NpcRewardDelivery { }' 'private sealed partial class NpcRewardDelivery { }'
$fixture=Replace-Once $fixture 'public class Gun : PickupObject' 'public partial class Gun : PickupObject'
$fixture=Replace-Once $fixture 'public class DebrisObject { }' 'public class DebrisObject { public EphemeralObject.EphemeralPriority Priority; }'
$fixture | Set-Content -LiteralPath (Join-Path $out 'fixture-environment.cs') -Encoding utf8NoBOM
$compiler=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if(-not(Test-Path -LiteralPath $compiler)){throw 'C# 5 compiler is required.'}
$manifest.Add([pscustomobject]@{path=$compiler;snapshot=$null;sha256=(Get-FileHash -LiteralPath $compiler).Hash})
$manifest.ToArray() | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8NoBOM
$results=[System.Collections.Generic.List[object]]::new();$ok=$false
try {
    foreach($case in @('baseline','regressions')) {
        if($case -eq 'baseline' -and $NoBaseline){continue}
        $main=if($case -eq 'baseline'){'EtgMultiplayer.EtgMultiplayerPlugin'}else{'NpcTransactionResultRegressionMain'}
        $exe=Join-Path $out ($case+'.exe')
        $argv=@('-nologo','-utf8output','-langversion:5','-target:exe','-optimize+',"-main:$main","-out:$exe",
            (Join-Path $out 'inputs/NpcTradeLedger.cs'),(Join-Path $out 'inputs/NpcTradeWire.cs'),
            (Join-Path $out 'fixture-environment.cs'),(Join-Path $out 'production-adapters.cs'),
            (Join-Path $out 'inputs/NpcTransactionResultRegressions.cs'))
        [pscustomobject]@{executable=$compiler;arguments=$argv} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out ($case+'-compile-command.json')) -Encoding utf8NoBOM
        & $compiler @argv *> (Join-Path $out ($case+'-compile.log'));$compileExit=$LASTEXITCODE
        if($compileExit -ne 0){throw "FIXTURE_COMPILE_FAILED (not a behavioral failure): $out/$case-compile.log"}
        $runArgs=@((Join-Path $out ($case+'-private-fixture')))
        & $exe @runArgs *> (Join-Path $out ($case+'-run.log'));$code=$LASTEXITCODE
        $results.Add([pscustomobject]@{name=$case;compileExit=$compileExit;runExit=$code;executable=$exe;arguments=$runArgs;
            executableSha256=(Get-FileHash -LiteralPath $exe).Hash;runLogSha256=(Get-FileHash -LiteralPath (Join-Path $out ($case+'-run.log'))).Hash})
        Write-Output ("NPC_TRANSACTION_RESULT {0} exit={1}" -f $case,$code)
    }
    $ok=@($results.ToArray() | Where-Object runExit -ne 0).Count -eq 0
} finally {
    [pscustomobject]@{status=$(if($ok){'PASS'}else{'FAIL'});protocol=$sourceProtocol;npcWireVersion=1;
        protocolMeaning='frozen source revision; shared envelope/transport are fixtures';nativeUnityExecution=$false;realTransport=$false;
        sourceMethodsExecuted=($members.Values|ForEach-Object{$_}).Count;sourceMembers=$members;cases=$results.ToArray();
        fixtureBoundaries=@('native service/pose predicates are fixtures in this runner','loot selection and native acquisition insertions are fixtures',
            'client journal wrapper uses an in-memory coherent snapshot','host journal wrapper uses private timestamp-path files',
            'actual product wire handlers, ledger, admission, maintenance, acquisition and recovery members execute unchanged');
        inputs=$manifest.ToArray()} | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
    Write-Output "NPC_TRANSACTION_RESULT_PATH=$out/result.json"
}
if(-not $ok){exit 1}
