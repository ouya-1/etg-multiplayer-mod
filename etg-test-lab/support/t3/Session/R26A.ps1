# R26A: compile live session, identity, active effect and journal projections.
param([switch]$VerifyWalletCut)

if ($VerifyWalletCut) {
    $decisions = Get-T3Members RecoveryCommit 'attempts WorldCurrent FloorAdvanced RecoveryBytesSame PayloadCurrent TryRebind' RecoveryCommitCoordinator
    $gate = Source IncomeBaselineGateCore
    $receipt = Get-T3Members RecoveryCommit RecoveryCommitReceipt ''
    $commitPort = Get-T3Member ModSessionFloorBridge RecoveryCommitPort
    $restart = (Get-T3Node $commitPort RestartHandshake).ToString()
    $recoveryGateCode = Source ClientRecoveryGateCore
    $retry = Get-T3Members ClientRecoveryProgressCore 'pendingRecoveryHandshakePacket recoveryHandshakeTimer StageHandshake DiscardHandshake RequestHandshake TakeHandshakeRetry DispatchPendingHandshake' ClientRecoveryProgressCore
    $walletCode = @"
using System;
using System.Collections.Generic;
using UnityEngine;
using TJournal = EtgMultiplayer.CutJournal;
using TReceipt = EtgMultiplayer.CutReceipt;
using THost = EtgMultiplayer.CutHost;
namespace UnityEngine { internal struct Vector2{} internal class GameObject{} }
namespace EtgMultiplayer {
    $receipt
    internal class PlayerController {}
    internal class GameManager {
        internal static GameManager Instance = new GameManager();
        internal static bool HasInstance { get { return Instance != null; } }
        internal PlayerController PrimaryPlayer = new PlayerController();
        internal DungeonStub Dungeon = new DungeonStub();
    }
    internal class DungeonStub { internal object data = new object(); }
    internal struct PeerHandle { internal int Id; }
    internal class EtgMultiplayerPlugin {
        internal int Forwarded;
        internal void ForwardPendingRecoveryHandshake(byte[] packet){ Forwarded++; }
        internal class Peer { internal Guid participantId; internal uint originBinding, connectionGeneration; }
        internal class FloorDescriptor { internal uint epoch; internal int generation; }
    }
    internal class WalletApplication {
        internal Guid BranchId; internal ulong InMemoryAppliedCommit; internal long InMemoryAppliedEarned;
    }
    internal class CutJournal { internal Guid incomeBranch; internal ulong incomeCommit; internal long incomeCumulative; internal byte Payload; }
    internal class CutReceipt : RecoveryCommitReceipt<CutJournal> {}
    internal class CutHost {
        internal int Floor = 4, FollowedFloor = 4, Restarts;
        internal uint Epoch = 7, Binding = 11;
        internal PeerHandle Connection = new PeerHandle { Id=2 };
        internal CutJournal Pending; internal object Loading;
        internal EtgMultiplayerPlugin.FloorDescriptor Descriptor = new EtgMultiplayerPlugin.FloorDescriptor {epoch=7,generation=4};
        internal EtgMultiplayerPlugin.Peer transport = new EtgMultiplayerPlugin.Peer(), identity = new EtgMultiplayerPlugin.Peer();
        internal EtgMultiplayerCurrencyState gate = new EtgMultiplayerCurrencyState();
        internal WalletApplication wallet;
        internal bool IncomeInstalled { get { return gate.incomeBaselineInstalled; } }
        internal bool FloorReady(){ return Loading == null; }
        internal bool CanRebind(PlayerController p){ return p == GameManager.Instance.PrimaryPlayer; }
        internal bool OwnerCurrent(CutReceipt r){ return r.player == GameManager.Instance.PrimaryPlayer; }
        internal bool InstallCurrent(CutReceipt r){ return gate.incomeWalletRestored && r.wallet == wallet; }
        internal bool ReplacementPeers(CutReceipt r,out EtgMultiplayerPlugin.Peer t,out EtgMultiplayerPlugin.Peer i){
            t=transport; i=identity; return t!=null && i!=null;
        }
        internal byte[] Encode(CutJournal j){ return new byte[]{j.Payload}; }
        internal readonly ClientRecoveryGateCore.State<CutJournal,object> clientRecoveryGate = new ClientRecoveryGateCore.State<CutJournal,object>();
        internal readonly ClientRecoveryProgressCore clientRecoveryProgress = new ClientRecoveryProgressCore();
        struct CommitPort {
            readonly CutHost plugin;
            internal CommitPort(CutHost host){ plugin=host; }
            $restart
        }
        internal void RestartHandshake(){ new CommitPort(this).RestartHandshake(); Restarts++; }
    }
    internal class ClientRecoveryProgressCore { $retry }
    public class R26WalletCut {
        $decisions
        public static void Run(){ new R26WalletCut().Exercise(); }
        void Exercise(){
            var h=new CutHost(); var gm=GameManager.Instance; var player=gm.PrimaryPlayer;
            var j=h.Pending=new CutJournal{incomeBranch=Guid.NewGuid(),incomeCommit=6,incomeCumulative=40,Payload=3};
            var snap=new CutJournal{incomeBranch=j.incomeBranch,incomeCommit=6,incomeCumulative=40,Payload=3};
            var w=h.wallet=new WalletApplication{BranchId=j.incomeBranch,InMemoryAppliedCommit=6,InMemoryAppliedEarned=40};
            var r=new CutReceipt{player=player,started=true,completed=true,journal=j,snapshot=snap,wallet=w,bytes=h.Encode(j),
                binding=10,connection=new PeerHandle{Id=1},floor=4,followedFloor=4,dungeon=gm.Dungeon,data=gm.Dungeon.data,descriptor=h.Descriptor};
            attempts.Add(player,r); h.gate.PublishPair(); h.gate.SetWalletRestored(true); h.gate.InvalidatePair();
            object prior=new object();h.clientRecoveryGate.BindValidatedHandshake(prior);h.clientRecoveryProgress.StageHandshake(new byte[]{7});
            if(!h.clientRecoveryProgress.TakeHandshakeRetry(0))throw new Exception("initial timer");
            int negatives=0;
            Action<string> deny=delegate(string name){
                negatives++;
                if(h.clientRecoveryGate.Handshake!=prior || h.clientRecoveryProgress.TakeHandshakeRetry(0))throw new Exception("stale ACK changed: "+name);
                if(TryRebind(h,j) || r.binding!=10 || r.connection.Id!=1 || r.transport!=null || r.identity!=null || h.Restarts!=0 ||
                    h.gate.incomeBaselineInstalled || h.gate.liveCoinsInstalled) throw new Exception(name);
            };
            w.BranchId=Guid.Empty;deny("lost wallet branch");w.BranchId=j.incomeBranch;
            w.InMemoryAppliedCommit--;deny("lost wallet commit");w.InMemoryAppliedCommit++;
            w.InMemoryAppliedEarned--;deny("lost wallet earnings");w.InMemoryAppliedEarned++;
            h.gate.SetWalletRestored(false);deny("wallet not restored");h.gate.SetWalletRestored(true);
            h.wallet=new WalletApplication();deny("replaced wallet");h.wallet=w;
            r.completed=false;deny("not completed");r.completed=true;r.failed=true;deny("failed");r.failed=false;
            h.Pending=snap;deny("replaced journal");h.Pending=j;j.Payload++;deny("changed payload");j.Payload--;
            h.Loading=new object();deny("loading");h.Loading=null;
            h.Floor++;deny("unfollowed floor");h.Floor--;
            var peer=h.transport;h.transport=null;deny("missing peer");h.transport=peer;
            gm.PrimaryPlayer=new PlayerController();deny("other player");gm.PrimaryPlayer=player;
            if(!TryRebind(h,j) || r.binding!=11 || r.connection.Id!=2 || r.transport!=h.transport || r.identity!=h.identity ||
                h.Restarts!=1 || !h.gate.incomeWalletRestored || h.gate.incomeBaselineInstalled || h.gate.liveCoinsInstalled ||
                r.wallet!=w || w.BranchId!=j.incomeBranch || w.InMemoryAppliedCommit!=6 || w.InMemoryAppliedEarned!=40)
                throw new Exception("replacement must not publish live income or replay wallet");
            var destination=new EtgMultiplayerPlugin();h.clientRecoveryProgress.DispatchPendingHandshake(destination);
            if(h.clientRecoveryGate.Handshake!=null || destination.Forwarded!=0 || !h.clientRecoveryProgress.TakeHandshakeRetry(0))
                throw new Exception("rebind retained stale ACK or did not request fresh handshake");
            for(int i=0;i<512;i++) if(TryRebind(h,j)) throw new Exception("duplicate rebind");
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<8192;i++) if(TryRebind(h,j)) throw new Exception("duplicate rebind");
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            if(allocated!=0 || h.Restarts!=1) throw new Exception("duplicate rebind bytes="+allocated);
            Console.WriteLine("R26A wallet-cut PASS negatives={1} duplicateRebind=8192 allocatedBytes={0} restored=true live=false staleAck=false",allocated,negatives);
        }
    }
}
$gate
$recoveryGateCode
"@
    Add-Type -TypeDefinition $walletCode -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0169' -ErrorAction Stop
    [EtgMultiplayer.R26WalletCut]::Run()
}
. (Join-Path $PSScriptRoot 'RecoveryHandshake.ps1')
$r26Inputs = 'IdentityRosterCore','IdentityAnnouncements','RecoveryJournal','RecoveryCommit','RecoveryRecordRefs','RecoveryPickupRefs','CompatEquipmentRefs','MidRunJoinWarpIntentCore','ConnectionStateCore','MidRunCatchUpState','ActiveUseLedgerCore','RosterAnnouncementLedgerCore','SessionAdmissionTransitionsCore','PickupGrantAndIdentityCore' | ForEach-Object { Get-T3Path $_ }
$r26Inputs += Source-File 'IdentityAnnouncementWire.cs'
$r26Guid = Get-T3Members Protocol ReadGuid EnvelopeCodec
$r26Inputs += Source-File 'ActiveItemWire.cs'
$reconnectType = Get-T3Owner Reconnect EtgMultiplayerPlugin
# The fixture omits unrelated native members, but uses the production flow and port bodies.
function Get-R26Nested($unit, $type, [string]$names) {
    $node = Get-T3Member $unit $type
    foreach ($id in $names.Trim() -split '\s+') { (Get-T3Node $node $id).ToString() }
}
$r26Namespace = @(
    'internal static class WireProtocol {'
    Get-T3Members Protocol 'Magic Revision BasePacketSize MaxPeers' WireProtocol
    '}'
    Get-T3Members Transport PeerHandle ''
    'internal sealed partial class CompatPickupWireMap {'
    Get-T3Members CompatWireMap FirstExternal CompatPickupWireMap
    '}'
    'internal static class ActiveItemWorldFlow {'
    Get-T3Members ActiveEffectWorld 'SubmitActiveProfile/8 ActiveItemHealKey MarkActiveItemHealApplied ApplyHealOnThisProcess' ActiveItemWorldFlow
    '}'
    'internal static class ActiveItemAuthorityFlow {'
    Get-T3Members ActiveEffectAuthority 'ClearActiveItemSlotReceipts ClearActiveItemNextAllowedForSlot RetireActiveItemAnswersForRebind ActiveItemAnswerTable TryPeerBySlot IsActiveItemAnswerSettled ParticipantStillHoldsSlot ActiveProfileHasSharedHalf' ActiveItemAuthorityFlow
    '}'
    'internal static class ActiveItemProtocolFlow {'
    Get-T3Members ActiveEffectProtocol 'ActiveItemWireId ReadActiveItem EncodeLineAim ResolveLineAim BuildActiveItemRequest SendActiveItemReceipt SendActiveItemConsumerReceipt ActiveItemAckLookup RememberActiveItemAck HandleActiveItemAnswerConfirmation BuildActiveItemUsedPacket HandleActiveItemUsed' ActiveItemProtocolFlow
    '}'
    'internal static class ParticipantIdentityFlow {'
    Get-T3Members Identity 'ReadParticipantId RecoveryIdentityMatches ParticipantForSlot' ParticipantIdentityFlow
    '}'
    'internal sealed class MidRunJoinFlow {'
    Get-T3Members MidRunJoin 'midRunJoinWarpIntent WarpIntent localMidRunGhostWaiting Waiting EnsureMidRunCatchUpRun NoteMidRunJoinAdmitted ComputeClientGameplayReadiness' MidRunJoinFlow
    '}'
    Get-T3Members Income PersistState ''
    'internal class WalletApplication {'
    Get-T3Members Income 'Participant BranchId InMemoryAppliedCommit InMemoryAppliedEarned DurableAppliedCommit DurableAppliedEarned WalletRevision Persist PendingBaselineId DeltaSincePersist Reset AdoptBaseline' WalletApplication
    '}'
) -join [Environment]::NewLine
$r26Members = @(
    Get-T3Members Transport SendResult ''
    Get-T3Members Protocol 'Revision CompatibilityRevision Magic' WireProtocol
    Get-T3Members Mod 'MaxPeers PacketSize'
    Get-T3Members Session 'MaxLobbyCharacterIdentity PeerTimeout rosterAnnouncements'
    foreach ($field in (Get-T3Owner ActiveEffects EtgMultiplayerPlugin).Members) {
        if ($field.Modifiers.Text -ccontains 'const' -and
            $field.Declaration.Variables[0].Identifier.ValueText -cmatch '^(ActiveProfile\w+|ActiveItem\w+|MsgActiveItem\w+|MsgDamageCredit|ActiveDamageCreditInterval|DamageCreditSkipLogIntervalSeconds)$') {
            $field.ToString()
        }
    }
    Get-T3Members RecoveryState 'MaxRecoveryBytes RecoveryMagic RecoveryFormat HostCheckpointFormat ClientJournalFormat'
    Get-T3Members TeleporterEye 'TeleporterPositionTicket DeferredTeleporterJournalPositionCore deferredTeleporterPosition pendingTeleporterJournalPosition'
    'private sealed class MidRunGhostWaitFlagCore {'
    Get-R26Nested GhostEquipment MidRunGhostWaitFlagCore 'Flow Waiting'
    '}'
    Get-T3Members GhostEquipment 'midRunGhostWait MidRunJoin localMidRunGhostWaiting midRunJoinWarpIntent MidRunPort ClientGameplayReadiness ReadinessBlockMask NoteMidRunJoinAdmitted ComputeClientGameplayReadiness'
    'internal struct MidRunJoinPort {'
    Get-R26Nested GhostEquipment MidRunJoinPort 'owner MidRunJoinPort IsClient SessionStarted Connected LocalSlot LoadingClientFloor CurrentFloor FollowedFloor LocalFloor RecoveryPending ExplicitFloorPending CatchUp Run HostFloor PrepareActiveEffectsForNewMidRunSeat LogBoth'
    '}'
    Get-T3Members ActiveEffectFeedback PrepareActiveEffectsForNewMidRunSeat
    Get-T3Members Session sessionAdmission
    Get-T3Members CoopRecoveryInteractionCore 'CoopRecoveryInteractionCore coopRecoveryInteraction'
    Get-T3Members HostContinuation clientHostResumeRequired
    Get-T3Members TeamEntry clientTeamEntryGranted
    Get-T3Members Pickups 'pickupGrantAndIdentity nextDropId'
    Get-T3Members Combat 'combatProgress nextHitSequence'
    # Embed the actual namespace-level declaration in the fixture with its private hit double.
    (Get-T3Members CombatReplicationProgressCore CombatReplicationProgressCore '').Replace('internal sealed class CombatReplicationProgressCore','private sealed class CombatReplicationProgressCore')
    Get-T3Members Vitals 'LocalVitalsCheckpointCore localVitalsCheckpoint localVitals'
    Get-T3Members GunSoulWorldRecovery 'GunSoulOnlineWorldReceiptCore gunSoulOnlineReceipt'
    'internal sealed class IncomeBaselinePersistenceCore {'
    Get-T3Members IncomeBaselinePersistenceCore 'incomeBaselineId incomeBranchAuthority BaselineId BranchAuthority AdoptAuthoritativeBranch AdoptWalletBaseline' IncomeBaselinePersistenceCore
    '}'
    Get-T3Members CurrencyState 'incomeBaselinePersistence incomeBaselineId incomeBranchAuthority' EtgMultiplayerCurrencyState
    Get-T3Members Combat IsFinite
    Get-T3Members SessionAuthorityAccess 'ReadParticipantId ParticipantForSlot RecoveryIdentityMatches'
    'internal struct ParticipantIdentityPort {'
    Get-R26Nested SessionAuthorityAccess ParticipantIdentityPort 'owner ParticipantIdentityPort IsClient sessionStarted hosting mySlot wireSessionId runId participantId sessionEpoch localOriginBinding participants remotePlayers'
    '}'
    Get-T3Members ModNetworkHeartbeat 'connectionState link'
    Get-T3Members MidRunJoin midRunCatchUpState
    Get-T3Members ShopStealable OnIncomeRecoveryCancelled
    'private static class CurrencyBaselineFlow { internal interface IPort {'
    $incomePort = Get-T3Member CurrencyBaseline IPort CurrencyBaselineFlow
    foreach($name in 'Hosting','InvalidatePair','ClearInstalledNamespace','Log') { (Get-T3Node $incomePort $name).ToString() }
    '}'
    Get-T3Members CurrencyBaseline OnIncomeRecoveryCancelled CurrencyBaselineFlow
    '}'
    'private struct CurrencyBaselinePort : CurrencyBaselineFlow.IPort {'
    Get-R26Nested ShopStealable CurrencyBaselinePort 'p CurrencyBaselinePort Hosting InvalidatePair ClearInstalledNamespace Log'
    '}'
    'Mod currencyState { get { return this; } }'
    Get-T3Members IncomeBaselineGateCore 'IncomeBaselineGateCore gate incomeBaselineInstalled liveCoinsInstalled
        incomeWalletRestored InvalidatePair InstallIncome PublishPair InstallLocal ClearIncome SetWalletRestored' EtgMultiplayerCurrencyState
    'Mod activeEffectsState { get { return this; } }'
    Get-T3Members SessionAuthorityAccess 'IdentityAnnouncementSize identityAdmission identityAnnouncements
        retiredIdentityBindings identityAnnouncementWire identityAnnouncementSequenceCore identityRosterCore
        ResetIdentityAnnouncements EnsureIdentityAnnouncementNamespace IsCompleteIdentityPacket
        RemoteIdentityAdmitted RetireRemoteIdentity HandleIdentityAnnouncement IdentityAnnouncementAccess'
    Get-T3Members ActiveEffects ActiveEffectWord
    Get-T3Members ActiveEffectsState 'damageCreditGeneration damageCreditLedgerTotal damageCreditLedgerEvents
        damageCreditSentTotal damageCreditDirtySlots damageCreditLedger DamageCreditLedgerCore
        pendingDamageCreditWorld ActiveEffectDamageCreditWorldCore ClaimRecoveryDamageCredit BufferRecoveryDamageCredit activeUseLedger
        AccumulateDamageCredit TryFlushDamageCredit ShouldLogDamageCreditSkip NoteDamageCreditSkipLogged ResetDamageCreditTotals ResetDamageCreditDelivery ResetDamageCreditSkipLog
        damageCreditAppliedSequence damageCreditAppliedGeneration damageCreditAppliedTotal damageCreditSequence damageCreditJoinWorld
        damageCreditJoinTotals damageCreditSend damageCreditPending applyingDamageCredit damageCreditLogged
        activeItemDamageCreditSent activeItemDamageCreditEvents activeItemDamageCreditAmount damageCreditDiagnostic
        activeItemDamageCreditReceived activeItemDamageCreditAppliedAmount activeItemDamageCreditIgnored
        damageCreditSkipLogSuppressed activeItemDamageCreditAppliedTotal activeItemUseOrdinal
        activeItemRestoredOrdinal activeItemLocalBoundSlot lastActiveItemRequestByProfile
        activeItemWatermarks activeItemRetiredBits ClearActiveItemRetirementForSlot activeItemAnswers activeItemAnswerOrder activeItemAnswerIncarnation
        activeItemAckPackets activeItemAckOrder activeItemAnswerGeneration activeItemRateKeyScratch activeItemNextAllowed activeItemLocalCheeses' EtgMultiplayerActiveEffectsState
    'internal static class AuthorityValues {'
    Get-R26Nested ItemSustainedTxns AuthorityValues 'ActiveItemAnswerResendInterval ActiveItemProfileOffset ActiveItemReasonDeferred ActiveItemReasonIndeterminate ActiveItemReasonNone ActiveItemReasonProfile ActiveItemReasonUnknownItem ActiveItemRequestFlagsOffset ActiveItemRequestFlagsReceipt ActiveItemResultExecuted ActiveItemResultRejected ActiveItemUseDatagramSize ActiveProfileDrill ActiveProfileEscape ActiveProfileEscapeRope ActiveProfileGoopLine ActiveProfileHeal ActiveProfileRoomObject ActiveProfileStrike ActiveProfileSummon MaxPeers MsgActiveItemUse ProtocolRevision TeleporterDestinationMask TeleporterRoom'
    '}'
    Get-T3Members ItemSustainedTxns 'ActiveItemAnswer AuthorityPeers AuthorityPeerView AuthorityParticipants AuthorityClearFlash AuthorityRetireCheeseWheelSlot AuthorityLogBoth
        ClearActiveItemSlotReceipts RetireActiveItemAnswersForRebind ActiveItemAnswerTable TryPeerBySlot IsActiveItemAnswerSettled ActiveProfileHasSharedHalf'
    Get-T3Members ItemSustainedTxns 'AuthorityState AuthorityIsClient AuthorityIsFinite AuthorityVerboseLogs AuthoritySessionStarted'
    Get-T3Members ActiveEffects 'ProtocolApplyEscape ProtocolApplyFlash ProtocolApplyHeal ProtocolApplyRope ProtocolConfirmMovement ProtocolDrillEntered ProtocolForgetEscape ProtocolHandledEnd ProtocolHasHost ProtocolItems ProtocolLocalIncarnation ProtocolRestoreEscape ProtocolRollback ProtocolSendToHost ProtocolSlot ActiveWorldLocalSlot ActiveWorldSendRequest ActiveWorldTeleporters ActiveItemProtocolLimits PutActiveItemFields'
    'internal static class ActiveWorldValues {'
    Get-R26Nested ActiveEffects ActiveWorldValues 'ActiveItemGiveUpSeconds ActiveItemHealKeyCapacity'
    '}'
    'internal static class EconomyPacketAccess {'
    Get-R26Nested ActiveEffects EconomyPacketAccess MsgActiveItemUsed
    '}'
    'internal static class PacketValidationValues {'
    Get-R26Nested ActiveEffects PacketValidationValues IsFinite
    '}'
    Get-T3Members ActiveEffects 'DamageCreditDiagnostic ActiveItemDamageCreditLast RestoreActiveItemOrdinal ClearLocalActiveItemBinding PendingActiveItemRequest
        SubmitActiveProfile/7 ActiveItemHealKey MarkActiveItemHealApplied ApplyHealOnThisProcess BuildActiveItemRequest
        SendActiveItemReceipt SendActiveItemConsumerReceipt ActiveItemAckLookup RememberActiveItemAck
        HandleActiveItemAnswerConfirmation BuildActiveItemUsedPacket HandleActiveItemUsed RecordDamageCredit
        TickDamageCreditLedger HandleDamageCredit'
    Get-SessionInterval $reconnectType $handshakeLayout[0].Live $handshakeLayout[0].Before
    $recoveryGate
    Get-T3Members RecoveryState 'RecoveryPersistSeconds ClientRecoveryPersistInterval'
    # Observe the delivery boundary without reflecting over the private pending packet.
    $forward = Get-T3Member RecoveryState ForwardPendingRecoveryHandshake
    $countDispatch = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement('deliveredHandshakeCount++;')
    $forward.WithBody($forward.Body.WithStatements($forward.Body.Statements.Insert(0,$countDispatch))).ToString()
    Get-T3Members ClientRecoveryProgressCore 'ClientRecoveryProgressCore clientRecoveryProgress clientRecoveryApplied clientRecoveryCompletedEpoch'
    Get-SessionInterval $reconnectType pendingRecoveryHandshakePeer ClientRecoveryBlocked
    Get-T3Members Reconnect 'BuildRecoveryHandshake TickPendingRecoveryHandshake ProcessPendingRecoveryHandshake'
    Get-T3Members RecoveryState 'RequireRecovery RecoveryBodyFormat PackRecoveryFile UnpackRecoveryFile'
    Get-T3Members RecoveryCompletion 'RecoveryDrop ClientRecoveryJournal DurableActiveItemOrdinal CaptureActiveItemOrdinalReservation ValidateClientJournal ClientJournalCodecPort
        EncodeClientJournal DecodeClientJournal CaptureClientJournal ValidateClientRecoveryAssets RestoreClientJournal RecoveryJournalBytes RecoveryJournalWrite'
    'private sealed class ModSessionFloorBridgeTailState {'
    Get-R26Nested ModSessionFloorBridge ModSessionFloorBridgeTailState journalCommit
    '}'
    # Compile the complete host port and coordinator; only absent native game objects are doubles.
    Get-T3Members ModSessionFloorBridge 'modSessionFloorBridgeTailState ClientJournalRestore RecoveryEscrowSnapshot RecoveryCommitPort
        clientJournalRestores clientJournalRestoreGuard clientJournalRestoreActive RecoveryBytesSame
        ClientJournalRestoreCommitted TryRebindClientJournal RestoreClientJournalTransaction'
    Get-T3Members Vitals 'ReadRecoveryVitals ReadRecoveryEquipmentText/3'
    Get-T3Members DifficultyScaling 'CurrentRecoveryPickupMap RequirePickupReference RecoveryPickupKind ReadRecoveryStatsRecord WriteRecoveryStatsRecord'
) -join [Environment]::NewLine

