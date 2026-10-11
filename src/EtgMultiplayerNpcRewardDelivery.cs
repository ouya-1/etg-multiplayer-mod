using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcRewardDelivery
        {
            public NpcRewardOrigin origin;
            public DebrisObject grounded;
            public NetPickup entry;
            public bool routing, published;
            public float retryAt;
        }

        private static readonly FieldInfo NpcMuncherGunsTossed =
            AccessTools.Field(typeof(GunberMuncherController), "m_gunsTossed");
        private readonly Dictionary<PickupObject, NpcRewardDelivery> npcRewardDeliveries =
            new Dictionary<PickupObject, NpcRewardDelivery>();

        partial void HandleNpcRewardGrounded(PickupObject pickup, DebrisObject debris, ref bool handled)
        {
            HandleAuthorizedNpcGrounded(pickup, debris, ref handled);
            if (handled) return;
            NpcRewardOrigin origin;
            if (!npcRewardOrigins.TryGetValue(pickup, out origin) || !ReferenceEquals(origin.pickup, pickup)) return;
            // Provenance intercepts classification, never supplies permission by itself.
            handled = true;
            NpcRewardDelivery delivery = GetNpcRewardDelivery(origin);
            if (delivery.grounded != null && !ReferenceEquals(delivery.grounded, debris)) return;
            delivery.grounded = debris;
            TryRouteNpcReward(delivery);
        }

        private NpcRewardDelivery GetNpcRewardDelivery(NpcRewardOrigin origin)
        {
            NpcRewardDelivery delivery;
            if (!npcRewardDeliveries.TryGetValue(origin.pickup, out delivery))
            {
                delivery = new NpcRewardDelivery { origin = origin };
                npcRewardDeliveries.Add(origin.pickup, delivery);
            }
            return delivery;
        }

        partial void QueueNpcRewardDelivery(NpcRewardOrigin origin)
        {
            if (origin.pickup == null) return;
            NpcRewardOrigin known;
            if (!npcRewardOrigins.TryGetValue(origin.pickup, out known) || !ReferenceEquals(known, origin)) return;
            TryRouteNpcReward(GetNpcRewardDelivery(origin));
        }

        private bool NpcRewardDeliveryCurrent(NpcRewardDelivery delivery)
        {
            NpcRewardOrigin origin = delivery.origin;
            return !IsClient && NpcRewardOriginCurrent(origin) && origin.owner != null
                && origin.pickup != null && origin.debris != null && delivery.grounded != null
                && ReferenceEquals(delivery.grounded, origin.debris)
                && origin.operation != Guid.Empty && participantId != Guid.Empty
                && CanUseLocalNpc(origin.player);
        }

        private RecoveryEquipment ValidateNpcRewardDelivery(NpcRewardDelivery delivery)
        {
            if (!NpcRewardDeliveryCurrent(delivery)) return null;
            NpcRewardOrigin origin = delivery.origin;
            int count = 0;
            RecoveryEquipment result = null;
            foreach (NpcContribution record in npcContributions)
            {
                if (record.operation != origin.operation) continue;
                NpcGunPayment payment = record.payment;
                if (record.participant != participantId || record.epoch != sessionEpoch
                    || record.floor != hostFloorCounter || record.debit != NpcDebitEvidence.Removed
                    || record.rewardEvidence != NpcRewardEvidence.Returned || record.rewardEquipment == null
                    || !ReferenceEquals(record.reward, origin.pickup) || record.rewardId != origin.pickup.PickupObjectId
                    || payment == null || !payment.removed || !NpcGunPaymentCurrent(payment)
                    || !ReferenceEquals(payment.owner, origin.owner) || !ReferenceEquals(payment.player, origin.player)
                    || (result != null && !SameNpcEquipment(result, record.rewardEquipment))) return null;
                result = record.rewardEquipment;
                count++;
            }
            GunberMuncherController muncher = origin.owner as GunberMuncherController;
            if (muncher != null)
            {
                if (muncher.RequiredNumberOfGuns == 2)
                {
                    if (count != 2) return null;
                }
                else if (count < 1 || NpcMuncherGunsTossed == null
                    || (int)NpcMuncherGunsTossed.GetValue(muncher) < muncher.RequiredNumberOfGuns) return null;
            }
            else if (!(origin.owner is WitchCauldronController) || count != 1) return null;
            return result;
        }

        private void TryRouteNpcReward(NpcRewardDelivery delivery)
        {
            bool handled = false;
            RouteAuthorizedNpcReward(delivery, ref handled);
            if (handled) return;
            if (delivery.routing || delivery.published || Time.unscaledTime < delivery.retryAt) return;
            delivery.routing = true;
            delivery.retryAt = Time.unscaledTime + 0.5f;
            try
            {
                RecoveryEquipment equipment = ValidateNpcRewardDelivery(delivery);
                if (equipment == null) return;
                PickupObject pickup = delivery.origin.pickup;
                if (delivery.entry == null)
                {
                    if (netPickupsById.Count >= 512) return;
                    if (netPickupsByObject.ContainsKey(pickup.GetInstanceID())) return;
                    if (!SameNpcEquipment(equipment, CaptureRecoveryEquipment(pickup))) return;
                    if (!PersistNpcContributionState() || ValidateNpcRewardDelivery(delivery) == null) return;
                    // Revalidate callbacks from capture/write before allocating the one network identity.
                    if (!SameNpcEquipment(equipment, CaptureRecoveryEquipment(pickup))) return;
                    RecoveryEquipment current = ValidateNpcRewardDelivery(delivery);
                    if (current == null || !SameNpcEquipment(equipment, current)) return;
                    int id = nextPickupNetId++;
                    if (id <= 0) throw new InvalidOperationException("NPC reward pickup identity exhausted.");
                    delivery.entry = new NetPickup { netId = id, pickupObjectId = pickup.PickupObjectId,
                        pickup = pickup, debris = delivery.grounded, state = equipment.state,
                        owner = participantId, position = pickup.transform.position };
                }
                // Track/Publish may throw after mutating their maps. Retry the same entry, never a new result.
                NetPickup existing;
                if ((netPickupsById.TryGetValue(delivery.entry.netId, out existing) && !ReferenceEquals(existing, delivery.entry))
                    || (netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out existing)
                        && !ReferenceEquals(existing, delivery.entry))) return;
                TrackPickup(delivery.entry);
                if (!NpcRewardDeliveryCurrent(delivery)) return;
                PublishPickupDefinition(delivery.entry);
                if (NpcRewardDeliveryCurrent(delivery)) delivery.published = true;
            }
            catch (Exception e) { ReportNpcInteractionError(e); }
            finally { delivery.routing = false; }
        }

        partial void NpcRewardPickupGate(PickupObject pickup, ref bool blocked)
        {
            bool handled = false;
            AuthorizedNpcRewardGate(pickup, ref handled, ref blocked);
            if (handled) return;
            NpcRewardOrigin origin;
            if (!npcRewardOrigins.TryGetValue(pickup, out origin) || !ReferenceEquals(origin.pickup, pickup)) return;
            NpcRewardDelivery delivery;
            NetPickup entry;
            blocked = !npcRewardDeliveries.TryGetValue(pickup, out delivery) || !delivery.published
                || !NpcRewardDeliveryCurrent(delivery)
                || !netPickupsByObject.TryGetValue(pickup.GetInstanceID(), out entry)
                || !ReferenceEquals(entry, delivery.entry);
        }

        partial void TickNpcRewardDelivery()
        {
            if (npcRewardDeliveries.Count == 0) return;
            // Serialization and native callbacks may replace/reset collections.
            foreach (NpcRewardDelivery delivery in new List<NpcRewardDelivery>(npcRewardDeliveries.Values))
            {
                if (delivery.origin.pickup == null || !NpcRewardOriginCurrent(delivery.origin))
                {
                    npcRewardDeliveries.Remove(delivery.origin.pickup);
                    continue;
                }
                TryRouteNpcReward(delivery);
            }
        }

        partial void CommitNpcRewardPickup(PickupObject pickup)
        {
            if (pickup == null) return;
            NpcRewardDelivery delivery;
            if (!npcRewardDeliveries.TryGetValue(pickup, out delivery) || !delivery.published) return;
            npcRewardDeliveries.Remove(pickup);
            npcRewardOrigins.Remove(pickup);
            // A later player drop of this same gun is an ordinary owned drop. The contribution's
            // first-result reference still prevents this operation from producing another gun.
        }

        partial void HandleAuthorizedNpcGrounded(PickupObject pickup, DebrisObject debris, ref bool handled);
        partial void RouteAuthorizedNpcReward(NpcRewardDelivery delivery, ref bool handled);
        partial void AuthorizedNpcRewardGate(PickupObject pickup, ref bool handled, ref bool blocked);

        partial void ResetNpcRewardDelivery()
        {
            npcRewardDeliveries.Clear();
        }
    }
}
