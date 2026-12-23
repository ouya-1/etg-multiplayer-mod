using System;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallBossRushFloorHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(GameManager), "LoadCustomFlowForDebug"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("BossRushFlowPrefix")),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("LoadCustomLevelPostfix")),
                finalizer: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "NativeFloorLoadFinalizer"));
            harmony.Patch(AccessTools.Method(typeof(GameManager), "DelayedLoadBossrushFloor"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ClientDelayedFloorGuard")));
        }

        public static bool BossRushFlowPrefix(GameManager __instance, string flowpath,
            string dungeonPrefab, string sceneName, ref bool __state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return plugin.followingHostLoad;
            if (!plugin.hosting || plugin.floorArrival.NativeLoadDepth > 0) return true;
            byte mode = (byte)__instance.CurrentGameMode;
            int next;
            if (!BossRushRoutes.TryDescribe(mode, flowpath, dungeonPrefab, sceneName, out next)) return true;
            if (plugin.hostFloorLoading) return false;
            FloorDescriptor floor = new FloorDescriptor {
                epoch = plugin.sessionEpoch, generation = plugin.hostFloorCounter + 1,
                seed = DerivedSeed(plugin.hostSeed, plugin.hostFloorCounter + 1),
                nextIndex = next, scene = sceneName, bossRushMode = mode,
                restart = plugin.nextFloorRestartsRun, cloneSlot = plugin.teamCloneSlot,
                pastMode = (byte)((GameManager.IsCoopPast ? 1 : 0) | (GameManager.IsGunslingerPast ? 2 : 0))
            };
            floor.difficultyRules = plugin.LockOrGetFloorDifficulty(floor.epoch, (uint)floor.generation);
            if (plugin.TryBeginHostCheckpoint(floor, false, sceneName)) return false;
            plugin.BeginHostFloor(floor);
            plugin.floorArrival.EnterNativeLoad();
            __state = true;
            return true;
        }

        private static bool FloorDestinationAvailable(FloorDescriptor floor, GameManager gm)
        {
            if (floor == null || gm == null || !BossRushRoutes.ValidMode(floor.bossRushMode)) return false;
            GameLevelDefinition definition = gm.GetLevelDefinitionFromName(floor.scene);
            if (definition == null || string.IsNullOrEmpty(definition.dungeonPrefabPath)) return false;
            if (BossRushRoutes.UsesOrdinaryLoader(floor.bossRushMode))
            {
                if (gm.dungeonFloors == null || floor.nextIndex < 0 || floor.nextIndex > gm.dungeonFloors.Count) return false;
                if (string.Equals(floor.scene, "tt_tutorial", StringComparison.Ordinal)) return floor.nextIndex == 0;
                for (int i = 0; i < gm.dungeonFloors.Count; i++)
                    if (gm.dungeonFloors[i] == definition) return floor.nextIndex == i + 1;
                // Other custom floors retain the HOST's cursor; the client's save/route is not consulted.
                return true;
            }
            string flow, prefab;
            return BossRushRoutes.TryResolve(floor.bossRushMode, floor.nextIndex, floor.scene, out flow, out prefab)
                && definition.dungeonPrefabPath == prefab;
        }

        private static bool NativeBossRushFloorMatches(FloorDescriptor floor, GameManager gm,
            GameLevelDefinition definition)
        {
            if (GameManager.IsCoopPast != ((floor.pastMode & 1) != 0)
                || GameManager.IsGunslingerPast != ((floor.pastMode & 2) != 0)) return false;
            if (floor.bossRushMode == 0)
                return gm.CurrentGameMode == (floor.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT)
                    && (floor.shortcutFloor == 0 || gm.LastShortcutFloorLoaded == floor.shortcutFloor);
            if (floor.bossRushMode == BossRushRoutes.OrdinaryNormal || floor.bossRushMode == BossRushRoutes.OrdinarySuper)
                return gm.CurrentGameMode == (floor.bossRushMode == BossRushRoutes.OrdinaryNormal
                    ? GameManager.GameMode.BOSSRUSH : GameManager.GameMode.SUPERBOSSRUSH);
            string flow, prefab;
            if ((byte)gm.CurrentGameMode != floor.bossRushMode || definition == null
                || !BossRushRoutes.TryResolve(floor.bossRushMode, floor.nextIndex, floor.scene, out flow, out prefab)
                || definition.dungeonPrefabPath != prefab || definition.flowEntries == null) return false;
            foreach (DungeonFlowLevelEntry entry in definition.flowEntries)
                if (entry != null && entry.forceUseIfAvailable && entry.flowPath == flow) return true;
            return false;
        }

        private static void InvokeNativeFloorDestination(FloorDescriptor floor)
        {
            GameManager gm = GameManager.Instance;
            GameManager.IsCoopPast = (floor.pastMode & 1) != 0;
            GameManager.IsGunslingerPast = (floor.pastMode & 2) != 0;
            if (BossRushRoutes.UsesOrdinaryLoader(floor.bossRushMode))
            {
                gm.CurrentGameMode = floor.bossRushMode == BossRushRoutes.OrdinaryNormal ? GameManager.GameMode.BOSSRUSH
                    : floor.bossRushMode == BossRushRoutes.OrdinarySuper ? GameManager.GameMode.SUPERBOSSRUSH
                    : floor.shortcutFloor == 0 ? GameManager.GameMode.NORMAL : GameManager.GameMode.SHORTCUT;
                gm.LastShortcutFloorLoaded = floor.shortcutFloor;
                gm.IsLoadingFirstShortcutFloor = floor.firstShortcutFloor;
                if (floor.bossRushMode != 0) gm.SetNextLevelIndex(floor.nextIndex);
                gm.LoadCustomLevel(floor.scene);
                return;
            }
            string flow, prefab;
            if (!BossRushRoutes.TryResolve(floor.bossRushMode, floor.nextIndex, floor.scene, out flow, out prefab))
                throw new InvalidOperationException("Invalid native Boss Rush destination.");
            gm.CurrentGameMode = (GameManager.GameMode)floor.bossRushMode;
            gm.LastShortcutFloorLoaded = 0;
            gm.IsLoadingFirstShortcutFloor = false;
            gm.SetNextLevelIndex(floor.nextIndex);
            // This is the same native loader used by InstantLoadBossRushFloor,
            // after host authorization or an already-committed checkpoint.
            gm.LoadCustomFlowForDebug(flow, prefab, floor.scene);
        }
    }
}