$r26Assignment = Get-T3Statements (Get-T3Member Session ApplyAdmittedSlot) 'var:firstSlotAssignment' 'if:firstSlotAssignment || sessionChanged || bindingChanged || mySlot != data[5]'
$r26Capture = Get-T3Statements (Get-T3Member PickupState CapturePickupStateCore) 'state.damageCooldown = Mathf.Max(0f, active.CurrentDamageCooldown);'
$r26Apply = Get-T3Statements (Get-T3Member PickupState ApplyPickupState) 'active.CurrentDamageCooldown = state.damageCooldown;'
$recoveryTick = Get-T3Member Reconnect TickClientRecovery
$r26Restore = Get-T3Statements $recoveryTick 'if:!clientRecoveryApplied && worldReady' 'if:!ClientJournalRestoreCommitted(pendingClientJournal, false) && !TryRebindClientJournal(pendingClientJournal)'
$r26Timer = Get-T3Statements $recoveryTick 'if:clientRecoveryProgress.TakeHandshakeRetry(dt)'
$clearState = Get-T3Member ActiveEffects ClearActiveItemState
$r26Answers = Get-T3Statements $clearState 'activeEffectsState.activeItemAnswerGeneration++;'
$r26Damage = Get-T3Statements $clearState 'activeEffectsState.damageCreditGeneration++;' 'activeEffectsState.activeUseLedger.ResetCredit();'
