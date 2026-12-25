using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;
using HarmonyLib;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.ShrineTransactionPort;
using ShrineLease = EtgMultiplayer.EtgMultiplayerPlugin.ShrineLease;
using ShrineAcceptedState = EtgMultiplayer.EtgMultiplayerPlugin.ShrineAcceptedState;
using ShrineDeliveryTarget = EtgMultiplayer.EtgMultiplayerPlugin.ShrineDeliveryTarget;
using ShrineDelivery = EtgMultiplayer.EtgMultiplayerPlugin.ShrineDelivery;
using ShrineAuthorityTransaction = EtgMultiplayer.EtgMultiplayerPlugin.ShrineAuthorityTransaction;
using ShrineNativeInvocation = EtgMultiplayer.EtgMultiplayerPlugin.ShrineNativeInvocation;
using ShrineConversationStep = EtgMultiplayer.EtgMultiplayerPlugin.ShrineConversationStep;
using PendingShrineInteraction = EtgMultiplayer.EtgMultiplayerPlugin.PendingShrineInteraction;
using ShrineReplayEntry = EtgMultiplayer.EtgMultiplayerPlugin.ShrineReplayEntry;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;

namespace EtgMultiplayer
{
    internal sealed class ShrineTransactionCoordinator
    {
        private object shrineLifetime = new object();
        internal ShrineLease shrineContext;
        internal ShrineNativeInvocation shrineNativeInvocation;
        internal bool shrineTickActive, shrineHostTickActive, shrineDeferredActive, shrineReplayActive;
        internal readonly Dictionary<ShrineTransactionKey, ShrineAcceptedState> acceptedShrineStates =
            new Dictionary<ShrineTransactionKey, ShrineAcceptedState>();
        internal readonly Dictionary<int, ShrineAcceptedState> repeatedShrineStates = new Dictionary<int, ShrineAcceptedState>();

        internal readonly Dictionary<ShrineTransactionKey, ShrineDelivery> shrineDeliveries =
            new Dictionary<ShrineTransactionKey, ShrineDelivery>();
        private readonly List<ShrineDelivery> shrineDeliveryOrder = new List<ShrineDelivery>();
        internal readonly Dictionary<uint, PendingShrineInteraction> retiredShrineSettlements =
            new Dictionary<uint, PendingShrineInteraction>();

        internal ShrineLease CaptureShrineLease(Port port, Peer owner)
        {
            Peer hostPeer = null, hostIdentity = null, ownerIdentity = null;
            if (port.IsClient)
            {
                port.peers.TryGetValue(port.manualPeer, out hostPeer);
                port.remotePlayers.TryGetValue(0, out hostIdentity);
            }
            if (owner != null) port.remotePlayers.TryGetValue(owner.assignedSlot, out ownerIdentity);
            return new ShrineLease { lifetime = shrineLifetime, client = port.IsClient, started = port.sessionStarted,
                enabled = Port.ShrineAuthorityEnabled, hosting = port.hosting, transportReady = port.TransportReady,
                recoveryBlocked = port.ClientRecoveryBlocked, floor = port.IsClient ? port.myFloor : port.hostFloorCounter,
                localSlot = port.IsClient ? port.mySlot : 0, localBinding = port.LocalOriginBinding(), epoch = port.sessionEpoch,
                localParticipant = port.participantId,
                localPlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null,
                wire = port.wireSessionId, host = port.manualPeer, hostPeer = hostPeer, hostIdentity = hostIdentity,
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
                checkpoint = port.checkpointGenerationContext };
        }

        internal bool ShrineNativeContextCurrent(Port port, ShrineLease lease)
        {
            return lease != null && lease.client == port.IsClient && lease.wire == port.wireSessionId
                && lease.epoch == port.sessionEpoch && lease.floor == (port.IsClient ? port.myFloor : port.hostFloorCounter)
                && ReferenceEquals(lease.dungeon, GameManager.HasInstance ? GameManager.Instance.Dungeon : null)
                && ReferenceEquals(lease.checkpoint, port.checkpointGenerationContext);
        }

