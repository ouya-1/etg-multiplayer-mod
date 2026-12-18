using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // Origin and the network entry are private plugin types. The binding keeps their
    // exact identities; the ledger owns landing, publication gates and retirement.
    internal abstract class NpcRewardDeliveryState<TOrigin>
    {
        internal TOrigin origin;
        internal DebrisObject grounded;
        internal bool routing, published;
        internal float retryAt;

        internal abstract PickupObject Pickup { get; }
        internal abstract bool OriginCurrent(EtgMultiplayerPlugin plugin);
        internal abstract bool CanClaim(EtgMultiplayerPlugin plugin, PickupObject pickup);
        internal abstract void Route(EtgMultiplayerPlugin plugin);
    }

    internal sealed class NpcRewardDeliveryCore<TOrigin, TDelivery>
        where TOrigin : class
        where TDelivery : NpcRewardDeliveryState<TOrigin>, new()
    {
        private readonly Dictionary<PickupObject, TDelivery> deliveries =
            new Dictionary<PickupObject, TDelivery>();

        internal Dictionary<PickupObject, TDelivery>.ValueCollection Values { get { return deliveries.Values; } }

        internal bool TryGetValue(PickupObject pickup, out TDelivery delivery)
        {
            return deliveries.TryGetValue(pickup, out delivery);
        }

        private TDelivery GetOrCreate(PickupObject pickup, TOrigin origin)
        {
            TDelivery delivery;
            if (!TryGetValue(pickup, out delivery))
            {
                delivery = new TDelivery { origin = origin };
                deliveries.Add(pickup, delivery);
            }
            return delivery;
        }

        internal void Ground(EtgMultiplayerPlugin plugin, PickupObject pickup, TOrigin origin, DebrisObject debris)
        {
            TDelivery delivery = GetOrCreate(pickup, origin);
            if (delivery.grounded != null && !ReferenceEquals(delivery.grounded, debris)) return;
            delivery.grounded = debris;
            delivery.Route(plugin);
        }

        internal void Queue(EtgMultiplayerPlugin plugin, PickupObject pickup, TOrigin origin,
            Dictionary<PickupObject, TOrigin> origins)
        {
            if (pickup == null) return;
            TOrigin known;
            if (!origins.TryGetValue(pickup, out known) || !ReferenceEquals(known, origin)) return;
            GetOrCreate(pickup, origin).Route(plugin);
        }

        internal bool BlocksClaim(EtgMultiplayerPlugin plugin, PickupObject pickup)
        {
            TDelivery delivery;
            return !TryGetValue(pickup, out delivery) || !delivery.published || !delivery.CanClaim(plugin, pickup);
        }

        internal void Tick(EtgMultiplayerPlugin plugin)
        {
            if (deliveries.Count == 0) return;
            // Serialization and native callbacks may replace/reset collections.
            foreach (TDelivery delivery in new List<TDelivery>(deliveries.Values))
            {
                if (delivery.Pickup == null || !delivery.OriginCurrent(plugin))
                {
                    deliveries.Remove(delivery.Pickup);
                    continue;
                }
                delivery.Route(plugin);
            }
        }

        internal void Commit(PickupObject pickup, Dictionary<PickupObject, TOrigin> origins)
        {
            if (pickup == null) return;
            TDelivery delivery;
            if (!TryGetValue(pickup, out delivery) || !delivery.published) return;
            deliveries.Remove(pickup);
            origins.Remove(pickup);
            // A later drop of this same gun is an ordinary owned drop.
        }

        internal void Remove(PickupObject pickup) { deliveries.Remove(pickup); }
        internal void Reset() { deliveries.Clear(); }
    }
}
