# Offline F3 regression. Compile the production client, host and wire plus the actual
# room-state/teleporter paths with C# 5. No game, sockets, disk assembly or external build.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src'
function Read-Unit($unit) {
    [IO.File]::ReadAllText((Join-Path $src "EtgMultiplayer$unit.cs"))
}
function Section([string]$source, [string]$from, [string]$to) {
    $i = $source.IndexOf($from, [StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing source: $from" }
    $j = $source.IndexOf($to, $i, [StringComparison]::Ordinal)
    if ($j -le $i) { throw "Missing end: $to" }
    $source.Substring($i, $j - $i)
}
function Member([string]$source, [string]$from) {
    # Top-level members of the partial class close at eight spaces.
    (Section $source $from ([char]10 + '        }')) + [char]10 + '        }'
}
$rooms = Read-Unit Rooms
$mastery = Read-Unit MasteryHiddenFloor
$wire = Read-Unit MapTeleportWire
$clientLoop = Section $rooms 'private void TickNetworkRooms(' 'private void ClearNetworkRooms('
$cs = @(
    'using System.Collections.Generic; using System.Runtime.InteropServices;'
    (Read-Unit MapTeleport)
    $wire.Substring($wire.IndexOf('namespace EtgMultiplayer'))
    @'
namespace HarmonyLib {
    public static class AccessTools {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, Flags); }
        public static MethodInfo Method(Type t, string name, Type[] args = null) { return t.GetMethod(name, Flags); }
    }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo m) { if (m == null) throw new Exception("missing prefix"); } }
    public class Harmony { public void Patch(MethodInfo m, HarmonyMethod prefix) {} }
}
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    public class GameObject {
        public bool activeSelf;
        public void SetActive(bool active) { activeSelf = active; }
    }
}
public struct IntVector2 {
    public int x, y;
    public IntVector2(int a, int b) { x = a; y = b; }
}
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
public class Area { public IntVector2 basePosition; public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
public class Hierarchy {
    public TeleporterController child;
    public int searches;
    public T GetComponentInChildren<T>(bool includeInactive) where T : class {
        searches++;
        return includeInactive ? child as T : null;
    }
}
public class TeleporterController {
    private RoomHandler m_room;
    private bool m_activated;
    public int activations;
    public TeleporterController(RoomHandler room, bool active) { m_room = room; m_activated = active; }
    private void Activate() {
        if (m_activated || m_room == null) throw new Exception("duplicate activation");
        activations++;
        m_activated = true;
    }
    public void SetActivated(bool active) { m_activated = active; }
}
namespace Dungeonator {
    public class RoomHandler {
        public enum ActiveEnemyType { RoomClear }
        public enum Door { Open, Sealed, FinalBoss, BossOnlyUnseals, OneWayOnlyUnseals }
        public Area area = new Area();
        public Hierarchy hierarchyParent = new Hierarchy();
        public TeleporterController fallback;
        public Door door;
        public string name = "Far shop";
        public bool IsSealed, RevealedOnMap, forceTeleportersActive, WasEverSecretRoom, IsSecretRoom;
        public bool CompletelyPreventLeaving, combat, visible;
        public object OverrideTilemap;
        public int fallbackSearches;
        public bool TeleportersActive { get { return visible || forceTeleportersActive; } }
        public bool HasActiveEnemies(ActiveEnemyType kind) { return combat; }
        public string GetRoomName() { return name; }
        public bool CanTeleportFromRoom() { return !combat && door != Door.Sealed; }
        public bool CanTeleportToRoom() { return TeleportersActive && door != Door.Sealed; }
        public List<T> GetComponentsInRoom<T>() where T : class {
            fallbackSearches++;
            return fallback == null ? new List<T>() : new List<T> { fallback as T };
        }
        // No SetRoomActive, UnsealRoom, DoUnseal, or forced dispatch overloads in these fakes.
    }
}
public enum PlayerInputState { AllInput, NoInput }
public class PlayerController {
    public RoomHandler CurrentRoom;
    public bool IsInMinecart, IsInCombat, CanReturnTeleport, silent;
    public PlayerInputState CurrentInputState;
    public int dispatches;
    public void AttemptTeleportToRoom(RoomHandler target) {
        dispatches++;
        if (!silent) CurrentInputState = PlayerInputState.NoInput;
    }
    public void Arrive(RoomHandler room) {
        CurrentRoom = room;
        CanReturnTeleport = true;
        CurrentInputState = PlayerInputState.AllInput;
    }
}
public class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
public class Dungeon { public DungeonData data = new DungeonData(); }
public class GameManager {
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController[] AllPlayers;
    public bool IsLoadingLevel, InTutorial;
}
public class GameUIRoot { public static GameUIRoot Instance; public bool DisplayingConversationBar; }
public class MinimapUIController {
    public RoomHandler m_currentTeleportTarget;
    private bool AttemptTeleport() { return true; }
}
public class Minimap {
    public static Minimap Instance;
    public bool PreventAllTeleports, TemporarilyPreventMinimap, deferReveal;
    public int reveals, refreshes;
    public Dictionary<RoomHandler, GameObject> RoomToTeleportMap = new Dictionary<RoomHandler, GameObject>();
    public void RevealMinimapRoom(RoomHandler r, bool force, bool build, bool current) {
        reveals++;
        if (!deferReveal) r.RevealedOnMap = true;
    }
    private void UpdateTeleporterIconForRoom(RoomHandler room) {
        if (room.TeleportersActive && RoomToTeleportMap[room].activeSelf) refreshes++;
    }
}
namespace EtgMultiplayer {
    static class WireProtocol { public const uint Magic = 0x01234567; public const byte Revision = 65; }
    struct PacketSlice {
        private byte[] bytes;
        public PacketSlice(byte[] data) { bytes = data; }
        public int Length { get { return bytes.Length; } }
        public byte this[int i] { get { return bytes[i]; } }
        public uint ReadUInt32(int i) { return BitConverter.ToUInt32(bytes, i); }
    }
    static class MinimapCoopRules {
'@
    (Member (Read-Unit MinimapCoopRules) 'public static bool ShouldBlockClientRemoteTeleporterByNetworkState(')
    '} public partial class EtgMultiplayerPlugin {'
    (Member (Read-Unit GhostExploration) 'private static bool IsPermanentSecretRoom(')
    (Section $mastery 'private static readonly FieldInfo MasteryTeleporterRoomField' 'private static readonly MethodInfo MasteryMirrorStartMethod')
    (Section $mastery 'private static void TeleporterTeammateActivatePostfix(' 'private static bool DemonFaceWaterBeamPrefix(')
    (Section $rooms 'private readonly Dictionary<RoomHandler, GameObject> reconciledTeleportIcons' 'private sealed class ClientRoomClearWitness')
    (Member $rooms 'private sealed class NetworkRoom')
    (Member $rooms 'private static int NetworkRoomKey(')
    (Member $rooms 'private void HandleRoomState(')
    (Member $rooms 'private void ReconcileRoomMapTeleport(')
    (Member $rooms 'internal bool IsNetworkRoomSealedOrOccupied(')
    (Member $rooms 'private bool MapTeleportRoomOpen(')
    (Member $rooms 'internal bool IsNetworkRoomAuthoritativelyCleared(')
    'void ClientRoomPass() { GameManager gm = GameManager.Instance;'
    (Section $clientLoop 'foreach (RoomHandler room in gm.Dungeon.data.rooms)' '// Room sealing is a local-player interaction.')
    '} }'
    @'
        static EtgMultiplayerPlugin Instance;
        const byte ProtocolRevision = WireProtocol.Revision;
        const int RoomRecordSize = 8;
        enum LinkState { Connected, Offline }
        LinkState link = LinkState.Connected;
        class Peer { public int handle = 1; }
        int myFloor = 7, manualPeer = 1, cart;
        byte mySlot = 1;
        bool sessionStarted = true, HasManualPeer = true;
        bool IsClient { get { return HasManualPeer; } }
        bool ClientRecoveryBlocked, gunSoulWorldRecovering, localDowned, clientBossIntro;
        object gunSoulReset;
        int LocalCartKey() { return cart; }
        static bool ConsumeMinimapDockTeleportSuppression() { return false; }
        void InstallMinimapDockDropHooks(Harmony h) {}
        void InstallMinimapCoopHooks(Harmony h) {}
        void LogBoth(string s) { if (!s.StartsWith("Map teleport hooks applied")) throw new Exception(s); }
        readonly List<byte[]> sent = new List<byte[]>();
        void SendWorldPacket(byte[] data, int peer) { sent.Add(data); }
        readonly Dictionary<int,NetworkRoom> roomStateIncoming = new Dictionary<int,NetworkRoom>();
        readonly Dictionary<int,NetworkRoom> networkRooms = new Dictionary<int,NetworkRoom>();
        readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        uint latestClientRoomSequence, nextSequence;
        class Witness { public bool seenEnemyCount; }
        Witness GetClientRoomClearWitness(int key) { return new Witness(); }

