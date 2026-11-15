using System;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallTeleporterEyeHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Dungeon), "AddRuntimeRoom",
                new Type[] { typeof(IntVector2), typeof(GameObject) }),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "TeleporterEyeRoomCreatedPostfix"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DrillRuntimeRoomTranspiler"));
        }

        private RoomHandler CreateTeleporterEyeRoom()
        {
            Dungeon dungeon = GameManager.Instance.Dungeon;
            RoomHandler room = dungeon.AddRuntimeRoom(new IntVector2(24, 24),
                (GameObject)BraveResources.Load("Global Prefabs/CreepyEye_Room"));
            Pathfinder.Instance.InitializeRegion(dungeon.data, room.area.basePosition, room.area.dimensions);
            return room;
        }

        public static void TeleporterEyeRoomCreatedPostfix(RoomHandler __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting) return;
            plugin.drillRoomHistory.Add(new DrillRoomEvent {
                Operation = DrillRoomOperation.CreepyEye, Sequence = ++plugin.drillRoomSentSequence,
                TargetX = __result.area.basePosition.x, TargetY = __result.area.basePosition.y,
                Width = __result.area.dimensions.x, Height = __result.area.dimensions.y
            });
        }
    }
}
