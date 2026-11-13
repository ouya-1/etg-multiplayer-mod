using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x;
        public float y;

        public Vector2(float x, float y)
        {
            this.x = x;
            this.y = y;
        }

        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 up { get { return new Vector2(0f, 1f); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }

        public static float Distance(Vector2 first, Vector2 second)
        {
            float dx = first.x - second.x;
            float dy = first.y - second.y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static Vector2 operator +(Vector2 left, Vector2 right)
        {
            return new Vector2(left.x + right.x, left.y + right.y);
        }

        public static Vector2 operator -(Vector2 left, Vector2 right)
        {
            return new Vector2(left.x - right.x, left.y - right.y);
        }

        public static bool operator ==(Vector2 left, Vector2 right)
        {
            return left.x == right.x && left.y == right.y;
        }

        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }

        public override bool Equals(object value)
        {
            return value is Vector2 && this == (Vector2)value;
        }

        public override int GetHashCode()
        {
            return x.GetHashCode() ^ y.GetHashCode();
        }
    }

    public struct Vector3
    {
        public float x;
        public float y;
        public float z;
        public Dungeonator.RoomHandler AbsoluteRoom;

        public Vector3(float x, float y, float z)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            AbsoluteRoom = null;
        }

        public Vector3(float x, float y, float z, Dungeonator.RoomHandler room)
        {
            this.x = x;
            this.y = y;
            this.z = z;
            AbsoluteRoom = room;
        }

        public Dungeonator.RoomHandler GetAbsoluteRoom() { return AbsoluteRoom; }

        public static bool operator ==(Vector3 left, Vector3 right)
        {
            return left.x == right.x && left.y == right.y && left.z == right.z;
        }

        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }

        public static Vector3 operator +(Vector3 left, Vector3 right)
        {
            return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z);
        }

        public static implicit operator Vector2(Vector3 value)
        {
            return new Vector2(value.x, value.y);
        }

        public static implicit operator Vector3(Vector2 value)
        {
            return new Vector3(value.x, value.y, 0f);
        }

        public override bool Equals(object value)
        {
            return value is Vector3 && this == (Vector3)value;
        }

        public override int GetHashCode()
        {
            return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode();
        }
    }

    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
    }

    public struct Color
    {
        public float r;
        public float g;
        public float b;
        public float a;

        public static Color white { get { return new Color { r = 1f, g = 1f, b = 1f, a = 1f }; } }
    }

    public static class Mathf
    {
        public static float Max(float first, float second)
        {
            return first > second ? first : second;
        }
    }

    public class Object
    {
        public static int InstantiateCalls;
        public static int DestroyCalls;
        public static Object LastInstantiated;
        public static readonly List<Object> DestroyRecords = new List<Object>();

        public string name;
        public bool Destroyed;

        public static T Instantiate<T>(T original) where T : Object
        {
            InstantiateCalls++;
            T clone = (T)Activator.CreateInstance(typeof(T));
            clone.name = original == null ? null : original.name + "(Clone)";
            PaydayDrillItem sourceDrill = original as PaydayDrillItem;
            PaydayDrillItem cloneDrill = clone as PaydayDrillItem;
            if (sourceDrill != null && cloneDrill != null) cloneDrill.CopyForInstantiate(sourceDrill);
            LastInstantiated = clone;
            return clone;
        }

        public static GameObject Instantiate(GameObject original, Vector3 position, Quaternion rotation)
        {
            InstantiateCalls++;
            LastInstantiated = original;
            return original;
        }

        public static void Destroy(Object value)
        {
            DestroyCalls++;
            if (value == null) return;
            value.Destroyed = true;
            DestroyRecords.Add(value);
        }
    }

    public sealed class Renderer : Object
    {
        public bool enabled = true;
    }

    public sealed class GameObject : Object
    {
        private readonly List<object> components = new List<object>();

        public bool active;
        public int SetActiveCalls;

        public void SetActive(bool value)
        {
            SetActiveCalls++;
            active = value;
        }

        public void AddComponent(object component)
        {
            components.Add(component);
            ((Component)component).gameObject = this;
        }

        public T GetComponent<T>() where T : class
        {
            foreach (object component in components)
                if (component is T) return (T)component;
            return null;
        }
    }

    public sealed class Coroutine : Object
    {
        public IEnumerator Routine;
        public bool Root;
        public readonly List<IEnumerator> ChildCoroutines = new List<IEnumerator>();
    }

    public class MonoBehaviour : Component
    {
        public virtual Coroutine StartCoroutine(IEnumerator routine)
        {
            return new Coroutine { Routine = routine };
        }

        public virtual void StopCoroutine(IEnumerator routine)
        {
        }

        public virtual void StopCoroutine(Coroutine routine)
        {
        }
    }

    public sealed class Transform
    {
        private Vector3 currentPosition;
        private readonly List<Transform> children = new List<Transform>();

        public string name;
        public Transform parent;

        public Vector3 position
        {
            get { return currentPosition; }
            set { currentPosition = value; }
        }

        public Transform Find(string childName)
        {
            foreach (Transform child in children)
                if (child.name == childName) return child;
            return null;
        }

        public void AddChild(Transform child)
        {
            child.parent = this;
            children.Add(child);
        }
    }

    public class Component : Object
    {
        public Transform transform = new Transform();
        public GameObject gameObject;
        public int Identity;
        public bool enabled = true;
        public readonly List<Renderer> renderers = new List<Renderer>();

        public Component()
        {
            gameObject = new GameObject();
            gameObject.AddComponent(this);
        }

        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            if (typeof(T) == typeof(Renderer) && !typeof(T).IsValueType)
                return (T[])(object)renderers.ToArray();
            return new T[0];
        }
    }

    public sealed class Pixelator
    {
        public static Pixelator Instance = new Pixelator();
        public int FadeCalls;
        public float LastDuration;
        public Color LastColor;
        public bool LastReverse;
        public float LastHold;

        public void FadeToColor(float duration, Color color, bool reverse, float hold)
        {
            FadeCalls++;
            LastDuration = duration;
            LastColor = color;
            LastReverse = reverse;
            LastHold = hold;
        }
    }

    public sealed class CameraController
    {
        public Vector3 OverridePosition;
        public bool ManualControl;
        public int SetManualControlCalls;
        public bool LastLerp;

        public void SetManualControl(bool manual, bool lerp = true)
        {
            SetManualControlCalls++;
            ManualControl = manual;
            LastLerp = lerp;
        }
    }

    public static class AkSoundEngine
    {
        public static readonly List<string> Events = new List<string>();
        public static readonly List<GameObject> Targets = new List<GameObject>();

        public static uint PostEvent(string name, GameObject target)
        {
            Events.Add(name);
            Targets.Add(target);
            return (uint)Events.Count;
        }
    }
}

