#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$src = Join-Path (Resolve-Path -LiteralPath $SourceRoot).Path src
$out = Join-Path $env:TEMP ('etgm-pr08-' + [guid]::NewGuid().ToString('N'))
"output=$out"
$null = New-Item -ItemType Directory -Path $out
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.dll)
Add-Type -Path (Join-Path $PSHOME Microsoft.CodeAnalysis.CSharp.dll)
function Get-Members($file, $names, $type = 'EtgMultiplayerPlugin') {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $src $file))).GetRoot()
    $class = $root.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $type}
    $wanted = $names -split ' '
    foreach ($node in $class.Members) {
        if ($node.Identifier.ValueText -cin $wanted -or @($node.Declaration.Variables | Where-Object {$_.Identifier.ValueText -cin $wanted}).Count) { $node.ToString() }
    }
}
$parts = [ordered]@{
    'EtgMultiplayerIdentity.cs' = 'pickupWireMap'
    'EtgMultiplayerWeapons.cs' = 'ToWireGunId FromWireGunId NoRemoteGun'
    'EtgMultiplayerNpcTradeNetwork.cs' = 'MsgNpcTradeRequest MsgNpcTradeReply npcTradeInbox NpcTradeNativeNotReadyException NpcTradeOutbound npcTradeOutgoing npcTradeNextSend npcTradeEquipmentProjection NpcTradeEquipmentProjection MapNpcTradeEquipment QueueNpcTradeMessage QueueNpcTradeRequest TickNpcTradeNetwork SameNpcRequestPayments ProcessNpcTradeCommand HandleNpcTradeRequest HandleNpcTradeReply'
    'EtgMultiplayerPickupState.cs' = 'PickupState MaxPickupStateBytes PickupStateMinimum PickupStateEncodedSize EncodePickupState EncodePickupStateCore DecodePickupState DecodePickupStateCore'
    'EtgMultiplayerNpcJailKey.cs' = 'NpcJailKeyId'
    'EtgMultiplayerRecoveryState.cs' = 'RecoveryEquipment RequireRecovery ReadRecoveryEquipment WriteRecoveryEquipment'
    'EtgMultiplayerNpcTradeStorage.cs' = 'npcTrades npcTradeGeneration npcTradeHostInventoryMismatch ValidateNpcTradeEquipment EncodeNpcTradeEquipment DecodeNpcTradeEquipment MergeNpcTradeLocalEvidence NpcAuthorityBranch'
    'EtgMultiplayerNpcCheckpoint.cs' = 'HarmlessUnreservedNpcTrade'
    'EtgMultiplayerNpcPersonalRewards.cs' = 'NpcPersonalVariant NpcPersonalVariantKind NpcPersonalVariantHeader RequestNpcPersonalVariant ValidNpcPersonalVariantPacket HandleNpcPersonalVariantRequest ReadNpcPersonalVariant NpcPersonalChestTemplate'
    'EtgMultiplayerEnvironment.cs' = 'MsgEnvironmentState EnvironmentPacketSize EnvironmentDamaged EnvironmentAckUnknown EnvironmentAckBusy PendingHostRequestCapacity PendingHostRequestPerConnection PendingEnvironmentSendsCapacity HostEnvironmentQueue HostEnvironmentQueueFor pendingHostEnvironmentCount pendingHostEnvironmentRequests environmentRequestCounter'
    'EtgMultiplayerCurrency.cs' = 'MsgCoinAnnounce MsgCoinSpawn MsgCoinAdopt MsgCoinGrant MsgCoinBaseline CoinGrantPacketSize CoinAnnouncePacketSize CoinSpawnPacketSize CoinAdoptPacketSize CoinAnnounceKeyHistory CoinBaselineTerminalSize CoinBaselineCoinSize CoinPhaseGrounded AckInMemory AckDurable AckRecoverRequired AckNeedBaseline CoinAnnounceRetrySeconds WorldCoin AnnouncedCoin AnnounceReceipt AnnounceKey CoinFlight incomeLedger coinTerminals incomeWallets worldCoins coinIdByObject announcedCoins announcedByKey announcedKeyOrder localCollectedMetaCoins coinFlights nextCoinId nextCoinAnnounceToken localCoinSourceEventId incomeBaselineId incomeBranchAuthority incomeBaselineInstalled incomeWalletRestored liveCoinsInstalled coinAnnounceDuplicates coinAnnounceConflicts coinAnnounceCapacityRejects coinAnnounceValueMismatches coinAnnounceAssetMisses coinSourceMisses coinTerminalStaleRejects coinTerminalCapacityHolds metaCoinsRegistered coinSpawnsObserved coinObserveEntryLog liveBaselineInstalls liveBaselineCoins incomePendingNotReady incomeAppliedDelta incomeRecoverRequired incomeBaselineRelabels incomeBaselineInstalls incomeStaleBranchRejects incomeProtocolErrors ObserveWorldCoin CoinWirePickupId CoinPickupFromWire ContainsAnnouncedCoin RegisterHostWorldCoin CreateCoinReplica DestroyCoinReplica metaReplicasMade BuildCoinAnnounce HandleCoinAnnounce PruneAnnounceKeys BuildCoinSpawn CoinWirePose BuildCoinAdopt HandleCoinSpawn BuildCoinBaseline HandleCoinBaseline ValidateLiveCoinBaselineRows InstallIncomeBaseline TryPrepareBaselineCoinState InstallBaselineCoinState ApplyLiveCoinBaseline baselineIdFrom IncomeBranch WalletFor LocalWallet CommitContentHash SyntheticCommit'
    'EtgMultiplayerCoinNamespace.cs' = 'coinNamespace installingCoinNamespace replacingCoinNamespace StampCoinPacket UnpackCoinPacket AcceptCoinPacket'
    'EtgMultiplayerCoinBaselineTransfer.cs' = 'coinSnapshotApplying coinSnapshotRevisionBoundary'
}
$members = foreach ($file in $parts.Keys) { Get-Members $file $parts[$file] }
$wire = Get-Members EtgMultiplayerProtocol.cs 'Magic Revision DatagramBudget MaxInnerPayload EnvelopeSize' WireProtocol
$product = Join-Path $out Product.cs
[IO.File]::WriteAllText($product, "using System; using System.IO; using System.Text; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer {internal static class WireProtocol {`n" + ($wire -join "`n") + "} public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + '}}')
$sources = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs','NpcTradeLedger.cs','NpcTradeWire.cs','EtgMultiplayerTransactionLedger.cs','EtgMultiplayerIncome.cs','EtgMultiplayerMetaCoinRules.cs','EtgMultiplayerBelloReactionWire.cs') | ForEach-Object {Join-Path $src $_}
$exe = Join-Path $out WorldInteractions.exe
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /optimize+ /nowarn:0649,0169,0414 "/out:$exe" @sources $product (Join-Path $PSScriptRoot CompatWorldInteractionTests.cs)
if ($LASTEXITCODE) { throw 'Compilation failed; not a behavioral result.' }
'compiled=OK'
& $exe; exit $LASTEXITCODE
