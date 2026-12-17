namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // A cached failed reclaim, not a capacity decision: a request that fits never consults it.
        private sealed class PickupOutcomeCapacityGateCore
        {
            private bool pickupOutcomeCapacityBlocked;

            internal bool IsBlocked { get { return pickupOutcomeCapacityBlocked; } }

            internal void RememberFailedReclaim() { pickupOutcomeCapacityBlocked = true; }
            internal void InvalidateFailedReclaim() { pickupOutcomeCapacityBlocked = false; }
        }
    }
}