namespace Dungeonator
{
    public interface IPlayerInteractable
    {
        void OnExitRange();
    }

    public static class PathBlocker
    {
        public static int Calls;
        public static SpeculativeRigidbody LastRigidbody;
        public static bool LastBlockGoopsToo;

        public static void BlockRigidbody(SpeculativeRigidbody body, bool blockGoopsToo)
        {
            Calls++;
            LastRigidbody = body;
            LastBlockGoopsToo = blockGoopsToo;
        }

        public static void Reset()
        {
            Calls = 0;
            LastRigidbody = null;
            LastBlockGoopsToo = false;
        }
    }
}

public sealed class MajorBreakable
{
    public bool TemporarilyInvulnerable;
}

public sealed class SpeculativeRigidbody
{
    public bool enabled = true;
    public UnityEngine.Vector2 UnitCenter;
    public int ReinitializeCalls;
    public void Reinitialize() { ReinitializeCalls++; }
}

public sealed class tk2dBaseSprite : UnityEngine.Component
{
    public float HeightOffGround;
    public UnityEngine.Vector2 WorldBottomLeft;
    public int UpdateZDepthCalls;
    public void UpdateZDepth() { UpdateZDepthCalls++; }
}

public sealed class Chest : UnityEngine.Component, Dungeonator.IPlayerInteractable
{
    private bool isLocked;

