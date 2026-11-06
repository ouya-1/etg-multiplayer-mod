using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;

namespace UnityEngine
{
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

        public override bool Equals(object value)
        {
            return value is Vector3 && this == (Vector3)value;
        }

        public override int GetHashCode()
        {
            return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode();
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

    public class Component
    {
        public Transform transform = new Transform();
        public int Identity;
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
    public int ReinitializeCalls;
    public void Reinitialize() { ReinitializeCalls++; }
}

public sealed class tk2dBaseSprite
{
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
    public int LockVisualChanges;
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
        public void Patch(MethodInfo original, HarmonyMethod prefix = null,
            HarmonyMethod postfix = null, HarmonyMethod transpiler = null,
            HarmonyMethod finalizer = null)
        {
            if (original == null) throw new ArgumentNullException("original");
            PatchCalls++;
            Patched.Add(original.DeclaringType.Name + "." + original.Name);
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

namespace Dungeonator
{
    public sealed class PrototypeDungeonRoom
    {
        public int Width;
        public int Height;
    }

    public sealed class CellArea
    {
        public IntVector2 basePosition;
        public IntVector2 dimensions;
        public PrototypeDungeonRoom prototypeRoom;
    }

    public sealed class RoomHandler
    {
        private readonly HashSet<IPlayerInteractable> interactableObjects =
            new HashSet<IPlayerInteractable>();

        public CellArea area = new CellArea();
        public bool CompletelyPreventLeaving;
        public UnityEngine.Transform hierarchyParent = new UnityEngine.Transform();
        public readonly List<IntVector2> Cells = new List<IntVector2>();
        public readonly List<IntVector2> CellsWithoutExits = new List<IntVector2>();
        public readonly HashSet<IntVector2> RawCells = new HashSet<IntVector2>();
        public int RegisterCalls;
        public int DeregisterCalls;
        public int OnExitRangeCalls;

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

    public sealed class Dungeon
    {
        public DungeonData data;
        public int RuntimeDuplicateCalls;
        public int AddRuntimeRoomCalls;
        public int TilemapChanges;
        public IntVector2 LastDuplicateSourceOrigin;
        public IntVector2 LastDuplicateDimensions;
        public IntVector2 LastFallbackTargetOrigin;
        public RoomHandler LastRoom;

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

    public sealed class GameManager
    {
        public static GameManager Instance = new GameManager();
        public Dungeon Dungeon = new Dungeon();
        public bool IsLoadingLevel;
    }
}

public sealed class MoveObjectCall
{
    public UnityEngine.Transform Object;
    public Dungeonator.RoomHandler From;
    public Dungeonator.RoomHandler To;
}

public class PaydayDrillItem
{
    private readonly string[] c_rewardRoomObjects = new string[] {
        "Gungeon_Treasure_Dais(Clone)", "GodRay_Placeable(Clone)"
    };

    public int ExpandCalls;
    public int ShrinkCalls;
    public int PresentationRandomCalls;
    public int EnemyWaveCalls;
    public readonly List<MoveObjectCall> MoveObjectCalls = new List<MoveObjectCall>();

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
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
    }

    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public const byte ProtocolRevision = 204;
        public static readonly List<byte[]> Broadcasts = new List<byte[]>();
        public bool sessionStarted;
        public bool IsClient;
        public bool CheckpointLocalBlocked;

        private const byte EnvironmentChest = 5;

        private void BroadcastWorldPacket(byte[] packet) { Broadcasts.Add(packet); }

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
