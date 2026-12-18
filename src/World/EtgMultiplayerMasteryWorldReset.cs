namespace EtgMultiplayer
{
    internal interface IMasteryWorldResetPort
    {
        void ClearSleepingGunslingCache();
        void ClearNpcGunslingCache();
        void ClearPendingWorldRequests();
        void ResetMimicPassives();
        void ResetYellowChamberReplicas();
        void ResetClientAura();
        void ClearItemReplicaTargets();
        void ResetLocalGunChests();
        void ResetEmergencyCrateGate();
    }

    internal static class MasteryWorldReset
    {
        internal static void ClearMasteryGunslingCaches(IMasteryWorldResetPort world)
        {
            world.ClearSleepingGunslingCache();
            world.ClearNpcGunslingCache();
        }

        internal static void ClearMasteryWorldRequestsAndMimics(IMasteryWorldResetPort world)
        {
            world.ClearPendingWorldRequests();
            world.ResetMimicPassives();
        }

        internal static void ClearMasteryWorldReplicas(IMasteryWorldResetPort world)
        {
            world.ResetYellowChamberReplicas();
            world.ResetClientAura();
            world.ClearItemReplicaTargets();
        }

        internal static void ClearMasteryGunDepletionChests(IMasteryWorldResetPort world)
        {
            world.ResetLocalGunChests();
        }

        internal static void ClearMasteryEmergencyCrate(IMasteryWorldResetPort world)
        {
            world.ResetEmergencyCrateGate();
        }
    }
}