    public bool PreventFuse;
    public int ForceUnlockCalls;
    public int ForceKillFuseCalls;
    public int OpenCalls;
    public int DoEffectCalls;
    public int OnExitRangeCalls;
    public int InteractCalls;
    public int LockVisualChanges;
    public bool IsMimic;
    public Dungeonator.RoomHandler AbsoluteParentRoom;
    public MajorBreakable majorBreakable = new MajorBreakable();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();

    public bool IsLocked
    {
        get { return isLocked; }
        set
        {
            if (isLocked == value) return;
            isLocked = value;
            LockVisualChanges++;
        }
    }

    public void ForceUnlock()
    {
        ForceUnlockCalls++;
        IsLocked = false;
    }

    public void ForceKillFuse() { ForceKillFuseCalls++; }
    public void Open() { OpenCalls++; }
    public void DoEffect() { DoEffectCalls++; }
    public void OnExitRange() { OnExitRangeCalls++; }
    public void Interact(Dungeonator.PlayerController user) { InteractCalls++; }

    public Dungeonator.RoomHandler GetAbsoluteParentRoom()
    {
        return AbsoluteParentRoom ?? transform.position.GetAbsoluteRoom();
    }
}

public static class StaticReferenceManager
{
    public static readonly List<Chest> AllChests = new List<Chest>();
}

namespace Pathfinding
{
    public sealed class Pathfinder
    {
        public static Pathfinder Instance = new Pathfinder();
        public int InitializeCalls;
        public DungeonData LastData;
        public IntVector2 LastOrigin;
        public IntVector2 LastDimensions;

        public void InitializeRegion(DungeonData data, IntVector2 origin, IntVector2 dimensions)
        {
            InitializeCalls++;
            LastData = data;
            LastOrigin = origin;
            LastDimensions = dimensions;
        }
    }
}

namespace HarmonyLib
{
    public sealed class HarmonyMethod
    {
        public readonly Type Type;
        public readonly string Name;
        public HarmonyMethod(Type type, string name) { Type = type; Name = name; }
    }

    public sealed class Harmony
    {
        public int PatchCalls;
        public readonly List<string> Patched = new List<string>();
        public readonly List<string> PatchedPrefixes = new List<string>();
        public void Patch(MethodInfo original, HarmonyMethod prefix = null,
            HarmonyMethod postfix = null, HarmonyMethod transpiler = null,
            HarmonyMethod finalizer = null)
        {
            if (original == null) throw new ArgumentNullException("original");
            PatchCalls++;
            Patched.Add(original.DeclaringType.Name + "." + original.Name);
            if (prefix != null)
                PatchedPrefixes.Add(original.DeclaringType.Name + "." + original.Name
                    + "<-" + prefix.Type.Name + "." + prefix.Name);
        }
    }

    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters = null)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                MethodInfo found = null;
                MethodInfo[] methods = current.GetMethods(BindingFlags.DeclaredOnly
                    | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static);
                foreach (MethodInfo method in methods)
                {
                    if (method.Name != name) continue;
                    if (parameters != null && !Same(method.GetParameters(), parameters)) continue;
                    if (found != null) throw new MissingMethodException(type.FullName, name);
                    found = method;
                }
                if (found != null) return found;
            }
            throw new MissingMethodException(type.FullName, name);
        }

        public static ConstructorInfo Constructor(Type type, Type[] parameters)
        {
            ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.Instance);
            ConstructorInfo found = null;
            foreach (ConstructorInfo constructor in constructors)
            {
                if (!Same(constructor.GetParameters(), parameters)) continue;
                if (found != null) throw new MissingMethodException(type.FullName, ".ctor");
                found = constructor;
            }
            if (found == null) throw new MissingMethodException(type.FullName, ".ctor");
            return found;
        }

        public static FieldInfo Field(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(name, BindingFlags.DeclaredOnly
                    | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
                    | BindingFlags.Static);
                if (field != null) return field;
            }
            throw new MissingFieldException(type.FullName, name);
        }

        private static bool Same(ParameterInfo[] actual, Type[] expected)
        {
            if (actual.Length != expected.Length) return false;
            for (int i = 0; i < actual.Length; i++)
                if (actual[i].ParameterType != expected[i]) return false;
            return true;
        }
    }

    public sealed class CodeInstruction
    {
        public OpCode opcode;
        public object operand;

        public CodeInstruction(OpCode opcode, object operand = null)
        {
            this.opcode = opcode;
            this.operand = operand;
        }

        public CodeInstruction(CodeInstruction original)
        {
            opcode = original.opcode;
            operand = original.operand;
        }
    }
}

