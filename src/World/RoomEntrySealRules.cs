using Dungeonator;

namespace EtgMultiplayer
{
    internal static class RoomEntrySealRules
    {
        // Mirror RoomHandler's entry events, substituting only the host's live RoomClear count.
        // After admission, a late enemy snapshot can supply the conditional event, not ON_ENTER again.
        internal static bool WillSealOnEntry(RoomHandler room, bool hasLiveRoomClearEnemies, bool onEntry = true)
        {
            if (room.area.IsProceduralRoom) return hasLiveRoomClearEnemies;
            var events = room.area.runtimePrototypeData.roomEvents;
            if (events != null)
                foreach (RoomEventDefinition ev in events)
                    if (ev.action == RoomEventTriggerAction.SEAL_ROOM
                        && ((onEntry && ev.condition == RoomEventTriggerCondition.ON_ENTER)
                            || (hasLiveRoomClearEnemies && ev.condition == RoomEventTriggerCondition.ON_ENTER_WITH_ENEMIES)))
                        return true;
            return false;
        }
    }
}
