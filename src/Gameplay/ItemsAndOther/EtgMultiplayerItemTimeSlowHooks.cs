using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void SunglassesClearOnlineTimeSlowPostfix(SunglassesItem __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (__instance == null || plugin == null
                || !MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(plugin.sessionStarted))
            {
                return;
            }
            BraveTime.ClearMultiplier(__instance.gameObject);
        }

        private static System.Collections.IEnumerator EmptyItemRoutine()
        {
            yield break;
        }

        private static bool TableFlipSuppressOnlineTimeSlowPrefix(ref System.Collections.IEnumerator __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !MasteryHiddenFloorRules.ShouldSuppressUnsyncedItemTimeSlow(plugin.sessionStarted))
            {
                return true;
            }
            __result = EmptyItemRoutine();
            return false;
        }
    }
}