public struct IntVector2
{
    public int x;
    public int y;

    public IntVector2(int x, int y)
    {
        this.x = x;
        this.y = y;
    }

    public UnityEngine.Vector2 ToVector2()
    {
        return new UnityEngine.Vector2(x, y);
    }

    public UnityEngine.Vector3 ToVector3()
    {
        return new UnityEngine.Vector3(x, y, 0f);
    }
}

public sealed class CellData
{
    public object Tag;
}

public static class BraveUtility
{
    public static T[][] MultidimensionalArrayResize<T>(T[][] cells, int oldWidth, int oldHeight,
        int newWidth, int newHeight)
    {
        T[][] result = new T[newWidth][];
        for (int x = 0; x < newWidth; x++)
        {
            result[x] = new T[newHeight];
            for (int y = 0; y < newHeight; y++)
            {
                if (cells != null && x < oldWidth && x < cells.Length
                    && cells[x] != null && y < oldHeight && y < cells[x].Length)
                    result[x][y] = cells[x][y];
            }
        }
        return result;
    }
}

public sealed class DrillPoofPool
{
    public int SpawnCalls;
    public UnityEngine.Vector2 LastPosition;
    public float LastElapsed;
    public float LastScale;

    public void SpawnAtPosition(UnityEngine.Vector2 position, float elapsed, object first,
        object second, object third, float scale)
    {
        SpawnCalls++;
        LastPosition = position;
        LastElapsed = elapsed;
        LastScale = scale;
    }
}

public static class SpawnManager
{
    public static int SpawnVfxCalls;
    public static UnityEngine.GameObject LastPrefab;
    public static UnityEngine.Vector3 LastPosition;
    public static Quaternion LastRotation;
    public static tk2dBaseSprite LastSprite;

    public static UnityEngine.GameObject SpawnVFX(UnityEngine.GameObject prefab,
        UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
    {
        SpawnVfxCalls++;
        LastPrefab = prefab;
        LastPosition = position;
        LastRotation = rotation;
        UnityEngine.GameObject result = new UnityEngine.GameObject();
        LastSprite = new tk2dBaseSprite();
        result.AddComponent(LastSprite);
        return result;
    }
}

namespace Dungeonator
{
    public sealed class PrototypeDungeonRoom
    {
        public enum RoomCategory
        {
            NORMAL,
            REWARD,
            BOSS
        }

        public int Width;
        public int Height;
    }

    public sealed class CellArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
        public PrototypeDungeonRoom prototypeRoom;
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    }

    public sealed class RoomHandler
    {
        private readonly HashSet<IPlayerInteractable> interactableObjects =
            new HashSet<IPlayerInteractable>();

        public CellArea area = new CellArea();
        public bool CompletelyPreventLeaving;
        public UnityEngine.Transform hierarchyParent = new UnityEngine.Transform();
        public IntVector2 Epicenter;
        public readonly List<IntVector2> Cells = new List<IntVector2>();
        public readonly List<IntVector2> CellsWithoutExits = new List<IntVector2>();
        public readonly HashSet<IntVector2> RawCells = new HashSet<IntVector2>();
        public IPlayerInteractable NearestInteractable;
        public int RegisterCalls;
        public int DeregisterCalls;
        public int OnExitRangeCalls;

        public IPlayerInteractable GetNearestInteractable(UnityEngine.Vector2 point, float maximumDistance,
            PlayerController player)
        {
            return NearestInteractable;
        }

