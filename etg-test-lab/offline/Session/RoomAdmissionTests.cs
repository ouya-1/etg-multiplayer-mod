using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

// Engine stand-ins exercise the product decisions, not Unity's native callbacks.
namespace UnityEngine
{
    public class Component { }
    public class GameObject { public bool activeInHierarchy = true; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator /(Vector2 v, float d) { return new Vector2(v.x / d, v.y / d); }
        public static Vector2 ClampMagnitude(Vector2 v, float max)
        {
            float length = (float)Math.Sqrt(v.sqrMagnitude);
            return length > max ? v / (length / max) : v;
        }
        public IntVector2 ToIntVector2(VectorConversions unused)
        { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 operator -(Vector3 a, Vector3 b)
        { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public Vector2 XY() { return new Vector2(x, y); }
    }
    public class Transform { public Vector3 position; }
    public static class Time { public static float unscaledTime; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
}
public enum VectorConversions { Floor }
public enum RoomEventTriggerAction { SEAL_ROOM, UNSEAL_ROOM, OTHER }
public enum RoomEventTriggerCondition { ON_ENTER, ON_ENTER_WITH_ENEMIES, ON_ENEMIES_CLEARED, TIMER }
public class RoomEventDefinition
{
    public RoomEventTriggerCondition condition;
    public RoomEventTriggerAction action;
}
public partial class RuntimePrototypeRoomData { public List<RoomEventDefinition> roomEvents; }
public class PhysicsEngine
{
    public static PhysicsEngine Instance { get; private set; }
    static PhysicsEngine() { Instance = new PhysicsEngine(); }
    public object TileMap;
    public int cacheClears;
    public void ClearAllCachedTiles() { cacheClears++; }
    public static Vector2 PixelToUnit(IntVector2 p) { return new Vector2(p.x / 16f, p.y / 16f); }
}
public class PixelCollider { public IntVector2 LowerLeft, UpperRight; }
public enum ColliderType { HitBox }
public class SpeculativeRigidbody
{
    public bool enabled = true, m_initialized = true;
    public GameObject gameObject = new GameObject();
    public PixelCollider PrimaryPixelCollider, HitboxPixelCollider;
    public Transform transform = new Transform();
    public Vector2 UnitCenter;
    public Vector2 GetUnitCenter(ColliderType unused) { return UnitCenter; }
}
public class HealthHaver
{
    public bool IsDead, IsBoss;
    public float GetCurrentHealth() { return IsDead ? 0 : 3; }
}
public class PlayerController
{
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost, IsStealthed;
    public int clears;
    public RoomHandler CurrentRoom;
    public void OnRoomCleared() { clears++; }
}
public class TargetBehaviorBase { }
public class TargetPlayerBehavior : TargetBehaviorBase { public bool ObjectPermanence = true; }
public class BehaviorSpeculator { public bool enabled = true; public List<TargetBehaviorBase> TargetBehaviors = new List<TargetBehaviorBase>(); }
public class AIActor : Component
{
    public BehaviorSpeculator behaviorSpeculator;
    public HealthHaver healthHaver = new HealthHaver();
    public bool enabled = true, HasBeenEngaged, CanTargetPlayers = true, CanTargetEnemies, SuppressTargetSwitch, IsGone, IgnoreForRoomClear, sight = true;
    public string name = "fixture-actor", EnemyGuid = "fixture-guid";
    public PlayerController CompanionOwner;
    public SpeculativeRigidbody specRigidbody, OverrideTarget;
    public GameObject gameObject = new GameObject();
    public RoomHandler room;
    public RoomHandler GetAbsoluteParentRoom() { return room; }
    public bool HasLineOfSightToRigidbody(SpeculativeRigidbody body) { return sight; }
}
public class Minimap
{
    public static Minimap Instance = new Minimap();
    public void RevealMinimapRoom(RoomHandler room, bool a, bool b, bool c) { }
}
public class ObjectVisibilityManager
{
    private readonly List<Component> m_renderers = new List<Component>();
    public RoomHandler parentRoom;
    // Native BraveBehaviour exposes its owner GameObject; the owner prefix is NOT executed here.
    public GameObject gameObject = new GameObject();
    public ObjectVisibilityManager(RoomHandler room, params Component[] components)
    { parentRoom = room; m_renderers.AddRange(components); }
}
namespace Dungeonator
{
    public class CellData
    {
        public bool isExitCell, isDoorFrameCell;
        public RoomHandler parentRoom, nearestRoom, connectedRoom1, connectedRoom2;
    }
    public class RoomArea
    {
        public IntVector2 basePosition;
        public bool IsProceduralRoom;
        public RuntimePrototypeRoomData runtimePrototypeData = new RuntimePrototypeRoomData();
    }
    public partial class RoomHandler
    {
        public enum ActiveEnemyType { RoomClear, All }
        public RoomArea area = new RoomArea();
        public string name;
        public int entries, exits, wakes, seals, unseals, nativeEvents;
        public bool IsSealed, sealOnEnter, WasEverSecretRoom;
        public object OverrideTilemap;
        public Action onEntered;
        public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public string GetRoomName() { return name; }
        public bool HasActiveEnemies(ActiveEnemyType type) { return GetActiveEnemiesCount(type) > 0; }
#if !ROOM_ENTRY_SEAL
        public bool RevealedOnMap;
        public int GetActiveEnemiesCount(ActiveEnemyType unused) { return 0; }
        public void SealRoom() { IsSealed = true; seals++; }
        public void UnsealRoom() { IsSealed = false; unseals++; }
#endif
        public bool SetRoomActive(bool active) { if (active) wakes++; return active; }
        private void OnEntered(PlayerController p)
        {
            SetRoomActive(true);
            if (OverrideTilemap != null && PhysicsEngine.Instance.TileMap != OverrideTilemap)
            {
                PhysicsEngine.Instance.ClearAllCachedTiles();
                PhysicsEngine.Instance.TileMap = OverrideTilemap;
            }
            else if (OverrideTilemap == null && PhysicsEngine.Instance.TileMap != GameManager.Instance.Dungeon.MainTilemap)
            {
                PhysicsEngine.Instance.ClearAllCachedTiles();
                PhysicsEngine.Instance.TileMap = GameManager.Instance.Dungeon.MainTilemap;
            }
            if (GameManager.Instance.CurrentLevelOverrideState != GameManager.LevelOverrideState.TUTORIAL)
                nativeEvents++;
            entries++;
            if (sealOnEnter && EtgMultiplayer.EtgMultiplayerPlugin.RemoteEntrySealGuard(this, RoomEventTriggerAction.SEAL_ROOM))
                SealRoom();
            if (onEntered != null) onEntered();
        }
        private void OnExited(PlayerController player) { exits++; }
        private int numberOfTimedWavesOnDeck;
        private object eventTriggerAreas;
    }
    public class DungeonData
    {
        public readonly Dictionary<string, CellData> cells = new Dictionary<string, CellData>();
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 point)
        { CellData cell = GetCellSafe(point); return cell == null ? null : cell.parentRoom; }
        public CellData GetCellSafe(IntVector2 point)
        {
            CellData cell;
            return cells.TryGetValue(point.x + "," + point.y, out cell) ? cell : null;
        }
    }
    public class Dungeon
    {
        public DungeonData data = new DungeonData();
        public object MainTilemap { get; set; }
    }
}
public class GameManager
{
    public enum LevelOverrideState { NORMAL, TUTORIAL }
    public static GameManager Instance { get; set; }
    public LevelOverrideState CurrentLevelOverrideState { get; set; }
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
    public DungeonFloorMusicController DungeonMusicController;
}
public class DungeonFloorMusicController
{
    public void NotifyEnteredNewRoom(RoomHandler room)
    { throw new InvalidOperationException("Audio execution is outside the admission fixture"); }
    public void NotifyCurrentRoomEnemiesCleared()
    { throw new InvalidOperationException("Audio execution is outside the admission fixture"); }
}
namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        private sealed class NpcGunslingTask { public object king; }
        private readonly List<NpcGunslingTask> npcGunslingTasks = new List<NpcGunslingTask>();
        private static void NpcGunslingFsmDestroyed(object king)
        { throw new NotSupportedException("Task FSM cleanup is outside the room admission fixture."); }
        private const int PacketSize = 24;
        private const byte FlagFlipX = 1, FlagBodyHidden = 2, FlagStealthed = 4, FlagAltCostume = 8;
        private const byte FlagMetalSkin = 0x10; // Product Mod's shader-state pose bit.
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting = true, IsClient, localDowned, currentRoomSealed;
        private double currentDatagramQueueDelay;
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies = new Dictionary<int, SpeculativeRigidbody>();
        private readonly Dictionary<AIActor, SpeculativeRigidbody> networkEnemyTargets = new Dictionary<AIActor, SpeculativeRigidbody>();
        private readonly HashSet<AIActor> targetDropLogged = new HashSet<AIActor>();
        private bool CanCreateEnemyDummies() { return true; }
        private void TickBossWalls() { }
        private void ClearBossWalls() { }
        private void ClearRoomLightingObservation() { }
        // Native time restoration and trap/banish/shop actor teardown are outside admission.
        private void ClearSuperhotClock() { }
        private void ClearForgeHammers() { }
        private void ClearGripMasterBanish() { }
        private void ClearBelloReactions() { }
        private void ClearNpcOxSources() { }
        private void ClearDoctorPresentation() { }
        private void ResetNpcWinchesterGames() { }
        private object localNpcGunslingTarget;
        private uint challengeSnapshotSequence, receivedChallengeSnapshot;
        private void ClearNetworkChallengeRooms() { }
        private void ClearRoomChallengePlaceables() { }
        private void ClearDrillRooms() { }
        private void TickDrillRooms() { }
        private readonly HashSet<int> hostTriggeredBossIntros = new HashSet<int>();
        private readonly Dictionary<HealthHaver, Guid> nativeCombatDeathOwners = new Dictionary<HealthHaver, Guid>();
        private readonly CoopSignalState coopSignals = new CoopSignalState();
        private void ClearCompanionPetting() { }
        private void ClearPlayerBurnBurst() { }
        private void ClearPlayerCosmic() { }
        private void ClearCompatPersistentVisuals() { }
        private void ClearPlayerBattleStandard() { }
        private void ClearPlayerRageFace() { }
        private void ClearPlayerJetpack() { }
        private void ClearGunLight() { }
        private void ClearTalkingGun() { }
        private void ClearBlackHolePresentation() { }
        private void ClearInstantSingleVisual() { }
        private void ClearCompatProjectileImpactVfx() { }
        private void ResetCompatWorldPointVfxState(bool keepConsumers) { }
        private readonly HashSet<int> playerItemPoofSeen = new HashSet<int>();
        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private readonly Queue<int> playerItemPoofQueue = new Queue<int>();
        private long playerItemPoofSendNotConnected;
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        // Exact GunSoulReset product collection type; no Gun Soul gameplay is exercised here.
        private readonly HashSet<RoomHandler> gunSoulVisitedRooms = new HashSet<RoomHandler>();
        private static bool IsPermanentSecretRoom(RoomHandler room) { return room.WasEverSecretRoom; }
        private void ClearGhostExploration() { }
        private void PublishNetworkRoom(RoomHandler room) { }
        private static void ReconcileClearedRoomDarkness(RoomHandler room, byte flags, int enemies) { }
        private byte[] BuildRoomStatePacket(List<RoomHandler> rooms, int start, int count, uint sequence, bool reuseBuffer = false)
        {
            if (IsClient) return new byte[0];
            throw new InvalidOperationException("Host publishing is outside this fixture");
        }
        private PeerHandle manualPeer;
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { }
        private void BroadcastWorldPacket(byte[] packet) { throw new InvalidOperationException("Unexpected broadcast"); }
        private int myFloor = 2, hostFloorCounter = 2;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private int poseNamespaceResets, stalePlayerStateRejects, duplicatePlayerSamples,
            poseSessionRejects, poseOriginRejects, positionPacketsIn, footerReads, ticks, bossActivations;
        // #325: counters/log helper referenced by the extracted pose methods; the room gate
        // does not assert availability, it only needs the product code to compile faithfully.
        private int sameRevAccepted, poseDropFootprint, poseDropNonFinite;
        private readonly HashSet<RoomHandler> heldRooms = new HashSet<RoomHandler>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private bool BossAssemblyHolding(RoomHandler room) { return heldRooms.Contains(room); }
        private bool bossOwnsArrival;
        private bool BossAssemblyOwnsArrival(RoomHandler room) { return bossOwnsArrival; }
        private static RoomHandler BossIntroRoom(Component component) { return null; }
        private void LogBoth(string message) { }
        private void TickRemoteRoomEvents(int slot, RoomHandler room) { ticks++; }
        private void ActivateRemoteBossZone(int slot, RoomHandler room) { bossActivations++; }
        private void IngestWeaponFooter(Peer peer, byte[] data) { footerReads++; }
        private class PlayerVitals { public byte flags; public float health = 3, armor; }
        private class Peer
        {
            public int assignedSlot, floor = 2, remoteOccupiedFloor = -1;
            public uint originBinding = 1, poseSourceTick;
            public bool hasPos = true, hasPoseSourceTick, flipX, remoteBodyHidden, remoteStealthed, remoteAltCostume;
            public bool hasLifeOrbReleasePose;
            public bool remoteMetalSkin, remotePetting;
            public byte clipIndex, clipFrame, clipFlags;
            public float sprLocalX, lastPacketTime, lastRx, poseUpdatedAt, lastPoseRenderTime = -99f;
            public Vector2 velocity;
            public ushort remoteGunId, remoteGunAngle;
            public Vector2 remoteGunOffset;
            public Vector3 prevNetPos, netPos, lastPos;
            public RoomFootprint roomFootprint;
            public RoomHandler remoteOccupiedRoom;
            public PeerHandle handle;
            public RemotePoseGate poseGate = new RemotePoseGate();
            public PositionSampleHistory history = new PositionSampleHistory();
            // 2026-10-27 播放缓冲：ApplyRemotePose 经 FeedPlayout 喂这两项（真实类型来自 src/EtgMultiplayerPlayout.cs）。
            public readonly PlayoutClock playoutClock = new PlayoutClock();
            public readonly PlayoutHistory playoutHistory = new PlayoutHistory();
        }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static RoomFootprint Box(int x, int y, int width, int height)
        {
            return new RoomFootprint { Present = true, MinX = x, MinY = y, MaxX = x + width, MaxY = y + height };
        }
        private static byte[] Packet(RoomFootprint box, uint sequence)
        {
            byte[] data = new byte[RoomFootprintWire.Offset + RoomFootprintWire.Size];
            Array.Copy(BitConverter.GetBytes((ushort)2), 0, data, 22, 2);
            Array.Copy(BitConverter.GetBytes(sequence), 0, data, 24, 4);
            Array.Copy(BitConverter.GetBytes(sequence * 50), 0, data, 28, 4);
            RoomFootprintWire.Write(data, box);
            return data;
        }
        private static EtgMultiplayerPlugin Setup()
        {
            Time.unscaledTime = 10;
            GameManager.Instance = new GameManager();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            Instance = p;
            return p;
        }
        private static void Fill(int x, int y, RoomHandler room, bool door, bool exit)
        {
            GameManager.Instance.Dungeon.data.cells[x + "," + y] =
                new CellData { parentRoom = room, isDoorFrameCell = door, isExitCell = exit };
        }
        private static void Four(RoomHandler room)
        {
            Fill(0, 0, room, false, false); Fill(1, 0, room, false, false);
            Fill(0, 1, room, false, false); Fill(1, 1, room, false, false);
        }
        private Peer AddPeer(int slot, RoomFootprint box)
        {
            Peer peer = new Peer { assignedSlot = slot, roomFootprint = box, lastPacketTime = Time.unscaledTime };
            remotePlayers.Add(slot, peer);
            playerVitals.Add(slot, new PlayerVitals());
            return peer;
        }
        private static PixelCollider Collider(RoomFootprint box)
        {
            return new PixelCollider { LowerLeft = new IntVector2(box.MinX, box.MinY),
                UpperRight = new IntVector2(box.MaxX, box.MaxY) };
        }
        private static void WireCases()
        {
            RoomFootprint decoded;
            RoomFootprint box = Box(-25, 33, 19, 21);
            byte[] packet = Packet(box, 1);
            Check(packet.Length == 91 && RoomFootprintWire.TryRead(packet, out decoded)
                && decoded.MinX == -25 && decoded.MinY == 33 && decoded.MaxX == -6 && decoded.MaxY == 54,
                "signed primary corners roundtrip");
            Check(!RoomFootprintWire.TryRead(null, out decoded), "null wire rejected");
            foreach (int size in new[] { 0, 24, 32, 56, 87, 90 })
                Check(!RoomFootprintWire.TryRead(new byte[size], out decoded), "truncated footprint " + size);
            foreach (int size in new[] { 92, 96, 100 })
            {
                byte[] extended = new byte[size];
                RoomFootprintWire.Write(extended, box);
                extended[size - 1] = 19;
                Check(RoomFootprintWire.TryRead(extended, out decoded) && decoded.MinX == box.MinX,
                    "footprint ignores later payload " + size);
                RoomFootprintWire.Write(extended, new RoomFootprint());
                Check(RoomFootprintWire.TryRead(extended, out decoded) && !decoded.Present,
                    "absent footprint ignores later payload " + size);
            }
            packet[RoomFootprintWire.Offset] = 2;
            Check(!RoomFootprintWire.TryRead(packet, out decoded), "unknown footprint flag rejected");
            packet[RoomFootprintWire.Offset] = 0;
            Check(!RoomFootprintWire.TryRead(packet, out decoded), "absent footprint cannot carry corners");
            RoomFootprintWire.Write(packet, new RoomFootprint());
            Check(RoomFootprintWire.TryRead(packet, out decoded) && !decoded.Present,
                "absent footprint overwrites stale corners");
            foreach (RoomFootprint invalid in new[] { Box(0, 0, -1, 2), Box(0, 0, 2, -1),
                Box(0, 0, 1024, 0), Box(0, 0, 0, 1024), Box(-1048577, 0, 1, 1),
                Box(1048576, 0, 1, 0), Box(0, -1048577, 0, 1), Box(0, 1048576, 0, 1) })
            {
                Check(!RoomFootprintWire.Valid(invalid), "invalid corner bounds rejected");
                RoomFootprintWire.Write(packet, invalid);
                Check(RoomFootprintWire.TryRead(packet, out decoded) && !decoded.Present,
                    "invalid outgoing corners become absent");
            }
            Check(RoomFootprintWire.Valid(Box(-1048576, -1048576, 1023, 1023))
                && RoomFootprintWire.Valid(Box(1048576, 1048576, 0, 0)), "inclusive world bounds");
            RoomFootprintWire.Write(packet, box);
            Array.Copy(BitConverter.GetBytes(int.MaxValue), 0, packet, RoomFootprintWire.Offset + 9, 4);
            Check(!RoomFootprintWire.TryRead(packet, out decoded), "malformed received bounds rejected");
        }
        private static void GeometryCases()
        {
            EtgMultiplayerPlugin p = Setup();
            RoomHandler a = new RoomHandler { name = "A" }, b = new RoomHandler { name = "B" };
            RoomFootprint box = Box(0, 0, 16, 16);
            Four(a);
            Check(p.ResolveFootprintRoom(box, null) == a, "all four interior corners admit");
            Check(p.ResolveFootprintRoom(new RoomFootprint(), a) == null, "absent geometry releases occupancy");
            Check(!SampleRoomFootprint(null).Present, "missing player has no footprint");
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            local.specRigidbody = new SpeculativeRigidbody { PrimaryPixelCollider = Collider(box),
                HitboxPixelCollider = Collider(Box(200, 200, 3, 3)) };
            Check(SampleRoomFootprint(local).MaxX == 16, "sample primary collider not hitbox");
            byte[] packet = new byte[RoomFootprintWire.Offset + RoomFootprintWire.Size];
            p.WriteRoomFootprint(packet);
            RoomFootprint decoded;
            Check(RoomFootprintWire.TryRead(packet, out decoded) && decoded.MaxX == 16,
                "sender writes primary corners");
            foreach (string corner in new[] { "0,0", "1,0", "0,1", "1,1" })
            {
                CellData cell = GameManager.Instance.Dungeon.data.cells[corner];
                cell.isDoorFrameCell = true;
                Check(p.ResolveFootprintRoom(box, null) == null, "doorframe rejects first admission " + corner);
                Check(p.ResolveFootprintRoom(box, a) == a, "door crossing retains previous occupancy " + corner);
                cell.isDoorFrameCell = false;
                cell.isExitCell = true;
                Check(p.ResolveFootprintRoom(box, null) == null, "exit rejects first admission " + corner);
                cell.isExitCell = false;
                cell.parentRoom = b;
                Check(p.ResolveFootprintRoom(box, null) == null, "mixed rooms reject first admission " + corner);
                cell.parentRoom = a;
            }
            Four(null);
            foreach (CellData cell in GameManager.Instance.Dungeon.data.cells.Values) cell.nearestRoom = a;
            Check(p.ResolveFootprintRoom(box, null) == null, "nearest corridor room is not admission");
            CellData exitCell = GameManager.Instance.Dungeon.data.cells["0,0"];
            exitCell.isExitCell = true; exitCell.connectedRoom2 = a;
            Check(p.ResolveFootprintRoom(box, a) == a, "connected exit retains old occupancy");
            Four(b);
            Check(p.ResolveFootprintRoom(box, a) == b, "full entry switches occupancy");
            GameManager.Instance.Dungeon.data.cells.Remove("1,1");
            Check(p.ResolveFootprintRoom(box, b) == null, "missing cell releases occupancy");
            Fill(-1, -1, a, false, false);
            Check(p.ResolveFootprintRoom(Box(-1, -1, 0, 0), null) == a, "negative pixels floor not truncate");
        }
        private static void EngagementCases()
        {
            EtgMultiplayerPlugin p = Setup();
            RoomHandler room = new RoomHandler { name = "remote" };
            Four(room);
            RoomFootprint box = Box(0, 0, 16, 16);
            AIActor actor = new AIActor { room = room }, boss = new AIActor { room = room };
            boss.healthHaver.IsBoss = true;
            ObjectVisibilityManager visibility = new ObjectVisibilityManager(room, actor, boss);
            bool allow = true;
            NativeRoomVisibilityEngagementGuard(visibility, true, ref allow);
            Check(!allow && p.deferredRoomEngagement.Contains(actor), "unoccupied visibility defers engagement");
            Check(!p.deferredRoomEngagement.Contains(boss), "native boss engagement remains separate");
            p.ReplayDeferredRoomEngagement();
            Check(!actor.HasBeenEngaged, "prewarm alone cannot engage");
            Peer peer = p.AddPeer(1, box);
            GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = true;
            Check(!p.CanEngageNetworkRoom(room), "remote doorway cannot engage");
            GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = false;
            p.playerVitals[1].flags = 1;
            Check(!p.CanEngageNetworkRoom(room), "downed remote cannot engage");
            p.playerVitals[1].flags = 0; p.playerVitals[1].health = 0;
            Check(!p.CanEngageNetworkRoom(room), "empty remote vitals cannot engage");
            p.playerVitals[1].armor = 1; peer.floor = 1;
            Check(!p.CanEngageNetworkRoom(room), "wrong floor cannot engage");
            peer.floor = 2; peer.lastPacketTime = 8;
            Check(!p.CanEngageNetworkRoom(room), "stale pose cannot engage");
            peer.lastPacketTime = 10; peer.hasPos = false;
            Check(!p.CanEngageNetworkRoom(room), "missing pose cannot engage");
            peer.hasPos = true; p.heldRooms.Add(room);
            Check(!p.CanEngageNetworkRoom(room), "boss assembly holds admission");
            p.heldRooms.Clear(); actor.enabled = false;
            p.ReplayDeferredRoomEngagement();
            Check(!actor.HasBeenEngaged, "disabled actor stays deferred");
            actor.enabled = true; actor.gameObject.activeInHierarchy = false;
            p.ReplayDeferredRoomEngagement();
            Check(!actor.HasBeenEngaged, "inactive actor stays deferred");
            actor.gameObject.activeInHierarchy = true;
            p.ReplayDeferredRoomEngagement();
            Check(actor.HasBeenEngaged && p.deferredRoomEngagement.Count == 0,
                "live remote full entry replays engagement");
            p.remotePlayers.Clear();
            Check(p.CanEngageNetworkRoom(room), "admission persists within floor");
            p.heldRooms.Add(room);
            Check(!p.CanEngageNetworkRoom(room), "boss hold overrides admission cache");
            p.heldRooms.Clear(); p.ClearNetworkRooms();
            Check(!p.CanEngageNetworkRoom(room), "floor reset clears admission");
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            local.specRigidbody = new SpeculativeRigidbody { PrimaryPixelCollider = Collider(box),
                HitboxPixelCollider = Collider(box) };
            local.IsGhost = true;
            Check(!p.CanEngageNetworkRoom(room), "local ghost cannot admit");
            local.IsGhost = false; local.healthHaver.IsDead = true;
            Check(!p.CanEngageNetworkRoom(room), "dead local cannot admit");
            local.healthHaver.IsDead = false;
            Check(p.CanEngageNetworkRoom(room), "native living local entry remains allowed");
            foreach (string mode in new[] { "offline", "client", "not-host", "hidden", "already-disabled" })
            {
                p = Setup();
                allow = mode != "already-disabled";
                p.sessionStarted = mode != "offline"; p.IsClient = mode == "client"; p.hosting = mode != "not-host";
                NativeRoomVisibilityEngagementGuard(visibility, mode != "hidden", ref allow);
                Check(allow == (mode != "already-disabled") && p.deferredRoomEngagement.Count == 0,
                    "guard preserves " + mode);
            }
        }
        private static void ObservationCases(bool client)
        {
            EtgMultiplayerPlugin p = Setup(); p.IsClient = client;
            if (client) p.hostFloorCounter = 0;
            RoomHandler local = new RoomHandler { name = "local" }, remote = new RoomHandler { name = "remote" },
                neighbor = new RoomHandler { name = "neighbor" };
            local.connectedRooms.Add(neighbor); remote.connectedRooms.Add(neighbor);
            GameManager.Instance.PrimaryPlayer.CurrentRoom = local;
            Four(remote);
            Peer peer = p.AddPeer(client ? 0 : 1, Box(0, 0, 16, 16));
            int slot = peer.assignedSlot;
            string role = client ? "client" : "host";
            p.heldRooms.Add(remote);
            p.Observe(client);
            Check(p.remoteRoomEntries == 0 && !p.activatedPlayerRooms.ContainsKey(slot),
                role + " holding does not consume pending entry");
            if (!client) Check(neighbor.wakes > 0 && !p.admittedCombatRooms.Contains(neighbor),
                "neighbor stays visible without admission");
            p.heldRooms.Clear(); p.Observe(client); p.Observe(client);
            Check(p.remoteRoomEntries == 1 && p.activatedPlayerRooms[slot] == remote,
                role + " holding release enters exactly once");
            Check(remote.entries == (client ? 0 : 1), role + " native callback authority");
            if (!client) Check(p.ticks == 2 && p.bossActivations == 2, "held room event work resumes");
            p.playerVitals[slot].flags = 1; p.Observe(client);
            Check(peer.remoteOccupiedRoom == null && !p.activatedPlayerRooms.ContainsKey(slot),
                role + " death clears occupancy and activation");
            p.playerVitals[slot].flags = 0; p.Observe(client);
            Check(p.remoteRoomEntries == 2, role + " revival can enter again");
            peer.lastPacketTime = 8; p.Observe(client);
            Check(peer.remoteOccupiedRoom == null, role + " stale room cleared");
            peer.lastPacketTime = 10; peer.remoteOccupiedRoom = remote; peer.remoteOccupiedFloor = 1;
            GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = true;
            Check(p.ResolveRemoteRoom(peer) == null, role + " new floor cannot retain old doorway room");
            GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = false;
            peer.floor = 1;
            Check(p.ResolveRemoteRoom(peer) == null, role + " floor mismatch rejected");
            peer.floor = 2; peer.hasPos = false;
            Check(p.ResolveRemoteRoom(peer) == null, role + " no pose rejected");
            peer.hasPos = true; p.Observe(client);
            p.remotePlayers.Clear(); p.Observe(client);
            Check(p.activatedPlayerRooms.Count == 0, role + " disconnect prunes activation");
            if (!client) Check(remote.exits >= 1, "remote native exit is preserved");
        }
        private void Observe(bool client)
        { if (client) ObserveRemoteRoomEntriesOnClient(); else ObserveNetworkRooms(); }
        private static void NamespaceCases()
        {
            foreach (string reset in new[] { "session", "release", "rebind" })
            {
                EtgMultiplayerPlugin p = Setup();
                RoomHandler room = new RoomHandler();
                Peer peer = p.AddPeer(1, Box(0, 0, 16, 16));
                p.EnsurePoseNamespace(peer, 1);
                peer.roomFootprint = Box(0, 0, 16, 16); peer.remoteOccupiedRoom = room;
                peer.remoteOccupiedFloor = 2;
                p.observedPlayerRooms[1] = room; p.activatedPlayerRooms[1] = room;
                p.EnsurePoseNamespace(peer, 1);
                Check(peer.roomFootprint.Present && peer.remoteOccupiedRoom == room,
                    reset + " unchanged namespace retains state");
                if (reset == "session") p.ResetRemotePoseState("recovery");
                else if (reset == "release") p.ReleasePeerPoseNamespace(peer);
                else p.EnsurePoseNamespace(peer, 2);
                Check(!peer.roomFootprint.Present && peer.remoteOccupiedRoom == null
                    && peer.remoteOccupiedFloor == -1
                    && !p.activatedPlayerRooms.ContainsKey(1), reset + " clears entire room state");
                p.ObserveNetworkRooms();
                Check(room.exits == 1 && p.observedPlayerRooms.Count == 0,
                    reset + " observer emits native exit after namespace reset");
            }
            EtgMultiplayerPlugin plugin = Setup();
            Peer remote = plugin.AddPeer(1, new RoomFootprint());
            byte[] packet = Packet(Box(0, 0, 16, 16), 1);
            plugin.ApplyRemotePose(packet, remote, new PeerHandle(), 1);
            Check(remote.roomFootprint.Present && remote.hasPos && plugin.footerReads == 1,
                "accepted pose publishes footprint");
            float acceptedTime = remote.lastPacketTime;
            Time.unscaledTime = 10.5f;
            RoomFootprintWire.Write(packet, Box(1, 1, 16, 16));
            plugin.ApplyRemotePose(packet, remote, new PeerHandle(), 1);
            Check(remote.roomFootprint.MinX == 1 && remote.lastPacketTime == Time.unscaledTime,
                "same sample corner revision refreshes arrival freshness only");
            plugin.ApplyRemotePose(packet, remote, new PeerHandle(), 1);
            Check(plugin.duplicatePlayerSamples == 1 && plugin.footerReads == 2,
                "duplicate footprint is rejected before side effects");
            byte[] stale = Packet(Box(20, 20, 16, 16), 0);
            plugin.ApplyRemotePose(stale, remote, new PeerHandle(), 1);
            Check(remote.roomFootprint.MinX == 1 && plugin.footerReads == 2,
                "stale pose cannot replace footprint");
            packet = Packet(Box(20, 20, 16, 16), 2); packet[RoomFootprintWire.Offset] = 2;
            plugin.ApplyRemotePose(packet, remote, new PeerHandle(), 1);
            Check(remote.roomFootprint.MinX == 1, "malformed pose cannot replace footprint");
            packet = Packet(Box(20, 20, 16, 16), 2);
            Array.Copy(BitConverter.GetBytes(float.NaN), 0, packet, 8, 4);
            plugin.ApplyRemotePose(packet, remote, new PeerHandle(), 1);
            Check(remote.roomFootprint.MinX == 1, "nonfinite pose cannot replace footprint");
            packet = Packet(new RoomFootprint(), 2);
            plugin.ApplyRemotePose(packet, remote, new PeerHandle(), 1);
            Check(!remote.roomFootprint.Present, "accepted absent geometry removes old footprint");
            plugin = Setup();
            RoomHandler shared = new RoomHandler { name = "shared" };
            Four(shared);
            Peer first = plugin.AddPeer(1, Box(0, 0, 16, 16));
            Peer second = plugin.AddPeer(2, Box(0, 0, 16, 16));
            plugin.ObserveNetworkRooms();
            Check(shared.entries == 1, "simultaneous remote entry invokes native callback once");
            plugin.ReleasePeerPoseNamespace(first); plugin.ObserveNetworkRooms();
            Check(shared.exits == 0, "disconnect does not exit another living player's room");
            plugin.ReleasePeerPoseNamespace(second); plugin.ObserveNetworkRooms();
            Check(shared.exits == 1, "last disconnect invokes native exit once");
        }
        public static int Main()
        {
            try
            {
            InstallEntryScopeTestHooks();
            WireCases(); GeometryCases(); EngagementCases();
            ObservationCases(false); ObservationCases(true); NamespaceCases(); IntegrationCases(); RoomEntryScopeCases();
            Console.WriteLine("ROOM-ADMISSION checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
            }
            catch (Exception error)
            {
                Console.WriteLine("ROOM-ADMISSION ERROR " + error.GetType().FullName + ": " + error.Message);
                return 1;
            }
        }
    }
}
