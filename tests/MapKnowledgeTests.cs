using System;
using System.Collections.Generic;
using System.Linq;
using Dungeonator;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int positionX, int positionY) { x = positionX; y = positionY; }
}

public class PlayerController
{
    public RoomHandler CurrentRoom;
    public bool EverHadMap;
    public int personalClears;
    public void OnRoomCleared() { personalClears++; }
}

public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
}

public class Minimap
{
    public static Minimap Instance;
    public bool PreventMinimap;
    public readonly List<RoomHandler> revealed = new List<RoomHandler>();
    public bool originalArguments = true;
    public void RevealMinimapRoom(RoomHandler room, bool force, bool build, bool current)
    {
        originalArguments &= force && build && !current;
        room.RevealedOnMap = true;
        revealed.Add(room);
    }
    public void RevealAllRooms(bool revealSecretRooms)
    {
        if (PreventMinimap) return;
        foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
            if (room.connectedRooms.Count != 0 && (revealSecretRooms || !room.secret))
                RevealMinimapRoom(room, true, true, false);
    }
}

namespace Dungeonator
{
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler
    {
        public enum VisibilityStatus { OBSCURED, CURRENT, VISITED, REOBSCURED }
        public enum ActiveEnemyType { All, RoomClear }
        public RoomArea area = new RoomArea();
        public VisibilityStatus visibility;
        public bool forcedMap, IsSealed, secret, secretOpen, forceTeleportersActive;
        public int enemies, liveEnemies, wakes, unseals;
        public byte bossFlag;
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public bool RevealedOnMap { get { return visibility != VisibilityStatus.OBSCURED || forcedMap; } set { forcedMap = value; } }
        public bool TeleportersActive { get { return (visibility != VisibilityStatus.OBSCURED && visibility != VisibilityStatus.REOBSCURED) || forceTeleportersActive; } }
        public bool HasActiveEnemies(ActiveEnemyType unused) { return enemies > 0; }
        public int GetActiveEnemiesCount(ActiveEnemyType unused) { return enemies; }
        public void SetRoomActive(bool active) { if (active) wakes++; }
        public void UnsealRoom() { IsSealed = false; unseals++; }
        public string GetRoomName() { return area.basePosition.x + "," + area.basePosition.y; }
    }
    public class DungeonData { public readonly List<RoomHandler> rooms = new List<RoomHandler>(); }
    public class Dungeon { public DungeonData data = new DungeonData(); }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = WireProtocol.Magic;
        private const byte ProtocolRevision = WireProtocol.Revision, MsgRoomState = 0x74;
        private const int RoomRecordSize = 8;
        private bool IsClient, sessionStarted = true, ready = true, currentRoomSealed, applyingNetworkRoom;
        private PeerHandle manualPeer;
        private uint roomStateSequence;
        private float roomStateTimer, roomObservationTimer, clientSealDiagAt;
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private readonly HashSet<RoomHandler> awakeNetworkRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> revealedMapRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private readonly Dictionary<int, int> ownRoomClearArmed = new Dictionary<int, int>();
        private readonly HashSet<int> ownRoomClearsApplied = new HashSet<int>();
        public readonly List<byte[]> sent = new List<byte[]>();
        public int nativeEntries;
        private readonly Dictionary<RoomHandler, byte> remoteEntryDoorRevisions = new Dictionary<RoomHandler, byte>();
        private sealed class NetworkRoom { public IntVector2 origin; public byte flags, remoteDoorRevision; public int enemies; public uint sequence; }
        private bool CanCreateEnemyDummies() { return ready; }
        // Permanent-secret classification is a CLR stand-in, not the native room category lookup.
        private static bool IsPermanentSecretRoom(RoomHandler room) { return room.secret; }
        private static byte BossWallRoomFlag(RoomHandler room) { return room.bossFlag; }
        private static int LiveRoomClearEnemies(RoomHandler room) { return room.liveEnemies; }
        private void SendWorldPacket(byte[] packet, PeerHandle unused) { sent.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(packet); }
        private void ObserveNetworkRooms() { nativeEntries++; }
        private void ObserveRemoteRoomEntriesOnClient() { }
        private void SealClientEnteredRoom(RoomHandler room, NetworkRoom state) { }
        private void TickClientRoomMusic(RoomHandler room, NetworkRoom state) { }
        private void ReconcileClearedRoomDarkness(RoomHandler room, byte flags, int enemies) { }
        private void TickBossWalls() { }
        private void LogBoth(string unused) { }
        public void Client(bool value) { IsClient = value; }
        public void Started(bool value) { sessionStarted = value; }
        public void Ready(bool value) { ready = value; }
        public void Receive(byte[] packet) { HandleRoomState(packet); }
        public void Tick(float delta) { TickNetworkRooms(delta); }
        public byte[] Packet(uint sequence) { return BuildRoomStatePacket(GameManager.Instance.Dungeon.data.rooms, 0, GameManager.Instance.Dungeon.data.rooms.Count, sequence); }
        public int States { get { return networkRooms.Count; } }
        public void NewFloor() { networkRooms.Clear(); awakeNetworkRooms.Clear(); revealedMapRooms.Clear(); ghostExploredRooms.Clear(); ownRoomClearArmed.Clear(); ownRoomClearsApplied.Clear(); roomStateSequence = 0; roomStateTimer = roomObservationTimer = 0f; }
    }
}