        public void RegisterInteractable(IPlayerInteractable value)
        {
            if (interactableObjects.Add(value)) RegisterCalls++;
        }

        public void DeregisterInteractable(IPlayerInteractable value)
        {
            if (!interactableObjects.Remove(value)) return;
            DeregisterCalls++;
            OnExitRangeCalls++;
            value.OnExitRange();
        }

        public bool IsRegistered(IPlayerInteractable value)
        {
            return interactableObjects.Contains(value);
        }
    }

    public sealed class DungeonData
    {
        public enum LightGenerationStyle { Default }

        public int Width;
        public int Height;
        public CellData[][] cellData;
        public readonly List<RoomHandler> rooms = new List<RoomHandler>();

        public DungeonData() : this(64, 64) { }

        public DungeonData(int width, int height)
        {
            Width = width;
            Height = height;
            cellData = new CellData[width][];
            for (int x = 0; x < width; x++)
            {
                cellData[x] = new CellData[height];
                for (int y = 0; y < height; y++) cellData[x][y] = new CellData();
            }
        }
    }

    public sealed class Dungeon : UnityEngine.MonoBehaviour
    {
        public DungeonData data;
        public int RuntimeDuplicateCalls;
        public int AddRuntimeRoomCalls;
        public int StartCoroutineCalls;
        public int StopCoroutineCalls;
        public int TilemapChanges;
        public IntVector2 LastDuplicateSourceOrigin;
        public IntVector2 LastDuplicateDimensions;
        public IntVector2 LastFallbackTargetOrigin;
        public RoomHandler LastRoom;
        public readonly List<IEnumerator> Coroutines = new List<IEnumerator>();
        public readonly List<IEnumerator> StoppedCoroutines = new List<IEnumerator>();
        public readonly List<Coroutine> StartedCoroutines = new List<Coroutine>();

        public Dungeon() { data = new DungeonData(); }
        public Dungeon(DungeonData data) { this.data = data; }

        public RoomHandler RuntimeDuplicateChunk(IntVector2 sourceOrigin, IntVector2 dimensions,
            int offset, RoomHandler source, bool flag)
        {
            RuntimeDuplicateCalls++;
            LastDuplicateSourceOrigin = sourceOrigin;
            LastDuplicateDimensions = dimensions;
            Tuple<int, int> target = Target(data.Width + 3, 3);
            return CreateRoom(target.Item1, target.Item2, dimensions.x, dimensions.y);
        }

        public RoomHandler AddRuntimeRoom(PrototypeDungeonRoom prototype,
            Action<RoomHandler> callback = null,
            DungeonData.LightGenerationStyle light = DungeonData.LightGenerationStyle.Default)
        {
            AddRuntimeRoomCalls++;
            IntVector2 native = new IntVector2(data.Width + 6, 6);
            Tuple<int, int> target = Target(native.x, native.y);
            LastFallbackTargetOrigin = new IntVector2(target.Item1, target.Item2);
            RoomHandler room = CreateRoom(target.Item1, target.Item2, prototype.Width, prototype.Height);
            if (callback != null) callback(room);
            return room;
        }

        public override Coroutine StartCoroutine(IEnumerator routine)
        {
            StartCoroutineCalls++;
            Coroutines.Add(routine);
            Coroutine started = new Coroutine { Routine = routine, Root = false };
            StartedCoroutines.Add(started);
            return started;
        }

        public override void StopCoroutine(IEnumerator routine)
        {
            StopCoroutineCalls++;
            StoppedCoroutines.Add(routine);
        }

        private static Tuple<int, int> Target(int x, int y)
        {
            IntVector2 target = new IntVector2(x, y);
            EtgMultiplayer.EtgMultiplayerPlugin.DrillInitializeDestination(ref target, x, y);
            return Tuple.Create(target.x, target.y);
        }

