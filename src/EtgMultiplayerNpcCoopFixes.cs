using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using HutongGames.PlayMaker.Actions;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo NpcFoyerFlagActiveField =
            AccessTools.Field(typeof(FoyerCharacterSelectFlag), "m_active");
        private static readonly MethodInfo NpcFoyerToggleSelfMethod =
            AccessTools.Method(typeof(FoyerCharacterSelectFlag), "ToggleSelf", new Type[] { typeof(bool) });
        private static readonly FieldInfo NpcGunslingCheckTalkDoer =
            AccessTools.Field(typeof(CheckTargetRoomComplete), "m_talkDoer");

        /// <summary>
        /// Installs Harmony hooks for online NPC co-op safety: foyer Cultist disablement, Lost Adventurer
        /// teammate map reveal callbacks, Gunsling King teammate-cleared target detection, synthetic room
        /// event suppression on NPCs, and ShopItemController.ForceSteal local-state gating.
        /// </summary>
        private void InstallNpcCoopFixesHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(FoyerCharacterSelectFlag), "Update"),
                prefix: new HarmonyMethod(hooks, "NpcCoopCultistUpdatePrefix"));
            harmony.Patch(AccessTools.Method(typeof(ChangeCoopMode), "OnEnter"),
                prefix: new HarmonyMethod(hooks, "NpcChangeCoopModePrefix"));
            harmony.Patch(AccessTools.Method(typeof(Minimap), "RevealMinimapRoom",
                    new Type[] { typeof(RoomHandler), typeof(bool), typeof(bool), typeof(bool) }),
                prefix: new HarmonyMethod(hooks, "NpcMinimapRevealPrefix"),
                postfix: new HarmonyMethod(hooks, "NpcMinimapRevealPostfix"));
            harmony.Patch(AccessTools.Method(typeof(CheckTargetRoomComplete), "CheckRoom", new Type[] { typeof(bool) }),
                prefix: new HarmonyMethod(hooks, "NpcGunslingCheckRoomPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "PlayerEnteredRoom", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(TalkDoerLite), "PlayerExitedRoom", Type.EmptyTypes),
                prefix: new HarmonyMethod(hooks, "NpcSyntheticRoomEventPrefix"));
            harmony.Patch(AccessTools.Method(typeof(ShopItemController), "ForceSteal", new Type[] { typeof(PlayerController) }),
                prefix: new HarmonyMethod(hooks, "NpcShopForceStealPrefix"));
        }

        public static bool NpcCoopCultistUpdatePrefix(FoyerCharacterSelectFlag __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || !__instance.IsCoopCharacter) return true;
            bool isLocalCoop = GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.CurrentGameType == GameManager.GameType.COOP_2_PLAYER;
            if (!NpcCoopRules.ShouldDisableLocalCoopCultist(
                    plugin.hosting, plugin.IsClient, plugin.sessionStarted, __instance.IsCoopCharacter, isLocalCoop))
                return true;
            if (NpcFoyerFlagActiveField != null && NpcFoyerToggleSelfMethod != null)
            {
                bool active = (bool)NpcFoyerFlagActiveField.GetValue(__instance);
                if (active) NpcFoyerToggleSelfMethod.Invoke(__instance, new object[] { false });
            }
            return false;
        }

        public static bool NpcChangeCoopModePrefix(ChangeCoopMode __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return true;
            if (!NpcCoopRules.ShouldBlockChangeCoopMode(
                    plugin.hosting, plugin.IsClient, plugin.sessionStarted,
                    __instance.IsTestCoopValid, __instance.TargetCoopMode))
                return true;
            if (!__instance.IsTestCoopValid && __instance.TargetCoopMode
                && GameUIRoot.HasInstance && GameUIRoot.Instance != null
                && GameUIRoot.Instance.notificationController != null)
            {
                GameUIRoot.Instance.notificationController.DoCustomNotification(
                    MenuText("Local Co-op Unavailable", "联机房间中无法开启本地双人"),
                    MenuText("Leave the online room before starting local co-op.", "请先退出联机房间后再开启本地双人模式。"),
                    null, -1);
            }
            __instance.Finish();
            return false;
        }

        public static void NpcMinimapRevealPrefix(RoomHandler __0, out bool __state)
        {
            __state = __0 != null && !__0.RevealedOnMap;
        }

        public static void NpcMinimapRevealPostfix(RoomHandler __0, bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __0 == null) return;
            bool newlyRevealed = __state && __0.RevealedOnMap;
            bool obscured = __0.visibility == RoomHandler.VisibilityStatus.OBSCURED;
            if (!NpcCoopRules.ShouldFireLostAdventurerRoomVisited(plugin.sessionStarted, newlyRevealed, obscured))
                return;
            if (!GameManager.HasInstance || GameManager.Instance == null || GameManager.Instance.Dungeon == null)
                return;
            Action callback = GameManager.Instance.Dungeon.OnAnyRoomVisited;
            if (callback == null) return;
            try { callback(); }
            catch (Exception e) { plugin.ReportNpcInteractionError(e); }
        }

        private bool IsRoomExploredByParty(RoomHandler room)
        {
            if (room == null) return false;
            if (ghostExploredRooms.Contains(room)) return true;
            NetworkRoom net;
            return IsClient && networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out net)
                && (net.flags & 18) != 0;
        }

        partial void CheckNpcRoomExplored(RoomHandler room, ref bool explored)
        {
            if (room != null && IsRoomExploredByParty(room)) explored = true;
        }

        public static bool NpcGunslingCheckRoomPrefix(CheckTargetRoomComplete __instance, bool __0, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || __instance == null || NpcGunslingCheckTalkDoer == null)
                return true;
            TalkDoerLite talkDoer = NpcGunslingCheckTalkDoer.GetValue(__instance) as TalkDoerLite;
            if (talkDoer == null) return true;
            RoomHandler parent = talkDoer.GetAbsoluteParentRoom();
            RoomHandler target = parent == null ? null : parent.injectionTarget;
            if (parent == null || target == null) return true;
            __result = EvaluateGunslingTargetRoom(plugin, parent, target, __0);
            return false;
        }

        private static bool EvaluateGunslingTargetRoom(
            EtgMultiplayerPlugin plugin, RoomHandler parent, RoomHandler target, bool canFallback)
        {
            if (parent == null || target == null) return false;
            bool locallyVisible = target.visibility != RoomHandler.VisibilityStatus.OBSCURED
                && target.visibility != RoomHandler.VisibilityStatus.REOBSCURED;
            bool exploredByParty = plugin.IsRoomExploredByParty(target);
            bool hasEnemies = target.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            if (NpcCoopRules.IsGunslingTargetAlreadyCleared(locallyVisible, exploredByParty, hasEnemies))
            {
                if (!canFallback) return false;
                if (parent.distanceFromEntrance > target.distanceFromEntrance)
                {
                    for (int i = 0; i < parent.connectedRooms.Count; i++)
                    {
                        RoomHandler candidate = parent.connectedRooms[i];
                        if (candidate != null && candidate.distanceFromEntrance > parent.distanceFromEntrance
                            && candidate.EverHadEnemies)
                        {
                            parent.injectionTarget = candidate;
                            break;
                        }
                    }
                }
                return EvaluateGunslingTargetRoom(plugin, parent, parent.injectionTarget, false);
            }
            return true;
        }

        public static bool NpcSyntheticRoomEventPrefix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return !NpcCoopRules.ShouldSuppressSyntheticNpcRoomEvent(
                plugin.sessionStarted, plugin.IsSyntheticRemoteRoomEvent());
        }

        public static bool NpcShopForceStealPrefix(PlayerController __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return true;
            return NpcCoopRules.ShouldAllowLocalShopForceSteal(plugin.sessionStarted, plugin.CanUseLocalNpc(__0));
        }
    }
}
