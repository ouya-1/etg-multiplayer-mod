using System;
using System.Collections;
using Dungeonator;
using HarmonyLib;
using Pathfinding;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private ClientJournalRestore pendingTeleporterJournalPosition;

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
                Operation = DrillRoomOperation.CreepyEye, Sequence = plugin.drillRoomSequence.NextForEvent(),
                TargetX = __result.area.basePosition.x, TargetY = __result.area.basePosition.y,
                Width = __result.area.dimensions.x, Height = __result.area.dimensions.y
            });
        }

        private void TickTeleporterJournalPosition()
        {
            ClientJournalRestore restore = pendingTeleporterJournalPosition;
            if (restore == null) return;
            GameManager manager = GameManager.Instance;
            if (!sessionStarted || sessionEpoch != restore.epoch || myFloor != restore.floor
                || manager == null || manager.Dungeon == null || manager.Dungeon.data != restore.data
                || manager.PrimaryPlayer != restore.player || restore.player == null
                || restore.player.transform.position.XY() != restore.positionBeforeRoomReplay)
                pendingTeleporterJournalPosition = null;
        }

        private IEnumerator RestoreTeleporterJournalPosition(ClientJournalRestore restore)
        {
            yield return new WaitForSeconds(0.25f);
            TickTeleporterJournalPosition();
            if (pendingTeleporterJournalPosition != restore) yield break;
            pendingTeleporterJournalPosition = null;
            restore.player.WarpToPoint(restore.snapshot.position, false, true);
            PersistClientRecovery();
        }
    }
}
