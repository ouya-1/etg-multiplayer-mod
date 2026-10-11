using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 12345;
        private const byte ProtocolRevision = 112;
        private bool sessionStarted = true, IsClient, hosting = true, ready = true;
        private bool localDowned;
        private readonly List<byte[]> broadcasts = new List<byte[]>();
        private bool EnvironmentSceneReady() { return ready; }
        private readonly List<byte[]> roomBroadcasts = new List<byte[]>();
        private void BroadcastWorldPacket(byte[] packet)
        {
            if (packet[4] == 0x74) roomBroadcasts.Add(packet);
            else broadcasts.Add(packet);
        }
        private uint roomStateSequence;
        private byte[] BuildRoomStatePacket(List<RoomHandler> rooms, int start, int count, uint sequence)
        {
            byte[] packet = new byte[12];
            packet[4] = 0x74;
            packet[6] = (byte)count;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            return packet;
        }
        private bool throwEnvironmentLog;
        private int environmentLogCalls;
        private void EnvironmentLogThrottled(string key, string message)
        {
            environmentLogCalls++;
            if (throwEnvironmentLog) throw new System.IO.IOException("observer log substitute failure");
        }
        private sealed class NetworkRoom { public int enemies; public byte flags; public uint sequence = 1; }
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private static int NetworkRoomKey(IntVector2 origin) { return (origin.x << 16) | (origin.y & 65535); }

        private static void TestPressureDoorState()
        {
            var host = Instance = new EtgMultiplayerPlugin();
            var room = RoomExtensions.Room = new RoomHandler();
            GameManager.HasInstance = true;
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            var door = new DungeonDoorController { Id = 11, upstreamRoom = room };
            var plate = new PressurePlate();
            PressureDoorAssignedPostfix(door, plate);
            PressureDoorTriggeredPostfix(door, plate);
            Check(host.broadcasts.Count == 0, "sealed native callback cannot publish success");
            door.IsSealed = false;
            door.subsidiaryBlocker = new DungeonDoorSubsidiaryBlocker();
            PressureDoorTriggeredPostfix(door, plate);
            Check(host.broadcasts.Count == 0, "subsidiary still sealed cannot publish success");
            door.subsidiaryBlocker.isSealed = false;
            PressureDoorTriggeredPostfix(door, plate);
            Check(host.broadcasts.Count == 1 && host.pressureDoorTerminals.Count == 1, "native terminal broadcasts");
            byte[] packet = host.broadcasts[0];
            Check(host.roomBroadcasts.Count == 1 && host.roomBroadcasts[0][6] == 1
                && BitConverter.ToUInt32(host.roomBroadcasts[0], 8) == BitConverter.ToUInt32(packet, 12),
                "native event carries its endpoint snapshot barrier");
            PressureDoorTriggeredPostfix(door, plate);
            Check(host.broadcasts.Count == 1, "duplicate native trigger deduplicates");
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 2, "terminal snapshot resends lost event");
            Check(host.roomBroadcasts.Count == 2
                && BitConverter.ToUInt32(host.broadcasts[1], 12) > BitConverter.ToUInt32(packet, 12)
                && BitConverter.ToUInt32(host.roomBroadcasts[1], 8) == BitConverter.ToUInt32(host.broadcasts[1], 12),
                "resend publishes a fresh endpoint barrier");
            door.IsSealed = true;
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 3 && host.broadcasts[2][26] == 1,
                "snapshot revokes a resealed door");
            door.IsSealed = false;
            door.subsidiaryBlocker.isSealed = true;
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 4 && host.broadcasts[3][26] == 1,
                "snapshot respects resealed subsidiary blocker");
            door.subsidiaryBlocker.isSealed = false;
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 5 && host.broadcasts[4][26] == 0,
                "snapshot resumes after native reopening");
            host.pressureDoorBindings.Clear();
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 5, "snapshot requires a current native binding");
            host.HandlePressureDoorState(packet);
            Check(host.pressureDoorTerminals.Count == 1, "host does not admit state");

            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            client.networkRooms[NetworkRoomKey(room.area.basePosition)] = new NetworkRoom();
            client.HandlePressureDoorState(packet);
            client.TickPressureDoorTerminals(1f);
            Check(client.pressureDoorTerminals.Count == 1 && !client.pressureDoorTerminals[0].applied, "missing binding retained");
            for (int i = 0; i < 30; i++) client.TickPressureDoorTerminals(1f);
            Check(client.pressureDoorTerminals.Count == 1, "no finite retry exhaustion");
            var copy = new DungeonDoorController { Id = 11, upstreamRoom = room, BlockNative = true };
            copy.subsidiaryDoor = new DungeonDoorController();
            copy.subsidiaryBlocker = new DungeonDoorSubsidiaryBlocker();
            var copyPlate = new PressurePlate();
            int unrelated = 0;
            copyPlate.OnPressurePlateDepressed = delegate { unrelated++; };
            PressureDoorAssignedPostfix(copy, copyPlate);
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == 1 && copy.IsSealed && !client.pressureDoorTerminals[0].applied, "native guard retained");
            copy.BlockNative = false;
            copy.ThrowNative = true;
            client.TickPressureDoorTerminals(1f);
            Check(!client.pressureDoorTerminals[0].applied, "native exception retained");
            copy.ThrowNative = false;
            client.TickPressureDoorTerminals(1f);
            Check(!copy.IsSealed && !copy.subsidiaryDoor.IsSealed && !copy.subsidiaryBlocker.isSealed
                && client.pressureDoorTerminals[0].applied && unrelated == 0, "door-only native callback");
            int calls = copy.Calls;
            client.HandlePressureDoorState(packet);
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && client.pressureDoorTerminals.Count == 1, "duplicate packet never replays terminal");
            copy.IsSealed = true;
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && copy.IsSealed, "later native reseal is not undone");
            copy.IsSealed = false;
            PressureDoorTriggeredPostfix(copy, copyPlate);
            Check(client.broadcasts.Count == 0, "client never republishes");
            client.ClearPressureDoorTerminals();
            Check(client.pressureDoorTerminals.Count == 0 && client.pressureDoorTerminalCursor == 0
                && client.pressureDoorBindings.Count == 1, "world reset clears events not live bindings");
            byte[] invalid = (byte[])packet.Clone();
            invalid[5] = 1;
            client.HandlePressureDoorState(invalid);
            Check(client.pressureDoorTerminals.Count == 0, "request-origin slot rejected");
            invalid = (byte[])packet.Clone();
            invalid[7] = 90;
            client.HandlePressureDoorState(invalid);
            Check(client.pressureDoorTerminals.Count == 0, "old revision rejected");
            client.sessionStarted = false;
            client.HandlePressureDoorState(packet);
            Check(client.pressureDoorTerminals.Count == 0, "inactive session rejected");
            client.sessionStarted = true;
            client.HandlePressureDoorState(packet);
            copy.IsSealed = true;
            client.ready = false;
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls, "loading does not replay");
            client.ready = true;
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls + 1, "ready resumes pending");
            client.ClearPressureDoorTerminals();
            for (int i = 1; i <= PressureDoorTerminalCapacity + 5; i++)
                client.RememberPressureDoorTerminal(new PressureDoorEvent { DoorId = i, Sequence = 1 });
            Check(client.pressureDoorTerminals.Count == PressureDoorTerminalCapacity, "bounded terminal ledger");
            host.ClearPressureDoorTerminals();
            host.pressureDoorBindings.Clear();
            Instance = host;
            for (int i = 1; i <= 20; i++)
            {
                PressureDoorAssignedPostfix(new DungeonDoorController {
                    Id = i, upstreamRoom = room, IsSealed = false
                }, new PressurePlate());
                host.RememberPressureDoorTerminal(new PressureDoorEvent { DoorId = i, Sequence = 1 });
            }
            Instance = client;
            int sent = host.broadcasts.Count;
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count - sent == 8, "bounded snapshots per tick");
            sent = host.broadcasts.Count;
            host.TickPressureDoorTerminals(0f);
            Check(host.broadcasts.Count == sent, "snapshot rate limit");

            client.ClearPressureDoorTerminals();
            client.TickPressureDoorTerminals(0f);
            client.HandlePressureDoorState(packet);
            copy.IsSealed = true;
            calls = copy.Calls;
            client.TickPressureDoorTerminals(0.01f);
            Check(copy.Calls == calls + 1, "fresh client event does not wait for snapshot timer");

            client.ClearPressureDoorTerminals();
            for (int i = 100; i < 300; i++)
                client.pressureDoorTerminals.Add(new PressureDoorTerminal {
                    value = new PressureDoorEvent { DoorId = i, Sequence = 1 }, applied = true
                });
            client.HandlePressureDoorState(packet);
            copy.IsSealed = true;
            calls = copy.Calls;
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls + 1, "completed entries do not consume replay budget");

            client.ClearPressureDoorTerminals();
            client.RememberPressureDoorTerminal(new PressureDoorEvent { DoorId = 22, Sequence = 1 });
            client.TickPressureDoorTerminals(1f);
            client.HandlePressureDoorState(packet);
            copy.IsSealed = true;
            calls = copy.Calls;
            client.TickPressureDoorTerminals(0f);
            Check(copy.Calls == calls + 1, "missing binding retry does not delay a fresh event");

            client.ClearPressureDoorTerminals();
            client.HandlePressureDoorState(packet);
            copy.IsSealed = true;
            copy.BlockNative = true;
            calls = copy.Calls;
            client.TickPressureDoorTerminals(1f);
            client.TickPressureDoorTerminals(0.1f);
            client.TickPressureDoorTerminals(0.1f);
            Check(copy.Calls == calls + 1, "failed native event has per-entry retry delay");
            client.TickPressureDoorTerminals(0.56f);
            Check(copy.Calls == calls + 2, "failed native event retries after its own deadline");
            copy.BlockNative = false;

            client.ClearPressureDoorTerminals();
            var batch = new List<DungeonDoorController>();
            for (int i = 0; i < 20; i++)
            {
                var nextDoor = new DungeonDoorController { Id = 1000 + i, upstreamRoom = room };
                batch.Add(nextDoor);
                PressureDoorAssignedPostfix(nextDoor, new PressurePlate());
                client.RememberPressureDoorTerminal(new PressureDoorEvent { DoorId = nextDoor.Id, Sequence = 1 });
            }
            client.TickPressureDoorTerminals(0f);
            Check(batch.FindAll(d => !d.IsSealed).Count == 8, "client native work bounded to eight per frame");
            client.TickPressureDoorTerminals(0f);
            Check(batch.FindAll(d => !d.IsSealed).Count == 16, "next frame services next pending batch");
            client.TickPressureDoorTerminals(0f);
            Check(batch.FindAll(d => !d.IsSealed).Count == 20, "pending batch drains without snapshot delay");

            client.ClearPressureDoorTerminals();
            copy.IsSealed = true;
            room.CanUnseal = false;
            calls = copy.Calls;
            client.HandlePressureDoorState(packet);
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls && !client.pressureDoorTerminals[0].applied,
                "late first event cannot bypass upstream combat unseal condition");
            for (int i = 0; i < 30; i++) client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && client.pressureDoorTerminals.Count == 1,
                "combat hold retains pending event without invoking native handler");
            room.CanUnseal = true;
            copy.downstreamRoom = new RoomHandler { CanUnseal = false };
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls,
                "downstream combat condition also holds late event");
            copy.downstreamRoom.CanUnseal = true;
            client.TickPressureDoorTerminals(1f);
            Check(!copy.IsSealed && copy.Calls == calls + 1 && client.pressureDoorTerminals[0].applied,
                "pending event resumes after both native combat conditions clear");
            copy.IsSealed = true;
            room.CanUnseal = false;
            client.TickPressureDoorTerminals(1f);
            room.CanUnseal = true;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls + 1,
                "completed event stays completed across subsequent combat");

            client.ClearPressureDoorTerminals();
            calls = copy.Calls;
            client.networkRooms.Clear();
            client.HandlePressureDoorState(packet);
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls && !client.pressureDoorTerminals[0].applied,
                "unknown authoritative room holds first event");
            int upstreamKey = NetworkRoomKey(room.area.basePosition);
            client.networkRooms[upstreamKey] = new NetworkRoom { enemies = 2 };
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls,
                "authoritative enemies hold event despite empty native list");
            client.networkRooms[upstreamKey].enemies = 0;
            copy.downstreamRoom.area.basePosition = new IntVector2 { x = 12, y = 34 };
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls, "unknown downstream authority holds event");
            int downstreamKey = NetworkRoomKey(copy.downstreamRoom.area.basePosition);
            client.networkRooms[downstreamKey] = new NetworkRoom { enemies = 1 };
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls, "downstream authoritative enemies hold event");
            client.networkRooms[downstreamKey].enemies = 0;
            client.networkRooms[123456] = new NetworkRoom { enemies = 9 };
            client.TickPressureDoorTerminals(1f);
            Check(!copy.IsSealed && copy.Calls == calls + 1 && client.pressureDoorTerminals[0].applied,
                "known clear endpoints resume independently of unrelated combat");

            client.ClearPressureDoorTerminals();
            copy.IsSealed = true;
            calls = copy.Calls;
            client.networkRooms[upstreamKey].flags = 1;
            client.HandlePressureDoorState(packet);
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls && !client.pressureDoorTerminals[0].applied,
                "authoritative upstream seal holds zero-enemy event");
            for (int i = 0; i < 30; i++) client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && client.pressureDoorTerminals.Count == 1,
                "authoritative seal retains pending event");
            client.networkRooms[upstreamKey].flags = 0;
            client.networkRooms[downstreamKey].flags = 1;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls,
                "authoritative downstream seal holds zero-enemy event");
            client.networkRooms[upstreamKey].flags = 6;
            client.networkRooms[downstreamKey].flags = 2;
            client.networkRooms[123456].flags = 1;
            client.TickPressureDoorTerminals(1f);
            Check(!copy.IsSealed && copy.Calls == calls + 1 && client.pressureDoorTerminals[0].applied,
                "seal release resumes despite unrelated seal and non-seal flags");
            copy.IsSealed = true;
            client.networkRooms[upstreamKey].flags = 1;
            client.TickPressureDoorTerminals(1f);
            client.networkRooms[upstreamKey].flags = 0;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls + 1,
                "completed event is not replayed after authority seal cycle");

            client.ClearPressureDoorTerminals();
            calls = copy.Calls;
            PressureDoorEvent ordered;
            Check(PressureDoorWire.TryRead(packet, Magic, ProtocolRevision, false, out ordered),
                "ordered fixture decodes");
            ordered.Sequence = 10;
            client.networkRooms[upstreamKey].sequence = 9;
            client.networkRooms[downstreamKey].sequence = 10;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls, "older clear snapshot cannot release event");
            client.networkRooms[upstreamKey].sequence = 10;
            client.networkRooms[downstreamKey].sequence = 9;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls, "downstream snapshot also reaches barrier");
            client.networkRooms[downstreamKey].sequence = 11;
            client.TickPressureDoorTerminals(1f);
            Check(!copy.IsSealed && copy.Calls == calls + 1, "matching or newer snapshots release event");
            Check(client.PressureDoorAuthorityClear(room, uint.MaxValue),
                "room sequence comparison accepts wraparound");
            client.networkRooms[upstreamKey].sequence = uint.MaxValue;
            Check(!client.PressureDoorAuthorityClear(room, 1),
                "pre-wrap snapshot cannot release post-wrap event");

            client.ClearPressureDoorTerminals();
            ordered.Sequence = 20;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.pressureDoorTerminals[0].retryAt = 42f;
            ordered.Sequence = 21;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            Check(client.pressureDoorTerminals[0].value.Sequence == 21
                && client.pressureDoorTerminals[0].retryAt == 42f,
                "pending resend advances barrier without resetting backoff");
            ordered.Sequence = 20;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            Check(client.pressureDoorTerminals[0].value.Sequence == 21, "late resend cannot regress barrier");
            ordered.Sequence = 22;
            ordered.PlateX += 1f;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            Check(client.pressureDoorTerminals[0].value.Sequence == 21,
                "newer conflicting identity cannot replace admitted binding");
            ordered.PlateX -= 1f;
            client.pressureDoorTerminals[0].applied = true;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            Check(client.pressureDoorTerminals[0].applied && client.pressureDoorTerminals[0].value.Sequence == 21,
                "fresh resend never rearms completed event");
            client.ClearPressureDoorTerminals();
            ordered.Sequence = uint.MaxValue;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            ordered.Sequence = 1;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            Check(client.pressureDoorTerminals[0].value.Sequence == 1, "resend barrier advances across wrap");

            client.ClearPressureDoorTerminals();
            copy.IsSealed = true;
            calls = copy.Calls;
            ordered.Sequence = 30;
            byte[] oldOpen = PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered);
            client.HandlePressureDoorState(oldOpen);
            ordered.Sequence = 31;
            byte[] hold = PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered);
            hold[26] = 1;
            client.HandlePressureDoorState(hold);
            client.networkRooms[upstreamKey].sequence = 31;
            client.networkRooms[downstreamKey].sequence = 31;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls && !client.pressureDoorTerminals[0].applied,
                "newer native seal revokes pending open even with clear room snapshots");
            client.HandlePressureDoorState(oldOpen);
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls && client.pressureDoorTerminals[0].value.Sequence == 31,
                "late open cannot replace newer hold");
            ordered.Sequence = 31;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && client.pressureDoorTerminals[0].value.Held,
                "equal sequence cannot replace hold");
            ordered.Sequence = 32;
            ordered.DoorX += 1f;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && client.pressureDoorTerminals[0].value.Held,
                "conflicting location cannot release hold");
            ordered.DoorX -= 1f;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls && !client.pressureDoorTerminals[0].value.Held,
                "reopen still waits for refreshed room barrier");
            client.networkRooms[upstreamKey].sequence = 32;
            client.networkRooms[downstreamKey].sequence = 32;
            client.TickPressureDoorTerminals(1f);
            Check(copy.Calls == calls + 1 && client.pressureDoorTerminals[0].applied,
                "newer reopening resumes held event once");
            copy.IsSealed = true;
            ordered.Sequence = 33;
            ordered.Held = true;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            ordered.Sequence = 34;
            ordered.Held = false;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.networkRooms[upstreamKey].sequence = 34;
            client.networkRooms[downstreamKey].sequence = 34;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == calls + 1,
                "hold and reopen never rearm completed event");

            client.ClearPressureDoorTerminals();
            ordered.Sequence = uint.MaxValue;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            ordered.Sequence = 1;
            ordered.Held = true;
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, ordered));
            client.networkRooms[upstreamKey].sequence = 1;
            client.networkRooms[downstreamKey].sequence = 1;
            client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && client.pressureDoorTerminals[0].value.Held
                && client.pressureDoorTerminals[0].value.Sequence == 1,
                "hold advances across sequence wrap");
            client.ClearPressureDoorTerminals();
            for (int i = 100; i < 300; i++)
                client.RememberPressureDoorTerminal(new PressureDoorEvent { DoorId = i, Sequence = 1, Held = true });
            client.HandlePressureDoorState(packet);
            calls = copy.Calls;
            client.TickPressureDoorTerminals(0f);
            Check(copy.Calls == calls + 1, "held entries do not consume native replay budget");
            TestPressureDoorSingleCallback();
            TestPressureDoorSealObservations();
        }

        private static void TestPressureDoorSingleCallback()
        {
            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            var room = RoomExtensions.Room = new RoomHandler();
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            int roomKey = NetworkRoomKey(room.area.basePosition);
            var door = new DungeonDoorController { Id = 800, upstreamRoom = room, IsSealed = false };
            var sibling = new DungeonDoorController { Id = 801, upstreamRoom = room };
            var plate = new PressurePlate();
            int unrelated = 0;
            plate.OnPressurePlateDepressed += delegate { unrelated++; };
            door.AssignPressurePlate(plate);
            sibling.AssignPressurePlate(plate);
            PressureDoorAssignedPostfix(door, plate);
            Check(plate.OnPressurePlateDepressed.GetInvocationList().Length == 3,
                "native callback fixture starts with separate subscriptions");
            var value = new PressureDoorEvent { DoorId = 800, Sequence = 10, Held = true };
            client.HandlePressureDoorState(PressureDoorWire.Build(Magic, ProtocolRevision, false, value));
            client.TickPressureDoorTerminals(1f);
            Check(door.Calls == 0 && plate.OnPressurePlateDepressed.GetInvocationList().Length == 3,
                "held already-open door does not consume callback");
            value.Sequence = 20;
            value.Held = false;
            byte[] open = PressureDoorWire.Build(Magic, ProtocolRevision, false, value);
            client.HandlePressureDoorState(open);
            room.CanUnseal = false;
            client.TickPressureDoorTerminals(1f);
            Check(door.Calls == 0 && !client.pressureDoorTerminals[0].applied,
                "already-open lifecycle respects native combat hold");
            room.CanUnseal = true;
            client.TickPressureDoorTerminals(1f);
            Check(door.Calls == 0 && !client.pressureDoorTerminals[0].applied,
                "already-open lifecycle waits for authoritative room");
            client.networkRooms[roomKey] = new NetworkRoom { sequence = 19 };
            client.TickPressureDoorTerminals(1f);
            Check(door.Calls == 0 && !client.pressureDoorTerminals[0].applied,
                "already-open lifecycle waits for room sequence barrier");
            client.networkRooms[roomKey].sequence = 20;
            client.TickPressureDoorTerminals(1f);
            Check(door.Calls == 1 && client.pressureDoorTerminals[0].applied
                && plate.OnPressurePlateDepressed.GetInvocationList().Length == 2,
                "already open replay consumes one native callback subscription");
            Check(unrelated == 0 && sibling.Calls == 0 && sibling.IsSealed,
                "already open replay does not invoke shared plate consumers");
            door.IsSealed = true;
            plate.OnPressurePlateDepressed(plate);
            Check(door.IsSealed && door.Calls == 1 && unrelated == 1 && sibling.Calls == 1,
                "consumed callback cannot reopen a later reseal on local plate trigger");
            client.HandlePressureDoorState(open);
            client.TickPressureDoorTerminals(1f);
            Check(door.IsSealed && door.Calls == 1,
                "already-open consumed lifecycle stays one-shot on duplicate packet");
        }

        private static void TestPressureDoorSealObservations()
        {
            var host = Instance = new EtgMultiplayerPlugin();
            var room = RoomExtensions.Room = new RoomHandler();
            GameManager.Instance.Dungeon.data.rooms.Add(room);
            var child = new DungeonDoorController { IsSealed = false };
            var blocker = new DungeonDoorSubsidiaryBlocker { isSealed = false };
            var door = new DungeonDoorController { Id = 700, upstreamRoom = room, IsSealed = false,
                subsidiaryDoor = child, subsidiaryBlocker = blocker };
            var plate = new PressurePlate();
            PressureDoorAssignedPostfix(door, plate);
            door.IsSealed = true;
            PressureDoorSealedPostfix(door);
            Check(host.broadcasts.Count == 0, "seal without recorded trigger does not invent terminal");
            door.IsSealed = false;
            PressureDoorTriggeredPostfix(door, plate);
            byte[] initialOpen = host.broadcasts[0];
            door.IsSealed = true;
            PressureDoorSealedPostfix(new DungeonDoorController());
            Check(host.broadcasts.Count == 1, "unrelated seal cannot revoke this binding");
            PressureDoorSealedPostfix(door);
            Check(host.broadcasts.Count == 2 && host.broadcasts[1][26] == 1,
                "native main seal publishes immediate revoke");
            byte[] held = host.broadcasts[1];
            Check(BitConverter.ToUInt32(held, 12) > BitConverter.ToUInt32(initialOpen, 12)
                && BitConverter.ToUInt32(host.roomBroadcasts[1], 8) == BitConverter.ToUInt32(held, 12),
                "immediate revoke has newer matching room barrier");
            PressureDoorSealedPostfix(door);
            Check(host.broadcasts.Count == 2, "duplicate native seal does not flood");
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 3 && host.broadcasts[2][26] == 1,
                "lost immediate revoke recovered by periodic hold");
            door.IsSealed = false;
            PressureDoorSealedPostfix(door);
            Check(host.broadcasts.Count == 3, "silent unseal is not reported as a seal");
            host.TickPressureDoorTerminals(1f);
            Check(host.broadcasts.Count == 4 && host.broadcasts[3][26] == 0,
                "native reopen snapshot releases observed hold");
            child.IsSealed = true;
            PressureDoorSealedPostfix(child);
            Check(host.broadcasts.Count == 5 && host.broadcasts[4][26] == 1,
                "native subsidiary door seal publishes immediate revoke");
            child.IsSealed = false;
            host.TickPressureDoorTerminals(1f);
            blocker.isSealed = true;
            PressureDoorBlockerSealedPostfix(blocker);
            Check(host.broadcasts.Count == 7 && host.broadcasts[6][26] == 1,
                "native subsidiary blocker seal publishes immediate revoke");

            var client = Instance = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
            client.HandlePressureDoorState(held);
            client.HandlePressureDoorState(initialOpen);
            client.TickPressureDoorTerminals(1f);
            Check(client.pressureDoorTerminals.Count == 1 && client.pressureDoorTerminals[0].value.Held,
                "hold received before binding and old open remains held");
            var copy = new DungeonDoorController { Id = 700, upstreamRoom = room };
            PressureDoorAssignedPostfix(copy, new PressurePlate());
            client.networkRooms[NetworkRoomKey(room.area.basePosition)] = new NetworkRoom { sequence = 100 };
            for (int i = 0; i < 30; i++) client.TickPressureDoorTerminals(1f);
            Check(copy.IsSealed && copy.Calls == 0 && !client.pressureDoorTerminals[0].applied,
                "late binding cannot consume first hold as open");
            PressureDoorSealedPostfix(copy);
            Check(client.broadcasts.Count == 0, "client native seal never publishes authority");
            Instance = host;
            blocker.isSealed = false;
            host.TickPressureDoorTerminals(1f);
            client.HandlePressureDoorState(host.broadcasts[host.broadcasts.Count - 1]);
            client.TickPressureDoorTerminals(1f);
            Check(!copy.IsSealed && copy.Calls == 1, "late binding resumes after genuine host reopening");

            int sent = host.broadcasts.Count;
            door.IsSealed = true;
            host.sessionStarted = false;
            PressureDoorSealedPostfix(door);
            host.sessionStarted = true;
            host.hosting = false;
            PressureDoorSealedPostfix(door);
            host.hosting = true;
            host.ready = false;
            PressureDoorSealedPostfix(door);
            host.ready = true;
            host.pressureDoorBindings.Clear();
            PressureDoorSealedPostfix(door);
            Check(host.broadcasts.Count == sent, "seal observation respects session host readiness and binding");
            host.ClearPressureDoorTerminals();
            Check(host.pressureDoorTerminals.Count == 0, "world reset clears held lifecycle");
        }

    }
}