        readonly RoomHandler shop = new RoomHandler(), source = new RoomHandler();
        readonly Minimap map = new Minimap();
        readonly GameManager gm = new GameManager();
        PlayerController one, two;
        TeleporterController pad;
        GameObject icon;
        static int checks;
        static void Check(bool ok, string what) {
            if (!ok) throw new Exception("F3: " + what);
            checks++;
        }
        static EtgMultiplayerPlugin New(bool registered = true) {
            Time.unscaledTime = 0;
            EtgMultiplayerPlugin p = Instance = new EtgMultiplayerPlugin();
            GameManager.Instance = p.gm;
            Minimap.Instance = p.map;
            GameUIRoot.Instance = new GameUIRoot();
            p.InstallMapTeleportHooks(new Harmony());
            p.shop.area.basePosition = new IntVector2 { x = 91, y = 43 };
            p.gm.Dungeon.data.rooms.Add(p.shop);
            p.gm.Dungeon.data.rooms.Add(p.source);
            p.one = new PlayerController { CurrentRoom = p.source };
            p.two = new PlayerController { CurrentRoom = p.source };
            p.gm.AllPlayers = new PlayerController[] { p.one, p.two };
            if (registered) p.Register(false);
            return p;
        }
        void Register(bool activated) {
            icon = map.RoomToTeleportMap[shop] = new GameObject();
            pad = shop.hierarchyParent.child = new TeleporterController(shop, activated);
        }
        void Receive(byte flags, byte enemies = 0) {
            byte[] packet = new byte[12 + RoomRecordSize];
            packet[6] = 1;
            BitConverter.GetBytes(++nextSequence).CopyTo(packet, 8);
            packet[12] = 91; packet[14] = 43; packet[16] = flags; packet[18] = enemies;
            HandleRoomState(packet);
            if (IsClient) ClientRoomPass();
        }
        bool Click() { return MapTeleportAttemptPrefix(new MinimapUIController { m_currentTeleportTarget = shop }); }
        static EtgMultiplayerPlugin Requested() {
            EtgMultiplayerPlugin p = New();
            p.Receive(16);
            Check(!p.Click() && p.sent.Count == 1 && p.mapTeleportPendingTxn != 0, "client request");
            return p;
        }
        void Grant(uint txn = 1) {
            HandleMapTeleportVerdict(MapTeleportWire.VerdictForTest(txn, MapTeleportWire.VerdictGrant, MapTeleportWire.ReasonNone));
        }
        void Tick(float t) { Time.unscaledTime = t; TickMapTeleport(0f); }
        bool HostAllows(float x, float y) {
            HandleMapTeleportRequest(MapTeleportWire.RequestForTest(3, x, y), new Peer());
            uint txn; byte verdict, reason;
            Check(MapTeleportWire.ReadVerdict(sent[sent.Count - 1], ProtocolRevision, out txn, out verdict, out reason)
                && txn == 3, "real verdict wire");
            return verdict == MapTeleportWire.VerdictGrant;
        }
        static void Pads() {
            EtgMultiplayerPlugin p = New();
            p.Receive(0);
            Check(!p.shop.RevealedOnMap && p.pad.activations == 0, "clear is not exploration");
            p.Receive(16); // Far shop, no controller Update, hidden hierarchy child.
            Check(p.ghostExploredRooms.Contains(p.shop) && p.shop.RevealedOnMap && p.map.reveals == 1, "party reveal");
            Check(p.shop.forceTeleportersActive && p.icon.activeSelf && p.pad.activations == 1
                && p.map.refreshes == 1 && p.shop.fallbackSearches == 0, "inactive child and icon");
            p.ClientRoomPass();
            TeleporterTeammateActivatePostfix(p.pad);
            Check(p.pad.activations == 1 && p.map.refreshes == 1 && p.shop.hierarchyParent.searches == 2
                && p.shop.fallbackSearches == 0, "one lookup per room pass, no duplicate activation or refresh");
            p.shop.forceTeleportersActive = false;
            p.icon.SetActive(false);
            TeleporterTeammateActivatePostfix(p.pad);
            Check(p.shop.TeleportersActive && p.icon.activeSelf && p.pad.activations == 1
                && p.map.refreshes == 2, "postfix repairs active pad without replaying animation");
            p.map.RoomToTeleportMap[p.shop] = new GameObject();
            p.ClientRoomPass();
            Check(p.map.refreshes == 3 && p.pad.activations == 1, "late replacement icon");
            foreach (byte flags in new byte[] { 2, 32 }) {
                p = New(); p.Receive(flags);
                Check(p.shop.RevealedOnMap && p.shop.TeleportersActive, "normal reveal " + flags);
            }
            p = New(); p.shop.WasEverSecretRoom = true; p.Receive(16);
            Check(!p.shop.RevealedOnMap && !p.ghostExploredRooms.Contains(p.shop), "no secret bit 16");
            p = New(); p.shop.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.SECRET; p.Receive(16);
            Check(!p.shop.RevealedOnMap && p.pad.activations == 0, "secret category");
            p = New(); p.map.deferReveal = true; p.Receive(16); p.Click();
            Check(!p.shop.RevealedOnMap && p.sent.Count == 0 && p.pad.activations == 0, "wait for actual reveal");
            p.map.deferReveal = false; p.ClientRoomPass();
            Check(p.pad.activations == 1, "deferred reveal retry");

            p = New(false); p.Receive(16); p.Click();
            Check(p.shop.RevealedOnMap && !p.shop.TeleportersActive && p.sent.Count == 0
                && p.shop.hierarchyParent.searches == 0, "unregistered rooms never scanned");
            p.Register(true);
            p.shop.hierarchyParent.child = null; p.ClientRoomPass();
            Check(!p.shop.TeleportersActive && !p.icon.activeSelf, "icon registered before controller");
            p.shop.fallback = p.pad; p.ClientRoomPass();
            Check(p.shop.TeleportersActive && p.map.refreshes == 1 && p.pad.activations == 0, "late fallback, already active");
            p = New(); p.shop.RevealedOnMap = true; TeleporterTeammateActivatePostfix(p.pad);
            Check(p.pad.activations == 0, "unknown authoritative clear");
            p.Receive(17); p.Receive(16, 1);
            Check(p.pad.activations == 0, "host seal or combat");
            p.shop.IsSealed = true; p.Receive(16);
            Check(p.shop.IsSealed && p.pad.activations == 0, "no local unseal");
            p.shop.IsSealed = false; p.shop.combat = true; p.ClientRoomPass();
            Check(p.pad.activations == 0, "target combat");
            p.shop.combat = false; p.two.IsInCombat = true; p.ClientRoomPass();
            Check(p.pad.activations == 0, "local combat");
            p.two.IsInCombat = false; p.ClientRoomPass();
            Check(p.pad.activations == 1 && p.icon.activeSelf, "late clear");

            p = New(); p.HasManualPeer = false; p.Receive(16);
            Check(!p.shop.RevealedOnMap, "client echo is not host exploration");
            p.ghostExploredRooms.Add(p.shop); p.Receive(0);
            Check(p.icon.activeSelf && p.pad.activations == 1 && p.Click(), "host party map and native host click");
            p = New(); p.HasManualPeer = false; p.Receive(32);
            Check(p.shop.TeleportersActive, "host normal reveal");
        }
        static void DormantPadRepair() {
            foreach (bool replace in new bool[] { false, true }) {
                string which = replace ? "replaced pad" : "deactivated pad";
                EtgMultiplayerPlugin p = New();
                p.Receive(16);
                TeleporterController original = p.pad;
                Check(original.activations == 1 && p.map.refreshes == 1 && p.shop.forceTeleportersActive
                    && p.icon.activeSelf, "initial reconciliation before " + which);
                if (replace) p.pad = p.shop.hierarchyParent.child = new TeleporterController(p.shop, false);
                else p.pad.SetActivated(false);
                p.Click();
                Check(p.sent.Count == 0, "inactive controller blocks request: " + which);

                // Same active icon, no controller Update. Combat must still defer the repair.
                p.two.IsInCombat = true; p.ClientRoomPass();
                Check(p.pad.activations == (replace ? 0 : 1) && p.map.refreshes == 1, "combat gate: " + which);
                p.two.IsInCombat = false; p.ClientRoomPass();
                Check(p.pad.activations == (replace ? 1 : 2) && p.map.refreshes == 2
                    && p.map.RoomToTeleportMap[p.shop] == p.icon && p.icon.activeSelf
                    && p.shop.forceTeleportersActive, "room pass repairs " + which);
                Check(!p.Click() && p.sent.Count == 1 && p.mapTeleportPendingTxn != 0, "request after " + which);
                p.Grant();
                Check(p.mapTeleportGranted == 1 && p.one.dispatches == 1 && p.two.dispatches == 1,
                    "grant dispatch after " + which);
                p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(.1f);
                Check(p.mapTeleportExecuted == 1, "arrival after " + which);
            }

            // Even an already-active replacement must acquire its own cache entry exactly once.
            EtgMultiplayerPlugin q = New(); q.Receive(16);
            q.pad = q.shop.hierarchyParent.child = new TeleporterController(q.shop, true);
            q.ClientRoomPass(); q.ClientRoomPass();
            Check(q.pad.activations == 0 && q.map.refreshes == 2, "active replacement refreshes once");
        }
        static void Eligibility() {
            EtgMultiplayerPlugin p = New(); p.sessionStarted = false;
            Check(p.Click() && p.sent.Count == 0, "offline native passthrough");
            p = New(); p.shop.visible = true; p.shop.RevealedOnMap = true; p.Click();
            Check(p.sent.Count == 0, "visibility alone cannot stand in for pad activation");
            p = New(); p.Receive(16); p.shop.RevealedOnMap = false; p.Click();
            Check(p.sent.Count == 0, "request fog");
            p = New(); p.Receive(16); p.two.IsInMinecart = true; p.Click();
            Check(p.sent.Count == 0, "second local player minecart");
            p = New(); p.Receive(16); p.shop.door = RoomHandler.Door.Sealed; p.Click();
            Check(p.sent.Count == 0 && p.shop.door == RoomHandler.Door.Sealed, "ordinary sealed door");

            Action<EtgMultiplayerPlugin>[] block = {
                q => q.shop.IsSealed = true, q => q.shop.combat = true,
                q => q.Receive(17), q => q.Receive(16, 2), q => q.shop.RevealedOnMap = false,
                q => q.shop.forceTeleportersActive = false, q => q.pad.SetActivated(false),
                q => q.map.RoomToTeleportMap.Remove(q.shop), q => q.gm.Dungeon.data.rooms.Remove(q.shop),
                q => q.shop.door = RoomHandler.Door.Sealed, q => q.source.door = RoomHandler.Door.Sealed,
                q => q.two.IsInMinecart = true, q => q.cart = 1, q => q.two.IsInCombat = true,
                q => q.source.CompletelyPreventLeaving = true, q => q.map.PreventAllTeleports = true,
                q => GameUIRoot.Instance.DisplayingConversationBar = true, q => q.link = LinkState.Offline,
                q => q.ClientRecoveryBlocked = true, q => q.gunSoulReset = new object(), q => q.gunSoulWorldRecovering = true,
                q => q.localDowned = true, q => q.clientBossIntro = true, q => q.gm.IsLoadingLevel = true
            };
            for (int i = 0; i < block.Length; i++) {
                p = Requested(); block[i](p); p.Grant();
                Check(p.mapTeleportGranted == 1 && p.mapTeleportBlocked == 1 && p.mapTeleportExecuted == 0
                    && p.one.dispatches == 0 && p.two.dispatches == 0 && p.mapTeleportPendingTxn == 0,
                    "pre-dispatch guard " + i);
            }
            foreach (RoomHandler.Door door in new RoomHandler.Door[] { RoomHandler.Door.FinalBoss,
                RoomHandler.Door.BossOnlyUnseals, RoomHandler.Door.OneWayOnlyUnseals }) {
                p = New(); p.Receive(16); p.source.door = p.shop.door = door; p.Click(); p.Grant();
                Check(p.one.dispatches == 1 && p.two.dispatches == 1 && p.shop.door == door, "native exemption " + door);
            }
            p = New(); p.gm.InTutorial = true; p.shop.RevealedOnMap = true;
            p.shop.name = "Tutorial_Room_0065_teleporter"; p.Click();
            Check(p.sent.Count == 0, "tutorial exception not cross-room");
            p.one.CurrentRoom = p.two.CurrentRoom = p.shop; p.Click(); p.Grant(); p.Tick(.1f);
            Check(p.one.dispatches == 1 && p.mapTeleportExecuted == 0, "same-room tutorial: no instant success");
            p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(1.7f);
            Check(p.mapTeleportExecuted == 1, "same-room native completion");
        }
        static void Host() {
            EtgMultiplayerPlugin p = New(false); p.HasManualPeer = false;
            Check(!p.shop.RevealedOnMap && p.HostAllows(91, 43), "host fog must not decide requester fog");
            Check(!p.HostAllows(92, 43) && !p.HostAllows(91, 43.5f), "exact room base only");
            p.shop.IsSealed = true; Check(!p.HostAllows(91, 43), "host seal");
            p.shop.IsSealed = false; p.shop.combat = true; Check(!p.HostAllows(91, 43), "host combat");
            p.shop.combat = false; p.shop.door = RoomHandler.Door.Sealed;
            Check(!p.HostAllows(91, 43), "host sealed door");
            p.shop.door = RoomHandler.Door.FinalBoss; Check(p.HostAllows(91, 43), "host special door");
            p.gm.Dungeon.data.rooms.Remove(p.shop); Check(!p.HostAllows(91, 43), "old floor base");
        }
        static EtgMultiplayerPlugin SixAttempts() {
            EtgMultiplayerPlugin p = Requested();
            for (int i = 1; i <= 5; i++) p.Tick(i * .5f);
            Check(p.sent.Count == 6 && p.mapTeleportRequestRetries == 5 && p.mapTeleportPendingNextAt == 3f, "six at 2.5");
            foreach (float t in new float[] { 2.516f, 2.99f, 2.999f }) {
                p.Tick(t);
                Check(p.sent.Count == 6 && p.mapTeleportPendingTxn == 1 && p.mapTeleportTimeouts == 0, "pending at " + t);
            }
            return p;
        }
        static void TimingAndArrival() {
            EtgMultiplayerPlugin p = SixAttempts(); p.Tick(3); p.Tick(4); p.Grant();
            Check(p.mapTeleportTimeouts == 1 && p.sent.Count == 6 && p.mapTeleportPendingTxn == 0
                && p.mapTeleportStaleVerdicts == 1 && p.one.dispatches == 0, "timeout exactly once, no seventh request");
            p = SixAttempts(); Time.unscaledTime = 3; p.Grant();
            Check(p.mapTeleportTimeouts == 1 && p.one.dispatches == 0, "deadline verdict before tick");
            p = Requested(); p.myFloor++; p.Grant();
            Check(p.mapTeleportStaleVerdicts == 1 && p.one.dispatches == 0, "wrong-floor verdict");
            p = Requested(); p.myFloor++; p.Tick(.01f);
            Check(p.mapTeleportPendingTxn == 0, "floor invalidation before next send");
            p = Requested(); p.Click(); p.Grant();
            Check(p.mapTeleportPendingTxn == 2 && p.one.dispatches == 0, "superseded verdict");
            p.Grant(2); p.myFloor++; p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(.7f);
            Check(p.mapTeleportCancelled == 1 && p.mapTeleportExecuted == 0, "floor change during arrival");
            p = Requested(); p.one.silent = true; p.Grant(); p.two.Arrive(p.shop); p.Tick(1); p.Tick(5);
            Check(p.mapTeleportExecuted == 0 && p.mapTeleportCancelled == 1 && p.mapTeleportPendingTxn == 0,
                "silent refusal is not an arrival");
            p = Requested(); p.one.silent = true; p.Grant(); p.two.Arrive(p.shop);
            p.one.CurrentRoom = p.shop; p.Tick(1); p.Tick(5);
            Check(p.mapTeleportExecuted == 0 && p.mapTeleportCancelled == 1, "walking after refusal is not a teleport");
            p = Requested(); p.Grant(); p.one.Arrive(p.shop); p.two.Arrive(p.shop);
            p.gm.Dungeon.data.rooms.Remove(p.shop); p.Tick(1);
            Check(p.mapTeleportExecuted == 0 && p.mapTeleportCancelled == 1, "replaced floor room table");
            p = Requested(); p.Grant(); p.ResetMapTeleportPending();
            p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(1);
            Check(p.mapTeleportExecuted == 0 && p.mapTeleportCancelled == 1, "explicit reset drops observation");
            p = Requested(); p.one.CurrentRoom = p.shop; p.one.silent = true; p.one.CanReturnTeleport = true;
            p.Grant(); p.two.Arrive(p.shop); p.Tick(.8f); p.Tick(5);
            Check(p.mapTeleportExecuted == 0 && p.mapTeleportCancelled == 1, "already there is insufficient");
            p = SixAttempts(); p.Grant(); p.Grant(); p.Click(); p.Tick(3.1f);
            Check(p.mapTeleportGranted == 1 && p.mapTeleportExecuted == 0 && p.one.dispatches == 1
                && p.sent.Count == 6, "final-window grant; duplicate and overlapping clicks ignored");
            p.one.Arrive(p.shop); p.Tick(3.7f); Check(p.mapTeleportExecuted == 0, "partial arrival");
            p.two.Arrive(p.shop); p.Tick(3.8f); p.Tick(4); p.Grant();
            Check(p.mapTeleportExecuted == 1 && p.mapTeleportCancelled == 0 && p.mapTeleportPendingTxn == 0
                && p.mapTeleportTimeouts == 0 && p.two.dispatches == 1, "all players arrived exactly once");
        }
        public static int RunF3() {
            checks = 0;
            DormantPadRepair(); Pads(); Eligibility(); Host(); TimingAndArrival();
            return checks;
        }
    }
}
'@
) -join [Environment]::NewLine

Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::RunF3()
Write-Host "PASS #2359 F3: $count checks (C# 5; pads/reveal, host, guards, retries and arrival)"