        private RoomHandler CreateRoom(int x, int y, int width, int height)
        {
            int requiredWidth = Math.Max(data.Width, x + width);
            int requiredHeight = Math.Max(data.Height, y + height);
            if (requiredWidth > data.Width || requiredHeight > data.Height)
            {
                data.cellData = BraveUtility.MultidimensionalArrayResize(data.cellData,
                    data.Width, data.Height, requiredWidth, requiredHeight);
                data.Width = requiredWidth;
                data.Height = requiredHeight;
            }
            for (int ix = x; ix < x + width; ix++)
                for (int iy = y; iy < y + height; iy++)
                    data.cellData[ix][iy] = new CellData();

            RoomHandler room = new RoomHandler();
            room.area.basePosition = new IntVector2(x, y);
            room.area.dimensions = new IntVector2(width, height);
            for (int ix = 0; ix < width; ix++)
                for (int iy = 0; iy < height; iy++)
                {
                    IntVector2 cell = new IntVector2(x + ix, y + iy);
                    room.Cells.Add(cell);
                    room.CellsWithoutExits.Add(cell);
                    room.RawCells.Add(cell);
                }
            data.rooms.Add(room);
            LastRoom = room;
            TilemapChanges++;
            return room;
        }
    }

    public sealed class PlayerController : UnityEngine.Component
    {
        public RoomHandler CurrentRoom;
        public UnityEngine.Vector2 CenterPosition;
        public int Health = 3;
        public int MaxHealth = 3;
        public int WarpCalls;
        public int WarpFollowersCalls;
        public int WarpCompanionsCalls;
        public bool LastWarpPoof;
        public bool LastWarpFollowers;
        public readonly List<UnityEngine.Vector2> WarpPositions = new List<UnityEngine.Vector2>();
        public readonly List<string> InputOverrides = new List<string>();
        public readonly List<string> ClearedInputOverrides = new List<string>();

        public void WarpToPoint(UnityEngine.Vector2 point, bool unused = false, bool unused2 = true)
        {
            WarpCalls++;
            LastWarpPoof = unused;
            LastWarpFollowers = unused2;
            WarpPositions.Add(point);
            CenterPosition = point;
            transform.position = new UnityEngine.Vector3(point.x, point.y, 0f);
        }

        public void WarpFollowersToPlayer(bool unused = true)
        {
            WarpFollowersCalls++;
        }

        public void WarpCompanionsToPlayer(bool unused = true)
        {
            WarpCompanionsCalls++;
        }

        public void SetInputOverride(string reason)
        {
            InputOverrides.Add(reason);
        }

        public void ClearInputOverride(string reason)
        {
            ClearedInputOverrides.Add(reason);
        }
    }

    public sealed class GameManager : UnityEngine.Component
    {
        public enum GameType
        {
            SINGLE_PLAYER,
            COOP_2_PLAYER
        }

        public static GameManager Instance = new GameManager();
        public Dungeon Dungeon = new Dungeon();
        public PlayerController PrimaryPlayer { get; set; }
        public PlayerController BestActivePlayer { get; set; }
        public PlayerController[] AllPlayers { get; set; }
        public CameraController MainCameraController { get; set; }
        public GameType CurrentGameType { get; set; }
        public bool IsLoadingLevel;

        public GameManager()
        {
            gameObject = new UnityEngine.GameObject();
            PrimaryPlayer = new PlayerController();
            BestActivePlayer = PrimaryPlayer;
            AllPlayers = new PlayerController[] { PrimaryPlayer };
            MainCameraController = new CameraController();
        }
    }
}

public sealed class MoveObjectCall
{
    public UnityEngine.Transform Object;
    public Dungeonator.RoomHandler From;
    public Dungeonator.RoomHandler To;
}

public class PlayerItem : UnityEngine.Component
{
}

public class PaydayDrillItem : PlayerItem
{
    private readonly string[] c_rewardRoomObjects = new string[] {
        "Gungeon_Treasure_Dais(Clone)", "GodRay_Placeable(Clone)"
    };