        internal bool ShrineLeaseCurrent(Port port, ShrineLease lease)
        {
            if (!port.ShrineAuthorityOn() || port.wireSessionId == Guid.Empty || port.sessionEpoch == 0
                || !ShrineNativeContextCurrent(port, lease) || !ReferenceEquals(lease.lifetime, shrineLifetime)
                || !lease.enabled || !lease.started || lease.hosting != port.hosting
                || lease.localBinding == 0 || lease.localBinding != port.LocalOriginBinding()
                || lease.localParticipant != port.participantId
                || !ReferenceEquals(lease.localPlayer, GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null)
                || lease.localSlot != (port.IsClient ? port.mySlot : 0) || (!port.IsClient && !port.hosting)) return false;
            Peer current;
            if (port.IsClient && (!port.TransportReady || port.ClientRecoveryBlocked || !lease.host.Equals(port.manualPeer)
                || lease.hostPeer == null || !port.peers.TryGetValue(lease.host, out current)
                || !ReferenceEquals(current, lease.hostPeer) || current.assignedSlot != 0
                || !current.handle.Equals(lease.host) || current.recoveryRequired || current.transportRecoveryPending
                || current.connectionGeneration != lease.hostGeneration
                || current.originBinding != lease.hostTransportBinding || current.participantId != lease.hostTransportParticipant
                || lease.hostIdentity == null || !port.remotePlayers.TryGetValue(0, out current)
                || !ReferenceEquals(current, lease.hostIdentity) || current.assignedSlot != 0
                || !current.handle.Equals(lease.host) || current.originBinding != lease.hostBinding
                || current.participantId != lease.hostParticipant || current.connectionGeneration != lease.hostIdentityGeneration
                || !port.RemoteIdentityAdmitted(0, lease.hostBinding, current))) return false;
            Peer owner = lease.owner;
            if (owner == null) return true;
            if (!owner.handle.Equals(lease.ownerHandle)
                || owner.assignedSlot != lease.ownerSlot || owner.originBinding != lease.ownerBinding
                || owner.connectionGeneration != lease.ownerGeneration
                || owner.participantId != lease.ownerParticipant
                || lease.ownerIdentity == null || !port.remotePlayers.TryGetValue(lease.ownerSlot, out current)
                || !ReferenceEquals(current, lease.ownerIdentity) || current.assignedSlot != lease.ownerSlot
                || !current.handle.Equals(lease.ownerIdentityHandle) || current.originBinding != lease.ownerBinding
                || current.participantId != lease.ownerParticipant
                || current.connectionGeneration != lease.ownerIdentityGeneration
                || !port.RemoteIdentityAdmitted(lease.ownerSlot, lease.ownerBinding, current)) return false;
            if (port.IsClient && !ReferenceEquals(owner, lease.ownerIdentity)) return false;
            if (!port.IsClient && (!port.peers.TryGetValue(lease.ownerHandle, out current) || !ReferenceEquals(current, owner)
                || owner.recoveryRequired || owner.transportRecoveryPending)) return false;
            return true;
        }

        internal bool PendingShrineCurrent(Port port, PendingShrineInteraction pending)
        {
            PendingShrineInteraction current;
            return pending != null && port.pendingShrineUses.TryGetValue(pending.txn, out current)
                && ReferenceEquals(current, pending) && ShrineLeaseCurrent(port, pending.lease);
        }

        internal void RemovePendingShrine(Port port, PendingShrineInteraction pending, bool unlock)
        {
            PendingShrineInteraction current;
            if (pending == null || !port.pendingShrineUses.TryGetValue(pending.txn, out current)
                || !ReferenceEquals(current, pending)) return;
            port.pendingShrineUses.Remove(pending.txn);
            if (unlock) port.RollbackLocalShrine(pending);
        }

        internal void RetireShrineWork(Port port, bool newRun, bool clearLedger = true)
        {
            List<PendingShrineInteraction> retiring = new List<PendingShrineInteraction>(port.pendingShrineUses.Values);
            shrineLifetime = new object();
            port.pendingShrineUses.Clear();
            port.ClearPendingHostShrineUses();
            foreach (ShrineReplayEntry replay in port.pendingShrineReplays) replay.queued = false;
            port.pendingShrineReplays.Clear();
            port.ClearShrineIndex();
            port.shrineDispatch.ResetScan();
            port.ClearSpentShrineRepeatAt();
            if (newRun || clearLedger)
            {
                port.ClearBeholsterCompletionMasks();
                port.shrineDispatch.ResetRecipe();
                port.ClearReplayedShrineOutcomes();
                acceptedShrineStates.Clear();
                repeatedShrineStates.Clear();
                port.shrineTransactionsTail.appliedSpentShrineStates.Clear();
                port.shrineTransactionsTail.retainedShrineReplayStates.Clear();
                shrineDeliveries.Clear();
                shrineDeliveryOrder.Clear();
                port.shrineDispatch.ResetSpentRotation();
                port.shrineTransactionsTail.shrineReplayRefillCursor = port.shrineTransactionsTail.shrineDeliveryCursor = 0;
                port.shrineTransactions.Clear();
                retiredShrineSettlements.Clear();
                if (newRun) port.shrineLedger.ResetRun(); else port.shrineLedger.ClearFloor();
            }
            else
            {
                // Admission loss retires work, not the record of native writes already attempted on this floor.
                foreach (PendingShrineInteraction pending in retiring)
                {
                    if (!ShrineNativeContextCurrent(port, pending.lease)) continue;
                    if (pending.effectStarted && !pending.effectDone) pending.failed = true;
                    if (!pending.effectStarted && !pending.failed) pending.cancelled = true;
                    retiredShrineSettlements[pending.txn] = pending;
                }
            }
            port.shrineFloorResets++;
            foreach (PendingShrineInteraction pending in retiring)
                if (!pending.effectStarted && !pending.failed) port.RollbackLocalShrine(pending);
        }

