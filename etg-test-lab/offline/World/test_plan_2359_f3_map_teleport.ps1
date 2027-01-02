# Offline F3 regression. Compile the production client, host and wire plus the actual
# room-state/teleporter paths with C# 5. No game, sockets, disk assembly or external build.
param([switch]$DockFixture)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
function Read-Unit([string]$unit) {
    $leaf = "EtgMultiplayer$unit.cs"
    $found = @($sourceFiles | Where-Object Name -eq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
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
$teammate = Read-Unit MinimapTeammateTeleport
$carts = Read-Unit MineCart
$dock = Read-Unit MinimapDockDrop
$wire = Read-Unit MapTeleportWire
$clientLoop = Section $rooms 'private void TickNetworkRooms(' 'private void ClearNetworkRooms('
$cs = @(
    'using System.Runtime.InteropServices;'
    (Read-Unit MapTeleport)
    (Read-Unit MapTeleportRequest)
    (Read-Unit MapTeleportArrivalRules)
    (Read-Unit MapTeleportAdmissionRules)
    foreach ($unit in 'NetworkRoomApplyLedgerCore','ChallengeSnapshotClockCore','ClientRoomEntryDoorStateCore') {
        $source = Read-Unit $unit
        $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
    }
    $wire.Substring($wire.IndexOf('namespace EtgMultiplayer'))
    if (!$DockFixture) {
    @'
namespace HarmonyLib {
    public static class AccessTools {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, Flags); }
        public static MethodInfo Method(Type t, string name, Type[] args = null) { return t.GetMethod(name, Flags); }
    }
    public class HarmonyMethod { public HarmonyMethod(MethodInfo m) { if (m == null) throw new Exception("missing prefix"); } }
    public class Harmony { public Harmony(string id) {} public void Patch(MethodInfo m, HarmonyMethod prefix) {} }
}
'@
    }
    @'
namespace UnityEngine {
    public static class Time { public static float unscaledTime; }
    // Like UnityEngine.Object: a destroyed wrapper is not a managed null but compares
    // equal to null. Accessing a destroyed controller's transform below must fail.
    public class Object {
        bool destroyed;
        public void Destroy() { destroyed = true; }
        public static bool operator ==(Object a, Object b) {
            if (ReferenceEquals(a, null)) return ReferenceEquals(b, null) || b.destroyed;
            if (ReferenceEquals(b, null)) return a.destroyed;
            return ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object other) { return this == other as Object; }
        public override int GetHashCode() { return base.GetHashCode(); }
    }
    public class Transform : Object { public Transform parent; public int childCount; public MapPoint position; }
    public class GameObject : Object {
        public Transform transform = new Transform();
        public bool activeSelf;
        public void SetActive(bool active) { activeSelf = active; }
    }
}
// The dock fixture supplies its own screen-space Vector2.
public class MapPoint {
    public static readonly MapPoint zero = new MapPoint();
    public RoomHandler room;
    public RoomHandler GetAbsoluteRoom() { return room; }
}
public struct IntVector2 {
    public int x, y;
    public MapPoint ToCenterVector2() { return new MapPoint { room = GameManager.Instance.Dungeon.data.rooms[x] }; }
    public IntVector2(int a, int b) { x = a; y = b; }
}
public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, SECRET } }
public class Area { public IntVector2 basePosition; public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
public class Hierarchy : Transform {
    TeleporterController controller;
    public TeleporterController child {
        get { return controller; }
        set {
            if (controller != null) controller.transform.parent = null;
            controller = value;
            childCount = value == null ? 0 : 1;
            if (value != null) value.transform.parent = this;
        }
    }
    public int searches;
    public T GetComponentInChildren<T>(bool includeInactive) where T : class {
        searches++;
        return includeInactive ? child as T : null;
    }
}
public class TeleporterController : UnityEngine.Object {
    readonly Transform node = new Transform();
    public Transform transform {
        get {
            if (this == null) throw new Exception("destroyed controller dereference");
            return node;
        }
    }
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
        public bool CompletelyPreventLeaving, combat, visible, PreventMinimapUpdates;
        public List<IntVector2> CellsWithoutExits = new List<IntVector2>();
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
public enum PlayerInputState { AllInput, NoInput, NoMovement }
public partial class PlayerController {
    public float RealtimeEnteredCurrentRoom;
    public RoomHandler CurrentRoom, dispatchedTo;
    public bool IsInMinecart, IsInCombat, CanReturnTeleport, silent;
    public PlayerInputState CurrentInputState;
    public int dispatches;
    public void AttemptTeleportToRoom(RoomHandler target) {
        dispatches++;
        dispatchedTo = target;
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
public partial class GameManager {
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController[] AllPlayers;
    public PlayerController PrimaryPlayer { get { return AllPlayers[0]; } }
    public bool IsLoadingLevel, InTutorial;
}
public class GameUIRoot { public static GameUIRoot Instance; public bool DisplayingConversationBar; }
public partial class MinimapUIController {
    public RoomHandler m_currentTeleportTarget;
    public int nativeEntries;
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public bool AttemptTeleport() {
        nativeEntries++;
        if (m_currentTeleportTarget == null || Minimap.Instance.PreventAllTeleports
            || GameUIRoot.Instance.DisplayingConversationBar) return false;
        foreach (var player in GameManager.Instance.AllPlayers)
            if (player.CurrentRoom != null && player.CurrentRoom.CompletelyPreventLeaving) return false;
        foreach (var player in GameManager.Instance.AllPlayers)
            player.AttemptTeleportToRoom(m_currentTeleportTarget);
        return true;
    }
}
public partial class Minimap {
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
    static class MidRunJoinFlow {
        public static MapPoint SafeHotJoinWarpPosition(MapPoint desired) { return desired; }
        public static bool IsWalkableHotJoinCell(DungeonData data, IntVector2 cell, RoomHandler room) {
            return cell.ToCenterVector2().GetAbsoluteRoom() == room;
        }
    }
    static class WireProtocol {
'@
    ((Read-Unit Protocol) -split "`n" -match '^\s*public const (uint Magic|byte Revision) = ')
    @'
    }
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
    (Member (Read-Unit MinimapCoopRules) 'public static bool CanTargetTeammateForMinimapTeleport(')
    '} public partial class EtgMultiplayerPlugin {'
    foreach ($method in 'private bool TryResolveEligibleTeammateTarget(', 'private static Vector2 ResolveTeammateTeleportSpot(',
            'private bool TryHandleHoveredTeammateMapTeleport(', 'private void TryInitiateTeammateMapTeleport(',
            'private bool TryExecutePendingTeammateMapTeleport(') {
        (Member $teammate $method) -creplace '\bVector2\b','MapPoint'
    }
    (Member (Read-Unit GhostExploration) 'private static bool IsPermanentSecretRoom(')
    (Section $rooms 'private readonly List<Dictionary<int, int>> roomPageOffsets' 'private sealed class ClientRoomClearWitness')
    (Member (Read-Unit NpcGunslingChallenge) 'private sealed class NpcGunslingTargetRoomCore')
    (Member $rooms 'internal sealed class NetworkRoom')
    (Member $rooms 'private static int NetworkRoomKey(')
    (Member $rooms 'private void HandleRoomState(')
    (Member $rooms 'private void ClearNetworkRooms(')
    (Member $rooms 'private void ReconcileRoomMapTeleport(')
    (Member $rooms 'internal bool IsNetworkRoomSealedOrOccupied(')
    (Member $rooms 'private bool MapTeleportRoomOpen(')
    (Member $rooms 'internal bool IsNetworkRoomAuthoritativelyCleared(')
    (Member $carts 'private int LocalCartSlot')
    (Member $carts 'private int LocalCartKey(')
    (Member $carts 'private void RemoveCartRider(')
    if ($DockFixture) {
        (Section $dock 'private bool minimapDockDropHooksInstalled;' 'private static bool ConsumeMinimapDockTeleportSuppression(')
    } else {
        'static bool minimapDockSuppressTeleport; void InstallMinimapDockDropHooks(Harmony harmony) {}'
    }
    (Member $dock 'private static bool ConsumeMinimapDockTeleportSuppression(')
    'void ClientRoomPass() { GameManager gm = GameManager.Instance;'
    (Section $clientLoop 'foreach (RoomHandler room in gm.Dungeon.data.rooms)' '// Room sealing is a local-player interaction.')
    '} }'
    @'
        static EtgMultiplayerPlugin Instance;
        const byte ProtocolRevision = WireProtocol.Revision;
        const int RoomRecordSize = 9;
        enum LinkState { Connected, Offline }
        LinkState link = LinkState.Connected;
        class Peer { public int handle = 1, assignedSlot, floor; public RoomHandler remoteOccupiedRoom; }
        int myFloor = 7, manualPeer = 1;
        byte mySlot = 1;
        bool sessionStarted = true, HasManualPeer = true;
        bool IsClient { get { return HasManualPeer; } }
        bool ClientRecoveryBlocked, gunSoulWorldRecovering, localDowned, clientBossIntro;
        object gunSoulReset;
        readonly Dictionary<int,List<int>> cartRiders = new Dictionary<int,List<int>>();
        readonly Dictionary<int,int> cartDrivers = new Dictionary<int,int>();
        void InstallMinimapCoopHooks(Harmony h) {}
        readonly HashSet<RoomHandler> drillCombatRooms = new HashSet<RoomHandler>();
        readonly Dictionary<int,GameObject> ghosts = new Dictionary<int,GameObject>();
        readonly Dictionary<int,GameObject> minimapMarkers = new Dictionary<int,GameObject>();
        class CoopLife { public int phase = 0; }
        readonly Dictionary<int,CoopLife> coopLives = new Dictionary<int,CoopLife>();
        bool LifeIsDown(int phase) { return phase != 0; }
        class tk2dBaseSprite {
            public bool enabled = true;
            public tk2dBaseSprite renderer { get { return this; } }
        }
        tk2dBaseSprite MarkerSprite(GameObject marker) { return new tk2dBaseSprite(); }
        int hostFloorCounter = 7, hoveredTeammateTeleportSlot = -1, mapTeleportPendingTeammateSlot = -1;
        uint mapTeleportPendingTeammateTxn;
        bool CanLocalPlayerInitiateTeammateTeleportNow(out PlayerController[] players) {
            players = gm.AllPlayers;
            return true;
        }
        readonly List<RoomHandler> teammateDispatches = new List<RoomHandler>();
        void ExecuteTeammateMapTeleport(PlayerController[] players, RoomHandler target, MapPoint spot, int slot) {
            Check(target == spot.room, "dispatch uses the resolved room");
            teammateDispatches.Add(target);
        }
        void LogBoth(string s) {
            if (!s.StartsWith("Map teleport hooks applied") && !s.StartsWith("Minimap dock drop hooks installed")) throw new Exception(s);
        }
        readonly List<byte[]> sent = new List<byte[]>();
        void SendWorldPacket(byte[] data, int peer) { sent.Add(data); }
        readonly Dictionary<int,NetworkRoom> roomStateIncoming = new Dictionary<int,NetworkRoom>();
        readonly Dictionary<int,NetworkRoom> networkRooms = new Dictionary<int,NetworkRoom>();
        readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        readonly NetworkRoomApplyLedgerCore networkRoomLedger = new NetworkRoomApplyLedgerCore();
        uint nextSequence;
        class Witness { public bool seenEnemyCount; }
        Witness GetClientRoomClearWitness(int key) { return new Witness(); }
        bool IsLivingLocalRoomOccupant(PlayerController player) { return player != null; }

        // Execute ClearNetworkRooms in full. Only unrelated subsystem state is stubbed.
        class NpcGunslingTask { public object king = null; }
        readonly List<NpcGunslingTask> npcGunslingTasks = new List<NpcGunslingTask>();
        readonly Dictionary<int,Peer> remotePlayers = new Dictionary<int,Peer>();
        enum GunslingChallengeType { DAISUKE_CHALLENGES }
        class CheckGunslingChallengeComplete { public GunslingChallengeType ChallengeType = GunslingChallengeType.DAISUKE_CHALLENGES; public RoomHandler ChallengeRoom = null; }
        readonly NpcGunslingTargetRoomCore npcGunslingTargetRoom = new NpcGunslingTargetRoomCore();
        readonly ClientRoomEntryDoorStateCore clientRoomEntryDoors = new ClientRoomEntryDoorStateCore();
        readonly ChallengeSnapshotClockCore challengeClock = new ChallengeSnapshotClockCore();
        public float roomStateTimer, roomObservationTimer;
        readonly List<int> roomStateSendBuffers = new List<int>(), remoteEntryDoorRevisions = new List<int>(),
            publishedRoomSignatures = new List<int>(), hostRoomClears = new List<int>(), observedPlayerRooms = new List<int>(),
            activatedPlayerRooms = new List<int>(), occupiedNetworkRooms = new List<int>(),
            awakeNetworkRooms = new List<int>(), admittedCombatRooms = new List<int>(),
            deferredRoomEngagement = new List<int>(), finishedRoomEngagement = new List<int>(),
            hostTriggeredBossIntros = new List<int>(), clientRoomClearEnemyRooms = new List<int>(),
            clientRoomClearWitnesses = new List<int>(), nativeCombatDeathOwners = new List<int>();
        void ClearSilentBossIntros() {}
        void ClearNpcOxSources() {}
        void AbandonNpcGunslingGround(NpcGunslingTask task, string reason) {}
        void NpcGunslingFsmDestroyed(object king) {}
        void ClearNetworkChallengeRooms() {}
        void ClearRoomChallengePlaceables() {}
        void ClearForgeHammers() {}
        void ClearGripMasterBanish() {}
        void ClearBelloReactions() {}
        void ClearDoctorPresentation() {}
        void ClearGhostExploration() {}
        void ResetNpcWinchesterGames() {}
        void ClearDrillRooms() {}
        void ClearRoomLightingObservation() {}
        void ClearBossWalls() {}
        void ClearClientRoomMusic() {}
        void ClearRemoteNormalDoorState() {}
        void ResetRemotePoseSpatialState(Peer peer) {}

        class TestClock {
            public int reads;
            public long ElapsedTicks { get { return ++reads; } }
        }
        bool profileEnabled = true;
        readonly TestClock profileClock = new TestClock();

        readonly RoomHandler shop = new RoomHandler(), source = new RoomHandler();
        readonly Minimap map = new Minimap();
        readonly MinimapUIController controller = new MinimapUIController();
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
            if (mapTeleportTargetField == null) p.InstallMapTeleportHooks(new Harmony("fixture.map"));
            p.shop.area.basePosition = new IntVector2 { x = 91, y = 43 };
            p.controller.m_currentTeleportTarget = p.shop;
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
        bool Click() { return MapTeleportAttemptPrefix(controller); }
        static void SuppressionBeforeTeleportGuards() {
            var plugin=New();
            plugin.Receive(16);
            plugin.map.PreventAllTeleports=true;
            minimapDockSuppressTeleport=true;
            Check(!plugin.Click() && plugin.sent.Count==0,"blocked release must not teleport");
            plugin.map.PreventAllTeleports=false;
            Check(!plugin.Click() && plugin.sent.Count==1 && plugin.SentRequest(0,1),"blocked release consumed suppression before next click");
        }
        bool SentRequest(int index, uint expectedTxn) {
            byte slot;
            uint txn;
            float roomX, roomY;
            IntVector2 origin = controller.m_currentTeleportTarget.area.basePosition;
            return MapTeleportWire.ReadRequest(sent[index], ProtocolRevision, out slot, out txn, out roomX, out roomY)
                && slot == mySlot && txn == expectedTxn && roomX == origin.x && roomY == origin.y;
        }
        RoomHandler SelectAnotherTarget() {
            var target = new RoomHandler { RevealedOnMap = true, forceTeleportersActive = true };
            target.area.basePosition = new IntVector2(12, 24);
            target.hierarchyParent.child = new TeleporterController(target, true);
            map.RoomToTeleportMap.Add(target, new GameObject { activeSelf = true });
            gm.Dungeon.data.rooms.Add(target);
            controller.m_currentTeleportTarget = target;
            return target;
        }
        static EtgMultiplayerPlugin Requested() {
            EtgMultiplayerPlugin p = New();
            p.Receive(16);
            Check(!p.Click() && p.sent.Count == 1 && p.SentRequest(0, 1), "client request");
            return p;
        }
        void Grant(uint txn = 1) {
            HandleMapTeleportVerdict(MapTeleportWire.VerdictForTest(txn, MapTeleportWire.VerdictGrant, MapTeleportWire.ReasonNone));
        }
        void Tick(float t) { Time.unscaledTime = t; TickMapTeleport(0f); }
        void CheckRetired(uint txn) {
            int sends = sent.Count, first = one.dispatches, second = two.dispatches;
            long stale = mapTeleportTail.mapTeleportStaleVerdicts, timeouts = mapTeleportTail.mapTeleportTimeouts;
            Tick(Time.unscaledTime + .5f);
            Grant(txn);
            Check(sent.Count == sends && mapTeleportTail.mapTeleportTimeouts == timeouts && mapTeleportTail.mapTeleportStaleVerdicts == stale + 1
                && one.dispatches == first && two.dispatches == second, "retired request cannot retry or dispatch");
        }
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
            Check(p.pad.activations == 1 && p.map.refreshes == 1 && p.shop.hierarchyParent.searches == 1
                && p.shop.fallbackSearches == 0, "one initial lookup, no duplicate activation or refresh");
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
            Check(!p.shop.TeleportersActive && p.shop.fallbackSearches == 1, "no same-frame miss retry");
            Time.unscaledTime = .5f; p.ClientRoomPass();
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
                Check(!p.Click() && p.sent.Count == 1 && p.SentRequest(0, 1), "request after " + which);
                p.Grant();
                Check(p.mapTeleportTail.mapTeleportGranted == 1 && p.one.dispatches == 1 && p.two.dispatches == 1,
                    "grant dispatch after " + which);
                p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(.1f);
                Check(p.mapTeleportTail.mapTeleportExecuted == 1, "arrival after " + which);
            }

            // Even an already-active replacement must acquire its own cache entry exactly once.
            EtgMultiplayerPlugin q = New(); q.Receive(16);
            q.pad = q.shop.hierarchyParent.child = new TeleporterController(q.shop, true);
            q.ClientRoomPass(); q.ClientRoomPass();
            Check(q.pad.activations == 0 && q.map.refreshes == 2, "active replacement refreshes once");
        }
        static void FallbackReplacement() {
            foreach (bool nested in new bool[] { false, true }) {
                EtgMultiplayerPlugin p = New();
                TeleporterController a = p.shop.fallback = p.pad;
                p.shop.hierarchyParent.child = null;
                // A nested attachment under an existing container leaves childCount unchanged.
                Transform container = new Transform { parent = p.shop.hierarchyParent };
                if (nested) p.shop.hierarchyParent.childCount = 1;
                p.Receive(16);
                Check(a.activations == 1 && p.map.refreshes == 1, "fallback A ready");
                TeleporterController b = p.shop.hierarchyParent.child = new TeleporterController(p.shop, false);
                if (nested) {
                    b.transform.parent = container;
                    p.Click();
                    Check(p.sent.Count == 0 && b.activations == 0, "click discovers nested B but cannot activate it");
                }
                p.two.IsInCombat = true;
                p.ClientRoomPass();
                Check(b.activations == 0 && p.map.refreshes == 1, "replacement respects combat");
                p.two.IsInCombat = false;
                p.ClientRoomPass();
                Check(b.activations == 1 && p.map.refreshes == 2 && a.transform.parent == null
                    && p.shop.fallback == a && p.map.RoomToTeleportMap[p.shop] == p.icon,
                    "repair B while fallback A stays attached");
                for (int i = 0; i < 600; i++) {
                    Time.unscaledTime = i / 60f;
                    TeleporterTeammateActivatePostfix(a);
                    p.ClientRoomPass();
                }
                Check(p.shop.hierarchyParent.searches == 2 && p.shop.fallbackSearches == 1
                    && p.map.refreshes == 2 && a.activations == 1, "old fallback updates cannot displace B");
                p.Click(); p.Grant();
                Check(p.sent.Count == 1 && p.one.dispatches == 1 && p.two.dispatches == 1, "dispatch via repaired B");
            }
        }
        static void DeferredRefreshAndMisses() {
            foreach (bool conversation in new bool[] { false, true }) {
                EtgMultiplayerPlugin p = New();
                p.shop.hierarchyParent.child = null;
                p.shop.fallback = p.pad;
                p.map.TemporarilyPreventMinimap = !conversation;
                GameUIRoot.Instance.DisplayingConversationBar = conversation;
                p.Receive(16);
                for (int i = 0; i < 600; i++) { Time.unscaledTime = i / 60f; p.ClientRoomPass(); }
                Check(p.pad.activations == 1 && p.map.refreshes == 0 && p.shop.hierarchyParent.searches == 1
                    && p.shop.fallbackSearches == 1, "deferred fallback discovered only once");
                p.map.TemporarilyPreventMinimap = GameUIRoot.Instance.DisplayingConversationBar = false;
                p.ClientRoomPass(); p.ClientRoomPass();
                Check(p.map.refreshes == 1 && p.icon.activeSelf && p.shop.hierarchyParent.searches == 1,
                    "unblocked refresh without rediscovery");

                p.map.TemporarilyPreventMinimap = !conversation;
                GameUIRoot.Instance.DisplayingConversationBar = conversation;
                TeleporterController b = p.shop.hierarchyParent.child = new TeleporterController(p.shop, false);
                for (int i = 0; i < 600; i++) { Time.unscaledTime = 10f + i / 60f; p.ClientRoomPass(); }
                Check(b.activations == 1 && p.map.refreshes == 1 && p.shop.hierarchyParent.searches == 2,
                    "replacement discovered once behind visible icon");
                p.map.TemporarilyPreventMinimap = GameUIRoot.Instance.DisplayingConversationBar = false;
                p.ClientRoomPass(); p.ClientRoomPass();
                Check(p.map.refreshes == 2 && p.shop.hierarchyParent.searches == 2 && b.activations == 1,
                    "pending refresh not mistaken for completion");
            }

            EtgMultiplayerPlugin q = New();
            q.shop.hierarchyParent.child = null;
            q.Receive(16);
            for (int i = 0; i < 600; i++) { Time.unscaledTime = i / 60f; q.ClientRoomPass(); }
            Console.WriteLine("#2360 missing pad over 10s: hierarchy={0} scene={1}",
                q.shop.hierarchyParent.searches, q.shop.fallbackSearches);
            Check(q.shop.hierarchyParent.searches == q.shop.fallbackSearches && q.shop.fallbackSearches > 1
                && q.shop.fallbackSearches <= 21 && q.map.refreshes == 0, "bounded missing pad retries");
            q.shop.fallback = q.pad;
            Time.unscaledTime = 10.5f; q.ClientRoomPass();
            Check(q.pad.activations == 1 && q.map.refreshes == 1, "late scene pad after cooldown");
            q = New(); q.shop.hierarchyParent.child = null; q.Receive(16);
            q.shop.hierarchyParent.child = q.pad; q.ClientRoomPass();
            Check(q.pad.activations == 1 && q.shop.fallbackSearches == 1, "new hierarchy bypasses miss cooldown");
        }
        static void ResetAndDestroyedObjects() {
            EtgMultiplayerPlugin p = New(); p.Receive(16);
            TeleporterController old = p.pad;
            old.Destroy();
            Check(old == null && !ReferenceEquals(old, null), "Unity destroyed wrapper");
            p.pad = p.shop.hierarchyParent.child = new TeleporterController(p.shop, false);
            p.ClientRoomPass();
            Check(p.pad.activations == 1 && p.map.refreshes == 2, "destroyed pad replaced at same child count");
            p.icon.Destroy(); p.ClientRoomPass(); p.Click();
            Check(p.sent.Count == 0 && p.map.refreshes == 2, "destroyed icon rejected");
            p.icon = p.map.RoomToTeleportMap[p.shop] = new GameObject();
            p.ClientRoomPass();
            Check(p.icon.activeSelf && p.map.refreshes == 3 && p.shop.hierarchyParent.searches == 2,
                "icon replacement reuses the live pad");

            p.ClearNetworkRooms();
            Check(p.mapPadBindings.Count == 0 && p.networkRooms.Count == 0, "reconnect drops completed bindings");
            p.Receive(16);
            Check(p.map.refreshes == 4 && p.pad.activations == 1 && p.shop.hierarchyParent.searches == 3,
                "reconnect reacquires same room without animation");

            p = New(); p.shop.hierarchyParent.child = null; p.Receive(16);
            p.ClearNetworkRooms(); p.shop.fallback = p.pad; p.Receive(16);
            Check(p.pad.activations == 1 && p.shop.fallbackSearches == 2, "reset flushes miss timer");
            p.map.TemporarilyPreventMinimap = true;
            p.pad.SetActivated(false); p.ClientRoomPass();
            p.ClearNetworkRooms();
            Check(p.mapPadBindings.Count == 0, "reset drops deferred refresh");
        }
        static void DisabledProfiler() {
            EtgMultiplayerPlugin p = New();
            p.profileEnabled = false;
            p.shop.hierarchyParent.child = null;
            p.shop.fallback = p.pad;
            p.Receive(16); p.Click(); p.Grant();
            Check(p.one.dispatches == 1 && p.shop.fallbackSearches > 0, "disabled profiler still resolves");
            Check(p.profileClock.reads == 0 && p.mapPadLookupTicks == 0
                && p.mapPadLookups == 0 && p.mapPadSceneScans == 0, "disabled profiler is silent");
        }
        static void RepeatedRoomPasses() {
            EtgMultiplayerPlugin plugin = New(false);
            List<RoomHandler> rooms = plugin.gm.Dungeon.data.rooms;
            for (int index = 0; index < 24; index++) {
                RoomHandler room = new RoomHandler();
                room.area.basePosition = new IntVector2(index + 1, 6);
                rooms.Add(room);
                plugin.networkRooms[NetworkRoomKey(room.area.basePosition)] = new NetworkRoom { flags = 16 };
                plugin.map.RoomToTeleportMap[room] = new GameObject();
                TeleporterController controller = new TeleporterController(room, false);
                if (index % 2 == 0) room.hierarchyParent.child = controller;
                else room.fallback = controller;
            }
            plugin.one.IsInCombat = true;
            plugin.ClientRoomPass();
            Check(plugin.map.refreshes == 0, "combat defers all pads");
            plugin.one.IsInCombat = false;
            for (int frame = 0; frame < 600; frame++) {
                Time.unscaledTime = frame / 60f;
                plugin.ClientRoomPass();
            }
            int searches = 0, scans = 0;
            foreach (RoomHandler room in rooms) {
                searches += room.hierarchyParent.searches;
                scans += room.fallbackSearches;
            }
            Console.WriteLine("#2360 24 pads x 600 passes: hierarchy={0} scene={1} refreshes={2}", searches, scans, plugin.map.refreshes);
            Check(searches == 24 && scans == 12 && plugin.map.refreshes == 24, "steady rooms do not rediscover pads");
            Check(plugin.mapPadLookups == searches && plugin.mapPadSceneScans == scans, "reported lookup totals");
            Check(plugin.profileClock.reads == 2 * searches && plugin.mapPadLookupTicks == searches,
                "enabled profiling clocks discoveries only");
            plugin.ClearNetworkRooms();
            Check(plugin.mapPadBindings.Count == 0 && plugin.networkRooms.Count == 0, "real floor reset");
            plugin.myFloor++;
            plugin.gm.Dungeon = new Dungeon();
            plugin.map.RoomToTeleportMap.Clear();
            // New instances at the same coordinates must not inherit the old floor's results.
            for (int index = 0; index < 24; index++) {
                RoomHandler room = new RoomHandler();
                room.area.basePosition = new IntVector2(index + 1, 6);
                plugin.gm.Dungeon.data.rooms.Add(room);
                plugin.networkRooms[NetworkRoomKey(room.area.basePosition)] = new NetworkRoom { flags = 16 };
                plugin.map.RoomToTeleportMap[room] = new GameObject();
                room.hierarchyParent.child = new TeleporterController(room, false);
            }
            plugin.ClientRoomPass(); plugin.ClientRoomPass();
            Check(plugin.map.refreshes == 48 && plugin.mapPadLookups == 48 && plugin.mapPadBindings.Count == 24,
                "new floor reacquires only new bindings");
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
                q => q.two.IsInMinecart = true, q => q.cartRiders.Add(1, new List<int> { 0, q.mySlot }), q => q.two.IsInCombat = true,
                q => q.source.CompletelyPreventLeaving = true, q => q.map.PreventAllTeleports = true,
                q => GameUIRoot.Instance.DisplayingConversationBar = true, q => q.link = LinkState.Offline,
                q => q.ClientRecoveryBlocked = true, q => q.gunSoulReset = new object(), q => q.gunSoulWorldRecovering = true,
                q => q.localDowned = true, q => q.clientBossIntro = true, q => q.gm.IsLoadingLevel = true
            };
            for (int i = 0; i < block.Length; i++) {
                p = Requested(); block[i](p); p.Grant();
                Check(p.mapTeleportTail.mapTeleportGranted == 1 && p.mapTeleportTail.mapTeleportBlocked == 1 && p.mapTeleportTail.mapTeleportExecuted == 0
                    && p.one.dispatches == 0 && p.two.dispatches == 0,
                    "pre-dispatch guard " + i);
                p.CheckRetired(1);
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
            Check(p.one.dispatches == 1 && p.mapTeleportTail.mapTeleportExecuted == 0, "same-room tutorial: no instant success");
            p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(1.7f);
            Check(p.mapTeleportTail.mapTeleportExecuted == 1, "same-room native completion");
        }
        static void CartAdmission() {
            foreach (bool client in new[] { false, true }) {
                foreach (string role in new[] { "passenger", "driver", "walking" }) {
                    var plugin = New();
                    plugin.HasManualPeer = client;
                    plugin.shop.RevealedOnMap = plugin.shop.forceTeleportersActive = true;
                    plugin.pad.SetActivated(true);
                    plugin.icon.SetActive(true);
                    int local = client ? 1 : 0, other = 1 - local;
                    var riders = plugin.cartRiders[42] = new List<int> { other };
                    if (role == "driver") riders.Insert(0, local);
                    if (role == "passenger") riders.Add(local);
                    plugin.cartDrivers[42] = riders[0];
                    plugin.one.IsInMinecart = role == "driver";
                    plugin.one.CurrentInputState = role == "walking" ? PlayerInputState.AllInput : PlayerInputState.NoMovement;
                    string label = (client ? "client " : "host ") + role;
                    if (role != "walking") {
                        Check(plugin.LocalCartKey() == 42, label + " owns cart");
                        bool native = plugin.Click();
                        Check(!native && plugin.sent.Count == 0 && plugin.one.dispatches == 0,
                            label + " must not teleport: native=" + native + " packets=" + plugin.sent.Count);
                        Check(plugin.one.CurrentInputState == PlayerInputState.NoMovement && plugin.one.CurrentRoom == plugin.source
                            && riders.Count == 2 && plugin.cartDrivers[42] == riders[0], label + " unchanged while riding");
                        plugin.RemoveCartRider(42, local);
                        plugin.one.IsInMinecart = false;
                        plugin.one.CurrentInputState = PlayerInputState.AllInput;
                    }
                    Check(plugin.LocalCartKey() == 0 && riders.Count == 1 && plugin.cartDrivers[42] == other, label + " other still aboard");
                    Check(plugin.Click() == !client && plugin.sent.Count == (client ? 1 : 0), label + " on foot");
                    if (client) {
                        Check(plugin.SentRequest(0, 1), label + " 0xA2");
                        plugin.Grant();
                        Check(plugin.one.dispatches == 1 && plugin.two.dispatches == 1, label + " dispatch after grant");
                    }
                }
            }
            var host = New();
            host.HasManualPeer = false;
            host.cartRiders[42] = new List<int> { 1, 0 };
            Check(host.HostAllows(91, 43), "host riding does not veto another traveller");
            host.sessionStarted = false;
            Check(host.Click(), "offline ignores old passenger table");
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
            for (int attempt = 1; attempt <= 5; attempt++) {
                p.Tick(attempt * .5f - .001f);
                Check(p.sent.Count == attempt, "no early retry " + attempt);
                p.Tick(attempt * .5f);
                Check(p.sent.Count == attempt + 1 && p.SentRequest(attempt, 1), "same request on retry " + attempt);
            }
            Check(p.sent.Count == 6 && p.mapTeleportTail.mapTeleportRequestRetries == 5, "six at 2.5");
            foreach (float t in new float[] { 2.516f, 2.99f, 2.999f }) {
                p.Tick(t);
                Check(p.sent.Count == 6 && p.mapTeleportTail.mapTeleportTimeouts == 0, "pending at " + t);
            }
            return p;
        }
        static void HeldConfirm() {
            var client = New();
            client.Receive(16);
            var host = new EtgMultiplayerPlugin { HasManualPeer = false };
            var replies = new byte[32][];
            int dispatchedAt = -1;
            for (int frame = 0; frame < 30; frame++) {
                int before = client.sent.Count;
                client.Tick(frame / 60f);
                Check(!client.Click(), "held client intercept");
                if (client.sent.Count != before) {
                    Check(client.sent.Count == before + 1 && client.sent[before][4] == 0xA2, "single request per input frame");
                    host.HandleMapTeleportRequest(client.sent[before], new Peer());
                    Check(host.sent.Count == before + 1, "host responded to submitted packet");
                    replies[frame + 2] = host.sent[before];
                }
                if (replies[frame] != null) client.HandleMapTeleportVerdict(replies[frame]);
                if (client.one.dispatches != 0 && dispatchedAt == -1) dispatchedAt = frame;
            }
            long stale = client.mapTeleportTail.mapTeleportStaleVerdicts;
            for (int frame = 30; frame < replies.Length; frame++) {
                client.Tick(frame / 60f);
                if (replies[frame] != null) client.HandleMapTeleportVerdict(replies[frame]);
            }
            Check(client.sent.Count == 1 && client.SentRequest(0, 1) && stale == 0 && dispatchedAt == 2
                && client.one.dispatches == 1 && client.two.dispatches == 1 && client.mapTeleportTail.mapTeleportExecuted == 0,
                "held 30 frames: packets=" + client.sent.Count + " stale=" + stale + " first dispatch=" + dispatchedAt);
            client.SelectAnotherTarget(); client.Click();
            client.Tick(1f);
            Check(client.sent.Count == 1 && client.one.dispatchedTo == client.shop, "arrival owns target across inputs");
            client.one.Arrive(client.shop); client.two.Arrive(client.shop); client.Tick(1.1f);
            Check(client.mapTeleportTail.mapTeleportExecuted == 1, "held approval completes once");

            client = New(); client.Receive(16);
            for (int frame = 0; frame < 30; frame++) {
                client.Tick(frame / 10f);
                client.Click();
                Check(client.sent.Count == 1 + frame / 5 && client.SentRequest(frame / 5, 1), "held retry at frame " + frame);
            }
            Check(client.mapTeleportTail.mapTeleportRequestRetries == 5, "held input uses six sends total");
            client.Tick(3f);
            Check(client.sent.Count == 6 && client.mapTeleportTail.mapTeleportTimeouts == 1, "held request expires after release");

            client = Requested();
            client.Tick(.01f); client.Click();
            host.HandleMapTeleportRequest(client.sent[client.sent.Count - 1], new Peer());
            client.Tick(.04f);
            client.HandleMapTeleportVerdict(host.sent[host.sent.Count - 1]);
            Check(client.sent.Count == 1 && client.one.dispatches == 1 && client.one.dispatchedTo == client.shop,
                "last delayed reply still valid after release");
            client = Requested(); client.myFloor++; client.Click();
            Check(client.sent.Count == 2 && client.SentRequest(1, 2), "new floor before tick starts fresh even for same target");
            client.Grant(1); client.Grant(2);
            Check(client.mapTeleportTail.mapTeleportStaleVerdicts == 1 && client.one.dispatches == 1, "only current floor dispatches");
        }
        static void RetryAndReplacement() {
            EtgMultiplayerPlugin p = Requested();
            p.Tick(1.25f); p.Tick(1.25f); p.Tick(1.749f);
            Check(p.sent.Count == 2 && p.SentRequest(1, 1), "late frame retries once without catch-up");
            p.Tick(1.75f);
            Check(p.sent.Count == 3 && p.SentRequest(2, 1), "retry interval starts at actual send");
            p.HandleMapTeleportVerdict(MapTeleportWire.BuildVerdict(1, MapTeleportWire.VerdictReject,
                MapTeleportWire.ReasonUnknownRoom));
            Check(p.mapTeleportTail.mapTeleportRejected == 1 && p.one.dispatches == 0, "host rejection");
            p.CheckRetired(1);
            Check(!p.Click() && p.sent.Count == 4 && p.SentRequest(3, 2), "new transaction after rejection");
            p.Grant(1); p.Grant(2);
            Check(p.mapTeleportTail.mapTeleportGranted == 1 && p.mapTeleportTail.mapTeleportStaleVerdicts == 2 && p.one.dispatches == 1,
                "only the new grant dispatches");
        }
        static void TimingAndArrival() {
            EtgMultiplayerPlugin p = SixAttempts(); p.Tick(3);
            Check(p.mapTeleportTail.mapTeleportTimeouts == 1 && p.sent.Count == 6, "timeout on deadline tick");
            p.Tick(4); p.Grant();
            Check(p.mapTeleportTail.mapTeleportTimeouts == 1 && p.sent.Count == 6
                && p.mapTeleportTail.mapTeleportStaleVerdicts == 1 && p.one.dispatches == 0, "timeout exactly once, no seventh request");
            p = SixAttempts(); Time.unscaledTime = 3; p.Grant();
            Check(p.mapTeleportTail.mapTeleportTimeouts == 1 && p.one.dispatches == 0, "deadline verdict before tick");
            p = Requested();
            for (int retry = 0; retry < 5; retry++) p.Tick(1.25f + retry * .5f);
            p.Tick(3.749f);
            Check(p.sent.Count == 6 && p.mapTeleportTail.mapTeleportTimeouts == 0, "late final send gets a full interval");
            p.Tick(3.75f);
            Check(p.sent.Count == 6 && p.mapTeleportTail.mapTeleportTimeouts == 1, "late deadline tick expires immediately");
            p.CheckRetired(1);
            p = Requested(); p.myFloor++; p.Grant();
            Check(p.mapTeleportTail.mapTeleportStaleVerdicts == 1 && p.one.dispatches == 0, "wrong-floor verdict");
            p = Requested(); p.myFloor++; p.Tick(.01f);
            p.myFloor--; p.CheckRetired(1);
            p = Requested(); var replacement = p.SelectAnotherTarget(); p.Click(); p.Grant();
            Check(p.sent.Count == 2 && p.SentRequest(1, 2) && p.mapTeleportTail.mapTeleportStaleVerdicts == 1
                && p.one.dispatches == 0, "superseded verdict");
            p.Grant(2);
            Check(p.one.dispatchedTo == replacement && p.two.dispatchedTo == replacement, "only replacement dispatches");
            p.myFloor++; p.one.Arrive(replacement); p.two.Arrive(replacement); p.Tick(.7f);
            Check(p.mapTeleportTail.mapTeleportCancelled == 1 && p.mapTeleportTail.mapTeleportExecuted == 0, "floor change during arrival");
            p = Requested(); p.one.silent = true; p.Grant(); p.two.Arrive(p.shop); p.Tick(1); p.Tick(5);
            Check(p.mapTeleportTail.mapTeleportExecuted == 0 && p.mapTeleportTail.mapTeleportCancelled == 1,
                "silent refusal is not an arrival");
            p.CheckRetired(1);
            p = Requested(); p.one.silent = true; p.Grant(); p.two.Arrive(p.shop);
            p.one.CurrentRoom = p.shop; p.Tick(1); p.Tick(5);
            Check(p.mapTeleportTail.mapTeleportExecuted == 0 && p.mapTeleportTail.mapTeleportCancelled == 1, "walking after refusal is not a teleport");
            p = Requested(); p.Grant(); p.one.Arrive(p.shop); p.two.Arrive(p.shop);
            p.gm.Dungeon.data.rooms.Remove(p.shop); p.Tick(1);
            Check(p.mapTeleportTail.mapTeleportExecuted == 0 && p.mapTeleportTail.mapTeleportCancelled == 1, "replaced floor room table");
            p = Requested(); p.Grant(); p.ResetMapTeleportPending();
            p.one.Arrive(p.shop); p.two.Arrive(p.shop); p.Tick(1);
            Check(p.mapTeleportTail.mapTeleportExecuted == 0 && p.mapTeleportTail.mapTeleportCancelled == 1, "explicit reset drops observation");
            p = Requested(); p.one.CurrentRoom = p.shop; p.one.silent = true; p.one.CanReturnTeleport = true;
            p.Grant(); p.two.Arrive(p.shop); p.Tick(.8f); p.Tick(5);
            Check(p.mapTeleportTail.mapTeleportExecuted == 0 && p.mapTeleportTail.mapTeleportCancelled == 1, "already there is insufficient");
            p = SixAttempts(); p.Grant(); p.Grant(); p.Click(); p.Tick(3.1f);
            Check(p.mapTeleportTail.mapTeleportGranted == 1 && p.mapTeleportTail.mapTeleportExecuted == 0 && p.one.dispatches == 1
                && p.sent.Count == 6, "final-window grant; duplicate and overlapping clicks ignored");
            p.one.Arrive(p.shop); p.Tick(3.7f); Check(p.mapTeleportTail.mapTeleportExecuted == 0, "partial arrival");
            p.two.Arrive(p.shop); p.Tick(3.8f); p.Tick(4); p.Grant();
            Check(p.mapTeleportTail.mapTeleportExecuted == 1 && p.mapTeleportTail.mapTeleportCancelled == 0 && p.mapTeleportTail.mapTeleportStaleVerdicts == 2
                && p.mapTeleportTail.mapTeleportTimeouts == 0 && p.two.dispatches == 1, "all players arrived exactly once");
            p.CheckRetired(1);
        }
        void PointAt(RoomHandler occupied, RoomHandler ghostRoom) {
            int slot = IsClient ? 0 : 1;
            remotePlayers[slot] = new Peer { assignedSlot = slot, floor = myFloor, remoteOccupiedRoom = occupied };
            minimapMarkers[slot] = new GameObject();
            ghosts[slot] = new GameObject();
            ghosts[slot].transform.position = new MapPoint { room = ghostRoom };
            hoveredTeammateTeleportSlot = slot;
        }
        bool CanHover() {
            RoomHandler target;
            MapPoint spot;
            GameObject marker;
            return TryResolveEligibleTeammateTarget(hoveredTeammateTeleportSlot, out target, out spot, out marker);
        }
        static void DrillDestinations() {
            foreach (bool client in new[] { false, true }) {
                var p = New();
                p.HasManualPeer = client;
                p.shop.CellsWithoutExits.Add(new IntVector2(0, 0));
                var temporary = new RoomHandler { name = "", CompletelyPreventLeaving = true, combat = true };
                temporary.area.basePosition = new IntVector2(290, 16);
                p.gm.Dungeon.data.rooms.Add(temporary);
                p.drillCombatRooms.Add(temporary);
                p.PointAt(temporary, temporary);
                Check(!p.CanHover(), "no drill marker during combat");
                temporary.combat = false;
                Check(p.MapTeleportRoomOpen(temporary) && !p.CanHover() && !p.Click(),
                    "clear before return cannot turn drill into a destination");
                p.PointAt(null, temporary);
                Check(!p.CanHover(), "position fallback rejects drill");
                p.PointAt(temporary, p.shop);
                Check(!p.CanHover(), "occupancy already entered drill");
                p.PointAt(p.shop, temporary);
                Check(!p.CanHover() && !p.Click(), "ghost entered before occupancy");
                Check(p.sent.Count == 0 && p.teammateDispatches.Count == 0, "stale selection cannot dispatch or send");
                p.hoveredTeammateTeleportSlot = -1;
                p.controller.m_currentTeleportTarget = temporary;
                Check(!p.Click() && p.sent.Count == 0, "native map selection cannot bypass the target rule");
                if (!client) {
                    Check(!p.HostAllows(290,16), "host rejects delayed request after clear");
                    temporary.CompletelyPreventLeaving = false;
                    Check(!p.HostAllows(290,16) && p.HostAllows(91,43), "unlock does not authorize the retired room");
                }
                foreach (RoomHandler legal in new[] { p.shop, p.source, new RoomHandler { name = "", IsSecretRoom = true } }) {
                    if (!p.gm.Dungeon.data.rooms.Contains(legal)) p.gm.Dungeon.data.rooms.Add(legal);
                    p.PointAt(legal, legal);
                    Check(p.CanHover() && !p.Click(), "ordinary, shop and secret teammate targets remain selectable");
                    if (client) p.Grant(p.mapTeleportRequest.Id);
                    Check(p.teammateDispatches[p.teammateDispatches.Count - 1] == legal, "legal target after return");
                }
                if (!client) continue;
                p.PointAt(p.shop, p.shop);
                p.Click();
                uint txn = p.mapTeleportRequest.Id;
                p.PointAt(p.shop, temporary);
                p.Grant(txn);
                p.PointAt(p.shop, p.shop);
                p.Grant(txn);
                Check(txn != 0 && p.mapTeleportRequest.Id == 0 && p.teammateDispatches.Count == 3,
                    "pre-drill grant is consumed without dispatch and cannot be reused after return");
                p.Click();
                txn = p.mapTeleportRequest.Id;
                p.PointAt(temporary, temporary);
                p.Grant(txn);
                Check(txn != 0 && p.teammateDispatches.Count == 3, "pending request cannot follow a teammate into drill");
            }
        }
        public static int RunF3() {
            checks = 0;
            DrillDestinations();
            SuppressionBeforeTeleportGuards();
            DormantPadRepair(); Pads(); RepeatedRoomPasses(); FallbackReplacement();
            DeferredRefreshAndMisses(); ResetAndDestroyedObjects(); DisabledProfiler();
            Eligibility(); CartAdmission(); Host(); HeldConfirm(); RetryAndReplacement(); TimingAndArrival();
            return checks;
        }
    }
}
'@
) -join [Environment]::NewLine

if ($DockFixture) { return $cs }
Add-Type -TypeDefinition $cs -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::RunF3()
Write-Host "PASS #2359 F3: $count checks (C# 5; pads/reveal, host, guards, retries and arrival)"
