#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot), [switch]$QueryAllocations, [switch]$TradeAdmission, [switch]$CoinZeroSlot)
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
    'EtgMultiplayerMod.cs' = 'MaxPeers'
    'EtgMultiplayerIdentity.cs' = 'pickupWireMap'
    'EtgMultiplayerWeapons.cs' = 'ToWireGunId FromWireGunId NoRemoteGun'
    'EtgMultiplayerNpcTradeNetwork.cs' = 'MsgNpcTradeRequest MsgNpcTradeReply npcTradeInbox NpcTradeNativeNotReadyException NpcTradeOutbound npcTradeOutgoing npcTradeNextSend npcTradeEquipmentProjection NpcTradeEquipmentProjection NpcTradeReceiptPair npcTradeReceiptPairs npcTradeReceiptCursor npcTradeReceiptMap MapNpcTradeEquipment TryMapNpcTradeEquipment QueueNpcTradeMessage QueueNpcTradeRequest TickNpcTradeNetwork SameNpcRequestPayments ProcessNpcTradeCommand HandleNpcTradeRequest HandleNpcTradeReply'
    'EtgMultiplayerPickupState.cs' = 'PickupState MaxPickupStateBytes PickupStateMinimum PickupStateEncodedSize EncodePickupState EncodePickupStateCore DecodePickupState DecodePickupStateCore'
    'EtgMultiplayerNpcJailKey.cs' = 'NpcJailKeyId'
    'EtgMultiplayerRecoveryState.cs' = 'RecoveryEquipment RequireRecovery ReadRecoveryEquipment WriteRecoveryEquipment'
    'EtgMultiplayerNpcTradeStorage.cs' = 'npcTrades npcTradeGeneration npcTradeHostInventoryMismatch ValidateNpcTradeEquipment EncodeNpcTradeEquipment DecodeNpcTradeEquipment MergeNpcTradeLocalEvidence NpcAuthorityBranch'
    'EtgMultiplayerNpcCheckpoint.cs' = 'HarmlessUnreservedNpcTrade'
    'EtgMultiplayerNpcPersonalRewards.cs' = 'NpcPersonalVariant NpcPersonalVariantKind NpcPersonalVariantHeader RequestNpcPersonalVariant ValidNpcPersonalVariantPacket ValidNpcPersonalVariantPacketSlice HandleNpcPersonalVariantRequest ReadNpcPersonalVariant NpcPersonalChestTemplate'
    'EtgMultiplayerEnvironment.cs' = 'MsgEnvironmentState EnvironmentPacketSize EnvironmentDamaged EnvironmentAckUnknown EnvironmentAckBusy PendingHostRequestCapacity PendingHostRequestPerConnection PendingEnvironmentSendsCapacity HostEnvironmentQueue HostEnvironmentQueueFor pendingHostEnvironmentCount pendingHostEnvironmentRequests environmentRequestCounter'
    'EtgMultiplayerCurrency.cs' = 'MsgCoinAnnounce MsgCoinSpawn MsgCoinAdopt MsgCoinGrant MsgCoinBaseline CoinGrantPacketSize CoinAnnouncePacketSize CoinSpawnPacketSize CoinAdoptPacketSize MaxActiveAnnounceWindow CoinTokenRingMod CoinTokenRingHalf CoinBaselineTerminalSize CoinBaselineCoinSize CoinPhaseGrounded AckInMemory AckDurable AckRecoverRequired AckNeedBaseline CoinAnnounceRetrySeconds WorldCoin AnnouncedCoin AnnounceReceipt AnnounceWindow CoinFlight incomeLedger coinTerminals incomeWallets worldCoins coinIdByObject announcedCoins pendingAnnounceSendQueue minUnadoptedCoinToken announceWindows announcePruneScratch announceBucketPruneScratch localCollectedMetaCoins coinFlights nextCoinId nextCoinAnnounceToken localCoinSourceEventId incomeBaselineId incomeBranchAuthority incomeBaselineInstalled incomeWalletRestored liveCoinsInstalled coinAnnounceDuplicates coinAnnounceConflicts coinAnnounceCapacityRejects coinAnnounceValueMismatches coinAnnounceAssetMisses coinAnnounceInvalid coinAnnounceBelowCut coinAnnounceBelowCutLogAt coinAnnouncePressureWarnings coinSourceMisses coinTerminalStaleRejects coinTerminalCapacityHolds metaCoinsRegistered coinSpawnsObserved coinObserveEntryLog liveBaselineInstalls liveBaselineCoins incomePendingNotReady incomeAppliedDelta incomeRecoverRequired incomeBaselineRelabels incomeBaselineInstalls incomeStaleBranchRejects incomeProtocolErrors IsValidCoinToken IsCoinTokenBefore RecomputeMinUnadoptedCoinToken RetireCoinAnnounceWindow PruneInactiveAnnounceWindows CheckAnnounceWindowPressure ObserveWorldCoin CoinWirePickupId CoinPickupFromWire ContainsAnnouncedCoin RegisterHostWorldCoin CreateCoinReplica DestroyCoinReplica metaReplicasMade BuildCoinAnnounce HandleCoinAnnounce BuildCoinSpawn CoinWirePose BuildCoinAdopt HandleCoinSpawn BuildCoinBaseline HandleCoinBaseline ValidateLiveCoinBaselineRows InstallIncomeBaseline TryPrepareBaselineCoinState InstallBaselineCoinState ApplyLiveCoinBaseline baselineIdFrom IncomeBranch WalletFor LocalWallet CommitContentHash SyntheticCommit'
    'EtgMultiplayerCoinNamespace.cs' = 'coinNamespace installingCoinNamespace replacingCoinNamespace StampCoinPacket UnpackCoinPacket AcceptCoinPacket'
    'EtgMultiplayerCoinBaselineTransfer.cs' = 'coinSnapshotApplying coinSnapshotRevisionBoundary'
}
$parts['EtgMultiplayerCurrency.cs'] += ' rejectedCoinObjects'
if ($TradeAdmission) {
    $parts['EtgMultiplayerNpcTradeAdmission.cs'] = 'NpcTradeAction npcTradeActions NpcTradeActionCurrent AdmitAuthorizedNpcAction SubmitNpcTradeAction SetNpcTradeAdmission'
    $parts['EtgMultiplayerNpcTradeStorage.cs'] += ' CaptureLocalNpcTrades AssertNpcTradeInventoryCapture PersistLocalNpcTrades npcTradePersistedGeneration npcTradeNativePayments npcTradeGrantActive npcTradeHostCandidate'
    $parts['EtgMultiplayerRecoveryState.cs'] += ' CaptureRecoveryEquipment'
    $parts['EtgMultiplayerPickupState.cs'] += ' CapturePickupStateCore EquipmentKind PassivePickedThisRun ActivePickedThisRun'
}
$withRecoveryRefs = Test-Path -LiteralPath (Join-Path $src 'EtgMultiplayerRecoveryPickupRefs.cs')
if ($withRecoveryRefs -and !$TradeAdmission) { $parts['EtgMultiplayerPickupState.cs'] += ' EquipmentKind' }
# Revisions before the ground Metronome fix have no such method; Get-Members selects only present nodes.
$parts['EtgMultiplayerPickupState.cs'] += ' TryMetronomeGun TryMetronomeLayout'
$members = foreach ($file in $parts.Keys) { Get-Members $file $parts[$file] }
$wire = Get-Members EtgMultiplayerProtocol.cs 'Magic Revision DatagramBudget MaxInnerPayload EnvelopeSize' WireProtocol
$product = Join-Path $out Product.cs
[IO.File]::WriteAllText($product, "using System; using System.IO; using System.Text; using System.Reflection; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer {internal static class WireProtocol {`n" + ($wire -join "`n") + "} public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + '}}')
$sources = @('EtgMultiplayerCompatPickups.cs','EtgMultiplayerCompatWireMap.cs','EtgMultiplayerCompatCatalogHello.cs','NpcTradeLedger.cs','NpcTradeWire.cs','EtgMultiplayerTransactionLedger.cs','EtgMultiplayerIncome.cs','EtgMultiplayerMetaCoinRules.cs','EtgMultiplayerBelloReactionWire.cs') | ForEach-Object {Join-Path $src $_}
if ($members -match 'ValidNpcPersonalVariantPacketSlice\(') { $sources += Join-Path $src 'EtgMultiplayerPacketSlice.cs' }
if ($withRecoveryRefs) {
    $sources += @('EtgMultiplayerRecoveryPickupRefs.cs','EtgMultiplayerRecoveryPickupState.cs','EtgMultiplayerCompatEquipmentRefs.cs') | ForEach-Object {Join-Path $src $_}
}
$exe = Join-Path $out WorldInteractions.exe
$fixture = @(Join-Path $PSScriptRoot CompatWorldInteractionTests.cs)
$entry = 'EtgMultiplayer.EtgMultiplayerPlugin'
if ($CoinZeroSlot) { $fixture += Join-Path $PSScriptRoot CompatCoinZeroSlotTests.cs; $entry = 'EtgMultiplayer.CoinZeroSlotProbe' }
if ($QueryAllocations) { $fixture += Join-Path $PSScriptRoot CompatNpcQueryAllocations.cs; $entry = 'EtgMultiplayer.QueryAllocationProbe' }
if ($TradeAdmission) { $fixture += (Join-Path $PSScriptRoot CompatNpcTradeAdmissionTests.cs), '/define:PR08_ADMISSION'; $entry = 'EtgMultiplayer.TradeAdmissionProbe' }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /optimize+ /nowarn:0649,0169,0414 "/main:$entry" "/out:$exe" @sources $product @fixture
if ($LASTEXITCODE) { throw 'Compilation failed; not a behavioral result.' }
'compiled=OK'
& $exe; exit $LASTEXITCODE
