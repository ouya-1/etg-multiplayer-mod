using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static readonly List<GameObject> Instances = new List<GameObject>();
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            GameObject created = new GameObject { name = prefab.name };
            created.transform.position = position;
            if (prefab.name == "CreepyEye_Room") created.Attach(new CreepyEyeController());
            created.Attach(new tk2dBaseSprite());
            Instances.Add(created);
            return created;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Component() { gameObject = new GameObject(); gameObject.Attach(this); }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public sealed class GameObject : Object
    {
        public readonly Transform transform;
        private readonly List<Component> components = new List<Component>();
        public GameObject() { transform = new Transform(this); }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (component is T) return component as T; return null; }
    }
    public sealed class Transform : Object
    {
        public Vector3 position, localPosition;
        public Transform parent;
        public GameObject gameObject;
        public Transform transform { get { return this; } }
        public Transform(GameObject owner) { gameObject = owner; }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return GetComponent<T>(); }
        public Transform Find(string child) { return null; }
    }
    public class MonoBehaviour : Component
    {
        public readonly List<Coroutine> routines = new List<Coroutine>();
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            Coroutine started = new Coroutine { routine = routine };
            routine.MoveNext(); routines.Add(started); return started;
        }
        public void StopCoroutine(Coroutine routine) { routines.Remove(routine); }
        public void StopCoroutine(IEnumerator routine) { routines.RemoveAll(entry => entry.routine == routine); }
    }
    public sealed class Coroutine { public IEnumerator routine; }
    public sealed class WaitForSeconds { public float duration; public WaitForSeconds(float seconds) { duration = seconds; } }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public Vector2 normalized { get { return magnitude == 0f ? new Vector2() : this / magnitude; } }
        public Vector2 WithY(float value) { return new Vector2(x, value); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float factor) { return new Vector2(value.x * factor, value.y * factor); }
        public static Vector2 operator *(float factor, Vector2 value) { return value * factor; }
        public static Vector2 operator /(Vector2 value, float factor) { return value * (1f / factor); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object other) { return other is Vector2 && this == (Vector2)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public Vector3 normalized { get { return magnitude == 0f ? new Vector3() : this * (1f / magnitude); } }
        public Vector2 XY() { return new Vector2(x, y); }
        public Vector3 Quantize(float step) { return new Vector3((float)Math.Round(x / step) * step, (float)Math.Round(y / step) * step, (float)Math.Round(z / step) * step); }
        public RoomHandler GetAbsoluteRoom() { return GameManager.Instance.Dungeon.data.RoomAt(x, y); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator *(Vector3 value, float factor) { return new Vector3(value.x * factor, value.y * factor, value.z * factor); }
        public static implicit operator Vector2(Vector3 value) { return value.XY(); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
        public static bool operator ==(Vector3 left, Vector3 right) { return left.x == right.x && left.y == right.y && left.z == right.z; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public struct Bounds { public Vector3 extents; }
    public static class Time { public static float unscaledTime; }
    public static class Application { public static bool isPlaying = true; }
    public static class Mathf
    {
        public static int Max(int first, int second) { return Math.Max(first, second); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Lerp(float first, float second, float amount) { return first + (second - first) * Math.Max(0f, Math.Min(1f, amount)); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
    }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
    public static IntVector2 operator +(IntVector2 left, IntVector2 right) { return new IntVector2(left.x + right.x, left.y + right.y); }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
namespace Dungeonator
{
    public enum CellType { FLOOR, WALL }
    public enum DiagonalWallType { NONE }
    public sealed class CellData
    {
        public IntVector2 position;
        public CellType type;
        public CellArea parentArea;
        public RoomHandler parentRoom, nearestRoom;
        public CellData(IntVector2 point, CellType cellType) { position = point; type = cellType; }
    }
    public sealed class CellArea
    {
        public IntVector2 basePosition, dimensions;
        public bool IsProceduralRoom;
        public CellArea(IntVector2 origin, IntVector2 size) { basePosition = origin; dimensions = size; }
    }
    public sealed class DungeonData
    {
        public enum LightGenerationStyle { FORCE_COLOR }
        public CellData[][] cellData;
        public int Width { get { return cellData.Length; } }
        public int Height { get { return cellData[0].Length; } }
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();
        public CellData this[int horizontal, int vertical] { get { return cellData[horizontal][vertical]; } }
        public CellData this[IntVector2 position] { get { return this[position.x, position.y]; } }
        public int clearedCaches;
        public DungeonData(int width, int height) { cellData = BraveUtility.MultidimensionalArrayResize<CellData>(null, 0, 0, width, height); }
        public void ClearCachedCellData() { clearedCaches++; }
        public bool CheckInBoundsAndValid(int horizontal, int vertical)
        { return horizontal >= 0 && vertical >= 0 && horizontal < Width && vertical < Height && cellData[horizontal][vertical] != null; }
        public bool CheckInBoundsAndValid(IntVector2 position) { return CheckInBoundsAndValid(position.x, position.y); }
        public RoomHandler RoomAt(float horizontal, float vertical)
        { return CheckInBoundsAndValid((int)horizontal, (int)vertical) ? this[(int)horizontal, (int)vertical].parentRoom : null; }
    }
    public sealed class RoomHandler
    {
        public CellArea area;
        public Transform hierarchyParent = new GameObject().transform;
        public bool CompletelyPreventLeaving, TeleportersActive;
        public int stamped;
        public readonly List<TeleporterController> teleporters = new List<TeleporterController>();
        private readonly HashSet<Chest> chests = new HashSet<Chest>();
        public event Action<PlayerController> Entered;
        public RoomHandler(CellArea shape) { area = shape; }
        public void Enter(PlayerController player) { if (Entered != null) Entered(player); }
        public void RuntimeStampCellComplex(int horizontal, int vertical, CellType type, DiagonalWallType diagonal) { stamped++; }
        public bool IsRegistered(Chest chest) { return chests.Contains(chest); }
        public void RegisterInteractable(Chest chest) { chests.Add(chest); }
        public void DeregisterInteractable(Chest chest) { chests.Remove(chest); }
        public List<T> GetComponentsInRoom<T>() where T : class { return teleporters.ConvertAll(value => value as T); }
    }
    public sealed class PrototypeDungeonRoom { public int Width = 8, Height = 7; }
    public partial class Dungeon : MonoBehaviour
    {
        public DungeonData data = new DungeonData(64, 64);
        public int legacyCreates;
        public RoomHandler RuntimeDuplicateChunk(IntVector2 origin, IntVector2 size, int offset, RoomHandler source, bool flag)
        { return LegacyRoom(size); }
        public RoomHandler AddRuntimeRoom(PrototypeDungeonRoom prototype, Action<RoomHandler> callback = null,
            DungeonData.LightGenerationStyle light = DungeonData.LightGenerationStyle.FORCE_COLOR)
        { return LegacyRoom(new IntVector2(prototype.Width, prototype.Height)); }
        private RoomHandler LegacyRoom(IntVector2 size)
        {
            legacyCreates++;
            IntVector2 origin = new IntVector2(data.Width + 6, 6);
            EtgMultiplayer.EtgMultiplayerPlugin.DrillInitializeDestination(ref origin, origin.x, origin.y);
            data.cellData = EtgMultiplayer.EtgMultiplayerPlugin.DrillResizeCells(data.cellData, data.Width, data.Height,
                origin.x + size.x + 6, Math.Max(data.Height, origin.y + size.y + 6));
            RoomHandler room = new RoomHandler(new CellArea(origin, size)); data.rooms.Add(room); return room;
        }
    }
    public static class PathBlocker { public static void BlockRigidbody(SpeculativeRigidbody body, bool flag) { } }
}
public static class BraveUtility
{
    public static T[][] MultidimensionalArrayResize<T>(T[][] cells, int oldWidth, int oldHeight, int newWidth, int newHeight)
    {
        T[][] result = new T[newWidth][];
        for (int horizontal = 0; horizontal < newWidth; horizontal++)
        {
            result[horizontal] = new T[newHeight];
            if (cells != null && horizontal < oldWidth)
                Array.Copy(cells[horizontal], result[horizontal], Math.Min(oldHeight, newHeight));
        }
        return result;
    }
}
public static class BraveResources
{
    public static object Load(string path)
    {
        if (path != "Global Prefabs/CreepyEye_Room") throw new InvalidOperationException("Unexpected fixture resource " + path);
        return new GameObject { name = "CreepyEye_Room" };
    }
}
public static class DeadlyDeadlyGoopManager { public static int resets; public static void ReinitializeData() { resets++; } }
namespace Pathfinding
{
    public sealed class Pathfinder
    {
        public static Pathfinder Instance = new Pathfinder();
        public int calls;
        public IntVector2 origin, dimensions;
        public void InitializeRegion(DungeonData data, IntVector2 point, IntVector2 size) { calls++; origin = point; dimensions = size; }
    }
}
public class tk2dBaseSprite : Component
{
    public Vector2 WorldCenter, WorldBottomLeft;
    public float HeightOffGround;
    public int depthUpdates;
    public float extent = 4f;
    public Bounds GetBounds() { return new Bounds { extents = new Vector3(extent, extent, 0f) }; }
    public void UpdateZDepth() { depthUpdates++; }
}
public sealed class tk2dSprite : tk2dBaseSprite { }
public sealed class CreepyEyeLayer { public Transform xform; public tk2dSprite sprite; }
public partial class CreepyEyeController : MonoBehaviour
{
    public void FixtureStart() { Start(); }
    public void FixtureLateUpdate() { LateUpdate(); }
}
public sealed class TeleporterController : Component { }
public sealed class Minimap
{
    public static Minimap Instance = new Minimap();
    public readonly List<RoomHandler> roomsContainingTeleporters = new List<RoomHandler>();
}
public sealed class PlayerController : Component
{
    public RoomHandler CurrentRoom;
    public Vector2 CenterPosition;
    public Vector3 SpriteDimensions = new Vector3(2f, 3f, 0f);
    public int warps, teleports, reunites;
    public bool defaultVfx;
    public PlayerConsumables carriedConsumables = new PlayerConsumables();
    public HealthHaver healthHaver = new HealthHaver();
    public Action afterWarp;
    public void WarpToPoint(Vector2 point, bool effects = false, bool followers = true)
    { warps++; transform.position = point; CurrentRoom = transform.position.GetAbsoluteRoom(); if (afterWarp != null) afterWarp(); }
    public void TeleportToPoint(Vector2 point, bool useDefaultTeleportVFX)
    { teleports++; defaultVfx = useDefaultTeleportVFX; transform.position = point; }
    public void ReuniteWithOtherPlayer(PlayerController player) { reunites++; }
}
public enum VectorConversions { Floor }
public sealed class PlayerConsumables { public int Currency = 37; }
public sealed class HealthHaver
{
    public float Armor;
    public bool IsDead;
    public float GetCurrentHealth() { return 3f; }
    public float GetMaxHealth() { return 3f; }
}
public static class SaveManager { public static int CurrentSaveSlot; }
public sealed class GameManager : Component
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
    public GameType CurrentGameType;
    public PlayerController PrimaryPlayer = new PlayerController(), SecondaryPlayer = new PlayerController();
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController GetOtherPlayer(PlayerController player) { return SecondaryPlayer; }
}
public enum GungeonFlags { ITEMSPECIFIC_YELLOW_CHAMBER }
public sealed class GameStatsManager
{
    public static GameStatsManager Instance = new GameStatsManager();
    public bool yellowChamber;
    public void SetFlag(GungeonFlags flag, bool value) { yellowChamber = value; }
}
public partial class TeleporterPrototypeItem : MonoBehaviour
{
    public IEnumerator FixtureEyeWarp(PlayerController player) { return HandleCreepyEyeWarp(player); }
}
public sealed class SpeculativeRigidbody { public void Reinitialize() { } }
public sealed class MajorBreakable { public bool TemporarilyInvulnerable; }
public sealed class Chest : Component
{
    public bool IsLocked, PreventFuse;
    public int id, unlocks;
    public MajorBreakable majorBreakable = new MajorBreakable();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public void ForceUnlock() { unlocks++; IsLocked = false; }
    public void ForceKillFuse() { }
}
public sealed class PaydayDrillItem : MonoBehaviour
{
    private string[] c_rewardRoomObjects = new string[0];
    private Vector3 m_baseChestOffset, m_largeChestOffset;
    public PrototypeDungeonRoom GenericFallbackCombatRoom = new PrototypeDungeonRoom();
    public GameObject DrillVFXPrefab = new GameObject();
    public DrillPoofPool DisappearDrillPoof = new DrillPoofPool();
    public int expands, shrinks;
    private void ExpandRoom(RoomHandler room) { expands++; }
    private void ShrinkRoom(RoomHandler room) { shrinks++; }
    private void MoveObjectBetweenRooms(Transform item, RoomHandler from, RoomHandler to) { }
}
public sealed class DrillPoofPool { public void SpawnAtPosition(Vector2 point, float elapsed, object first, object second, object third, float scale) { } }
public static class PickupObjectDatabase
{
    public static PaydayDrillItem drill = new PaydayDrillItem();
    public static object GetById(int id) { return drill; }
}
public static class StaticReferenceManager { public static readonly List<Chest> AllChests = new List<Chest>(); }
public static class SpawnManager
{
    public static GameObject SpawnVFX(GameObject prefab, Vector3 point, Quaternion rotation) { return UnityEngine.Object.Instantiate(prefab, point, rotation); }
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
