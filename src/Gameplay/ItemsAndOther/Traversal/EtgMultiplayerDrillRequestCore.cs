namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DrillRequestCore
        {
            private PaydayDrillItem pendingRemoteDrillItem;
            private Chest pendingDrillRequestChest;

            public Chest RequestChest { get { return pendingDrillRequestChest; } }

            public void ClearRequestChest() { pendingDrillRequestChest = null; }
            public void SelectChest(Chest chest) { pendingDrillRequestChest = chest; }

            // Only the synchronous transition factory owns the remote marker.
            public void BeginRemoteInvoke(PaydayDrillItem item) { pendingRemoteDrillItem = item; }
            public bool MatchesRemote(PaydayDrillItem item) { return item == pendingRemoteDrillItem; }
            public void EndRemoteInvoke() { pendingRemoteDrillItem = null; }

            public void Clear()
            {
                EndRemoteInvoke();
                ClearRequestChest();
            }
        }
    }
}
