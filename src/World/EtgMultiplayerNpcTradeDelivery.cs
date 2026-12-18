using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcRewardDelivery : NpcRewardDeliveryState<NpcRewardOrigin>
        {
            public NetPickup entry;
            internal override PickupObject Pickup { get { return origin.pickup; } }
            internal override bool OriginCurrent(EtgMultiplayerPlugin plugin) { return plugin.NpcRewardOriginCurrent(origin); }

            internal override bool CanClaim(EtgMultiplayerPlugin plugin, PickupObject pickup)
            {
                NetPickup registered;
                return !plugin.IsClient && plugin.NpcRewardOriginCurrent(origin) && origin.owner != null
                    && origin.pickup != null && origin.debris != null && grounded != null
                    && ReferenceEquals(grounded, origin.debris)
                    && origin.operation != Guid.Empty && plugin.participantId != Guid.Empty
                    && plugin.CanUseLocalNpc(origin.player)
                    && plugin.netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out registered)
                    && ReferenceEquals(registered, entry);
            }

            internal override void Route(EtgMultiplayerPlugin plugin)
            {
                bool handled = false;
                plugin.RouteAuthorizedNpcReward(this, ref handled);
            }
        }

        private static readonly System.Reflection.FieldInfo NpcMuncherGunsTossed =
            HarmonyLib.AccessTools.Field(typeof(GunberMuncherController), "m_gunsTossed");
        private readonly NpcRewardDeliveryCore<NpcRewardOrigin, NpcRewardDelivery> npcRewardDeliveries =
            new NpcRewardDeliveryCore<NpcRewardOrigin, NpcRewardDelivery>();

        private bool TryGetNpcDeliveryOrigin(PickupObject pickup, out NpcRewardOrigin origin)
        {
            return npcRewardOrigins.TryGetValue(pickup, out origin) && ReferenceEquals(origin.pickup, pickup);
        }

        partial void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled)
        {
            HandleAuthorizedNpcGrounded(pickup, debris, ref handled);
            if (handled) return;
            NpcRewardOrigin origin;
            if (!TryGetNpcDeliveryOrigin(pickup, out origin)) return;
            // Provenance intercepts classification, never supplies permission by itself.
            handled = true;
            npcRewardDeliveries.Ground(this, pickup, origin, debris);
        }

        partial void QueueNpcRewardDelivery(NpcRewardOrigin origin)
        {
            npcRewardDeliveries.Queue(this, origin.pickup, origin, npcRewardOrigins);
        }

        partial void NpcRewardPickupGate(PickupObject pickup, ref bool blocked)
        {
            bool handled = false;
            AuthorizedNpcRewardGate(pickup, ref handled, ref blocked);
            if (handled) return;
            NpcRewardOrigin origin;
            if (TryGetNpcDeliveryOrigin(pickup, out origin)) blocked = npcRewardDeliveries.BlocksClaim(this, pickup);
        }

        partial void TickNpcRewardDelivery() { npcRewardDeliveries.Tick(this); }
        partial void CommitNpcRewardPickup(PickupObject pickup) { npcRewardDeliveries.Commit(pickup, npcRewardOrigins); }
        partial void ResetNpcRewardDelivery() { npcRewardDeliveries.Reset(); }

        private sealed class NpcTradeReward
        {
            public Guid operation;
            public PickupObject pickup;
            public DebrisObject debris;
            public NpcRewardDelivery native;
            public RecoveryEquipment equipment;
            public PickupState state;
            public object dungeon;
            public uint epoch;
            public int floor;
            public bool claimRequested, creationAttempted, recoverySourceAttempted, nativeAttempted, durable;
        }
        private readonly Dictionary<Guid, NpcTradeReward> npcTradeRewards = new Dictionary<Guid, NpcTradeReward>();
        private readonly Dictionary<PickupObject, NpcTradeReward> npcTradeRewardObjects = new Dictionary<PickupObject, NpcTradeReward>();
        private readonly Dictionary<PickupObject, LocalDrop> npcTradeDeferredExports = new Dictionary<PickupObject, LocalDrop>();
        private NpcTradeReward npcTradeClaimInFlight, npcTradeMaterializing;
        private float npcTradeMaintenanceAt;
        private int npcTradeTickCursor;

        private RecoveryEquipment ValidateAuthorizedNpcResult(NpcRewardDelivery delivery, NpcTrade trade)
        {
            NpcRewardOrigin origin = delivery.origin;
            if (origin == null || !NpcRewardOriginCurrent(origin) || origin.owner == null || origin.pickup == null
                || origin.debris == null || delivery.grounded == null || !ReferenceEquals(origin.debris, delivery.grounded)
                || trade == null || origin.operation != trade.id || trade.participant != participantId
                || trade.epoch != sessionEpoch || trade.floor != (IsClient ? myFloor : hostFloorCounter)
                || trade.branch != NpcAuthorityBranch() || !CanUseLocalNpc(origin.player)) return null;
            RecoveryEquipment equipment = null; int count = 0;
            foreach (NpcContribution record in npcContributions)
            {
                if (record.operation != trade.id) continue;
                NpcTradePayment ticket = trade.Payment(record.id);
                NpcGunPayment payment = record.payment;
                if (record.participant != participantId || record.epoch != sessionEpoch || record.floor != trade.floor
                    || record.debit != NpcDebitEvidence.Removed || record.rewardEvidence != NpcRewardEvidence.Returned
                    || record.rewardEquipment == null || !ReferenceEquals(record.reward, origin.pickup)
                    || record.rewardId != origin.pickup.PickupObjectId || ticket == null
                    || ticket.local != NpcTradeLocalPayment.Paid || payment == null || !payment.removed
                    || !NpcGunPaymentCurrent(payment) || !ReferenceEquals(payment.owner, origin.owner)
                    || !ReferenceEquals(payment.player, origin.player)
                    || (equipment != null && !SameNpcEquipment(equipment, record.rewardEquipment))) return null;
                equipment = record.rewardEquipment; count++;
            }
            if (trade.kind == 1 && count != 2 || trade.kind == 3 && count != 1 || trade.kind == 2 && count < 1) return null;
            GunberMuncherController muncher = origin.owner as GunberMuncherController;
            if (trade.kind == 2 && (muncher == null || NpcMuncherGunsTossed == null
                || (int)NpcMuncherGunsTossed.GetValue(muncher) < muncher.RequiredNumberOfGuns)) return null;
            return equipment;
        }

        partial void RouteAuthorizedNpcReward(NpcRewardDelivery delivery, ref bool handled)
        {
            handled = true;
            if (delivery == null || delivery.origin == null || delivery.published
                || delivery.routing || Time.unscaledTime < delivery.retryAt) return;
            delivery.retryAt = Time.unscaledTime + 0.5f; delivery.routing = true;
            try
            {
                NpcTrade trade = npcTradeJournal.Find(delivery.origin.operation);
                RecoveryEquipment equipment = ValidateAuthorizedNpcResult(delivery, trade);
                if (equipment == null) return;
                byte[] bytes = EncodeNpcTradeEquipment(equipment);
                if (!NpcTradeCodec.Same(bytes, EncodeNpcTradeEquipment(CaptureRecoveryEquipment(delivery.origin.pickup)))
                    || ValidateAuthorizedNpcResult(delivery, trade) == null) return;
                if (trade.proposedResult == null)
                {
                    if (TryMapNpcTradeEquipment(bytes, true) == null) return;
                    trade.proposedResult = bytes;
                    trade.rewardX = delivery.origin.pickup.transform.position.x;
                    trade.rewardY = delivery.origin.pickup.transform.position.y;
                    npcTradeJournal.RecordChange();
                }
                else if (!NpcTradeCodec.Same(trade.proposedResult, bytes)) return;
                if (!PersistLocalNpcTrades() || ValidateAuthorizedNpcResult(delivery, trade) == null) return;
                NpcTradeReward runtime;
                if (!npcTradeRewards.TryGetValue(trade.id, out runtime))
                {
                    runtime = CreateNpcTradeReward(trade, equipment);
                    runtime.pickup = delivery.origin.pickup; runtime.debris = delivery.grounded;
                    runtime.native = delivery; runtime.creationAttempted = true;
                    npcTradeRewards.Add(trade.id, runtime); npcTradeRewardObjects[runtime.pickup] = runtime;
                }
                if (!ReferenceEquals(runtime.pickup, delivery.origin.pickup)) return;
                if (trade.result != null && NpcTradeCodec.Same(trade.result, bytes))
                {
                    // Reuse the exact returned original. Do not send it to ordinary drop escrow,
                    // reroll it, or publish a second ordinary-pickup outcome for the same ID.
                    delivery.entry = new NetPickup { netId = trade.pickupId, pickupObjectId = runtime.pickup.PickupObjectId,
                        pickup = runtime.pickup, debris = runtime.debris, owner = participantId,
                        state = runtime.state, position = runtime.pickup.transform.position };
                    delivery.published = true; runtime.pickup.IgnoredByRat = true;
                }
            }
            catch (Exception error) { ReportNpcInteractionError(error); }
            finally { delivery.routing = false; }
        }

        partial void CaptureAuthorizedNpcResult(NpcRewardOrigin origin, RecoveryEquipment equipment)
        {
            NpcTrade trade = npcTradeJournal.Find(origin.operation);
            RequireRecovery(trade != null && trade.participant == participantId && trade.epoch == sessionEpoch
                && trade.branch == NpcAuthorityBranch() && NpcRewardOriginCurrent(origin) && origin.pickup != null,
                "Native NPC result has no current reservation.");
            byte[] bytes = EncodeNpcTradeEquipment(equipment);
            if (trade.proposedResult != null)
            {
                RequireRecovery(NpcTradeCodec.Same(trade.proposedResult, bytes), "Native NPC result changed before publication.");
                return;
            }
            // The native return is already witnessed. Keep that local evidence even when
            // the gun cannot become a network proposal; do not refund or reroll it.
            if (TryMapNpcTradeEquipment(bytes, true) == null) return;
            // This joins Returned evidence and the exact spawn position to the same inventory
            // journal, even when OnGrounded will not fire until a later frame.
            trade.proposedResult = bytes;
            trade.rewardX = origin.pickup.transform.position.x; trade.rewardY = origin.pickup.transform.position.y;
            npcTradeJournal.RecordChange();
        }

        private NpcTradeReward CreateNpcTradeReward(NpcTrade trade, RecoveryEquipment equipment)
        {
            RecoveryEquipment detached = DecodeNpcTradeEquipment(EncodeNpcTradeEquipment(equipment));
            return new NpcTradeReward { operation = trade.id, equipment = detached, state = detached.state,
                dungeon = GameManager.Instance.Dungeon, epoch = sessionEpoch, floor = IsClient ? myFloor : hostFloorCounter };
        }

        private bool NpcTradeRewardCurrent(NpcTradeReward runtime, NpcTrade trade)
        {
            return runtime != null && trade != null && ReferenceEquals(npcTradeJournal.Find(trade.id), trade)
                && runtime.operation == trade.id && trade.participant == participantId
                && trade.epoch == sessionEpoch && runtime.epoch == sessionEpoch && trade.branch == NpcAuthorityBranch()
                && runtime.floor == (IsClient ? myFloor : hostFloorCounter) && GameManager.HasInstance
                && ReferenceEquals(runtime.dungeon, GameManager.Instance.Dungeon)
                && NpcTradeCodec.Same(EncodeNpcTradeEquipment(runtime.equipment), trade.result ?? trade.proposedResult);
        }

        partial void AuthorizedNpcRewardGate(PickupObject pickup, ref bool handled, ref bool blocked)
        {
            NpcTradeReward runtime;
            if (pickup != null && npcTradeRewardObjects.TryGetValue(pickup, out runtime))
            {
                handled = true;
                NpcTrade trade = npcTradeJournal.Find(runtime.operation);
                blocked = !NpcTradeRewardCurrent(runtime, trade) || trade.result == null
                    || trade.localClaim == NpcTradeLocalClaim.Applied;
                return;
            }
            if (npcTradeMaterializing != null)
            {
                // Instantiation callbacks cannot acquire an as-yet-unbound recovery object.
                // No permission is inferred from an item ID; this path only defers pickup.
                handled = true; blocked = true;
            }
        }

        partial void AuthorizeNpcNestedPickup(PickupObject pickup, PlayerController player, ref bool admitted)
        {
            NpcTradeReward runtime;
            if (pickup != null && npcTradeRewardObjects.TryGetValue(pickup, out runtime))
            {
                // A nested, unrelated shared-item grant must not bypass this private claim.
                admitted = npcTradeGrantActive && ReferenceEquals(npcTradeClaimInFlight, runtime)
                    && pickupAcquisition != null && ReferenceEquals(pickupAcquisition.state, runtime.state)
                    && ReferenceEquals(pickupAcquisition.player, player)
                    && ReferenceEquals(pickupAcquisition.source, pickup);
            }
            else if (npcTradeMaterializing != null || (pickup != null && npcRewardOrigins.ContainsKey(pickup)))
                admitted = false;
        }

        partial void HandleAuthorizedNpcGrounded(PickupObject pickup, DebrisObject debris, ref bool handled)
        {
            NpcTradeReward runtime;
            if (pickup != null && npcTradeRewardObjects.TryGetValue(pickup, out runtime))
            {
                handled = true;
                NpcTrade trade = npcTradeJournal.Find(runtime.operation);
                if (trade != null && trade.localClaim == NpcTradeLocalClaim.Applied && !runtime.durable)
                    npcTradeDeferredExports[pickup] = new LocalDrop { pickup = pickup, debris = debris,
                        epoch = sessionEpoch, floor = IsClient ? myFloor : hostFloorCounter };
                else
                {
                    if (runtime.native != null && ReferenceEquals(runtime.native.origin.pickup, pickup))
                    {
                        if (!ReferenceEquals(runtime.native.origin.debris, debris)
                            || (runtime.native.grounded != null && !ReferenceEquals(runtime.native.grounded, debris))) return;
                        runtime.native.grounded = debris;
                    }
                    runtime.debris = debris;
                }
            }
        }

        partial void FilterAuthorizedNpcPickup(PickupObject pickup, PlayerController player, ref bool handled)
        {
            NpcTradeReward runtime;
            if (pickup == null || !npcTradeRewardObjects.TryGetValue(pickup, out runtime)) return;
            handled = true;
            NpcTrade trade = npcTradeJournal.Find(runtime.operation);
            if (!NpcTradeRewardCurrent(runtime, trade) || trade.result == null || !CanUseLocalNpc(player)
                || trade.localClaim == NpcTradeLocalClaim.Applied
                || (runtime.native != null && runtime.native.grounded == null)) return;
            runtime.claimRequested = true;
        }

        partial void ObserveNpcAcquisitionObject(PickupAcquisition attempt, PickupObject result)
        {
            NpcTradeReward runtime = npcTradeClaimInFlight;
            if (runtime == null || !npcTradeGrantActive || !ReferenceEquals(attempt.plugin, this)
                || !ReferenceEquals(attempt.state, runtime.state) || result == null) return;
            // RecordPickupGun runs immediately after the exact native List<Gun>.Add/return,
            // before OnPickup/OnGunChanged can export this instance through an ordinary drop.
            npcTradeRewardObjects[result] = runtime;
        }

        private PickupObject CreateNpcTradeRecoveryItem(RecoveryEquipment equipment, PlayerController player)
        {
            bool previous = spawningSharedPickup;
            pickupsLocalState.spawn.Enter();
            try { return CreateRecoveryItem(equipment, player); }
            finally { pickupsLocalState.spawn.Restore(previous); }
        }

        private void MaterializeNpcTradeReward(NpcTrade trade, NpcTradeReward runtime)
        {
            if (runtime.creationAttempted || runtime.pickup != null || trade.result == null
                || trade.claim != NpcTradeClaim.None || trade.floor != (IsClient ? myFloor : hostFloorCounter)) return;
            runtime.creationAttempted = true;
            npcTradeMaterializing = runtime;
            try
            {
                runtime.pickup = CreateNpcTradeRecoveryItem(runtime.equipment, GameManager.Instance.PrimaryPlayer);
                if (!NpcTradeRewardCurrent(runtime, trade)) return;
                npcTradeRewardObjects[runtime.pickup] = runtime;
                Gun gun = runtime.pickup as Gun;
                RequireRecovery(gun != null, "NPC recovery result is not a gun.");
                RestoreNpcMergedResult(gun, runtime.equipment);
                gun.transform.position = new Vector3(trade.rewardX, trade.rewardY, trade.rewardY);
                gun.IgnoredByRat = true;
                runtime.debris = gun.DropGun(0.5f);
                if (runtime.debris != null) runtime.debris.Priority = EphemeralObject.EphemeralPriority.Critical;
            }
            catch (Exception error) { ReportNpcInteractionError(error); }
            finally { if (ReferenceEquals(npcTradeMaterializing, runtime)) npcTradeMaterializing = null; }
        }

        private static void RestoreNpcMergedResult(Gun gun, RecoveryEquipment equipment)
        {
            RequireRecovery(gun != null, "NPC recovery result is not a gun.");
            // CreateRecoveryItem already calls ApplyPickupState/ReconstructMergedVolley.
            // Do not merge the same modules twice when the ground descriptor has restored them.
            if (gun.DuctTapeMergedGunIDs == null || gun.DuctTapeMergedGunIDs.Count == 0)
                foreach (int id in equipment.mergedGuns)
                    DuctTapeItem.DuctTapeGuns(PickupObjectDatabase.GetById(id) as Gun, gun);
            int count = gun.DuctTapeMergedGunIDs == null ? 0 : gun.DuctTapeMergedGunIDs.Count;
            RequireRecovery(count == equipment.mergedGuns.Count, "NPC merged result differs from its receipt.");
            for (int i = 0; i < count; i++)
                RequireRecovery(gun.DuctTapeMergedGunIDs[i] == equipment.mergedGuns[i], "NPC merged result order differs from its receipt.");
        }

        private bool PrepareNpcMergedClaimSource(NpcTrade trade, NpcTradeReward runtime, PlayerController player)
        {
            if (runtime.pickup != null || runtime.equipment.mergedGuns.Count == 0) return true;
            if (runtime.recoverySourceAttempted) return false;
            // This is a fixed reconstruction of a committed result, not a new NPC roll.
            // Consume the attempt before Instantiate/deserialize callbacks can reenter.
            runtime.recoverySourceAttempted = true; npcTradeMaterializing = runtime;
            try
            {
                runtime.pickup = CreateNpcTradeRecoveryItem(runtime.equipment, player);
                if (!NpcTradeRewardCurrent(runtime, trade) || runtime.pickup == null) return false;
                npcTradeRewardObjects[runtime.pickup] = runtime;
                Gun gun = runtime.pickup as Gun;
                if (gun == null) return false;
                RestoreNpcMergedResult(gun, runtime.equipment);
                return NpcTradeRewardCurrent(runtime, trade);
            }
            finally { if (ReferenceEquals(npcTradeMaterializing, runtime)) npcTradeMaterializing = null; }
        }

        private bool FinishNpcTradeClaim(NpcTrade trade, NpcTradeReward runtime)
        {
            if (!NpcTradeRewardCurrent(runtime, trade) || trade.claim == NpcTradeClaim.None
                || !CanUseLocalNpc(GameManager.Instance.PrimaryPlayer)) return false;
            if (trade.localClaim == NpcTradeLocalClaim.Applied)
            {
                if (!PersistLocalNpcTrades()) return false;
                runtime.durable = true;
                CleanupNpcTradeReward(runtime);
                return true;
            }
            if (npcTradeClaimInFlight != null && !ReferenceEquals(npcTradeClaimInFlight, runtime)) return false;
            if (!runtime.nativeAttempted)
            {
                trade.localClaim = NpcTradeLocalClaim.Prepared; npcTradeJournal.RecordChange();
                if (!PersistLocalNpcTrades() || !NpcTradeRewardCurrent(runtime, trade)) return false;
                runtime.nativeAttempted = true;
            }
            npcTradeClaimInFlight = runtime;
            npcTradeGrantActive = true;
            try
            {
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                // With no surviving original, the exact fixed host result is reconstructed only
                // AFTER its durable claim commit. The existing receipt primitive calls native
                // acquisition once and witnesses its actual returned/inserted instance.
                if (!PrepareNpcMergedClaimSource(trade, runtime, player)
                    || !TryAcquireSharedPickup(runtime.state, runtime.pickup, player)) return false;
                PickupAcquisition acquired;
                if (!pickupAcquisitions.TryGetValue(runtime.state, out acquired) || !acquired.completed
                    || !PickupAcquisitionCurrent(acquired) || !PickupAcquisitionOwned(acquired)
                    || !NpcTradeRewardCurrent(runtime, trade)) return false;
                Gun gun = acquired.acquired as Gun;
                if (!acquired.random && gun != null && runtime.equipment.mergedGuns.Count > 0)
                {
                    if (gun.DuctTapeMergedGunIDs == null || gun.DuctTapeMergedGunIDs.Count != runtime.equipment.mergedGuns.Count)
                        return false;
                    for (int i = 0; i < runtime.equipment.mergedGuns.Count; i++)
                        if (gun.DuctTapeMergedGunIDs[i] != runtime.equipment.mergedGuns[i]) return false;
                }
                if (acquired.acquired != null) npcTradeRewardObjects[acquired.acquired] = runtime;
                trade.localClaim = NpcTradeLocalClaim.Applied; npcTradeJournal.RecordChange();
                npcTradeRecoveredClaims.Remove(trade.id);
                npcTradeClaimInFlight = null;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcTradeGrantActive = false; }
            if (!PersistLocalNpcTrades()) return false;
            runtime.durable = true; CleanupNpcTradeReward(runtime); return true;
        }

        private void CleanupNpcTradeReward(NpcTradeReward runtime)
        {
            // Receipt remains durable even after the acquired object is later dropped, sold or
            // consumed. Only now may its next drop enter the ordinary F/original share path.
            List<PickupObject> keys = new List<PickupObject>();
            foreach (KeyValuePair<PickupObject, NpcTradeReward> pair in npcTradeRewardObjects)
                if (ReferenceEquals(pair.Value, runtime)) keys.Add(pair.Key);
            foreach (PickupObject key in keys)
            {
                npcTradeRewardObjects.Remove(key);
                npcRewardOrigins.Remove(key); npcRewardDeliveries.Remove(key);
                LocalDrop dropped;
                if (npcTradeDeferredExports.TryGetValue(key, out dropped))
                {
                    npcTradeDeferredExports.Remove(key);
                    if (key != null && dropped.debris != null && dropped.epoch == sessionEpoch
                        && dropped.floor == (IsClient ? myFloor : hostFloorCounter)
                        && !pendingLocalDrops.ContainsKey(key.GetInstanceID()))
                    {
                        pendingLocalDrops.Add(key.GetInstanceID(), dropped);
                        GroundedLocalDrop(key.GetInstanceID(), dropped);
                    }
                }
            }
        }

        private bool RetryNpcTradePayments(NpcTrade trade)
        {
            bool unresolved = false;
            int queued = 0;
            foreach (NpcTradePayment payment in trade.payments)
            {
                bool actionExists = false;
                foreach (NpcTradeAction action in npcTradeActions.Values)
                    if (action.operation == trade.id && action.payment == payment.id) { actionExists = true; break; }
                if (!actionExists && (payment.local == NpcTradeLocalPayment.Waiting || payment.local == NpcTradeLocalPayment.Prepared))
                { payment.local = NpcTradeLocalPayment.Cancelled; npcTradeJournal.RecordChange(); }
                if (payment.stage == NpcTradePaymentStage.Uncertain || payment.local == NpcTradeLocalPayment.Uncertain)
                {
                    unresolved = true;
                    // The payer's own durable Paid receipt is the only evidence that can settle
                    // an unknown debit outcome, so it is re-sent as a receipt. A read-only query
                    // answers nothing, and asking forever would leave the reward recipe and the
                    // service held for every other payer.
                    NpcTradeCommand receipt = payment.local == NpcTradeLocalPayment.Paid
                        ? NpcTradeCommand.Payment : NpcTradeCommand.Query;
                    if (IsClient && QueueNpcTradeRequest(trade, receipt, payment.id)) queued++;
                }
                else if (payment.stage == NpcTradePaymentStage.Reserved)
                {
                    unresolved = true;
                    if (!PersistLocalNpcTrades()) return false;
                    NpcTradeCommand command = payment.local == NpcTradeLocalPayment.Waiting ? NpcTradeCommand.Reserve
                        : payment.local == NpcTradeLocalPayment.Prepared || payment.local == NpcTradeLocalPayment.Executing
                            ? NpcTradeCommand.Query : NpcTradeCommand.Payment;
                    if (IsClient) { if (QueueNpcTradeRequest(trade, command, payment.id)) queued++; }
                    else if (command == NpcTradeCommand.Payment)
                        ProcessNpcTradeCommand(trade, command, payment.id, participantId, 0);
                }
                // Rate-limited entries must not starve another paid/cancelled receipt. The
                // per-message throttle and bounded outgoing queue remain authoritative.
                if (queued >= 4) break;
            }
            return !unresolved;
        }

        private void RetryNpcTrade(NpcTrade trade)
        {
            if (trade.participant != participantId || trade.epoch != sessionEpoch || trade.branch != NpcAuthorityBranch()) return;
            if (!RetryNpcTradePayments(trade)) return;
            if (trade.proposedResult != null && trade.result == null)
            {
                if (!PersistLocalNpcTrades()) return;
                if (IsClient) QueueNpcTradeRequest(trade,
                    trade.floor == myFloor ? NpcTradeCommand.Result : NpcTradeCommand.Query, Guid.Empty);
                else if (trade.floor == hostFloorCounter)
                    ProcessNpcTradeCommand(trade, NpcTradeCommand.Result, Guid.Empty, participantId, 0);
                return;
            }
            if (trade.result == null) return;
            NpcTradeReward runtime;
            if (trade.localClaim == NpcTradeLocalClaim.Applied)
            {
                if (!PersistLocalNpcTrades()) return;
                if (npcTradeRewards.TryGetValue(trade.id, out runtime))
                { runtime.durable = true; CleanupNpcTradeReward(runtime); }
                if (trade.claim != NpcTradeClaim.Acknowledged)
                {
                    if (IsClient) QueueNpcTradeRequest(trade, NpcTradeCommand.Ack, Guid.Empty);
                    else ProcessNpcTradeCommand(trade, NpcTradeCommand.Ack, Guid.Empty, participantId, 0);
                }
                return;
            }
            if (npcTradeRewards.TryGetValue(trade.id, out runtime) && !NpcTradeRewardCurrent(runtime, trade)
                && (!runtime.nativeAttempted || npcTradeRecoveredClaims.Contains(trade.id)))
            {
                // A coherent restored preimage (or an acquisition never entered) can bind
                // the committed claim to the new world. Never discard an unknown native grant.
                npcTradeRewards.Remove(trade.id); runtime = null;
            }
            if (runtime == null)
            {
                if (trade.floor != (IsClient ? myFloor : hostFloorCounter) && trade.claim == NpcTradeClaim.None)
                {
                    if (IsClient) QueueNpcTradeRequest(trade, NpcTradeCommand.Query, Guid.Empty);
                    return;
                }
                runtime = CreateNpcTradeReward(trade, DecodeNpcTradeEquipment(trade.result));
                foreach (NpcRewardDelivery known in npcRewardDeliveries.Values)
                {
                    if (known.origin == null || known.origin.operation != trade.id || known.origin.pickup == null
                        || !NpcRewardOriginCurrent(known.origin)) continue;
                    // Never materialize beside a surviving original whose identity is ambiguous.
                    if (runtime.pickup != null || !NpcTradeCodec.Same(trade.result,
                        EncodeNpcTradeEquipment(CaptureRecoveryEquipment(known.origin.pickup)))) return;
                    runtime.pickup = known.origin.pickup; runtime.debris = known.origin.debris;
                    runtime.native = known; runtime.creationAttempted = true;
                }
                npcTradeRewards.Add(trade.id, runtime);
                if (runtime.pickup != null) npcTradeRewardObjects[runtime.pickup] = runtime;
            }
            if (!NpcTradeRewardCurrent(runtime, trade)) return;
            if (trade.claim == NpcTradeClaim.None)
            {
                MaterializeNpcTradeReward(trade, runtime);
                if (runtime.claimRequested && PersistLocalNpcTrades())
                {
                    if (IsClient) QueueNpcTradeRequest(trade, NpcTradeCommand.Claim, Guid.Empty);
                    else ProcessNpcTradeCommand(trade, NpcTradeCommand.Claim, Guid.Empty, participantId, 0);
                }
                else if (IsClient) QueueNpcTradeRequest(trade, NpcTradeCommand.Query, Guid.Empty);
                return;
            }
            if (FinishNpcTradeClaim(trade, runtime) && trade.claim != NpcTradeClaim.Acknowledged)
            {
                if (IsClient) QueueNpcTradeRequest(trade, NpcTradeCommand.Ack, Guid.Empty);
                else ProcessNpcTradeCommand(trade, NpcTradeCommand.Ack, Guid.Empty, participantId, 0);
            }
        }

        private void TickNpcTransactions()
        {
            if (!sessionStarted) return;
            TickNpcTradeNetwork();
            TickNpcTradeActions();
            if (!NpcTradeStorageReady()) return;
            if (!IsClient && !EnsureNpcHostTransactions()) return;
            if (npcTradeJournal.Count == 0 || Time.unscaledTime < npcTradeMaintenanceAt) return;
            npcTradeMaintenanceAt = Time.unscaledTime + 0.05f;
            if (npcTradePersistedGeneration != npcTradeGeneration && npcTradeClaimInFlight == null
                && !PersistLocalNpcTrades()) return;
            for (int visited = 0; visited < npcTradeJournal.Count; visited++)
            {
                if (npcTradeTickCursor >= npcTradeJournal.Count) npcTradeTickCursor = 0;
                NpcTrade trade = npcTradeJournal.At(npcTradeTickCursor++);
                if (trade.participant != participantId
                    || (trade.localClaim == NpcTradeLocalClaim.Applied && trade.claim == NpcTradeClaim.Acknowledged)) continue;
                bool finished = trade.result == null && trade.proposedResult == null;
                foreach (NpcTradePayment payment in trade.payments)
                    if (payment.stage != NpcTradePaymentStage.Cancelled) { finished = false; break; }
                if (finished) continue;
                try { RetryNpcTrade(trade); }
                catch (Exception error) { ReportNpcInteractionError(error); }
                break;
            }
        }

        private void ResetNpcTradeRuntime()
        {
            npcTradeActions.Clear(); npcTradeJournal.ClearResume();
            npcTradeRewards.Clear(); npcTradeRewardObjects.Clear(); npcTradeDeferredExports.Clear();
            npcTradeClaimInFlight = npcTradeMaterializing = null;
            npcTradeInbox.Clear(); npcTradeOutgoing.Clear(); npcTradeNextSend.Clear();
            npcTradeJournal.ClearReceipts();
            npcTradeGrantActive = false; npcTradeMaintenanceAt = 0f; npcTradeTickCursor = 0;
        }

        private const byte RecoveryKindNpcHost = NpcHostJournalPolicy.RecoveryKind;
        private const ushort NpcHostJournalFormat = NpcHostJournalPolicy.Format;
        private bool npcHostJournalWriting
        {
            get { return npcTradeStorageTail.hostJournalWriting; }
            set { npcTradeStorageTail.hostJournalWriting = value; }
        }
        private EtgMultiplayerNpcJournalRetryCore npcJournalRetry { get { return npcTradeStorageTail.hostJournalRetry; } }
        private HostNpcJournalGenerationCore npcHostJournalClock { get { return npcTradeStorageTail.hostJournalClock; } }
        private int npcHostJournalGeneration { get { return npcHostJournalClock.Current; } }

        private sealed class HostNpcJournalGenerationCore
        {
            private int npcHostJournalGeneration;

            public int Current { get { return npcHostJournalGeneration; } }

            public void InvalidateSnapshot() { npcHostJournalGeneration++; }
        }

        private sealed class NpcHostJournal
        {
            public Guid host, branch;
            public uint epoch;
            public int floor;
            public RecoveryInventory inventory;
            public CrestRecoverySnapshot crest;
            public List<NpcContribution> records;
            public byte[] transactions = new byte[0];
        }

        private bool PersistNpcContributionState()
        {
            if (IsClient) return PersistClientRecovery();
            npcJournalRetry.MarkDirty();
            npcHostJournalClock.InvalidateSnapshot();
            return PersistNpcHostJournal();
        }

        private bool NpcHostJournalCurrent(PlayerController player, Guid host, Guid branch, uint epoch, int floor)
        {
            return !IsClient && sessionStarted && recoveryRuntimeEnabled && currentFloorDescriptor != null
                && !string.IsNullOrEmpty(recoveryDirectory) && host != Guid.Empty && branch != Guid.Empty
                && participantId == host && CurrentBranchId() == branch && sessionEpoch == epoch
                && hostFloorCounter == floor && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && !GameManager.Instance.IsLoadingLevel && player != null
                && player == GameManager.Instance.PrimaryPlayer && player.healthHaver != null
                && !settlementPending && !settlementFinalized && !ClientRecoveryBlocked && !CheckpointLocalBlocked;
        }

        private string NpcHostJournalPath(Guid host, Guid branch, uint epoch)
        {
            return System.IO.Path.Combine(recoveryDirectory, "npc-host-" + host.ToString("N") + "-"
                + branch.ToString("N") + "-" + epoch.ToString("x8") + ".bin");
        }

        // One save attempt. Native sampling and the physical store stay here; no snapshot is shared by attempts.
        private struct NpcHostJournalWrite : NpcTradeStorageFlow.IHostWriter
        {
            private readonly EtgMultiplayerPlugin owner;
            private readonly PlayerController player;
            private readonly Guid host, branch;
            private readonly uint epoch;
            private readonly int floor;
            private NpcHostJournal journal;
            private string path;

            internal NpcHostJournalWrite(EtgMultiplayerPlugin owner)
            {
                this.owner = owner;
                player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
                host = owner.participantId; branch = owner.CurrentBranchId();
                epoch = owner.sessionEpoch; floor = owner.hostFloorCounter;
                journal = null; path = null;
            }

            public int Generation { get { return owner.npcHostJournalGeneration; } }
            public bool Current { get { return owner.NpcHostJournalCurrent(player, host, branch, epoch, floor); } }

            public byte[] CapturePayload()
            {
                journal = new NpcHostJournal { host = host, branch = branch, epoch = epoch, floor = floor };
                journal.inventory = owner.CaptureCrestRecoveryInventory(player, out journal.crest);
                journal.records = owner.CaptureNpcContributions(journal.inventory);
                owner.CaptureNpcHostTransactions(journal);
                return EncodeNpcHostJournal(journal);
            }

            public byte[] ReadPrevious(out bool exists)
            {
                path = owner.NpcHostJournalPath(host, branch, epoch);
                byte[] previous = ReadRecoveryFile(path, RecoveryKindNpcHost);
                exists = NpcHostJournalExists(path);
                return previous;
            }

            public void ValidatePrevious(byte[] previous)
            {
                ValidateNpcHostSuccessor(DecodeNpcHostJournal(previous), journal);
            }

            public void Write(byte[] payload) { WriteRecoveryFile(path, RecoveryKindNpcHost, payload); }
        }

        private static bool NpcHostJournalExists(string path) { return System.IO.File.Exists(path); }

        private bool PersistNpcHostJournal()
        {
            if (npcHostJournalWriting) return false;
            npcHostJournalWriting = true;
            try
            {
                if (!NpcTradeStorageFlow.PersistHostJournal(new NpcHostJournalWrite(this))) return false;
                npcJournalRetry.MarkSaved();
                return true;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcHostJournalWriting = false; }
        }

        private static bool SameNpcHostPayload(byte[] first, byte[] second)
        {
            return NpcHostJournalPolicy.SamePayload(first, second);
        }

        private static void ValidateNpcHostJournal(NpcHostJournal journal)
        {
            RequireRecovery(journal != null && NpcHostJournalPolicy.Valid(journal.host, journal.branch, journal.epoch, journal.floor),
                "Invalid NPC host journal identity.");
            NpcTradeStorageFlow.ValidateHostTransactions(journal.transactions, journal.host, journal.branch, journal.epoch, journal.floor);
            ValidateNpcContributionInventory(journal.records, journal.host, journal.inventory);
            ValidateCrestRecovery(journal.crest, journal.inventory, journal.host, journal.epoch, journal.floor);
            foreach (NpcContribution record in journal.records)
                RequireRecovery(record.epoch == journal.epoch && record.floor <= journal.floor,
                    "NPC host journal contains foreign floor or epoch evidence.");
        }

        private static void ValidateNpcHostSuccessor(NpcHostJournal previous, NpcHostJournal next)
        {
            RequireRecovery(NpcHostJournalPolicy.IsSuccessor(previous.host, previous.branch,
                previous.epoch, previous.floor, next.host, next.branch, next.epoch, next.floor),
                "NPC host journal identity or floor regressed; preserved.");
            NpcTradeCodec.ValidateSuccessor(NpcTradeCodec.DecodeOptional(previous.transactions),
                NpcTradeCodec.DecodeOptional(next.transactions));
            if (previous.crest != null)
                NpcHostJournalPolicy.ValidateCommitments(previous.crest.transactions,
                    next.crest == null ? null : next.crest.transactions);
            foreach (NpcContribution old in previous.records)
            {
                NpcContribution current = next.records.Find(delegate(NpcContribution item) { return item.id == old.id; });
                RequireRecovery(current != null && current.participant == old.participant
                    && current.originEpoch == old.originEpoch && current.floor == old.floor
                    && current.service == old.service && current.position.x == old.position.x
                    && current.position.y == old.position.y && SameNpcEquipment(current.equipment, old.equipment)
                    && (old.operation == Guid.Empty || current.operation == old.operation)
                    && (old.rewardId < 0 || (current.rewardId == old.rewardId && current.requestedId == old.requestedId))
                    && (old.rewardEquipment == null || (current.rewardEquipment != null
                        && SameNpcEquipment(current.rewardEquipment, old.rewardEquipment)))
                    && NpcHostJournalPolicy.RetainsEvidence(old.rewardEvidence, current.rewardEvidence,
                        old.debit == NpcDebitEvidence.Prepared, current.debit == NpcDebitEvidence.Prepared),
                    "NPC host journal would lose existing evidence; preserved.");
            }
        }

        private static byte[] EncodeNpcHostJournal(NpcHostJournal journal)
        {
            ValidateNpcHostJournal(journal);
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream())
            using (System.IO.BinaryWriter writer = new System.IO.BinaryWriter(stream))
            {
                RecoveryPickupRefs refs = RecoveryPickupRefs.WriteHeader(writer);
                writer.Write(journal.host.ToByteArray()); writer.Write(journal.branch.ToByteArray());
                writer.Write(journal.epoch); writer.Write(journal.floor);
                byte[] inventory = EncodeRecoveryInventory(journal.inventory, refs);
                writer.Write(inventory.Length); writer.Write(inventory);
                WriteNpcContributions(writer, journal.records, refs);
                WriteNpcTradeJournal(writer, journal.transactions, refs);
                if (refs.Stamped || journal.crest != null) WriteCrestRecovery(writer, journal.crest);
                RequireRecovery(stream.Length <= MaxRecoveryBytes, "NPC host journal is too large.");
                return stream.ToArray();
            }
        }

        private static NpcHostJournal DecodeNpcHostJournal(byte[] payload)
        {
            RequireRecovery(payload != null && payload.Length <= MaxRecoveryBytes, "Invalid NPC host journal payload.");
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream(payload, false))
            using (System.IO.BinaryReader reader = new System.IO.BinaryReader(stream))
            {
                RecoveryPickupRefs refs = RecoveryPickupRefs.ReadHeader(reader);
                NpcHostJournal journal = new NpcHostJournal {
                    host = new Guid(reader.ReadBytes(16)), branch = new Guid(reader.ReadBytes(16)),
                    epoch = reader.ReadUInt32(), floor = reader.ReadInt32() };
                int length = reader.ReadInt32();
                RequireRecovery(length >= 0 && length <= stream.Length - stream.Position, "Invalid NPC host inventory length.");
                journal.inventory = DecodeRecoveryInventory(reader.ReadBytes(length), refs);
                journal.records = ReadNpcContributions(reader, refs);
                journal.transactions = ReadNpcTradeJournal(reader, refs);
                RequireRecovery(!refs.Stamped || stream.Position < stream.Length, "Missing NPC host crest presence.");
                journal.crest = ReadCrestRecovery(reader);
                RequireRecovery(stream.Position == stream.Length, "Unexpected NPC host journal suffix.");
                ValidateNpcHostJournal(journal);
                return journal;
            }
        }

        partial void CaptureNpcHostTransactions(NpcHostJournal journal);

        private void TickNpcHostJournal(float dt)
        {
            if (IsClient || !sessionStarted || !npcJournalRetry.TryScheduleRetry(dt)) return;
            PersistNpcHostJournal();
        }

        private readonly NpcTradeJournalManager npcTradeJournal = new NpcTradeJournalManager();
        private int npcTradeGeneration { get { return npcTradeJournal.Generation; } }

        private sealed class NpcTradeStorageTailState
        {
            internal bool hostJournalWriting;
            internal readonly EtgMultiplayerNpcJournalRetryCore hostJournalRetry = new EtgMultiplayerNpcJournalRetryCore();
            internal readonly HostNpcJournalGenerationCore hostJournalClock = new HostNpcJournalGenerationCore();
            internal List<NpcTrade> npcTradeHostCandidate;
            internal Guid npcTradeLoadedBranch;
            internal uint npcTradeLoadedEpoch;
            internal bool npcTradeLoading, npcTradeWriting;
        }

        private readonly NpcTradeStorageTailState npcTradeStorageTail = new NpcTradeStorageTailState();

        private readonly HashSet<NpcGunPayment> npcTradeNativePayments = new HashSet<NpcGunPayment>();
        private readonly HashSet<Guid> npcTradeRecoveredClaims = new HashSet<Guid>();
        private bool npcTradeGrantActive, npcTradeHostInventoryMismatch;
        private int npcTradePersistedGeneration = -1;

        private static void ValidateNpcTradeEquipment(RecoveryEquipment equipment)
        {
            RequireRecovery(equipment != null && equipment.state != null && equipment.state.kind == 1
                && equipment.state.mergedGunIds.Count == equipment.mergedGuns.Count,
                "NPC equipment has inconsistent merged descriptors.");
            for (int i = 0; i < equipment.mergedGuns.Count; i++)
                RequireRecovery(equipment.state.mergedGunIds[i] == equipment.mergedGuns[i],
                    "NPC equipment has inconsistent merged order.");
        }

        private static byte[] EncodeNpcTradeEquipment(RecoveryEquipment equipment, RecoveryPickupRefs refs = null)
        {
            ValidateNpcTradeEquipment(equipment);
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream())
            using (System.IO.BinaryWriter writer = new System.IO.BinaryWriter(stream))
            {
                WriteRecoveryEquipment(writer, new List<RecoveryEquipment> { equipment }, 1, refs);
                byte[] bytes = stream.ToArray();
                RequireRecovery(bytes.Length <= NpcTradeCodec.MaxEquipment, "NPC equipment exceeds the wire bound.");
                return bytes;
            }
        }

        private static RecoveryEquipment DecodeNpcTradeEquipment(byte[] bytes, RecoveryPickupRefs refs = null)
        {
            RequireRecovery(bytes != null && bytes.Length <= NpcTradeCodec.MaxEquipment, "Missing NPC equipment receipt.");
            using (System.IO.MemoryStream stream = new System.IO.MemoryStream(bytes, false))
            using (System.IO.BinaryReader reader = new System.IO.BinaryReader(stream))
            {
                List<RecoveryEquipment> values = new List<RecoveryEquipment>();
                ReadRecoveryEquipment(reader, values, 1, 1, refs);
                RequireRecovery(values.Count == 1 && stream.Position == stream.Length, "Malformed NPC equipment receipt.");
                ValidateNpcTradeEquipment(values[0]);
                return values[0];
            }
        }

        // The running ledger always owns local-ID receipts. Only the enclosing journal's
        // reader/writer projects them; the live receipt map and its cache are independent.
        private static void WriteNpcTradeJournal(System.IO.BinaryWriter writer, byte[] bytes, RecoveryPickupRefs refs)
        {
            // The client journal runs at 2 Hz, even when only position changed. Reuse the last
            // validated encoding for this directory, never a caller-owned mutable trade image.
            if (refs.storedTrades != null && NpcTradeCodec.Same(bytes, refs.localTrades))
            {
                writer.Write(refs.storedTrades.Length); writer.Write(refs.storedTrades);
                return;
            }
            byte[] snapshot = bytes == null ? null : (byte[])bytes.Clone();
            byte[] stored = NpcTradeCodec.WriteJournal(writer, snapshot, (receipt, writing) =>
                EncodeNpcTradeEquipment(DecodeNpcTradeEquipment(receipt), refs));
            refs.localTrades = snapshot; refs.storedTrades = stored;
        }

        private static byte[] ReadNpcTradeJournal(System.IO.BinaryReader reader, RecoveryPickupRefs refs)
        {
            if (refs == null) return NpcTradeCodec.ReadJournal(reader);
            return NpcTradeCodec.ReadJournal(reader, (receipt, writing) =>
                EncodeNpcTradeEquipment(DecodeNpcTradeEquipment(receipt, refs)));
        }

        private Guid NpcAuthorityBranch()
        {
            // No locally derived fallback may be used as a native-debit authorization.
            return IsClient ? currencyState.incomeBranchAuthority : CurrentBranchId();
        }

        private bool NpcTradeStorageReady()
        {
            return sessionStarted && recoveryRuntimeEnabled && currentFloorDescriptor != null
                && !string.IsNullOrEmpty(recoveryDirectory) && participantId != Guid.Empty
                && NpcAuthorityBranch() != Guid.Empty && GameManager.HasInstance
                && CanUseLocalNpc(GameManager.Instance.PrimaryPlayer);
        }

        private void AssertNpcTradeInventoryCapture()
        {
            // In particular, a pickup callback must not save the new inventory with the OLD
            // claim marker. A Prepared claim on disk always describes its pre-native image.
            RequireRecovery(npcTradeNativePayments.Count == 0 && !npcTradeGrantActive && npcTradeClaimInFlight == null,
                "NPC native mutation is still in progress; inventory snapshot deferred.");
        }

        private byte[] CaptureLocalNpcTrades()
        {
            AssertNpcTradeInventoryCapture();
            return npcTradeJournal.CaptureLocal(npcTradeStorageTail.npcTradeHostCandidate, participantId);
        }

        partial void CaptureNpcHostTransactions(NpcHostJournal journal)
        {
            journal.transactions = npcTradeJournal.Encode(npcTradeStorageTail.npcTradeHostCandidate);
        }

        private void ValidateNpcTradeAssets(NpcTrade trade)
        {
            foreach (NpcTradePayment payment in trade.payments)
            {
                RecoveryEquipment equipment = DecodeNpcTradeEquipment(payment.equipment);
                RequireRecovery(PickupObjectDatabase.GetById(equipment.state.pickupId) is Gun, "Missing NPC payment gun asset.");
            }
            if (trade.result != null)
            {
                RecoveryEquipment equipment = DecodeNpcTradeEquipment(trade.result);
                RequireRecovery(PickupObjectDatabase.GetById(equipment.state.pickupId) is Gun, "Missing NPC result gun asset.");
            }
        }

        partial void RestoreNpcTradeCheckpoint(CheckpointPlayer player)
        {
            RestoreLocalNpcTrades(player.npcTransactions);
        }

        private void RestoreLocalNpcTrades(byte[] bytes)
        {
            InstallLocalNpcTrades(PrepareLocalNpcTrades(bytes));
        }

        private sealed class PreparedNpcTradeRestore
        {
            public List<NpcTrade> trades;
            public readonly HashSet<Guid> recoveredClaims = new HashSet<Guid>();
        }

        private PreparedNpcTradeRestore PrepareLocalNpcTrades(byte[] bytes)
        {
            List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(bytes);
            PreparedNpcTradeRestore prepared = new PreparedNpcTradeRestore();
            NpcTradeCodec.ValidateOwner(bytes, participantId, sessionEpoch, IsClient ? myFloor : hostFloorCounter);
            foreach (NpcTrade trade in restored) ValidateNpcTradeAssets(trade);
            foreach (NpcTrade trade in restored)
                NpcTradeStorageFlow.RecoverLocalEvidence(trade, prepared.recoveredClaims);
            if (!IsClient) restored = NpcTradeStorageFlow.MergeHostRestore(npcTradeJournal.Snapshot(), restored);
            prepared.trades = restored;
            return prepared;
        }

        private void InstallLocalNpcTrades(PreparedNpcTradeRestore restored)
        {
            foreach (Guid id in restored.recoveredClaims) npcTradeRecoveredClaims.Add(id);
            npcTradeJournal.BeginRestore(restored.trades);
            npcTradeJournal.RecordChange();
        }

        private static void MergeNpcTradeLocalEvidence(NpcTrade target, NpcTrade local)
        {
            NpcTradeStorageFlow.MergeLocalEvidence(target, local);
        }

        // This is the actual within-branch READ consumer of kind-4 journals. It restores
        // reservations, result identities and ACK terminals before another request may commit.
        // It deliberately does not overlay the journal's inventory on an older world snapshot.
        private bool EnsureNpcHostTransactions()
        {
            if (IsClient) return false;
            Guid host = participantId, branch = CurrentBranchId();
            if (npcTradeStorageTail.npcTradeLoadedBranch == branch && npcTradeStorageTail.npcTradeLoadedEpoch == sessionEpoch) return true;
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (!NpcHostJournalCurrent(player, host, branch, sessionEpoch, hostFloorCounter)) return false;
            if (npcTradeStorageTail.npcTradeLoading || npcTradeStorageTail.npcTradeWriting) return false;
            npcTradeStorageTail.npcTradeLoading = true;
            try
            {
                uint epoch = sessionEpoch; int floor = hostFloorCounter; int generation = npcTradeGeneration;
                object dungeon = GameManager.Instance.Dungeon;
                string path = NpcHostJournalPath(host, branch, epoch);
                if (NpcHostJournalExists(path))
                {
                    byte[] bytes = ReadRecoveryFile(path, RecoveryKindNpcHost);
                    RequireRecovery(bytes != null, "Existing NPC host journal is invalid; not replaced.");
                    NpcHostJournal journal = DecodeNpcHostJournal(bytes);
                    RequireRecovery(journal.host == host && journal.branch == branch && journal.epoch == epoch
                        && journal.floor <= floor, "NPC host journal belongs to another world.");
                    List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(journal.transactions);
                    foreach (NpcTrade trade in restored) ValidateNpcTradeAssets(trade);
                    RecoveryInventory currentInventory = CaptureRecoveryInventory(player);
                    byte[] inventory = EncodeRecoveryInventory(currentInventory);
                    if (!NpcHostJournalCurrent(player, host, branch, epoch, floor) || generation != npcTradeGeneration
                        || !ReferenceEquals(dungeon, GameManager.Instance.Dungeon)) return false;
                    // Query remains available. New native mutations cannot use a mixed-vintage
                    // host inventory; a coherent checkpoint continuation creates its own branch.
                    npcTradeHostInventoryMismatch = journal.floor != floor
                        || !NpcTradeCodec.Same(inventory, EncodeRecoveryInventory(journal.inventory));
                    RequireRecovery(npcContributions.Count == 0 || SameNpcHostPayload(
                        EncodeNpcHostJournal(new NpcHostJournal { host = journal.host, branch = journal.branch,
                            epoch = journal.epoch, floor = journal.floor, inventory = journal.inventory,
                            records = CaptureNpcContributions(currentInventory), transactions = journal.transactions,
                            crest = journal.crest }), EncodeNpcHostJournal(journal)),
                        "Runtime NPC evidence conflicts with the durable branch.");
                    if (npcContributions.Count == 0) RestoreNpcContributionRecords(journal.records);
                    npcTradeJournal.BeginRestore(restored);
                    foreach (NpcTrade trade in npcTradeJournal)
                    {
                        pickupGrantAndIdentity.ObserveTradePickup(trade.pickupId);
                        if (trade.participant != participantId) continue;
                        NpcTradeStorageFlow.RecoverLocalEvidence(trade, npcTradeRecoveredClaims);
                    }
                    RestoreCrestTransactions(journal.crest);
                }
                npcTradeStorageTail.npcTradeLoadedBranch = branch; npcTradeStorageTail.npcTradeLoadedEpoch = epoch; npcTradeJournal.RecordChange();
                return true;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcTradeStorageTail.npcTradeLoading = false; }
        }

        private bool PersistLocalNpcTrades()
        {
            if (!NpcTradeStorageReady() || npcTradeNativePayments.Count != 0 || npcTradeGrantActive
                || npcTradeClaimInFlight != null) return false;
            int generation = npcTradeGeneration;
            if (IsClient && generation == npcTradePersistedGeneration) return true;
            bool saved;
            if (IsClient) saved = PersistClientRecovery();
            else
            {
                if (!EnsureNpcHostTransactions() || npcTradeHostInventoryMismatch) return false;
                generation = npcTradeGeneration;
                if (generation == npcTradePersistedGeneration) return true;
                saved = PersistNpcContributionState();
            }
            if (!saved || generation != npcTradeGeneration) return false;
            npcTradePersistedGeneration = generation;
            return true;
        }

        private bool CommitNpcHostTransactions(List<NpcTrade> candidate)
        {
            if (!EnsureNpcHostTransactions() || npcTradeStorageTail.npcTradeWriting || npcTradeHostInventoryMismatch) return false;
            npcTradeStorageTail.npcTradeWriting = true;
            uint epoch = sessionEpoch; Guid host = participantId, branch = CurrentBranchId();
            int generation = npcTradeGeneration, floor = hostFloorCounter;
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            object dungeon = GameManager.Instance.Dungeon;
            try
            {
                npcTradeJournal.ValidateSuccessor(candidate);
                npcTradeStorageTail.npcTradeHostCandidate = candidate;
                if (!PersistNpcContributionState()) return false;
                if (!NpcHostJournalCurrent(player, host, branch, epoch, floor) || generation != npcTradeGeneration
                    || !ReferenceEquals(dungeon, GameManager.Instance.Dungeon))
                {
                    // The atomic write may have succeeded. Force the read consumer before any
                    // subsequent decision instead of continuing from the pre-write RAM table.
                    npcTradeStorageTail.npcTradeLoadedBranch = Guid.Empty; npcTradeStorageTail.npcTradeLoadedEpoch = 0;
                    return false;
                }
                if (!npcTradeJournal.TryPublish(generation, candidate)) return false;
                npcTradePersistedGeneration = npcTradeGeneration;
                return true;
            }
            catch (Exception error) { ReportNpcInteractionError(error); return false; }
            finally { npcTradeStorageTail.npcTradeHostCandidate = null; npcTradeStorageTail.npcTradeWriting = false; }
        }

        private byte[] CaptureHostNpcTrades()
        {
            AssertNpcTradeInventoryCapture();
            RequireRecovery(!npcTradeHostInventoryMismatch && !npcTradeStorageTail.npcTradeWriting,
                "NPC host authority is not ready for a coherent checkpoint.");
            if (sessionStarted && !string.IsNullOrEmpty(recoveryDirectory)
                && NpcHostJournalExists(NpcHostJournalPath(participantId, CurrentBranchId(), sessionEpoch)))
                RequireRecovery(EnsureNpcHostTransactions(), "NPC host journal has not been consumed.");
            return npcTradeJournal.Encode();
        }

        private void RestoreHostNpcTrades(HostCheckpoint checkpoint)
        {
            List<NpcTrade> restored = NpcTradeCodec.DecodeOptional(checkpoint.npcTransactions);
            Guid branch = CurrentBranchId();
            foreach (NpcTrade trade in restored)
            {
                RequireRecovery(trade.host == participantId && trade.floor < checkpoint.floor.generation,
                    "NPC authority checkpoint belongs to another host or floor.");
                NpcTradeStorageFlow.RebaseHostTrade(trade, sessionEpoch, branch);
            }
            npcTradeJournal.BeginRestore(restored); npcTradeStorageTail.npcTradeLoadedEpoch = sessionEpoch; npcTradeStorageTail.npcTradeLoadedBranch = branch;
            checkpoint.npcTransactions = NpcTradeCodec.Encode(restored);
            checkpoint.incomeBranch = branch;
            foreach (NpcTrade trade in restored)
                pickupGrantAndIdentity.ObserveTradePickup(trade.pickupId);
            npcTradeHostInventoryMismatch = false; npcTradeJournal.RecordChange();
            foreach (CheckpointPlayer player in checkpoint.players.Values)
            {
                List<NpcTrade> local = NpcTradeCodec.DecodeOptional(player.npcTransactions);
                NpcTradeStorageFlow.RebaseRecipient(local, npcTradeJournal, sessionEpoch, branch);
                player.npcTransactions = NpcTradeCodec.Encode(local);
            }
        }

        partial void ResetNpcTransactions()
        {
            npcTradeJournal.ClearTransactions(); npcTradeStorageTail.npcTradeHostCandidate = null;
            npcTradeNativePayments.Clear(); npcTradeRecoveredClaims.Clear();
            npcTradeStorageTail.npcTradeLoadedBranch = Guid.Empty; npcTradeStorageTail.npcTradeLoadedEpoch = 0;
            npcTradeHostInventoryMismatch = false; npcTradeJournal.RecordChange();
            ResetNpcTradeRuntime();
        }
    }
}
