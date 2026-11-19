using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name = "fixture";
        public static implicit operator bool(Object value) { return value != null; }
        public static Object Instantiate(Object value) { return new GameObject(); }
        public static void Destroy(Object value) { }
    }
    public class GameObject : Object
    {
        public Transform transform = new Transform();
        public T GetComponent<T>() where T : new() { return new T(); }
        public static GameObject Find(string name) { return new GameObject(); }
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
    }
    public class Transform { public Vector3 position; }
    public class MonoBehaviour : Component
    {
        public readonly List<IEnumerator> routines = new List<IEnumerator>();
        public object StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) routines.Add(routine); return routine; }
        public void FixtureStep()
        { foreach (IEnumerator routine in new List<IEnumerator>(routines)) if (!routine.MoveNext()) routines.Remove(routine); }
    }
    public class WaitForSeconds { public float duration; public WaitForSeconds(float seconds) { duration = seconds; } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator /(Vector2 value, float divisor) { return new Vector2(value.x / divisor, value.y / divisor); }
        public static bool operator ==(Vector2 first, Vector2 second) { return first.x == second.x && first.y == second.y; }
        public static bool operator !=(Vector2 first, Vector2 second) { return !(first == second); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static implicit operator Vector2(Vector3 value) { return value.XY(); }
        public static float Distance(Vector2 first, Vector2 second) { return (first - second).magnitude; }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() { return new Vector2(x, y); }
        public IntVector2 IntXY(VectorConversions conversion) { return XY().ToIntVector2(conversion); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.rooms[0]; }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static Color black { get { return new Color(0, 0, 0, 1); } }
    }
    public class Texture2D : Object
    {
        public int uploads, sets;
        public void SetPixels(Color[] pixels) { sets++; }
        public void Apply() { uploads++; }
    }
    public class Material
    {
        public float blend;
        public void SetFloat(string key, float amount) { blend = amount; }
    }
    public static class Time { public static float deltaTime = 0.05f, unscaledTime; }
    public static class Debug { public static void LogError(string message) { throw new Exception(message); } }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
}
public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public Vector2 ToVector2() { return new Vector2(x, y); }
    public static IntVector2 Min(IntVector2 first, IntVector2 second) { return new IntVector2(Math.Min(first.x, second.x), Math.Min(first.y, second.y)); }
    public static IntVector2 Max(IntVector2 first, IntVector2 second) { return new IntVector2(Math.Max(first.x, second.x), Math.Max(first.y, second.y)); }
    public static IntVector2 operator +(IntVector2 first, IntVector2 second) { return new IntVector2(first.x + second.x, first.y + second.y); }
    public static IntVector2 operator -(IntVector2 first, IntVector2 second) { return new IntVector2(first.x - second.x, first.y - second.y); }
    public static IntVector2 operator *(int factor, IntVector2 value) { return new IntVector2(factor * value.x, factor * value.y); }
}
public class DungeonPlaceableBehaviour : MonoBehaviour
{
    public int placeableWidth = 4, placeableHeight = 4;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
}
public class tk2dSpriteAnimator
{
    public int plays;
    public void Play() { plays++; }
    public void Play(string name) { plays++; }
    public void PlayAndDisableObject(string name) { plays++; }
    public void PlayForDuration(string name, float duration, string next) { plays++; }
    public object GetClipByName(string name) { return new object(); }
}
public class TileIndexGrid { }
public class SpeculativeRigidbody : UnityEngine.Object
{
    public PlayerController player;
    public T GetComponent<T>() where T : class { return player as T; }
}
public class CollisionData { }
public static class ResourceCache
{ public static UnityEngine.Object Acquire(string name) { return new GameObject { name = "VFX_RatDoor_DustUp" }; } }
public static class BraveTime { public static float DeltaTime { get { return Time.deltaTime; } } }
public class Consumables { public int KeyBullets, ResourcefulRatKeys; public bool InfiniteKeys; }
public class PassiveItem { public int PickupObjectId; }
public class SpecialKeyItem : PassiveItem
{
    public enum SpecialKeyType { RESOURCEFUL_RAT_LAIR }
    public SpecialKeyType keyType;
}
public class NPCCellKeyItem : Component { }
public class PlayerController : Component
{
    public Vector2 SpriteBottomCenter = new Vector2(12f, 12f), Velocity = new Vector2(1, 0);
    public bool IsGrounded = true, IsFlying, IsGhost;
    public int falls, warps;
    public GameObject OverrideDustUp;
    public Consumables carriedConsumables = new Consumables();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public List<NPCCellKeyItem> additionalItems = new List<NPCCellKeyItem>();
    public RoomHandler CurrentRoom { get; set; }
    public void WarpToPoint(Vector2 point, bool poof, bool followers)
    {
        transform.position = point;
        CurrentRoom = GameManager.Instance.Dungeon.data[point.ToIntVector2(VectorConversions.Floor)].parentRoom;
        warps++;
    }
    public void ForceFall() { falls++; }
    public void RemovePassiveItem(int id) { passiveItems.RemoveAll(item => item.PickupObjectId == id); }
}
public class Projectile { public object Owner; }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer = new PlayerController();
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public static void BroadcastRoomFsmEvent(string name, RoomHandler room) { }
}
public class GameUIRoot
{
    public static GameUIRoot Instance = new GameUIRoot();
    public void UpdatePlayerConsumables(Consumables value) { }
}
public class Minimap
{
    public static Minimap Instance = new Minimap();
    public int icons;
    public void RegisterRoomIcon(RoomHandler room, GameObject icon) { icons++; }
}
public static class DeadlyDeadlyGoopManager
{
    public const float GOOP_GRID_SIZE = 0.25f;
    public static readonly Dictionary<IntVector2, object> allGoopPositionMap = new Dictionary<IntVector2, object>();
    public static int clears, rebuilds;
    public static void ForceClearGoopsInCell(IntVector2 point) { clears++; }
    public static void ReinitializeData() { rebuilds++; }
}
public partial class InteractableLock : DungeonPlaceableBehaviour
{
    public enum InteractableLockMode { NORMAL, RESOURCEFUL_RAT, NPC_JAIL, RAT_REWARD }
    public InteractableLockMode lockMode;
    public bool IsLocked = true, IsBusted, Suppress = true;
    public bool m_lockHasSpit, m_lockHasLaughed;
    public string UnlockAnimName = "unlock", NoKeyAnimName = "no-key", IdleAnimName = "idle", SpitAnimName;
    public Action OnUnlocked;
    public void OnExitRange(PlayerController player) { }
}
public partial class ResourcefulRatMinesHiddenTrapdoor : DungeonPlaceableBehaviour
{
    public void FixtureInitialize()
    {
        m_blendTex = new Texture2D(); m_blendTexColors = new Color[4096];
        for (int pixel = 0; pixel < m_blendTexColors.Length; pixel++) m_blendTexColors[pixel] = Color.black;
        BlendMaterial = new Material(); LockBlendMaterial = new Material(); Lock = new InteractableLock();
        TargetMinecartRoom = new PrototypeDungeonRoom { Width = 60, Height = 14 };
        FirstSecretRoom = new PrototypeDungeonRoom { Width = 12, Height = 12 };
        SecondSecretRoom = new PrototypeDungeonRoom { Width = 12, Height = 12 };
        transform.position = new Vector3(10, 10, 0);
    }
    public void FixtureLate() { LateUpdate(); }
    public void FixtureFlight(PlayerController player) { HandleFlightCollider(new SpeculativeRigidbody { player = player }, null, null); }
    public Texture2D FixtureTexture { get { return m_blendTex; } }
    public Color[] FixtureColors { get { return m_blendTexColors; } }
    public RoomHandler FixtureRoom { get { return m_createdRoom; } }
    public bool FixtureDirty { get { return m_blendTexDirty; } }
    public void ActuallyMakeAllTheFacewallsLookTheSameInTheRightSpots(RoomHandler room) { room.facewallCalls++; }
}
namespace Dungeonator
{
    public enum CellType { WALL, FLOOR }
    public class PrototypeDungeonRoom
    {
        public enum RoomCategory { NORMAL, SECRET }
        public int Width, Height;
        public ExitData exitData = new ExitData();
    }
    public class ExitData { public List<object> exits = new List<object> { new object(), new object() }; }
    public class RuntimeRoomExitData
    {
        public RuntimeRoomExitData(object exit) { }
        public RuntimeRoomExitData linkedExit;
        public int additionalExitLength;
    }
    public class CellArea
    {
        public IntVector2 basePosition, dimensions;
        public PrototypeDungeonRoom prototypeRoom;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
        public List<object> instanceUsedExits = new List<object>();
        public Dictionary<object, RuntimeRoomExitData> exitToLocalDataMap = new Dictionary<object, RuntimeRoomExitData>();
        public CellArea(IntVector2 position, IntVector2 size) { basePosition = position; dimensions = size; }
    }
    public class CellData
    {
        public CellType type;
        public IntVector2 positionInTilemap;
        public CellArea parentArea;
        public RoomHandler parentRoom, nearestRoom, targetPitfallRoom;
        public bool forceAllowGoop = true, fallingPrevented = true;
        public float distanceFromNearestRoom;
        public CellData(IntVector2 position) { positionInTilemap = position; }
    }
    public class RoomHandler
    {
        public CellArea area;
        public bool PreventMinimapUpdates;
        public int facewallCalls;
        public tk2dTileMap OverrideTilemap;
        public RoomHandler parentRoom;
        public List<RoomHandler> connectedRooms = new List<RoomHandler>(), childRooms = new List<RoomHandler>();
        public Dictionary<object, RoomHandler> connectedRoomsByExit = new Dictionary<object, RoomHandler>();
        public RoomHandler(CellArea value) { area = value; }
        public void WriteRoomData(DungeonData data)
        {
            for (int horizontal = 0; horizontal < area.dimensions.x; horizontal++)
                for (int vertical = 0; vertical < area.dimensions.y; vertical++)
                    data[area.basePosition + new IntVector2(horizontal, vertical)].type = CellType.FLOOR;
        }
        public void BuildSecretRoomCover() { }
        public void PostGenerationCleanup() { }
    }
    public class DungeonData
    {
        public enum LightGenerationStyle { FORCE_COLOR, RAT_HALLWAY }
        public CellData[][] cellData;
        public List<RoomHandler> rooms = new List<RoomHandler>();
        public int Width { get { return cellData.Length; } }
        public int Height { get { return cellData[0].Length; } }
        public CellData this[IntVector2 position] { get { return cellData[position.x][position.y]; } }
        public CellData this[int horizontal, int vertical] { get { return cellData[horizontal][vertical]; } }
        public void ClearCachedCellData() { }
        public bool CheckInBoundsAndValid(IntVector2 point) { return point.x >= 0 && point.x < Width && point.y >= 0 && point.y < Height && this[point] != null; }
        public bool CheckInBoundsAndValid(int horizontal, int vertical) { return CheckInBoundsAndValid(new IntVector2(horizontal, vertical)); }
        public void GenerateLightsForRoom(object settings, RoomHandler room, Transform transform, LightGenerationStyle style) { }
    }
    public partial class Dungeon
    {
        public DungeonData data = new DungeonData();
        public object decoSettings;
        public TileIndices tileIndices = new TileIndices();
        private tk2dTileMap m_tilemap = new tk2dTileMap();
        public TK2DDungeonAssembler assembler = new TK2DDungeonAssembler();
    }
}
public class TileIndices { public object dungeonCollection; }
public class tk2dTileMap
{
    public Component renderData = new Component();
    public object Editor__SpriteCollection, partitionSizeX, partitionSizeY;
    public void ForceBuild() { }
}
public static class BraveResources { public static UnityEngine.Object Load(string name) { return new GameObject(); } }
public static class BraveUtility
{
    public static T[][] MultidimensionalArrayResize<T>(T[][] input, int oldWidth, int oldHeight, int width, int height)
    {
        T[][] output = new T[width][];
        for (int horizontal = 0; horizontal < width; horizontal++)
        {
            output[horizontal] = new T[height];
            if (horizontal < oldWidth) Array.Copy(input[horizontal], output[horizontal], Math.Min(oldHeight, height));
        }
        return output;
    }
}
public class TK2DDungeonAssembler
{
    public static void RuntimeResizeTileMap(tk2dTileMap map, int width, int height, object partitionX, object partitionY) { }
    public void BuildTileIndicesForCell(Dungeon dungeon, tk2dTileMap map, int horizontal, int vertical) { }
}
public static class RenderMeshBuilder { public static int CurrentCellXOffset, CurrentCellYOffset; }
public static class TK2DInteriorDecorator { public static void PlaceLightDecorationForCell(Dungeon dungeon, tk2dTileMap map, CellData cell, IntVector2 currentPosition) { } }
public class Pathfinder
{
    public static Pathfinder Instance = new Pathfinder();
    public void InitializeRegion(DungeonData data, IntVector2 origin, IntVector2 dimensions) { }
}
