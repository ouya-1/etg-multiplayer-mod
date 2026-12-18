namespace EtgMultiplayer
{
    internal sealed class GunSoulRecoveryRevivalGateCore<TRevival> where TRevival : class
    {
        private TRevival gunSoulRecoveryRevival, startingGunSoulRecoveryRevival;

        internal TRevival Persistent { get { return gunSoulRecoveryRevival; } }
        internal TRevival Starting { get { return startingGunSoulRecoveryRevival; } }

        internal TRevival Publish(TRevival revival)
        {
            gunSoulRecoveryRevival = revival;
            return revival;
        }

        internal TRevival BeginReset(TRevival journal, bool selectedReset, bool isClient)
        {
            TRevival previous = startingGunSoulRecoveryRevival;
            // Only a selected client captures the persistent revival. Journal replay keeps its original record.
            startingGunSoulRecoveryRevival = selectedReset ? (isClient ? gunSoulRecoveryRevival : null) : journal;
            return previous;
        }

        internal void RestoreStarting(TRevival previous) { startingGunSoulRecoveryRevival = previous; }

        internal TRevival TakeForRetirement()
        {
            TRevival revival = gunSoulRecoveryRevival;
            gunSoulRecoveryRevival = null;
            return revival;
        }
    }
}
