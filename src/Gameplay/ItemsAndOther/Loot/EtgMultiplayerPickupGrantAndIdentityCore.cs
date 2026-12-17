using System;

namespace EtgMultiplayer
{
    internal sealed class PickupGrantAndIdentityCore
    {
        private bool applyingPickupGrant;
        private int nextDropId = 1;
        private int nextPickupNetId = 1;

        internal bool IsApplyingGrant { get { return applyingPickupGrant; } }
        internal int NextDropId { get { return nextDropId; } }
        internal int NextPickupNetId { get { return nextPickupNetId; } }

        internal void BeginGrant() { applyingPickupGrant = true; }
        internal void RestoreGrant(bool previous) { applyingPickupGrant = previous; }

        // A drop is only consumed after its request has been constructed.
        internal void CommitPreparedDrop() { nextDropId++; }
        internal void RestoreDropId(int recoveredNextId) { nextDropId = recoveredNextId; }
        internal int TakePickupNetId() { return nextPickupNetId++; }

        internal void ObserveTradePickup(int pickupId)
        {
            if (pickupId > 0) nextPickupNetId = Math.Max(nextPickupNetId, checked(pickupId + 1));
        }

        internal void ResetSessionIds()
        {
            nextDropId = 1;
            nextPickupNetId = 1;
        }
    }
}
