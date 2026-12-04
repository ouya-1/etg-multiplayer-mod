using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return value != null; }
    }
    public class Component : Object
    {
        public readonly Transform transform = new Transform();
        public T GetComponent<T>() where T : class { return null; }
    }
    public class MonoBehaviour : Component
    {
        public virtual void Invoke(string method, float delay) { throw new Exception("unmodeled native Invoke"); }
    }
    public class Transform { public Vector3 position, eulerAngles; }
    public class GameObject { public readonly Transform transform = new Transform(); }
    public static class Time { public static float timeScale = 1, time; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : this / magnitude; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator -(Vector2 value) { return zero - value; }
        public static Vector2 operator *(Vector2 value, float amount) { return new Vector2(value.x * amount, value.y * amount); }
        public static Vector2 operator /(Vector2 value, float amount) { return new Vector2(value.x / amount, value.y / amount); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
        public static float Distance(Vector2 left, Vector2 right) { return (left - right).magnitude; }
        public Vector2 WithX(float value) { return new Vector2(value, y); }
        public Vector2 WithY(float value) { return new Vector2(x, value); }
        public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
        public Vector3 ToVector3ZUp(float depth = 0) { return new Vector3(x, y, depth); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Sign(float value) { return value < 0 ? -1 : 1; }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
    public static class Debug { public static void LogError(string message) { throw new Exception(message); } }
}

public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static readonly IntVector2 Zero = new IntVector2();
    public static readonly IntVector2 Up = new IntVector2(0, 1);
    public static readonly IntVector2 Right = new IntVector2(1, 0);
    public static IntVector2 operator +(IntVector2 left, IntVector2 right) { return new IntVector2(left.x + right.x, left.y + right.y); }
    public static IntVector2 operator -(IntVector2 left, IntVector2 right) { return new IntVector2(left.x - right.x, left.y - right.y); }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
    public IntVector2 WithX(int value) { return new IntVector2(value, y); }
    public IntVector2 WithY(int value) { return new IntVector2(x, value); }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
public struct Position
{
    public IntVector2 m_position;
    public Vector2 m_remainder;
    public Position(IntVector2 pixels, Vector2 remainder) { m_position = pixels; m_remainder = remainder; }
    public IntVector2 PixelPosition { get { return m_position; } set { m_position = value; } }
    public Vector2 Remainder { get { return m_remainder; } }
    public int X { get { return m_position.x; } set { m_position.x = value; } }
    public int Y { get { return m_position.y; } set { m_position.y = value; } }
    public float UnitX { get { return m_position.x / 16f + m_remainder.x; } set { Set(new Vector2(value, UnitY)); } }
    public float UnitY { get { return m_position.y / 16f + m_remainder.y; } set { Set(new Vector2(UnitX, value)); } }
    public Vector2 UnitPosition { get { return new Vector2(UnitX, UnitY); } }
    public Vector2 GetPixelVector2() { return PhysicsEngine.PixelToUnit(m_position); }
    private void Set(Vector2 value)
    {
        m_position = PhysicsEngine.UnitToPixel(value);
        m_remainder = value - PhysicsEngine.PixelToUnit(m_position);
    }
}

namespace Dungeonator
{
    public class CellData { public List<SpeculativeRigidbody> platforms; }
    public class DungeonData
    {
        public readonly CellData[][] cellData;
        public DungeonData()
        {
            cellData = new CellData[64][];
            for (int column = 0; column < cellData.Length; column++)
            {
                cellData[column] = new CellData[8];
                for (int row = 0; row < cellData[column].Length; row++) cellData[column][row] = new CellData();
            }
        }
        public CellData this[int column, int row] { get { return cellData[column][row]; } }
    }
    public class Dungeon
    {
        public readonly DungeonData data = new DungeonData();
        public bool CellExists(int column, int row) { return column >= 0 && column < 64 && row >= 0 && row < 8; }
    }
    public class RoomArea { public IntVector2 basePosition; }
    public class RoomHandler { public readonly RoomArea area = new RoomArea(); }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel;
    public readonly Dungeon Dungeon = new Dungeon();
}
public class SpinningTrapController : Component
{
    public float m_rotation;
    public GameObject spinningObject = new GameObject();
}
public enum CollisionLayer { TileBlocker, MovingPlatform }
public static class CollisionLayerMatrix { public static int GetMask(CollisionLayer layer) { return 64; } }
public class TriggerCollisionData { public bool FirstFrame = true, ContinuedCollision, Notified; }
public class PixelCollider
{
    public struct StepData { public IntVector2 deltaPos; public float deltaTime; }
    public static readonly List<StepData> m_stepList = new List<StepData>();
    public IntVector2 LowerLeft, UpperRight;
    public bool Enabled = true;
    public CollisionLayer CollisionLayer;
    public void RegisterFrameSpecificCollisionException(SpeculativeRigidbody body, PixelCollider other) { }
    public TriggerCollisionData RegisterTriggerCollision(SpeculativeRigidbody body, SpeculativeRigidbody other, PixelCollider collider) { return new TriggerCollisionData(); }
}
public class CollisionData
{
    public enum CollisionType { Solid, MovementRestriction, PathEnd, Pushable }
    public CollisionType collisionType;
    public IntVector2 NewPixelsToMove;
    public bool CollidedX, CollidedY, IsPushCollision, Overlap, IsTriggerCollision;
    public float TimeUsed;
    public string TileLayerName;
    public Vector2 Normal;
    public SpeculativeRigidbody MyRigidbody, OtherRigidbody;
    public PixelCollider MyPixelCollider, OtherPixelCollider;
    public CollisionData GetInverse() { return this; }
    public static class Pool
    {
        public static CollisionData Allocate() { return new CollisionData(); }
        public static void Free(ref CollisionData value) { value = null; }
    }
}
public class MinorBreakable : UnityEngine.Object
{
    public bool isInvulnerableToGameActors;
    public void Break(Vector2 direction) { throw new Exception("unmodeled breakable"); }
}
public class FixtureSprite
{
    public bool IsZDepthDirty;
    public int updates;
    public void UpdateZDepth() { updates++; }
}
public class GameActor : UnityEngine.Object
{
    public readonly List<MovingPlatform> SupportingPlatforms = new List<MovingPlatform>();
}
public class SpeculativeRigidbody : Component
{
    public struct PushedRigidbodyData
    {
        public SpeculativeRigidbody SpecRigidbody;
        public bool PushedThisFrame, CollidedX, CollidedY;
        public IntVector2 Direction;
        public PushedRigidbodyData(SpeculativeRigidbody body) { this = default(PushedRigidbodyData); SpecRigidbody = body; }
        public IntVector2 GetPushedPixelsToMove(IntVector2 pixels) { return pixels; }
    }
    public delegate void MovementRestrictorDelegate(SpeculativeRigidbody body, IntVector2 previous, IntVector2 next, ref bool valid);
    public bool isActiveAndEnabled = true, CapVelocity, ForceAlwaysUpdate, PathMode, CollidedX, CollidedY;
    public bool CanPush, CollideWithOthers, CollideWithTileMap, CanBePushed, CanBeCarried = true;
    public bool ForceCarriesRigidbodies, IgnorePixelGrid, HasUnresolvedTriggerCollisions, RecheckTriggers, CanCarry;
    public int SortHash = -1;
    public Vector2 Velocity, MaxVelocity;
    public float TimeRemaining, PathSpeed, PushSpeedModifier = 1;
    public IntVector2 PathTarget, PixelsToMove;
    public IntVector2 ImpartedPixelsToMove { get; set; }
    public Position m_position;
    public Action<SpeculativeRigidbody> OnPreMovement;
    public Action<SpeculativeRigidbody, Vector2, IntVector2> OnPostRigidbodyMovement;
    public Action OnPathTargetReached;
    public Action<CollisionData> OnCollision, OnRigidbodyCollision, OnTileCollision;
    public Action<SpeculativeRigidbody, SpeculativeRigidbody, CollisionData> OnEnterTrigger, OnTriggerCollision;
    public MovementRestrictorDelegate MovementRestrictor;
    public readonly List<PushedRigidbodyData> m_pushedRigidbodies = new List<PushedRigidbodyData>();
    public List<PushedRigidbodyData> PushedRigidbodies { get { return m_pushedRigidbodies; } }
    private List<SpeculativeRigidbody> m_carriedRigidbodies;
    public List<SpeculativeRigidbody> CarriedRigidbodies { get { return m_carriedRigidbodies; } }
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider() };
    public PixelCollider PrimaryPixelCollider { get { return PixelColliders[0]; } }
    public FixtureSprite TK2DSprite;
    public MinorBreakable minorBreakable;
    public GameActor gameActor;
    public int positionUpdates;
    public Position Position
    {
        get { return m_position; }
        set
        {
            m_position = value;
            PrimaryPixelCollider.LowerLeft = value.PixelPosition;
            PrimaryPixelCollider.UpperRight = value.PixelPosition + new IntVector2(15, 15);
            positionUpdates++;
        }
    }
    public bool IsGhostCollisionException(SpeculativeRigidbody other) { return false; }
    // NATIVE_CARRIED_REGISTRATION
}
public class SerializedPathNode
{
    public IntVector2 position;
    public Vector2 RoomPosition { get { return position.ToVector2(); } }
    public float delayTime;
    public bool UsesAlternateTarget;
    public int AlternateTargetPathIndex, AlternateTargetNodeIndex;
}
public class SerializedPath
{
    public enum SerializedPathWrapMode { PingPong, Loop, Once }
    public SerializedPathWrapMode wrapMode = SerializedPathWrapMode.Loop;
    public readonly List<SerializedPathNode> nodes = new List<SerializedPathNode>();
}
public class FixtureBodyComponent : MonoBehaviour { public SpeculativeRigidbody specRigidbody; }
public class PathMover : FixtureBodyComponent
{
    public bool Paused, ForceCornerDelayHack, IsUsingAlternateTargets;
    public float PathSpeed = 1;
    public float AdditionalNodeDelay;
    public Vector2 nodeOffset, prevMotionVec;
    public Action<Vector2, Vector2, bool> OnNodeReached;
    public RoomHandler RoomHandler = new RoomHandler();
    public SerializedPath Path = new SerializedPath();
    private int m_currentIndex;
    public int m_currentIndexDelta = 1;
    public int CurrentIndex { get { return m_currentIndex; } }
    public int Delta { get { return m_currentIndexDelta; } }
    public List<SerializedPathNode> nodes { get { return Path.nodes; } }
    public readonly List<string> canceled = new List<string>();
    public int nodeCallbacks;
    public float waitingUntil = -1;
    public Vector2 GetPositionOfNode(int nodeIndex) { return nodes[nodeIndex].RoomPosition; }
    public static SerializedPath GetRoomPath(RoomHandler room, int pathIndex) { throw new Exception("unmodeled alternate path lookup"); }
    public void CancelInvoke(string method) { canceled.Add(method); waitingUntil = -1; }
    public override void Invoke(string method, float delay) { waitingUntil = Time.time + delay; }
    public bool IsInvoking(string method) { return waitingUntil >= 0; }
    public void ProcessInvoke()
    {
        if (waitingUntil < 0 || Time.time < waitingUntil) return;
        waitingUntil = -1;
        PathToNextNode();
    }
    public void Initialize(int nodeIndex)
    {
        m_currentIndex = nodeIndex;
        specRigidbody.PathMode = true;
        specRigidbody.PathTarget = PhysicsEngine.UnitToPixel(nodes[nodeIndex].RoomPosition);
        specRigidbody.PathSpeed = PathSpeed;
        specRigidbody.OnPathTargetReached = PathTargetReached;
        OnNodeReached += (previous, next, continuing) => nodeCallbacks++;
    }
    // NATIVE_PATH_MOVEMENT
}
public class MovingPlatform : FixtureBodyComponent
{
    public FixtureSprite m_sprite = new FixtureSprite();
    public readonly List<IntVector2> deltas = new List<IntVector2>();
    public void Enter(SpeculativeRigidbody rider) { OnEnterTrigger(rider, specRigidbody, null); }
    public void Exit(SpeculativeRigidbody rider) { OnExitTrigger(rider, specRigidbody); }
    public void Attach()
    {
        specRigidbody.OnPostRigidbodyMovement += (body, units, pixels) => deltas.Add(pixels);
        specRigidbody.OnPostRigidbodyMovement += OnPostRigidbodyMovement;
        IntVector2 lower = PhysicsEngine.PixelToUnitMidpoint(specRigidbody.PrimaryPixelCollider.LowerLeft).ToIntVector2(VectorConversions.Floor);
        IntVector2 upper = PhysicsEngine.PixelToUnitMidpoint(specRigidbody.PrimaryPixelCollider.UpperRight).ToIntVector2(VectorConversions.Floor);
        for (int column = lower.x; column <= upper.x; column++)
            for (int row = lower.y; row <= upper.y; row++) GameManager.Instance.Dungeon.data[column, row].platforms = new List<SpeculativeRigidbody> { specRigidbody };
    }
    // NATIVE_PLATFORM_MOVEMENT
}
public class PhysicsEngine
{
    public readonly List<SpeculativeRigidbody> m_rigidbodies = new List<SpeculativeRigidbody>();
    public readonly List<PathMover> pathMovers = new List<PathMover>();
    public static bool? CollisionHaltsVelocity;
    public static bool HaltRemainingMovement;
    public static Vector2? PostSliceVelocity;
    public static object TileMap;
    public static float FrameDelta = 0.1f;
    public int? solidBoundary;
    public int? tileBoundary;
    public int solidQueries, tileQueries, movementSlices;
    public bool patched = true;
    public static int UnitToPixel(float unit) { return Mathf.RoundToInt(unit * 16); }
    public static IntVector2 UnitToPixel(Vector2 unit) { return new IntVector2(UnitToPixel(unit.x), UnitToPixel(unit.y)); }
    public static float PixelToUnit(int pixels) { return pixels / 16f; }
    public static Vector2 PixelToUnit(IntVector2 pixels) { return pixels.ToVector2() / 16; }
    public static Vector2 PixelToUnitMidpoint(IntVector2 pixels) { return PixelToUnit(pixels) + new Vector2(0.03125f, 0.03125f); }
    public void Tick()
    {
        foreach (PathMover mover in pathMovers) mover.ProcessInvoke();
        // NATIVE_PHYSICS_PAUSE
        SortRigidbodies();
        foreach (SpeculativeRigidbody body in m_rigidbodies)
            if (body.isActiveAndEnabled && body.OnPreMovement != null) body.OnPreMovement(body);
        Dungeon dungeon = GameManager.Instance.Dungeon;
        DungeonData data = dungeon.data;
        float deltaTime = FrameDelta;
        // NATIVE_PHYSICS_MOVEMENT
    }
    // NATIVE_PHYSICS_SORT
    private bool FixturePathEndEnabled(SpeculativeRigidbody body)
    {
        return patched ? EtgMultiplayer.EtgMultiplayerPlugin.TestPathEnd(body) : body.PathMode;
    }
    public static void PixelMovementGenerator(IntVector2 pixels, List<PixelCollider.StepData> steps)
    {
        steps.Clear();
        steps.Add(new PixelCollider.StepData { deltaPos = pixels });
    }
    public static void PixelMovementGenerator(Vector2 remainder, Vector2 velocity, IntVector2 pixels, List<PixelCollider.StepData> steps) { PixelMovementGenerator(pixels, steps); }
    public static void PixelMovementGenerator(SpeculativeRigidbody body, List<PixelCollider.StepData> steps) { PixelMovementGenerator(body.PixelsToMove, steps); }
    public static bool RigidbodyCast(SpeculativeRigidbody body, IntVector2 pixels, out CollisionData collision) { collision = null; return false; }
    private void CollideWithRigidbodies(SpeculativeRigidbody body, List<PixelCollider.StepData> steps, ref CollisionData collision)
    {
        solidQueries++;
        Limit(body, solidBoundary, false, ref collision);
    }
    private void CollideWithTilemap(SpeculativeRigidbody body, PixelCollider collider, List<PixelCollider.StepData> steps, ref float used, DungeonData data, ref CollisionData collision)
    {
        tileQueries++;
        Limit(body, tileBoundary, true, ref collision);
    }
    private void Limit(SpeculativeRigidbody body, int? boundary, bool tile, ref CollisionData collision)
    {
        movementSlices++;
        if (!boundary.HasValue || body.PixelsToMove.x <= 0 || body.Position.PixelPosition.x + body.PixelsToMove.x <= boundary.Value) return;
        collision = new CollisionData {
            collisionType = CollisionData.CollisionType.Solid,
            NewPixelsToMove = new IntVector2(boundary.Value - body.Position.PixelPosition.x, body.PixelsToMove.y),
            CollidedX = true, MyRigidbody = body, MyPixelCollider = body.PrimaryPixelCollider,
            TileLayerName = tile ? "fixture collision tiles" : null,
            OtherRigidbody = tile ? null : new SpeculativeRigidbody(), TimeUsed = 0,
        };
        HaltRemainingMovement = true;
    }
}
public static class BraveTime { public static float DeltaTime { get { return PhysicsEngine.FrameDelta; } } }

namespace HarmonyLib
{
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public readonly List<int> labels = new List<int>();
        public readonly List<int> blocks = new List<int>();
        public CodeInstruction(OpCode opcode, object operand = null) { this.opcode = opcode; this.operand = operand; }
        public CodeInstruction(CodeInstruction other) { opcode = other.opcode; operand = other.operand; labels.AddRange(other.labels); blocks.AddRange(other.blocks); }
    }
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static); }
        public static MethodInfo Method(Type type, string name, Type[] parameters) { return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static, null, parameters, null); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name).GetGetMethod(); }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod transpiler = null) { } }
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 12345; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private static readonly FieldInfo PathMoverIndexField = AccessTools.Field(typeof(PathMover), "m_currentIndex");
        private static readonly FieldInfo PathMoverDeltaField = AccessTools.Field(typeof(PathMover), "m_currentIndexDelta");
        private static readonly FieldInfo SpinningTrapRotationField = AccessTools.Field(typeof(SpinningTrapController), "m_rotation");
        private bool IsClient = true, sessionStarted = true;
        private const byte ProtocolRevision = 255;
        private uint movingHazardRxSeq, testSequence;
        private sealed class MovingPathHazardEntry
        {
            public PathMover mover;
            public SpeculativeRigidbody body;
        }
        private sealed class MovingSpinHazardEntry { public SpinningTrapController spin; }
        private readonly Dictionary<int, MovingPathHazardEntry> movingPathById = new Dictionary<int, MovingPathHazardEntry>();
        private readonly Dictionary<int, MovingSpinHazardEntry> movingSpinById = new Dictionary<int, MovingSpinHazardEntry>();
        private void EnsureMovingHazardCache(bool force) { }
        // PRODUCT_CORRECTION
        public static bool TestPathEnd(SpeculativeRigidbody body) { return MovingHazardPathEndEnabled(body); }
        public static IntVector2 TestReadMovementPixels(SpeculativeRigidbody body) { return MovingHazardReadMovementPixels(body); }
        public static void TestNodeInvoke(PathMover mover, string method, float delay) { MovingHazardNodeInvoke(mover, method, delay); }
        public static void TestDeparture(PathMover mover) { MovingHazardPathDeparturePrefix(mover); }
        public static CodeInstruction[] PatchWaitInstructions(CodeInstruction[] instructions) { return new List<CodeInstruction>(MovingHazardNodeWaitTranspiler(instructions)).ToArray(); }
        public static CodeInstruction[] PatchInstructions(CodeInstruction[] instructions) { return new List<CodeInstruction>(MovingHazardPhysicsTranspiler(instructions)).ToArray(); }
        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static PathMover Create(PhysicsEngine physics, float x, int target)
        {
            SpeculativeRigidbody body = new SpeculativeRigidbody();
            body.Position = new Position(PhysicsEngine.UnitToPixel(new Vector2(x, 2)), Vector2.zero);
            body.transform.position = new Vector3(x, 2, 3);
            PathMover mover = new PathMover { specRigidbody = body };
            mover.nodes.Add(new SerializedPathNode { position = new IntVector2(1, 2) });
            mover.nodes.Add(new SerializedPathNode { position = new IntVector2(5, 2) });
            mover.nodes.Add(new SerializedPathNode { position = new IntVector2(9, 2) });
            mover.Initialize(target);
            physics.m_rigidbodies.Add(body);
            physics.pathMovers.Add(mover);
            Instance.movingPathById[1] = new MovingPathHazardEntry { mover = mover, body = body };
            return mover;
        }
        private void Queue(PathMover mover, float x, int target, byte flags = MovingHazardWire.FlagPathActive, float y = 2, float wait = 0, uint waitSequence = 0)
        {
            byte[] packet = MovingHazardWire.Encode(++testSequence, ProtocolRevision,
                new[] { new MovingHazardWire.Record { Id = 1, Kind = MovingHazardWire.KindMovingPlatform, X = x, Y = y, CurrentIndex = (ushort)target, Flags = flags, WaitSeconds = wait, WaitSequence = waitSequence } });
            HandleMovingHazards(packet);
        }
        private static void Reset()
        {
            GameManager.Instance = new GameManager();
            Instance = new EtgMultiplayerPlugin();
            PhysicsEngine.HaltRemainingMovement = false;
            PhysicsEngine.TileMap = null;
            PhysicsEngine.FrameDelta = 0.1f;
            Time.timeScale = 1;
            Time.time = 0;
        }
        private static void LatestTarget()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            Instance.Queue(mover, 3, 1);
            Instance.Queue(mover, 4, 1, MovingHazardWire.FlagPathActive | MovingHazardWire.FlagPaused);
            Check(mover.specRigidbody.ImpartedPixelsToMove == IntVector2.Zero && mover.specRigidbody.Position.PixelPosition.x == 16, "receive stores absolute latest target without movement");
            Check(mover.specRigidbody.OnPreMovement.GetInvocationList().Length == 1, "one native consumer for multiple packets");
            byte[] stale = MovingHazardWire.Encode(1, ProtocolRevision,
                new[] { new MovingHazardWire.Record { Id = 1, Kind = MovingHazardWire.KindMovingPlatform, X = 8, Y = 2, CurrentIndex = 2, Flags = MovingHazardWire.FlagPathActive } });
            Instance.HandleMovingHazards(stale);
            Check(Instance.movingHazardRxSeq == 2, "actual receiver rejects an older packet before overwriting latest target");
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 64, "latest target consumed once rather than accumulated");
            Check(mover.Paused && mover.specRigidbody.PathSpeed == 0, "pause applied in same consumption frame");
            Check(mover.specRigidbody.OnPreMovement == null && Instance.movingHazardCorrections.Count == 0, "one shot subscriptions retired after movement");
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 64, "target not replayed on next frame");
        }
        private static void NativeNodeBoundary(bool patched)
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine { patched = patched };
            PathMover mover = Create(physics, 4.9375f, 1);
            Instance.Queue(mover, 3, 1);
            physics.Tick();
            Check(Math.Abs(mover.specRigidbody.Position.UnitPosition.x - 4.1f) < 0.001f,
                patched ? "near node does not replace correction with PathEnd" : "old PathEnd replacement counterexample");
            Check(mover.nodeCallbacks == 0, "correction away from node does not emit false arrival");
            if (!patched) return;
            Reset();
            physics = new PhysicsEngine();
            mover = Create(physics, 1, 1);
            Instance.Queue(mover, 5, 1);
            physics.Tick();
            Check(mover.nodeCallbacks == 1 && mover.CurrentIndex == 2, "real endpoint invokes one native node advancement");
            Check(mover.specRigidbody.Position.UnitPosition.x > 5 && mover.specRigidbody.PathTarget.x == 144, "normal path motion resumes after corrective pixels");
        }
        private static void ConsumptionPositionAndPause()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            Instance.Queue(mover, 4, 1, MovingHazardWire.FlagPathActive | MovingHazardWire.FlagPaused);
            mover.specRigidbody.Position = new Position(new IntVector2(32, 32), Vector2.zero);
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 48, "correction evaluated against physical position at consumption rather than receive");
            Time.timeScale = 0;
            Instance.Queue(mover, 8, 2);
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 48 && Instance.movingHazardCorrections.Count == 1, "native pause defers queued correction");
            Instance.Queue(mover, 7, 2);
            Time.timeScale = 1;
            physics.Tick();
            Check(Math.Abs(mover.specRigidbody.Position.UnitPosition.x - 7.1f) < 0.001f, "resume consumes newest paused-window target once");
        }
        private static void CarriedAndCells()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            SpeculativeRigidbody rider = new SpeculativeRigidbody { gameActor = new GameActor() };
            rider.Position = new Position(new IntVector2(20, 32), Vector2.zero);
            physics.m_rigidbodies.Add(rider);
            mover.specRigidbody.CanCarry = true;
            physics.m_rigidbodies.Reverse();
            MovingPlatform platform = new MovingPlatform { specRigidbody = mover.specRigidbody };
            platform.Attach();
            platform.Enter(rider);
            platform.Enter(rider);
            Check(rider.gameActor.SupportingPlatforms.Count == 1 && mover.specRigidbody.CarriedRigidbodies.Count == 1, "native trigger registers support and carried body once");
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagPathActive | MovingHazardWire.FlagPaused);
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 80 && rider.Position.PixelPosition.x == 84, "native correction carries rider by actual moved pixels");
            Check(platform.deltas.Count == 1 && platform.deltas[0] == new IntVector2(64, 0), "post movement receives total correction delta once");
            Check(!GameManager.Instance.Dungeon.data[1, 2].platforms.Contains(mover.specRigidbody), "old platform cells cleared by native callback");
            Check(GameManager.Instance.Dungeon.data[5, 2].platforms.Contains(mover.specRigidbody), "new platform cells marked by native callback");
            Check(platform.m_sprite.updates == 1 && mover.specRigidbody.transform.position.z == 3, "native depth callback and transform depth retained");
            platform.Exit(rider);
            Check(rider.gameActor.SupportingPlatforms.Count == 0 && mover.specRigidbody.CarriedRigidbodies.Count == 0, "native trigger exit removes support and carried body");
        }
        private static void TurnAfterCorrection()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            mover.nodes[2].position = new IntVector2(5, 6);
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagPathActive, 3);
            physics.Tick();
            Check(Math.Abs(mover.specRigidbody.Position.UnitPosition.x - 5) < 0.001f
                && Math.Abs(mover.specRigidbody.Position.UnitPosition.y - 3.1f) < 0.001f, "remaining native frame follows direction from corrected position");
            Check(mover.specRigidbody.Velocity == new Vector2(0, 1), "path velocity recomputed after correction at a turn");
        }
        private static void Collision(bool tile)
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            if (tile) { physics.tileBoundary = 48; PhysicsEngine.TileMap = new object(); } else physics.solidBoundary = 48;
            PathMover mover = Create(physics, 1, 1);
            mover.specRigidbody.CollideWithOthers = !tile;
            mover.specRigidbody.CollideWithTileMap = tile;
            int collisions = 0;
            if (tile) mover.specRigidbody.OnTileCollision += collision => collisions++;
            else mover.specRigidbody.OnRigidbodyCollision += collision => collisions++;
            SpeculativeRigidbody rider = new SpeculativeRigidbody();
            rider.Position = new Position(new IntVector2(20, 32), Vector2.zero);
            physics.m_rigidbodies.Add(rider);
            mover.specRigidbody.CanCarry = true;
            MovingPlatform platform = new MovingPlatform { specRigidbody = mover.specRigidbody };
            platform.Attach();
            platform.Enter(rider);
            Instance.Queue(mover, 6, 2, MovingHazardWire.FlagPathActive | MovingHazardWire.FlagPaused);
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 48, tile ? "tile collision clips correction" : "rigidbody collision clips correction");
            Check(rider.Position.PixelPosition.x == 52 && platform.deltas[0].x == 32, "rider and cells use collision limited movement");
            Check(collisions == 1 && (tile ? physics.tileQueries : physics.solidQueries) > 0, "native collision callback executed");
            Check(GameManager.Instance.Dungeon.data[3, 2].platforms.Contains(mover.specRigidbody) && GameManager.Instance.Dungeon.data[6, 2].platforms == null, "cells record achieved position rather than requested position");
            Check(mover.specRigidbody.ImpartedPixelsToMove == IntVector2.Zero, "native collision clears blocked correction");
        }
        private static void StopAndPhase()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            mover.waitingUntil = 10;
            Instance.Queue(mover, 3, 2, MovingHazardWire.FlagDeltaNegative);
            physics.Tick();
            Check(!mover.specRigidbody.PathMode && mover.specRigidbody.Position.PixelPosition.x == 48, "explicit stopped phase permits physical correction without departing");
            Check(mover.waitingUntil < 0 && mover.specRigidbody.Velocity == Vector2.zero, "explicit stop cancels stale local delayed departure");
            Check(mover.CurrentIndex == 2 && mover.Delta == -1 && mover.specRigidbody.PathTarget.x == 144, "latest authoritative node and direction retained");
            Check(mover.nodeCallbacks == 0, "snapshot phase change does not synthesize missed node events");
            Instance.Queue(mover, 3, 2);
            physics.Tick();
            Check(mover.specRigidbody.PathMode && mover.specRigidbody.Position.UnitPosition.x > 3, "host departure resumes native path motion");
            mover.specRigidbody.PathMode = true;
            mover.specRigidbody.Position = new Position(new IntVector2(16, 32), Vector2.zero);
            mover.specRigidbody.PathTarget = PhysicsEngine.UnitToPixel(new Vector2(5, 2));
            PathMoverIndexField.SetValue(mover, 1);
            mover.nodes[1].delayTime = 2;
            Instance.Queue(mover, 5, 1);
            physics.Tick();
            Check(mover.nodeCallbacks == 1 && !mover.specRigidbody.PathMode && mover.waitingUntil == 2, "arriving at a real delayed node preserves native wait callback");
        }
        private static void SameWaitWithoutMorePackets()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            mover.nodes[1].delayTime = 1;
            Instance.Queue(mover, 5, 1);
            physics.Tick();
            Check(mover.CurrentIndex == 2 && !mover.specRigidbody.PathMode && mover.waitingUntil == 1,
                "native arrival advances index then schedules one second wait");
            Check(Instance.movingHazardNodeWaits[mover].deadline == 1, "wait capture uses actual native Invoke deadline");
            int canceledBefore = mover.canceled.Count;
            Time.time = 0.2f;
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 0.8f, 100);
            physics.Tick();
            Time.time = 0.4f;
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 0.6f, 100);
            physics.Tick();
            Check(mover.waitingUntil == 1 && mover.canceled.Count == canceledBefore, "same wait packets preserve original native deadline without cancellation");
            uint received = Instance.movingHazardRxSeq;
            Time.time = 1.05f;
            physics.Tick();
            Check(mover.specRigidbody.PathMode && mover.specRigidbody.Position.UnitPosition.x > 5,
                "leaving occupied room and receiving zero more packets still departs at native deadline");
            Check(Instance.movingHazardRxSeq == received && !Instance.movingHazardNodeWaits.ContainsKey(mover),
                "native continuation needs no active packet and retires native wait observation");
        }
        private static void CrossPhaseWaitAndRepeatedSamples()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            Time.time = 0.4f;
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 0.6f, 200);
            physics.Tick();
            Check(mover.CurrentIndex == 2 && !mover.specRigidbody.PathMode && Math.Abs(mover.waitingUntil - 1) < 0.001f,
                "cross phase wait schedules continuation from captured remaining time");
            Time.time = 0.6f;
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 0.6f, 200);
            physics.Tick();
            Check(Math.Abs(mover.waitingUntil - 1) < 0.001f, "repeated wait identity does not extend deadline");
            byte[] olderWait = MovingHazardWire.Encode(Instance.testSequence, ProtocolRevision,
                new[] { new MovingHazardWire.Record { Id = 1, Kind = MovingHazardWire.KindMovingPlatform,
                    X = 5, Y = 2, CurrentIndex = 2, Flags = MovingHazardWire.FlagNodeDelay, WaitSeconds = 0.6f, WaitSequence = 200 } });
            Time.time = 0.7f;
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 0.2f, 201);
            physics.Tick();
            Check(Math.Abs(mover.waitingUntil - 0.9f) < 0.001f, "new wait identity at same node replaces old continuation using new remaining time");
            Instance.HandleMovingHazards(olderWait);
            Check(Instance.movingHazardRxSeq == Instance.testSequence && Math.Abs(mover.waitingUntil - 0.9f) < 0.001f,
                "actual receiver rejects older packet and does not reschedule old wait identity");
            Time.time = 0.95f;
            physics.Tick();
            Check(mover.specRigidbody.PathMode && mover.specRigidbody.Position.UnitPosition.x > 5, "cross phase wait resumes without further host packets");
        }
        private static void DeferredWaitAndDestroy()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            mover.specRigidbody.isActiveAndEnabled = false;
            Time.time = 0.4f;
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 0.6f, 300);
            physics.Tick();
            Time.time = 1.2f;
            mover.specRigidbody.isActiveAndEnabled = true;
            physics.Tick();
            Check(Math.Abs(mover.waitingUntil - 1.2f) < 0.001f, "delayed native consumption subtracts elapsed game time instead of restarting wait");
            Time.time = 1.3f;
            physics.Tick();
            Check(mover.specRigidbody.PathMode, "expired wait resumes on native continuation with no more packets");
            Instance.Queue(mover, 5, 2, MovingHazardWire.FlagNodeDelay, 2, 1, 301);
            physics.Tick();
            Instance.Queue(mover, 6, 2);
            MovingHazardPathDestroyedPrefix(mover);
            Check(!Instance.movingHazardNodeWaits.ContainsKey(mover) && !Instance.movingHazardRemoteWaits.ContainsKey(mover)
                && !Instance.movingHazardCorrections.ContainsKey(mover.specRigidbody), "path destruction retires native wait remote wait and pending correction");
            Check(mover.specRigidbody.OnPreMovement == null, "path destruction releases pending native callback");
        }
        private static void ClearAndNativeImpulse()
        {
            Reset();
            PhysicsEngine physics = new PhysicsEngine();
            PathMover mover = Create(physics, 1, 1);
            Instance.Queue(mover, 6, 2);
            Instance.ClearMovingHazardCorrections();
            Check(mover.specRigidbody.OnPreMovement == null && mover.specRigidbody.OnPostRigidbodyMovement == null, "session cleanup releases both subscriptions");
            Check(Instance.movingHazardCorrections.Count == 0, "session cleanup discards pending absolute target");
            Instance.Queue(mover, 3, 1, MovingHazardWire.FlagPathActive | MovingHazardWire.FlagPaused);
            mover.specRigidbody.ImpartedPixelsToMove = new IntVector2(3, 0);
            physics.Tick();
            Check(mover.specRigidbody.Position.PixelPosition.x == 35, "unrelated native imparted pixels preserved");
            Check(TestPathEnd(mover.specRigidbody), "native PathEnd gate restored after correction frame");
            mover.specRigidbody.isActiveAndEnabled = false;
            Instance.Queue(mover, 8, 2);
            physics.Tick();
            Instance.Queue(mover, 7, 2);
            mover.specRigidbody.isActiveAndEnabled = true;
            physics.Tick();
            Check(Math.Abs(mover.specRigidbody.Position.UnitPosition.x - 7.1f) < 0.001f, "inactive body consumes newest target only when native movement resumes");
        }
        private static void WireFlags()
        {
            MovingHazardWire.Record record = new MovingHazardWire.Record { Id = 1, Kind = MovingHazardWire.KindMovingPlatform, Flags = 7, CurrentIndex = 2, X = 3, Y = 2 };
            byte[] packet = MovingHazardWire.Encode(1, 255, new[] { record });
            uint sequence;
            MovingHazardWire.Record[] records;
            Check(MovingHazardWire.TryRead(packet, 255, out sequence, out records) && records[0].Flags == 7, "active path flag survives actual wire round trip");
            MovingHazardWire.Record waiting = new MovingHazardWire.Record { Id = 2, Kind = MovingHazardWire.KindMovingPlatform,
                Flags = MovingHazardWire.FlagNodeDelay, WaitSeconds = 0.625f, WaitSequence = 12345 };
            byte[] waitPacket = MovingHazardWire.Encode(2, 255, new[] { waiting });
            Check(MovingHazardWire.TryRead(waitPacket, 255, out sequence, out records) && records[0].WaitSeconds == 0.625f
                && records[0].WaitSequence == 12345 && waitPacket.Length == MovingHazardWire.HeaderSize + 28,
                "actual remaining wait and wait identity survive expanded wire round trip");
            record.Flags = 16;
            Check(MovingHazardWire.Encode(2, 255, new[] { record }) == null, "wire rejects unknown flag");
        }
        public static int Run(bool oldPathEnd = false)
        {
            checks = failures = 0;
            if (oldPathEnd) NativeNodeBoundary(false);
            else
            {
                LatestTarget();
                ConsumptionPositionAndPause();
                NativeNodeBoundary(true);
                TurnAfterCorrection();
                CarriedAndCells();
                Collision(false);
                Collision(true);
                StopAndPhase();
                SameWaitWithoutMorePackets();
                CrossPhaseWaitAndRepeatedSamples();
                DeferredWaitAndDestroy();
                ClearAndNativeImpulse();
                WireFlags();
            }
            Console.WriteLine("MOVING_PHYSICS checks=" + checks + " failures=" + failures + " nativeUnity=false nativePhysicsMethodSlice=true collisionQueries=fixture nodeAdvance=nativeMethodSlice platformCells=nativeMethodSlice");
            return failures;
        }
    }
}
