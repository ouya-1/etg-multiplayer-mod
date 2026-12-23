namespace EtgMultiplayer
{
    internal sealed class GhostInputState
    {
        private long ghostBlankUseBlocked;
        private long ghostItemUseBlocked;
        private long ghostItemInputBlocked;

        internal bool AllowBlank(bool sessionStarted, PlayerController player)
        {
            if (!sessionStarted || !player.IsGhost) return true;
            ghostBlankUseBlocked++;
            return false;
        }

        internal bool AllowActiveItem(bool sessionStarted, PlayerController user,
            ref bool result, ref float destroyTime)
        {
            if (!sessionStarted || !user.IsGhost) return true;
            ghostItemUseBlocked++;
            destroyTime = -1f;
            result = false;
            return false;
        }

        internal bool AllowItemAction(bool sessionStarted, PlayerController player)
        {
            if (!sessionStarted || !player.IsGhost) return true;
            ghostItemUseBlocked++;
            return false;
        }

        internal void ObserveItemInput(bool sessionStarted, PlayerController player,
            GungeonActions actions)
        {
            if (!sessionStarted || !player.IsGhost || actions == null) return;
            if (actions.UseItemAction.WasPressed) ghostItemInputBlocked++;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly GhostInputState ghostInputState = new GhostInputState();

        public static bool GhostBlankPrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return plugin.ghostInputState.AllowBlank(plugin.sessionStarted, __instance);
        }

        public static bool GhostActiveItemPrefix(PlayerController user, ref bool __result,
            ref float destroyTime)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return plugin.ghostInputState.AllowActiveItem(plugin.sessionStarted, user,
                ref __result, ref destroyTime);
        }

        public static bool GhostItemActionPrefix(PlayerController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return plugin.ghostInputState.AllowItemAction(plugin.sessionStarted, __instance);
        }

        public static void GhostItemInputPrefix(PlayerController __instance,
            GungeonActions ___m_activeActions)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.ghostInputState.ObserveItemInput(plugin.sessionStarted, __instance,
                ___m_activeActions);
        }
    }
}
