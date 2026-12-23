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
        private readonly DeferredTeleporterJournalPositionCore deferredTeleporterPosition = new DeferredTeleporterJournalPositionCore();
        private TeleporterPositionTicket pendingTeleporterJournalPosition
        {
            get { return deferredTeleporterPosition.Snapshot; }
        }

        private sealed class TeleporterPositionTicket
        {
            private readonly ClientJournalRestore original;
            internal TeleporterPositionTicket(ClientJournalRestore original) { this.original = original; }
            internal bool Matches(ClientJournalRestore restore) { return ReferenceEquals(original, restore); }

            internal struct PositionOnly
            {
                internal readonly Vector2 position;
                internal PositionOnly(Vector2 value) { position = value; }
            }
            internal PositionOnly snapshot { get { return new PositionOnly(original.snapshot.position); } }

            // RatTrapdoor's typed reader needs a position and a replay ticket, never the live journal.
            public static implicit operator ClientJournalRestore(TeleporterPositionTicket ticket)
            {
                return ticket == null ? null : new ClientJournalRestore(ticket);
            }
        }

        private sealed class DeferredTeleporterJournalPositionCore
        {
            private ClientJournalRestore pendingTeleporterJournalPosition;
            internal TeleporterPositionTicket Snapshot
            {
                get { return pendingTeleporterJournalPosition == null ? null : pendingTeleporterJournalPosition.teleporterTicket; }
            }

            internal void Cancel() { pendingTeleporterJournalPosition = null; }

            internal void DeferCompleted(ClientJournalRestore restore)
            {
                if (restore.completed && restore.positionPending) pendingTeleporterJournalPosition = restore;
            }

            internal void Revalidate(EtgMultiplayerPlugin plugin)
            {
                ClientJournalRestore restore = pendingTeleporterJournalPosition;
                if (restore == null) return;
                GameManager manager = GameManager.Instance;
                if (!plugin.sessionStarted || plugin.sessionEpoch != restore.epoch || plugin.myFloor != restore.floor
                    || manager == null || manager.Dungeon == null || manager.Dungeon.data != restore.data
                    || manager.PrimaryPlayer != restore.player || restore.player == null
                    || restore.player.transform.position.XY() != restore.positionBeforeRoomReplay)
                    Cancel();
            }

            internal bool ReplayIfCurrent(TeleporterPositionTicket ticket)
            {
                ClientJournalRestore restore = pendingTeleporterJournalPosition;
                if (restore == null || !ticket.Matches(restore)) return false;
                Cancel();
                restore.player.WarpToPoint(restore.snapshot.position, false, true);
                return true;
            }
        }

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
            deferredTeleporterPosition.Revalidate(this);
        }

        private IEnumerator RestoreTeleporterJournalPosition(ClientJournalRestore receipt)
        {
            return RestoreTeleporterJournalPosition(receipt.teleporterTicket);
        }

        private IEnumerator RestoreTeleporterJournalPosition(TeleporterPositionTicket ticket)
        {
            yield return new WaitForSeconds(0.25f);
            TickTeleporterJournalPosition();
            if (deferredTeleporterPosition.ReplayIfCurrent(ticket)) PersistClientRecovery();
        }
    }
}
