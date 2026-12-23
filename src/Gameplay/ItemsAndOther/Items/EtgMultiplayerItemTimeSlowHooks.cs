using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void SunglassesClearOnlineTimeSlowPostfix(SunglassesItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null) return;
            OnlineItemTimeSlow.ClearSunglassesMultiplier(__instance, plugin.sessionStarted);
        }

        private static bool TableFlipSuppressOnlineTimeSlowPrefix(ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            return plugin == null || OnlineItemTimeSlow.AllowTableFlip(plugin.sessionStarted, ref __result);
        }
    }

    internal static class OnlineItemTimeSlow
    {
        internal static void ClearSunglassesMultiplier(SunglassesItem item, bool sessionActive)
        {
            if (MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(sessionActive))
                BraveTime.ClearMultiplier(item.gameObject);
        }

        internal static bool AllowTableFlip(bool sessionActive, ref System.Collections.IEnumerator result)
        {
            if (!MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(sessionActive)) return true;
            result = EmptyItemRoutine();
            return false;
        }

        internal static System.Collections.IEnumerator EmptyItemRoutine()
        {
            yield break;
        }
    }
}