internal static class MapKnowledgeTests
{
    private static int checks, failures;
    private static void Check(bool condition, string label)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + label);
    }
    private static EtgMultiplayer.EtgMultiplayerPlugin Setup(bool client, out RoomHandler own, out RoomHandler hidden, out RoomHandler secret)
    {
        GameManager.Instance = new GameManager(); Minimap.Instance = new Minimap();
        own = new RoomHandler { visibility = RoomHandler.VisibilityStatus.CURRENT, area = new RoomArea { basePosition = new IntVector2(4, 4) } };
        hidden = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(20, 4) } };
        secret = new RoomHandler { secret = true, area = new RoomArea { basePosition = new IntVector2(40, 4) } };
        own.connectedRooms.Add(hidden); hidden.connectedRooms.Add(own); secret.connectedRooms.Add(hidden);
        GameManager.Instance.Dungeon.data.rooms.AddRange(new[] { own, hidden, secret });
        GameManager.Instance.PrimaryPlayer.CurrentRoom = own;
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin(); plugin.Client(client); return plugin;
    }
    public static int Main(string[] arguments)
    {
        bool expectedRegression = arguments.Length != 0 && arguments[0] == "baseline";
        RoomHandler own, hidden, secret;
        EtgMultiplayer.EtgMultiplayerPlugin host = Setup(false, out own, out hidden, out secret);
        hidden.RevealedOnMap = true;
        byte[] knowledge = host.Packet(1u);
        Check((knowledge[24] & 32) != 0 && (knowledge[24] & 2) == 0, "forced-map-knowledge-has-independent-bit-without-visibility");
        own.IsSealed = true; own.enemies = 5; own.liveEnemies = 2; own.bossFlag = 8;
        byte[] combat = host.Packet(2u);
        Check((combat[16] & 15) == 15 && BitConverter.ToUInt16(combat, 18) == 2, "existing-combat-flags-and-live-count-remain-original");

        EtgMultiplayer.EtgMultiplayerPlugin client = Setup(true, out own, out hidden, out secret);
        client.Receive(knowledge); client.Tick(0f);
        Check(hidden.RevealedOnMap, "host-forced-map-reaches-unvisited-client-room");
        Check(hidden.visibility == RoomHandler.VisibilityStatus.OBSCURED && !hidden.TeleportersActive && !secret.secretOpen && !GameManager.Instance.PrimaryPlayer.EverHadMap, "shared-knowledge-does-not-grant-item-open-wall-visit-or-activate-teleporter");
        client.Receive(knowledge); client.Tick(0f);
        Check(Minimap.Instance.revealed.Count(room => room == hidden) == 1 && Minimap.Instance.originalArguments, "duplicate-host-knowledge-reveals-once-through-original-map-api");
        Check(GameManager.Instance.PrimaryPlayer.personalClears == 0, "map-knowledge-does-not-invent-personal-room-clear");
        client.Tick(0.1f); Check(client.sent.Count == 1, "client-report-keeps-existing-point-three-five-second-period");
        client.Tick(0.26f); Check(client.sent.Count == 2, "client-report-recurs-without-replaying-item-random-roll");
        Check(client.sent.Count == 2 && client.sent[1][4] == 0x74 && (client.sent[1][24] & 32) != 0, "client-periodic-report-carries-real-current-map-knowledge");
        byte[] uplink = client.sent.Count == 0 ? knowledge : client.sent[client.sent.Count - 1];
        uplink[24] |= 15; Array.Copy(BitConverter.GetBytes((ushort)99), 0, uplink, 26, 2);
        host = Setup(false, out own, out hidden, out secret); host.Receive(uplink);
        Check(hidden.RevealedOnMap && host.States == 0, "host-consumes-client-knowledge-without-adopting-client-room-state");
        Check(!hidden.IsSealed && hidden.enemies == 0 && hidden.visibility == RoomHandler.VisibilityStatus.OBSCURED && host.nativeEntries == 0, "client-combat-flags-cannot-seal-engage-or-visit-host-room");
        host.Receive(uplink); Check(Minimap.Instance.revealed.Count(room => room == hidden) == 1, "repeated-uplink-and-echo-keep-map-outcome-idempotent");
        byte[] relayed = host.Packet(3u);
        Check((relayed[24] & 32) != 0, "host-periodic-snapshot-relays-client-discovered-knowledge");
        client = Setup(true, out own, out hidden, out secret); client.Receive(relayed); client.Tick(0f);
        Check(hidden.RevealedOnMap, "another-participant-receives-same-current-floor-knowledge");

        host = Setup(false, out own, out hidden, out secret);
        byte[] visitedOnly = host.Packet(4u); visitedOnly[24] = 2;
        host.Receive(visitedOnly); Check(!hidden.RevealedOnMap, "host-ignores-uplink-visibility-without-knowledge-bit");
        client = Setup(true, out own, out hidden, out secret); client.Receive(visitedOnly); client.Tick(0f);
        Check(hidden.RevealedOnMap, "existing-host-visibility-reveal-regression-remains");
        host = Setup(false, out own, out hidden, out secret);
        byte[] unknownRoom = host.Packet(5u); unknownRoom[24] = 32;
        Array.Copy(BitConverter.GetBytes((short)21), 0, unknownRoom, 20, 2);
        host.Receive(unknownRoom); Check(!hidden.RevealedOnMap, "uplink-only-matches-real-current-floor-room-origin");
        byte[] malformed = host.Packet(6u); malformed[24] = 32; malformed[32] = 128;
        host.Receive(malformed); Check(!hidden.RevealedOnMap, "invalid-later-record-rejects-whole-uplink-before-map-side-effect");
        byte[] repeatedOrigin = host.Packet(7u); repeatedOrigin[24] = 32;
        Array.Copy(repeatedOrigin, 20, repeatedOrigin, 28, 4);
        host.Receive(repeatedOrigin); Check(!hidden.RevealedOnMap, "duplicate-room-origin-rejects-before-map-side-effect");
        byte[] zeroSequence = host.Packet(0u); zeroSequence[24] = 32;
        host.Receive(zeroSequence); Check(!hidden.RevealedOnMap, "zero-sequence-keeps-existing-receive-boundary");
        client = Setup(true, out own, out hidden, out secret); client.Started(false); client.Tick(0f);
        Check(client.sent.Count == 0, "offline-tick-does-not-publish-map-knowledge");
        client.Started(true); client.Ready(false); client.Tick(0f);
        Check(client.sent.Count == 0, "loading-readiness-keeps-existing-tick-gate");

        foreach (string item in new[] { "Map", "Ring", "Blueprint" })
        {
            client = Setup(true, out own, out hidden, out secret);
            if (item == "Map") GameManager.Instance.PrimaryPlayer.EverHadMap = true;
            Minimap.Instance.RevealAllRooms(item != "Ring");
            byte[] itemKnowledge = client.Packet(8u);
            bool secretKnowledge = item != "Ring";
            Check((itemKnowledge[24] & 32) != 0 && ((itemKnowledge[32] & 32) != 0) == secretKnowledge, "original-item-result-retains-real-secret-range-" + item);
            host = Setup(false, out own, out hidden, out secret); host.Receive(itemKnowledge);
            Check(hidden.RevealedOnMap && secret.RevealedOnMap == secretKnowledge && !secret.secretOpen && !GameManager.Instance.PrimaryPlayer.EverHadMap, "shared-item-result-keeps-owner-metadata-and-unopened-secret-" + item);
        }
        client = Setup(true, out own, out hidden, out secret);
        Check((client.Packet(9u)[24] & 32) == 0 && (client.Packet(9u)[32] & 32) == 0, "ring-negative-roll-model-does-not-invent-map-result");
        Minimap.Instance.PreventMinimap = true; Minimap.Instance.RevealAllRooms(true);
        Check(!hidden.RevealedOnMap && !secret.RevealedOnMap, "native-map-prevention-model-produces-no-knowledge");

        client = Setup(true, out own, out hidden, out secret); client.Tick(0f);
        for (int index = 0; index < 127; index++) GameManager.Instance.Dungeon.data.rooms.Add(new RoomHandler { area = new RoomArea { basePosition = new IntVector2(100 + index, 10) } });
        client.sent.Clear(); client.Tick(0.36f);
        Check(client.sent.Count == 2 && client.sent[0][6] == 128 && client.sent[1][6] == 2, "client-knowledge-report-keeps-existing-bounded-room-chunks");
        Check(client.sent.Count == 2 && BitConverter.ToUInt32(client.sent[0], 8) == BitConverter.ToUInt32(client.sent[1], 8), "all-periodic-room-chunks-use-one-source-sequence");
        client = Setup(true, out own, out hidden, out secret); client.Receive(knowledge); client.Tick(0f);
        client.NewFloor(); GameManager.Instance.Dungeon = new Dungeon();
        RoomHandler newOwn = new RoomHandler { visibility = RoomHandler.VisibilityStatus.CURRENT, area = new RoomArea { basePosition = new IntVector2(4, 4) } };
        RoomHandler newHidden = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(20, 4) } };
        GameManager.Instance.Dungeon.data.rooms.AddRange(new[] { newOwn, newHidden }); GameManager.Instance.PrimaryPlayer.CurrentRoom = newOwn;
        client.sent.Clear(); client.Tick(0f);
        Check(!newHidden.RevealedOnMap && (client.sent.Count == 0 || (client.sent[client.sent.Count - 1][24] & 32) == 0), "new-floor-model-does-not-copy-old-room-knowledge");
        Check(EtgMultiplayer.WireProtocol.ScopeOf(0x74) == EtgMultiplayer.WireProtocol.ScopeFloor, "existing-room-knowledge-message-remains-floor-scoped");
        Console.WriteLine("MAP_KNOWLEDGE checks=" + checks + " failures=" + failures + " nativeExecution=false");
        return expectedRegression ? (failures > 0 ? 0 : 1) : (failures == 0 ? 0 : 1);
    }
}
