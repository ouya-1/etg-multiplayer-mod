namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void ClearMasteryGunslingCaches()
        {
            sleepingGunslingCacheDungeon = null;
            sleepingGunslingCache = null;
            sleepingGunslingNextEmptyScanAt = 0f;
            ClearGunslingNpcCache();
        }

        private void ClearMasteryWorldRequestsAndMimics()
        {
            fireplaceExtinguishRequestAt.Clear();
            clientChestFuseTimedOut.Clear();
            gungeonEggRequestAt.Clear();
            remoteMimicPassiveTrackedFloor = int.MinValue;
            remoteMimicRingHeldOnFloor = false;
            remoteMimicToothHeldOnFloor = false;
            clientMimicChestBrokenFloor = int.MinValue;
            clientMimicChestBrokenIds.Clear();
        }

        private void ClearMasteryWorldReplicas()
        {
            remoteYellowChamberFloor = int.MinValue;
            remoteYellowChamberCharmed.Clear();
            remoteYellowChamberSlotsScratch.Clear();
            clientAuraFloor = int.MinValue;
            clientAuraPendingDamage.Clear();
            clientAuraLastFlushAt.Clear();
            clientItemReplicaTargets.Clear();
        }

        private void ClearMasteryGunDepletionChests()
        {
            clientLocalGunDepletionChestFloor = int.MinValue;
            clientLocalGunDepletionChestIds.Clear();
        }

        private void ClearMasteryEmergencyCrate()
        {
            clientEmergencyCrateNextSentAt = 0f;
        }
    }
}
