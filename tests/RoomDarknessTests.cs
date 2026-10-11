using System;
using System.Collections.Generic;
using Dungeonator;

namespace Dungeonator
{
    public enum RoomEventTriggerCondition { ON_ENTER, ON_ENEMIES_CLEARED }
    public enum RoomEventTriggerAction { END_TERRIFYING_AND_DARK, OTHER }
    public class RoomEventDefinition
    {
        public RoomEventTriggerCondition condition;
        public RoomEventTriggerAction action;
    }
    public class RuntimeData { public List<RoomEventDefinition> roomEvents; }
    public class Area { public bool IsProceduralRoom; public RuntimeData runtimePrototypeData; }
    public class RoomHandler
    {
        public bool IsDarkAndTerrifying = true;
        public Area area;
        public int ends;
        public void EndTerrifyingDarkRoom() { ends++; IsDarkAndTerrifying = false; }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
        }
        public static int Main()
        {
            var definition = new RoomEventDefinition {
                condition = RoomEventTriggerCondition.ON_ENEMIES_CLEARED,
                action = RoomEventTriggerAction.END_TERRIFYING_AND_DARK };
            var room = new RoomHandler { area = new Area { runtimePrototypeData = new RuntimeData {
                roomEvents = new List<RoomEventDefinition> { definition, definition } } } };
            ReconcileClearedRoomDarkness(room, 0, 1);
            ReconcileClearedRoomDarkness(room, 1, 0);
            ReconcileClearedRoomDarkness(room, 0, -1);
            Check(room.ends == 0, "No cleanup before authoritative clear");
            ReconcileClearedRoomDarkness(room, 0, 0);
            ReconcileClearedRoomDarkness(room, 0, 0);
            Check(room.ends == 1, "Clear restores light once, including duplicate events/packets");
            room.IsDarkAndTerrifying = true;
            definition.condition = RoomEventTriggerCondition.ON_ENTER;
            ReconcileClearedRoomDarkness(room, 0, 0);
            Check(room.ends == 1, "Do not replay entry actions");
            definition.condition = RoomEventTriggerCondition.ON_ENEMIES_CLEARED;
            definition.action = RoomEventTriggerAction.OTHER;
            ReconcileClearedRoomDarkness(room, 0, 0);
            Check(room.ends == 1, "Do not clear skill darkness without matching room event");
            definition.action = RoomEventTriggerAction.END_TERRIFYING_AND_DARK;
            room.area.IsProceduralRoom = true;
            ReconcileClearedRoomDarkness(room, 0, 0);
            Check(room.ends == 1, "Respect native procedural-room event exclusion");
            room.area.IsProceduralRoom = false;
            ReconcileClearedRoomDarkness(room, 0, 0);
            Check(room.ends == 2, "Reset room can clear darkness again");
            ReconcileClearedRoomDarkness(null, 0, 0);
            room.area.runtimePrototypeData = null;
            ReconcileClearedRoomDarkness(room, 0, 0);
            Console.WriteLine("PASS room darkness lifecycle (stub runtime; live rendering unverified)");
            return 0;
        }
    }
}
