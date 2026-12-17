using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class PressureDoorTerminal
        {
            public PressureDoorEvent value;
            public bool applied;
            public float retryAt;
            public PressurePlate plate;
        }

        private const int PressureDoorTerminalCapacity = 256;
        private readonly List<PressureDoorTerminal> pressureDoorTerminals = new List<PressureDoorTerminal>();
        private sealed class PressureDoorReplayState
        {
            public int pressureDoorTerminalCursor;
            public float pressureDoorTerminalTimer;
            public float pressureDoorReplayClock;
        }

        private readonly PressureDoorReplayState pressureDoorReplay = new PressureDoorReplayState();

        private void InstallPressureDoorStateHooks(Harmony harmony)
        {
            InstallPressureDoorContactHooks(harmony);
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "OnPressurePlateTriggered"),
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureDoorContactPrefix"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureDoorTriggeredPostfix"));
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "SealInternal"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureDoorSealedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorController), "SetSealedSilently"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureDoorSealedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(DungeonDoorSubsidiaryBlocker), "Seal"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PressureDoorBlockerSealedPostfix"));
        }

        private static bool PressureDoorNativeOpen(DungeonDoorController door)
        {
            return door != null && !door.IsSealed
                && (door.subsidiaryDoor == null || !door.subsidiaryDoor.IsSealed)
                && (door.subsidiaryBlocker == null || !door.subsidiaryBlocker.isSealed);
        }

        public static void PressureDoorTriggeredPostfix(DungeonDoorController __instance, PressurePlate __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient || !plugin.hosting
                || __0 == null || !PressureDoorNativeOpen(__instance) || !plugin.EnvironmentSceneReady()) return;
            Vector3 doorPosition = __instance.transform.position, platePosition = __0.transform.position;
            PressureDoorEvent value = new PressureDoorEvent {
                DoorId = EnvironmentId(PressureDoorWire.EnvironmentKind, __instance),
                Sequence = 1, Slot = 0, DoorX = doorPosition.x, DoorY = doorPosition.y,
                PlateX = platePosition.x, PlateY = platePosition.y
            };
            DungeonDoorController boundDoor;
            PressurePlate boundPlate;
            if (!plugin.TryFindPressureDoorBinding(value, out boundDoor, out boundPlate)
                || boundDoor != __instance || boundPlate != __0) return;
            if (plugin.RememberPressureDoorTerminal(value))
                plugin.PublishPressureDoorTerminal(__instance,
                    plugin.pressureDoorTerminals[plugin.pressureDoorTerminals.Count - 1]);
        }

        private void PublishPressureDoorTerminal(DungeonDoorController door, PressureDoorTerminal terminal)
        {
            terminal.value.Held = !PressureDoorNativeOpen(door);
            terminal.value.Sequence = ++roomStateSequence;
            if (terminal.value.Sequence == 0) terminal.value.Sequence = ++roomStateSequence;
            Dungeonator.RoomHandler first = door.upstreamRoom;
            Dungeonator.RoomHandler second = door.downstreamRoom;
            if (first == null) { first = second; second = null; }
            else if (second != null && EqualityComparer<Dungeonator.RoomHandler>.Default.Equals(first, second))
                second = null;
            int count = first == null ? 0 : (second == null ? 1 : 2);
            BroadcastWorldPacket(BuildRoomStatePacket(null, 0, count, terminal.value.Sequence, false, first, second));
            BroadcastWorldPacket(PressureDoorWire.Build(Magic, ProtocolRevision, false, terminal.value));
        }

        public static void PressureDoorSealedPostfix(DungeonDoorController __instance)
        {
            if (Instance != null) Instance.ObservePressureDoorSeal(__instance);
        }

        public static void PressureDoorBlockerSealedPostfix(DungeonDoorSubsidiaryBlocker __instance)
        {
            if (Instance != null) Instance.ObservePressureDoorSeal(__instance);
        }

        private void ObservePressureDoorSeal(Component source)
        {
            if (source == null || !sessionStarted || IsClient || !hosting || !EnvironmentSceneReady()) return;
            for (int i = 0; i < pressureDoorTerminals.Count; i++)
            {
                PressureDoorTerminal terminal = pressureDoorTerminals[i];
                if (terminal.value.Held) continue;
                DungeonDoorController door;
                PressurePlate plate;
                if (!TryFindPressureDoorBinding(terminal.value, out door, out plate)
                    || (source != door && source != door.subsidiaryDoor && source != door.subsidiaryBlocker)
                    || PressureDoorNativeOpen(door)) continue;
                // Revoke in the native seal call, including independent subsidiary seals.
                // Periodic snapshots repeat the hold if this notification is lost.
                PublishPressureDoorTerminal(door, terminal);
            }
        }

        private bool RememberPressureDoorTerminal(PressureDoorEvent value)
        {
            // The plate trigger is one-shot; its replay permission may be held by later seals.
            // Never replace an admitted identity with another plate or location.
            for (int i = 0; i < pressureDoorTerminals.Count; i++)
                if (pressureDoorTerminals[i].value.DoorId == value.DoorId) return false;
            if (pressureDoorTerminals.Count >= PressureDoorTerminalCapacity) return false;
            pressureDoorTerminals.Add(new PressureDoorTerminal { value = value });
            return true;
        }

        private void HandlePressureDoorState(byte[] packet)
        {
            PressureDoorEvent value;
            if (!IsClient || !sessionStarted
                || !PressureDoorWire.TryRead(packet, Magic, ProtocolRevision, false, out value)) return;
            for (int i = 0; i < pressureDoorTerminals.Count; i++)
            {
                PressureDoorTerminal terminal = pressureDoorTerminals[i];
                PressureDoorEvent previous = terminal.value;
                if (previous.DoorId != value.DoorId) continue;
                // Refresh the barrier, never the admitted identity or replay lifecycle.
                if (!terminal.applied && previous.DoorX == value.DoorX && previous.DoorY == value.DoorY
                    && previous.PlateX == value.PlateX && previous.PlateY == value.PlateY
                    && unchecked((int)(value.Sequence - previous.Sequence)) > 0)
                    terminal.value = value;
                return;
            }
            RememberPressureDoorTerminal(value);
        }

        private bool PressureDoorAuthorityClear(Dungeonator.RoomHandler room, uint minimumSequence)
        {
            if (room == null) return true;
            NetworkRoom state;
            return networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state)
                && state.enemies == 0 && (state.flags & 1) == 0
                && unchecked((int)(state.sequence - minimumSequence)) >= 0;
        }

        private void TickPressureDoorTerminals(float dt)
        {
            if (!sessionStarted || !EnvironmentSceneReady() || (!IsClient && !hosting)) return;
            pressureDoorReplay.pressureDoorReplayClock += Math.Max(0f, dt);
            if (!IsClient)
            {
                pressureDoorReplay.pressureDoorTerminalTimer -= dt;
                if (pressureDoorReplay.pressureDoorTerminalTimer > 0f) return;
                pressureDoorReplay.pressureDoorTerminalTimer = 0.75f;
            }
            // Scan at most one bounded ledger pass; completed/backoff entries
            // do not spend the budget for new native work.
            int budget = 8, remaining = pressureDoorTerminals.Count;
            while (remaining-- > 0 && budget > 0)
            {
                if (pressureDoorReplay.pressureDoorTerminalCursor >= pressureDoorTerminals.Count) pressureDoorReplay.pressureDoorTerminalCursor = 0;
                PressureDoorTerminal terminal = pressureDoorTerminals[pressureDoorReplay.pressureDoorTerminalCursor++];
                if (!IsClient)
                {
                    budget--;
                    DungeonDoorController currentDoor;
                    PressurePlate currentPlate;
                    if (!TryFindPressureDoorBinding(terminal.value, out currentDoor, out currentPlate)) continue;
                    PublishPressureDoorTerminal(currentDoor, terminal);
                    continue;
                }
                if (terminal.applied) continue;
                if (terminal.value.Held) continue;
                if (terminal.retryAt > pressureDoorReplay.pressureDoorReplayClock) continue;
                budget--;
                terminal.retryAt = pressureDoorReplay.pressureDoorReplayClock + 0.75f;
                DungeonDoorController door;
                PressurePlate plate;
                if (!TryFindPressureDoorBinding(terminal.value, out door, out plate)) continue;
                try
                {
                    // A delayed first delivery must not bypass a current combat hold.
                    if ((door.upstreamRoom != null && !door.upstreamRoom.UnsealConditionsMet())
                        || (door.downstreamRoom != null && !door.downstreamRoom.UnsealConditionsMet())) continue;
                    if (!PressureDoorAuthorityClear(door.upstreamRoom, terminal.value.Sequence)
                        || !PressureDoorAuthorityClear(door.downstreamRoom, terminal.value.Sequence)) continue;
                    // Invoke only this door's original handler, never the shared plate
                    // delegate (which can also drive unrelated elevator mechanisms).
                    // Even an already-open door must consume its one-shot native
                    // subscription; openness alone does not complete that lifecycle.
                    AccessTools.Method(typeof(DungeonDoorController), "OnPressurePlateTriggered")
                        .Invoke(door, new object[] { plate });
                    terminal.applied = PressureDoorNativeOpen(door);
                    if (terminal.applied && !plate.CanUnpress
                        && door.Mode == DungeonDoorController.DungeonDoorMode.ONE_WAY_DOOR_ONLY_UNSEALS)
                    {
                        terminal.plate = plate;
                        if (((HashSet<GameObject>)PressureDepressors.GetValue(plate)).Count == 0)
                        {
                            tk2dSpriteAnimationClip clip = plate.spriteAnimator.GetClipByName(plate.depressAnimationName);
                            tk2dSpriteAnimationFrame frame = clip.frames[clip.frames.Length - 1];
                            plate.sprite.SetSprite(frame.spriteCollection, frame.spriteId);
                        }
                    }
                }
                catch (Exception e)
                {
                    EnvironmentLogThrottled("pressure-door-replay", "Pressure door native replay failed: " + e.Message);
                }
            }
        }

        private void ClearPressureDoorTerminals()
        {
            ClearPressureDoorContacts();
            pressureDoorTerminals.Clear();
            pressureDoorReplay.pressureDoorTerminalCursor = 0;
            pressureDoorReplay.pressureDoorTerminalTimer = 0f;
            pressureDoorReplay.pressureDoorReplayClock = 0f;
        }
    }
}
