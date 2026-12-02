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
        }

        private static bool GoopReadAddRefresh(object data, out GoopNativeAddRefresh record)
        {
            fixtureRefreshReads++;
            var cell = (GoopObservedAddFixtureCell)data;
            record = new GoopNativeAddRefresh { remainingLifespan = cell.remainingLifespan,
                lifespanOverridden = cell.lifespanOverridden, hasPlayedFireOutro = cell.HasPlayedFireOutro,
                hasBeenFrozen = cell.hasBeenFrozen, sourceId = cell.lastSourceID };
            return true;
        }
    }
}
#endif
