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
    }
}
