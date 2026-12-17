namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class GhostInputState
        {
            internal long ghostBlankUseBlocked;
            internal long ghostItemUseBlocked;
            internal long ghostItemInputBlocked;
        }

        private readonly GhostInputState ghostInputState = new GhostInputState();

        public static bool GhostBlankPrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !__instance.IsGhost) return true;
            plugin.ghostInputState.ghostBlankUseBlocked++;
            return false;
        }

        public static bool GhostActiveItemPrefix(PlayerController user, ref bool __result,
            ref float destroyTime)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !user.IsGhost) return true;
            plugin.ghostInputState.ghostItemUseBlocked++;
            destroyTime = -1f;
            __result = false;
            return false;
        }

        public static bool GhostItemActionPrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !__instance.IsGhost) return true;
            plugin.ghostInputState.ghostItemUseBlocked++;
            return false;
        }

        public static void GhostItemInputPrefix(PlayerController __instance,
            GungeonActions ___m_activeActions)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || !__instance.IsGhost
                || ___m_activeActions == null) return;
            if (___m_activeActions.UseItemAction.WasPressed) plugin.ghostInputState.ghostItemInputBlocked++;
        }
    }
}