        internal bool ShrineSettlementIdentityCurrent(Port port, ShrineLease previous, ShrineLease current, bool donation = false)
        {
            bool sameIdentity = ShrineNativeContextCurrent(port, previous) && ShrineLeaseCurrent(port, current)
                && previous.started == current.started && previous.enabled == current.enabled
                && previous.hosting == current.hosting && previous.localSlot == current.localSlot
                && previous.localParticipant == current.localParticipant
                && (previous.localBinding == current.localBinding || (donation && current.client && current.localParticipant != Guid.Empty))
                && ReferenceEquals(previous.localPlayer, current.localPlayer)
                && previous.hostBinding == current.hostBinding && previous.hostParticipant == current.hostParticipant
                && previous.hostTransportBinding == current.hostTransportBinding
                && previous.hostTransportParticipant == current.hostTransportParticipant
                && previous.ownerSlot == current.ownerSlot
                && (previous.ownerBinding == current.ownerBinding || (donation && !current.client && current.ownerParticipant != Guid.Empty))
                && previous.ownerParticipant == current.ownerParticipant;
            if (!sameIdentity || donation) return sameIdentity;
            return previous.host.Equals(current.host) && ReferenceEquals(previous.hostPeer, current.hostPeer)
                && previous.hostGeneration == current.hostGeneration
                && ReferenceEquals(previous.hostIdentity, current.hostIdentity)
                && previous.hostIdentityGeneration == current.hostIdentityGeneration
                && ReferenceEquals(previous.owner, current.owner) && previous.ownerHandle.Equals(current.ownerHandle)
                && ReferenceEquals(previous.ownerIdentity, current.ownerIdentity)
                && previous.ownerIdentityHandle.Equals(current.ownerIdentityHandle)
                && previous.ownerIdentityGeneration == current.ownerIdentityGeneration
                && previous.ownerGeneration == current.ownerGeneration;
        }

        internal void RestoreShrineSettlements(Port port)
        {
            if (!port.IsClient || retiredShrineSettlements.Count == 0
                || shrineNativeInvocation != null || port.shrineTransactionsTail.shrineConversationStep != null) return;
            ShrineLease lease = CaptureShrineLease(port, null);
            if (!ShrineLeaseCurrent(port, lease)) return;
            List<PendingShrineInteraction> snapshot = new List<PendingShrineInteraction>(retiredShrineSettlements.Values);
            foreach (PendingShrineInteraction original in snapshot)
            {
                if (original.conversation != null || original.admitting
                    || !ShrineSettlementIdentityCurrent(port, original.lease, lease, original.donationSlot != 0)
                    || port.pendingShrineUses.ContainsKey(original.txn)) continue;
                PendingShrineInteraction current;
                if (!retiredShrineSettlements.TryGetValue(original.txn, out current)
                    || !ReferenceEquals(current, original)) continue;
                PendingShrineInteraction restored = original.CopyForSettlement(lease);
                retiredShrineSettlements.Remove(original.txn);
                port.pendingShrineUses.Add(restored.txn, restored);
                port.RequestShrineOutcome(restored);
            }
        }

        internal bool RenewShrineAuthorityTransaction(Port port, ShrineAuthorityTransaction transaction, ShrineLease lease)
        {
            if (ShrineLeaseCurrent(port, transaction.lease)) return true;
            bool donation = transaction.request.donationSlot != 0;
            if (!ShrineSettlementIdentityCurrent(port, transaction.lease, lease, donation)) return false;
            transaction.lease = lease;
            ShrineDelivery delivery;
            if (donation && transaction.request.requesterBinding == lease.ownerBinding
                && shrineDeliveries.TryGetValue(ShrineUseLedger.KeyOf(transaction.request), out delivery))
            {
                delivery.lease = lease;
                delivery.targets = CaptureShrineAudience(port);
                delivery.cursor = 0;
            }
            return true;
        }

        internal static int ShrineTotalUses(Component shrine)
        {
            return shrine is AdvancedShrineController && Port.AdvancedTotalUseCountField != null
                ? (int)Port.AdvancedTotalUseCountField.GetValue(shrine) : 0;
        }

