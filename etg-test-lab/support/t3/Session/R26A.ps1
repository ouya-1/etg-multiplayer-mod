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
$r26Inputs = 'IdentityRosterCore','RecoveryJournal','ConnectionStateCore','MidRunCatchUpState','ActiveUseLedgerCore','RosterAnnouncementLedgerCore','SessionAdmissionTransitionsCore','PickupGrantAndIdentityCore' | ForEach-Object { Get-T3Path $_ }
$r26Guid = Get-T3Members Protocol ReadGuid EnvelopeCodec
$reconnectType = Get-T3Owner Reconnect EtgMultiplayerPlugin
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
    Get-T3Members MidRunJoin midRunJoinWarpIntent
    # Keep the full standalone core's members with R26's private descriptor double.
    'private sealed class MidRunJoinWarpIntentCore {'
    (Get-T3Member MidRunJoinWarpIntentCore MidRunJoinWarpIntentCore '').Members | ForEach-Object { $_.ToString() }
    '}'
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
    Get-T3Members Identity 'ReadParticipantId ParticipantForSlot RecoveryIdentityMatches'
    Get-T3Members ModNetworkHeartbeat 'connectionState link'
    Get-T3Members MidRunJoin midRunCatchUpState
    Get-T3Members CurrencyBaseline OnIncomeRecoveryCancelled
    'Mod currencyState { get { return this; } }'
    Get-T3Members IncomeBaselineGateCore 'IncomeBaselineGateCore gate incomeBaselineInstalled liveCoinsInstalled
        incomeWalletRestored InvalidatePair InstallIncome PublishPair InstallLocal ClearIncome SetWalletRestored' EtgMultiplayerCurrencyState
    'Mod activeEffectsState { get { return this; } }'
    Get-T3Members IdentityAnnouncements 'IdentityAnnouncementCursor IdentityAnnouncementAdmission' ''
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
        activeItemWatermarks activeItemRetiredBits activeItemAnswers activeItemAnswerOrder activeItemAnswerIncarnation
        activeItemAckPackets activeItemAckOrder activeItemAnswerGeneration activeItemNextAllowed activeItemLocalCheeses' EtgMultiplayerActiveEffectsState
    Get-T3Members ActiveEffects 'ActiveItemAnswer DamageCreditDiagnostic ActiveItemDamageCreditLast
        ClearActiveItemSlotReceipts RestoreActiveItemOrdinal ClearLocalActiveItemBinding RetireActiveItemAnswersForRebind
        ActiveItemAnswerTable TryPeerBySlot IsActiveItemAnswerSettled ActiveProfileHasSharedHalf PendingActiveItemRequest
        SubmitActiveProfile/7 ActiveItemHealKey MarkActiveItemHealApplied ApplyHealOnThisProcess BuildActiveItemRequest
        SendActiveItemReceipt SendActiveItemConsumerReceipt ActiveItemAckLookup RememberActiveItemAck
        HandleActiveItemAnswerConfirmation BuildActiveItemUsedPacket HandleActiveItemUsed RecordDamageCredit
        TickDamageCreditLedger HandleDamageCredit'
    Get-T3Members MidRunJoin 'NoteMidRunJoinAdmitted ClientGameplayReadiness ReadinessBlockMask ComputeClientGameplayReadiness'
    Get-SessionInterval $reconnectType $handshakeLayout[0].Live $handshakeLayout[0].Before
    $recoveryGate
    Get-T3Members RecoveryState RecoveryPersistSeconds
    Get-T3Members ClientRecoveryProgressCore 'ClientRecoveryProgressCore clientRecoveryProgress clientRecoveryApplied clientRecoveryCompletedEpoch'
    Get-SessionInterval $reconnectType pendingRecoveryHandshakePeer ClientRecoveryBlocked
    Get-T3Members Reconnect 'BuildRecoveryHandshake TickPendingRecoveryHandshake ProcessPendingRecoveryHandshake'
    Get-T3Members RecoveryState 'RequireRecovery RecoveryBodyFormat PackRecoveryFile UnpackRecoveryFile'
    Get-T3Members RecoveryCommit 'ClientJournalRestoreCapacity clientJournalRestores ClientJournalRestoreGuardCore clientJournalRestoreGuard clientJournalRestoreActive
        ClientJournalRestore RecoveryBytesSame CaptureClientJournalRestore ClientJournalOwnerCurrent
        ClientJournalRestoreIdentified ClientJournalPayloadCurrent ClientJournalRestoreCurrent ClientJournalWorldCurrent
        RequireClientJournalRestore ClientJournalRestoreCommitted ClientJournalRestoreRenewable ClientJournalFloorAdvanced
        ClientJournalInstallCurrent TryRebindClientJournal RenewClientJournalRestore RequireRecoveryManagedInputs
        InstallClientJournalNative PublishClientJournalInstallation RestoreClientJournalTransaction'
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
