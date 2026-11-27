using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace Dungeonator
{
    public partial class RoomHandler
    {
        public enum VisibilityStatus { OBSCURED, CURRENT }
        public VisibilityStatus visibility;
        public bool RevealedOnMap;
        public List<AIActor> actors = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type)
        { return type == ActiveEnemyType.All ? actors : actors.FindAll(a => !a.IgnoreForRoomClear); }
        public int GetActiveEnemiesCount(ActiveEnemyType type) { return GetActiveEnemies(type).Count; }
        public void SealRoom() { if (EtgMultiplayer.EtgMultiplayerPlugin.ClientRoomMutationGuard()) { IsSealed = true; seals++; } }
        public void UnsealRoom() { if (EtgMultiplayer.EtgMultiplayerPlugin.ClientRoomMutationGuard()) { IsSealed = false; unseals++; } }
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
        private void BroadcastWorldPacket(byte[] packet) { throw new NotSupportedException(); }
        private void ObserveNetworkRooms() { throw new NotSupportedException(); }
        private void ObserveRemoteRoomEntriesOnClient() { }
        private void TickDrillRooms() { }
        private void TickBossWalls() { }
        private void TickClientRoomMusic(RoomHandler room, NetworkRoom state) { }
        private bool CanCreateEnemyDummies() { return true; }
        private static byte BossWallRoomFlag(RoomHandler room) { return 0; }
        private static bool IsPermanentSecretRoom(RoomHandler room) { return false; }
        private void PublishNetworkRoom(RoomHandler room) { throw new NotSupportedException(); }
        public static bool RemoteEntrySealGuard(RoomHandler room, RoomEventTriggerAction action) { throw new NotSupportedException(); }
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

        private static void EntryAndSnapshotCases()
        {
            RoomHandler room = MakeRoom("on-enter");
            EtgMultiplayerPlugin p = Enterable(room);
            p.PublishRoom(room, 4, 0, 0);
            ClientRoomEnteredPostfix(room, GameManager.Instance.PrimaryPlayer);
            Check(room.IsSealed && room.seals == 1, "empty unconditional entry seals once");
            p.TickNetworkRooms(0.1f); p.PublishRoom(room, 3, 0, 0); p.TickNetworkRooms(0.1f);
            Check(room.IsSealed && room.seals == 1 && room.unseals == 0, "cached or stale open snapshot cannot undo unconditional entry");
            p.PublishRoom(room, 5, 0, 0); p.TickNetworkRooms(0.1f); p.TickNetworkRooms(0.1f);
            p.PublishRoom(room, 6, 0, 0); p.TickNetworkRooms(0.1f);
            Check(!room.IsSealed && room.seals == 1 && room.unseals == 1 && GameManager.Instance.PrimaryPlayer.clears == 0,
                "new open snapshot releases once without replaying unconditional entry or awarding a clear");
            p.PublishRoom(room, 7, 1, 0); p.TickNetworkRooms(0.1f);
            Check(!room.IsSealed && room.seals == 1, "later enemies cannot retrigger a pure unconditional entry");

            room = MakeRoom("on-enter"); p = Enterable(room);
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
            PredictionCases(); EntryAndSnapshotCases(); DelayedClientSealCases();
            Console.WriteLine("ROOM-ENTRY-SEAL checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures;
        }
    }
}
