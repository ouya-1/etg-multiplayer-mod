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
            chestMimicFloor.ResetMimics();
        }

        private void ClearMasteryWorldReplicas()
        {
            roomItemFloors.ResetYellowChamberFloor();
            remoteYellowChamberCharmed.Clear();
            remoteYellowChamberSlotsScratch.Clear();
            roomItemFloors.ResetClientAuraFloor();
            clientAuraPendingDamage.Clear();
            clientAuraLastFlushAt.Clear();
            clientItemReplicaTargets.Clear();
        }

        private void ClearMasteryGunDepletionChests()
        {
            chestMimicFloor.ResetLocalChests();
        }

        private void ClearMasteryEmergencyCrate()
        {
            clientEmergencyCrateNextSentAt = 0f;
        }
    }
}