        internal void HoldShrineConversation(Port port, Component shrine, PendingShrineInteraction pending)
        {
            ShrineConversationStep step = port.shrineTransactionsTail.shrineConversationStep;
            if (step == null || step.suppressed || !ReferenceEquals(step.shrine, shrine)) return;
            step.suppressed = true;
            step.uses = Port.ShrineUseCountOf(shrine);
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

        internal void FinishShrineConversationStep(Port port, ShrineConversationStep step)
        {
            if (!step.suppressed || step.shrine == null || !ShrineNativeContextCurrent(port, step.lease)) return;
            try
            {
                // Only the continuation of a skipped effect is undone. Native costs and RNG are never replayed here.
                Port.SetShrineUseCount(step.shrine, step.uses);
                AdvancedShrineController advanced = step.shrine as AdvancedShrineController;
                if (advanced != null)
                {
                    if (Port.AdvancedTotalUseCountField != null) Port.AdvancedTotalUseCountField.SetValue(advanced, step.total);
                    advanced.CanBeReused = step.reusable;
                }
                PendingShrineInteraction pending = step.pending;
                if (pending != null && !step.releaseExtra) pending.conversation = null;
                if (step.releaseExtra || pending == null) ReleaseShrineConversationLock(port, step.shrine);
                else if (!PendingShrineCurrent(port, pending) || pending.cancelled || pending.lockReleased)
                {
                    pending.lockReleased = false;
                    port.RollbackLocalShrine(pending);
                }
            }
            catch (Exception error) { port.LogBoth("Shrine conversation restore failed: " + error.Message); }
        }

        internal void ReleaseShrineConversationLock(Port port, Component shrine)
        {
            int uses = Port.ShrineUseCountOf(shrine);
            if (uses > 0) Port.SetShrineUseCount(shrine, uses - 1);
            if (Port.ShrineUseCountOf(shrine) != 0) return;
            ShrineController simple = shrine as ShrineController;
            if (simple != null && Port.ShrineParentRoomField != null)
            {
                RoomHandler room = Port.ShrineParentRoomField.GetValue(simple) as RoomHandler;
                if (room != null) room.RegisterInteractable(simple);
            }
            ChallengeShrineController challenge = shrine as ChallengeShrineController;
            if (challenge != null && Port.ChallengeParentRoomField != null)
            {
                RoomHandler room = Port.ChallengeParentRoomField.GetValue(challenge) as RoomHandler;
                if (room != null) room.RegisterInteractable(challenge);
            }
        }

        internal bool ShrineHeldStateCurrent(Port port, PendingShrineInteraction pending)
        {
            if (!pending.conversationHeld) return true;
            AdvancedShrineController advanced = pending.shrine as AdvancedShrineController;
            return pending.conversation == null && Port.ShrineUseCountOf(pending.shrine) == pending.heldUses
                && ShrineTotalUses(pending.shrine) == pending.heldTotal
                && (advanced == null || advanced.CanBeReused == pending.heldReusable);
        }

        internal void AdvanceDeferredShrineConversation(Port port, PendingShrineInteraction pending)
        {
            if (!pending.conversationHeld || !PendingShrineCurrent(port, pending)) return;
            AdvancedShrineController advanced = pending.shrine as AdvancedShrineController;
            if (advanced != null)
            {
                if (Port.AdvancedTotalUseCountField == null) throw new InvalidOperationException("Shrine total-use field unavailable");
                int total = ShrineTotalUses(advanced) + 1;
                Port.AdvancedTotalUseCountField.SetValue(advanced, total);
                if (advanced.IsLegendaryHeroShrine && total >= 2) advanced.CanBeReused = false;
                if (advanced.CanBeReused) InvokeShrineReuse(advanced);
            }
            else if (pending.shrine is BeholsterShrineController)
                InvokeShrineReuse(pending.shrine);
        }

        internal static void InvokeShrineReuse(Component shrine)
        {
            MethodInfo reset = AccessTools.Method(shrine.GetType(), "ResetForReuse", Type.EmptyTypes);
            if (reset == null) throw new InvalidOperationException("Shrine reuse method unavailable");
            reset.Invoke(shrine, null);
        }

        internal bool GateShrineTransaction(Port port, Component shrine, PlayerController player, bool blank, out object state)
        {
            state = null;
            ShrineNativeInvocation active = shrineNativeInvocation;
            if (active != null)
            {
                if (active.allowEntry && ReferenceEquals(active.shrine, shrine)
                    && ReferenceEquals(active.player, player) && ShrineLeaseCurrent(port, active.lease))
                {
                    active.allowEntry = false;
                    return true;
                }
                HoldShrineConversation(port, shrine, null);
                return false;
            }
            if (!port.ShrineAuthorityOn()) return true;
            port.TrackShrineFloor();
            port.InitializeBeholsterRecipe();
            ShrineKind kind = blank ? ShrineKind.Blank : ShrineRules.Classify(port.ShrineMarkersOf(shrine));
            if (!ShrineRules.RuleOf(kind).hostAuthority) return true;
            if (port.IsClient)
            {
                if (blank)
                {
                    port.RequestBlankShrineRoll((AdvancedShrineController)shrine);
                    return false;
                }
                bool requested = port.RequestShrineConsumption(shrine, player, kind);
                PendingShrineInteraction pending = null;
                if (requested)
                    foreach (PendingShrineInteraction item in port.pendingShrineUses.Values)
                        if (ReferenceEquals(item.shrine, shrine) && !item.cancelled) { pending = item; break; }
                HoldShrineConversation(port, shrine, pending);
                return false;
            }
            ShrineLease lease = CaptureShrineLease(port, null);
            int id = Port.ShrineIdOf(shrine);
            uint txn = port.NextShrineTxn();
            if (!ShrineLeaseCurrent(port, lease) || player == null || id <= 0 || txn == 0
                || port.shrineTransactions.Count >= ShrineUseLedger.MaxVerdicts)
            {
                HoldShrineConversation(port, shrine, null);
                return false;
            }
            ShrineUseRequest request = MakeShrineReservation(port, shrine, kind, id, txn, 0, lease.localBinding, blank,
                kind == ShrineKind.Beholster ? Port.BeholsterDonationSlot(shrine, player) : 0);
            request.gateFailed = kind == ShrineKind.Beholster && request.donationSlot == 0;
            request.inRange = true;
            ShrineDecision decision = port.shrineLedger.Decide(request, Time.unscaledTime);
            if (decision.verdict != ShrineVerdict.Reserved || decision.duplicate)
            {
                HoldShrineConversation(port, shrine, null);
                return false;
            }
            ShrineAuthorityTransaction transaction = new ShrineAuthorityTransaction { request = request,
                lease = lease, shrine = shrine, player = player, nativeAttempted = true };
            port.shrineTransactions.Add(ShrineUseLedger.KeyOf(request), transaction);
            ShrineNativeInvocation invocation = BeginShrineNative(port, shrine, player, lease, transaction, false,
                blank || request.worldObjectBenefit, decision.donationMask);
            state = invocation;
            return true;
        }

        internal ShrineUseRequest MakeShrineReservation(Port port, Component shrine, ShrineKind kind, int id, uint txn,
            int slot, uint binding, bool blank, int donation)
        {
            ShrineRule rule = ShrineRules.RuleOf(kind);
            AdvancedShrineController advanced = shrine as AdvancedShrineController;
            bool reusable = shrine != null && (blank || (advanced != null ? advanced.CanBeReused : rule.reusable));
            if (advanced != null && advanced.IsLegendaryHeroShrine && port.shrineLedger.UseCountOf(id) >= 1) reusable = false;
            return new ShrineUseRequest { shrineId = id, txn = txn, requesterSlot = slot, requesterBinding = binding,
                kind = ShrineUseKind.Consumption, known = shrine != null && rule.hostAuthority,
                reusable = reusable, worldObjectBenefit = rule.worldObjectBenefit, hostRoll = blank, donationSlot = donation };
        }

        internal ShrineNativeInvocation BeginShrineNative(Port port, Component shrine, PlayerController player, ShrineLease lease,
            ShrineAuthorityTransaction transaction, bool allowEntry, bool capture, byte donationMask = 0)
        {
            ShrineNativeInvocation invocation = new ShrineNativeInvocation { plugin = port.Owner, shrine = shrine,
                player = player, lease = lease, transaction = transaction, allowEntry = allowEntry,
                usesAtEntry = Port.ShrineUseCountOf(shrine) };
            if (shrine is BeholsterShrineController)
                invocation.donationMask = (byte)(donationMask | (1 << (Port.BeholsterDonationSlot(shrine, player) - 1)));
            shrineNativeInvocation = invocation;
            port.replayingShrine = allowEntry;
            port.shrineDispatch.ResetCapture();
            port.capturingShrineOutcome = capture;
            return invocation;
        }

        internal void EndShrineNative(Port port, ShrineNativeInvocation invocation)
        {
            if (!ReferenceEquals(shrineNativeInvocation, invocation)) return;
            shrineNativeInvocation = null;
            port.replayingShrine = false;
            port.capturingShrineOutcome = false;
            port.shrineDispatch.ResetCapture();
        }

        internal void FinishShrineNative(Port port, ShrineNativeInvocation invocation, Exception error)
        {
            if (invocation.finished) return;
            invocation.finished = true;
            ShrineOutcome outcome = port.shrineDispatch.Outcome;
            IntVector2 cell = port.shrineDispatch.Cell;
            port.capturingShrineOutcome = false;
            try
            {
                ShrineAuthorityTransaction transaction = invocation.transaction;
                if (transaction == null) return;
                transaction.failed = error != null || invocation.failed || !ShrineLeaseCurrent(port, invocation.lease);
                if (!ShrineLeaseCurrent(port, invocation.lease)) return;
                ShrineUseRequest completion = transaction.request;
                completion.kind = transaction.failed ? ShrineUseKind.Failure
                    : ShrineNativePaymentRejected(invocation) ? ShrineUseKind.Cancel : ShrineUseKind.OutcomeRequest;
                completion.outcome = outcome;
                completion.cellX = cell.x; completion.cellY = cell.y;
                ShrineDecision decision = port.shrineLedger.Decide(completion);
                if (decision.verdict == ShrineVerdict.Granted)
                {
                    transaction.nativeSucceeded = true;
                    transaction.outcome = outcome; transaction.cell = cell;
                    port.shrineDispatch.RecordEffect();
                }
                PublishShrineDecision(port, transaction, decision, new PeerHandle(), false);
            }
            finally { EndShrineNative(port, invocation); }
        }

        internal static bool ShrineNativePaymentRejected(ShrineNativeInvocation invocation)
        {
            ShrineController simple = invocation.shrine as ShrineController;
            return invocation.costRejected || (simple != null && simple.takesCurrentGun
                && Port.ShrineUseCountOf(simple) < invocation.usesAtEntry);
        }

        internal bool InvokeReservedShrineNative(Port port, Component shrine, PlayerController player, ShrineLease lease,
            bool blank, bool capture, out ShrineOutcome outcome, out IntVector2 cell, out bool costRejected,
            byte donationMask = 0)
        {
            outcome = ShrineOutcome.None; cell = IntVector2.Zero; costRejected = false;
            if (shrineNativeInvocation != null || shrine == null || player == null || !ShrineLeaseCurrent(port, lease)) return false;
            MethodInfo effect = AccessTools.Method(shrine.GetType(), blank ? "OnBlank" : "DoShrineEffect",
                blank ? Type.EmptyTypes : new Type[] { typeof(PlayerController) });
            if (effect == null) return false;
            ShrineNativeInvocation invocation = BeginShrineNative(port, shrine, player, lease, null, true, capture, donationMask);
            try
            {
                effect.Invoke(shrine, blank ? null : new object[] { player });
                outcome = port.shrineDispatch.Outcome; cell = port.shrineDispatch.Cell;
                costRejected = ShrineNativePaymentRejected(invocation);
                return !invocation.allowEntry && !invocation.failed && ShrineLeaseCurrent(port, lease);
            }
            catch (Exception error)
            {
                port.LogBoth("Shrine native execution quarantined: " + error.Message);
                return false;
            }
            finally { EndShrineNative(port, invocation); }
        }

        internal List<ShrineDeliveryTarget> CaptureShrineAudience(Port port)
        {
            List<ShrineDeliveryTarget> targets = new List<ShrineDeliveryTarget>();
            foreach (KeyValuePair<PeerHandle, Peer> pair in port.peers)
            {
                Peer peer = pair.Value;
                Peer identity;
                if (peer.assignedSlot <= 0 || peer.assignedSlot >= ShrineRules.MaxSlots
                    || !pair.Key.Equals(peer.handle) || !port.remotePlayers.TryGetValue(peer.assignedSlot, out identity)
                    || identity.assignedSlot != peer.assignedSlot || !identity.handle.Equals(peer.handle)
                    || identity.participantId != peer.participantId
                    || !port.RemoteIdentityAdmitted(peer.assignedSlot, peer.originBinding, identity))
                    continue;
                targets.Add(new ShrineDeliveryTarget { peer = peer, identity = identity, handle = pair.Key,
                    identityHandle = identity.handle, identityGeneration = identity.connectionGeneration, slot = peer.assignedSlot,
                    binding = peer.originBinding, generation = peer.connectionGeneration, participant = peer.participantId,
                    due = Time.unscaledTime, lastAttempt = Time.unscaledTime });
                if (targets.Count == ShrineRules.MaxSlots - 1) break;
            }
            return targets;
        }

        internal bool ShrineDeliveryTargetCurrent(Port port, ShrineDeliveryTarget target)
        {
            Peer current;
            return !target.retired && target.peer != null && target.handle.Equals(target.peer.handle)
                && target.peer.assignedSlot == target.slot && target.peer.originBinding == target.binding
                && target.peer.connectionGeneration == target.generation && target.peer.participantId == target.participant
                && port.peers.TryGetValue(target.handle, out current) && ReferenceEquals(current, target.peer)
                && port.remotePlayers.TryGetValue(target.slot, out current) && ReferenceEquals(current, target.identity)
                && current.assignedSlot == target.slot && current.handle.Equals(target.identityHandle)
                && current.originBinding == target.binding && current.participantId == target.participant
                && current.connectionGeneration == target.identityGeneration
                && port.RemoteIdentityAdmitted(target.slot, target.binding, current);
        }

        internal bool ShrineDeliveryCurrent(Port port, ShrineDelivery delivery)
        {
            ShrineDelivery current;
            if (!shrineDeliveries.TryGetValue(delivery.key, out current) || !ReferenceEquals(current, delivery)) return false;
            if (ShrineLeaseCurrent(port, delivery.lease)) return true;
            ShrineLease renewed = CaptureShrineLease(port, delivery.lease.owner);
            if (!ShrineSettlementIdentityCurrent(port, delivery.lease, renewed)) return false;
            delivery.lease = renewed;
            return true;
        }

        internal void RetainShrineDelivery(Port port, ShrineTransactionKey key, ShrineLease lease, byte[] state, byte[] outcome,
            PeerHandle source, bool repeat)
        {
            ShrineDelivery delivery;
            if (shrineDeliveries.TryGetValue(key, out delivery))
            {
                if (!ShrineDeliveryCurrent(port, delivery)) return;
                if (repeat)
                {
                    if (key.shrineId == 0) delivery.state = state;
                    delivery.targets = CaptureShrineAudience(port);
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
                targets = CaptureShrineAudience(port), repeat = repeat };
            shrineDeliveries.Add(key, delivery);
            shrineDeliveryOrder.Add(delivery);
        }

        internal void FlushShrineDeliveries(Port port)
        {
            if (port.shrineTransactionsTail.shrineDeliveryActive || port.IsClient || !port.hosting || !port.TransportReady) return;
            port.shrineTransactionsTail.shrineDeliveryActive = true;
            int budget = port.shrineDispatch.BeginFlush(shrineTickActive || shrineHostTickActive);
            try
            {
                int scans = Math.Min(Port.ShrineDeliveryScanBudget, shrineDeliveryOrder.Count + Port.ShrineDeliverySendsPerTick);
                while (budget > 0 && scans-- > 0 && shrineDeliveryOrder.Count > 0)
                {
                    if (port.shrineTransactionsTail.shrineDeliveryCursor >= shrineDeliveryOrder.Count) port.shrineTransactionsTail.shrineDeliveryCursor = 0;
                    ShrineDelivery delivery = shrineDeliveryOrder[port.shrineTransactionsTail.shrineDeliveryCursor++];
                    if (!ShrineDeliveryCurrent(port, delivery)) continue;
                    float now = Time.unscaledTime;
                    ShrineDeliveryTarget target = null;
                    for (int i = 0; i < delivery.targets.Count; i++)
                    {
                        if (delivery.cursor >= delivery.targets.Count) delivery.cursor = 0;
                        ShrineDeliveryTarget candidate = delivery.targets[delivery.cursor++];
                        if (!ShrineDeliveryTargetCurrent(port, candidate)) { candidate.retired = true; continue; }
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
                    target.due = now + Port.ShrineRequestRetryInterval;
                    SendResult result = SendResult.Failed;
                    try { result = port.TrySendWorldPacketToPeer(relay ? delivery.outcome : delivery.state, target.handle); }
                    catch (Exception error) { port.LogBoth("Shrine committed delivery deferred: " + error.Message); }
                    if (!ShrineDeliveryCurrent(port, delivery)) break;
                    if (!ShrineDeliveryTargetCurrent(port, target)) { target.retired = true; continue; }
                    if (result != SendResult.Sent) continue;
                    if (relay) port.shrineDispatch.RecordRelay(); else port.shrineStateBroadcasts++;
                    if (!relay && delivery.outcome != null)
                    {
                        target.stateSent = true;
                        target.due = now;
                    }
                    else
                    {
                        // SDK acceptance is not a remote application receipt, including on the UDP adapter.
                        target.stateSent = false;
                        target.due = now + Port.ShrineStateRepeatSeconds;
                    }
                }
            }
            finally
            {
                port.shrineDispatch.EndFlush(shrineTickActive || shrineHostTickActive, budget);
                port.shrineTransactionsTail.shrineDeliveryActive = false;
            }
        }

        internal void PublishShrineDecision(Port port, ShrineAuthorityTransaction transaction, ShrineDecision decision,
            PeerHandle source, bool applyNativeState)
        {
            ShrineLease lease = transaction.lease;
            if (!ShrineLeaseCurrent(port, lease)) return;
            ShrineUseRequest request = transaction.request;
            bool rebound = request.donationSlot != 0 && lease.owner != null && request.requesterBinding != lease.ownerBinding;
            byte[] state = ShrineRules.BuildState(Port.ProtocolRevision, 0, request.shrineId, decision.verdict,
                request.txn, (byte)request.requesterSlot, decision.stateFlags, rebound ? lease.ownerBinding : request.requesterBinding,
                decision.donationMask, decision.donationRevision, decision.donationCompletedRevision);
            if (request.donationSlot != 0 && decision.verdict == ShrineVerdict.Granted)
                port.shrineDispatch.InvalidateVisuals();
            port.shrineRequestsAnswered++;
            if (decision.verdict != ShrineVerdict.Granted || (rebound && decision.duplicate))
            {
                if (source.IsValid)
                {
                    if ((shrineTickActive || shrineHostTickActive) && !port.shrineDispatch.TrySpendDelivery()) return;
                    try { port.TrySendWorldPacketToPeer(state, source); }
                    catch (Exception error) { port.LogBoth("Shrine decision delivery deferred: " + error.Message); }
                }
                return;
            }
            ShrineTransactionKey key = ShrineUseLedger.KeyOf(request);
            ShrineAcceptedState accepted;
            if (!acceptedShrineStates.TryGetValue(key, out accepted))
            {
                if (acceptedShrineStates.Count >= ShrineUseLedger.MaxVerdicts) return;
                accepted = NewShrineAcceptedState(port, key, decision.stateFlags, lease, decision.verdict);
                accepted.donationEvent = true;
                accepted.donationRevision = decision.donationRevision;
                acceptedShrineStates.Add(key, accepted);
            }
            if (accepted.flags != decision.stateFlags) return;
            if (applyNativeState)
            {
                port.EnqueueShrineReplay(key, decision.stateFlags, false, IntVector2.Zero, ShrineOutcome.None, lease);
            }
            else
            {
                accepted.stateAttempted = accepted.stateDone = true;
                if (request.donationSlot != 0 && (decision.stateFlags & ShrineRules.StateFlagSpent) != 0)
                    port.shrineTransactionsTail.appliedSpentShrineStates[request.shrineId] = accepted;
            }
            if (transaction.outcome != ShrineOutcome.None)
                port.EnqueueShrineReplay(key, decision.stateFlags, true, transaction.cell, transaction.outcome, lease);
            // Persist local replay and the original audience before any transport callback can retire this context.
            RetainShrineDelivery(port, key, lease, state, null, source, false);
            FlushShrineDeliveries(port);
        }

        internal bool TryShrineHostLease(Port port, out ShrineLease lease)
        {
            lease = CaptureShrineLease(port, null);
            return port.IsClient && ShrineLeaseCurrent(port, lease) && lease.hostPeer != null
                && port.currentEnvelopeBinding == lease.hostBinding;
        }

        internal bool ShrineResultOwnerCurrent(Port port, int slot, uint binding)
        {
            if (slot == port.mySlot) return binding == port.LocalOriginBinding();
            Peer owner;
            return port.remotePlayers.TryGetValue(slot, out owner) && port.RemoteIdentityAdmitted(slot, binding, owner);
        }

        internal bool TryAcceptedShrineState(Port port, ShrineTransactionKey key, out ShrineAcceptedState accepted)
        {
            return key.txn == Port.ShrineRepeatTxn ? repeatedShrineStates.TryGetValue(key.shrineId, out accepted)
                : acceptedShrineStates.TryGetValue(key, out accepted);
        }

        internal ShrineAcceptedState NewShrineAcceptedState(Port port, ShrineTransactionKey key, byte flags, ShrineLease lease, ShrineVerdict verdict)
        {
            Component shrine = null;
            PendingShrineInteraction pending;
            ShrineAuthorityTransaction transaction;
            if (port.pendingShrineUses.TryGetValue(key.txn, out pending) && pending.shrineId == key.shrineId
                && pending.lease.localSlot == key.slot && pending.lease.localBinding == key.binding)
                shrine = pending.shrine;
            else if (port.shrineTransactions.TryGetValue(key, out transaction)) shrine = transaction.shrine;
            else shrine = port.FindShrine(key.shrineId);
            ShrineAcceptedState accepted = new ShrineAcceptedState { key = key, flags = flags, shrine = shrine,
                lease = lease, verdict = verdict, targetBound = !ReferenceEquals(shrine, null) };
            port.shrineTransactionsTail.retainedShrineReplayStates.Add(accepted);
            return accepted;
        }

        internal ShrineReplayEntry RenewShrineReplay(Port port, ShrineReplayEntry entry)
        {
            if (!ShrineReplayDue(entry)) return entry;
            if (ShrineLeaseCurrent(port, entry.lease)) return entry;
            ShrineLease renewed = CaptureShrineLease(port, entry.lease.owner);
            if (!ShrineSettlementIdentityCurrent(port, entry.lease, renewed)) return entry;
            ShrineReplayEntry copy = entry.CopyForReplay(renewed);
            if (entry.spawn) entry.accepted.outcomeReplay = copy; else entry.accepted.stateReplay = copy;
            return copy;
        }

        internal void QueueShrineReplay(Port port, ShrineReplayEntry entry)
        {
            if (!ShrineReplayDue(entry) || entry.queued
                || !ShrineLeaseCurrent(port, entry.lease) || port.pendingShrineReplays.Count >= Port.ShrineReplayCapacity) return;
            entry.queued = true;
            port.pendingShrineReplays.Add(entry);
            port.shrineReplaysDeferred++;
        }

        internal static bool ShrineReplayDue(ShrineReplayEntry entry)
        {
            return entry != null && !entry.attempted && !entry.done && !entry.failed
                && Time.unscaledTime >= entry.nextAttemptAt && Time.unscaledTime - entry.queuedAt < Port.ShrineReplayLifetime;
        }

        internal static ShrineReplayEntry ReopenShrineReplay(ShrineReplayEntry entry)
        {
            if (!entry.attempted && !entry.done && !entry.failed && Time.unscaledTime - entry.queuedAt >= Port.ShrineReplayLifetime)
            {
                entry.queuedAt = Time.unscaledTime;
                entry.nextAttemptAt = entry.retryDelay = 0f;
            }
            return entry;
        }

        internal void RefillShrineReplays(Port port)
        {
            int scans = Math.Min(Port.ShrineReplayCapacity, port.shrineTransactionsTail.retainedShrineReplayStates.Count);
            while (scans-- > 0 && port.pendingShrineReplays.Count < Port.ShrineReplayCapacity)
            {
                if (port.shrineTransactionsTail.shrineReplayRefillCursor >= port.shrineTransactionsTail.retainedShrineReplayStates.Count) port.shrineTransactionsTail.shrineReplayRefillCursor = 0;
                ShrineAcceptedState accepted = port.shrineTransactionsTail.retainedShrineReplayStates[port.shrineTransactionsTail.shrineReplayRefillCursor++];
                QueueShrineReplay(port, RenewShrineReplay(port, accepted.stateReplay));
                QueueShrineReplay(port, RenewShrineReplay(port, accepted.outcomeReplay));
            }
        }

        internal bool ShrineReplayTargetCurrent(Port port, ShrineReplayEntry entry)
        {
            ShrineAcceptedState accepted = entry.accepted;
            if (accepted == null || !ShrineLeaseCurrent(port, entry.lease)) return false;
            if (!accepted.targetBound)
            {
                accepted.shrine = port.FindShrine(entry.shrineId);
                accepted.targetBound = !ReferenceEquals(accepted.shrine, null);
            }
            return accepted.shrine != null && Port.ShrineIdOf(accepted.shrine) == entry.shrineId;
        }

        internal bool ApplyShrineStateReplay(Port port, ShrineReplayEntry entry)
        {
            ShrineAcceptedState accepted = entry.accepted;
            if (!ShrineReplayTargetCurrent(port, entry) || shrineNativeInvocation != null) return false;
            if (entry.attempted) return entry.done;
            PendingShrineInteraction pending;
            if (port.pendingShrineUses.TryGetValue(entry.key.txn, out pending) && pending.shrineId == entry.key.shrineId
                && pending.lease.localSlot == entry.key.slot && pending.lease.localBinding == entry.key.binding
                && !pending.effectDone && !pending.cancelled && !pending.failed) return false;
            if (ShrineRules.StateDonationSlotOf(entry.stateFlags) != 0 && !GameStatsManager.HasInstance) return false;
            if (!accepted.stateAttempted && (entry.stateFlags & ShrineRules.StateFlagSpent) != 0)
            {
                ShrineAcceptedState previous;
                if (port.shrineTransactionsTail.appliedSpentShrineStates.TryGetValue(entry.shrineId, out previous))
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
                    port.shrineTransactionsTail.appliedSpentShrineStates.Add(entry.shrineId, accepted);
            }
            if (!accepted.stateAttempted)
            {
                accepted.stateAttempted = true;
                bool mirrorDonation = accepted.donationEvent && (entry.key.slot != entry.lease.localSlot
                    || entry.key.binding != entry.lease.localBinding);
                if ((entry.stateFlags & ShrineRules.StateFlagSpent) == 0
                    && (port.shrineTransactionsTail.appliedSpentShrineStates.ContainsKey(entry.shrineId)
                        || repeatedShrineStates.ContainsKey(entry.shrineId)
                        || (port.shrineLedger.beholsterCompletedRevision != 0
                            && accepted.donationRevision <= port.shrineLedger.beholsterCompletedRevision))) mirrorDonation = false;
                accepted.stateDone = port.ApplyShrineConsumedLocally(entry.shrineId, entry.stateFlags, accepted.shrine,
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
                && ShrineRules.Classify(port.ShrineMarkersOf(advanced)) == ShrineKind.Ammo
                && accepted.verdict == ShrineVerdict.Granted && entry.key.slot != entry.lease.localSlot;
            if (remoteGrantedAmmoPrayer && !accepted.ammoAcceptAttempted)
            {
                entry.attempted = accepted.ammoAcceptAttempted = true;
                AkSoundEngine.PostEvent("Play_OBJ_shrine_accept_01", advanced.gameObject);
                entry.attempted = false;
            }
            ShrineKind kind = ShrineRules.Classify(port.ShrineMarkersOf(advanced));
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
                if (!port.TryGetGhost(entry.key.slot, out ghost) || ghost == null) return false;
                tk2dBaseSprite body = port.BodySpriteFor(entry.key.slot, ghost);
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
