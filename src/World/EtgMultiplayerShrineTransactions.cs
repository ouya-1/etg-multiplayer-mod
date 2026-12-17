using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int PendingLocalShrineCapacity = 64;
        private const float ShrinePoseMaxAge = 1.5f;
        private object shrineLifetime = new object();
        private ShrineLease shrineContext;
        private ShrineNativeInvocation shrineNativeInvocation;
        private bool shrineTickActive, shrineHostTickActive, shrineDeferredActive, shrineReplayActive;
        private int shrineSpentRepeatCursor, shrineDeliveryBudget;
        private const int ShrineDeliverySendsPerTick = 4;
        private const int ShrineDeliveryScanBudget = 128;
        private readonly Dictionary<ShrineTransactionKey, ShrineAcceptedState> acceptedShrineStates =
            new Dictionary<ShrineTransactionKey, ShrineAcceptedState>();
        private readonly Dictionary<int, ShrineAcceptedState> repeatedShrineStates = new Dictionary<int, ShrineAcceptedState>();

        private sealed class ShrineTransactionsTailState
        {
            internal ShrineConversationStep shrineConversationStep;
            internal bool shrineDeliveryActive;
            internal int shrineReplayRefillCursor, shrineDeliveryCursor;
            internal readonly Dictionary<int, ShrineAcceptedState> appliedSpentShrineStates = new Dictionary<int, ShrineAcceptedState>();
            internal readonly List<ShrineAcceptedState> retainedShrineReplayStates = new List<ShrineAcceptedState>();
        }

        private readonly ShrineTransactionsTailState shrineTransactionsTail = new ShrineTransactionsTailState();

        private readonly Dictionary<ShrineTransactionKey, ShrineDelivery> shrineDeliveries =
            new Dictionary<ShrineTransactionKey, ShrineDelivery>();
        private readonly List<ShrineDelivery> shrineDeliveryOrder = new List<ShrineDelivery>();
        private readonly Dictionary<uint, PendingShrineInteraction> retiredShrineSettlements =
            new Dictionary<uint, PendingShrineInteraction>();

        private static readonly FieldInfo AdvancedTotalUseCountField =
            AccessTools.Field(typeof(AdvancedShrineController), "m_totalUseCount");
        private static readonly FieldInfo ChallengeParentRoomField =
            AccessTools.Field(typeof(ChallengeShrineController), "m_parentRoom");

        private sealed class ShrineLease
        {
            public object lifetime;
            public bool client, started, enabled, hosting, transportReady, recoveryBlocked;
            public int floor, localSlot, ownerSlot;
            public uint epoch, localBinding, ownerBinding, ownerGeneration, hostGeneration, hostBinding;
            public uint hostTransportBinding, hostIdentityGeneration, ownerIdentityGeneration;
            public Guid wire, localParticipant, ownerParticipant, hostParticipant, hostTransportParticipant;
            public Peer owner, ownerIdentity, hostPeer, hostIdentity;
            public PlayerController localPlayer;
            public PeerHandle host, ownerHandle, ownerIdentityHandle;
            public UnityEngine.Object dungeon;
            public CheckpointNativeContext checkpoint;
        }

        private sealed class ShrineAcceptedState
        {
            public ShrineTransactionKey key;
            public ShrineLease lease;
            public byte flags;
            public ShrineVerdict verdict;
            public bool donationEvent;
            public uint donationRevision;
            public Component shrine;
            public bool targetBound, stateAttempted, stateDone, stateFailed;
            public bool stateFeedbackAttempted;
            public bool ammoAcceptAttempted;
            public bool reusableShrineAcceptAttempted;
            public bool reusableCostIncremented;
            public bool standardShrineAcceptAttempted;
            public ShrineReplayEntry stateReplay, outcomeReplay;
        }

        private sealed class ShrineDeliveryTarget
        {
            public Peer peer, identity;
            public PeerHandle handle, identityHandle;
            public int slot;
            public uint binding, generation, identityGeneration;
            public Guid participant;
            public bool stateSent, retired;
            public float due, lastAttempt;
        }

        private sealed class ShrineDelivery
        {
            public ShrineTransactionKey key;
            public ShrineLease lease;
            public byte[] state, outcome;
            public List<ShrineDeliveryTarget> targets;
            public int cursor;
            public bool repeat;
        }

        private sealed class ShrineAuthorityTransaction
        {
            public ShrineUseRequest request;
            public ShrineLease lease;
            public Component shrine;
            public PlayerController player;
            public bool nativeAttempted, nativeSucceeded, failed;
            public ShrineOutcome outcome;
            public IntVector2 cell;
        }

        private sealed class ShrineNativeInvocation
        {
            public EtgMultiplayerPlugin plugin;
            public ShrineLease lease;
            public Component shrine;
            public PlayerController player;
            public ShrineAuthorityTransaction transaction;
            public bool allowEntry, finished, failed, costRejected;
            public int usesAtEntry;
            public byte donationMask;
        }

        private sealed class ShrineConversationStep
        {
            public Component shrine;
            public ShrineLease lease;
            public bool suppressed, reusable, releaseExtra;
            public int uses, total;
            public PendingShrineInteraction pending;
        }

        private sealed class ShrineConversationIterator : IEnumerator, IDisposable
        {
            private readonly EtgMultiplayerPlugin plugin;
            private readonly Component shrine;
            private readonly IEnumerator original;
            public ShrineConversationIterator(EtgMultiplayerPlugin plugin, Component shrine, IEnumerator original)
            {
                this.plugin = plugin; this.shrine = shrine; this.original = original;
            }
            public object Current { get { return original.Current; } }
            public bool MoveNext()
            {
                ShrineConversationStep previous = plugin.shrineTransactionsTail.shrineConversationStep;
                ShrineConversationStep step = new ShrineConversationStep { shrine = shrine,
                    lease = plugin.CaptureShrineLease(null) };
                plugin.shrineTransactionsTail.shrineConversationStep = step;
                try { return original.MoveNext(); }
                finally
                {
                    plugin.shrineTransactionsTail.shrineConversationStep = previous;
                    plugin.FinishShrineConversationStep(step);
                }
            }
            public void Reset() { original.Reset(); }
            public void Dispose()
            {
                IDisposable disposable = original as IDisposable;
                if (disposable != null) disposable.Dispose();
            }
        }

        private ShrineLease CaptureShrineLease(Peer owner)
        {
            Peer hostPeer = null, hostIdentity = null, ownerIdentity = null;
            if (IsClient)
            {
                peers.TryGetValue(manualPeer, out hostPeer);
                remotePlayers.TryGetValue(0, out hostIdentity);
            }
            if (owner != null) remotePlayers.TryGetValue(owner.assignedSlot, out ownerIdentity);
            return new ShrineLease { lifetime = shrineLifetime, client = IsClient, started = sessionStarted,
                enabled = ShrineAuthorityEnabled, hosting = hosting, transportReady = TransportReady,
                recoveryBlocked = ClientRecoveryBlocked, floor = IsClient ? myFloor : hostFloorCounter,
                localSlot = IsClient ? mySlot : 0, localBinding = LocalOriginBinding(), epoch = sessionEpoch,
                localParticipant = participantId,
                localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null,
                wire = wireSessionId, host = manualPeer, hostPeer = hostPeer, hostIdentity = hostIdentity,
                hostGeneration = hostPeer == null ? 0 : hostPeer.connectionGeneration,
                hostTransportBinding = hostPeer == null ? 0 : hostPeer.originBinding,
                hostTransportParticipant = hostPeer == null ? Guid.Empty : hostPeer.participantId,
                hostBinding = hostIdentity == null ? 0 : hostIdentity.originBinding,
                hostParticipant = hostIdentity == null ? Guid.Empty : hostIdentity.participantId,
                hostIdentityGeneration = hostIdentity == null ? 0 : hostIdentity.connectionGeneration,
                owner = owner, ownerIdentity = ownerIdentity, ownerBinding = owner == null ? 0 : owner.originBinding,
                ownerHandle = owner == null ? new PeerHandle() : owner.handle,
                ownerIdentityHandle = ownerIdentity == null ? new PeerHandle() : ownerIdentity.handle,
                ownerSlot = owner == null ? -1 : owner.assignedSlot,
                ownerGeneration = owner == null ? 0 : owner.connectionGeneration,
                ownerIdentityGeneration = ownerIdentity == null ? 0 : ownerIdentity.connectionGeneration,
                ownerParticipant = owner == null ? Guid.Empty : owner.participantId,
                dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null,
                checkpoint = checkpointGenerationContext };
        }

        private bool ShrineNativeContextCurrent(ShrineLease lease)
        {
            return lease != null && lease.client == IsClient && lease.wire == wireSessionId
                && lease.epoch == sessionEpoch && lease.floor == (IsClient ? myFloor : hostFloorCounter)
                && ReferenceEquals(lease.dungeon, GameManager.HasInstance ? GameManager.Instance.Dungeon : null)
                && ReferenceEquals(lease.checkpoint, checkpointGenerationContext);
        }

        private bool ShrineLeaseCurrent(ShrineLease lease)
        {
            if (!ShrineAuthorityOn() || wireSessionId == Guid.Empty || sessionEpoch == 0
                || !ShrineNativeContextCurrent(lease) || !ReferenceEquals(lease.lifetime, shrineLifetime)
                || !lease.enabled || !lease.started || lease.hosting != hosting
                || lease.localBinding == 0 || lease.localBinding != LocalOriginBinding()
                || lease.localParticipant != participantId
                || !ReferenceEquals(lease.localPlayer, GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null)
                || lease.localSlot != (IsClient ? mySlot : 0) || (!IsClient && !hosting)) return false;
            Peer current;
            if (IsClient && (!TransportReady || ClientRecoveryBlocked || !lease.host.Equals(manualPeer)
                || lease.hostPeer == null || !peers.TryGetValue(lease.host, out current)
                || !ReferenceEquals(current, lease.hostPeer) || current.assignedSlot != 0
                || !current.handle.Equals(lease.host) || current.recoveryRequired || current.transportRecoveryPending
                || current.connectionGeneration != lease.hostGeneration
                || current.originBinding != lease.hostTransportBinding || current.participantId != lease.hostTransportParticipant
                || lease.hostIdentity == null || !remotePlayers.TryGetValue(0, out current)
                || !ReferenceEquals(current, lease.hostIdentity) || current.assignedSlot != 0
                || !current.handle.Equals(lease.host) || current.originBinding != lease.hostBinding
                || current.participantId != lease.hostParticipant || current.connectionGeneration != lease.hostIdentityGeneration
                || !RemoteIdentityAdmitted(0, lease.hostBinding, current))) return false;
            Peer owner = lease.owner;
            if (owner == null) return true;
            if (!owner.handle.Equals(lease.ownerHandle)
                || owner.assignedSlot != lease.ownerSlot || owner.originBinding != lease.ownerBinding
                || owner.connectionGeneration != lease.ownerGeneration
                || owner.participantId != lease.ownerParticipant
                || lease.ownerIdentity == null || !remotePlayers.TryGetValue(lease.ownerSlot, out current)
                || !ReferenceEquals(current, lease.ownerIdentity) || current.assignedSlot != lease.ownerSlot
                || !current.handle.Equals(lease.ownerIdentityHandle) || current.originBinding != lease.ownerBinding
                || current.participantId != lease.ownerParticipant
                || current.connectionGeneration != lease.ownerIdentityGeneration
                || !RemoteIdentityAdmitted(lease.ownerSlot, lease.ownerBinding, current)) return false;
            if (IsClient && !ReferenceEquals(owner, lease.ownerIdentity)) return false;
            if (!IsClient && (!peers.TryGetValue(lease.ownerHandle, out current) || !ReferenceEquals(current, owner)
                || owner.recoveryRequired || owner.transportRecoveryPending)) return false;
            return true;
        }

        private bool PendingShrineCurrent(PendingShrineInteraction pending)
        {
            PendingShrineInteraction current;
            return pending != null && pendingShrineUses.TryGetValue(pending.txn, out current)
                && ReferenceEquals(current, pending) && ShrineLeaseCurrent(pending.lease);
        }

        private void RemovePendingShrine(PendingShrineInteraction pending, bool unlock)
        {
            PendingShrineInteraction current;
            if (pending == null || !pendingShrineUses.TryGetValue(pending.txn, out current)
                || !ReferenceEquals(current, pending)) return;
            pendingShrineUses.Remove(pending.txn);
            if (unlock) RollbackLocalShrine(pending);
        }

        private void RetireShrineWork(bool newRun, bool clearLedger = true)
        {
            List<PendingShrineInteraction> retiring = new List<PendingShrineInteraction>(pendingShrineUses.Values);
            shrineLifetime = new object();
            pendingShrineUses.Clear();
            pendingHostShrineUses.Clear();
            foreach (ShrineReplayEntry replay in pendingShrineReplays) replay.queued = false;
            pendingShrineReplays.Clear();
            shrineIndex.Clear();
            shrineScanAgainAt = 0f;
            spentShrineRepeatAt.Clear();
            if (newRun || clearLedger)
            {
                beholsterCompletionMasks.Clear();
                beholsterRecipeSendAt = 0f;
                replayedShrineOutcomes.Clear();
                acceptedShrineStates.Clear();
                repeatedShrineStates.Clear();
                shrineTransactionsTail.appliedSpentShrineStates.Clear();
                shrineTransactionsTail.retainedShrineReplayStates.Clear();
                shrineDeliveries.Clear();
                shrineDeliveryOrder.Clear();
                shrineTransactionsTail.shrineReplayRefillCursor = shrineTransactionsTail.shrineDeliveryCursor = shrineSpentRepeatCursor = 0;
                shrineTransactions.Clear();
                retiredShrineSettlements.Clear();
                if (newRun) shrineLedger.ResetRun(); else shrineLedger.ClearFloor();
            }
            else
            {
                // Admission loss retires work, not the record of native writes already attempted on this floor.
                foreach (PendingShrineInteraction pending in retiring)
                {
                    if (!ShrineNativeContextCurrent(pending.lease)) continue;
                    if (pending.effectStarted && !pending.effectDone) pending.failed = true;
                    if (!pending.effectStarted && !pending.failed) pending.cancelled = true;
                    retiredShrineSettlements[pending.txn] = pending;
                }
            }
            shrineFloorResets++;
            foreach (PendingShrineInteraction pending in retiring)
                if (!pending.effectStarted && !pending.failed) RollbackLocalShrine(pending);
        }

        private bool ShrineSettlementIdentityCurrent(ShrineLease previous, ShrineLease current)
        {
            return ShrineNativeContextCurrent(previous) && ShrineLeaseCurrent(current)
                && previous.started == current.started && previous.enabled == current.enabled
                && previous.hosting == current.hosting && previous.localSlot == current.localSlot
                && previous.localBinding == current.localBinding && previous.localParticipant == current.localParticipant
                && ReferenceEquals(previous.localPlayer, current.localPlayer)
                && previous.host.Equals(current.host) && ReferenceEquals(previous.hostPeer, current.hostPeer)
                && previous.hostGeneration == current.hostGeneration && previous.hostBinding == current.hostBinding
                && previous.hostParticipant == current.hostParticipant
                && previous.hostTransportBinding == current.hostTransportBinding
                && previous.hostTransportParticipant == current.hostTransportParticipant
                && ReferenceEquals(previous.hostIdentity, current.hostIdentity)
                && previous.hostIdentityGeneration == current.hostIdentityGeneration
                && ReferenceEquals(previous.owner, current.owner) && previous.ownerHandle.Equals(current.ownerHandle)
                && ReferenceEquals(previous.ownerIdentity, current.ownerIdentity)
                && previous.ownerIdentityHandle.Equals(current.ownerIdentityHandle)
                && previous.ownerIdentityGeneration == current.ownerIdentityGeneration
                && previous.ownerSlot == current.ownerSlot && previous.ownerBinding == current.ownerBinding
                && previous.ownerGeneration == current.ownerGeneration && previous.ownerParticipant == current.ownerParticipant;
        }

        private void RestoreShrineSettlements()
        {
            if (!IsClient || retiredShrineSettlements.Count == 0
                || shrineNativeInvocation != null || shrineTransactionsTail.shrineConversationStep != null) return;
            ShrineLease lease = CaptureShrineLease(null);
            if (!ShrineLeaseCurrent(lease)) return;
            List<PendingShrineInteraction> snapshot = new List<PendingShrineInteraction>(retiredShrineSettlements.Values);
            foreach (PendingShrineInteraction original in snapshot)
            {
                if (original.conversation != null || original.admitting
                    || !ShrineSettlementIdentityCurrent(original.lease, lease)
                    || pendingShrineUses.ContainsKey(original.txn)) continue;
                PendingShrineInteraction current;
                if (!retiredShrineSettlements.TryGetValue(original.txn, out current)
                    || !ReferenceEquals(current, original)) continue;
                PendingShrineInteraction restored = original.CopyForSettlement(lease);
                retiredShrineSettlements.Remove(original.txn);
                pendingShrineUses.Add(restored.txn, restored);
                RequestShrineOutcome(restored);
            }
        }

        private bool RenewShrineAuthorityTransaction(ShrineAuthorityTransaction transaction, ShrineLease lease)
        {
            if (ShrineLeaseCurrent(transaction.lease)) return true;
            if (!ShrineSettlementIdentityCurrent(transaction.lease, lease)) return false;
            transaction.lease = lease;
            return true;
        }

        private static int ShrineTotalUses(Component shrine)
        {
            return shrine is AdvancedShrineController && AdvancedTotalUseCountField != null
                ? (int)AdvancedTotalUseCountField.GetValue(shrine) : 0;
        }

        private void HoldShrineConversation(Component shrine, PendingShrineInteraction pending)
        {
            ShrineConversationStep step = shrineTransactionsTail.shrineConversationStep;
            if (step == null || step.suppressed || !ReferenceEquals(step.shrine, shrine)) return;
            step.suppressed = true;
            step.uses = ShrineUseCountOf(shrine);
            step.total = ShrineTotalUses(shrine);
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            step.reusable = advanced != null && advanced.CanBeReused;
            step.pending = pending;
            if (pending == null) return;
            step.releaseExtra = pending.conversationHeld;
            if (step.releaseExtra) return;
            pending.conversationHeld = true;
            pending.heldUses = step.uses;
            pending.heldTotal = step.total;
            pending.heldReusable = step.reusable;
            pending.conversation = step;
        }

        private void FinishShrineConversationStep(ShrineConversationStep step)
        {
            if (!step.suppressed || step.shrine == null || !ShrineNativeContextCurrent(step.lease)) return;
            try
            {
                // Only the continuation of a skipped effect is undone. Native costs and RNG are never replayed here.
                SetShrineUseCount(step.shrine, step.uses);
                AdvancedShrineController advanced = step.shrine as AdvancedShrineController;
                if (advanced != null)
                {
                    if (AdvancedTotalUseCountField != null) AdvancedTotalUseCountField.SetValue(advanced, step.total);
                    advanced.CanBeReused = step.reusable;
                }
                PendingShrineInteraction pending = step.pending;
                if (pending != null && !step.releaseExtra) pending.conversation = null;
                if (step.releaseExtra || pending == null) ReleaseShrineConversationLock(step.shrine);
                else if (!PendingShrineCurrent(pending) || pending.cancelled || pending.lockReleased)
                {
                    pending.lockReleased = false;
                    RollbackLocalShrine(pending);
                }
            }
            catch (Exception error) { LogBoth("Shrine conversation restore failed: " + error.Message); }
        }

        private void ReleaseShrineConversationLock(Component shrine)
        {
            int uses = ShrineUseCountOf(shrine);
            if (uses > 0) SetShrineUseCount(shrine, uses - 1);
            if (ShrineUseCountOf(shrine) != 0) return;
            ShrineController simple = shrine as ShrineController;
            if (simple != null && ShrineParentRoomField != null)
            {
                RoomHandler room = ShrineParentRoomField.GetValue(simple) as RoomHandler;
                if (room != null) room.RegisterInteractable(simple);
            }
            ChallengeShrineController challenge = shrine as ChallengeShrineController;
            if (challenge != null && ChallengeParentRoomField != null)
            {
                RoomHandler room = ChallengeParentRoomField.GetValue(challenge) as RoomHandler;
                if (room != null) room.RegisterInteractable(challenge);
            }
        }

        private bool ShrineHeldStateCurrent(PendingShrineInteraction pending)
        {
            if (!pending.conversationHeld) return true;
            AdvancedShrineController advanced = pending.shrine as AdvancedShrineController;
            return pending.conversation == null && ShrineUseCountOf(pending.shrine) == pending.heldUses
                && ShrineTotalUses(pending.shrine) == pending.heldTotal
                && (advanced == null || advanced.CanBeReused == pending.heldReusable);
        }

        private void AdvanceDeferredShrineConversation(PendingShrineInteraction pending)
        {
            if (!pending.conversationHeld || !PendingShrineCurrent(pending)) return;
            AdvancedShrineController advanced = pending.shrine as AdvancedShrineController;
            if (advanced != null)
            {
                if (AdvancedTotalUseCountField == null) throw new InvalidOperationException("Shrine total-use field unavailable");
                int total = ShrineTotalUses(advanced) + 1;
                AdvancedTotalUseCountField.SetValue(advanced, total);
                if (advanced.IsLegendaryHeroShrine && total >= 2) advanced.CanBeReused = false;
                if (advanced.CanBeReused) InvokeShrineReuse(advanced);
            }
            else if (pending.shrine is BeholsterShrineController)
                InvokeShrineReuse(pending.shrine);
        }

        private static void InvokeShrineReuse(Component shrine)
        {
            MethodInfo reset = AccessTools.Method(shrine.GetType(), "ResetForReuse", Type.EmptyTypes);
            if (reset == null) throw new InvalidOperationException("Shrine reuse method unavailable");
            reset.Invoke(shrine, null);
        }

        private bool GateShrineTransaction(Component shrine, PlayerController player, bool blank, out object state)
        {
            state = null;
            ShrineNativeInvocation active = shrineNativeInvocation;
            if (active != null)
            {
                if (active.allowEntry && ReferenceEquals(active.shrine, shrine)
                    && ReferenceEquals(active.player, player) && ShrineLeaseCurrent(active.lease))
                {
                    active.allowEntry = false;
                    return true;
                }
                HoldShrineConversation(shrine, null);
                return false;
            }
            if (!ShrineAuthorityOn()) return true;
            TrackShrineFloor();
            InitializeBeholsterRecipe();
            ShrineKind kind = blank ? ShrineKind.Blank : ShrineRules.Classify(ShrineMarkersOf(shrine));
            if (!ShrineRules.RuleOf(kind).hostAuthority) return true;
            if (IsClient)
            {
                bool requested = blank ? RequestBlankShrineRoll((AdvancedShrineController)shrine)
                    : RequestShrineConsumption(shrine, player, kind);
                PendingShrineInteraction pending = null;
                if (requested)
                    foreach (PendingShrineInteraction item in pendingShrineUses.Values)
                        if (ReferenceEquals(item.shrine, shrine) && !item.cancelled) { pending = item; break; }
                HoldShrineConversation(shrine, pending);
                return false;
            }
            ShrineLease lease = CaptureShrineLease(null);
            int id = ShrineIdOf(shrine);
            uint txn = NextShrineTxn();
            if (!ShrineLeaseCurrent(lease) || player == null || id <= 0 || txn == 0
                || shrineTransactions.Count >= ShrineUseLedger.MaxVerdicts)
            {
                HoldShrineConversation(shrine, null);
                return false;
            }
            ShrineUseRequest request = MakeShrineReservation(shrine, kind, id, txn, 0, lease.localBinding, blank,
                kind == ShrineKind.Beholster ? BeholsterDonationSlot(shrine, player) : 0);
            request.gateFailed = kind == ShrineKind.Beholster && request.donationSlot == 0;
            request.inRange = true;
            ShrineDecision decision = shrineLedger.Decide(request, Time.unscaledTime);
            if (decision.verdict != ShrineVerdict.Reserved || decision.duplicate)
            {
                HoldShrineConversation(shrine, null);
                return false;
            }
            ShrineAuthorityTransaction transaction = new ShrineAuthorityTransaction { request = request,
                lease = lease, shrine = shrine, player = player, nativeAttempted = true };
            shrineTransactions.Add(ShrineUseLedger.KeyOf(request), transaction);
            ShrineNativeInvocation invocation = BeginShrineNative(shrine, player, lease, transaction, false,
                blank || request.worldObjectBenefit, decision.donationMask);
            state = invocation;
            return true;
        }

        private ShrineUseRequest MakeShrineReservation(Component shrine, ShrineKind kind, int id, uint txn,
            int slot, uint binding, bool blank, int donation)
        {
            ShrineRule rule = ShrineRules.RuleOf(kind);
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            bool reusable = shrine != null && (advanced != null ? advanced.CanBeReused : rule.reusable);
            if (advanced != null && advanced.IsLegendaryHeroShrine && shrineLedger.UseCountOf(id) >= 1) reusable = false;
            return new ShrineUseRequest { shrineId = id, txn = txn, requesterSlot = slot, requesterBinding = binding,
                kind = ShrineUseKind.Consumption, known = shrine != null && rule.hostAuthority,
                reusable = reusable, worldObjectBenefit = rule.worldObjectBenefit, hostRoll = blank, donationSlot = donation };
        }

        private ShrineNativeInvocation BeginShrineNative(Component shrine, PlayerController player, ShrineLease lease,
            ShrineAuthorityTransaction transaction, bool allowEntry, bool capture, byte donationMask = 0)
        {
            ShrineNativeInvocation invocation = new ShrineNativeInvocation { plugin = this, shrine = shrine,
                player = player, lease = lease, transaction = transaction, allowEntry = allowEntry,
                usesAtEntry = ShrineUseCountOf(shrine) };
            if (shrine is BeholsterShrineController)
                invocation.donationMask = (byte)(donationMask | (1 << (BeholsterDonationSlot(shrine, player) - 1)));
            shrineNativeInvocation = invocation;
            replayingShrine = allowEntry;
            capturedShrineOutcome = ShrineOutcome.None;
            capturedShrineCell = IntVector2.Zero;
            capturingShrineOutcome = capture;
            return invocation;
        }

        private void EndShrineNative(ShrineNativeInvocation invocation)
        {
            if (!ReferenceEquals(shrineNativeInvocation, invocation)) return;
            shrineNativeInvocation = null;
            replayingShrine = false;
            capturingShrineOutcome = false;
            capturedShrineOutcome = ShrineOutcome.None;
            capturedShrineCell = IntVector2.Zero;
        }

        private void FinishShrineNative(ShrineNativeInvocation invocation, Exception error)
        {
            if (invocation.finished) return;
            invocation.finished = true;
            ShrineOutcome outcome = capturedShrineOutcome;
            IntVector2 cell = capturedShrineCell;
            capturingShrineOutcome = false;
            try
            {
                ShrineAuthorityTransaction transaction = invocation.transaction;
                if (transaction == null) return;
                transaction.failed = error != null || invocation.failed || !ShrineLeaseCurrent(invocation.lease);
                if (!ShrineLeaseCurrent(invocation.lease)) return;
                ShrineUseRequest completion = transaction.request;
                completion.kind = transaction.failed ? ShrineUseKind.Failure
                    : ShrineNativePaymentRejected(invocation) ? ShrineUseKind.Cancel : ShrineUseKind.OutcomeRequest;
                completion.outcome = outcome;
                completion.cellX = cell.x; completion.cellY = cell.y;
                ShrineDecision decision = shrineLedger.Decide(completion);
                if (decision.verdict == ShrineVerdict.Granted)
                {
                    transaction.nativeSucceeded = true;
                    transaction.outcome = outcome; transaction.cell = cell;
                    shrineEffectsRun++;
                }
                PublishShrineDecision(transaction, decision, new PeerHandle(), false);
            }
            finally { EndShrineNative(invocation); }
        }

        private static bool ShrineNativePaymentRejected(ShrineNativeInvocation invocation)
        {
            ShrineController simple = invocation.shrine as ShrineController;
            return invocation.costRejected || (simple != null && simple.takesCurrentGun
                && ShrineUseCountOf(simple) < invocation.usesAtEntry);
        }

        private bool InvokeReservedShrineNative(Component shrine, PlayerController player, ShrineLease lease,
            bool blank, bool capture, out ShrineOutcome outcome, out IntVector2 cell, out bool costRejected,
            byte donationMask = 0)
        {
            outcome = ShrineOutcome.None; cell = IntVector2.Zero; costRejected = false;
            if (shrineNativeInvocation != null || shrine == null || player == null || !ShrineLeaseCurrent(lease)) return false;
            MethodInfo effect = AccessTools.Method(shrine.GetType(), blank ? "OnBlank" : "DoShrineEffect",
                blank ? Type.EmptyTypes : new Type[] { typeof(PlayerController) });
            if (effect == null) return false;
            ShrineNativeInvocation invocation = BeginShrineNative(shrine, player, lease, null, true, capture, donationMask);
            try
            {
                effect.Invoke(shrine, blank ? null : new object[] { player });
                outcome = capturedShrineOutcome; cell = capturedShrineCell;
                costRejected = ShrineNativePaymentRejected(invocation);
                return !invocation.allowEntry && !invocation.failed && ShrineLeaseCurrent(lease);
            }
            catch (Exception error)
            {
                LogBoth("Shrine native execution quarantined: " + error.Message);
                return false;
            }
            finally { EndShrineNative(invocation); }
        }

        private List<ShrineDeliveryTarget> CaptureShrineAudience()
        {
            List<ShrineDeliveryTarget> targets = new List<ShrineDeliveryTarget>();
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                Peer identity;
                if (peer.assignedSlot <= 0 || peer.assignedSlot >= ShrineRules.MaxSlots
                    || !pair.Key.Equals(peer.handle) || !remotePlayers.TryGetValue(peer.assignedSlot, out identity)
                    || identity.assignedSlot != peer.assignedSlot || !identity.handle.Equals(peer.handle)
                    || identity.participantId != peer.participantId
                    || !RemoteIdentityAdmitted(peer.assignedSlot, peer.originBinding, identity))
                    continue;
                targets.Add(new ShrineDeliveryTarget { peer = peer, identity = identity, handle = pair.Key,
                    identityHandle = identity.handle, identityGeneration = identity.connectionGeneration, slot = peer.assignedSlot,
                    binding = peer.originBinding, generation = peer.connectionGeneration, participant = peer.participantId,
                    due = Time.unscaledTime, lastAttempt = Time.unscaledTime });
                if (targets.Count == ShrineRules.MaxSlots - 1) break;
            }
            return targets;
        }

        private bool ShrineDeliveryTargetCurrent(ShrineDeliveryTarget target)
        {
            Peer current;
            return !target.retired && target.peer != null && target.handle.Equals(target.peer.handle)
                && target.peer.assignedSlot == target.slot && target.peer.originBinding == target.binding
                && target.peer.connectionGeneration == target.generation && target.peer.participantId == target.participant
                && peers.TryGetValue(target.handle, out current) && ReferenceEquals(current, target.peer)
                && remotePlayers.TryGetValue(target.slot, out current) && ReferenceEquals(current, target.identity)
                && current.assignedSlot == target.slot && current.handle.Equals(target.identityHandle)
                && current.originBinding == target.binding && current.participantId == target.participant
                && current.connectionGeneration == target.identityGeneration
                && RemoteIdentityAdmitted(target.slot, target.binding, current);
        }

        private bool ShrineDeliveryCurrent(ShrineDelivery delivery)
        {
            ShrineDelivery current;
            if (!shrineDeliveries.TryGetValue(delivery.key, out current) || !ReferenceEquals(current, delivery)) return false;
            if (ShrineLeaseCurrent(delivery.lease)) return true;
            ShrineLease renewed = CaptureShrineLease(delivery.lease.owner);
            if (!ShrineSettlementIdentityCurrent(delivery.lease, renewed)) return false;
            delivery.lease = renewed;
            return true;
        }

        private void RetainShrineDelivery(ShrineTransactionKey key, ShrineLease lease, byte[] state, byte[] outcome,
            PeerHandle source, bool repeat)
        {
            ShrineDelivery delivery;
            if (shrineDeliveries.TryGetValue(key, out delivery))
            {
                if (!ShrineDeliveryCurrent(delivery)) return;
                if (repeat)
                {
                    if (key.shrineId == 0) delivery.state = state;
                    delivery.targets = CaptureShrineAudience();
                    delivery.cursor = 0;
                }
                else
                    foreach (ShrineDeliveryTarget target in delivery.targets)
                        if (source.Equals(target.handle) && !target.stateSent)
                            target.due = Math.Min(target.due, Time.unscaledTime);
                return;
            }
            if (shrineDeliveries.Count >= ShrineUseLedger.MaxVerdicts * 2) return;
            delivery = new ShrineDelivery { key = key, lease = lease, state = state, outcome = outcome,
                targets = CaptureShrineAudience(), repeat = repeat };
            shrineDeliveries.Add(key, delivery);
            shrineDeliveryOrder.Add(delivery);
        }

        private void FlushShrineDeliveries()
        {
            if (shrineTransactionsTail.shrineDeliveryActive || IsClient || !hosting || !TransportReady) return;
            shrineTransactionsTail.shrineDeliveryActive = true;
            int budget = shrineTickActive || shrineHostTickActive ? shrineDeliveryBudget : ShrineDeliverySendsPerTick;
            try
            {
                int scans = Math.Min(ShrineDeliveryScanBudget, shrineDeliveryOrder.Count + ShrineDeliverySendsPerTick);
                while (budget > 0 && scans-- > 0 && shrineDeliveryOrder.Count > 0)
                {
                    if (shrineTransactionsTail.shrineDeliveryCursor >= shrineDeliveryOrder.Count) shrineTransactionsTail.shrineDeliveryCursor = 0;
                    ShrineDelivery delivery = shrineDeliveryOrder[shrineTransactionsTail.shrineDeliveryCursor++];
                    if (!ShrineDeliveryCurrent(delivery)) continue;
                    float now = Time.unscaledTime;
                    ShrineDeliveryTarget target = null;
                    for (int i = 0; i < delivery.targets.Count; i++)
                    {
                        if (delivery.cursor >= delivery.targets.Count) delivery.cursor = 0;
                        ShrineDeliveryTarget candidate = delivery.targets[delivery.cursor++];
                        if (!ShrineDeliveryTargetCurrent(candidate)) { candidate.retired = true; continue; }
                        if (candidate.peer.recoveryRequired || candidate.peer.transportRecoveryPending) continue;
                        if (now < candidate.lastAttempt) candidate.due = now;
                        if (now < candidate.due) continue;
                        target = candidate;
                        break;
                    }
                    if (target == null) continue;
                    bool relay = target.stateSent && delivery.outcome != null;
                    budget--;
                    target.lastAttempt = now;
                    target.due = now + ShrineRequestRetryInterval;
                    SendResult result = SendResult.Failed;
                    try { result = TrySendWorldPacketToPeer(relay ? delivery.outcome : delivery.state, target.handle); }
                    catch (Exception error) { LogBoth("Shrine committed delivery deferred: " + error.Message); }
                    if (!ShrineDeliveryCurrent(delivery)) break;
                    if (!ShrineDeliveryTargetCurrent(target)) { target.retired = true; continue; }
                    if (result != SendResult.Sent) continue;
                    if (relay) shrineRelaysSent++; else shrineStateBroadcasts++;
                    if (!relay && delivery.outcome != null)
                    {
                        target.stateSent = true;
                        target.due = now;
                    }
                    else
                    {
                        // SDK acceptance is not a remote application receipt, including on the UDP adapter.
                        target.stateSent = false;
                        target.due = now + ShrineStateRepeatSeconds;
                    }
                }
            }
            finally
            {
                if (shrineTickActive || shrineHostTickActive) shrineDeliveryBudget = budget;
                shrineTransactionsTail.shrineDeliveryActive = false;
            }
        }

        private void PublishShrineDecision(ShrineAuthorityTransaction transaction, ShrineDecision decision,
            PeerHandle source, bool applyNativeState)
        {
            ShrineLease lease = transaction.lease;
            if (!ShrineLeaseCurrent(lease)) return;
            ShrineUseRequest request = transaction.request;
            byte[] state = ShrineRules.BuildState(ProtocolRevision, 0, request.shrineId, decision.verdict,
                request.txn, (byte)request.requesterSlot, decision.stateFlags, request.requesterBinding,
                decision.donationMask, decision.donationRevision, decision.donationCompletedRevision);
            if (request.donationSlot != 0 && decision.verdict == ShrineVerdict.Granted)
                beholsterVisualsDirty = true;
            shrineRequestsAnswered++;
            if (decision.verdict != ShrineVerdict.Granted)
            {
                if (source.IsValid)
                {
                    if (shrineTickActive || shrineHostTickActive)
                    {
                        if (shrineDeliveryBudget <= 0) return;
                        shrineDeliveryBudget--;
                    }
                    try { TrySendWorldPacketToPeer(state, source); }
                    catch (Exception error) { LogBoth("Shrine decision delivery deferred: " + error.Message); }
                }
                return;
            }
            ShrineTransactionKey key = ShrineUseLedger.KeyOf(request);
            ShrineAcceptedState accepted;
            if (!acceptedShrineStates.TryGetValue(key, out accepted))
            {
                if (acceptedShrineStates.Count >= ShrineUseLedger.MaxVerdicts) return;
                accepted = NewShrineAcceptedState(key, decision.stateFlags, lease, decision.verdict);
                accepted.donationEvent = true;
                accepted.donationRevision = decision.donationRevision;
                acceptedShrineStates.Add(key, accepted);
            }
            if (accepted.flags != decision.stateFlags) return;
            if (applyNativeState)
            {
                EnqueueShrineReplay(key, decision.stateFlags, false, IntVector2.Zero, ShrineOutcome.None, lease);
            }
            else
            {
                accepted.stateAttempted = accepted.stateDone = true;
                if (request.donationSlot != 0 && (decision.stateFlags & ShrineRules.StateFlagSpent) != 0)
                    shrineTransactionsTail.appliedSpentShrineStates[request.shrineId] = accepted;
            }
            if (transaction.outcome != ShrineOutcome.None)
                EnqueueShrineReplay(key, decision.stateFlags, true, transaction.cell, transaction.outcome, lease);
            // Persist local replay and the original audience before any transport callback can retire this context.
            RetainShrineDelivery(key, lease, state, null, source, false);
            FlushShrineDeliveries();
        }

        private bool TryShrineHostLease(out ShrineLease lease)
        {
            lease = CaptureShrineLease(null);
            return IsClient && ShrineLeaseCurrent(lease) && lease.hostPeer != null
                && currentEnvelopeBinding == lease.hostBinding;
        }

        private bool ShrineResultOwnerCurrent(int slot, uint binding)
        {
            if (slot == mySlot) return binding == LocalOriginBinding();
            Peer owner;
            return remotePlayers.TryGetValue(slot, out owner) && RemoteIdentityAdmitted(slot, binding, owner);
        }

        private bool TryAcceptedShrineState(ShrineTransactionKey key, out ShrineAcceptedState accepted)
        {
            return key.txn == ShrineRepeatTxn ? repeatedShrineStates.TryGetValue(key.shrineId, out accepted)
                : acceptedShrineStates.TryGetValue(key, out accepted);
        }

        private ShrineAcceptedState NewShrineAcceptedState(ShrineTransactionKey key, byte flags, ShrineLease lease, ShrineVerdict verdict)
        {
            Component shrine = null;
            PendingShrineInteraction pending;
            ShrineAuthorityTransaction transaction;
            if (pendingShrineUses.TryGetValue(key.txn, out pending) && pending.shrineId == key.shrineId
                && pending.lease.localSlot == key.slot && pending.lease.localBinding == key.binding)
                shrine = pending.shrine;
            else if (shrineTransactions.TryGetValue(key, out transaction)) shrine = transaction.shrine;
            else shrine = FindShrine(key.shrineId);
            ShrineAcceptedState accepted = new ShrineAcceptedState { key = key, flags = flags, shrine = shrine,
                lease = lease, verdict = verdict, targetBound = !ReferenceEquals(shrine, null) };
            shrineTransactionsTail.retainedShrineReplayStates.Add(accepted);
            return accepted;
        }

        private ShrineReplayEntry RenewShrineReplay(ShrineReplayEntry entry)
        {
            if (!ShrineReplayDue(entry)) return entry;
            if (ShrineLeaseCurrent(entry.lease)) return entry;
            ShrineLease renewed = CaptureShrineLease(entry.lease.owner);
            if (!ShrineSettlementIdentityCurrent(entry.lease, renewed)) return entry;
            ShrineReplayEntry copy = entry.CopyForReplay(renewed);
            if (entry.spawn) entry.accepted.outcomeReplay = copy; else entry.accepted.stateReplay = copy;
            return copy;
        }

        private void QueueShrineReplay(ShrineReplayEntry entry)
        {
            if (!ShrineReplayDue(entry) || entry.queued
                || !ShrineLeaseCurrent(entry.lease) || pendingShrineReplays.Count >= ShrineReplayCapacity) return;
            entry.queued = true;
            pendingShrineReplays.Add(entry);
            shrineReplaysDeferred++;
        }

        private static bool ShrineReplayDue(ShrineReplayEntry entry)
        {
            return entry != null && !entry.attempted && !entry.done && !entry.failed
                && Time.unscaledTime >= entry.nextAttemptAt && Time.unscaledTime - entry.queuedAt < ShrineReplayLifetime;
        }

        private static ShrineReplayEntry ReopenShrineReplay(ShrineReplayEntry entry)
        {
            if (!entry.attempted && !entry.done && !entry.failed && Time.unscaledTime - entry.queuedAt >= ShrineReplayLifetime)
            {
                entry.queuedAt = Time.unscaledTime;
                entry.nextAttemptAt = entry.retryDelay = 0f;
            }
            return entry;
        }

        private void RefillShrineReplays()
        {
            int scans = Math.Min(ShrineReplayCapacity, shrineTransactionsTail.retainedShrineReplayStates.Count);
            while (scans-- > 0 && pendingShrineReplays.Count < ShrineReplayCapacity)
            {
                if (shrineTransactionsTail.shrineReplayRefillCursor >= shrineTransactionsTail.retainedShrineReplayStates.Count) shrineTransactionsTail.shrineReplayRefillCursor = 0;
                ShrineAcceptedState accepted = shrineTransactionsTail.retainedShrineReplayStates[shrineTransactionsTail.shrineReplayRefillCursor++];
                QueueShrineReplay(RenewShrineReplay(accepted.stateReplay));
                QueueShrineReplay(RenewShrineReplay(accepted.outcomeReplay));
            }
        }

        private bool ShrineReplayTargetCurrent(ShrineReplayEntry entry)
        {
            ShrineAcceptedState accepted = entry.accepted;
            if (accepted == null || !ShrineLeaseCurrent(entry.lease)) return false;
            if (!accepted.targetBound)
            {
                accepted.shrine = FindShrine(entry.shrineId);
                accepted.targetBound = !ReferenceEquals(accepted.shrine, null);
            }
            return accepted.shrine != null && ShrineIdOf(accepted.shrine) == entry.shrineId;
        }

        private bool ApplyShrineStateReplay(ShrineReplayEntry entry)
        {
            ShrineAcceptedState accepted = entry.accepted;
            if (!ShrineReplayTargetCurrent(entry) || shrineNativeInvocation != null) return false;
            if (entry.attempted) return entry.done;
            PendingShrineInteraction pending;
            if (pendingShrineUses.TryGetValue(entry.key.txn, out pending) && pending.shrineId == entry.key.shrineId
                && pending.lease.localSlot == entry.key.slot && pending.lease.localBinding == entry.key.binding
                && !pending.effectDone && !pending.cancelled && !pending.failed) return false;
            if (ShrineRules.StateDonationSlotOf(entry.stateFlags) != 0 && !GameStatsManager.HasInstance) return false;
            if (!accepted.stateAttempted && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0)
            {
                ShrineAcceptedState previous;
                if (shrineTransactionsTail.appliedSpentShrineStates.TryGetValue(entry.shrineId, out previous))
                {
                    if (!ReferenceEquals(previous.shrine, accepted.shrine)
                        || ShrineRules.StateDonationSlotOf(previous.flags) != ShrineRules.StateDonationSlotOf(accepted.flags))
                    {
                        accepted.stateFailed = entry.failed = true;
                        return false;
                    }
                    accepted.stateAttempted = true;
                    accepted.stateDone = previous.stateDone;
                    accepted.stateFailed = !accepted.stateDone;
                }
                else if (!(accepted.shrine is BeholsterShrineController) || accepted.donationEvent)
                    shrineTransactionsTail.appliedSpentShrineStates.Add(entry.shrineId, accepted);
            }
            if (!accepted.stateAttempted)
            {
                accepted.stateAttempted = true;
                bool mirrorDonation = accepted.donationEvent && (entry.key.slot != entry.lease.localSlot
                    || entry.key.binding != entry.lease.localBinding);
                if ((entry.stateFlags & ShrineRules.StateFlagSpent) == 0
                    && (shrineTransactionsTail.appliedSpentShrineStates.ContainsKey(entry.shrineId)
                        || repeatedShrineStates.ContainsKey(entry.shrineId)
                        || (shrineLedger.beholsterCompletedRevision != 0
                            && accepted.donationRevision <= shrineLedger.beholsterCompletedRevision))) mirrorDonation = false;
                accepted.stateDone = ApplyShrineConsumedLocally(entry.shrineId, entry.stateFlags, accepted.shrine,
                    entry.lease, mirrorDonation);
                accepted.stateFailed = !accepted.stateDone;
            }
            if (!accepted.stateDone)
            {
                entry.attempted = true;
                return false;
            }
            AdvancedShrineController advanced = accepted.shrine as AdvancedShrineController;
            bool remoteGrantedGlassPrayer = advanced != null && advanced.IsGlassShrine
                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;
            if (!accepted.stateFeedbackAttempted)
            {
                accepted.stateFeedbackAttempted = true;
                if (accepted.stateDone && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0)
                {
                    if (advanced != null && advanced.IsGlassShrine && advanced.ShattersOnUse)
                    {
                        advanced.ShatterSpriteDisable.renderer.enabled = false;
                        if (accepted.verdict == ShrineVerdict.Granted && !advanced.ShatterSystem.activeSelf)
                        {
                            advanced.ShatterSystem.SetActive(true);
                            advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();
                        }
                    }
                }
                if (remoteGrantedGlassPrayer)
                {
                    AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);
                    AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", advanced.gameObject);
                    AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);
                }
            }
            bool remoteGrantedAmmoPrayer = advanced != null
                && ShrineRules.Classify(ShrineMarkersOf(advanced)) == ShrineKind.Ammo
                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;
            if (remoteGrantedAmmoPrayer && !accepted.ammoAcceptAttempted)
            {
                entry.attempted = accepted.ammoAcceptAttempted = true;
                AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);
                entry.attempted = false;
            }
            ShrineKind kind = ShrineRules.Classify(ShrineMarkersOf(advanced));
            bool remoteGrantedReusablePrayer = advanced != null && (kind == ShrineKind.Peace || kind == ShrineKind.YV)
                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;
            if (remoteGrantedReusablePrayer && !accepted.reusableShrineAcceptAttempted)
            {
                entry.attempted = accepted.reusableShrineAcceptAttempted = true;
                AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);
                entry.attempted = false;
            }
            if (advanced != null && advanced.IncrementMoneyCostEachUse
                && accepted.verdict == ShrineVerdict.Granted
                && entry.key.slot != entry.lease.localSlot
                && !accepted.reusableCostIncremented)
            {
                accepted.reusableCostIncremented = true;
                if (advanced.Costs != null)
                {
                    for (int j = 0; j < advanced.Costs.Count; j++)
                    {
                        if (advanced.Costs[j] != null && advanced.Costs[j].costType == ShrineCost.CostType.MONEY)
                            advanced.Costs[j].cost += advanced.IncrementMoneyCostAmount;
                    }
                }
            }
            bool remoteGrantedStandardPrayer = advanced != null && (kind == ShrineKind.Blood || kind == ShrineKind.Cleanse
                || kind == ShrineKind.Junk || kind == ShrineKind.Companion || kind == ShrineKind.FallenAngel)
                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;
            if (remoteGrantedStandardPrayer && !accepted.standardShrineAcceptAttempted)
            {
                entry.attempted = accepted.standardShrineAcceptAttempted = true;
                AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);
                entry.attempted = false;
            }
            if ((remoteGrantedGlassPrayer || remoteGrantedAmmoPrayer || remoteGrantedReusablePrayer || remoteGrantedStandardPrayer) && advanced.onPlayerVFX != null)
            {
                GameObject ghost;
                if (!ghosts.TryGetValue(entry.key.slot, out ghost) || ghost == null) return false;
                tk2dBaseSprite body = BodySpriteFor(entry.key.slot, ghost);
                if (body == null) return false;
                entry.attempted = true;
                GameObject effect = SpawnManager.SpawnVFX(advanced.onPlayerVFX);
                tk2dBaseSprite sprite = effect.GetComponent<tk2dBaseSprite>();
                sprite.PlaceAtPositionByAnchor(body.WorldCenter.ToVector3ZUp() + advanced.playerVFXOffset,
                    tk2dBaseSprite.Anchor.MiddleCenter);
                effect.transform.parent = ghost.transform;
                sprite.HeightOffGround = 0.2f;
                body.AttachRenderer(sprite);
                sprite.transform.localPosition = sprite.transform.localPosition.QuantizeFloor(0.0625f);
            }
            entry.attempted = true;
            return true;
        }
    }
}
