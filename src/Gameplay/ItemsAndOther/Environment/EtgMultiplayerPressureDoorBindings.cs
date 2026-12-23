using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PressureDoorBinding
        {
            public DungeonDoorController door;
            public PressurePlate plate;
        }

        private readonly List<PressureDoorBinding> pressureDoorBindings = new List<PressureDoorBinding>();

        private void InstallPressureDoorBindingHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "AssignPressurePlate"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureDoorAssignedPostfix"));
        }

        public static void PressureDoorAssignedPostfix(DungeonDoorController __instance, PressurePlate __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || __0 == null) return;
            // Assignment normally precedes session admission. Do not gate on sessionStarted
            // or erase live bindings when environment event ledgers reset.
            for (int i = plugin.pressureDoorBindings.Count - 1; i >= 0; i--)
            {
                PressureDoorBinding binding = plugin.pressureDoorBindings[i];
                if (binding.door == null || binding.plate == null)
                    plugin.pressureDoorBindings.RemoveAt(i);
                else if (binding.door == __instance && binding.plate == __0) return;
            }
            plugin.pressureDoorBindings.Add(new PressureDoorBinding { door = __instance, plate = __0 });
        }

        private static bool PressureDoorBindingInWorld(PressureDoorBinding binding)
        {
            if (binding.door == null || binding.plate == null) return false;
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null
                || gm.Dungeon.data.rooms == null) return false;
            RoomHandler plateRoom = binding.plate.transform.position.GetAbsoluteRoom();
            List<RoomHandler> rooms = gm.Dungeon.data.rooms;
            return plateRoom != null && rooms.Contains(plateRoom)
                && (rooms.Contains(binding.door.upstreamRoom) || rooms.Contains(binding.door.downstreamRoom));
        }

        private bool TryFindPressureDoorBinding(PressureDoorEvent value,
            out DungeonDoorController door, out PressurePlate plate)
        {
            door = null;
            plate = null;
            if (value.DoorId <= 0 || !IsFinite(value.DoorX) || !IsFinite(value.DoorY)
                || !IsFinite(value.PlateX) || !IsFinite(value.PlateY)) return false;
            PressureDoorBinding found = null;
            for (int i = pressureDoorBindings.Count - 1; i >= 0; i--)
            {
                PressureDoorBinding binding = pressureDoorBindings[i];
                if (binding.door == null || binding.plate == null)
                {
                    pressureDoorBindings.RemoveAt(i);
                    continue;
                }
                if (!PressureDoorBindingInWorld(binding)
                    || EnvironmentId(PressureDoorWire.EnvironmentKind, binding.door) != value.DoorId
                    || !PressureDoorPositionMatches(binding.door.transform.position, value.DoorX, value.DoorY)
                    || !PressureDoorPositionMatches(binding.plate.transform.position, value.PlateX, value.PlateY))
                    continue;
                // A hash and coordinate collision is not permission to choose a nearby door.
                if (found != null) return false;
                found = binding;
            }
            if (found == null) return false;
            door = found.door;
            plate = found.plate;
            return true;
        }

        private static bool PressureDoorPositionMatches(Vector3 position, float x, float y)
        {
            const float tolerance = 1f / 16f;
            return Mathf.Abs(position.x - x) <= tolerance && Mathf.Abs(position.y - y) <= tolerance;
        }
    }
}