    private bool m_inEffect;
    private UnityEngine.Vector3 m_baseChestOffset;
    private UnityEngine.Vector3 m_largeChestOffset;

    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public UnityEngine.GameObject DrillVFXPrefab;
    public DrillPoofPool DisappearDrillPoof = new DrillPoofPool();
    public int ExpandCalls;
    public int ShrinkCalls;
    public int PresentationRandomCalls;
    public int EnemyWaveCalls;
    public int DoEffectCalls;
    public readonly List<MoveObjectCall> MoveObjectCalls = new List<MoveObjectCall>();

    public void CopyForInstantiate(PaydayDrillItem source)
    {
        m_baseChestOffset = source.m_baseChestOffset;
        m_largeChestOffset = source.m_largeChestOffset;
        DrillVFXPrefab = source.DrillVFXPrefab;
        DisappearDrillPoof = source.DisappearDrillPoof;
        renderers.AddRange(source.renderers);
        enabled = source.enabled;
    }

    public PrototypeDungeonRoom GenericFallbackCombatRoom
    {
        get { return new PrototypeDungeonRoom { Width = 24, Height = 18 }; }
    }

    protected IEnumerator HandleTransitionToFallbackCombatRoom(RoomHandler sourceRoom, Chest sourceChest)
    {
        yield break;
    }

    protected IEnumerator HandleSeamlessTransitionToCombatRoom(RoomHandler sourceRoom, Chest sourceChest)
    {
        yield break;
    }

    public void DoEffect()
    {
        DoEffectCalls++;
    }

    public bool CanBeUsed(Dungeonator.PlayerController user)
    {
        return true;
    }

    private void MoveObjectBetweenRooms(UnityEngine.Transform foundObject,
        RoomHandler fromRoom, RoomHandler toRoom)
    {
        MoveObjectCalls.Add(new MoveObjectCall { Object = foundObject, From = fromRoom, To = toRoom });
    }

    private void ExpandRoom(RoomHandler room)
    {
        ExpandCalls++;
        PresentationRandomCalls += new Random(17).Next(1, 4);
        room.RawCells.Add(new IntVector2(room.area.dimensions.x, 0));
    }

    private void ShrinkRoom(RoomHandler room)
    {
        ShrinkCalls++;
        PresentationRandomCalls += new Random(23).Next(1, 4);
        if (room.RawCells.Count > 0)
        {
            IntVector2 last = default(IntVector2);
            foreach (IntVector2 cell in room.RawCells) last = cell;
            room.RawCells.Remove(last);
        }
    }
}

namespace Dungeonator
{
    public static class PickupObjectDatabase
    {
        public static PaydayDrillItem Drill = new PaydayDrillItem();
        public static object GetById(int id) { return Drill; }
    }
}

namespace EtgMultiplayer
{
    public enum SendResult
    {
        Sent = 0,
        Dropped = 1,
        Failed = 2,
        BufferConsumed = 3,
        WouldBlock = 4,
        NotConnected = 5,
        InvalidPacket = 6
    }

    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;

        public PeerHandle(int id)
        {
            this.id = id;
        }

        public bool Equals(PeerHandle other)
        {
            return id == other.id;
        }

        public override bool Equals(object value)
        {
            return value is PeerHandle && Equals((PeerHandle)value);
        }

        public override int GetHashCode()
        {
            return id;
        }

