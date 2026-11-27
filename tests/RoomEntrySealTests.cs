using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

public class RoomEventTriggerArea { public List<IntVector2> triggerCells; public List<RoomEventStub> events; }
public class RoomEventStub { public void Trigger(int index) { } }
public class ArtfulDodgerCameraManipulator : RoomEventStub { }

namespace Dungeonator
{
    public partial class RoomHandler
    {
        public enum NPCSealState { SealNone, SealAll }
        public NPCSealState npcSealState;
        public void TimedWaves(int waves) { numberOfTimedWavesOnDeck = waves; }
        public void RunEvent(RoomEventTriggerCondition condition) { ProcessRoomEvents(condition); }
        private void HandleRoomAction(RoomEventTriggerAction action)
        {
            if (!EtgMultiplayer.EtgMultiplayerPlugin.RemoteEntrySealGuard(this, action)) return;
            if (action == RoomEventTriggerAction.SEAL_ROOM) SealRoom();
            if (action == RoomEventTriggerAction.UNSEAL_ROOM) UnsealRoom();
        }
        public enum VisibilityStatus { OBSCURED, CURRENT }
        public VisibilityStatus visibility;
        public bool RevealedOnMap;
        public List<AIActor> actors = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type)
        { return type == ActiveEnemyType.All ? actors : actors.FindAll(a => !a.IgnoreForRoomClear); }
        public int GetActiveEnemiesCount(ActiveEnemyType type) { return GetActiveEnemies(type).Count; }
        public void SealRoom()
        {
            if (EtgMultiplayer.EtgMultiplayerPlugin.ClientRoomMutationGuard()) { IsSealed = true; seals++; }
            EtgMultiplayer.EtgMultiplayerPlugin.SealRoomPostfix(this);
        }
        public void UnsealRoom()
        {
            bool run = EtgMultiplayer.EtgMultiplayerPlugin.ClientRoomMutationGuard();
            if (run && npcSealState != NPCSealState.SealAll && IsSealed) { IsSealed = false; unseals++; }
#if DOOR_ACTION_POSTFIX
            EtgMultiplayer.EtgMultiplayerPlugin.UnsealRoomPostfix(this, run);
#else
            EtgMultiplayer.EtgMultiplayerPlugin.UnsealRoomPostfix(this);
#endif
        }
    }
}

