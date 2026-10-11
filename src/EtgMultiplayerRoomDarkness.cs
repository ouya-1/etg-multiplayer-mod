using Dungeonator;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void ReconcileClearedRoomDarkness(RoomHandler room, byte flags, int enemies)
        {
            if (room == null || !room.IsDarkAndTerrifying || (flags & 1) != 0 || enemies != 0
                || room.area == null || room.area.IsProceduralRoom
                || room.area.runtimePrototypeData == null) return;
            var events = room.area.runtimePrototypeData.roomEvents;
            if (events == null) return;
            for (int i = 0; i < events.Count; i++)
            {
                var definition = events[i];
                if (definition == null
                    || definition.condition != RoomEventTriggerCondition.ON_ENEMIES_CLEARED
                    || definition.action != RoomEventTriggerAction.END_TERRIFYING_AND_DARK) continue;
                // Frozen replicas never run DeregisterEnemy's room event pass.
                // Replay only the owed presentation action, not rewards or wave triggers.
                room.EndTerrifyingDarkRoom();
                return;
            }
        }
    }
}
