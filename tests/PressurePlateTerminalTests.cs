using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class TerminalFixture
        {
            public EtgMultiplayerPlugin plugin;
            public PressurePlate plate = new PressurePlate { CanUnpress = false, depressAnimationName = "pressure_plate_depress" };
            public PlayerController player = new PlayerController();
            public DungeonDoorController door;
            public RoomHandler room;
            public PressureDoorEvent value;
            public tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData();
            public int otherCalls, nativeBoundaryCalls;
            public TerminalFixture()
            {
                plugin = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
                GameManager.HasInstance = true;
                GameManager.Instance = new GameManager { PrimaryPlayer = player };
                room = RoomExtensions.Room = new RoomHandler();
                GameManager.Instance.Dungeon.data.rooms.Add(room);
                door = new DungeonDoorController { Id = 45, upstreamRoom = room,
                    Mode = DungeonDoorController.DungeonDoorMode.ONE_WAY_DOOR_ONLY_UNSEALS };
                plate.sprite.Collection = collection;
                plate.sprite.spriteId = 254;
                plate.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip {
                    name = plate.depressAnimationName,
                    frames = new[] {
                        new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 254 },
                        new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 256 },
                        new tk2dSpriteAnimationFrame { spriteCollection = collection, spriteId = 255 }
                    }
                };
                plate.OnPressurePlateDepressed += delegate { otherCalls++; };
                door.BeforeTrigger = PressureDoorContactPrefix;
                door.AssignPressurePlate(plate);
                PressureDoorAssignedPostfix(door, plate);
                plugin.networkRooms[NetworkRoomKey(room.area.basePosition)] = new NetworkRoom { sequence = 1 };
                value = new PressureDoorEvent { DoorId = 45, Sequence = 1 };
            }
            public void Replay()
            {
                plugin.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, value));
                plugin.TickPressureDoorTerminals(1f);
            }
            public bool Prefix(PressurePlate target, out object state)
            {
                object[] arguments = { target, player.specRigidbody, target.specRigidbody, null, null };
                MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("PressureContactPrefix");
                object result = method.Invoke(null, arguments);
                state = arguments[4];
                return result == null || (bool)result;
            }
            public bool Touch()
            {
                object state;
                bool runNative = Prefix(plate, out state);
                try
                {
                    if (runNative)
                    {
                        nativeBoundaryCalls++;
                        int before = Depressors();
                        plate.Occupy(player);
                        if (before == 0 && Depressors() > 0)
                        {
                            plate.spriteAnimator.Play(plate.depressAnimationName);
                            if (plate.OnPressurePlateDepressed != null) plate.OnPressurePlateDepressed(plate);
                        }
                    }
                }
                finally { PressureContactFinalizer(null, state); }
                return runNative;
            }
            public int Depressors() { return ((HashSet<GameObject>)PressureDepressors.GetValue(plate)).Count; }
            public PressurePlate BoundPlate()
            {
                object terminal = plugin.pressureDoorTerminals[0];
                FieldInfo field = terminal.GetType().GetField("plate");
                return field == null ? null : (PressurePlate)field.GetValue(terminal);
            }
            public bool NativeAllowed(PressurePlate target)
            {
                object state;
                bool allowed = Prefix(target, out state);
                PressureContactFinalizer(null, state);
                return allowed;
            }
        }

        private static int terminalChecks, terminalFailures;
        private static void TerminalCheck(bool result, string name)
        {
            terminalChecks++;
            if (!result) terminalFailures++;
            Console.WriteLine("CHECK " + name + " " + (result ? "PASS" : "FAIL"));
        }

        public static void Run()
        {
            terminalChecks = terminalFailures = 0;
            var fixture = new TerminalFixture();
            fixture.Replay();
            TerminalCheck(fixture.door.Calls == 1 && fixture.plugin.pressureDoorTerminals[0].applied, "event-replays-door-once");
            TerminalCheck(fixture.plate.sprite.spriteId == 255, "remote-terminal-last-sprite");
            TerminalCheck(fixture.plate.sprite.Collection == fixture.collection, "remote-terminal-original-collection");
            TerminalCheck(fixture.plate.spriteAnimator.PlayCalls == 0 && !fixture.plate.spriteAnimator.Playing, "terminal-does-not-start-clip");
            TerminalCheck(fixture.Depressors() == 0 && fixture.otherCalls == 0, "terminal-does-not-invent-native-contact");
            TerminalCheck(fixture.plate.OnPressurePlateDepressed.GetInvocationList().Length == 1, "only-original-door-subscription-consumed");
            TerminalCheck(fixture.BoundPlate() == fixture.plate, "terminal-remembers-same-plate");

            fixture = new TerminalFixture();
            fixture.Replay();
            bool runNative = fixture.Touch();
            TerminalCheck(!runNative, "remote-late-enter-consumed");
            TerminalCheck(fixture.nativeBoundaryCalls == 0, "remote-late-native-boundary-idle");
            TerminalCheck(fixture.plate.sprite.spriteId == 255, "remote-late-terminal-does-not-regress");
            TerminalCheck(fixture.otherCalls == 0, "remote-late-shared-delegate-idle");

            fixture = new TerminalFixture();
            fixture.Replay();
            fixture.Replay();
            TerminalCheck(fixture.plate.sprite.Writes == 1, "duplicate-does-not-rewrite-sprite");
            TerminalCheck(fixture.door.Calls == 1, "duplicate-does-not-repeat-door");

            fixture = new TerminalFixture();
            fixture.Touch();
            fixture.Replay();
            TerminalCheck(fixture.plate.sprite.spriteId == 254 && fixture.plate.spriteAnimator.Playing
                && fixture.plate.spriteAnimator.CurrentFrame == 0 && fixture.plate.spriteAnimator.PlayCalls == 1,
                "local-first-native-clip-not-replaced");
            TerminalCheck(fixture.plate.sprite.Writes == 1, "local-first-no-extra-sprite-write");
            TerminalCheck(fixture.Depressors() == 1, "local-first-real-collection-retained");

            fixture = new TerminalFixture();
            fixture.door.BlockNative = true;
            fixture.Replay();
            TerminalCheck(fixture.BoundPlate() == null && !fixture.plugin.pressureDoorTerminals[0].applied,
                "failed-replay-does-not-bind-plate");
            TerminalCheck(fixture.plate.sprite.spriteId == 254 && fixture.plate.sprite.Writes == 0,
                "failed-replay-does-not-display-terminal");
            TerminalCheck(fixture.NativeAllowed(fixture.plate), "failed-replay-keeps-native-enter");

            fixture = new TerminalFixture();
            fixture.door.Mode = DungeonDoorController.DungeonDoorMode.COMPLEX;
            fixture.Replay();
            TerminalCheck(fixture.BoundPlate() == null && fixture.plate.sprite.spriteId == 254
                && fixture.NativeAllowed(fixture.plate), "other-door-mode-keeps-native");

            fixture = new TerminalFixture();
            fixture.plate.CanUnpress = true;
            fixture.Replay();
            TerminalCheck(fixture.BoundPlate() == null && fixture.plate.sprite.spriteId == 254
                && fixture.NativeAllowed(fixture.plate), "can-unpress-plate-keeps-native");

            fixture = new TerminalFixture();
            fixture.Replay();
            fixture.plugin.sessionStarted = false;
            TerminalCheck(fixture.NativeAllowed(fixture.plate), "outside-session-keeps-native");
            fixture.plugin.sessionStarted = true;
            fixture.plugin.IsClient = false;
            TerminalCheck(fixture.NativeAllowed(fixture.plate), "host-keeps-native");

            fixture = new TerminalFixture();
            fixture.Replay();
            TerminalCheck(fixture.NativeAllowed(new PressurePlate()), "unrelated-plate-keeps-native");
            fixture.plugin.ClearPressureDoorTerminals();
            TerminalCheck(fixture.plugin.pressureDoorTerminals.Count == 0 && fixture.NativeAllowed(fixture.plate),
                "floor-clear-removes-input-consumer");

            fixture = new TerminalFixture();
            fixture.value.Held = true;
            fixture.Replay();
            TerminalCheck(fixture.door.Calls == 0 && fixture.plate.sprite.Writes == 0
                && fixture.NativeAllowed(fixture.plate), "held-state-keeps-native");
            fixture = new TerminalFixture();
            fixture.plugin.networkRooms[NetworkRoomKey(fixture.room.area.basePosition)].sequence = 0;
            fixture.Replay();
            TerminalCheck(fixture.door.Calls == 0 && fixture.plate.sprite.Writes == 0
                && fixture.NativeAllowed(fixture.plate), "room-barrier-keeps-native");
            Console.WriteLine("SUMMARY checks=" + terminalChecks + " failures=" + terminalFailures);
        }
    }
}