namespace EtgMultiplayer
{
    // Only seal prediction, snapshot handling and local entry/tick are under test. Transport,
    // unrelated subsystems and Unity side effects are stand-ins; no Harmony patches are installed.
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private static int checks, failures;
        private bool sessionStarted = true, hosting, IsClient, localDowned, currentRoomSealed;
        private readonly HashSet<RoomHandler> heldRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private bool BossAssemblyHolding(RoomHandler room) { return heldRooms.Contains(room); }
        // These header fields are outside the room payload consumed by HandleRoomState.
        private const uint Magic = 0;
        private const byte ProtocolRevision = 0;
        private int manualPeer;
        private void SendWorldPacket(byte[] packet, int unused) { }
        private readonly Queue<byte[]> broadcast = new Queue<byte[]>();
        private void BroadcastWorldPacket(byte[] packet) { broadcast.Enqueue(packet); }
        private void ObserveNetworkRooms() { } // The explicit synthetic entry below supplies the observed room.
        private void ObserveRemoteRoomEntriesOnClient() { }
        private void TickDrillRooms() { }
        private void TickBossWalls() { }
        private void TickClientRoomMusic(RoomHandler room, NetworkRoom state) { }
        private bool CanCreateEnemyDummies() { return true; }
        private static byte BossWallRoomFlag(RoomHandler room) { return 0; }
        private static bool IsPermanentSecretRoom(RoomHandler room) { return false; }
        private NativeRoomEntryScope activeNativeRoomEntry;
        private static readonly FieldInfo NativeTimedWaves = typeof(RoomHandler).GetField("numberOfTimedWavesOnDeck", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo NativeRoomTriggerAreas = typeof(RoomHandler).GetField("eventTriggerAreas", BindingFlags.Instance | BindingFlags.NonPublic);
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private void MarkFrameEvent(string unused) { }
        private string RoomName(RoomHandler room) { return room.name; }
        private void LogBoth(string message) { }

        private static RoomHandler MakeRoom(string shape)
        {
            RoomHandler room = new RoomHandler { name = shape };
            room.area.IsProceduralRoom = shape == "procedural";
            if (shape == "null-events") return room;
            var events = room.area.runtimePrototypeData.roomEvents = new List<RoomEventDefinition>();
            if (shape == "empty-events") return room;
            // Wrong action for entry and wrong condition for SEAL_ROOM, before any matching event.
            events.Add(new RoomEventDefinition { condition = RoomEventTriggerCondition.ON_ENTER, action = RoomEventTriggerAction.OTHER });
            events.Add(new RoomEventDefinition { condition = RoomEventTriggerCondition.ON_ENEMIES_CLEARED, action = RoomEventTriggerAction.SEAL_ROOM });
            if (shape != "unrelated")
                events.Add(new RoomEventDefinition { condition = shape == "with-enemies" ? RoomEventTriggerCondition.ON_ENTER_WITH_ENEMIES : RoomEventTriggerCondition.ON_ENTER, action = RoomEventTriggerAction.SEAL_ROOM });
            return room;
        }

        private static EtgMultiplayerPlugin Enterable(RoomHandler local)
        {
            EtgMultiplayerPlugin p = Setup(); p.IsClient = true;
            GameManager.Instance.Dungeon.data.rooms.Add(local);
            Four(local); SetLocal(local, Box(0, 0, 16, 16));
            return p;
        }

        private static void PredictionCases()
        {
            foreach (string shape in new[] { "procedural", "null-events", "empty-events", "unrelated", "on-enter", "with-enemies" })
            foreach (bool live in new[] { false, true })
            {
                RoomHandler host = MakeRoom(shape), client = MakeRoom(shape);
                EtgMultiplayerPlugin p = Enterable(client);
                host.actors.Add(new AIActor { healthHaver = new HealthHaver { IsDead = true } });
                host.actors.Add(new AIActor { IgnoreForRoomClear = true });
                if (live) host.actors.Add(new AIActor());
                else client.actors.Add(new AIActor()); // Make reliance on local AI observable.
                byte[] packet = p.BuildRoomStatePacket(new List<RoomHandler> { host }, 0, 1, 1);
                p.HandleRoomState(packet);
                bool actual = false;
                if (ClientWillSealOnEntry(client, ref actual)) actual = client.WillSealOnEntry();
                Check(actual == host.WillSealOnEntry(), "native door prediction " + shape + " live=" + live);
                ClientRoomEnteredPostfix(client, GameManager.Instance.PrimaryPlayer);
                Check(client.IsSealed == host.WillSealOnEntry(), "entry with known state " + shape + " live=" + live);
            }
        }

        // Alternate two isolated room worlds; relay only packets actually broadcast by the producer.
        private sealed class DoorWorld
        {
            public EtgMultiplayerPlugin plugin;
            public GameManager gm;
            public RoomHandler room;
            public DoorWorld(bool host, bool inside, bool automatic)
            {
                plugin = Setup(); plugin.hosting = host; plugin.IsClient = !host;
                gm = GameManager.Instance; room = MakeRoom("on-enter");
                var events = room.area.runtimePrototypeData.roomEvents;
                events.Clear();
                events.Add(new RoomEventDefinition { condition = RoomEventTriggerCondition.ON_ENTER, action = RoomEventTriggerAction.SEAL_ROOM });
                events.Add(new RoomEventDefinition { condition = automatic ? RoomEventTriggerCondition.ON_ENEMIES_CLEARED : RoomEventTriggerCondition.TIMER, action = RoomEventTriggerAction.UNSEAL_ROOM });
                gm.Dungeon.data.rooms.Add(room);
                RoomHandler local = inside ? room : MakeRoom("empty-events");
                Four(local); SetLocal(local, Box(0, 0, 16, 16));
            }
            public void Use() { GameManager.Instance = gm; Instance = plugin; }
            public void Enter(bool synthetic)
            {
                Use(); plugin.activeNativeRoomEntry = new NativeRoomEntryScope { room = room, player = gm.PrimaryPlayer, remote = synthetic };
                room.RunEvent(RoomEventTriggerCondition.ON_ENTER);
                plugin.activeNativeRoomEntry = null;
                ClientRoomEnteredPostfix(room, gm.PrimaryPlayer);
            }
            public void Deliver(DoorWorld client)
            {
                client.Use();
                while (plugin.broadcast.Count > 0) client.plugin.HandleRoomState(plugin.broadcast.Dequeue());
                client.plugin.TickNetworkRooms(0.1f);
            }
            public byte[] Sample(DoorWorld client)
            {
                Use(); plugin.TickNetworkRooms(0.36f);
                var packets = plugin.broadcast.ToArray();
                Deliver(client); return packets[packets.Length - 1];
            }
        }

        private static void ProducedDoorCases()
        {
            foreach (bool automatic in new[] { false, true })
            {
                string label = automatic ? "automatic clear" : "timed script";
                var host = new DoorWorld(true, false, automatic); var client = new DoorWorld(false, true, automatic);
                byte[] before = host.Sample(client); client.Enter(false);
                Check(client.room.IsSealed && client.room.seals == 1, label + " empty authored entry seals once");
                host.Enter(true); // Original HandleRoomAction prefix suppresses host physical seal.
                if (automatic) { host.room.actors.Add(new AIActor()); host.room.TimedWaves(1); }
                byte[] held = host.Sample(client);
                host.Use(); host.plugin.TickRemoteRoomEvents(1, host.room); byte[] next = host.Sample(client);
                Check(!host.room.IsSealed && host.room.seals == 0 && (held[16] & 1) == 0,
                    label + " remote entry never physically locks host outside");
                Check(held.Length == 20 && before[17] == 0 && held[17] == 1 && next[17] == held[17]
                    && BitConverter.ToUInt32(next, 8) > BitConverter.ToUInt32(held, 8), label + " actual producer repeats logical seal at new sequences");
                Check(client.room.IsSealed && client.room.seals == 1 && client.room.unseals == 0,
                    label + " periodic samples with no door action cannot release occupant");
                host.Use();
                if (automatic)
                {
                    host.room.actors.Clear(); // No active actors, but a wave is pending: not yet unsealed.
                    host.plugin.TickRemoteRoomEvents(1, host.room); host.Sample(client);
                    Check(client.room.IsSealed && client.room.unseals == 0, "pending reinforcement prevents remote automatic unlock");
                    host.Use(); host.room.TimedWaves(0); host.plugin.TickRemoteRoomEvents(1, host.room);
                }
                else
                {
                    host.room.npcSealState = RoomHandler.NPCSealState.SealAll;
                    host.room.RunEvent(RoomEventTriggerCondition.TIMER); byte[] refused = host.Sample(client);
                    Check(refused[17] == held[17] && client.room.IsSealed && client.room.unseals == 0,
                        "NPC SealAll rejects script release without advancing door action");
                    host.Use(); host.room.npcSealState = RoomHandler.NPCSealState.SealNone;
                    host.room.RunEvent(RoomEventTriggerCondition.TIMER);
                }
                Check(host.plugin.broadcast.Count == 1, label + " actual release publishes despite unchanged physical open bit");
                host.plugin.broadcast.Clear(); // Drop the event packet: retain only the next periodic repair.
                byte[] released = host.Sample(client); host.Sample(client);
                Check((released[16] & 1) == 0 && released[17] == 2 && !client.room.IsSealed && client.room.unseals == 1,
                    label + " later periodic snapshot repairs lost release once");
                Check(client.gm.PrimaryPlayer.clears == (automatic ? 1 : 0), label + " no duplicate or invented personal clear");
                client.Enter(false); host.Sample(client);
                Check(client.room.IsSealed && client.room.seals == 2, label + " genuine re-entry not undone by previous release revision");
                host.Enter(true); host.plugin.broadcast.Clear(); host.Use();
                if (automatic) host.plugin.TickRemoteRoomEvents(1, host.room); else host.room.RunEvent(RoomEventTriggerCondition.TIMER);
                host.plugin.broadcast.Clear(); byte[] repaired = host.Sample(client);
                Check(repaired[17] == 4 && !client.room.IsSealed && client.room.unseals == 2,
                    label + " release converges even when intermediate seal and release packets were both missed");
                host.Enter(true); host.Sample(client);
                Check(!client.room.IsSealed && client.room.seals == 2, label + " another remote entry does not replay occupant entry");
            }
            var producer = new DoorWorld(true, false, false); var occupant = new DoorWorld(false, true, false);
            var reentered = new DoorWorld(false, true, false);
            producer.Sample(occupant); occupant.Enter(false); producer.Enter(true); byte[] first = producer.Sample(occupant);
            producer.Use(); producer.room.RunEvent(RoomEventTriggerCondition.TIMER); byte[] second = producer.Sample(reentered);
            reentered.Enter(false); // Only this client knows release 2 when it enters.
            producer.Enter(true); byte[] third = producer.Sample(occupant);
            Check(first[17] == 1 && third[17] == 3 && !occupant.room.IsSealed && occupant.room.unseals == 1
                && occupant.gm.PrimaryPlayer.clears == 0, "missed even release is recovered from the next remote entry without replaying its seal");
            reentered.Use(); reentered.plugin.HandleRoomState(third); reentered.plugin.TickNetworkRooms(0.1f);
            Check(second[17] == 2 && reentered.room.IsSealed && reentered.room.seals == 1 && reentered.room.unseals == 0,
                "another remote entry immediately after known release cannot unlock a new genuine local entry");

            var own = new DoorWorld(true, true, false); var receiver = new DoorWorld(false, true, false);
            own.Enter(false); byte[] sealedPacket = own.Sample(receiver);
            own.Use(); own.room.RunEvent(RoomEventTriggerCondition.TIMER); byte[] openPacket = own.Sample(receiver);
            Check(own.room.seals == 1 && own.room.unseals == 1 && (sealedPacket[16] & 1) == 1 && (openPacket[16] & 1) == 0
                && receiver.room.seals == 1 && receiver.room.unseals == 1 && receiver.gm.PrimaryPlayer.clears == 0,
                "host physically entering and releasing propagates actual sealed-bit transition");
        }

        private static void EntryAndSnapshotCases()
        {
            RoomHandler room = MakeRoom("on-enter"); EtgMultiplayerPlugin p = Enterable(room);
            ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer); p.TickNetworkRooms(0.1f);
            Check(room.seals == 0, "entry without authority waits for first snapshot");
            p.PublishRoom(room, 1, 0, 0); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
            Check(room.IsSealed && room.seals == 1 && room.unseals == 0, "first late empty snapshot applies pending unconditional entry once");

            room = MakeRoom("unrelated"); p = Enterable(room);
            bool prediction = false;
            Check(ClientWillSealOnEntry(room, ref prediction), "unknown room defers prediction to native");
            ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer); p.TickNetworkRooms(0.1f);
            Check(!room.IsSealed && room.seals == 0, "unknown authority does not invent a seal");
            p.PublishRoom(room, 1, 2, 0); p.TickNetworkRooms(0.1f);
            Check(!room.IsSealed && room.seals == 0, "late enemies without authored entry event do not seal");
            p.PublishRoom(room, 2, 2, 1); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
            Check(room.IsSealed && room.seals == 1, "host special seal applies once with enemies but no authored entry");
            p.PublishRoom(room, 3, 2, 0); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
            Check(!room.IsSealed && room.unseals == 1 && room.seals == 1 && GameManager.Instance.PrimaryPlayer.clears == 0,
                "host special unlock with enemies releases without awarding a clear");
            room = MakeRoom("empty-events"); p = Enterable(room);
            ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer);
            p.PublishRoom(room, 1, 0, 1); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
            Check(room.IsSealed && room.seals == 1 && room.unseals == 0, "host can also seal empty scripted room");

            room = MakeRoom("with-enemies"); p = Enterable(room);
            p.PublishRoom(room, 1, 0, 0); ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer);
            p.PublishRoom(room, 2, 1, 0); p.TickNetworkRooms(0.1f);
            p.PublishRoom(room, 3, 1, 0); p.TickNetworkRooms(0.1f);
            Check(room.IsSealed && room.seals == 1 && room.unseals == 0, "remote combat entry stays sealed on successive host-open live snapshots");
            GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = true;
            p.PublishRoom(room, 4, 0, 0); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
            Check(!room.IsSealed && room.unseals == 1 && GameManager.Instance.PrimaryPlayer.clears == 1, "combat clear opens and notifies once even on the doorway");

            // Changing CurrentRoom need not fire OnEntered (e.g. ghost/respawn). A's host seal
            // is not a B seal-to-open transition; B still needs its own late combat seal.
            RoomHandler a = MakeRoom("empty-events"), b = MakeRoom("procedural");
            b.area.basePosition = new IntVector2(8, 8); p = Enterable(a);
            GameManager.Instance.Dungeon.data.rooms.Add(b);
            p.PublishRoom(a, 1, 0, 1); ClientRoomEnteredPostfix(a, GameManager.Instance.PrimaryPlayer);
            p.TickNetworkRooms(0.1f); Four(b); SetLocal(b, Box(0, 0, 16, 16));
            p.PublishRoom(b, 2, 1, 0); p.TickNetworkRooms(0.1f);
            Check(b.IsSealed && b.seals == 1, "other room's host seal cannot suppress own late combat seal");
        }

        public static int RunSealCases()
        {
            PredictionCases(); ProducedDoorCases(); EntryAndSnapshotCases(); DelayedClientSealCases();
            Console.WriteLine("ROOM-ENTRY-SEAL checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures;
        }
    }
}
