namespace EtgMultiplayer
{
    internal static class ProjectileCorrectionRules
    {
        internal const int HostProjectileDensityMidThreshold = 60;
        internal const int HostProjectileDensityHighThreshold = 140;
        internal const float HostProjectileBaseMinInterval = 0.0329f;
        internal const float HostProjectileMidDensityInterval = 0.050f;
        internal const float HostProjectileHighDensityInterval = 0.066f;

        internal static float HostProjectileMinCorrectionInterval(int activeHostProjectileCount)
        {
            if (activeHostProjectileCount > HostProjectileDensityHighThreshold) return HostProjectileHighDensityInterval;
            if (activeHostProjectileCount > HostProjectileDensityMidThreshold) return HostProjectileMidDensityInterval;
            return HostProjectileBaseMinInterval;
        }
    }
}
