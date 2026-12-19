public class GoopObservedAddFixtureCell
{
    public float remainingLifespan;
    public bool lifespanOverridden, HasPlayedFireOutro;
    public int hasBeenFrozen, lastSourceID = -1;
}

#if GOOP_OBSERVED_ADD
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int fixtureRefreshReads;

        internal static void EnableFixtureGoopObservation()
        {
            GoopAddObservationHook.installed = true;
            fixtureRefreshReads = 0;
#if GOOP_TYPED_ADAPTER
            goopNativeAdapterReady = true;
#endif
        }

#if GOOP_TYPED_ADAPTER
        private static bool goopNativeAdapterReady;
        private static bool GoopReadAddRefresh(DeadlyDeadlyGoopManager.GoopPositionData data, out GoopNativeAddRefresh record)
        {
            fixtureRefreshReads++;
            return ReadFixtureGoopRefresh(data, out record);
        }
#else
        private static bool GoopReadAddRefresh(object data, out GoopNativeAddRefresh record)
        {
            fixtureRefreshReads++;
            var cell = (GoopObservedAddFixtureCell)data;
            record = new GoopNativeAddRefresh { remainingLifespan = cell.remainingLifespan,
                lifespanOverridden = cell.lifespanOverridden, hasPlayedFireOutro = cell.HasPlayedFireOutro,
                hasBeenFrozen = cell.hasBeenFrozen, sourceId = cell.lastSourceID };
            return true;
        }
#endif
    }
}
#endif
