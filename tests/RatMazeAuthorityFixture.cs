using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
    }
    public class Transform
    {
        public Vector3 position { get; set; }
        public Transform parent;
    }
    public class MonoBehaviour : Object
    {
        public Transform transform { get; private set; }
        public MonoBehaviour() { transform = new Transform(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static implicit operator Vector3(Vector2 point) { return new Vector3(point.x, point.y, 0); }
        public static implicit operator Vector2(Vector3 point) { return new Vector2(point.x, point.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public struct Color { public static Color green; }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
    }
    public static class Debug { public static void LogError(object value) { } }
    public static class Application { public static bool isPlaying = true; }
    public static class Time { public static float unscaledTime; }
}

public static class FixtureVectors
{
    public static Vector2 XY(this Vector3 point) { return new Vector2(point.x, point.y); }
    public static Vector3 ToVector3ZUp(this Vector2 point, float depth) { return new Vector3(point.x, point.y, depth); }
    public static RoomHandler GetAbsoluteRoom(this Vector3 point) { return GameManager.Instance.Dungeon.data.rooms[0]; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public Vector2 ToCenterVector2() { return new Vector2(x + .5f, y + .5f); }
    public static IntVector2 Zero, One = new IntVector2(1, 1), Up = new IntVector2(0, 1);
    public static IntVector2 MaxValue = new IntVector2(int.MaxValue, int.MaxValue), MinValue = new IntVector2(int.MinValue, int.MinValue);
    public static IntVector2 Min(IntVector2 first, IntVector2 second) { return new IntVector2(Math.Min(first.x, second.x), Math.Min(first.y, second.y)); }
    public static IntVector2 Max(IntVector2 first, IntVector2 second) { return new IntVector2(Math.Max(first.x, second.x), Math.Max(first.y, second.y)); }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public static IntVector2 operator -(IntVector2 first, IntVector2 second) { return new IntVector2(first.x - second.x, first.y - second.y); }
    public static IntVector2 operator *(IntVector2 value, int scale) { return new IntVector2(value.x * scale, value.y * scale); }
}
namespace Dungeonator
{
    public class Dungeon
    {
        public static bool IsGenerating;
        public DungeonData data = new DungeonData();
    }
    public class DungeonData
    {
        public enum Direction { NORTH = 0, EAST = 2, SOUTH = 4, WEST = 6 }
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public RoomHandler Entrance;
        private readonly Dictionary<IntVector2, CellData> cells = new Dictionary<IntVector2, CellData>();
        public CellData this[IntVector2 point]
        {
            get
            {
                CellData cell;
                if (!cells.TryGetValue(point, out cell)) cells[point] = cell = new CellData { position = point };
                return cell;
            }
        }
        public static Direction GetDirectionFromVector2(Vector2 vector)
        {
            if (Math.Abs(vector.x) > Math.Abs(vector.y)) return vector.x > 0 ? Direction.EAST : Direction.WEST;
            return vector.y > 0 ? Direction.NORTH : Direction.SOUTH;
        }
    }
    public class RoomHandler
    {
        public enum VisibilityStatus { CURRENT }
        public VisibilityStatus OverrideVisibility;
        public CellArea area = new CellArea();
        public List<RoomHandler> connectedRooms = new List<RoomHandler>();
        public Dictionary<RuntimeRoomExitData, RuntimeExitDefinition> exitDefinitionsByExit = new Dictionary<RuntimeRoomExitData, RuntimeExitDefinition>();
        public IntVector2 Epicenter { get { return area.basePosition + new IntVector2(10, 10); } }
        public bool PreventRevealEver, ForcePitfallForFliers;
        public RoomHandler TargetPitfallRoom;
        public int distanceFromEntrance;
    }
    public class CellArea
    {
        public string PrototypeRoomName;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public PrototypeDungeonRoom.RoomSpecialSubCategory PrototypeRoomSpecialSubcategory;
        public IntVector2 basePosition;
        public List<object> instanceUsedExits = new List<object>();
        public Dictionary<object, RuntimeRoomExitData> exitToLocalDataMap = new Dictionary<object, RuntimeRoomExitData>();
    }
    public class CellData
    {
        public IntVector2 position;
        public OcclusionData occlusionData = new OcclusionData();
    }
    public class OcclusionData
    {
        public int cellRoomVisiblityCount, cellRoomVisitedCount;
        public float cellVisibleTargetOcclusion, cellVisitedTargetOcclusion, cellOcclusion;
        public bool overrideOcclusion;
    }
}
public class PrototypeDungeonRoom
{
    public enum RoomCategory { NORMAL, BOSS }
    public enum RoomSpecialSubCategory { NONE, NPC_STORY }
}
public class RuntimeRoomExitData { public IntVector2 ExitOrigin; }
public class RuntimeExitDefinition
{
    public RoomHandler downstreamRoom, upstreamRoom;
    public List<IntVector2> IntermediaryCells = new List<IntVector2>();
    public List<IntVector2> GetCellsForRoom(RoomHandler room) { return new List<IntVector2>(); }
}
public class DungeonPlaceableBehaviour : MonoBehaviour { }
public class Pixelator
{
    public static Pixelator Instance = new Pixelator();
    public int modifiedRanges;
    public void ProcessOcclusionChange(IntVector2 position, float value, RoomHandler room, bool useFloodFill) { }
    public void ProcessModifiedRanges(IntVector2 first, IntVector2 last) { modifiedRanges++; }
    public void MarkOcclusionDirty() { }
}
public static class BraveUtility
{
    public static Vector2 GetMajorAxis(Vector2 value) { return value; }
    public static void DrawDebugSquare(Vector2 position, Color color, float duration) { }
}
public class HealthHaver : UnityEngine.Object { public bool IsDead { get; set; } }
public class SpeculativeRigidbody
{
    public PlayerController owner;
    public Vector2 offset;
    public Vector2 UnitBottomLeft { get { return owner.transform.position.XY() + offset; } }
}
public class BraveBehaviour : MonoBehaviour
{
    public SpeculativeRigidbody specRigidbody { get; set; }
}
public partial class PlayerController : BraveBehaviour
{
    public HealthHaver healthHaver = new HealthHaver();
    public bool IsGhost;
    public bool InExitCell { get; set; }
    public RoomHandler CurrentRoom { get; set; }
    public int warps;
    public Vector2 CenterPosition { get { return transform.position; } }
    public PlayerController() { specRigidbody = new SpeculativeRigidbody { owner = this }; }
    public void WarpToPoint(Vector2 target, bool poof = false, bool followers = false) { transform.position = target; warps++; }
    public void ForceChangeRoom(RoomHandler room) { CurrentRoom = room; }
}
public class CameraController : MonoBehaviour { }
public partial class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController SecondaryPlayer;
    public CameraController MainCameraController = new CameraController();
    public bool IsLoadingLevel;
    public static int Hash;
    public static int GetHashByComputerID() { return Hash; }
    public PlayerController GetOtherPlayer(PlayerController player) { return null; }
}
public enum GungeonFlags { RESOURCEFUL_RAT_NOTE_06, BOSSKILLED_RESOURCEFULRAT, ITEMSPECIFIC_HERO_PIG, BLACKSMITH_RECEIVED_RUBY_BRACELET }
public class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool GetFlag(GungeonFlags flag) { return false; }
}
public static class StringTableManager
{
    public static string GetItemsLongDescription(string key) { return key; }
    public static string GetEnemiesLongDescription(string key) { return key; }
    public static string GetItemsString(string key) { return key; }
}
public partial class JournalEntry
{
    public enum CustomJournalEntryType { NONE = 0, RAT_NOTE_01 = 101, RAT_NOTE_02, RAT_NOTE_03, RAT_NOTE_04, RAT_NOTE_05, RAT_NOTE_06, RESOURCEFUL_RAT }
    public CustomJournalEntryType SpecialIdentifier;
    public bool IsEnemy;
    public string AmmonomiconFullEntry = "note:";
    private string m_cachedAmmonomiconFullEntry, m_cachedPrimaryDisplayName, m_cachedNotificationPanelDescription;
    private int PrivateSemaphoreValue;
    public static int ReloadDataSemaphore;
    private string GetRatSpriteFromDirection(DungeonData.Direction direction) { return direction.ToString(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4554474D;
        private const byte ProtocolRevision = 255;
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private const int RatSolutionBytes = 6;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, sessionStarted = true, hosting = true;
        private bool clientRecoveryRequired, clientRecoveryApplied, clientHostResumeRequired, clientHostResumeApplied;
        private int myFloor = 2, hostFloorCounter = 2, nativeFloorLoadDepth;
        private bool hostContinuationPending, followingHostLoad, hostFloorLoading;
        private HostCheckpoint continuingHostCheckpoint;
        private FloorDescriptor currentFloorDescriptor;
        private bool fixtureSceneReady = true;
        private int fixtureDescriptions;
        private byte[] sent;
        private byte[] uplink;
        private const int MaxPeers = 3;
        private byte mySlot = 1;
        private bool HasManualPeer = true;
        private int manualPeer = 1;
        private sealed class Peer { internal int assignedSlot; internal bool checkpointDeflate; }
        private sealed class PlayerVitals { internal Vector2 hitboxOffset; internal bool down; }
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private bool CoopSlotConnected(int slot) { return slot == 0 || playerVitals.ContainsKey(slot); }
        private bool IsCoopDown(int slot)
        {
            if (slot == (IsClient ? mySlot : 0))
                return GameManager.Instance.PrimaryPlayer.IsGhost || GameManager.Instance.PrimaryPlayer.healthHaver.IsDead;
            PlayerVitals vitals;
            return playerVitals.TryGetValue(slot, out vitals) && vitals.down;
        }
        private void SendWorldPacket(byte[] packet, int peer) { uplink = packet; }
        private class FloorDescriptor
        {
            internal string scene = ResourcefulRatScene;
            internal int generation = 2;
            internal byte[] ratSolution;
        }
        private class HostCheckpoint { internal FloorDescriptor floor; }
        private bool EnvironmentSceneReady() { return fixtureSceneReady; }
        private bool BroadcastWorldPacket(byte[] packet) { sent = packet; return true; }
        private static int NetworkRoomKey(IntVector2 origin) { return origin.x << 16 | origin.y & 65535; }
        private const byte DeferredFloorCustomLevel = 2;
        private void DeferNativeFloorRequest(byte kind, float delay, string custom) { }
        private FloorDescriptor DescribeNativeDestination(string custom, bool next)
        {
            fixtureDescriptions++;
            return new FloorDescriptor { scene = custom, ratSolution = new byte[] { 2, 2, 2, 2, 2, 2 } };
        }
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom) { return false; }
        private void BeginHostFloor(FloorDescriptor floor) { currentFloorDescriptor = floor; hostFloorCounter = floor.generation; }
    }
}