        public override string ToString()
        {
            return "fake-peer-" + id;
        }
    }

    public sealed class Peer
    {
        public int assignedSlot;
        public Guid participantId;
        public UnityEngine.Vector3 netPos;
        public Dungeonator.RoomHandler Room;
        public PeerHandle handle;
        public int loadedFloor;
        public bool hasPos;
        public bool recoveryRequired;
        public float lastRx;
        public int drillRoomReplayCursor;
        public int drillRoomAcknowledgedCursor;
        public float drillRoomRetryAt;
        public uint drillRoomReplayCut;
        public bool drillRoomReplayStarted;
    }

    public sealed class FakePeerSend
    {
        public PeerHandle Peer;
        public byte[] Packet;
        public SendResult Result;
    }

    public sealed class ActiveProfileSubmission
    {
        public PlayerItem Item;
        public byte Profile;
        public UnityEngine.Vector2 Point;
    }

    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public static byte ProtocolRevision;
        public bool sessionStarted;
        public bool IsClient;
        public bool localDowned;
        public bool CheckpointLocalBlocked;
        public int hostFloorCounter;
        public byte mySlot;
        public Guid participantId;
        public readonly List<byte[]> DrillAcknowledgements = new List<byte[]>();
        public bool LocalDowned;
        public const float PeerTimeout = 8f;
        public readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        public readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        public readonly Dictionary<PeerHandle, Queue<SendResult>> PeerSendResults =
            new Dictionary<PeerHandle, Queue<SendResult>>();
        public readonly List<FakePeerSend> PeerSends = new List<FakePeerSend>();
        public readonly HashSet<int> DisconnectedSlots = new HashSet<int>();
        public readonly HashSet<int> DownedSlots = new HashSet<int>();
        public readonly HashSet<int> PositionUnavailableSlots = new HashSet<int>();
        public readonly Dictionary<int, Guid> SlotIdentities = new Dictionary<int, Guid>();
        public readonly List<int> TryCoopPositionCalls = new List<int>();
        public readonly List<ActiveProfileSubmission> ActiveProfileSubmissions =
            new List<ActiveProfileSubmission>();

        private const byte EnvironmentChest = 5;
        private const byte ActiveProfileDrill = 13;

        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            SendResult result = SendResult.Sent;
            Queue<SendResult> results;
            if (PeerSendResults.TryGetValue(peer, out results) && results.Count > 0)
                result = results.Dequeue();
            PeerSends.Add(new FakePeerSend { Peer = peer, Packet = packet, Result = result });
            return result;
        }

        public bool CoopSlotConnected(int slot)
        {
            return !DisconnectedSlots.Contains(slot)
                && (slot == (IsClient ? mySlot : 0) || remotePlayers.ContainsKey(slot));
        }

        public bool IsCoopDown(int slot)
        {
            return DownedSlots.Contains(slot);
        }

        public Guid ParticipantForSlot(int slot)
        {
            Guid identity;
            if (SlotIdentities.TryGetValue(slot, out identity)) return identity;
            Peer peer;
            if (remotePlayers.TryGetValue(slot, out peer)) return peer.participantId;
            return slot == (IsClient ? mySlot : 0) ? participantId : Guid.Empty;
        }

        public bool TryCoopPosition(int slot, out UnityEngine.Vector2 position)
        {
            TryCoopPositionCalls.Add(slot);
            if (PositionUnavailableSlots.Contains(slot))
            {
                position = default(UnityEngine.Vector2);
                return false;
            }
            if (slot == (IsClient ? mySlot : 0))
            {
                position = GameManager.Instance.PrimaryPlayer.CenterPosition;
                return true;
            }
            Peer peer;
            if (CoopSlotConnected(slot) && remotePlayers.TryGetValue(slot, out peer) && peer.hasPos)
            {
                position = peer.netPos;
                return true;
            }
            position = default(UnityEngine.Vector2);
            return false;
        }

        public Dungeonator.RoomHandler ResolveRemoteRoom(Peer peer)
        {
            return peer == null ? null : peer.Room;
        }

        public bool IsLivingLocalRoomOccupant(Dungeonator.PlayerController player)
        {
            return player != null && !LocalDowned;
        }

        private uint SubmitActiveProfile(PlayerItem item, byte profile, UnityEngine.Vector2 point)
        {
            ActiveProfileSubmissions.Add(new ActiveProfileSubmission {
                Item = item, Profile = profile, Point = point
            });
            uint ordinal = ++fakeActiveItemOrdinal;
            PendingActiveItemRequest pending = new PendingActiveItemRequest();
            pending.itemId = item.Identity;
            pending.ordinal = ordinal;
            pending.profile = profile;
            pending.point = point;
            activeItemPending.Add(pending);
            return ordinal;
        }

        private static int NetworkRoomKey(IntVector2 origin)
        {
            return (origin.x << 16) ^ (origin.y & 0xffff);
        }

        private static int EnvironmentId(byte environment, UnityEngine.Component component)
        {
            return component.Identity;
        }
    }
}
