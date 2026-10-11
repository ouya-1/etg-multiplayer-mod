using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;

// Engine data/math are substituted; planner and input-release methods are extracted unchanged.
public enum CellType { FLOOR, WALL, PIT }
[Flags]
public enum CellTypes { FLOOR = 1, PIT = 2 }
namespace Pathfinding
{
    public sealed class Path
    {
        public bool WillReachFinalGoal = true;
        public readonly List<IntVector2> Positions = new List<IntVector2>();
        public IntVector2 Clearance;
    }
    public sealed class Pathfinder
    {
        public static int MaxSteps = 100;
        public static readonly Pathfinder Instance = new Pathfinder();
        public static bool HasInstance = true;
        public static Vector2 GetClearanceOffset(IntVector2 cell, IntVector2 clearance)
        { return cell.ToVector2() + new Vector2(.5f, .5f); }
        public CellTypes mask;
        public Func<IntVector2, bool> validator;
        public bool throwOnQuery;
        public int queries;
        public bool requireOccupied, rejectPath, emitEndpoint;
        public Func<IntVector2, bool> reachAt;
        public int passableQueries;
        public bool IsPassable(IntVector2 pos, IntVector2? clearance = null, CellTypes? types = null,
            bool occupied = false, Func<IntVector2, bool> check = null)
        {
            passableQueries++;
            if (clearance != new IntVector2(1, 1) || types != (CellTypes.FLOOR | CellTypes.PIT) || check != null)
                throw new InvalidOperationException("unexpected diagnostic admission query");
            return occupied;
        }
        public void GetPath(IntVector2 from, IntVector2 to, out Path path, IntVector2 size,
            CellTypes types, Func<IntVector2, bool> check, object unused, bool occupied)
        {
            mask = types; validator = check; queries++;
            if (throwOnQuery) throw new InvalidOperationException("query failure");
            path = new Path { WillReachFinalGoal = !rejectPath && (!requireOccupied || occupied)
                && (reachAt == null || reachAt(to)) };
            if (emitEndpoint && path.WillReachFinalGoal) path.Positions.Add(to);
        }
    }
}
public enum VectorConversions { Floor }
public struct IntVector2
{
    public int x, y;
    public IntVector2(int x, int y) { this.x = x; this.y = y; }
    public static IntVector2 operator +(IntVector2 a, IntVector2 b) { return new IntVector2(a.x + b.x, a.y + b.y); }
    public static IntVector2 Zero { get { return new IntVector2(); } }
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !(a == b); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
    public Vector2 ToVector2() { return new Vector2(x, y); }
}
public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public float magnitude { get { return (float)Math.Sqrt(x*x + y*y); } }
    public float sqrMagnitude { get { return x*x + y*y; } }
    public Vector2 normalized { get { return magnitude > 0f ? this * (1f / magnitude) : zero; } }
    public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
    public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    public static Vector2 operator -(Vector2 a) { return new Vector2(-a.x, -a.y); }
    public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
    public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
    public static bool operator ==(Vector2 a, Vector2 b) { return a.x == b.x && a.y == b.y; }
    public static bool operator !=(Vector2 a, Vector2 b) { return !(a == b); }
    public override bool Equals(object other) { return other is Vector2 && this == (Vector2)other; }
    public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { return a + (b - a) * t; }
    public static float Distance(Vector2 a, Vector2 b) { float x = a.x - b.x, y = a.y - b.y; return (float)Math.Sqrt(x*x + y*y); }
    public IntVector2 ToIntVector2(VectorConversions conversion) { return new IntVector2((int)Math.Floor(x), (int)Math.Floor(y)); }
}
public static class Mathf
{
    public static float Max(float a, float b) { return Math.Max(a, b); }
    public static float Min(float a, float b) { return Math.Min(a, b); }
    public static float Abs(float a) { return Math.Abs(a); }
    public static int CeilToInt(float x) { return (int)Math.Ceiling(x); }
    public static int FloorToInt(float x) { return (int)Math.Floor(x); }
    public static int RoundToInt(float x) { return (int)Math.Round(x); }
    public static float Lerp(float a, float b, float t) { return a + (b - a) * Clamp01(t); }
    public static float SmoothStep(float a, float b, float t) { t = Clamp01(t); return a + (b - a) * t * t * (3f - 2f * t); }
    public static float PingPong(float t, float length) { t -= (float)Math.Floor(t / (2f * length)) * 2f * length; return length - Math.Abs(t - length); }
    public static float Clamp01(float x) { return Math.Max(0f, Math.Min(1f, x)); }
}
public sealed class CellData { public CellType type; public bool isOccupied, fallingPrevented, topWall, IsFireplaceCell; public List<SpeculativeRigidbody> platforms; }
public sealed class DungeonData
{
    public readonly List<RoomHandler> rooms = new List<RoomHandler>();
    public int Width, Height;
    public RoomHandler Room = new RoomHandler();
    public int wrongRoomX = -1;
    public Func<IntVector2, RoomHandler> roomAt;
    public CellData[,] cells;
    public DungeonData(int width, int height)
    {
        Width = width; Height = height; cells = new CellData[width, height];
        for (int x = 0; x < width; x++) for (int y = 0; y < height; y++) cells[x, y] = new CellData();
    }
    public CellData this[int x, int y] { get { return cells[x, y]; } }
    public CellData this[IntVector2 p] { get { return cells[p.x, p.y]; } }
    public bool CheckInBoundsAndValid(IntVector2 p) { return CheckInBoundsAndValid(p.x, p.y); }
    public bool CheckInBoundsAndValid(int x, int y) { return x >= 0 && y >= 0 && x < Width && y < Height; }
    public bool isTopWall(int x, int y) { return cells[x, y].topWall; }
    public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
    { return roomAt != null ? roomAt(cell) : cell.x == wrongRoomX ? null : Room; }
}
public sealed class Dungeon { public DungeonData data; public SharedSettings sharedSettingsPrefab = new SharedSettings(); }
public sealed class SharedSettings { public ExplosionData DefaultExplosionData = new ExplosionData(); }
public sealed class ExplosionData
{
    public bool useDefaultExplosion, doDamage;
    public float pushRadius, damageRadius;
}
public sealed class ExplodeOnDeath
{
    public ExplosionData explosionData, LinearChainExplosionData;
    public bool LinearChainExplosion, enabled = true;
    public float ChainDistance;
}
public sealed class RoomArea { public Vector2 UnitCenter; }
public sealed class RoomHandler
{
    public bool IsSealed;
    public readonly SecretRoomManager secretRoomManager = new SecretRoomManager();
    public Transform hierarchyParent;
    public readonly List<RoomHandler> connectedRooms = new List<RoomHandler>();
    public IPlayerInteractable interactionTarget;
    public Func<Vector2, IPlayerInteractable> nearestAt;
    public IPlayerInteractable GetNearestInteractable(Vector2 point, float distance, PlayerController player)
    {
        if (nearestAt != null) return nearestAt(point);
        if (interactionTarget is FixedInteractable) return interactionTarget;
        return interactionTarget != null && interactionTarget.GetDistanceToPoint(point) < distance
            ? interactionTarget : null;
    }
    public readonly RoomArea area = new RoomArea();
    public string GetRoomName() { return "navigation-test"; }
    public bool IsRegistered(IPlayerInteractable target) { return interactionTarget == target; }
    public static readonly List<IPlayerInteractable> unassignedInteractableObjects = new List<IPlayerInteractable>();
}
public sealed class SecretRoomManager { public bool IsOpen; }
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, FOYER, END_TIMES }
    public static readonly GameManager Instance = new GameManager();
    public readonly Dungeon Dungeon = new Dungeon();
    public bool IsLoadingLevel;
    public bool PreventPausing;
    public LevelOverrideState CurrentLevelOverrideState;
}
public interface IPlayerInteractable { float GetDistanceToPoint(Vector2 point); }
public sealed class FireplaceController : IPlayerInteractable
{
    public readonly GameObject gameObject = new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public GameObject FireObject = new GameObject();
    public SpeculativeRigidbody GrateRigidbody = new SpeculativeRigidbody();
    public readonly Transform InteractPoint = new Transform();
    public float GetDistanceToPoint(Vector2 point) { return Vector2.Distance(point, InteractPoint.position); }
}
public sealed class SecretFloorInteractableController
{
    public readonly GameObject gameObject = new GameObject();
    public Transform transform { get { return gameObject.transform; } }
    public string targetLevelName = "tt_sewer";
    public bool IsResourcefulRatPit = true, GoesToRatFloor;
    public int placeableWidth = 2, placeableHeight = 2;
    public List<InteractableLock> WorldLocks = new List<InteractableLock>();
    public int GetInstanceID() { return 73; }
}
public sealed class InteractableLock
{
    public bool IsLocked;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
}
public sealed class GoopDefinition { public string name = "water"; public bool CanBeIgnited; }
public sealed class MinorBreakable
{
    public bool IsBroken, OnlyBrokenByCode, OnlyPlayerProjectilesCanBreak, onlyVulnerableToGunfire, isInvulnerableToGameActors;
    public Vector2 CenterPoint;
}
public sealed class KickableObject : IPlayerInteractable
{
    public int id;
    public string name = "water-barrel";
    public bool leavesGoopTrail = true, AllowTopWallTraversal;
    public GoopDefinition goopType = new GoopDefinition();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public MinorBreakable minor = new MinorBreakable();
    public readonly GameObject gameObject = new GameObject();
    public int GetInstanceID() { return id; }
    public T GetComponent<T>() where T : class { return minor as T; }
    public IntVector2 kickDirection = new IntVector2(1, 0);
    public IntVector2 GetFlipDirection(SpeculativeRigidbody player, out int quadrant)
    { quadrant = 0; return kickDirection; }
    public float GetDistanceToPoint(Vector2 point) { return Vector2.Distance(point, specRigidbody.UnitCenter); }
}
public sealed class FixedInteractable : IPlayerInteractable
{
    public float distance = .5f;
    public float GetDistanceToPoint(Vector2 point) { return distance; }
}
public sealed class ArkController : IPlayerInteractable
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public float GetDistanceToPoint(Vector2 point) { return Vector2.Distance(point, specRigidbody.UnitCenter) / 2f; }
}
public sealed class RollCurve
{
    public float airborneFraction = 1f;
    public float Evaluate(float fraction) { return fraction == 0f ? 0f : airborneFraction; }
}
public sealed class RollStats
{
    public float distance;
    public float preDodgeDelay;
    public bool hasPreDodgeDelay;
    public readonly RollCurve speed = new RollCurve();
    public float GetModifiedDistance(PlayerController player) { return distance; }
    public float GetModifiedTime(PlayerController player) { return 0.6f; }
}
public enum PlayerInputState { AllInput, NoInput, NoMovement, FoyerInputOnly }
public sealed class tk2dSpriteAnimationClip { public string name = "idle"; }
public sealed class tk2dSpriteAnimator
{
    public tk2dSpriteAnimationClip CurrentClip = new tk2dSpriteAnimationClip();
    public bool playing;
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return playing; }
}
public sealed class PlayerController
{
    public Gun CurrentGun;
    public RoomHandler CurrentRoom;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Vector2 CenterPosition;
    public bool IsFalling, IsGhost, IsFlying;
    public string LevelToLoadOnPitfall, m_cachedLevelToLoadOnPitfall;
    public bool IsDodgeRolling, AcceptingNonMotionInput = true;
    public PlayerInputState CurrentInputState = PlayerInputState.AllInput;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public bool DodgeRollIsBlink, IsSlidingOverSurface;
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly RollStats rollStats = new RollStats();
    public readonly PitHelpers pitHelpers = new PitHelpers();
    public bool IsInputOverridden, usingForcedInput, forceFire, forceFireDown, forceFireUp;
    public Vector2 forcedInput;
    public Vector2? forceAimPoint;
    public void ForceIdleFacePoint(Vector2 direction, bool invert) { }
}
public sealed class PitHelpers { public IntVector2 Landing = new IntVector2(2, 2); }
public sealed class AIActor
{
    public int id = 42;
    public string name = "fixture";
    public bool enabled = true;
    public readonly Transform transform = new Transform();
    public tk2dSprite sprite;
    public ExplodeOnDeath[] explosions = new ExplodeOnDeath[0];
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver;
    public Vector2 CenterPosition;
    public RoomHandler ParentRoom;
    public bool IsGone;
    public PlayerController CompanionOwner;
    public CompanionController companion;
    public readonly GameObject gameObject = new GameObject();
    public int GetInstanceID() { return id; }
    public T GetComponent<T>() where T : class { return companion as T; }
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
    { return typeof(T) == typeof(ExplodeOnDeath) ? (T[])(object)explosions : new T[0]; }
}
public sealed class tk2dSprite
{
    public readonly Renderer renderer = new Renderer();
    public readonly GameObject gameObject = new GameObject();
}
public sealed class Renderer { public bool enabled = true; }
public sealed class CompanionController { }
public sealed class Gun
{
    public int PickupObjectId, CurrentAmmo;
    public bool InfiniteAmmo, IsReloading;
    public ProjectileModule DefaultModule;
    public Transform barrelOffset = new Transform();
    public Vector2 lastAim;
    public void HandleAimRotation(Vector2 aim) { lastAim = aim; }
}
public sealed class ProjectileModule
{
    public string shootStyle;
    public float angleVariance, angleFromAim, cooldownTime;
    public Vector2 positionOffset;
}
public static class CollisionLayer { public const string PlayerCollider = "PlayerCollider", PlayerHitBox = "PlayerHitBox"; }
public sealed class HealthHaver
{
    public bool IsDead;
    public List<PixelCollider> DamageableColliders;
    public float health = 10f;
    public float GetCurrentHealth() { return health; }
}
public sealed class Projectile { public object Owner; }
public sealed class MajorBreakable
{
    public bool enabled = true, IsDestroyed, IsSecretDoor, TemporarilyInvulnerable, OnlyExplosions;
    public float MinHitPointsFromNonExplosions, HitPoints = 50f;
    public Vector2 CenterPoint;
}
public sealed class DungeonDoorController { }
public sealed class GameObject { public bool activeInHierarchy = true, activeSelf = true; public readonly Transform transform = new Transform(); }
public static class Time { public static float realtimeSinceStartup; public static int frameCount; }
public sealed class WaitForSecondsRealtime
{
    public readonly float seconds;
    public WaitForSecondsRealtime(float seconds) { this.seconds = seconds; }
}
public sealed class Transform
{
    public Vector2 position;
    public readonly List<FireplaceController> fireplaces = new List<FireplaceController>();
    public readonly List<KickableObject> kickables = new List<KickableObject>();
    public readonly List<SecretFloorInteractableController> entrances = new List<SecretFloorInteractableController>();
    public T[] GetComponentsInChildren<T>(bool includeInactive)
    {
        List<T> result = new List<T>();
        if (typeof(T) == typeof(KickableObject))
        {
            foreach (KickableObject kickable in kickables)
                if (includeInactive || kickable.gameObject.activeInHierarchy) result.Add((T)(object)kickable);
        }
        else if (typeof(T) == typeof(SecretFloorInteractableController))
        {
            foreach (SecretFloorInteractableController entrance in entrances)
                if (entrance == null || includeInactive || entrance.gameObject.activeInHierarchy)
                    result.Add((T)(object)entrance);
        }
        else foreach (FireplaceController fireplace in fireplaces)
            if (includeInactive || fireplace.gameObject.activeInHierarchy) result.Add((T)(object)fireplace);
        return result.ToArray();
    }
}
public sealed class ElevatorArrivalController
{
    public Transform spawnTransform = new Transform();
    public GameObject elevatorFloor = new GameObject();
}
namespace UnityEngine
{
    public class Object
    {
        public string name = "fixture";
        public int GetInstanceID() { return GetHashCode(); }
        public static ElevatorArrivalController[] arrivals = new ElevatorArrivalController[0];
        public static MovingPlatform[] platforms = new MovingPlatform[0];
        public static SpeculativeRigidbody[] bodies = new SpeculativeRigidbody[0];
        public static PathingTrapController[] traps = new PathingTrapController[0];
        public static HellDragZoneController[] hellZones = new HellDragZoneController[0];
        public static KickableObject[] kickables = new KickableObject[0];
        public static T[] FindObjectsOfType<T>() { return typeof(T) == typeof(SpeculativeRigidbody)
            ? (T[])(object)bodies : typeof(T) == typeof(MovingPlatform)
            ? (T[])(object)platforms : typeof(T) == typeof(PathingTrapController)
            ? (T[])(object)traps : typeof(T) == typeof(HellDragZoneController)
            ? (T[])(object)hellZones : typeof(T) == typeof(KickableObject)
            ? (T[])(object)kickables : (T[])(object)arrivals; }
    }
}
public sealed class PixelCollider
{
    public string CollisionLayer = "LowObstacle";
    public bool collides = true;
    public bool CanCollideWith(PixelCollider other, bool ignoreFrameSpecificExceptions) { return collides && other.collides; }
    public bool Enabled = true, IsTrigger;
    public Vector2 UnitBottomLeft, UnitTopRight, UnitCenter;
    public Func<IntVector2, bool> mask;
    public bool ContainsPixel(IntVector2 pixel)
    {
        float x = pixel.x / 16f, y = pixel.y / 16f;
        return x >= UnitBottomLeft.x && x <= UnitTopRight.x && y >= UnitBottomLeft.y
            && y <= UnitTopRight.y && (mask == null || mask(pixel));
    }
    public bool Overlaps(PixelCollider other, IntVector2 offset)
    {
        for (int x = (int)Math.Ceiling(UnitBottomLeft.x * 16f); x <= (int)(UnitTopRight.x * 16f); x++)
            for (int y = (int)Math.Ceiling(UnitBottomLeft.y * 16f); y <= (int)(UnitTopRight.y * 16f); y++)
                if (ContainsPixel(new IntVector2(x, y))
                    && other.ContainsPixel(new IntVector2(x - offset.x, y - offset.y))) return true;
        return false;
    }
}
public sealed class SpeculativeRigidbody
{
    public readonly List<SpeculativeRigidbody> GhostCollisionExceptions = new List<SpeculativeRigidbody>();
    public bool IsGhostCollisionException(SpeculativeRigidbody other)
    { return other != null && GhostCollisionExceptions.Contains(other); }
    public int GetInstanceID() { return GetHashCode(); }
    public Vector2 Velocity, UnitCenter;
    public IntVector2 PathTarget;
    public IntVector2 ImpartedPixelsToMove;
    public readonly Position Position = new Position();
    public bool PathMode;
    public float PathSpeed;
    public PixelCollider PrimaryPixelCollider;
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public List<PixelCollider> PixelColliders = new List<PixelCollider>();
    public bool enabled = true, CollideWithOthers = true;
    public string name = "fixture";
    public readonly GameObject gameObject = new GameObject();
    public AIActor aiActor;
    public HealthHaver healthHaver;
    public object component, parentComponent;
    public DFGentleBob bob;
    public Action<SpeculativeRigidbody, SpeculativeRigidbody, CollisionData> OnTriggerCollision, OnEnterTrigger;
    public Action<CollisionData> OnCollision;
    public T GetComponent<T>() where T : class { return typeof(T) == typeof(DFGentleBob) ? bob as T : component as T; }
    public T GetComponentInParent<T>() where T : class { return parentComponent as T; }
}
public class DFGentleBob
{
    public int upPixels = 4, downPixels = 2;
    public float bounceSpeed = .5f;
    public float t;
    public bool BobDuringBossIntros;
    public bool enabled = true;
    public Vector2 AbsoluteStartPosition;
    public readonly Transform transform = new Transform();
    public SpeculativeRigidbody m_rigidbody;
    public object m_control;
    public Transform m_transform;
}
public sealed class CustomBob : DFGentleBob { }
public sealed class Position { public Vector2 UnitPosition; }
public static class PhysicsEngine
{
    public static Vector2 PixelToUnit(IntVector2 position) { return position.ToVector2() * (1f / 16f); }
    public static IntVector2 UnitToPixel(Vector2 position) { return new IntVector2((int)(position.x * 16f), (int)(position.y * 16f)); }
}
public struct SerializedPathNode
{
    public Vector2 RoomPosition;
    public bool UsesAlternateTarget;
}
public sealed class SerializedPath
{
    public List<SerializedPathNode> nodes = new List<SerializedPathNode>();
}
public sealed class PathMover
{
    public float AbsPathSpeed;
    public SerializedPath Path;
    public object RoomHandler;
    public bool IsUsingAlternateTargets;
    public Action<Vector2, Vector2, bool> OnNodeReached;
    public Vector2 nodeOffset;
    public Vector2 GetPositionOfNode(int index) { return Path.nodes[index].RoomPosition + nodeOffset; }
}
public sealed class MovingPlatform
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public PathMover mover;
    public T GetComponent<T>() where T : class { return typeof(T) == typeof(DFGentleBob)
        ? specRigidbody.bob as T : mover as T; }
}
public sealed class PathingTrapController
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public float damage = 0.5f;
    public PathMover mover;
    public T GetComponent<T>() where T : class { return mover as T; }
}
public sealed class CollisionData
{
    public SpeculativeRigidbody OtherRigidbody;
    public PixelCollider MyPixelCollider, OtherPixelCollider;
    public bool IsTriggerCollision;
}
public sealed class HellDragZoneController
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public GameObject HoleObject = new GameObject();
    public bool m_holeIsActive;
    public bool enabled = true;
    public void FrameRegistration() { specRigidbody.OnTriggerCollision += ProcessTriggerFrame; }
    public void EnterRegistration() { specRigidbody.OnEnterTrigger += ProcessTriggerEntered; }
    private void ProcessTriggerFrame(SpeculativeRigidbody a, SpeculativeRigidbody b, CollisionData c) { }
    private void ProcessTriggerEntered(SpeculativeRigidbody a, SpeculativeRigidbody b, CollisionData c) { }
}
public partial class RealPlayProbe
{
    private string[] roles = new string[] { "A", "B" };
    private readonly List<string> interactionStages = new List<string>();
    private float interactionWalkDeadline, interactionWaitSeconds;
    private IEnumerator Barrier(string name) { interactionStages.Add("barrier:" + name); yield break; }
    private IEnumerator WalkFullRunInteraction(RoomHandler room, DungeonData data, IPlayerInteractable target,
        Vector2 goal, string label, List<Vector2> candidates = null, float deadline = -1f)
    {
        interactionStages.Add("walk:" + label); interactionWalkDeadline = deadline;
        if (label == "fireplace switch")
            Assert(candidates != null && candidates.Contains(goal), "switch walks selected candidate");
        yield break;
    }
    private IEnumerator PressFullRunInteract(DungeonData data, RoomHandler room, IPlayerInteractable target)
    { interactionStages.Add("press"); yield break; }
    private IEnumerator Wait(string label, Func<bool> predicate, float seconds)
    {
        interactionStages.Add("wait:" + label); interactionWaitSeconds = seconds;
        int samples = 0;
        while (!predicate())
        {
            if (++samples > 2) throw new InvalidOperationException("FAIL switch reveal consumed before native state");
            yield return null;
        }
    }
    private int endingWalkTicks;
    private void CombatTick(string phase, Vector2 goal) { endingWalkTicks++; }
    private static void EndingWalkObserverChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        p.fullRunEndingEntered = true;
        GameManager.Instance.Dungeon.data = new DungeonData(13, 13);
        Pathfinding.Pathfinder.Instance.rejectPath = false;
        Pathfinding.Pathfinder.Instance.throwOnQuery = false;
        Pathfinding.Pathfinder.Instance.requireOccupied = false;
        p.combatPlayer.CenterPosition = new Vector2(5.5f, 3.4f);
        SpeculativeRigidbody owned = p.combatPlayer.specRigidbody;
        PixelCollider foot = new PixelCollider {UnitBottomLeft=new Vector2(5.1f,2.8f),UnitTopRight=new Vector2(5.9f,3f)};
        owned.PrimaryPixelCollider = foot;
        owned.PixelColliders.Add(foot);
        int nativeCallbacks = 0;
        Action<CollisionData> native = delegate { nativeCallbacks++; };
        owned.OnCollision = native;
        ArkController ark = new ArkController(); ark.specRigidbody.UnitCenter = new Vector2(5.5f,10.5f);
        p.combatPlayer.CurrentRoom = new RoomHandler { interactionTarget = ark };
        Time.realtimeSinceStartup = 0f;
        IEnumerator walk = p.WalkFullRunEndingChest(ark, 10f);
        Assert(walk.MoveNext() && owned.OnCollision.GetInvocationList().Length == 2,
            "ending walk observes new body before route selection");
        Drain((IEnumerator)walk.Current);
        SpeculativeRigidbody wall = new SpeculativeRigidbody();
        PixelCollider barrier = new PixelCollider {UnitBottomLeft=new Vector2(0f,3f),UnitTopRight=new Vector2(8f,5f)};
        owned.OnCollision(new CollisionData {OtherRigidbody=wall,OtherPixelCollider=barrier,MyPixelCollider=foot});
        Assert(p.fullRunObstacles.Count == 1 && nativeCallbacks == 1,
            "ending native collision teaches obstacle without replacing native callback");
        p.FullRunFindPath(p.combatPlayer.CenterPosition, ark.specRigidbody.UnitCenter, true);
        Func<IntVector2,bool> allowed = Pathfinding.Pathfinder.Instance.validator;
        Assert(!allowed(new IntVector2(5,4)) && allowed(new IntVector2(9,4)) && allowed(new IntVector2(5,7)),
            "ending native path predicate rejects solid scenery and retains side route");
        Assert(walk.MoveNext() && p.endingWalkTicks == 1,
            "ending observer keeps ordinary combat input driver");
        Assert(p.combatPlayer.CenterPosition == new Vector2(5.5f,3.4f) && wall.CollideWithOthers
            && barrier.Enabled && !barrier.IsTrigger,
            "ending route learning never moves player or changes obstacle physics");
        p.combatPlayer.CenterPosition = new Vector2(5.5f, 8.1f);
        Assert(walk.MoveNext(), "ending walk continues outside native interaction range at distance 1.2");
        p.combatPlayer.CenterPosition = new Vector2(5.5f, 8.5f);
        Assert(walk.MoveNext(), "ending walk continues at native strict range boundary");
        p.combatPlayer.CenterPosition = new Vector2(5.5f, 8.7f);
        p.combatPlayer.CurrentRoom.interactionTarget = null;
        Assert(walk.MoveNext(), "ending walk requires registered native target despite proximity");
        p.combatPlayer.CurrentRoom.interactionTarget = ark;
        Assert(!walk.MoveNext() && owned.OnCollision == native,
            "ending arrival restores preexisting native collision listeners");
        p.combatPlayer.CenterPosition = new Vector2(5.5f,3.4f);
        walk = p.WalkFullRunEndingChest(ark, 10f);
        walk.MoveNext();
        p.combatPlayer.specRigidbody = new SpeculativeRigidbody();
        ((IDisposable)walk).Dispose();
        Assert(owned.OnCollision == native && p.combatPlayer.specRigidbody.OnCollision == null,
            "cancelled ending walk detaches from captured body after replacement");
        p.combatPlayer.specRigidbody = owned;
        walk = p.WalkFullRunEndingChest(ark, 10f); walk.MoveNext();
        Time.realtimeSinceStartup = 11f;
        bool timeout = false;
        try { walk.MoveNext(); } catch (TimeoutException) { timeout = true; }
        Assert(timeout && owned.OnCollision == native,
            "ending walk keeps original deadline and removes observer on timeout");
        ((IDisposable)walk).Dispose(); Time.realtimeSinceStartup = 0f;
    }
    private static void SolidBodyRollChecks()
    {
        UnityEngine.Object.platforms = new MovingPlatform[0];
        UnityEngine.Object.traps = new PathingTrapController[0];
        RealPlayProbe p = new RealPlayProbe();
        p.fullRunEndingEntered = true;
        p.combatPlayer.CenterPosition = new Vector2(360f, 220.2f);
        PixelCollider mine = new PixelCollider { UnitBottomLeft=new Vector2(359.6f,219.6f), UnitTopRight=new Vector2(360.4f,219.8f) };
        p.combatPlayer.specRigidbody.PrimaryPixelCollider = mine;
        p.combatPlayer.specRigidbody.PixelColliders.Add(mine);
        PixelCollider rail = new PixelCollider { UnitBottomLeft=new Vector2(362.6f,222.8f), UnitTopRight=new Vector2(362.8f,233.9f) };
        SpeculativeRigidbody body = new SpeculativeRigidbody(); body.PixelColliders.Add(rail);
        UnityEngine.Object.bodies = new [] { body };
        Vector2 from=new Vector2(362.5f,220.2f), to=new Vector2(362.5f,225.2f);
        Assert(!p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "solid-body query uses candidate launch not current player origin");
        Assert(p.fullRunRollRejection=="solid-body-envelope", "solid obstacle rejection identifies its physical category");
        Assert(p.FullRunSolidBodyRollClear(new Vector2(363.5f,220.2f),new Vector2(363.5f,225.2f),0,0,.75f), "native obstacle bounds permit the geometrically clear alternate column");
        Assert(!p.FullRunRollPlatformsClear(from,to), "native solid obstacle gate is wired into candidate admission");
        rail.IsTrigger=true; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "trigger is not a solid movement obstacle"); rail.IsTrigger=false;
        rail.collides=false; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "collision-layer nonparticipants do not reject a roll"); rail.collides=true;
        body.enabled=false; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "disabled bodies are not solid obstacles"); body.enabled=true;
        body.gameObject.activeInHierarchy=false; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "inactive bodies are not solid obstacles"); body.gameObject.activeInHierarchy=true;
        body.CollideWithOthers=false; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "noncolliding bodies are not solid obstacles"); body.CollideWithOthers=true;
        rail.Enabled=false; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "disabled collider is not an obstacle"); rail.Enabled=true;
        mine.IsTrigger=true; Assert(p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "player trigger does not block the body"); mine.IsTrigger=false;
        mine.collides=false;
        p.combatPlayer.specRigidbody.PixelColliders.Add(new PixelCollider {UnitBottomLeft=mine.UnitBottomLeft,UnitTopRight=mine.UnitTopRight});
        Assert(!p.FullRunSolidBodyRollClear(from,to,0,0,.75f), "solid-body sweep includes eligible secondary player collider");
        mine.collides=true; p.combatPlayer.specRigidbody.PixelColliders.RemoveAt(1);
        UnityEngine.Object.bodies = new [] {p.combatPlayer.specRigidbody};
        Assert(p.FullRunSolidBodyRollClear(new Vector2(360f,220.2f),new Vector2(360f,225.2f),0,0,.75f), "player never blocks its own planning query");
        UnityEngine.Object.bodies = new [] {body};
        body.Velocity=new Vector2(2f,0f);
        Assert(!p.FullRunSolidBodyRollClear(new Vector2(363.5f,220.2f),new Vector2(363.5f,225.2f),0,0,.75f), "moving solid obstacle includes its travel envelope");
        Assert(mine.UnitBottomLeft==new Vector2(359.6f,219.6f) && p.combatPlayer.CenterPosition==new Vector2(360f,220.2f), "planning never moves player or colliders");
        UnityEngine.Object.bodies = new SpeculativeRigidbody[0];
    }
    private static void GroundedPixelSupportChecks()
    {
        DungeonData data = new DungeonData(10, 10);
        for (int x = 0; x < 10; x++) for (int y = 0; y < 10; y++)
            data[x, y].type = CellType.PIT;
        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.CenterPosition = new Vector2(7f, 6f);
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(6.5f, 5.5f), UnitTopRight = new Vector2(7.4375f, 6.4375f) };
        PixelCollider mask = new PixelCollider {
            UnitBottomLeft = new Vector2(4f, 4.25f), UnitTopRight = new Vector2(6f, 6f) };
        SpeculativeRigidbody body = new SpeculativeRigidbody { PrimaryPixelCollider = mask };
        for (int x = 0; x < 10; x++) for (int y = 0; y < 10; y++)
            data[x, y].platforms = new List<SpeculativeRigidbody> { body };
        Vector2 point = new Vector2(4.5f, 3.875f), north = new Vector2(0f, 1f);
        Assert(!FullRunWalkable(data, 4, 3) && probe.FullRunGroundedRollSupported(data, point, north),
            "grounded roll can reach native pixel support before its center enters a walkable cell");
        Assert(!probe.FullRunGroundedRollSupported(data, new Vector2(4.5f, 3.5f), north),
            "grounded roll cannot cross a real unsupported leading edge");
        Assert(!probe.FullRunGroundedRollSupported(data, point, new Vector2(0f, -1f)),
            "grounded support retains roll direction");
        Assert(!probe.FullRunGroundedRollSupported(data, point + new Vector2(3f, 0f), north),
            "grounded support translates the current native collider without moving the player");
        mask.mask = delegate(IntVector2 pixel) { return pixel.y != 69; };
        Assert(!probe.FullRunGroundedRollSupported(data, point, north),
            "grounded support reads the actual pixel mask instead of its bounds");
        mask.mask = null;
        body.PathMode = true;
        Assert(!FullRunStableSupportPoint(data, new Vector2(4.5f, 4.5f)),
            "pixel support rejects path-driven platforms");
        body.PathMode = false; body.Velocity = new Vector2(.1f, 0f);
        Assert(!FullRunStableSupportPoint(data, new Vector2(4.5f, 4.5f)),
            "pixel support rejects unmodelled platform motion");
        body.Velocity = Vector2.zero;
        DFGentleBob bob = new DFGentleBob { m_rigidbody = body, upPixels = 4, downPixels = 2 };
        bob.m_transform = bob.transform; body.bob = bob;
        mask.mask = delegate(IntVector2 pixel) { return pixel.y != 70; };
        Assert(!FullRunStableSupportPoint(data, new Vector2(4.5f, 4.5f)),
            "pixel support checks every bob phase including intermediate mask holes");
        mask.mask = null;
        Assert(FullRunStableSupportPoint(data, new Vector2(4.5f, 4.5f)),
            "pixel support accepts verified whole-cycle bob support");
        Assert(probe.combatPlayer.CenterPosition == new Vector2(7f, 6f)
            && body.Velocity == Vector2.zero && bob.upPixels == 4 && !data[4, 4].fallingPrevented,
            "pixel support inspection preserves native player platform and terrain");
    }
    private static void GroundedPixelCandidateChecks(string root)
    {
        // A five-unit eastward native roll lands on x >= 7. At the conservative
        // air cutoff its centre is still over the pit, but its leading body
        // pixels already have floor support. Test this exact edge, not whether
        // an alternative path happens to survive the old whole-cell gate.
        DungeonData data = Gap(11, 4, 6);
        RealPlayProbe probe = Build(root, "ending-grounded-pixel-candidate", data, 5f,
            (3.48539019f + .2f) / 5f);
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(-.5f, -.5f),
            UnitTopRight = new Vector2(.4375f, .4375f) };
        Vector2 from = new Vector2(3.5f, 2.5f), direction = new Vector2(1f, 0f);
        Vector2 cutoff = from + direction * 3.48539019f;
        int destination = probe.FullRunRegionAt(from + direction * 5f);
        Assert(destination != 0 && probe.FullRunRegionAt(cutoff) == 0
            && probe.FullRunGroundedRollSupported(data, cutoff, direction),
            "candidate air cutoff has native pixel support but no whole-cell region");
        Assert(probe.FullRunRollCandidate(data, from, direction, 5f, 3.48539019f, 80) == null,
            "ordinary floor retains whole-cell air cutoff gate");
        probe.fullRunEndingEntered = true;
        FullRunRollEdge edge = probe.FullRunRollCandidate(data, from, direction, 5f, 3.48539019f, 80);
        Assert(edge != null && edge.from == from && edge.to == from + direction * 5f
            && edge.toRegion == destination,
            "ending exact candidate accepts native pixel support before whole-cell entry");
        Assert(probe.FullRunRollCandidate(data, from, direction, 5f, 3f, 80) == null,
            "ending exact candidate rejects unsupported early grounding");
        Assert(probe.combatPlayer.CenterPosition == Vector2.zero && !data[6, 2].fallingPrevented
            && data[6, 2].type == CellType.PIT && probe.combatPlayer.rollStats.distance == 5f,
            "candidate validation preserves player position native distance and pit physics");
    }
    private static void BobCarryChecks()
    {
        SpeculativeRigidbody body = new SpeculativeRigidbody();
        DFGentleBob bob = new DFGentleBob { m_rigidbody = body, t = .5f };
        body.bob = bob; bob.m_transform = bob.transform;
        bob.transform.position = new Vector2(0f, 1f / 16f);
        int down, up;
        Assert(FullRunBobCarryPixels(body, bob, 4f, out down, out up) && down == 7 && up == 7,
            "bob carry includes both directions even when endpoints match");
        bob.bounceSpeed = 0f;
        Assert(FullRunBobCarryPixels(body, bob, .7f, out down, out up) && down == 1 && up == 1,
            "stationary phase retains rounding allowance");
        bob.transform.position = new Vector2(0f, -2f / 16f);
        Assert(FullRunBobCarryPixels(body, bob, .7f, out down, out up) && up == 4,
            "bob carry includes current unconsumed native target movement");
        bob.bounceSpeed = .5f; bob.t = 0f;
        Assert(!FullRunBobCarryPixels(body, bob, .7f, out down, out up),
            "randomizing native phase cannot forecast carry");
        bob.t = float.NaN;
        Assert(!FullRunBobCarryPixels(body, bob, .7f, out down, out up),
            "unknown native phase cannot forecast carry");
        bob.t = 65535.9f;
        Assert(!FullRunBobCarryPixels(body, bob, .7f, out down, out up),
            "large native phase is outside forecast precision");
        bob.t = .5f; bob.bounceSpeed = -.5f;
        Assert(!FullRunBobCarryPixels(body, bob, .7f, out down, out up),
            "unsupported reverse bob rate cannot forecast carry");
        bob.bounceSpeed = .5f; bob.BobDuringBossIntros = true;
        Assert(!FullRunBobCarryPixels(body, bob, .7f, out down, out up),
            "independent boss intro clock cannot forecast carry");
        bob.BobDuringBossIntros = false;
        Assert(!FullRunBobCarryPixels(body, bob, float.NaN, out down, out up)
            && !FullRunBobCarryPixels(body, bob, 0f, out down, out up)
            && !FullRunBobCarryPixels(body, bob, 5f, out down, out up),
            "invalid carry horizons are rejected");
        bool allContacts = true;
        for (int phase = 1; phase < 80; phase++)
        {
            bob.t = phase / 20f;
            int previous = FullRunBobTargetPixels(bob, bob.t);
            bob.transform.position = new Vector2(0f, previous / 16f);
            allContacts &= FullRunBobCarryPixels(body, bob, .7f, out down, out up);
            int positive = 0, negative = 0;
            for (int sample = 1; sample <= 140; sample++)
            {
                int target = FullRunBobTargetPixels(bob, bob.t + .35f * sample / 140f);
                positive += Math.Max(0, target - previous);
                negative += Math.Max(0, previous - target);
                previous = target;
            }
            allContacts &= up >= positive && down >= negative;
        }
        Assert(allContacts, "carry bounds cover arbitrary contact subsets across native phases");
        bob.t = .5f; bob.bounceSpeed = 0f; bob.transform.position = new Vector2(0f, 1f / 16f);
        body.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(1f, 1f), UnitTopRight = new Vector2(7f, 4f) };
        MovingPlatform platform = new MovingPlatform { specRigidbody = body };
        UnityEngine.Object.platforms = new[] { platform };
        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.rollStats.distance = 5f;
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(-.3f, -.3f), UnitTopRight = new Vector2(.3f, .3f) };
        DungeonData data = new DungeonData(10, 8);
        GameManager.Instance.Dungeon.data = data;
        probe.fullRunRegions = new int[10, 8];
        for (int x = 0; x < 10; x++) for (int y = 0; y < 8; y++) probe.fullRunRegions[x, y] = 1;
        Vector2 from = new Vector2(2.5f, 2.5f), to = new Vector2(7.5f, 2.5f);
        Assert(probe.FullRunRollPlatformsClear(from, to),
            "bounded bob carry permits a fully supported native roll corridor");
        int[,] knownRegions = probe.fullRunRegions;
        probe.fullRunRegions = null;
        Assert(!probe.FullRunRollPlatformsClear(from, to),
            "carry approval requires current native support topology");
        probe.fullRunRegions = knownRegions;
        Assert(!probe.FullRunCarriedRollPathClear(from, to, 9, 0),
            "carry forecast cannot exceed unchanged native landing tolerance");
        Assert(probe.fullRunRollRejection == "carried-bounds-or-regions", "carry bounds rejection is distinct");
        data[5, 3].type = CellType.WALL;
        Assert(!probe.FullRunCarriedRollPathClear(from, to, 0, 3),
            "carry swept path checks displaced wall shoulder");
        data[5, 3].type = CellType.FLOOR;
        probe.fullRunRegions[7, 3] = 0;
        Assert(!probe.FullRunCarriedRollPathClear(from, to, 0, 3),
            "carry swept path checks displaced native landing support");
        probe.fullRunRegions[7, 3] = 1;
        probe.fullRunEndingEntered = true;
        probe.fullRunEndingHazards.Add(new FullRunEndingHazard { radial = true,
            center = new Vector2(5.5f, 3.2f), radius = .1f });
        Assert(!probe.FullRunCarriedRollPathClear(from, to, 0, 3),
            "carry displacement cannot enter a native ending hole");
        probe.fullRunEndingHazards.Clear(); probe.fullRunEndingEntered = false;
        probe.combatPlayer.specRigidbody.ImpartedPixelsToMove = new IntVector2(0, 1);
        Assert(!probe.FullRunRollPlatformsClear(from, to), "unconsumed player carry cannot enter a new forecast");
        Assert(probe.fullRunRollRejection == "carried-pending-pixels", "pending carry rejection is distinct");
        probe.combatPlayer.specRigidbody.ImpartedPixelsToMove = IntVector2.Zero;
        probe.combatPlayer.DodgeRollIsBlink = true;
        Assert(!probe.FullRunRollPlatformsClear(from, to), "blink is not a native carried roll trajectory");
        Assert(probe.fullRunRollRejection == "carried-blink", "blink rejection is distinct");
        probe.combatPlayer.DodgeRollIsBlink = false; probe.combatPlayer.IsSlidingOverSurface = true;
        Assert(!probe.FullRunRollPlatformsClear(from, to), "sliding is not a bounded carried roll duration");
        Assert(probe.fullRunRollRejection == "carried-sliding", "sliding rejection is distinct");
        probe.combatPlayer.IsSlidingOverSurface = false; probe.combatPlayer.rollStats.preDodgeDelay = .2f;
        Assert(probe.FullRunRollPlatformsClear(from, to), "disabled pre-roll delay ignores stored duration");
        probe.combatPlayer.rollStats.hasPreDodgeDelay = true;
        Assert(!probe.FullRunRollPlatformsClear(from, to), "pre-roll delay is not omitted from forecast");
        Assert(probe.fullRunRollRejection == "carried-predodge-delay", "pre-roll rejection is distinct");
        probe.combatPlayer.rollStats.preDodgeDelay = 0f;
        Assert(!probe.FullRunRollPlatformsClear(from, to), "enabled zero pre-roll delay still enters native delay state");
        probe.combatPlayer.rollStats.hasPreDodgeDelay = false;
        UnityEngine.Object.platforms = new[] { platform, platform };
        Assert(probe.FullRunRollPlatformsClear(from, to), "same carrier body is not counted twice");
        SpeculativeRigidbody nearby = new SpeculativeRigidbody { PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(3f, 3.4f), UnitTopRight = new Vector2(4f, 5f) } };
        DFGentleBob second = new DFGentleBob { m_rigidbody = nearby, t = .5f, upPixels = 0,
            downPixels = 0, bounceSpeed = 0f, BobDuringBossIntros = true };
        nearby.bob = second; second.m_transform = second.transform;
        MovingPlatform secondary = new MovingPlatform { specRigidbody = nearby };
        bob.transform.position = new Vector2(0f, -2f / 16f);
        // The first platform can add four pixels; only the expanded path reaches this one.
        nearby.PrimaryPixelCollider.UnitBottomLeft = new Vector2(3f, 3.15f);
        UnityEngine.Object.platforms = new[] { secondary, platform };
        Assert(!probe.FullRunRollPlatformsClear(from, to),
            "carry expansion discovers a previously separated unknown-clock platform");
        UnityEngine.Object.platforms = new[] { platform };
        bob.transform.position = new Vector2(0f, 1f / 16f);
        Assert(bob.t == .5f && bob.bounceSpeed == 0f && body.Velocity == Vector2.zero
            && probe.combatPlayer.CenterPosition == Vector2.zero,
            "carry inspection leaves native phase motion and player untouched");
        UnityEngine.Object.platforms = new MovingPlatform[0];
    }
    private static void BobSupportChecks()
    {
        DungeonData data = new DungeonData(5, 6);
        data[2, 2].type = CellType.PIT;
        SpeculativeRigidbody body = new SpeculativeRigidbody {
            PrimaryPixelCollider = new PixelCollider {
                UnitBottomLeft = new Vector2(1f, 2f),
                UnitTopRight = new Vector2(4f - 1f / 16f, 4f - 1f / 16f) } };
        DFGentleBob bob = new DFGentleBob();
        bob.m_rigidbody = body; bob.m_transform = bob.transform; body.bob = bob;
        data[2, 2].platforms = new List<SpeculativeRigidbody> { body };
        Assert(!FullRunWalkable(data, 2, 2),
            "zero-velocity bob edge is not stable walking support");
        body.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1f, 1f);
        body.Velocity = new Vector2(0f, 6.25f);
        Assert(FullRunWalkable(data, 2, 2),
            "whole-cycle native support remains usable while bob is moving");
        body.Velocity = Vector2.zero;
        bob.upPixels = 20;
        body.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1f, 0f);
        body.PrimaryPixelCollider.mask = delegate(IntVector2 p) { return p.x != 40 || p.y != 30; };
        Assert(!FullRunWalkable(data, 2, 2),
            "bob support checks intermediate pixel masks not only extrema");
        body.PrimaryPixelCollider.mask = null;
        bob.upPixels = 4;
        body.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1f, 1f);
        bob.m_rigidbody = null;
        Assert(!FullRunWalkable(data, 2, 2), "uninitialized bob cannot certify support");
        bob.m_rigidbody = new SpeculativeRigidbody();
        Assert(!FullRunWalkable(data, 2, 2), "bob must own the observed native body");
        bob.m_rigidbody = body; bob.m_control = new object();
        Assert(!FullRunWalkable(data, 2, 2), "UI bob is not a rigidbody movement model");
        bob.m_control = null; bob.m_transform = new Transform();
        Assert(!FullRunWalkable(data, 2, 2), "bob requires its initialized transform");
        bob.m_transform = bob.transform;
        body.Velocity = new Vector2(.01f, 0f);
        Assert(!FullRunWalkable(data, 2, 2), "horizontal drift is outside native vertical bob model");
        body.Velocity = new Vector2(0f, float.NaN);
        Assert(!FullRunWalkable(data, 2, 2), "unknown bob velocity is not support");
        body.Velocity = Vector2.zero; bob.transform.position = new Vector2(.1f, 0f);
        Assert(!FullRunWalkable(data, 2, 2), "bob displaced horizontally cannot certify cached support");
        bob.transform.position = new Vector2(0f, 3f);
        Assert(!FullRunWalkable(data, 2, 2), "bob outside native stroke cannot certify support");
        bob.transform.position = Vector2.zero; bob.bounceSpeed = float.NaN;
        Assert(!FullRunWalkable(data, 2, 2), "unknown bob rate is rejected");
        bob.bounceSpeed = .5f; bob.upPixels = -1;
        Assert(!FullRunWalkable(data, 2, 2), "negative bob stroke is rejected");
        bob.upPixels = 4;
        body.bob = new CustomBob { m_rigidbody = body };
        Assert(!FullRunWalkable(data, 2, 2), "custom bob is not assumed to follow native motion");
        body.bob = bob; bob.enabled = false;
        Assert(!FullRunWalkable(data, 2, 2), "disabled bob does not silently become static support");
        bob.enabled = true;
        Assert(FullRunWalkable(data, 2, 2) && body.bob == bob && body.Velocity == Vector2.zero
            && bob.upPixels == 4 && bob.downPixels == 2 && !data[2, 2].fallingPrevented,
            "bob support inspection does not change native motion or terrain");
        bool everyPhase = true;
        for (int q = -bob.downPixels; q <= bob.upPixels; q++)
        {
            bob.transform.position = new Vector2(0f, q / 16f);
            body.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1f, 1f + q / 16f);
            body.PrimaryPixelCollider.UnitTopRight = new Vector2(4f - 1f / 16f, 4f + (q - 1f) / 16f);
            int low, high;
            everyPhase &= FullRunBobOffsets(body, bob, out low, out high)
                && low == -2 - q && high == 4 - q && FullRunWalkable(data, 2, 2);
        }
        Assert(everyPhase, "native pixel support is invariant at every quantized bob phase");
        bob.transform.position = new Vector2(0f, .01f);
        int outwardLow, outwardHigh;
        Assert(FullRunBobOffsets(body, bob, out outwardLow, out outwardHigh)
            && outwardLow == -3 && outwardHigh == 4, "bob displacement bounds round outward");
        bob.transform.position = Vector2.zero;
        body.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1f, 1f);
        body.PrimaryPixelCollider.UnitTopRight = new Vector2(4f - 1f / 16f, 4f - 1f / 16f);
        bob.downPixels = 33;
        Assert(!FullRunWalkable(data, 2, 2), "unsupported bob stroke is not silently clamped");
        bob.downPixels = 2;
        MovingPlatform platform = new MovingPlatform { specRigidbody = body };
        UnityEngine.Object.platforms = new MovingPlatform[] { platform };
        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(-.3f, -.3f), UnitTopRight = new Vector2(.3f, .3f) };
        Assert(!probe.FullRunRollPlatformsClear(new Vector2(0f, 2f), new Vector2(5f, 2f)),
            "zero-velocity bob cannot bypass roll carry guard");
        Assert(probe.FullRunRollPlatformsClear(new Vector2(0f, 6f), new Vector2(5f, 6f)),
            "distant valid bob does not block an unrelated roll");
        body.PathMode = true; body.PathSpeed = 10f;
        Assert(!probe.FullRunRollPlatformsClear(new Vector2(0f, 6f), new Vector2(5f, 6f)),
            "bob cannot hide additional native path motion");
        body.PathMode = false; body.component = new PathMover { AbsPathSpeed = 10f };
        Assert(!probe.FullRunRollPlatformsClear(new Vector2(0f, 6f), new Vector2(5f, 6f)),
            "bob cannot hide a paused path mover");
        body.component = null;
        UnityEngine.Object.platforms = new MovingPlatform[0];
    }
    private static RealPlayProbe instance;
    private bool FullRunMode, FullRunBossRush, combatActive, combatHolding;
    private int[,] fullRunRegions;
    private readonly List<FullRunRollEdge> fullRunRollEdges = new List<FullRunRollEdge>();
    private readonly PlayerController combatPlayer = new PlayerController();
    private readonly Dictionary<PixelCollider, FullRunObstacle> fullRunObstacles =
        new Dictionary<PixelCollider, FullRunObstacle>();
    private readonly List<Vector2> combatPath = new List<Vector2>();
    private IntVector2 combatPathStart;
    private int combatPathAt;
    private float combatRepathAt;
    private float combatFireAt, combatReleaseAt;
    private readonly HashSet<RoomHandler> fullRunClearedBossRooms = new HashSet<RoomHandler>();
    private float combatMoveLogAt;
    private Vector2 combatProgressPosition, combatAvoidGoal;
    private int combatAvoidances;
    private float fullRunTrapLogAt;
    private string fullRunRollRejection;
    private string output, role = "A";
    private string routeArgument;
    private string Arg(string name) { return name == "-etgm-real-route" ? routeArgument : null; }
    private static int checks;
    private bool fullRunArrivalChecked = true;
    private bool fullRunEndingEntered;
    private readonly List<FullRunEndingHazard> fullRunEndingHazards = new List<FullRunEndingHazard>();
    private float combatAvoidUntil, combatProgressAt;
    private Vector2 fullRunWalkGoal;
    private RoomHandler fullRunGoalRoom;
    private bool[,] fullRunGoalReachable;
    private readonly Dictionary<RoomHandler, List<Vector2>> fullRunFloorCells =
        new Dictionary<RoomHandler, List<Vector2>>();
    private int pitPlannerCalls;
    private List<Vector2> pitCandidates;
    private float pitDeadline;
    private IEnumerator FullRunCrossPits(List<Vector2> candidates, RoomHandler room, float deadline)
    {
        pitPlannerCalls++; pitCandidates = candidates; pitDeadline = deadline;
        yield break;
    }
    private IDictionary diagnosticStates = new Hashtable();
    private bool testLocalDowned;
    private T Field<T>(string name) { return name == "enemyStates" ? (T)(object)diagnosticStates
        : typeof(T) == typeof(bool) ? (T)(object)(name == "localDowned" && testLocalDowned) : (T)(object)1; }
    private static T Member<T>(object owner, string name) { return (T)owner.GetType().GetField(name).GetValue(owner); }
    private void CombatTrigger(bool held) { combatHolding = held; }
    private bool combatLineClear = true;
    private Func<Vector2, Vector2, bool> combatLineTest;
    private bool CombatClearLine(Vector2 from, Vector2 to)
    { return combatLineTest == null ? combatLineClear : combatLineTest(from, to); }
    private Vector2 CombatRoomGoal(RoomHandler room, Vector2 desired) { return FullRunRoomGoal(room, desired); }
    private void CaptureProbeScreenshot(string path) { }
    private readonly List<string> messages = new List<string>();
    private bool throwLog;
    private void Log(string message) { if (throwLog) throw new IOException("test log failure"); messages.Add(message); }
    private bool CombatCellAllowed(IntVector2 cell) { return FullRunCellAllowed(cell); }
    private void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Assert(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException("FAIL " + message);
        Console.WriteLine("PASS " + message);
    }
    private sealed class DiagnosticEnemy
    {
        public AIActor actor;
        public ushort wireId = 17;
        public string guid = "diagnostic-guid";
        public int floor = 2;
        public bool hittable = true, visible = false;
        public long poses = 23;
    }
    private static void CombatStateChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        DungeonData data = new DungeonData(10, 10);
        GameManager.Instance.Dungeon.data = data;
        p.combatPlayer.CurrentRoom = data.Room;
        data.Room.IsSealed = true;
        p.combatPlayer.CurrentGun = new Gun { PickupObjectId = 208, CurrentAmmo = 494,
            DefaultModule = new ProjectileModule { shootStyle = "Beam" } };
        AIActor rejected = new AIActor { ParentRoom = data.Room, CenterPosition = new Vector2(2f, 2f),
            IsGone = true, healthHaver = new HealthHaver { IsDead = true, health = 0f } };
        p.diagnosticStates.Add(91, new DiagnosticEnemy { actor = rejected });
        Time.realtimeSinceStartup = 0f;
        p.ObserveCombatState("fight", 0);
        Assert(p.messages[0].Contains("sealed=True targetable=0 tracked=1 gun=208 style=Beam ammo=494"),
            "combat diagnostic retains weapon and zero-target sealed state");
        Assert(p.messages[1].Contains("key=91 wire=17 guid=diagnostic-guid stateFloor=2")
            && p.messages[1].Contains("health=0 dead=True gone=True")
            && p.messages[1].Contains("hittable=True visible=False poses=23"),
            "combat diagnostic includes rejected actor identity and pose flags");
        Assert(rejected.IsGone && rejected.healthHaver.IsDead && rejected.healthHaver.health == 0f
            && p.combatPlayer.CurrentGun.PickupObjectId == 208 && p.combatPlayer.CurrentGun.CurrentAmmo == 494,
            "combat diagnostic leaves actors and weapon unchanged");
        int first = p.messages.Count;
        Time.realtimeSinceStartup = 4.999f;
        p.ObserveCombatState("fight", 0);
        Assert(p.messages.Count == first, "combat diagnostic is limited to five-second intervals");
        Time.realtimeSinceStartup = 5f;
        p.ObserveCombatState("fight", 0);
        Assert(p.messages.Count == first * 2, "combat diagnostic samples at the interval boundary");
        p.diagnosticStates.Clear();
        for (int i = 0; i < 35; i++) p.diagnosticStates.Add(i, new DiagnosticEnemy { actor = rejected });
        p.diagnosticStates.Add(100, new DiagnosticEnemy());
        data.roomAt = delegate(IntVector2 cell) { return cell.x == 8 ? null : data.Room; };
        p.diagnosticStates.Add(101, new DiagnosticEnemy {
            actor = new AIActor { CenterPosition = new Vector2(8f, 8f) } });
        Time.realtimeSinceStartup = 10f;
        first = p.messages.Count;
        p.ObserveCombatState("fight", 0);
        Assert(p.messages.Count - first == 34
            && p.messages[p.messages.Count - 1].Contains("written=32 omitted=3 nullActors=1 otherRooms=1"),
            "combat diagnostic bounds detail and reports all omissions");
        p.diagnosticStates.Clear();
        rejected.healthHaver = null;
        p.diagnosticStates.Add(91, new DiagnosticEnemy { actor = rejected });
        p.combatPlayer.CurrentGun = null;
        Time.realtimeSinceStartup = 15f;
        p.ObserveCombatState("fight", 0);
        Assert(p.messages[p.messages.Count - 3].Contains("gun=-1 style=none ammo=-1")
            && p.messages[p.messages.Count - 2].Contains("health=none dead=False"),
            "combat diagnostic tolerates missing gun and health");
        p.diagnosticStates = null;
        Time.realtimeSinceStartup = 20f;
        p.ObserveCombatState("fight", 0);
        Assert(p.messages[p.messages.Count - 1].Contains("tracked=-1"),
            "combat diagnostic marks unavailable registry as unknown");
    }
    private static void InteractionRepathChecks()
    {
        UnityEngine.Object.platforms = new MovingPlatform[0];
        DungeonData data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        Time.realtimeSinceStartup = 100f;
        RealPlayProbe p = new RealPlayProbe { FullRunMode = true, combatLineClear = false,
            combatMoveLogAt = 1000f, combatProgressAt = 100f };
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        native.rejectPath = true;
        int queries = native.queries;
        p.CombatMoveTo(Vector2.zero);
        Assert(native.queries == queries + 2 && p.combatPath.Count == 0,
            "empty route initially queries both native occupancy modes");
        for (int i = 1; i < 100; i++)
        {
            Time.realtimeSinceStartup = 100f + i / 100f;
            p.CombatMoveTo(Vector2.zero);
        }
        Assert(native.queries == queries + 2 && p.combatPlayer.forcedInput == Vector2.zero,
            "empty route cannot bypass one-second path retry interval");
        Time.realtimeSinceStartup = 101f;
        p.CombatMoveTo(Vector2.zero);
        Assert(native.queries == queries + 4, "empty route retries at its deadline");
        p.combatRepathAt = 0f;
        p.CombatMoveTo(Vector2.zero);
        Assert(native.queries == queries + 6, "explicit obstacle invalidation permits immediate replan");
        native.rejectPath = false;
        p.combatLineClear = true; p.combatRepathAt = 0f;
        p.CombatMoveTo(Vector2.zero);
        queries = native.queries;
        p.CombatMoveTo(Vector2.zero);
        Assert(native.queries == queries && p.combatPathAt == p.combatPath.Count,
            "completed route also retains retry cadence");

        p = new RealPlayProbe();
        p.combatPlayer.CenterPosition = new Vector2(1.5f, 1.5f);
        FixedInteractable target = new FixedInteractable();
        data.Room.interactionTarget = target;
        Vector2 blocked = new Vector2(5.5f, 5.5f), alternative = new Vector2(2.5f, 5.5f);
        List<Vector2> candidates = new List<Vector2> { blocked, alternative };
        Assert(p.FullRunInteractionGoalAllowed(data.Room, data, target, blocked),
            "interaction goal is initially admitted before new obstacle");
        SpeculativeRigidbody corpse = new SpeculativeRigidbody { healthHaver = new HealthHaver { IsDead = true },
            aiActor = new AIActor() };
        PixelCollider collider = new PixelCollider {
            UnitBottomLeft = new Vector2(5f, 5f), UnitTopRight = new Vector2(6f, 6f) };
        p.ObserveFullRunObstacle(new CollisionData { OtherRigidbody = corpse, OtherPixelCollider = collider,
            MyPixelCollider = new PixelCollider { UnitBottomLeft = new Vector2(1.1f, .9f),
                UnitTopRight = new Vector2(1.9f, 1.8f) } });
        Assert(!p.FullRunInteractionGoalAllowed(data.Room, data, target, blocked)
            && p.FullRunInteractionGoalAllowed(data.Room, data, target, alternative),
            "new corpse excludes previous interaction goal but preserves alternate");
        target.distance = 1f;
        Assert(!p.FullRunInteractionGoalAllowed(data.Room, data, target, alternative),
            "interaction route retains strict native range");
        target.distance = .5f;
        data.Room.interactionTarget = new FixedInteractable();
        Assert(!p.FullRunInteractionGoalAllowed(data.Room, data, target, alternative),
            "interaction route rejects competing nearest interactable");
        data.Room.interactionTarget = target;
        data.wrongRoomX = 2;
        Assert(!p.FullRunInteractionGoalAllowed(data.Room, data, target, alternative),
            "interaction route rejects a candidate in another room");
        data.wrongRoomX = -1;
        data[2, 5].type = CellType.PIT;
        Assert(!p.FullRunInteractionGoalAllowed(data.Room, data, target, alternative),
            "interaction route rejects unsupported terrain");
        data[2, 5].type = CellType.FLOOR;
        p.combatPlayer.forcedInput = new Vector2(1f, 0f); p.combatHolding = true;
        IEnumerator select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 146f);
        queries = native.queries;
        Assert(select.MoveNext() && select.Current == null && native.queries == queries
            && p.combatPlayer.forcedInput == Vector2.zero && !p.combatHolding,
            "interaction reselection starts with neutral frame");
        Assert(select.MoveNext() && p.fullRunWalkGoal == alternative && native.queries == queries + 1
            && p.combatRepathAt == 0f && p.combatPath.Count == 0,
            "interaction reselection chooses reachable alternative and invalidates old path");
        Assert(!select.MoveNext() && p.pitPlannerCalls == 0 && candidates[0] == blocked
            && corpse.enabled && collider.Enabled && p.combatPlayer.CenterPosition == new Vector2(1.5f, 1.5f),
            "interaction reselection preserves candidates collision and player position");

        native.rejectPath = true;
        p.fullRunWalkGoal = new Vector2(-1f, -1f);
        select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 146f);
        select.MoveNext();
        queries = native.queries;
        Assert(select.MoveNext() && native.queries == queries + 2 && select.Current == null
            && p.fullRunWalkGoal == new Vector2(-1f, -1f),
            "interaction reselection requires complete native route in both modes");
        Assert(select.MoveNext() && select.Current is WaitForSecondsRealtime
            && ((WaitForSecondsRealtime)select.Current).seconds == 1f && p.pitPlannerCalls == 0,
            "exhausted interaction routes wait without rolling");
        Time.realtimeSinceStartup = 147f;
        bool expired = false;
        try { select.MoveNext(); } catch (TimeoutException) { expired = true; }
        Assert(expired, "interaction reselection retains caller absolute deadline");
        native.rejectPath = false;
        Time.realtimeSinceStartup = 101f;
        p.combatPlayer.IsFalling = true;
        select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 146f);
        select.MoveNext(); queries = native.queries;
        Assert(select.MoveNext() && native.queries == queries && p.combatPlayer.IsFalling
            && p.combatPlayer.forcedInput == Vector2.zero, "interaction reselection waits for native recovery");
        p.combatPlayer.IsFalling = false;
        GameManager.Instance.Dungeon.data = new DungeonData(12, 12);
        bool stale = false;
        try { select.MoveNext(); } catch (InvalidOperationException) { stale = true; }
        Assert(stale, "interaction reselection rejects changed world after yield");
        GameManager.Instance.Dungeon.data = data;
    }
    private static RealPlayProbe Build(string root, string name, DungeonData data, float distance, float airborneFraction = 1f)
    {
        RealPlayProbe probe = new RealPlayProbe();
        probe.output = Path.Combine(root, name); Directory.CreateDirectory(probe.output);
        probe.combatPlayer.rollStats.distance = distance;
        probe.combatPlayer.rollStats.speed.airborneFraction = airborneFraction;
        GameManager.Instance.Dungeon.data = data;
        probe.BuildFullRunRollGraph();
        return probe;
    }
    private static DungeonData Gap(int width, int first, int last)
    {
        DungeonData data = new DungeonData(width, 5);
        for (int x = first; x <= last; x++) for (int y = 0; y < data.Height; y++) data[x, y].type = CellType.PIT;
        return data;
    }
    private static void Drain(IEnumerator routine)
    {
        while (routine.MoveNext())
        {
            IEnumerator nested = routine.Current as IEnumerator;
            if (nested != null) Drain(nested);
        }
    }
    private static void ReadyRollSelectionChecks(string root)
    {
        GameManager.Instance.Dungeon.data = new DungeonData(12, 12);
        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(-.3f, -.3f), UnitTopRight = new Vector2(.3f, .3f) };
        PathingTrapController trap = new PathingTrapController();
        trap.specRigidbody.PixelColliders.Add(new PixelCollider {
            UnitBottomLeft = new Vector2(2f, 1f), UnitTopRight = new Vector2(3f, 3f) });
        UnityEngine.Object.traps = new[] { trap };
        FullRunRollEdge blocked = new FullRunRollEdge { from = new Vector2(0f, 2f), to = new Vector2(5f, 2f) };
        FullRunRollEdge ready = new FullRunRollEdge { from = new Vector2(0f, 6f), to = new Vector2(5f, 6f) };
        List<FullRunRollEdge> options = new List<FullRunRollEdge> { blocked, ready };
        FullRunRollEdge selected = null;
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        float savedTime = Time.realtimeSinceStartup;
        Time.realtimeSinceStartup = 1f;
        try
        {
            Drain(probe.SelectFullRunRollLaunch(Vector2.zero, options, 10f,
                delegate(FullRunRollEdge edge) { selected = edge; }));
            Assert(selected == ready, "roll selection skips unsafe nearest candidate for safe exact alternative");
            Assert(probe.fullRunRollRejection == null, "successful roll envelope clears previous rejection reason");
            Assert(blocked.to == new Vector2(5f, 2f) && ready.to == new Vector2(5f, 6f)
                && probe.combatPlayer.CenterPosition == Vector2.zero && trap.specRigidbody.enabled,
                "roll selection preserves trajectories player and native hazard");
            native.rejectPath = true;
            bool unreachable = false;
            try { Drain(probe.SelectFullRunRollLaunch(Vector2.zero, options, 10f,
                delegate(FullRunRollEdge edge) { selected = edge; })); }
            catch (InvalidOperationException error) { unreachable = error.Message == "Native walking cannot reach roll launch"; }
            Assert(unreachable, "safe envelope cannot replace native walking reachability");
            native.rejectPath = false;
            selected = null; native.queries = 0;
            IEnumerator waiting = probe.SelectFullRunRollLaunch(Vector2.zero,
                new List<FullRunRollEdge> { blocked }, 10f, delegate(FullRunRollEdge edge) { selected = edge; });
            Assert(waiting.MoveNext() && selected == null && native.queries == 1,
                "unsafe candidate yields after one native query without accepting it");
            Assert(probe.fullRunRollRejection == "trap-envelope", "rejected roll records the actual trap branch");
            Assert(waiting.MoveNext() && selected == null,
                "all unsafe candidates wait for a later native phase");
            trap.specRigidbody.enabled = false;
            Drain(waiting);
            Assert(selected == blocked, "roll selection retries after native hazard changes");
            Time.realtimeSinceStartup = 11f;
            bool expired = false;
            try { probe.SelectFullRunRollLaunch(Vector2.zero, options, 10f,
                delegate(FullRunRollEdge edge) { selected = edge; }).MoveNext(); }
            catch (TimeoutException error) { expired = error.Message == "FullRun roll route selection"; }
            Assert(expired, "roll candidate selection retains original deadline even when a safe edge exists");
        }
        finally
        {
            Time.realtimeSinceStartup = savedTime; native.rejectPath = false;
            UnityEngine.Object.traps = new PathingTrapController[0];
        }
        RealPlayProbe fallback = Build(root, "stream-selection", Gap(12, 4, 5), 5f);
        fallback.fullRunEndingEntered = true;
        fallback.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(-.3f, -.3f), UnitTopRight = new Vector2(.3f, .3f) };
        FullRunRollEdge cached = new FullRunRollEdge {
            from = new Vector2(.5f, 2f), to = new Vector2(5.5f, 2f),
            fromRegion = 1, toRegion = 2 };
        List<FullRunRollEdge> cachedOptions = new List<FullRunRollEdge> { cached };
        PixelCollider blocker = new PixelCollider {
            UnitBottomLeft = new Vector2(-1f, -1f), UnitTopRight = new Vector2(1.75f, 6f) };
        PathingTrapController streamTrap = new PathingTrapController();
        streamTrap.specRigidbody.PixelColliders.Add(blocker);
        UnityEngine.Object.traps = new[] { streamTrap };
        try
        {
            Time.realtimeSinceStartup = 1f;
            selected = null;
            native.queries = 0;
            Drain(fallback.SelectFullRunRollLaunch(new Vector2(2.5f, 2f), cachedOptions, 10f,
                delegate(FullRunRollEdge edge) { selected = edge; }));
            Assert(selected != null && selected != cached && native.queries > 1,
                "selection uses streamed candidate after cached envelope rejection");
            Assert(fallback.FullRunRollPlatformsClear(selected.from, selected.to),
                "streamed selection still satisfies dynamic envelope");

            native.rejectPath = true;
            selected = null;
            bool rejected = false;
            try { Drain(fallback.SelectFullRunRollLaunch(new Vector2(2.5f, 2f), cachedOptions, 10f,
                delegate(FullRunRollEdge edge) { selected = edge; })); }
            catch (InvalidOperationException error)
            { rejected = error.Message == "Native walking cannot reach roll launch"; }
            Assert(rejected && selected == null, "streamed selection cannot bypass native path rejection");

            native.rejectPath = false;
            blocker.UnitTopRight = new Vector2(20f, 20f);
            native.queries = 0;
            IEnumerator blockedSearch = fallback.SelectFullRunRollLaunch(new Vector2(2.5f, 2f),
                cachedOptions, 10f, delegate(FullRunRollEdge edge) { selected = edge; });
            Assert(blockedSearch.MoveNext() && blockedSearch.MoveNext()
                && blockedSearch.Current is IEnumerator, "blocked cached candidates enter streamed search");
            Drain((IEnumerator)blockedSearch.Current);
            Assert(selected == null && native.queries > 1,
                "streamed selection cannot bypass dynamic envelope rejection");
            Time.realtimeSinceStartup = 11f;
            bool expired = false;
            try { Drain(blockedSearch); } catch (TimeoutException) { expired = true; }
            Assert(expired, "streamed selection keeps caller deadline after exhausted search");
        }
        finally
        {
            Time.realtimeSinceStartup = savedTime; native.rejectPath = false;
            UnityEngine.Object.traps = new PathingTrapController[0];
        }
    }

    private static void WalkingSearchChecks()
    {
        DungeonData data = Gap(10, 3, 5);
        IntVector2 start = new IntVector2(1, 2);
        bool[,] reachable = FullRunWalkingReachable(data, start);
        Assert(reachable[0, 0] && reachable[2, 4] && !reachable[6, 2],
            "walking topology separates unsupported gap");
        data[2, 2].isOccupied = true;
        Assert(FullRunWalkingReachable(data, start)[2, 2], "walking topology leaves occupancy to native query");
        Assert(FullRunWalkingReachable(data, new IntVector2(3, 2)) == null,
            "unknown start retains native fallback");
        Assert(FullRunWalkingReachable(data, new IntVector2(-1, 0)) == null,
            "outside start retains native fallback");
        for (int x = 3; x <= 5; x++) data[x, 2].fallingPrevented = true;
        Assert(FullRunWalkingReachable(data, start)[6, 2], "walking topology recognizes current native bridge");
        for (int x = 3; x <= 5; x++) data[x, 2].fallingPrevented = false;
        Assert(!FullRunWalkingReachable(data, start)[6, 2], "walking topology is refreshed after support changes");
        DungeonData corner = new DungeonData(2, 2);
        corner[0, 1].type = corner[1, 0].type = CellType.WALL;
        Assert(!FullRunWalkingReachable(corner, new IntVector2(0, 0))[1, 1],
            "walking topology follows native four-neighbour expansion");
        GameManager.Instance.Dungeon.data = data;
        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.CenterPosition = new Vector2(1.5f, 2.5f);
        RoomHandler room = new RoomHandler();
        room.area.UnitCenter = new Vector2(8.5f, 2.5f);
        probe.fullRunFloorCells[room] = new List<Vector2> {
            new Vector2(8.5f, 2.5f), new Vector2(7.5f, 2.5f), new Vector2(6.5f, 2.5f) };
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        native.queries = 0;
        Drain(probe.SelectFullRunWalkGoal(room, 75f));
        Assert(native.queries == 0 && probe.pitPlannerCalls == 1,
            "disconnected candidates reach roll planning without native queries");
        Assert(probe.pitCandidates.Count == 3 && probe.pitDeadline == 75f,
            "pruning preserves all roll candidates and original deadline");
        probe.fullRunFloorCells[room].Add(new Vector2(2.5f, 2.5f));
        native.queries = 0;
        Drain(probe.SelectFullRunWalkGoal(room, 75f));
        Assert(native.queries == 1 && probe.fullRunWalkGoal == new Vector2(2.5f, 2.5f)
            && probe.pitPlannerCalls == 1, "connected candidate still requires native query");
        native.queries = 0; native.requireOccupied = true;
        Drain(probe.SelectFullRunWalkGoal(room, 75f));
        Assert(native.queries == 2, "connected candidate retains occupied native retry");
        native.queries = 0; native.requireOccupied = false; native.rejectPath = true;
        Drain(probe.SelectFullRunWalkGoal(room, 75f));
        Assert(native.queries == 2 && probe.pitPlannerCalls == 2,
            "connected topology cannot override native path rejection");
        native.queries = 0; native.rejectPath = false;
        probe.combatPlayer.CenterPosition = new Vector2(3.5f, 2.5f);
        Drain(probe.SelectFullRunWalkGoal(room, 75f));
        Assert(native.queries == 1, "unknown player support delegates to native query");
        bool expired = false;
        try { Drain(probe.SelectFullRunWalkGoal(room, -1f)); }
        catch (TimeoutException) { expired = true; }
        Assert(expired, "walking topology does not extend expired deadline");
    }
    private static void EndingHazardChecks()
    {
        RealPlayProbe probe = new RealPlayProbe { fullRunEndingEntered = true };
        probe.combatPlayer.CenterPosition = new Vector2(3f, 4f);
        PixelCollider own = new PixelCollider { UnitBottomLeft = new Vector2(2f, 3.25f),
            UnitTopRight = new Vector2(2.75f, 4.25f) };
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = own;
        probe.combatPlayer.specRigidbody.PixelColliders.Add(own);
        HellDragZoneController zone = new HellDragZoneController { m_holeIsActive = true };
        zone.HoleObject.transform.position = new Vector2(10.5f, 10.5f);
        UnityEngine.Object.hellZones = new[] { zone };
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 0, "unregistered hole is not invented as active");
        zone.FrameRegistration();
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 1 && !probe.FullRunCellAllowed(new IntVector2(10, 10)),
            "active native hole blocks walking center");
        Assert(!probe.FullRunEndingCellAllowed(new IntVector2(13, 10)),
            "hole guard tests whole cell not only center");
        Assert(probe.FullRunEndingCellAllowed(new IntVector2(13, 13))
            && probe.FullRunEndingCellAllowed(new IntVector2(14, 10)),
            "native hole leaves safe edge route available");
        DungeonData data = new DungeonData(20, 20);
        probe.fullRunRegions = new int[20, 20];
        Assert(!probe.FullRunRollSectionClear(data, new Vector2(10.5f, 10.5f), new Vector2(.35f, 0), 0),
            "native hole also blocks airborne roll path");
        probe.fullRunEndingEntered = false;
        Assert(probe.FullRunCellAllowed(new IntVector2(10, 10)), "ending hazard does not alter ordinary floor");
        probe.fullRunEndingEntered = true;
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 1, "repeated native hazard scan replaces snapshot");
        zone.enabled = false;
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 1, "disabled component retains registered native callback hazard");
        zone.specRigidbody.enabled = false;
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 0, "disabled rigidbody clears stale hazard snapshot");
        zone.specRigidbody.enabled = true;
        zone.specRigidbody.gameObject.activeInHierarchy = false;
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 0, "inactive native body does not block");
        zone.specRigidbody.gameObject.activeInHierarchy = true;
        zone.m_holeIsActive = false;
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 0, "spent frame handler is not treated as active hole");
        HellDragZoneController other = new HellDragZoneController();
        Assert(!FullRunHasTrigger(zone.specRigidbody.OnTriggerCollision, other, "ProcessTriggerFrame")
            && !FullRunHasTrigger(zone.specRigidbody.OnTriggerCollision, zone, "ProcessTriggerEntered"),
            "native callback requires exact target and method");
        zone.EnterRegistration();
        PixelCollider trigger = new PixelCollider { IsTrigger = true, UnitBottomLeft = new Vector2(10f, 10f),
            UnitTopRight = new Vector2(11f, 11f) };
        zone.specRigidbody.PixelColliders.Add(trigger);
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 1 && !probe.fullRunEndingHazards[0].radial,
            "first-time native entry trigger is observed without rewriting progress flags");
        Assert(!probe.FullRunCellAllowed(new IntVector2(12, 10))
            && probe.FullRunCellAllowed(new IntVector2(13, 10)),
            "first-entry avoidance retains offset native player footprint");
        Assert(own.Enabled && trigger.Enabled && trigger.IsTrigger && !zone.m_holeIsActive
            && probe.combatPlayer.CenterPosition == new Vector2(3f, 4f),
            "hazard planning leaves native geometry player and progress untouched");
        trigger.Enabled = false;
        probe.CaptureFullRunEndingHazards();
        Assert(probe.fullRunEndingHazards.Count == 0, "disabled entry collider is not a hazard");
        zone.m_holeIsActive = true; zone.HoleObject = null;
        bool missing = false;
        try { probe.CaptureFullRunEndingHazards(); } catch (InvalidOperationException) { missing = true; }
        Assert(missing, "active native hole without geometry fails explicitly");
        UnityEngine.Object.hellZones = new HellDragZoneController[0];
        own.Enabled = false;
        missing = false;
        try { probe.CaptureFullRunEndingHazards(); } catch (InvalidOperationException) { missing = true; }
        Assert(missing, "disabled player footprint cannot silently become a point");
        own.Enabled = true; own.UnitTopRight = new Vector2(float.NaN, 4.25f);
        missing = false;
        try { probe.CaptureFullRunEndingHazards(); } catch (InvalidOperationException) { missing = true; }
        Assert(missing, "nonfinite player footprint fails explicitly");
        own.UnitTopRight = new Vector2(2.75f, 4.25f);
        zone.m_holeIsActive = false; trigger.Enabled = true;
        trigger.UnitBottomLeft = new Vector2(float.NaN, 10f);
        UnityEngine.Object.hellZones = new[] { zone };
        missing = false;
        try { probe.CaptureFullRunEndingHazards(); } catch (InvalidOperationException) { missing = true; }
        Assert(missing, "nonfinite entry trigger fails explicitly");
        UnityEngine.Object.hellZones = new HellDragZoneController[0];
    }
    private static void EndingChestChecks()
    {
        DungeonData data = Gap(16, 3, 7);
        GameManager.Instance.Dungeon.data = data;
        RealPlayProbe probe = new RealPlayProbe();
        probe.fullRunEndingEntered = true;
        probe.combatPlayer.CenterPosition = new Vector2(1.5f, 2.5f);
        ArkController ark = new ArkController();
        ark.specRigidbody.UnitCenter = new Vector2(10.5f, 2.5f);
        Vector2 chest = ark.specRigidbody.UnitCenter;
        data[10, 2].isOccupied = true;
        data[9, 2].type = CellType.PIT;
        data.wrongRoomX = 11;
        List<Vector2> candidates = probe.FullRunEndingChestCandidates(ark, data.Room);
        Assert(!candidates.Contains(chest), "ending candidates reject occupied chest cell");
        Assert(!candidates.Contains(new Vector2(9.5f, 2.5f)), "ending candidates reject unsupported pits");
        Assert(!candidates.Exists(p => (int)p.x == 11), "ending candidates retain native room identity");
        Assert(candidates.Count > 0 && !candidates.Exists(p => ark.GetDistanceToPoint(p) > 1f),
            "ending candidates retain native interaction distance margin");
        data[9, 2].fallingPrevented = true;
        Assert(probe.FullRunEndingChestCandidates(ark, data.Room).Contains(new Vector2(9.5f, 2.5f)),
            "ending candidates recognize native supported pit");
        probe.fullRunRegions = new int[1, 1];
        probe.fullRunRollEdges.Add(new FullRunRollEdge());
        probe.fullRunGoalRoom = new RoomHandler(); probe.fullRunGoalReachable = new bool[1, 1];
        probe.combatPath.Add(chest); probe.combatPathAt = 1; probe.combatRepathAt = 100f;
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        native.queries = 0;
        Drain(probe.SelectFullRunEndingChestGoal(ark, 90f));
        Assert(probe.pitPlannerCalls == 1 && native.queries == 0 && probe.pitDeadline == 90f
            && probe.pitCandidates.Count > 0, "ending disconnected chest delegates to existing pit planner");
        Assert(probe.fullRunRegions == null && probe.fullRunRollEdges.Count == 0
            && probe.fullRunGoalRoom == null && probe.fullRunGoalReachable == null
            && probe.combatPath.Count == 0 && probe.combatPathAt == 0 && probe.combatRepathAt == 0,
            "ending clears Forge navigation caches");
        Assert(probe.combatPlayer.CenterPosition == new Vector2(1.5f, 2.5f)
            && data[3, 2].type == CellType.PIT && !data[3, 2].fallingPrevented,
            "ending planning does not move player or change pit support");
        probe.combatPlayer.CenterPosition = new Vector2(8.5f, 2.5f);
        native.queries = 0;
        Drain(probe.SelectFullRunEndingChestGoal(ark, 90f));
        Assert(native.queries > 0 && probe.pitPlannerCalls == 1
            && ark.GetDistanceToPoint(probe.fullRunWalkGoal) <= 1f,
            "ending connected chest uses native walking query");
        bool expired = false;
        try { Drain(probe.SelectFullRunEndingChestGoal(ark, -1f)); }
        catch (TimeoutException) { expired = true; }
        Assert(expired, "ending retains original deadline");
    }
    private static void DiagonalRollChecks(string root)
    {
        // Translated bounds observed in 035231: starting platform and first offset island.
        DungeonData data = new DungeonData(26, 20);
        SpeculativeRigidbody start = new SpeculativeRigidbody { PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(14f, 5.4f), UnitTopRight = new Vector2(23.9f, 13.4f) } };
        SpeculativeRigidbody island = new SpeculativeRigidbody { PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(10.4f, 13.2f), UnitTopRight = new Vector2(14.4f, 17.1f) } };
        for (int x = 0; x < data.Width; x++)
            for (int y = 0; y < data.Height; y++)
            {
                data[x, y].type = CellType.PIT;
                data[x, y].platforms = new List<SpeculativeRigidbody> { start, island };
            }
        RealPlayProbe probe = Build(root, "ending-offset-platform", data, 5f, (3.48539019f + .2f) / 5f);
        Assert(probe.Connects(new Vector2(19.3f, 9.6f), new Vector2(12.5f, 15.5f)),
            "ending offset platform has a native-distance diagonal link");
        bool diagonal = false, normalized = true, landing = true;
        foreach (FullRunRollEdge edge in probe.fullRunRollEdges)
        {
            diagonal |= Math.Abs(edge.direction.x) > .1f && Math.Abs(edge.direction.y) > .1f;
            normalized &= Math.Abs(edge.direction.sqrMagnitude - 1f) < .00001f
                && Math.Abs((edge.to - edge.from).sqrMagnitude - 25f) < .0001f;
            float x = edge.to.x - (float)Math.Floor(edge.to.x), y = edge.to.y - (float)Math.Floor(edge.to.y);
            landing &= x >= .1f && x <= .9f && y >= .1f && y <= .9f;
        }
        Assert(diagonal && normalized, "diagonal direction cannot extend native roll distance");
        Assert(landing, "diagonal landing retains both axis margins");
        Assert(!FullRunWalkable(data, 14, 14) && !data[14, 14].fallingPrevented
            && data[14, 14].type == CellType.PIT,
            "diagonal graph does not invent partial-cell support");
        // 042109: translated B_Floater_03 and B_Floater_04 bounds.
        start.PrimaryPixelCollider.UnitBottomLeft = new Vector2(9.3f, 9.9f);
        start.PrimaryPixelCollider.UnitTopRight = new Vector2(13.3f, 13.8f);
        island.PrimaryPixelCollider.UnitBottomLeft = new Vector2(6.6f, 14.4f);
        island.PrimaryPixelCollider.UnitTopRight = new Vector2(10.6f, 18.4f);
        RealPlayProbe third = Build(root, "ending-third-to-fourth", data, 5f, (3.48539019f + .2f) / 5f);
        Assert(third.Connects(new Vector2(11.5f, 12.5f), new Vector2(8.5f, 16.5f)),
            "ending third platform reaches fourth with native clearance");
        bool launchMargin = true, fullDistance = true;
        foreach (FullRunRollEdge edge in third.fullRunRollEdges)
        {
            float x = edge.from.x - (float)Math.Floor(edge.from.x);
            float y = edge.from.y - (float)Math.Floor(edge.from.y);
            launchMargin &= x >= .1999f && x <= .8001f && y >= .1999f && y <= .8001f;
            fullDistance &= Math.Abs(edge.direction.sqrMagnitude - 1f) < .00001f
                && Math.Abs((edge.to - edge.from).sqrMagnitude - 25f) < .0001f;
        }
        Assert(launchMargin, "diagonal launch retains both axis inset");
        Assert(fullDistance, "intermediate heading retains full native roll distance");
        DungeonData chain = new DungeonData(26, 50);
        float[,] bounds = {
            { 14f, 5.4f, 23.9f, 13.4f }, { 10.4f, 13.2f, 14.4f, 17.1f },
            { 14.3f, 16.4f, 20.2f, 22.3f }, { 9.3f, 19.9f, 13.3f, 23.8f },
            { 6.6f, 24.4f, 10.6f, 28.4f }, { 10.9f, 26.7f, 16.8f, 32.6f },
            { 12.8f, 32.8f, 14.8f, 44f } };
        List<SpeculativeRigidbody> platforms = new List<SpeculativeRigidbody>();
        for (int i = 0; i < bounds.GetLength(0); i++)
            platforms.Add(new SpeculativeRigidbody { PrimaryPixelCollider = new PixelCollider {
                UnitBottomLeft = new Vector2(bounds[i, 0], bounds[i, 1]),
                UnitTopRight = new Vector2(bounds[i, 2], bounds[i, 3]) } });
        for (int x = 0; x < chain.Width; x++) for (int y = 0; y < chain.Height; y++)
        { chain[x, y].type = CellType.PIT; chain[x, y].platforms = platforms; }
        RealPlayProbe complete = Build(root, "ending-observed-platform-chain", chain, 5f,
            (3.48539019f + .2f) / 5f);
        HashSet<int> reachable = new HashSet<int>();
        Queue<int> pending = new Queue<int>();
        int origin = complete.FullRunRegionAt(new Vector2(19.3f, 9.6f));
        reachable.Add(origin); pending.Enqueue(origin);
        while (pending.Count > 0)
        {
            int region = pending.Dequeue();
            foreach (FullRunRollEdge edge in complete.fullRunRollEdges)
                if (edge.fromRegion == region && reachable.Add(edge.toRegion)) pending.Enqueue(edge.toRegion);
        }
        Assert(origin != 0 && reachable.Contains(complete.FullRunRegionAt(new Vector2(13.5f, 35.5f))),
            "observed ending platform chain reaches static bridge with native rolls");
        DungeonData cross = new DungeonData(8, 8);
        probe.fullRunRegions = new int[8, 8];
        for (int x = 0; x < 8; x++) for (int y = 0; y < 8; y++) probe.fullRunRegions[x, y] = 1;
        Vector2 point = new Vector2(3.5f, 3.9f), side = new Vector2(-1f, 1f).normalized * .35f;
        cross[3, 4].type = CellType.WALL;
        Assert(!probe.FullRunRollSectionClear(cross, point, side, 0),
            "diagonal cross-section cannot clip a wall shoulder");
        cross[3, 4].type = CellType.PIT; probe.fullRunRegions[3, 4] = 0;
        Assert(probe.FullRunRollSectionClear(cross, point, side, 0),
            "diagonal cross-section permits unsupported pit during native flight");
        Assert(!probe.FullRunRollSectionClear(cross, point, side, 1),
            "diagonal cross-section requires support after native flight");
        Assert(!probe.FullRunRollSectionClear(cross, new Vector2(.1f, .1f), side, 0),
            "diagonal cross-section rejects out of bounds");
    }
    private static void RollOriginChecks()
    {
        RollControlChecks();
        PixelCollider box = new PixelCollider();
        Vector2 proposed = new Vector2(1.03125f, 2.03125f), origin;
        Assert(FullRunSnapRollOrigin(proposed, box, out origin)
            && Vector2.Distance(proposed, origin) > .04f,
            "continuous half-pixel diagonal can exceed unchanged launch tolerance");
        Assert(origin == new Vector2(1f, 2f), "roll origin rounds on native sixteenth-unit lattice");
        Assert(FullRunSnapRollOrigin(new Vector2(1.04f, 2.04f), box, out origin)
            && origin == new Vector2(1.0625f, 2.0625f), "roll origin chooses closest native pixel");
        box.UnitCenter = new Vector2(.03125f, 0f);
        Assert(FullRunSnapRollOrigin(new Vector2(1.03125f, 2f), box, out origin)
            && origin == new Vector2(1.03125f, 2f), "odd-width hitbox keeps half-pixel center offset");
        box.UnitCenter = new Vector2(17.03125f, 9f);
        Assert(FullRunSnapRollOrigin(new Vector2(-1.95f, -2.02f), box, out origin)
            && origin == new Vector2(-1.96875f, -2f), "roll origin handles negative world coordinates");
        Vector2 originalCenter = box.UnitCenter;
        Assert(FullRunSnapRollOrigin(origin, box, out proposed) && proposed == origin,
            "roll origin snapping is idempotent");
        Assert(box.UnitCenter == originalCenter && box.Enabled, "roll planning never moves native collider");
        Assert(!FullRunSnapRollOrigin(Vector2.zero, null, out origin), "roll origin rejects missing hitbox");
        box.Enabled = false;
        Assert(!FullRunSnapRollOrigin(Vector2.zero, box, out origin), "roll origin rejects disabled hitbox");
        box.Enabled = true;
        Assert(!FullRunSnapRollOrigin(new Vector2(float.NaN, 0f), box, out origin)
            && !FullRunSnapRollOrigin(new Vector2(0f, float.PositiveInfinity), box, out origin),
            "roll origin rejects nonfinite proposed coordinates");
        box.UnitCenter = new Vector2(float.NegativeInfinity, 0f);
        Assert(!FullRunSnapRollOrigin(Vector2.zero, box, out origin), "roll origin rejects nonfinite native center");

        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.CenterPosition = new Vector2(358.5f, 216.375f);
        probe.combatPlayer.usingForcedInput = true;
        probe.combatPlayer.forcedInput = new Vector2(.125f, -.25f);
        SpeculativeRigidbody body = probe.combatPlayer.specRigidbody;
        body.Position.UnitPosition = new Vector2(358.015625f, 215.890625f);
        body.Velocity = new Vector2(1f, -2f);
        body.ImpartedPixelsToMove = new IntVector2(0, -1);
        Time.realtimeSinceStartup = 0f;
        probe.ObserveFullRunRollWalk(new Vector2(358.53125f, 216.40625f), "approach");
        Assert(probe.messages.Count == 2 && probe.messages[0].Contains("goal=358.53125,216.40625")
            && probe.messages[0].Contains("input=0.125,-0.25")
            && probe.messages[1].Contains("position=358.015625,215.890625")
            && probe.messages[1].Contains("imparted=0,-1"),
            "roll walk observer retains exact point input body and carrier evidence");
        Assert(probe.combatPlayer.CenterPosition == new Vector2(358.5f, 216.375f)
            && probe.combatPlayer.forcedInput == new Vector2(.125f, -.25f)
            && body.Velocity == new Vector2(1f, -2f) && body.ImpartedPixelsToMove.y == -1,
            "roll walk observer cannot change movement or carrier state");
        Time.realtimeSinceStartup = .999f;
        probe.ObserveFullRunRollWalk(Vector2.zero, "approach");
        Assert(probe.messages.Count == 2, "roll walk observer is limited to one-second intervals");
        Time.realtimeSinceStartup = 1f;
        probe.fullRunRollRejection = "carry-range";
        probe.ObserveFullRunRollWalk(Vector2.zero, "clearance");
        Assert(probe.messages.Count == 4 && probe.messages[2].Contains("phase=clearance")
            && probe.messages[2].Contains("rejection=carry-range"),
            "roll walk observer samples clearance at throttle boundary");
        Time.realtimeSinceStartup = 2f; probe.combatPlayer.specRigidbody = null;
        probe.ObserveFullRunRollWalk(Vector2.zero, "approach");
        Assert(probe.messages[5] == "FULLRUN roll-walk body=missing", "roll walk observer preserves missing-body evidence");
        Time.realtimeSinceStartup = 0f;
    }
    private static void RollControlChecks()
    {
        DungeonData data = new DungeonData(10, 10);
        GameManager.Instance.Dungeon.data = data;
        GameManager.Instance.IsLoadingLevel = false;
        RealPlayProbe probe = new RealPlayProbe();
        PlayerController player = probe.combatPlayer;
        Assert(FullRunRollControlReady(player, data), "native roll control accepts restored input");
        player.CurrentInputState = PlayerInputState.NoInput;
        player.spriteAnimator.CurrentClip.name = "pitfall_return";
        Assert(!player.IsFalling && !FullRunRollControlReady(player, data),
            "cleared falling flag cannot bypass native recovery input state");
        player.CurrentInputState = PlayerInputState.NoMovement;
        Assert(!FullRunRollControlReady(player, data), "native nonmotion input alone cannot authorize roll walking");
        player.CurrentInputState = PlayerInputState.AllInput;
        player.AcceptingNonMotionInput = false;
        Assert(!FullRunRollControlReady(player, data), "native roll control respects cutscene input prevention");
        player.AcceptingNonMotionInput = true;
        player.IsDodgeRolling = true;
        Assert(!FullRunRollControlReady(player, data), "native roll control waits for previous roll");
        player.IsDodgeRolling = false; player.IsFalling = true;
        Assert(!FullRunRollControlReady(player, data), "native roll control waits while falling");
        player.IsFalling = false; player.IsGhost = true;
        Assert(!FullRunRollControlReady(player, data), "native roll control rejects ghost");
        player.IsGhost = false; player.IsInputOverridden = true;
        Assert(!FullRunRollControlReady(player, data), "native roll control retains input override gate");
        player.IsInputOverridden = false; player.healthHaver.IsDead = true;
        Assert(!FullRunRollControlReady(player, data), "native roll control rejects dead player");
        player.healthHaver.IsDead = false; player.specRigidbody.enabled = false;
        Assert(!FullRunRollControlReady(player, data), "native roll control rejects disabled body");
        player.specRigidbody.enabled = true;
        Assert(!FullRunRollControlReady(null, data) && !FullRunRollControlReady(player, null)
            && !FullRunRollControlReady(player, new DungeonData(10, 10)), "native roll control retains world identity");
        GameManager.Instance.IsLoadingLevel = true;
        Assert(!FullRunRollControlReady(player, data), "native roll control waits for loading");
        GameManager.Instance.IsLoadingLevel = false;
        SpeculativeRigidbody body = player.specRigidbody;
        player.specRigidbody = null;
        Assert(!FullRunRollControlReady(player, data), "native roll control rejects missing body");
        player.specRigidbody = body;
        player.CenterPosition = new Vector2(3f, 3f);
        Vector2 origin = new Vector2(3.6875f, 3f), destination = new Vector2(8.6875f, 3f);
        player.forcedInput = new Vector2(1f, 0f); probe.combatHolding = true;
        Time.realtimeSinceStartup = 0f;
        IEnumerator walk = probe.WalkFullRunRollLaunch(origin, destination, 10f);
        Assert(walk.MoveNext() && walk.Current == null && player.forcedInput == Vector2.zero
            && player.usingForcedInput && !probe.combatHolding && probe.messages.Count == 0,
            "roll approach leaves planning frame with neutral input");
        player.CurrentInputState = PlayerInputState.NoInput;
        Assert(walk.MoveNext() && player.forcedInput == Vector2.zero && probe.endingWalkTicks == 0
            && probe.messages[0].Contains("phase=native-recovery")
            && probe.messages[0].Contains("nativeInput=NoInput")
            && probe.messages[0].Contains("clip=pitfall_return"),
            "roll approach waits for native recovery without moving or hiding animation");
        player.CurrentInputState = PlayerInputState.AllInput;
        player.spriteAnimator.CurrentClip.name = "idle";
        Assert(walk.MoveNext() && player.forcedInput == new Vector2(1f, 0f),
            "roll approach resumes ordinary input after native recovery");
        player.CenterPosition = origin; player.CurrentInputState = PlayerInputState.NoInput;
        Assert(walk.MoveNext() && player.forcedInput == Vector2.zero,
            "arrival proximity cannot bypass native recovery");
        player.CurrentInputState = PlayerInputState.AllInput;
        UnityEngine.Object.platforms = new MovingPlatform[0];
        body.PrimaryPixelCollider = null;
        Assert(walk.MoveNext(), "restored roll arrival still requires native platform clearance");
        Time.realtimeSinceStartup = 11f;
        bool timeout = false;
        try { walk.MoveNext(); } catch (TimeoutException) { timeout = true; }
        Assert(timeout, "roll recovery retains original absolute deadline");
        Assert(player.CenterPosition == origin && !player.IsFalling
            && player.CurrentInputState == PlayerInputState.AllInput && body.Velocity == Vector2.zero,
            "roll control never writes native recovery position or velocity");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
        player.CurrentInputState = PlayerInputState.FoyerInputOnly;
        player.AcceptingNonMotionInput = false;
        Assert(FullRunRollControlReady(player, data),
            "ending foyer input permits native roll motion without combat input");
        GameManager.Instance.PreventPausing = true;
        Assert(!FullRunRollControlReady(player, data), "ending roll retains native cutscene prevention");
        GameManager.Instance.PreventPausing = false;
        player.CurrentInputState = PlayerInputState.NoInput;
        Assert(!FullRunRollControlReady(player, data), "ending roll does not bypass pit return input");
        player.CurrentInputState = PlayerInputState.NoMovement;
        Assert(!FullRunRollControlReady(player, data), "ending roll does not bypass movement lock");
        player.CurrentInputState = PlayerInputState.FoyerInputOnly;
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.FOYER;
        Assert(!FullRunRollControlReady(player, data), "ending input exception excludes foyer lobby");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        Assert(!FullRunRollControlReady(player, data), "ending input exception excludes ordinary floor");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
        player.CenterPosition = new Vector2(3f, 3f);
        Time.realtimeSinceStartup = 0f;
        IEnumerator endingWalk = probe.WalkFullRunRollLaunch(origin, destination, 10f);
        Assert(endingWalk.MoveNext() && player.forcedInput == Vector2.zero && endingWalk.MoveNext()
            && player.forcedInput == new Vector2(1f, 0f), "ending roll approach resumes through native motion mode");
        Assert(player.CurrentInputState == PlayerInputState.FoyerInputOnly && !player.AcceptingNonMotionInput
            && body.Velocity == Vector2.zero, "ending roll exception does not rewrite native input or physics");
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        player.CurrentInputState = PlayerInputState.AllInput;
        player.AcceptingNonMotionInput = true;
        Time.realtimeSinceStartup = 0f;
    }
    private static void CircleBobRollChecks(string root)
    {
        RollOriginChecks();
        DungeonData data = new DungeonData(26, 24);
        PixelCollider start = new PixelCollider {
            UnitBottomLeft = new Vector2(14f, 5.4375f),
            UnitTopRight = new Vector2(23.9375f, 13.375f) };
        PixelCollider circle = new PixelCollider {
            UnitBottomLeft = new Vector2(10.4375f, 13.1875f),
            UnitTopRight = new Vector2(14.375f, 17.125f) };
        // Native RegenerateFromCircle uses integer pixel distance strictly below radius.
        circle.mask = delegate(IntVector2 pixel) {
            int dx = pixel.x - 167 - 32, dy = pixel.y - 211 - 32;
            return dx * dx + dy * dy < 32 * 32;
        };
        SpeculativeRigidbody island = new SpeculativeRigidbody { PrimaryPixelCollider = circle };
        DFGentleBob bob = new DFGentleBob { upPixels = 4, downPixels = 2,
            m_rigidbody = island, t = .5f };
        bob.m_transform = bob.transform; island.bob = bob;
        List<SpeculativeRigidbody> platforms = new List<SpeculativeRigidbody> {
            new SpeculativeRigidbody { PrimaryPixelCollider = start }, island };
        for (int x = 0; x < data.Width; x++) for (int y = 0; y < data.Height; y++)
        { data[x, y].type = CellType.PIT; data[x, y].platforms = platforms; }
        RealPlayProbe probe = Build(root, "ending-native-circle-bob", data, 5f,
            (3.48539019f + .2f) / 5f);
        int origin = probe.FullRunRegionAt(new Vector2(19.3f, 9.6f));
        int destination = probe.FullRunRegionAt(new Vector2(12.5f, 15.5f));
        Assert(origin != 0 && destination != 0 && origin != destination,
            "native circle bob has separate stable support regions");
        Assert(!FullRunWalkable(data, 11, 14) && FullRunWalkable(data, 12, 14)
            && FullRunWalkable(data, 11, 15),
            "native circle bob keeps curved whole-cycle support boundary");
        int coarseCount = probe.fullRunRollEdges.Count;
        Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup + 10f));
        Assert(probe.fullRunRollEdges.Count == coarseCount, "ordinary floor does not run ending refinement");
        probe.fullRunEndingEntered = true;
        probe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(-.5f, -.5f),
            UnitTopRight = new Vector2(.4375f, .4375f) };
        bool missingRoom = false;
        try { Drain(probe.RefineFullRunEndingRollGraph(null, Time.realtimeSinceStartup + 10f)); }
        catch (InvalidOperationException) { missingRoom = true; }
        Assert(missingRoom, "ending refinement rejects unknown native room");
        bool expired = false;
        try { Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup - 1f)); }
        catch (TimeoutException) { expired = true; }
        Assert(expired && probe.fullRunRollEdges.Count == coarseCount, "ending refinement retains caller deadline");
        Drain(probe.RefineFullRunEndingRollGraph(new RoomHandler(), Time.realtimeSinceStartup + 10f));
        Assert(probe.fullRunRollEdges.Count == coarseCount
            && probe.messages[probe.messages.Count - 1].Contains("attempts=0 added=0"),
            "ending refinement excludes unrelated rooms before candidate search");
        Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup + 10f));
        Assert(probe.fullRunRollEdges.Exists(delegate(FullRunRollEdge edge) {
            return edge.fromRegion == origin && edge.toRegion == destination;
        }), "native circle bob receives full-distance roll from starting platform");
        bool margins = true, distances = true, subcellLanding = false, pixelStarts = true;
        for (int i = coarseCount; i < probe.fullRunRollEdges.Count; i++)
        {
            FullRunRollEdge edge = probe.fullRunRollEdges[i];
            Vector2 f = edge.from - edge.from.ToIntVector2(VectorConversions.Floor).ToVector2();
            margins &= f.x >= .1f && f.x <= .9f && f.y >= .1f && f.y <= .9f;
            distances &= Math.Abs(Vector2.Distance(edge.from, edge.to) - 5f) < .0001f;
            pixelStarts &= Math.Abs(edge.from.x * 16f - Math.Round(edge.from.x * 16f)) < .0001f
                && Math.Abs(edge.from.y * 16f - Math.Round(edge.from.y * 16f)) < .0001f;
            Vector2 landingFraction = edge.to - edge.to.ToIntVector2(VectorConversions.Floor).ToVector2();
            // Ignore the half-pixel displacement introduced by snapping the launch point.
            subcellLanding |= Math.Abs(landingFraction.x - .5f) > .0625f
                || Math.Abs(landingFraction.y - .5f) > .0625f;
        }
        Assert(margins && distances, "ending refined candidates retain native distance and launch margins");
        Assert(subcellLanding, "ending refinement retains legal subcell landing candidates");
        Assert(pixelStarts, "ending refined launch points lie on the native hitbox lattice");
        FullRunRollEdge accepted = probe.fullRunRollEdges.Find(delegate(FullRunRollEdge edge) {
            return edge.fromRegion == origin && edge.toRegion == destination;
        });
        IntVector2 occupied = accepted.from.ToIntVector2(VectorConversions.Floor);
        data[occupied.x, occupied.y].isOccupied = true;
        Assert(probe.FullRunRollCandidate(data, accepted.from, accepted.direction, 5f, 3.48539019f, 80) == null,
            "shared refined candidate rejects occupied launch");
        data[occupied.x, occupied.y].isOccupied = false;
        probe.fullRunEndingHazards.Add(new FullRunEndingHazard { radial = true,
            center = accepted.to, radius = .1f });
        Assert(probe.FullRunRollCandidate(data, accepted.from, accepted.direction, 5f, 3.48539019f, 80) == null,
            "shared refined candidate cannot enter native ending hazard");
        probe.fullRunEndingHazards.Clear();
        int refinedCount = probe.fullRunRollEdges.Count;
        Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup + 10f));
        Assert(probe.fullRunRollEdges.Count == refinedCount, "ending refinement is bounded per region pair");
        int streamed = 0;
        bool streamedPair = true;
        Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup + 10f,
            delegate(FullRunRollEdge edge) {
                streamedPair &= edge.fromRegion == origin && edge.toRegion == destination;
                return ++streamed == 17;
            }, origin, destination));
        Assert(streamed == 17, "on-demand refinement searches beyond sixteen cached candidates");
        Assert(streamedPair && probe.fullRunRollEdges.Count == refinedCount,
            "on-demand refinement filters pair without expanding cached graph");
        float beforeStreamTime = Time.realtimeSinceStartup;
        bool streamExpired = false;
        try
        {
            Drain(probe.RefineFullRunEndingRollGraph(data.Room, beforeStreamTime + 10f,
                delegate(FullRunRollEdge edge) {
                    Time.realtimeSinceStartup = beforeStreamTime + 11f;
                    return false;
                }, origin, destination));
        }
        catch (TimeoutException) { streamExpired = true; }
        finally { Time.realtimeSinceStartup = beforeStreamTime; }
        Assert(streamExpired, "on-demand refinement retains deadline after rejected candidate");
        FullRunRollEdge seed = probe.fullRunRollEdges[coarseCount];
        probe.fullRunRollEdges.Clear();
        probe.fullRunRollEdges.Add(seed);
        Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup + 10f));
        int seedCopies = probe.fullRunRollEdges.FindAll(delegate(FullRunRollEdge edge) {
            return edge.from == seed.from && edge.to == seed.to;
        }).Count;
        Assert(seedCopies == 1, "ending refinement rejects duplicate before region pair is full");
        probe.fullRunRollEdges.Clear();
        data.roomAt = delegate(IntVector2 cell) { return cell.y <= 13 ? null : data.Room; };
        Drain(probe.RefineFullRunEndingRollGraph(data.Room, Time.realtimeSinceStartup + 10f));
        Assert(!probe.fullRunRollEdges.Exists(delegate(FullRunRollEdge edge) {
            return edge.fromRegion == origin && edge.toRegion == destination;
        }), "ending refinement rejects launch from another native room");
        data.roomAt = null;
    }
    private static void RoomGoalChecks()
    {
        DungeonData data = Gap(10, 3, 5);
        GameManager.Instance.Dungeon.data = data;
        RoomHandler room = new RoomHandler();
        Vector2 far = new Vector2(8.5f, 2.5f), near = new Vector2(2.5f, 2.5f);
        Vector2 current = new Vector2(1.2f, 2.5f), other = new Vector2(1.5f, 2.5f);
        room.area.UnitCenter = far;
        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPlayer.CurrentRoom = room;
        probe.combatPlayer.CenterPosition = current;
        probe.combatPlayer.usingForcedInput = true;
        probe.combatPlayer.forcedInput = new Vector2(0f, 1f);
        probe.fullRunFloorCells[room] = new List<Vector2> { far, near, other };
        Assert(probe.FullRunRoomGoal(room, far) == near,
            "combat goal stays on connected ground before shooting at island");
        bool[,] cached = probe.fullRunGoalReachable;
        Assert(probe.FullRunRoomGoal(room, far) == near && ReferenceEquals(cached, probe.fullRunGoalReachable),
            "unchanged walking component reuses goal topology");
        Assert(probe.combatPlayer.CenterPosition == current && probe.combatPlayer.usingForcedInput
            && probe.combatPlayer.forcedInput == new Vector2(0f, 1f)
            && data[3, 2].type == CellType.PIT && !data[3, 2].fallingPrevented,
            "combat goal choice does not change native input position or pit support");
        data[2, 2].isOccupied = true;
        Assert(probe.FullRunRoomGoal(room, far) == other, "connected combat goal still rejects occupied cells");
        data[1, 2].isOccupied = true;
        Assert(probe.FullRunRoomGoal(room, far) == current,
            "no eligible connected goal keeps current native position");
        data[1, 2].isOccupied = data[2, 2].isOccupied = false;
        probe.combatPathStart = new IntVector2(0, 2);
        PixelCollider obstacle = new PixelCollider {
            UnitBottomLeft = new Vector2(2f, 2f), UnitTopRight = new Vector2(3f, 3f) };
        probe.fullRunObstacles.Add(obstacle, new FullRunObstacle {
            body = new SpeculativeRigidbody(), collider = obstacle, playerMin = Vector2.zero, playerMax = Vector2.zero });
        Assert(probe.FullRunRoomGoal(room, far) == other, "connected combat goal retains obstacle filtering");
        probe.fullRunObstacles.Clear();
        probe.combatPlayer.CenterPosition = far;
        Assert(probe.FullRunRoomGoal(room, near) == far && !ReferenceEquals(cached, probe.fullRunGoalReachable),
            "combat goal cache follows a new native landing region");
        RoomHandler next = new RoomHandler();
        next.area.UnitCenter = far;
        probe.fullRunFloorCells[next] = new List<Vector2> { far, near };
        probe.combatPlayer.CenterPosition = current;
        Assert(probe.FullRunRoomGoal(next, far) == far,
            "cross-room goal retains original selection and pit planner");
        probe.combatPlayer.CurrentRoom = next;
        Assert(probe.FullRunRoomGoal(next, far) == near && probe.fullRunGoalRoom == next,
            "new current room refreshes combat goal topology");
        probe.combatPlayer.CenterPosition = new Vector2(4.5f, 2.5f);
        Assert(probe.FullRunRoomGoal(next, far) == far && probe.fullRunGoalReachable == null,
            "unknown current support does not invent combat connectivity");
        probe.combatPlayer.CenterPosition = new Vector2(-1f, 2f);
        Assert(probe.FullRunRoomGoal(next, far) == far, "outside current cell keeps original goal fallback");
        probe.combatPlayer.CenterPosition = current;
        probe.FullRunRoomGoal(next, far);
        for (int x = 3; x <= 5; x++) data[x, 2].fallingPrevented = true;
        probe.fullRunGoalRoom = null; probe.fullRunGoalReachable = null;
        Assert(probe.FullRunRoomGoal(next, far) == far,
            "topology invalidation recognizes a newly supported native bridge");
    }
    private static void CombatTargetChecks()
    {
        DungeonData data = new DungeonData(30, 12);
        GameManager.Instance.Dungeon.data = data;
        RoomHandler room = data.Room;
        RealPlayProbe probe = new RealPlayProbe { FullRunMode = true };
        Vector2 here = new Vector2(5.5f, 5.5f), aim = new Vector2(7.5f, 5.5f);
        Vector2 edge = new Vector2(6.5f, 5.5f), side = new Vector2(2.5f, 8.5f);
        Vector2 tangent = new Vector2(0f, 1f), away = new Vector2(-1f, 0f);
        probe.combatPlayer.CurrentRoom = room;
        probe.combatPlayer.CenterPosition = here;
        probe.fullRunFloorCells[room] = new List<Vector2> { here, edge, side };
        probe.combatLineClear = false;
        bool approach;
        Vector2 goal = probe.CombatTargetGoal(room, here, aim, away, ref tangent, out approach);
        Assert(!approach && goal == side, "unreachable in-range target keeps moving on connected ground");
        Vector2 moved = new Vector2(4.5f, 6.5f);
        probe.combatPlayer.CenterPosition = moved;
        goal = probe.CombatTargetGoal(room, moved, aim, away, ref tangent, out approach);
        Assert(!approach && goal != edge, "unreachable target does not pull a moving strafe back to edge");
        probe.combatPlayer.CenterPosition = here;
        goal = probe.CombatTargetGoal(room, here, new Vector2(20.5f, 5.5f), away, ref tangent, out approach);
        Assert(approach && goal == edge, "distant unreachable target still approaches into range");
        probe.combatLineTest = delegate(Vector2 from, Vector2 to) { return from == edge; };
        goal = probe.CombatTargetGoal(room, here, aim, away, ref tangent, out approach);
        Assert(approach && goal == edge, "obstructed reachable target retains native approach");
        probe.combatLineTest = null;
        probe.combatLineClear = true;
        goal = probe.CombatTargetGoal(room, here, aim, away, ref tangent, out approach);
        Assert(!approach && goal == side, "clear close target retains strafe and retreat");
        goal = probe.CombatTargetGoal(room, here, new Vector2(20.5f, 5.5f), away, ref tangent, out approach);
        Assert(approach && goal == edge, "clear distant target retains approach");
        Vector2 reverse = new Vector2(5.5f, 2.5f);
        probe.fullRunFloorCells[room] = new List<Vector2> { here, reverse };
        goal = probe.CombatTargetGoal(room, here, aim, away, ref tangent, out approach);
        Assert(!approach && tangent == new Vector2(0f, -1f) && goal == reverse,
            "blocked strafe reverses tangent on connected ground");
        Assert(probe.combatPlayer.CenterPosition == here && !probe.combatPlayer.usingForcedInput
            && !probe.combatPlayer.IsDodgeRolling, "combat target planning does not mutate native player");
    }
    private bool Connects(Vector2 from, Vector2 to)
    {
        int a = FullRunRegionAt(from), b = FullRunRegionAt(to);
        return fullRunRollEdges.Exists(delegate(FullRunRollEdge edge) { return edge.fromRegion == a && edge.toRegion == b; });
    }
    private static void AimChecks()
    {
        Vector2 origin = Vector2.zero, bodyCentre = new Vector2(3f, 8f);
        AIActor target = new AIActor {
            specRigidbody = new SpeculativeRigidbody { UnitCenter = bodyCentre },
            healthHaver = new HealthHaver()
        };
        Assert(FullRunAimPoint(target, origin) == bodyCentre, "unrestricted target retains body aim");
        PixelCollider heart = new PixelCollider { UnitCenter = new Vector2(1f, 6f) };
        PixelCollider far = new PixelCollider { UnitCenter = new Vector2(1f, 9f) };
        List<PixelCollider> allowed = new List<PixelCollider> { far, heart };
        target.healthHaver.DamageableColliders = allowed;
        Assert(FullRunAimPoint(target, origin) == heart.UnitCenter, "restricted target aims at nearest allowed weak point");
        heart.Enabled = false;
        Assert(FullRunAimPoint(target, origin) == far.UnitCenter, "disabled weak point is not selected");
        far.Enabled = false;
        Assert(FullRunAimPoint(target, origin) == bodyCentre, "all disabled weak points retain fallback");
        Assert(allowed.Count == 2 && allowed[0] == far && allowed[1] == heart
            && !far.Enabled && !heart.Enabled && target.specRigidbody.UnitCenter == bodyCentre,
            "aim selection does not modify native damage or geometry");
        allowed.Clear(); allowed.Add(null);
        Assert(FullRunAimPoint(target, origin) == bodyCentre, "null weak point retains fallback");
        allowed.Clear();
        Assert(FullRunAimPoint(target, origin) == bodyCentre, "empty weak point list retains fallback");
        target.healthHaver = null;
        Assert(FullRunAimPoint(target, origin) == bodyCentre, "missing health retains body aim");
    }
    private static void InputReleaseChecks()
    {
        WalkingSearchChecks();
        AimChecks();
        Assert(!FullRunRoomClear(0, false, true, false, false, false), "unseen boss cannot be treated as cleared");
        Assert(!FullRunRoomClear(0, false, true, true, false, true), "running intro cannot be treated as cleared");
        Assert(!FullRunRoomClear(0, false, true, true, true, false), "input-locked room cannot be treated as cleared");
        Assert(!FullRunRoomClear(1, false, true, true, false, false), "living enemies still prevent clear");
        Assert(!FullRunRoomClear(0, true, true, true, false, false), "sealed room still prevents clear");
        Assert(FullRunRoomClear(0, false, true, true, false, false), "observed defeated boss may clear after intro");
        Assert(FullRunRoomClear(0, false, false, false, false, false), "ordinary empty room may clear");
        RealPlayProbe probe = new RealPlayProbe();
        PlayerController player = probe.combatPlayer;
        player.IsInputOverridden = true; player.usingForcedInput = true;
        player.forcedInput = new Vector2(1f, 1f);
        player.forceFire = player.forceFireDown = player.forceFireUp = true;
        player.forceAimPoint = new Vector2(2f, 3f);
        instance = null;
        SuspendFullRunInput(player);
        Assert(player.usingForcedInput, "no probe leaves native player untouched");
        instance = probe; probe.combatActive = true; probe.combatHolding = true;
        SuspendFullRunInput(player);
        Assert(player.usingForcedInput && probe.combatHolding, "original combat mode is unchanged");
        probe.FullRunMode = true; probe.combatActive = false;
        SuspendFullRunInput(player);
        Assert(player.usingForcedInput, "inactive driver does not release another controller's input");
        probe.combatActive = true;
        PlayerController other = new PlayerController { IsInputOverridden = true, usingForcedInput = true };
        SuspendFullRunInput(other);
        Assert(other.usingForcedInput, "other player is never modified");
        player.IsInputOverridden = false;
        SuspendFullRunInput(player);
        Assert(player.usingForcedInput && player.forceFire, "unlocked driver commands remain active");
        player.IsInputOverridden = true;
        SuspendFullRunInput(player);
        Assert(!player.usingForcedInput && player.forcedInput.x == 0f && player.forcedInput.y == 0f,
            "native input override releases driver movement");
        Assert(!player.forceFire && !player.forceFireDown && !player.forceFireUp
            && !player.forceAimPoint.HasValue && !probe.combatHolding,
            "native input override releases driver fire and aim");
        Assert(player.IsInputOverridden, "driver does not clear native input override");
        instance = null;
    }
    private static void ObstacleChecks()
    {
        Vector2 low = new Vector2(10f, 10f), high = new Vector2(12f, 11f);
        Vector2 playerLow = new Vector2(-.4f, -1f), playerHigh = new Vector2(.7f, .2f);
        Vector2 outside = new Vector2(8f, 8f);
        Assert(!FullRunObstacleAllows(new Vector2(11f, 11.9f), outside, low, high, playerLow, playerHigh),
            "asymmetric player bottom blocks a route above a low corpse");
        Assert(FullRunObstacleAllows(new Vector2(11f, 12.2f), outside, low, high, playerLow, playerHigh),
            "route outside actual player clearance remains usable");
        Assert(!FullRunObstacleAllows(new Vector2(9.3f, 10.5f), outside, low, high, playerLow, playerHigh),
            "player right extent expands obstacle toward its left");
        Vector2 inside = new Vector2(11f, 11f);
        Assert(FullRunObstacleAllows(new Vector2(11f, 11.9f), inside, low, high, playerLow, playerHigh),
            "starting within clearance can move outward");
        Assert(!FullRunObstacleAllows(inside, inside, low, high, playerLow, playerHigh),
            "unchanged clearance depth is not an escape");
        Assert(!FullRunObstacleAllows(new Vector2(11f, 11f), new Vector2(11f, 11.9f),
            low, high, playerLow, playerHigh), "escape cannot move deeper into an obstacle");

        RealPlayProbe probe = new RealPlayProbe();
        probe.combatPathStart = new IntVector2(0, 0);
        SpeculativeRigidbody body = new SpeculativeRigidbody();
        PixelCollider first = new PixelCollider { UnitBottomLeft = low, UnitTopRight = high };
        PixelCollider second = new PixelCollider { UnitBottomLeft = new Vector2(20f, 10f), UnitTopRight = new Vector2(22f, 11f) };
        PixelCollider own = new PixelCollider { UnitBottomLeft = playerLow, UnitTopRight = playerHigh };
        CollisionData collision = new CollisionData { OtherRigidbody = body, MyPixelCollider = own, OtherPixelCollider = first };
        probe.ObserveFullRunObstacle(collision);
        collision.OtherPixelCollider = second;
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.fullRunObstacles.Count == 2 && !probe.FullRunCellAllowed(new IntVector2(11, 11))
            && !probe.FullRunCellAllowed(new IntVector2(21, 11)), "two colliders on one body both block their own region");
        probe.combatPath.Add(Vector2.zero);
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.combatPath.Count == 1, "unchanged repeated collision does not discard the path");
        own.UnitBottomLeft = new Vector2(-.4f, -1.5f);
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.combatPath.Count == 0 && probe.fullRunObstacles[second].playerMin.y == -1.5f,
            "new larger player extent invalidates the path");
        second.Enabled = false;
        Assert(probe.FullRunCellAllowed(new IntVector2(21, 11)), "disabled collider no longer blocks");
        second.Enabled = true; second.IsTrigger = true;
        Assert(probe.FullRunCellAllowed(new IntVector2(21, 11)), "trigger collider no longer blocks");
        second.IsTrigger = false; body.gameObject.activeInHierarchy = false;
        Assert(probe.FullRunCellAllowed(new IntVector2(21, 11)), "inactive body no longer blocks");
        body.gameObject.activeInHierarchy = true; body.aiActor = new AIActor(); body.healthHaver = new HealthHaver();
        Assert(probe.FullRunCellAllowed(new IntVector2(21, 11)), "revived actor does not leave a static obstacle");
        body.healthHaver.IsDead = true;
        Assert(!probe.FullRunCellAllowed(new IntVector2(21, 11)), "dead actor retains actual active collision clearance");
        probe.fullRunObstacles.Clear();
        body.aiActor = null; body.component = new Projectile();
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.fullRunObstacles.Count == 0, "projectile is not cached as a static obstacle");
        body.component = new PlayerController();
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.fullRunObstacles.Count == 0, "player is not cached as a static obstacle");
        body.component = null; body.parentComponent = new DungeonDoorController();
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.fullRunObstacles.Count == 0, "native door is not cached as a permanent obstacle");
        body.parentComponent = null; collision.IsTriggerCollision = true;
        probe.ObserveFullRunObstacle(collision);
        Assert(probe.fullRunObstacles.Count == 0, "trigger collision creates no obstacle");

        // Reproduce a hollow polygon whose upper AABB edge falsely suggests escape.
        PixelCollider stairs = new PixelCollider {
            UnitBottomLeft = new Vector2(354.9f, 248.4f),
            UnitTopRight = new Vector2(373.9f, 269.1f),
            mask = delegate(IntVector2 pixel) {
                return pixel.y >= 262 * 16 && pixel.y <= 264 * 16
                    && pixel.x >= 358 * 16 && pixel.x <= 371 * 16;
            }
        };
        probe.fullRunObstacles.Add(stairs, new FullRunObstacle {
            body = new SpeculativeRigidbody(), collider = stairs,
            playerMin = new Vector2(-.4f, -.6f), playerMax = new Vector2(.4f, -.4f)
        });
        probe.combatPathStart = new IntVector2(364, 262);
        Assert(!probe.FullRunCellAllowed(new IntVector2(364, 263)),
            "stair solid pixels block false upward AABB escape");
        Assert(probe.FullRunCellAllowed(new IntVector2(363, 261))
            && probe.FullRunCellAllowed(new IntVector2(365, 261))
            && probe.FullRunCellAllowed(new IntVector2(356, 263))
            && probe.FullRunCellAllowed(new IntVector2(372, 263)),
            "stair polygon leaves both lateral approaches and side passages open");
    }
    private static void ThroneInputChecks()
    {
        RealPlayProbe p = new RealPlayProbe { FullRunMode = true };
        p.role = "A";
        DungeonData data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        GameManager.Instance.IsLoadingLevel = false;
        PlayerController player = p.combatPlayer;
        player.CurrentRoom = data.Room;
        player.CenterPosition = new Vector2(4.5f, 3.5f);
        player.CurrentGun = new Gun { DefaultModule = new ProjectileModule { cooldownTime = .3f } };
        MajorBreakable throne = new MajorBreakable { CenterPoint = new Vector2(4.5f, 5.5f) };
        SpeculativeRigidbody body = new SpeculativeRigidbody { name = "BulletKingThrone", component = throne };
        PixelCollider collider = new PixelCollider { UnitBottomLeft = new Vector2(4f, 5f), UnitTopRight = new Vector2(5f, 6f) };
        p.fullRunClearedBossRooms.Add(data.Room);
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne must be observed");
        p.fullRunObstacles[collider] = new FullRunObstacle { body = body, collider = collider };
        p.fullRunClearedBossRooms.Add(data.Room); p.FullRunMode = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne full run only");
        p.FullRunMode = true; p.fullRunClearedBossRooms.Clear();
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne requires cleared boss room");
        p.fullRunClearedBossRooms.Add(data.Room);
        p.role = "B";
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne host input only"); p.role = "A";
        Assert(!p.FireFullRunThroneObstacle("fight", 0), "throne walk only");
        Assert(!p.FireFullRunThroneObstacle("walk", 1), "throne no living enemies");
        p.combatPath.Add(Vector2.zero);
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne preserves available path"); p.combatPath.Clear();
        player.IsInputOverridden = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne respects native override"); player.IsInputOverridden = false;
        player.IsDodgeRolling = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne respects dodge"); player.IsDodgeRolling = false;
        player.IsGhost = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne no ghost input"); player.IsGhost = false;
        player.IsFalling = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne no falling input"); player.IsFalling = false;
        player.healthHaver.IsDead = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne no dead input"); player.healthHaver.IsDead = false;
        p.testLocalDowned = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne no downed input"); p.testLocalDowned = false;
        player.AcceptingNonMotionInput = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne requires nonmotion input"); player.AcceptingNonMotionInput = true;
        player.CurrentInputState = PlayerInputState.NoInput;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne requires all input"); player.CurrentInputState = PlayerInputState.AllInput;
        body.name = "BulletKingWall_layer_003";
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne exact observed name"); body.name = "BulletKingThrone";
        body.aiActor = new AIActor();
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne not actor"); body.aiActor = null;
        body.enabled = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne active body"); body.enabled = true;
        body.CollideWithOthers = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne colliding body"); body.CollideWithOthers = true;
        body.gameObject.activeInHierarchy = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne active hierarchy"); body.gameObject.activeInHierarchy = true;
        collider.Enabled = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne active collider"); collider.Enabled = true;
        collider.IsTrigger = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne not trigger"); collider.IsTrigger = false;
        throne.enabled = false;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne active breakable"); throne.enabled = true;
        throne.IsDestroyed = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne native destruction stops input"); throne.IsDestroyed = false;
        throne.OnlyExplosions = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne must accept bullets"); throne.OnlyExplosions = false;
        throne.TemporarilyInvulnerable = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne respects invulnerability"); throne.TemporarilyInvulnerable = false;
        throne.MinHitPointsFromNonExplosions = 1f;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne bullets must finish break"); throne.MinHitPointsFromNonExplosions = 0f;
        throne.IsSecretDoor = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne no secret door"); throne.IsSecretDoor = false;
        throne.CenterPoint = new Vector2(4.5f, 10.5f);
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne nearby only");
        throne.CenterPoint = new Vector2(4.5f, 5.5f);
        data.wrongRoomX = 4;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne same native room"); data.wrongRoomX = -1;
        throne.CenterPoint = new Vector2(-.5f, 5.5f);
        data.roomAt = delegate(IntVector2 cell) { return data.Room; };
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne bounded native room"); data.roomAt = null;
        throne.CenterPoint = new Vector2(float.NaN, 5.5f);
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne finite target");
        throne.CenterPoint = new Vector2(4.5f, 5.5f);
        GameManager.Instance.IsLoadingLevel = true;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne no loading input"); GameManager.Instance.IsLoadingLevel = false;
        Gun gun = player.CurrentGun; player.CurrentGun = null;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne requires gun"); player.CurrentGun = gun;
        p.fullRunBarrelRouteData = data;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne preserves barrel fire guard");
        p.fullRunBarrelRouteData = null;
        Time.realtimeSinceStartup = 1f;
        player.forcedInput = new Vector2(1f, 0f); p.combatAvoidUntil = 5f;
        Assert(p.FireFullRunThroneObstacle("walk", 0) && p.combatHolding
            && player.forceAimPoint == throne.CenterPoint && player.CurrentGun.lastAim == throne.CenterPoint
            && player.forcedInput == Vector2.zero && p.combatAvoidUntil == 0f
            && throne.HitPoints == 50f && !throne.IsDestroyed && collider.Enabled,
            "throne uses aim and trigger without native mutation");
        p.CombatTrigger(false);
        Time.realtimeSinceStartup = 1.1f;
        Assert(p.FireFullRunThroneObstacle("walk", 0) && !p.combatHolding, "throne respects gun cooldown");
        Time.realtimeSinceStartup = 1.5f; player.CurrentGun.IsReloading = true;
        Assert(p.FireFullRunThroneObstacle("walk", 0) && !p.combatHolding, "throne respects reload");
        player.CurrentGun.IsReloading = false;
        Assert(p.FireFullRunThroneObstacle("walk", 0) && p.combatHolding, "throne input resumes after reload");
        p.CombatTrigger(false); body.component = null;
        Assert(!p.FireFullRunThroneObstacle("walk", 0), "throne requires native breakable");
        GameManager.Instance.Dungeon.data = null;
    }
    private static void ArrivalChecks()
    {
        RealPlayProbe probe = new RealPlayProbe();
        PlayerController player = probe.combatPlayer;
        player.CenterPosition = new Vector2(3.5f, 8.5f);
        Time.realtimeSinceStartup = 0f;
        GameManager.Instance.Dungeon.data = new DungeonData(10, 12);
        UnityEngine.Object.arrivals = new ElevatorArrivalController[0];
        Assert(!probe.FullRunLeaveArrivalElevator(75f).MoveNext(), "no arrival elevator leaves driver unchanged");
        ElevatorArrivalController arrival = new ElevatorArrivalController();
        arrival.spawnTransform.position = player.CenterPosition;
        UnityEngine.Object.arrivals = new ElevatorArrivalController[] { arrival };
        arrival.elevatorFloor.activeInHierarchy = false;
        Assert(!probe.FullRunLeaveArrivalElevator(75f).MoveNext(), "closed arrival elevator is not entered");
        arrival.elevatorFloor.activeInHierarchy = true;
        arrival.spawnTransform.position = new Vector2(3.5f, 30f);
        Assert(!probe.FullRunLeaveArrivalElevator(75f).MoveNext(), "distant arrival elevator is ignored");
        arrival.spawnTransform.position = player.CenterPosition;
        UnityEngine.Object.arrivals = new ElevatorArrivalController[] { arrival, arrival };
        bool rejected = false;
        try { probe.FullRunLeaveArrivalElevator(75f).MoveNext(); }
        catch (InvalidOperationException) { rejected = true; }
        Assert(rejected, "ambiguous arrival elevators fail closed");
        UnityEngine.Object.arrivals = new ElevatorArrivalController[] { arrival };
        GameManager.Instance.Dungeon.data[3, 5].type = CellType.PIT;
        rejected = false;
        try { probe.FullRunLeaveArrivalElevator(75f).MoveNext(); }
        catch (InvalidOperationException) { rejected = true; }
        Assert(rejected && !player.usingForcedInput, "unsupported arrival exit fails before movement");
        GameManager.Instance.Dungeon.data[3, 5].fallingPrevented = true;
        player.IsInputOverridden = true;
        IEnumerator walk = probe.FullRunLeaveArrivalElevator(75f);
        Assert(walk.MoveNext() && !player.usingForcedInput && player.forcedInput == Vector2.zero
            && player.IsInputOverridden, "arrival exit preserves native input lock");
        player.IsInputOverridden = false;
        Assert(walk.MoveNext() && player.forcedInput == new Vector2(0f, -1f)
            && player.CenterPosition == arrival.spawnTransform.position, "arrival exit commands south without writing position");
        int steps = 0;
        while (true)
        {
            // Substitute native movement only; the extracted coroutine must not move the player.
            player.CenterPosition += player.forcedInput * .1f;
            Time.realtimeSinceStartup += .02f;
            if (!walk.MoveNext()) break;
            if (++steps > 100) throw new InvalidOperationException("Arrival fixture did not terminate");
        }
        Assert(player.CenterPosition.y <= 2.2f && !player.usingForcedInput && player.forcedInput == Vector2.zero,
            "arrival exit finishes and releases driver input");
        player.CenterPosition = arrival.spawnTransform.position;
        Time.realtimeSinceStartup = 76f;
        rejected = false;
        try { probe.FullRunLeaveArrivalElevator(75f).MoveNext(); }
        catch (TimeoutException) { rejected = true; }
        Assert(rejected && !player.usingForcedInput, "arrival exit retains original deadline and cleans up on timeout");
        Time.realtimeSinceStartup = 0f;
        player.healthHaver.IsDead = true;
        rejected = false;
        try { probe.FullRunLeaveArrivalElevator(75f).MoveNext(); }
        catch (InvalidOperationException) { rejected = true; }
        Assert(rejected && !player.usingForcedInput, "arrival exit cannot pass a dead player");
        UnityEngine.Object.arrivals = new ElevatorArrivalController[0];
    }
    private static void BossExitChecks(string root)
    {
        RoomHandler boss = new RoomHandler(), next = new RoomHandler();
        boss.connectedRooms.Add(next);
        DungeonData data = new DungeonData(20, 20);
        data.roomAt = delegate(IntVector2 cell) { return cell.x < 10 ? boss : next; };
        PlayerController player = new PlayerController { CurrentRoom = next };
        player.specRigidbody.UnitCenter = new Vector2(12.5f, 2.5f);
        Func<bool> arrived = delegate { return FullRunBossExitArrived(boss, next, data, data, player, 4, 4, false, false); };
        Assert(arrived(), "egress accepts living native body and room agreement");
        player.specRigidbody.UnitCenter = new Vector2(8.5f, 2.5f);
        Assert(!arrived(), "egress rejects a body still inside the boss room");
        player.specRigidbody.UnitCenter = new Vector2(12.5f, 2.5f);
        player.CurrentRoom = boss;
        Assert(!arrived(), "egress rejects stale CurrentRoom despite body arrival");
        player.CurrentRoom = next;
        Assert(!FullRunBossExitArrived(boss, next, new DungeonData(20, 20), data, player, 4, 4, false, false),
            "egress rejects a different native dungeon");
        Assert(!FullRunBossExitArrived(boss, next, data, data, player, 4, 5, false, false),
            "egress rejects a changed network floor");
        Assert(!FullRunBossExitArrived(boss, next, data, data, player, 4, 4, true, false), "egress rejects native loading");
        Assert(!FullRunBossExitArrived(boss, next, data, data, player, 4, 4, false, true), "egress rejects local downed state");
        boss.connectedRooms.Clear();
        Assert(!arrived(), "egress requires a native adjacent connection");
        boss.connectedRooms.Add(next);
        player.healthHaver.IsDead = true;
        Assert(!arrived(), "egress rejects native death");
        player.healthHaver.IsDead = false; player.IsGhost = true;
        Assert(!arrived(), "egress rejects a ghost crossing");
        player.IsGhost = false; player.IsFalling = true;
        Assert(!arrived(), "egress rejects falling into the adjacent room");
        player.IsFalling = false; player.IsInputOverridden = true;
        Assert(!arrived(), "egress rejects native input override");
        player.IsInputOverridden = false;
        player.specRigidbody.UnitCenter = new Vector2(100.5f, 2.5f);
        Assert(!arrived(), "egress rejects nearest-room fallback outside map");
        player.specRigidbody.UnitCenter = new Vector2(float.NaN, 2.5f);
        Assert(!arrived(), "egress rejects nonfinite body position");
        player.specRigidbody = null;
        Assert(!arrived(), "egress rejects missing native body");
        Assert(!FullRunBossExitArrived(boss, next, data, data, null, 4, 4, false, false), "egress rejects missing player");

        RealPlayProbe probe = new RealPlayProbe { output = root };
        Assert(!probe.FinishFullRunBossExits(5), "no observed boss exits cannot pass full-run evidence");
        Assert(probe.messages.Contains("FULLRUN OldKing-egress UNCOVERED: no Old King exit observed"),
            "five-floor evidence does not manufacture Old King coverage");
        for (int floor = 1; floor <= 5; floor++)
            probe.fullRunBossExits.Add(new FullRunBossExit { floor = floor, status = "PASS",
                sourceName = "boss\t" + floor, targetName = "exit\n" + floor, startPosition = "1,1" });
        Assert(probe.FinishFullRunBossExits(5), "all five distinct observed boss exits can pass");
        string[] rows = File.ReadAllLines(Path.Combine(root, "boss-egress.tsv"));
        Assert(rows.Length == 6 && rows[1].Split('\t').Length == 10 && rows[1].Contains("boss 1"),
            "boss egress receipt retains a parseable per-peer row for each floor");
        probe.fullRunBossExits[4].status = "PENDING";
        probe.fullRunBossExit = probe.fullRunBossExits[4];
        Assert(!probe.FinishFullRunBossExits(5) && probe.fullRunBossExits[4].status == "FAIL",
            "interrupted egress records failure");
        Assert(probe.fullRunBossExit == null, "finalization stops egress observation before log shutdown");
        probe.fullRunBossExits[4].status = "PASS"; probe.fullRunBossExits[4].floor = 4;
        Assert(!probe.FinishFullRunBossExits(5), "duplicate floor cannot satisfy missing egress coverage");
        probe.fullRunBossExits[4].floor = 6;
        Assert(!probe.FinishFullRunBossExits(5), "out-of-scope floor cannot satisfy main-route egress coverage");
        probe.fullRunBossExits.RemoveAt(4);
        Assert(!probe.FinishFullRunBossExits(5), "partial normal route retains missing coverage");
    }
    private static void FireplaceChecks(string root)
    {
        DungeonData data = new DungeonData(10, 10);
        RoomHandler room = data.Room;
        Vector2 from = new Vector2(3.5f, 1.5f), fire = new Vector2(3.5f, 6.5f);
        Assert(FullRunFireplaceShot(data, room, from, fire), "fireplace admits clear straight candidate");
        Assert(!FullRunFireplaceShot(data, room, from, new Vector2(4.5f, 6.5f)), "fireplace rejects sideways candidate");
        Assert(!FullRunFireplaceShot(data, room, fire, from), "fireplace rejects backwards candidate");
        Assert(!FullRunFireplaceShot(data, room, from, new Vector2(3.5f, 60f)), "fireplace rejects unbounded candidate");
        Assert(!FullRunFireplaceShot(data, room, new Vector2(float.NaN, 0f), fire), "fireplace rejects nonfinite candidate");
        data[3, 4].type = CellType.WALL;
        Assert(!FullRunFireplaceShot(data, room, from, fire), "fireplace rejects wall in candidate");
        data[3, 4].type = CellType.PIT;
        Assert(!FullRunFireplaceShot(data, room, from, fire), "fireplace rejects pit in candidate");
        data[3, 4].type = CellType.FLOOR; data[3, 4].isOccupied = true;
        Assert(!FullRunFireplaceShot(data, room, from, fire), "fireplace rejects occupied candidate");
        data[3, 4].isOccupied = false; data[3, 6].isOccupied = true; data[3, 6].IsFireplaceCell = true;
        Assert(FullRunFireplaceShot(data, room, from, fire), "fireplace admits native occupied fire cell");
        data.roomAt = delegate(IntVector2 cell) { return cell.y == 4 ? new RoomHandler() : room; };
        Assert(!FullRunFireplaceShot(data, room, from, fire), "fireplace candidate cannot cross room identity");
        data.roomAt = null;
        FireplaceController fireplace = new FireplaceController();
        Assert(!FullRunFireplaceExtinguished(fireplace), "fireplace burning cannot pass");
        fireplace.FireObject.activeSelf = false;
        Assert(!FullRunFireplaceExtinguished(fireplace), "fireplace fire hidden but grate solid cannot pass");
        fireplace.GrateRigidbody.enabled = false;
        Assert(FullRunFireplaceExtinguished(fireplace), "fireplace extinguish requires both native states");
        fireplace.FireObject.activeSelf = true;
        Assert(!FullRunFireplaceExtinguished(fireplace), "fireplace grate alone cannot pass");
        Assert(!FullRunFireplaceExtinguished(null), "fireplace absence cannot pass");
        GameManager.Instance.Dungeon.data = data;
        RoomHandler fireplaceRoom;
        room.hierarchyParent = new Transform();
        data.rooms.Add(room);
        fireplace.transform.position = new Vector2(3f, 3f);
        fireplace.gameObject.activeInHierarchy = false;
        room.hierarchyParent.fireplaces.Add(fireplace);
        Assert(FindFullRunFireplace(data, out fireplaceRoom) == fireplace && fireplaceRoom == room,
            "fireplace discovery includes inactive current-room hierarchy");
        Assert(!fireplace.gameObject.activeInHierarchy,
            "fireplace discovery does not activate native objects");
        data.wrongRoomX = 3;
        Assert(FindFullRunFireplace(data, out fireplaceRoom) == null && fireplaceRoom == null,
            "fireplace discovery rejects wrong geometric room");
        data.wrongRoomX = -1;
        GameManager.Instance.Dungeon.data = new DungeonData(10, 10);
        Assert(FindFullRunFireplace(data, out fireplaceRoom) == null && fireplaceRoom == null,
            "fireplace discovery rejects replaced dungeon");
        GameManager.Instance.Dungeon.data = data;
        room.hierarchyParent.fireplaces.Add(new FireplaceController());
        Assert(FindFullRunFireplace(data, out fireplaceRoom) == null && fireplaceRoom == null,
            "ambiguous fireplaces cannot select arbitrary room");
        room.hierarchyParent.fireplaces.RemoveAt(1);
        fireplace.transform.position = new Vector2(-3f, -3f);
        Assert(FindFullRunFireplace(data, out fireplaceRoom) == null && fireplaceRoom == null,
            "fireplace discovery rejects out-of-bounds objects");
        room.hierarchyParent.fireplaces.Clear();
        Assert(FindFullRunFireplace(data, out fireplaceRoom) == null && fireplaceRoom == null,
            "empty current-room hierarchy cannot borrow resource prefab");
        Vector2 finalPoint = new Vector2(141f, 174.5f);
        List<Vector2> finalPath = new List<Vector2> { finalPoint };
        Assert(CombatAdvancePath(finalPath, 0, new Vector2(141.4f, 174.5f), finalPoint, .2f) == 0,
            "interaction final leg cannot stop in coarse arrival gap");
        Assert(CombatAdvancePath(finalPath, 0, new Vector2(141.4f, 174.5f), finalPoint, .55f) == 1,
            "ordinary combat retains coarse arrival");
        Assert(CombatAdvancePath(finalPath, 0, new Vector2(141.125f, 174.5f), finalPoint, .2f) == 1,
            "interaction final leg advances within precise arrival");
        List<Vector2> cornerPath = new List<Vector2> { new Vector2(140f, 174.5f), finalPoint };
        Assert(CombatAdvancePath(cornerPath, 0, new Vector2(140.4f, 174.5f), finalPoint, .2f) == 1,
            "interaction precision leaves intermediate waypoints coarse");
        Assert(CombatAdvancePath(new List<Vector2> { new Vector2(140f, 174.5f) }, 0,
            new Vector2(140.4f, 174.5f), finalPoint, .2f) == 1,
            "incomplete path endpoint is not the requested final point");
        Assert(CombatAdvancePath(finalPath, 0, new Vector2(141.25f, 174.5f), finalPoint, .25f) == 0,
            "final path arrival retains strict tolerance boundary");
        Assert(CombatAdvancePath(finalPath, 1, finalPoint, finalPoint, .2f) == 1,
            "completed path remains completed");
        Assert(CombatAdvancePath(new List<Vector2>(), 0, finalPoint, finalPoint, .2f) == 0,
            "empty path does not manufacture arrival");
        PlayerController player = new PlayerController { CurrentRoom = room, CenterPosition = from };
        player.specRigidbody.UnitCenter = from;
        FixedInteractable target = new FixedInteractable();
        room.interactionTarget = target;
        GameManager.Instance.Dungeon.data = data;
        Func<bool> ready = delegate { return FullRunInteractionReady(player, data, room, target); };
        Assert(ready(), "interaction admits real nearest target");
        Vector2 candidate = new Vector2(from.x + 2f, from.y);
        FixedInteractable competing = new FixedInteractable();
        room.nearestAt = delegate(Vector2 point) {
            return point.x == candidate.x && point.y == candidate.y ? target : competing;
        };
        Assert(!ready(), "interaction remains blocked by competing nearest at current position");
        Assert(FullRunNearestInteraction(room, target, player, candidate),
            "candidate evaluates native nearest at proposed point instead of current position");
        Assert(!FullRunNearestInteraction(room, target, player, from),
            "candidate rejects nearby competing interactable");
        Assert(!FullRunNearestInteraction(room, target, player, new Vector2(float.NaN, from.y)),
            "candidate rejects nonfinite point");
        Assert(!FullRunNearestInteraction(room, target, player, new Vector2(from.x, float.PositiveInfinity)),
            "candidate rejects infinite point");
        Assert(!FullRunNearestInteraction(null, target, player, candidate),
            "candidate rejects absent room");
        Assert(!FullRunNearestInteraction(room, null, player, candidate),
            "candidate rejects absent target");
        Assert(!FullRunNearestInteraction(room, target, null, candidate),
            "candidate rejects absent player");
        room.nearestAt = null;
        target.distance = 1f;
        Assert(!ready(), "interaction strict one-unit boundary");
        target.distance = float.NaN;
        Assert(!ready(), "interaction rejects nonfinite distance");
        target.distance = -.1f;
        Assert(!ready(), "interaction rejects negative distance");
        target.distance = .5f; room.interactionTarget = new FixedInteractable();
        Assert(!ready(), "interaction rejects another nearest target");
        room.interactionTarget = target; GameManager.Instance.IsLoadingLevel = true;
        Assert(!ready(), "interaction rejects native loading");
        GameManager.Instance.IsLoadingLevel = false;
        GameManager.Instance.Dungeon.data = new DungeonData(10, 10);
        Assert(!ready(), "interaction rejects replaced dungeon");
        GameManager.Instance.Dungeon.data = data; player.CurrentRoom = new RoomHandler();
        Assert(!ready(), "interaction rejects wrong CurrentRoom");
        player.CurrentRoom = room; player.specRigidbody.UnitCenter = new Vector2(-1f, 0f);
        Assert(!ready(), "interaction rejects body outside native room");
        player.specRigidbody.UnitCenter = from; player.IsInputOverridden = true;
        Assert(!ready(), "interaction respects native input override");
        player.IsInputOverridden = false; player.IsGhost = true;
        Assert(!ready(), "interaction rejects ghost");
        player.IsGhost = false; player.IsFalling = true;
        Assert(!ready(), "interaction rejects falling");
        player.IsFalling = false; player.healthHaver.IsDead = true;
        Assert(!ready(), "interaction rejects dead player");
        player.healthHaver.IsDead = false;
        RealPlayProbe probe = new RealPlayProbe { output = root };
        bool complete;
        Assert(probe.FinishFullRunFireplace(out complete) && !complete, "missing fireplace coverage is not completion");
        foreach (string item in probe.fullRunFireplaceCases) probe.RecordFullRunFireplace(item, "PASS", "native\tobserved\n");
        Assert(probe.FinishFullRunFireplace(out complete) && complete, "all fireplace cases required for completion");
        Assert(File.ReadAllLines(Path.Combine(root, "fireplace-route.tsv")).Length == 5,
            "fireplace TSV escapes native details");
        probe.RecordFullRunFireplace("switch", "PENDING", "waiting");
        Assert(!probe.FinishFullRunFireplace(out complete) && !complete && probe.fullRunFireplaceStatus["switch"] == "FAIL",
            "interrupted fireplace stage must fail");
    }
    private static void RouteChecks(string root)
    {
        string[] mainScenes = { "tt_castle", "tt5", "tt_mines", "tt_catacombs", "tt_forge" };
        string[] abbeyScenes = { "tt_castle", "tt_sewer", "tt5", "tt_cathedral", "tt_mines", "tt_catacombs", "tt_forge" };
        string[] departures = { "sewer", "elevator", "abbey", "elevator", "elevator", "elevator", "ending" };
        int[] chapters = { 1, 1, 2, 2, 3, 4, 5 };
        FullRunStage[] main = FullRunStages("Mainline"), abbey = FullRunStages("Abbey");
        Assert(main.Length == 5 && abbey.Length == 7, "route preserves five main chapters and seven Abbey worlds");
        for (int i = 0; i < main.Length; i++)
            Assert(main[i].world == i + 1 && main[i].chapter == i + 1 && main[i].scene == mainScenes[i]
                && main[i].departure == (i == 4 ? "ending" : "elevator"),
                "mainline stage identity " + (i + 1));
        for (int i = 0; i < abbey.Length; i++)
            Assert(abbey[i].world == i + 1 && abbey[i].chapter == chapters[i]
                && abbey[i].scene == abbeyScenes[i] && abbey[i].departure == departures[i],
                "Abbey stage identity " + (i + 1));
        FullRunStage[] rush = FullRunStages("BossRush");
        Assert(rush.Length == 5, "BossRush retains five native worlds");
        for (int i = 0; i < rush.Length; i++)
            Assert(rush[i].world == i + 1 && rush[i].chapter == i + 1 && rush[i].scene == mainScenes[i]
                && rush[i].departure == (i == 4 ? "bossrush-victory" : "elevator"),
                "BossRush stage identity " + (i + 1));
        foreach (string invalid in new string[] { null, "", "abbey", "bossrush" })
        {
            bool rejected = false;
            try { FullRunStages(invalid); } catch (ArgumentException) { rejected = true; }
            Assert(rejected, "unknown route rejected " + (invalid ?? "null"));
        }
        abbey[0].scene = "changed";
        Assert(FullRunStages("Abbey")[0].scene == "tt_castle", "route definitions do not share mutable stage records");
        for (int flags = 0; flags < 8; flags++)
        {
            bool newlyObserved = (flags & 1) != 0, previouslyCleared = (flags & 2) != 0, encountered = (flags & 4) != 0;
            bool expected = flags == 1 || flags == 2 || flags == 3 || flags == 5 || flags == 7;
            Assert(FullRunBossObserved(newlyObserved, previouslyCleared, encountered) == expected,
                "boss revisit evidence truth table " + flags);
        }
        RealPlayProbe probe = new RealPlayProbe { output = root };
        Assert(probe.FullRunRouteName == "Mainline", "unspecified route retains ordinary mainline");
        Assert(!probe.FinishFullRunStages(), "missing mainline stages cannot pass");
        probe.routeArgument = "Abbey"; probe.role = "B";
        Assert(!probe.FinishFullRunStages(), "missing Abbey stages cannot pass");
        string[] rows = File.ReadAllLines(Path.Combine(root, "route-stages.tsv"));
        Assert(rows.Length == 8 && rows[4] == "B\t4\t2\ttt_cathedral\televator\tUNCOVERED",
            "Abbey receipt distinguishes world chapter scene and uncovered Old King");
        for (int world = 1; world <= 5; world++) probe.fullRunStageStatus[world] = "PASS";
        Assert(!probe.FinishFullRunStages(), "five completed worlds cannot pass Abbey");
        probe.fullRunStageStatus[6] = "PASS"; probe.fullRunStageStatus[7] = "PENDING";
        Assert(!probe.FinishFullRunStages() && probe.fullRunStageStatus[7] == "FAIL",
            "interrupted seventh world fails rather than completing Abbey");
        probe.fullRunStageStatus[7] = "PASS";
        Assert(probe.FinishFullRunStages(), "all seven observed Abbey stages can pass");
        probe.fullRunStageStatus[4] = "UNCOVERED";
        Assert(!probe.FinishFullRunStages(), "missing cathedral cannot be hidden by later mainline success");
        probe.fullRunStageStatus[4] = "unexpected";
        Assert(!probe.FinishFullRunStages(), "unknown stage outcome cannot pass");
        probe.fullRunStageStatus.Clear(); probe.routeArgument = "Mainline";
        for (int world = 1; world <= 5; world++) probe.fullRunStageStatus[world] = "PASS";
        Assert(probe.FinishFullRunStages(), "ordinary five-world route remains valid");
        probe.routeArgument = "Abbey";
        for (int world = 1; world <= 7; world++)
            probe.fullRunBossExits.Add(new FullRunBossExit { floor = world, status = "PASS", sourceName = "ordinary-boss" });
        Assert(!probe.FinishFullRunBossExits(7), "Abbey egress cannot pass without Old King");
        probe.fullRunBossExits[3].sourceName = "OldBulletKing_Room_01";
        Assert(probe.FinishFullRunBossExits(7), "seven actual exits include Old King in cathedral world");
        probe.fullRunBossExits[3].sourceName = "ordinary-boss";
        probe.fullRunBossExits[2].sourceName = "OldBulletKing_Room_01";
        Assert(!probe.FinishFullRunBossExits(7), "Old King in wrong world cannot cover cathedral egress");
        probe.fullRunBossExits[3].sourceName = "OldBulletKing_Room_01";
        probe.fullRunBossExits[2].sourceName = "ordinary-boss";
        probe.fullRunBossExits[6].status = "PENDING";
        Assert(!probe.FinishFullRunBossExits(7), "seventh boss exit interruption remains failure");
        probe.fullRunBossExits[6].status = "PASS";
        probe.fullRunBossExits[6].floor = 6;
        Assert(!probe.FinishFullRunBossExits(7), "duplicate Abbey world cannot count as Forge exit");
        probe.fullRunBossExits.RemoveRange(5, 2);
        Assert(!probe.FinishFullRunBossExits(5), "Abbey egress cannot use the five-world completion gate");
    }
    private static void BarrelSegmentChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        KickableObject barrel = new KickableObject();
        Vector2 from = new Vector2(3.5f, 3.5f), fire = new Vector2(9.5f, 15.5f), turn;
        barrel.specRigidbody.UnitCenter = from;
        PixelCollider a = new PixelCollider { UnitBottomLeft = new Vector2(3.25f, 3.25f), UnitTopRight = new Vector2(3.75f, 3.75f) };
        barrel.specRigidbody.PixelColliders.Add(a);
        SpeculativeRigidbody blocker = new SpeculativeRigidbody { name = "Default Barrel" };
        PixelCollider b = new PixelCollider { UnitBottomLeft = new Vector2(9.25f, 8f), UnitTopRight = new Vector2(9.75f, 9f) };
        blocker.PixelColliders.Add(b);
        UnityEngine.Object.bodies = new[] { barrel.specRigidbody, blocker };
        DungeonData data = new DungeonData(20, 20);
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn),
            "barrel sweep rejects prop on hypothetical north leg");
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire + new Vector2(1f, 0f), null, out turn)
            && turn == new Vector2(10.5f, 3.5f), "barrel sweep admits second fire lane");
        Assert(barrel.specRigidbody.UnitCenter == from && barrel.specRigidbody.Velocity == Vector2.zero
            && a.UnitBottomLeft == new Vector2(3.25f, 3.25f) && !barrel.minor.IsBroken,
            "barrel sweep leaves native state unchanged");
        b.UnitBottomLeft = new Vector2(6f, 3.25f); b.UnitTopRight = new Vector2(6.0625f, 3.75f);
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn),
            "barrel sweep rejects one pixel side obstruction");
        Assert(!p.FullRunBarrelSegmentClear(barrel, new Vector2(9.5f, 3.5f), from, null),
            "barrel sweep handles westward segment");
        b.mask = delegate { return false; };
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn),
            "barrel sweep uses pixels not only bounds");
        b.mask = null; b.IsTrigger = true;
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep ignores trigger");
        b.IsTrigger = false; b.Enabled = false;
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep ignores disabled collider");
        b.Enabled = true; blocker.enabled = false;
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep ignores disabled body");
        blocker.enabled = true; blocker.gameObject.activeInHierarchy = false;
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep ignores inactive body");
        blocker.gameObject.activeInHierarchy = true; blocker.CollideWithOthers = false;
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep respects body collision flag");
        blocker.CollideWithOthers = true; b.collides = false;
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep respects native layer pair");
        b.CollisionLayer = "EnemyBlocker"; barrel.AllowTopWallTraversal = true;
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep includes native kick layer override");
        b.collides = true; b.CollisionLayer = "LowObstacle"; barrel.AllowTopWallTraversal = false;
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, blocker, out turn),
            "barrel sweep never ignores grate on side leg");
        b.UnitBottomLeft = new Vector2(9.25f, 15.5f); b.UnitTopRight = new Vector2(9.75f, 16f);
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, blocker, out turn),
            "barrel sweep permits target terminal grate");
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn),
            "barrel sweep rejects unrelated terminal body");
        b.UnitBottomLeft = new Vector2(9.25f, 12f); b.UnitTopRight = new Vector2(9.75f, 13f);
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, blocker, out turn),
            "barrel sweep rejects intermediate grate");
        UnityEngine.Object.bodies = new[] { barrel.specRigidbody };
        Assert(p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep excludes self");
        data[9, 8].type = CellType.WALL;
        Assert(!p.FullRunBarrelTurnClear(data, data.Room, barrel, from, fire, null, out turn), "barrel sweep retains terrain gate");
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, new Vector2(float.NaN, 5f), null), "barrel sweep rejects nonfinite route");
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(0f, 41f), null), "barrel sweep bounds route length");
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(2f, 2f), null), "barrel sweep rejects diagonal route");
        a.Enabled = false;
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(0f, 4f), null), "barrel sweep requires solid own collider");
        a.Enabled = true;
        UnityEngine.Object.bodies = new[] { barrel.specRigidbody, blocker };
        b.UnitBottomLeft = new Vector2(3f, 3f); b.UnitTopRight = new Vector2(4f, 4f);
        Assert(p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel sweep permits native initial overlap escape");
        Assert(barrel.specRigidbody.UnitCenter == from && barrel.specRigidbody.Velocity == Vector2.zero
            && a.UnitBottomLeft == new Vector2(3.25f, 3.25f) && !barrel.minor.IsBroken,
            "barrel overlap prediction leaves native state unchanged");
        b.CollisionLayer = "PlayerCollider";
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel initial overlap never exempts player collider");
        b.CollisionLayer = "PlayerHitBox";
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel initial overlap never exempts player hitbox");
        b.CollisionLayer = "LowObstacle";
        b.UnitBottomLeft = new Vector2(9f, 3f); b.UnitTopRight = new Vector2(10f, 4f);
        Assert(p.FullRunBarrelSegmentClear(barrel, new Vector2(9.5f, 3.5f), new Vector2(9.5f, 8.5f), null),
            "barrel initial overlap uses hypothetical kick origin");
        b.UnitBottomLeft = new Vector2(3f, 3f); b.UnitTopRight = new Vector2(7f, 4f);
        b.mask = delegate(IntVector2 pixel) { return pixel.x < 64 || pixel.x >= 96; };
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel overlap exemption ends at separation before reentry");
        b.mask = delegate(IntVector2 pixel) { return pixel.x >= 96; };
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel overlap exemption requires initial solid pixels");
        b.mask = null; b.UnitTopRight = new Vector2(4f, 4f);
        PixelCollider later = new PixelCollider { UnitBottomLeft = new Vector2(6f, 3f), UnitTopRight = new Vector2(7f, 4f) };
        blocker.PixelColliders.Add(later);
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel initial overlap does not exempt another collider");
        blocker.PixelColliders.Remove(later);
        SpeculativeRigidbody second = new SpeculativeRigidbody();
        second.PixelColliders.Add(later);
        UnityEngine.Object.bodies = new[] { barrel.specRigidbody, blocker, second };
        Assert(!p.FullRunBarrelSegmentClear(barrel, from, from + new Vector2(5f, 0f), null),
            "barrel initial overlap does not exempt another body");
        UnityEngine.Object.bodies = new SpeculativeRigidbody[0];
    }

    private static void BarrelRoutingChecks()
    {
        DungeonData data = new DungeonData(20, 20);
        RoomHandler room = data.Room;
        Vector2 from = new Vector2(3.5f, 3.5f), fire = new Vector2(9.5f, 15.5f), turn;
        Assert(FullRunFireplaceTurn(data, room, from, fire, out turn)
            && turn == new Vector2(9.5f, 3.5f), "barrel turn admits east then north");
        Assert(FullRunFireplaceTurn(data, room, new Vector2(15.5f, 3.5f), fire, out turn),
            "barrel turn admits west then north");
        data[5, 3].type = CellType.PIT;
        Assert(!FullRunFireplaceTurn(data, room, from, fire, out turn), "barrel turn rejects horizontal pit");
        data[5, 3].type = CellType.WALL;
        Assert(!FullRunFireplaceTurn(data, room, from, fire, out turn), "barrel turn rejects horizontal wall");
        data[5, 3].type = CellType.FLOOR; data[5, 3].isOccupied = true;
        Assert(!FullRunFireplaceTurn(data, room, from, fire, out turn), "barrel turn rejects occupied lane");
        data[5, 3].isOccupied = false; data.wrongRoomX = 5;
        Assert(!FullRunFireplaceTurn(data, room, from, fire, out turn), "barrel turn rejects foreign lane");
        data.wrongRoomX = -1; data[9, 9].type = CellType.WALL;
        Assert(!FullRunFireplaceTurn(data, room, from, fire, out turn), "barrel turn requires clear north leg");
        data[9, 9].type = CellType.FLOOR;
        Assert(!FullRunFireplaceTurn(data, room, new Vector2(9f, 3.5f), fire, out turn),
            "barrel turn rejects insufficient blocker spacing");
        DungeonData large = new DungeonData(80, 20);
        Assert(!FullRunFireplaceTurn(large, large.Room, new Vector2(1.5f, 3.5f),
            new Vector2(55.5f, 15.5f), out turn),
            "barrel turn rejects unbounded sideways travel");
        Assert(!FullRunFireplaceTurn(data, room, new Vector2(float.NaN, 3.5f), fire, out turn),
            "barrel turn rejects nonfinite origin");
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 goal = FullRunBarrelBlockGoal(new Vector2(10f, 10f), side, new Vector2(4f, 4f),
                new Vector2(3.7f, 3.3f), new Vector2(4.5f, 4.2f), new Vector2(7f, 8f),
                new Vector2(6.8f, 7f), new Vector2(7.4f, 7.8f));
            Assert(Vector2.Distance(goal, new Vector2(side > 0 ? 10.7625f : 9.2375f, 10.35f)) < .001f,
                "barrel blocker uses asymmetric native edges " + side);
        }
        Vector2 low = new Vector2(4f, -1f), high = new Vector2(6f, 1f);
        Assert(!FullRunBarrelActionClear(Vector2.zero, new Vector2(1f, 0f), 10f, 0f, low, high),
            "barrel avoidance rejects forward intersection");
        Assert(FullRunBarrelActionClear(Vector2.zero, new Vector2(-1f, 0f), 10f, 0f, low, high),
            "barrel avoidance allows direction away");
        Assert(FullRunBarrelActionClear(Vector2.zero, new Vector2(1f, 0f), 3f, 0f, low, high),
            "barrel avoidance respects action reach");
        Assert(!FullRunBarrelActionClear(new Vector2(5f, 0f), new Vector2(0f, 1f), 3f, 0f, low, high),
            "barrel avoidance rejects overlapping launch");
        Assert(FullRunBarrelActionClear(new Vector2(0f, 1.5f), new Vector2(1f, 0f), 10f, 0f, low, high)
            && !FullRunBarrelActionClear(new Vector2(0f, 1.5f), new Vector2(1f, 0f), 10f, .75f, low, high),
            "barrel avoidance accounts for envelope padding");
        Assert(!FullRunBarrelActionClear(Vector2.zero, Vector2.zero, 10f, .75f, low, high),
            "barrel avoidance rejects zero aim");
        RealPlayProbe p = new RealPlayProbe();
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = new Vector2(5f, 0f);
        barrel.specRigidbody.PrimaryPixelCollider = new PixelCollider { UnitBottomLeft = low, UnitTopRight = high };
        GameManager.Instance.Dungeon.data = data;
        p.fullRunRouteBarrels.Add(barrel);
        p.combatPlayer.CurrentGun = p.fullRunBarrelCombatGun = new Gun();
        Assert(p.FullRunBarrelInputClear(Vector2.zero, new Vector2(1f, 0f), 100f, true),
            "barrel avoidance inactive outside route scope");
        p.fullRunBarrelRouteData = data;
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, new Vector2(1f, 0f), 100f, true),
            "barrel avoidance scoped to current native barrel");
        Assert(!p.FullRunBarrelInputClear(new Vector2(0f, 1.5f), new Vector2(1f, 0f), 10f, false),
            "barrel input includes body envelope");
        p.combatPlayer.CurrentGun = new Gun { DefaultModule = new ProjectileModule { angleVariance = 30f } };
        Vector2 shot = new Vector2(0f, 3f);
        p.fullRunBarrelCombatGun = p.combatPlayer.CurrentGun;
        p.combatPlayer.CurrentGun.barrelOffset.position = shot;
        Assert(!p.FullRunBarrelInputClear(shot, new Vector2(1f, 0f), 100f, true)
            && p.FullRunBarrelInputClear(shot, new Vector2(1f, 0f), 100f, false),
            "barrel avoidance includes firing spread but not roll spread");
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        Assert(p.FullRunBarrelInputClear(Vector2.zero, new Vector2(1f, 0f), 100f, true),
            "barrel avoidance ignores old world");
        GameManager.Instance.Dungeon.data = data;
        barrel.minor.IsBroken = true;
        Assert(p.FullRunBarrelInputClear(Vector2.zero, new Vector2(1f, 0f), 100f, true),
            "barrel avoidance ignores broken barrel");
        barrel.minor.IsBroken = false; barrel.goopType.CanBeIgnited = true;
        Assert(!FullRunIntactWaterBarrel(barrel), "barrel selection rejects flammable goop");
        barrel.goopType.CanBeIgnited = false; barrel.goopType.name = "poison";
        Assert(!FullRunIntactWaterBarrel(barrel), "barrel selection requires water");
        barrel.goopType.name = "water"; barrel.gameObject.activeInHierarchy = false;
        Assert(!FullRunIntactWaterBarrel(barrel), "barrel selection rejects inactive body");
        barrel.gameObject.activeInHierarchy = true; barrel.leavesGoopTrail = false;
        Assert(!FullRunIntactWaterBarrel(barrel), "barrel selection requires native goop trail");
        barrel.leavesGoopTrail = true; barrel.minor = null;
        Assert(!FullRunIntactWaterBarrel(barrel), "barrel selection requires intact native breakable");
        barrel.minor = new MinorBreakable();
        Assert(barrel.specRigidbody.UnitCenter == new Vector2(5f, 0f)
            && barrel.specRigidbody.Velocity == Vector2.zero && !barrel.minor.IsBroken,
            "barrel avoidance never modifies native barrel");
    }
    private static void BarrelObservationChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        instance = p;
        DungeonData data = new DungeonData(20, 20);
        GameManager.Instance.Dungeon.data = data;
        KickableObject barrel = new KickableObject { id = 45 };
        p.fullRunObservedBarrels.Add(barrel);
        ObserveFullRunBarrelContact(barrel.minor, null);
        Assert(p.messages.Count == 0, "barrel observation ignores inactive route");
        p.fullRunBarrelObservationData = data;
        ObserveFullRunBarrelContact(new MinorBreakable(), null);
        ObserveFullRunBarrelBreak(barrel.minor);
        Assert(p.messages.Count == 0 && p.fullRunBarrelContactLogs == 0 && p.fullRunBarrelBreakLogs == 0,
            "barrel observation ignores unrelated object and unbroken callbacks");
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        ObserveFullRunBarrelContact(barrel.minor, null);
        Assert(p.messages.Count == 0, "barrel observation rejects old world");
        GameManager.Instance.Dungeon.data = data;
        Projectile shot = new Projectile { Owner = p.combatPlayer };
        SpeculativeRigidbody other = new SpeculativeRigidbody { name = "native-shot", component = shot };
        Time.frameCount = 123;
        ObserveFullRunBarrelContact(barrel.minor, other);
        Assert(p.messages.Count == 1 && p.messages[0].Contains("native=45 frame=123")
            && p.messages[0].Contains("other=native-shot projectile=True ownerType=PlayerController localOwner=True")
            && p.messages[0].Contains("broken=False"), "barrel observation records exact contact without claiming break");
        p.combatPlayer.IsDodgeRolling = true; other.component = p.combatPlayer;
        ObserveFullRunBarrelContact(barrel.minor, other);
        Assert(p.messages[1].Contains("player=True rolling=True"), "barrel observation records native rolling actor");
        barrel.minor.IsBroken = true; barrel.gameObject.activeInHierarchy = false;
        ObserveFullRunBarrelBreak(barrel.minor);
        Assert(p.messages[2].Contains("BARREL-BREAK") && p.messages[2].Contains("active=False broken=True")
            && p.messages[2].Contains("stack="), "barrel observation retains broken inactive original");
        for (int i = 0; i < 50; i++) ObserveFullRunBarrelContact(barrel.minor, other);
        Assert(p.fullRunBarrelContactLogs == 32 && p.messages.Count == 33,
            "barrel observation bounds contact logs");
        for (int i = 0; i < 20; i++) ObserveFullRunBarrelBreak(barrel.minor);
        Assert(p.fullRunBarrelBreakLogs == 8 && p.messages.Count == 40,
            "barrel observation has independent bounded break budget");
        Assert(barrel.minor.IsBroken && !barrel.gameObject.activeInHierarchy
            && !barrel.minor.OnlyBrokenByCode && !barrel.minor.OnlyPlayerProjectilesCanBreak
            && !barrel.minor.onlyVulnerableToGunfire && !barrel.minor.isInvulnerableToGameActors
            && barrel.specRigidbody.Velocity == Vector2.zero && p.combatPlayer.IsDodgeRolling
            && shot.Owner == p.combatPlayer, "barrel observation never changes native state");
        p.fullRunBarrelBreakLogs = 0; p.throwLog = true;
        ObserveFullRunBarrelBreak(barrel.minor);
        Assert(p.fullRunBarrelBreakLogs == 1, "barrel observation logging failure cannot escape");
        instance = null;
        ObserveFullRunBarrelBreak(barrel.minor);
        ObserveFullRunBarrelContact(barrel.minor, other);
        Assert(p.fullRunBarrelBreakLogs == 1, "barrel observation tolerates missing fixture");
    }
    private bool observedRouteDisposed;
    private IEnumerator RunFullRunFireplaceObserved(int floor)
    {
        fullRunBarrelObservationData = GameManager.Instance.Dungeon.data;
        fullRunObservedBarrels.Add(new KickableObject());
        try
        {
            yield return null;
            if (floor == 1) throw new InvalidOperationException("observed route failure");
        }
        finally { observedRouteDisposed = true; }
    }
    private static void BarrelMotionChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        instance = p;
        DungeonData data = new DungeonData(20, 20);
        GameManager.Instance.Dungeon.data = data;
        KickableObject barrel = new KickableObject { id = 63 };
        p.fullRunObservedBarrels.Add(barrel);
        ObserveFullRunBarrelKick(barrel);
        Assert(p.messages.Count == 0, "barrel motion ignores inactive scope");
        p.fullRunBarrelObservationData = data;
        ObserveFullRunBarrelKick(new KickableObject { id = 63 });
        Assert(p.messages.Count == 0, "barrel motion requires exact observed instance");
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        ObserveFullRunBarrelKick(barrel);
        Assert(p.messages.Count == 0, "barrel motion rejects replacement world");
        GameManager.Instance.Dungeon.data = data;
        barrel.specRigidbody.Velocity = new Vector2(0f, 6f);
        ObserveFullRunBarrelKick(barrel);
        ObserveFullRunBarrelStopBefore(barrel, true);
        ObserveFullRunBarrelStopAfter(barrel);
        Assert(p.messages.Count == 3 && p.messages[0].Contains("phase=kick-return native=63")
            && p.messages[1].Contains("phase=stop-before bounce=True") && p.messages[2].Contains("phase=stop-return")
            && p.messages[0].Contains("bodyEnabled=True") && p.messages[0].Contains("velocity="),
            "barrel motion records native stages outside combat guard");
        Assert(p.fullRunBarrelRouteData == null && p.FullRunBarrelInputClear(Vector2.zero, Vector2.zero, 1f, true),
            "barrel observation does not extend combat input guard");
        for (int i = 0; i < 110; i++) ObserveFullRunBarrelKick(barrel);
        Assert(p.fullRunBarrelMotionLogs == 96 && p.messages.Count == 96, "barrel motion bounds event budget");
        Assert(barrel.specRigidbody.Velocity == new Vector2(0f, 6f) && !barrel.minor.IsBroken,
            "barrel motion leaves native state unchanged");
        p.fullRunBarrelMotionLogs = 0; p.throwLog = true;
        ObserveFullRunBarrelKick(barrel);
        Assert(p.fullRunBarrelMotionLogs == 1, "barrel motion log failure cannot escape");
        p.throwLog = false; p.messages.Clear();
        ObserveFullRunKickResult(null, 1, 2);
        ObserveFullRunKickResult(new byte[39], 1, 2);
        Assert(p.messages.Count == 0, "kick result ignores invalid packet length");
        byte[] packet = new byte[40];
        Array.Copy(BitConverter.GetBytes(713), 0, packet, 8, 4);
        Array.Copy(BitConverter.GetBytes(19u), 0, packet, 12, 4);
        ObserveFullRunKickResult(packet, 1, 2);
        Assert(p.messages.Count == 1 && p.messages[0].Contains("id=713 txn=19 slot=1 result=2"),
            "kick result records actual id transaction slot and result");
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        ObserveFullRunKickResult(packet, 1, 2);
        Assert(p.messages.Count == 1, "kick result rejects replacement world");
        GameManager.Instance.Dungeon.data = data;
        for (int i = 0; i < 25; i++) ObserveFullRunKickResult(packet, 1, 2);
        Assert(p.fullRunBarrelRequestLogs == 16 && p.messages.Count == 16, "kick result bounds independent budget");
        Assert(BitConverter.ToInt32(packet, 8) == 713 && BitConverter.ToUInt32(packet, 12) == 19u
            && packet[24] == 0, "kick result does not mutate packet");
        p.fullRunBarrelRequestLogs = 0; p.throwLog = true;
        ObserveFullRunKickResult(packet, 1, 2);
        Assert(p.fullRunBarrelRequestLogs == 1, "kick result log failure cannot escape");
        p.throwLog = false;
        p.ClearFullRunBarrelObservation();
        Assert(p.fullRunObservedBarrels.Count == 0 && p.fullRunBarrelObservationData == null,
            "barrel observation clears data and original references");
        int before = p.messages.Count;
        ObserveFullRunBarrelKick(barrel); ObserveFullRunKickResult(packet, 1, 2);
        Assert(p.messages.Count == before, "barrel observation stops after cleanup");
        for (int mode = 0; mode < 3; mode++)
        {
            p.observedRouteDisposed = false;
            IEnumerator route = p.RunFullRunFireplace(mode);
            Assert(route.MoveNext() && p.fullRunObservedBarrels.Count == 1
                && p.fullRunBarrelObservationData == data, "barrel wrapper keeps observations during route " + mode);
            bool failed = false;
            try
            {
                if (mode == 2) ((IDisposable)route).Dispose();
                else Assert(!route.MoveNext(), "barrel wrapper forwards route completion");
            }
            catch (InvalidOperationException e) { failed = e.Message == "observed route failure"; }
            Assert(failed == (mode == 1), "barrel wrapper preserves route exception " + mode);
            Assert(p.observedRouteDisposed && p.fullRunBarrelObservationData == null && p.fullRunObservedBarrels.Count == 0,
                "barrel wrapper cleans complete exception and cancellation " + mode);
        }
        instance = null;
        ObserveFullRunBarrelKick(barrel); ObserveFullRunBarrelStopBefore(barrel, false);
        ObserveFullRunBarrelStopAfter(barrel); ObserveFullRunKickResult(packet, 1, 2);
    }
    private static IEnumerator StartBarrelTurn(RealPlayProbe p, DungeonData data, KickableObject barrel)
    {
        p.role = "B"; Time.realtimeSinceStartup = 0f;
        IEnumerator run = p.TurnFullRunFireplaceBarrel(data, data.Room, barrel,
            new Vector2(3f, 3f), new Vector2(9f, 3f), "B");
        for (int step = 0; step < 3; step++)
        {
            Assert(run.MoveNext() && run.Current is IEnumerator, "barrel turn retains native input/barrier " + step);
            Drain((IEnumerator)run.Current);
        }
        return run;
    }
    private static void BarrelStopChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        DungeonData data = new DungeonData(20, 20);
        GameManager.Instance.Dungeon.data = data;
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = new Vector2(3f, 3f);
        IEnumerator run = StartBarrelTurn(p, data, barrel);
        Assert(run.MoveNext() && run.Current == null, "barrel turn cannot pass without observed motion");
        barrel.specRigidbody.UnitCenter = new Vector2(9f, 3f); Time.realtimeSinceStartup = 1f;
        Assert(run.MoveNext() && run.Current == null, "barrel turn waits stable interval");
        barrel.specRigidbody.UnitCenter = new Vector2(9.1f, 3f); Time.realtimeSinceStartup = 1.3f;
        Assert(run.MoveNext() && run.Current == null, "barrel turn mirror drift restarts interval");
        Time.realtimeSinceStartup = 1.6f;
        Assert(run.MoveNext() && run.Current == null, "barrel turn zero replica velocity is not stop proof");
        Time.realtimeSinceStartup = 1.81f;
        Assert(run.MoveNext() && run.Current is IEnumerator, "barrel turn stable observed stop reaches peer barrier");
        Drain((IEnumerator)run.Current);
        Assert(!run.MoveNext(), "barrel turn completes after peer barrier");
        run = StartBarrelTurn(p, data, barrel);
        barrel.specRigidbody.UnitCenter = new Vector2(9f, 3f); barrel.specRigidbody.Velocity = new Vector2(2f, 0f);
        Assert(run.MoveNext() && run.Current == null, "barrel turn rejects moving host at turn");
        Time.realtimeSinceStartup = 21f;
        bool timeout = false;
        try { run.MoveNext(); } catch (TimeoutException) { timeout = true; }
        Assert(timeout, "barrel turn retains twenty second deadline");
        run = StartBarrelTurn(p, data, barrel); barrel.minor.IsBroken = true;
        bool broken = false;
        try { run.MoveNext(); } catch (InvalidOperationException) { broken = true; }
        Assert(broken, "barrel turn rejects destroyed original");
        barrel.minor.IsBroken = false;
        run = StartBarrelTurn(p, data, barrel);
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        bool replaced = false;
        try { run.MoveNext(); } catch (InvalidOperationException) { replaced = true; }
        Assert(replaced, "barrel turn rejects replaced world");
        GameManager.Instance.Dungeon.data = data;
        p.role = "A";
        run = p.TurnFullRunFireplaceBarrel(data, data.Room, barrel, new Vector2(3f, 3f), new Vector2(9f, 3f), "B");
        bool noPair = false;
        try { run.MoveNext(); } catch (InvalidOperationException) { noPair = true; }
        Assert(noPair, "barrel blocker requires native colliding player pair");
        barrel.specRigidbody.PrimaryPixelCollider = new PixelCollider();
        barrel.specRigidbody.PixelColliders.Add(barrel.specRigidbody.PrimaryPixelCollider);
        PixelCollider playerCollider = new PixelCollider { CollisionLayer = CollisionLayer.PlayerCollider };
        p.combatPlayer.specRigidbody.PixelColliders.Add(playerCollider);
        for (int rejection = 0; rejection < 3; rejection++)
        {
            playerCollider.Enabled = rejection != 0;
            playerCollider.IsTrigger = rejection == 1;
            playerCollider.collides = rejection != 2;
            run = p.TurnFullRunFireplaceBarrel(data, data.Room, barrel,
                new Vector2(3f, 3f), new Vector2(9f, 3f), "B");
            noPair = false;
            try { run.MoveNext(); } catch (InvalidOperationException) { noPair = true; }
            Assert(noPair, "barrel blocker rejects inadmissible collider " + rejection);
        }
        Time.realtimeSinceStartup = 0f;
    }
    private static void BarrelBlockStandChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = new Vector2(3f, 3f);
        p.combatPlayer.CenterPosition = new Vector2(7f, 7f);
        PixelCollider small = new PixelCollider {
            UnitBottomLeft = new Vector2(2.75f, 2.75f), UnitTopRight = new Vector2(3.25f, 3.25f) };
        PixelCollider wide = new PixelCollider {
            UnitBottomLeft = new Vector2(2.5f, 2.5f), UnitTopRight = new Vector2(3.5f, 3.5f) };
        PixelCollider foot = new PixelCollider { CollisionLayer = CollisionLayer.PlayerCollider,
            UnitBottomLeft = new Vector2(6.75f, 6.5f), UnitTopRight = new Vector2(7.25f, 6.75f) };
        PixelCollider hitbox = new PixelCollider { CollisionLayer = CollisionLayer.PlayerHitBox,
            UnitBottomLeft = new Vector2(6.5f, 6.5f), UnitTopRight = new Vector2(7.5f, 7.5f) };
        barrel.specRigidbody.PrimaryPixelCollider = small;
        barrel.specRigidbody.PixelColliders.Add(small);
        barrel.specRigidbody.PixelColliders.Add(wide);
        p.combatPlayer.specRigidbody.PixelColliders.Add(foot);
        p.combatPlayer.specRigidbody.PixelColliders.Add(hitbox);
        Vector2 goal, turn = new Vector2(9f, 3f);
        Assert(FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal)
            && goal == new Vector2(10.0625f, 3f), "barrel stand uses all native collision pairs");
        Assert(FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, -1f, out goal)
            && goal == new Vector2(7.9375f, 3f), "barrel stand selects west leading pair");
        barrel.specRigidbody.PixelColliders.Reverse();
        p.combatPlayer.specRigidbody.PixelColliders.Reverse();
        Assert(FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal)
            && goal == new Vector2(10.0625f, 3f), "barrel stand is independent of collider order");
        Assert(barrel.specRigidbody.UnitCenter == new Vector2(3f, 3f)
            && wide.UnitBottomLeft == new Vector2(2.5f, 2.5f) && p.combatPlayer.CenterPosition == new Vector2(7f, 7f)
            && !p.combatPlayer.usingForcedInput, "barrel stand calculation is read only");
        for (int rejected = 0; rejected < 3; rejected++)
        {
            wide.Enabled = rejected != 0; wide.IsTrigger = rejected == 1; wide.collides = rejected != 2;
            Assert(FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal)
                && goal.x == 9.8125f, "barrel stand filters barrel collider " + rejected);
        }
        wide.Enabled = true; wide.IsTrigger = false; wide.collides = true;
        for (int rejected = 0; rejected < 4; rejected++)
        {
            hitbox.Enabled = rejected != 0; hitbox.IsTrigger = rejected == 1; hitbox.collides = rejected != 2;
            hitbox.CollisionLayer = rejected == 3 ? "EnemyHitBox" : CollisionLayer.PlayerHitBox;
            Assert(FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal)
                && goal == new Vector2(9.8125f, 3.375f), "barrel stand filters player collider " + rejected);
        }
        hitbox.Enabled = true; hitbox.IsTrigger = false; hitbox.collides = true;
        hitbox.CollisionLayer = CollisionLayer.PlayerHitBox;
        for (int rejected = 0; rejected < 4; rejected++)
        {
            barrel.specRigidbody.enabled = rejected != 0;
            barrel.specRigidbody.CollideWithOthers = rejected != 1;
            p.combatPlayer.specRigidbody.enabled = rejected != 2;
            p.combatPlayer.specRigidbody.CollideWithOthers = rejected != 3;
            Assert(!FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal),
                "barrel stand filters disabled body " + rejected);
        }
        barrel.specRigidbody.enabled = barrel.specRigidbody.CollideWithOthers = true;
        p.combatPlayer.specRigidbody.enabled = p.combatPlayer.specRigidbody.CollideWithOthers = true;
        Assert(!FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 0f, out goal),
            "barrel stand rejects zero direction");
        Assert(!FullRunBarrelBlockStand(barrel, p.combatPlayer, new Vector2(float.NaN, 3f), 1f, out goal),
            "barrel stand rejects nonfinite turn");
        wide.UnitTopRight = new Vector2(float.PositiveInfinity, 3.5f);
        Assert(!FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal),
            "barrel stand rejects nonfinite collider");
        wide.UnitTopRight = new Vector2(3.5f, 3.5f);
        barrel.specRigidbody.PixelColliders.Clear();
        Assert(!FullRunBarrelBlockStand(barrel, p.combatPlayer, turn, 1f, out goal),
            "barrel stand requires an actual collision pair");
    }
    private static void FireplaceCandidateChecks()
    {
        DungeonData data = new DungeonData(12, 12);
        RoomHandler room = data.Room;
        room.hierarchyParent = new Transform();
        GameManager.Instance.Dungeon.data = data;
        KickableObject before = new KickableObject { id = 101 };
        before.gameObject.activeInHierarchy = false;
        before.specRigidbody.UnitCenter = new Vector2(3.25f, 1.5f);
        room.hierarchyParent.kickables.Add(before);
        UnityEngine.Object.kickables = new KickableObject[0];
        Vector2 fireA = new Vector2(3.5f, 6.5f), fireB = new Vector2(4.5f, 6.5f);
        string[] rows = FullRunFireplaceCandidateRows(data, room, fireA, fireB);
        Assert(rows.Length == 2 && rows[0].Contains("native=101") && rows[0].Contains("active=False"),
            "fireplace diagnostic includes inactive authored barrel before entry");
        Assert(rows[0].Contains("position=3.25,1.5") && rows[0].Contains("velocity=0,0")
            && rows[0].Contains("trail=True goop=water ignitable=False") && rows[0].Contains("northRoutes=True,False"),
            "fireplace diagnostic preserves exact pose goop and separate route results");
        Assert(!before.gameObject.activeInHierarchy && !before.minor.IsBroken
            && before.specRigidbody.UnitCenter == new Vector2(3.25f, 1.5f),
            "fireplace diagnostic does not activate move or break a barrel");
        KickableObject detached = new KickableObject { id = 102 };
        detached.specRigidbody.UnitCenter = new Vector2(3.5f, 2.5f);
        KickableObject foreign = new KickableObject { id = 103 };
        foreign.specRigidbody.UnitCenter = new Vector2(9.5f, 2.5f);
        data.wrongRoomX = 9;
        UnityEngine.Object.kickables = new KickableObject[] { before, detached, foreign };
        rows = FullRunFireplaceCandidateRows(data, room, fireA, fireB);
        Assert(rows.Length == 3 && Array.Exists(rows, x => x.Contains("native=102"))
            && !Array.Exists(rows, x => x.Contains("native=103")) && rows[2].Contains("candidates=2"),
            "fireplace diagnostic merges detached same-room barrels without duplicates or foreign rooms");
        before.minor.IsBroken = true;
        before.leavesGoopTrail = false;
        before.goopType.CanBeIgnited = true;
        rows = FullRunFireplaceCandidateRows(data, room, fireA, fireB);
        Assert(rows[0].Contains("broken=True") && rows[0].Contains("trail=False")
            && rows[0].Contains("ignitable=True"), "fireplace diagnostic retains rejected native properties");
        before.specRigidbody = null; before.goopType = null; before.minor = null;
        rows = FullRunFireplaceCandidateRows(data, room, fireA, fireB);
        Assert(rows[0].Contains("broken=unknown body=False position=unknown velocity=unknown")
            && rows[0].Contains("goop=unknown ignitable=unknown northRoutes=unknown"),
            "fireplace diagnostic missing native data stays unknown");
        room.hierarchyParent.kickables.Clear();
        UnityEngine.Object.kickables = new KickableObject[0];
        rows = FullRunFireplaceCandidateRows(data, room, fireA, fireB);
        Assert(rows.Length == 1 && rows[0] == "written=0 omitted=0 candidates=0",
            "fireplace diagnostic distinguishes an empty observed set");
        for (int i = 0; i < 70; i++) room.hierarchyParent.kickables.Add(new KickableObject { id = i });
        rows = FullRunFireplaceCandidateRows(data, room, fireA, fireB);
        Assert(rows.Length == 65 && rows[64] == "written=64 omitted=6 candidates=70",
            "fireplace diagnostic bounds details and reports omissions");
        Assert(FullRunFireplaceCandidateRows(new DungeonData(12, 12), room, fireA, fireB)[0]
            == "unavailable=current-world-or-room", "fireplace diagnostic rejects stale world");
        Assert(FullRunFireplaceCandidateRows(data, null, fireA, fireB)[0]
            == "unavailable=current-world-or-room", "fireplace diagnostic distinguishes missing room");
    }
    private static void FireplaceSwitchChecks()
    {
        Vector2 point = new Vector2(5.5f, 5.5f), from = new Vector2(3f, 3f);
        List<Vector2> candidates = FullRunFireplaceSwitchCandidates(point, from);
        Assert(candidates.Count == 37 && new HashSet<Vector2>(candidates).Count == 37,
            "switch candidates are bounded distinct quarter-unit samples");
        Assert(candidates.Contains(point) && candidates.Contains(point + new Vector2(0f, -.75f))
            && candidates.Contains(point + new Vector2(.75f, 0f)), "switch includes near-edge alternate stands");
        float previous = -1f;
        bool inRange = true, sorted = true;
        foreach (Vector2 candidate in candidates)
        {
            inRange &= Vector2.Distance(point, candidate) <= .8f;
            float distance = Vector2.Distance(from, candidate);
            sorted &= distance >= previous; previous = distance;
        }
        Assert(inRange, "switch samples stay inside native interaction range");
        Assert(sorted, "switch prefers nearer candidate approaches");
        Vector2 shift = new Vector2(100f, 140f);
        List<Vector2> translated = FullRunFireplaceSwitchCandidates(point + shift, from + shift);
        Assert(translated.Count == candidates.Count && translated[0] == candidates[0] + shift,
            "switch sampling is relative not map-specific");

        RealPlayProbe p = new RealPlayProbe();
        DungeonData data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        GameManager.Instance.IsLoadingLevel = false;
        UnityEngine.Object.bodies = new SpeculativeRigidbody[0];
        UnityEngine.Object.platforms = new MovingPlatform[0];
        UnityEngine.Object.traps = new PathingTrapController[0];
        FireplaceController fireplace = new FireplaceController();
        fireplace.InteractPoint.position = point;
        fireplace.FireObject.activeSelf = false;
        fireplace.GrateRigidbody.enabled = false;
        data.Room.interactionTarget = fireplace;
        p.combatPlayer.CenterPosition = from;
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        native.throwOnQuery = native.rejectPath = native.requireOccupied = false;
        native.reachAt = delegate(IntVector2 cell) { return cell.x == 4 && cell.y == 5; };
        data[5, 5].type = CellType.WALL;
        Time.realtimeSinceStartup = 10f;
        IEnumerator select = p.ReselectFullRunInteractionGoal(data.Room, data, fireplace, candidates, 55f);
        int steps = 0;
        while (select.MoveNext() && ++steps < 100) { }
        Assert(steps < 100 && p.fullRunWalkGoal.ToIntVector2(VectorConversions.Floor) == new IntVector2(4, 5),
            "switch selection rejects center wall and incomplete native routes");
        Assert(data[5, 5].type == CellType.WALL && p.combatPlayer.CenterPosition == from,
            "switch selection does not alter terrain or player position");
        Assert(!p.FullRunInteractionGoalAllowed(data.Room, data, fireplace, point + new Vector2(1f, 0f)),
            "switch retains strict native distance admission");
        native.reachAt = null;
        data[5, 5].type = CellType.FLOOR;

        foreach (string role in new[] { "A", "B" })
        {
            p = new RealPlayProbe(); p.role = role; p.combatPlayer.CenterPosition = from;
            RoomHandler secret = new RoomHandler();
            IEnumerator run = p.RunFullRunFireplaceSwitch(data, data.Room, fireplace, secret, "B");
            Assert(run.MoveNext(), "switch workflow starts for " + role);
            if (role == "B")
            {
                Drain((IEnumerator)run.Current);
                Assert(run.MoveNext(), "switch selected route reaches walk");
                Drain((IEnumerator)run.Current);
                Assert(p.interactionWalkDeadline == 55f, "switch selection and walk share forty-five second deadline");
                Assert(run.MoveNext(), "switch walk reaches position barrier");
            }
            Drain((IEnumerator)run.Current);
            Assert(p.interactionStages[p.interactionStages.Count - 1] == "barrier:fullrun-fireplace-switch-positioned",
                "switch waits for actor position before submission");
            if (role == "B")
            {
                Assert(run.MoveNext(), "switch actor reaches native input");
                Drain((IEnumerator)run.Current);
            }
            Assert(run.MoveNext(), "switch reaches submitted barrier");
            Drain((IEnumerator)run.Current);
            Assert(p.interactionStages[p.interactionStages.Count - 1] == "barrier:fullrun-fireplace-switch-submitted",
                "switch acknowledges submission before reveal wait");
            Assert(run.MoveNext(), "switch reaches reveal observation");
            IEnumerator wait = (IEnumerator)run.Current;
            Assert(wait.MoveNext() && wait.Current == null && p.interactionWaitSeconds == 20f,
                "switch keeps twenty second reveal deadline and requires native open");
            Assert(p.interactionStages.Contains("press") == (role == "B"),
                "switch only designated actor submits native input");
            secret.secretRoomManager.IsOpen = true;
            Assert(!wait.MoveNext() && !run.MoveNext(), "switch completes after native reveal");
        }
        p = new RealPlayProbe();
        RoomHandler changedSecret = new RoomHandler();
        IEnumerator stale = p.RunFullRunFireplaceSwitch(data, data.Room, fireplace, changedSecret, "B");
        GameManager.Instance.Dungeon.data = new DungeonData(12, 12);
        bool rejected = false;
        try { stale.MoveNext(); } catch (InvalidOperationException) { rejected = true; }
        Assert(rejected, "switch rejects changed world before action");
        GameManager.Instance.Dungeon.data = data;
        fireplace.FireObject.activeSelf = true;
        rejected = false;
        try { p.RunFullRunFireplaceSwitch(data, data.Room, fireplace, changedSecret, "B").MoveNext(); }
        catch (InvalidOperationException) { rejected = true; }
        Assert(rejected, "switch rejects still-burning fireplace");
        fireplace.FireObject.activeSelf = false;
        stale = p.RunFullRunFireplaceSwitch(data, data.Room, fireplace, changedSecret, "B");
        stale.MoveNext(); Drain((IEnumerator)stale.Current);
        stale.MoveNext(); Drain((IEnumerator)stale.Current);
        stale.MoveNext();
        IEnumerator staleWait = (IEnumerator)stale.Current;
        GameManager.Instance.Dungeon.data = new DungeonData(12, 12);
        rejected = false;
        try { staleWait.MoveNext(); } catch (InvalidOperationException) { rejected = true; }
        Assert(rejected, "switch reveal rejects replacement world");
        GameManager.Instance.Dungeon.data = data;
    }
    private static void MakeSewer(out RealPlayProbe p, out DungeonData data,
        out SecretFloorInteractableController entrance)
    {
        data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        GameManager.Instance.IsLoadingLevel = false;
        Time.realtimeSinceStartup = 0f;
        data.rooms.Add(data.Room);
        data.Room.hierarchyParent = new Transform();
        entrance = new SecretFloorInteractableController();
        entrance.transform.position = new Vector2(4f, 4f);
        entrance.WorldLocks.Add(new InteractableLock());
        entrance.WorldLocks.Add(new InteractableLock());
        data.Room.hierarchyParent.entrances.Add(entrance);
        for (int x = 4; x < 6; x++) for (int y = 4; y < 6; y++) data[x, y].type = CellType.PIT;
        p = new RealPlayProbe { FullRunMode = true, combatActive = true };
        instance = p;
        p.combatPlayer.CurrentRoom = data.Room;
        p.combatPlayer.CenterPosition = p.combatPlayer.specRigidbody.UnitCenter = new Vector2(3.5f, 4.5f);
        p.fullRunFloorCells[data.Room] = new List<Vector2> { p.combatPlayer.CenterPosition };
    }
    private static bool SewerRejected(Action action, string expected)
    {
        try { action(); return false; }
        catch (InvalidOperationException ex) { return ex.Message.Contains(expected); }
        catch (TimeoutException ex) { return ex.Message.Contains(expected); }
    }
    private static bool SewerInputReleased(RealPlayProbe p)
    {
        PlayerController player = p.combatPlayer;
        return !player.usingForcedInput && player.forcedInput == Vector2.zero
            && !player.forceFire && !player.forceFireDown && !player.forceFireUp
            && player.forceAimPoint == null && !p.combatHolding;
    }
    private static void SewerChecks()
    {
        RealPlayProbe p; DungeonData data; SecretFloorInteractableController entrance;
        MakeSewer(out p, out data, out entrance);
        entrance.gameObject.activeInHierarchy = false;
        data.Room.hierarchyParent.entrances.Add(null);
        data.Room.hierarchyParent.entrances.Add(entrance);
        data.Room.hierarchyParent.entrances.Add(new SecretFloorInteractableController { targetLevelName = "tt_cathedral" });
        Assert(p.FindFullRunSewerEntrance(data) == entrance && !entrance.gameObject.activeInHierarchy,
            "sewer lookup includes inactive current-room hierarchy without activating it");
        Assert(p.messages[0].Contains("activeHierarchy=False") && p.messages[0].Contains("locks=2"),
            "sewer lookup records native configuration");
        GameManager.Instance.Dungeon.data = new DungeonData(12, 12);
        Assert(SewerRejected(delegate { p.FindFullRunSewerEntrance(data); }, "current world"),
            "sewer lookup rejects replaced world");
        GameManager.Instance.Dungeon.data = data;
        data.wrongRoomX = 4;
        Assert(SewerRejected(delegate { p.FindFullRunSewerEntrance(data); }, "scanned native room"),
            "sewer lookup rejects wrong room ownership");
        data.wrongRoomX = -1;
        SecretFloorInteractableController duplicate = new SecretFloorInteractableController();
        duplicate.transform.position = entrance.transform.position;
        data.Room.hierarchyParent.entrances.Add(duplicate);
        Assert(SewerRejected(delegate { p.FindFullRunSewerEntrance(data); }, "unique native"),
            "sewer lookup rejects ambiguous runtime entrances");
        data.Room.hierarchyParent.entrances.Clear();
        Assert(SewerRejected(delegate { p.FindFullRunSewerEntrance(data); }, "entrance exists"),
            "sewer lookup cannot fall back to a resource prefab");

        for (int invalid = -1; invalid < 14; invalid++)
        {
            MakeSewer(out p, out data, out entrance);
            switch (invalid)
            {
                case 0: GameManager.Instance.Dungeon.data = new DungeonData(12, 12); break;
                case 1: entrance.gameObject.activeInHierarchy = false; break;
                case 2: entrance.IsResourcefulRatPit = false; break;
                case 3: entrance.GoesToRatFloor = true; break;
                case 4: entrance.targetLevelName = "tt_cathedral"; break;
                case 5: entrance.WorldLocks.Clear(); break;
                case 6: entrance.WorldLocks[1].IsLocked = true; break;
                case 7: entrance.WorldLocks[1].spriteAnimator.playing = true; break;
                case 8: data[5, 5].fallingPrevented = true; break;
                case 9: data[5, 5].type = CellType.FLOOR; break;
                case 10: data.wrongRoomX = 5; break;
                case 11: entrance.placeableWidth = 0; break;
                case 12: entrance.WorldLocks[0] = null; break;
                case 13: entrance.WorldLocks[0].spriteAnimator = null; break;
            }
            Assert(FullRunSewerPitReady(data, data.Room, entrance) == (invalid < 0),
                "sewer readiness validates native state " + invalid);
        }
        MakeSewer(out p, out data, out entrance);
        IEnumerator walk = p.WalkFullRunSewerPit(data, data.Room, entrance);
        Assert(walk.MoveNext() && p.combatPlayer.usingForcedInput
            && p.combatPlayer.forcedInput == new Vector2(1.5f, .5f).normalized,
            "sewer walk uses directional input into the unlocked pit");
        Assert(!p.combatPlayer.IsFalling && p.combatPlayer.LevelToLoadOnPitfall == null
            && p.combatPlayer.m_cachedLevelToLoadOnPitfall == null
            && p.combatPlayer.CenterPosition == new Vector2(3.5f, 4.5f)
            && p.combatPlayer.specRigidbody.Velocity == Vector2.zero && !data[4, 4].fallingPrevented,
            "sewer walk does not force fall destination position velocity or terrain");
        p.combatPlayer.IsFalling = true;
        p.combatPlayer.m_cachedLevelToLoadOnPitfall = "tt_sewer";
        p.combatPlayer.LevelToLoadOnPitfall = string.Empty;
        Assert(walk.MoveNext() && SewerInputReleased(p) && p.messages.Exists(
            delegate(string message) { return message.Contains("native fall target=tt_sewer"); }),
            "sewer native fall releases input without requiring native override");
        Assert(p.combatPlayer.LevelToLoadOnPitfall == string.Empty
            && p.combatPlayer.m_cachedLevelToLoadOnPitfall == "tt_sewer",
            "sewer fall observation preserves native cached and cleared trigger fields");
        GameManager.Instance.IsLoadingLevel = true;
        Assert(!walk.MoveNext() && SewerInputReleased(p), "sewer loading follows observed native fall");

        for (int failure = 0; failure < 9; failure++)
        {
            MakeSewer(out p, out data, out entrance);
            walk = p.WalkFullRunSewerPit(data, data.Room, entrance);
            walk.MoveNext();
            p.combatPlayer.forceFire = p.combatPlayer.forceFireDown = p.combatPlayer.forceFireUp = true;
            p.combatPlayer.forceAimPoint = new Vector2(1f, 1f); p.combatHolding = true;
            string expected = "";
            switch (failure)
            {
                case 0: Time.realtimeSinceStartup = 40.01f; expected = "native sewer pit walk"; break;
                case 1: GameManager.Instance.Dungeon.data = new DungeonData(12, 12); expected = "world/player changed"; break;
                case 2: entrance.WorldLocks[0].IsLocked = true; expected = "remains natively unlocked"; break;
                case 3: p.combatPlayer.IsFalling = true; p.combatPlayer.m_cachedLevelToLoadOnPitfall = "wrong"; expected = "assigned pitfall destination"; break;
                case 4: GameManager.Instance.IsLoadingLevel = true; expected = "fall precedes level loading"; break;
                case 5: p.combatPlayer.IsFlying = true; expected = "remains grounded"; break;
                case 6: p.combatPlayer.healthHaver.IsDead = true; expected = "world/player changed"; break;
                case 7: p.combatPlayer.IsFalling = true; p.combatPlayer.LevelToLoadOnPitfall = "tt_sewer"; expected = "assigned pitfall destination"; break;
                case 8: p.combatPlayer.IsFalling = true; p.combatPlayer.m_cachedLevelToLoadOnPitfall = string.Empty; expected = "assigned pitfall destination"; break;
            }
            Assert(SewerRejected(delegate { walk.MoveNext(); }, expected) && SewerInputReleased(p),
                "sewer failure releases driver input " + failure);
        }
        MakeSewer(out p, out data, out entrance);
        walk = p.WalkFullRunSewerPit(data, data.Room, entrance); walk.MoveNext();
        ((IDisposable)walk).Dispose();
        Assert(SewerInputReleased(p) && !p.combatPlayer.IsInputOverridden && p.combatActive,
            "sewer cancellation cleans only its input without deactivating combat");
        MakeSewer(out p, out data, out entrance);
        p.combatPlayer.IsDodgeRolling = true;
        p.combatPlayer.usingForcedInput = true; p.combatPlayer.forcedInput = new Vector2(1f, 0f);
        walk = p.WalkFullRunSewerPit(data, data.Room, entrance);
        Assert(walk.MoveNext() && SewerInputReleased(p) && p.combatPlayer.IsDodgeRolling,
            "sewer waits for native roll without retaining walking input");
        ((IDisposable)walk).Dispose();
        MakeSewer(out p, out data, out entrance);
        p.combatPlayer.CenterPosition = p.combatPlayer.specRigidbody.UnitCenter = new Vector2(2.5f, 4.5f);
        p.fullRunFloorCells[data.Room] = new List<Vector2> { p.combatPlayer.CenterPosition };
        walk = p.WalkFullRunSewerPit(data, data.Room, entrance);
        Assert(SewerRejected(delegate { walk.MoveNext(); }, "final walk stays") && SewerInputReleased(p),
            "sewer final direct input is bounded to short native segment");
        MakeSewer(out p, out data, out entrance);
        p.combatPlayer.CenterPosition = p.combatPlayer.specRigidbody.UnitCenter = new Vector2(3.4f, 3.4f);
        p.fullRunFloorCells[data.Room] = new List<Vector2> { p.combatPlayer.CenterPosition };
        data[3, 3].type = CellType.WALL;
        walk = p.WalkFullRunSewerPit(data, data.Room, entrance);
        Assert(SewerRejected(delegate { walk.MoveNext(); }, "final walk stays") && SewerInputReleased(p),
            "sewer final segment cannot cross wall before its pit");
        GameManager.Instance.IsLoadingLevel = false;
    }
    private static void BarrelCombatChecks()
    {
        ExplosionData data = new ExplosionData { pushRadius = 5f, damageRadius = 1f, doDamage = false };
        ExplosionData fallback = new ExplosionData { pushRadius = 8f };
        Assert(FullRunBarrelExplosionReach(data, fallback) == 5f,
            "barrel blast uses push radius even without damage");
        data.useDefaultExplosion = true;
        Assert(FullRunBarrelExplosionReach(data, fallback) == 8f, "barrel blast resolves native default data");
        Assert(float.IsPositiveInfinity(FullRunBarrelExplosionReach(data, null)),
            "barrel blast rejects unresolved default");
        data.useDefaultExplosion = false; data.pushRadius = -5f;
        Assert(FullRunBarrelExplosionReach(data, fallback) == 5f, "barrel blast accounts for squared negative radius");
        foreach (float invalid in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            data.pushRadius = invalid;
            Assert(float.IsPositiveInfinity(FullRunBarrelExplosionReach(data, fallback)),
                "barrel blast rejects invalid radius " + invalid);
        }
        data.pushRadius = 5f;
        AIActor enemy = new AIActor { explosions = new[] { new ExplodeOnDeath {
            enabled = false, explosionData = data, LinearChainExplosion = true,
            ChainDistance = 10f, LinearChainExplosionData = new ExplosionData { pushRadius = 3f } } } };
        Assert(FullRunBarrelEnemyReach(enemy, fallback) == 13f,
            "barrel blast includes chain distance and disabled mirror resources");
        enemy.explosions[0].ChainDistance = float.NaN;
        Assert(float.IsPositiveInfinity(FullRunBarrelEnemyReach(enemy, fallback)), "barrel blast rejects invalid chain distance");
        enemy.explosions[0].LinearChainExplosion = false;
        Assert(FullRunBarrelEnemyReach(enemy, fallback) == 5f, "barrel blast ignores disabled chain");
        Assert(FullRunBarrelEnemyReach(new AIActor(), fallback) == 0f, "barrel blast ordinary enemy has no invented radius");
        DungeonData world = new DungeonData(20, 20);
        GameManager.Instance.Dungeon.data = world;
        RealPlayProbe p = new RealPlayProbe();
        p.combatPlayer.CurrentRoom = world.Room;
        p.combatPlayer.CenterPosition = new Vector2(2.5f, 2.5f);
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = new Vector2(3.5f, 3.5f);
        barrel.minor.CenterPoint = new Vector2(4f, 4f);
        p.fullRunRouteBarrels.Add(barrel);
        enemy.ParentRoom = world.Room;
        enemy.specRigidbody = new SpeculativeRigidbody { UnitCenter = new Vector2(10.5f, 4f) };
        enemy.CenterPosition = enemy.specRigidbody.UnitCenter;
        List<AIActor> enemies = new List<AIActor> { enemy };
        float clearance;
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f,
            "barrel threat inactive outside route");
        p.fullRunBarrelRouteData = world;
        Assert(p.FullRunBarrelThreats(enemies, out clearance) && clearance == 8f,
            "barrel threat holds at native center radius plus margin");
        enemy.specRigidbody.UnitCenter = new Vector2(10.6f, 4f);
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 8f,
            "barrel threat releases fire outside blast margin but retains distant stance");
        enemy.ParentRoom = new RoomHandler();
        world.wrongRoomX = 10;
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f,
            "barrel threat ignores other room");
        world.wrongRoomX = -1;
        enemy.ParentRoom = world.Room;
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f, "barrel threat ignores replaced world");
        GameManager.Instance.Dungeon.data = world;
        barrel.minor.IsBroken = true;
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f, "barrel threat ignores broken original");
        barrel.minor.IsBroken = false;
        Vector2 ordinary = new Vector2(5.5f, 5.5f), far = new Vector2(14.5f, 4.5f);
        Vector2 occupied = new Vector2(15.5f, 4.5f), island = new Vector2(18.5f, 4.5f);
        p.fullRunFloorCells[world.Room] = new List<Vector2> { ordinary, far, occupied, island };
        world[15, 4].isOccupied = true;
        for (int y = 0; y < 20; y++) world[17, y].type = CellType.WALL;
        Assert(p.FullRunBarrelFightGoal(world.Room, ordinary, 15f) == far,
            "barrel fight selects distant connected unoccupied native ground");
        Assert(p.FullRunBarrelFightGoal(world.Room, far, 8f) == far,
            "barrel fight preserves already distant ordinary goal");
        Assert(p.FullRunBarrelFightGoal(world.Room, ordinary, 0f) == ordinary,
            "barrel fight preserves ordinary nonexplosive combat");
        GameManager.Instance.Dungeon.data = new DungeonData(20, 20);
        Assert(p.FullRunBarrelFightGoal(world.Room, ordinary, 15f) == ordinary,
            "barrel fight ignores replaced world");
        Assert(data.pushRadius == 5f && data.damageRadius == 1f && !data.doDamage
            && !barrel.minor.IsBroken && !barrel.minor.OnlyBrokenByCode
            && barrel.specRigidbody.UnitCenter == new Vector2(3.5f, 3.5f)
            && barrel.specRigidbody.Velocity == Vector2.zero
            && p.combatPlayer.CenterPosition == new Vector2(2.5f, 2.5f),
            "barrel tactic never changes damage barrel or player position");
    }
    private static void BarrelStandingChecks()
    {
        DungeonData world = new DungeonData(30, 20);
        GameManager.Instance.Dungeon.data = world;
        RealPlayProbe p = new RealPlayProbe();
        p.combatPlayer.CurrentRoom = world.Room;
        p.combatPlayer.CenterPosition = new Vector2(2.5f, 2.5f);
        p.fullRunBarrelRouteData = world;
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = barrel.minor.CenterPoint = new Vector2(4f, 4f);
        p.fullRunRouteBarrels.Add(barrel);
        Assert(p.FullRunBarrelStandClearance(0f) == 8f,
            "standing clearance exists before any explosive enemy");
        Assert(p.FullRunBarrelStandClearance(18f) == 18f,
            "standing clearance grows with the observed explosion envelope");
        Assert(p.FullRunBarrelStandClearance(8f) == 18f && p.FullRunBarrelStandClearance(0f) == 18f,
            "standing clearance survives smaller enemies and empty waves");
        Vector2 ordinary = new Vector2(5.5f, 5.5f), far = new Vector2(24.5f, 4.5f);
        p.fullRunFloorCells[world.Room] = new List<Vector2> { ordinary, far };
        Assert(p.FullRunBarrelFightGoal(world.Room, ordinary, p.FullRunBarrelStandClearance(0f)) == far,
            "empty wave still selects distant native ground");
        RoomHandler second = new RoomHandler();
        world.roomAt = delegate(IntVector2 cell) { return cell.x >= 20 ? second : world.Room; };
        p.combatPlayer.CurrentRoom = second;
        Assert(p.FullRunBarrelStandClearance(30f) == 0f,
            "standing clearance ignores rooms with no original barrel");
        KickableObject other = new KickableObject();
        other.specRigidbody.UnitCenter = other.minor.CenterPoint = new Vector2(24f, 4f);
        p.fullRunRouteBarrels.Add(other);
        Assert(p.FullRunBarrelStandClearance(0f) == 8f,
            "standing clearance history is per room");
        p.combatPlayer.CurrentRoom = world.Room;
        Assert(p.FullRunBarrelStandClearance(0f) == 18f,
            "standing clearance retains original room history");
        barrel.minor.IsBroken = true;
        Assert(p.FullRunBarrelStandClearance(18f) == 0f,
            "standing clearance stops after original barrel breaks");
        barrel.minor.IsBroken = false;
        GameManager.Instance.Dungeon.data = new DungeonData(30, 20);
        Assert(p.FullRunBarrelStandClearance(18f) == 0f,
            "standing clearance ignores replaced dungeon");
        GameManager.Instance.Dungeon.data = world;
        p.fullRunBarrelRouteData = null;
        Assert(p.FullRunBarrelStandClearance(18f) == 0f,
            "standing clearance ignores completed route");
        p.fullRunBarrelRouteData = world;
        p.fullRunBarrelStandClearances.Clear();
        Assert(p.FullRunBarrelStandClearance(0f) == 8f,
            "standing clearance reset does not inherit earlier route");
        p.combatPlayer.CurrentRoom = null;
        Assert(p.FullRunBarrelStandClearance(18f) == 0f,
            "standing clearance rejects missing player room");
        Assert(p.combatPlayer.CenterPosition == new Vector2(2.5f, 2.5f)
            && barrel.minor.CenterPoint == new Vector2(4f, 4f)
            && !barrel.minor.IsBroken && barrel.specRigidbody.Velocity == Vector2.zero,
            "standing clearance never moves players or changes barrels");
    }
    private static void BarrelMirrorRoomChecks()
    {
        DungeonData world = new DungeonData(30, 20);
        GameManager.Instance.Dungeon.data = world;
        RoomHandler elsewhere = new RoomHandler();
        world.roomAt = delegate(IntVector2 cell) { return cell.x >= 20 ? elsewhere : world.Room; };
        RealPlayProbe p = new RealPlayProbe();
        p.combatPlayer.CurrentRoom = world.Room;
        p.combatPlayer.CenterPosition = new Vector2(2.5f, 2.5f);
        p.fullRunBarrelRouteData = world;
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = barrel.minor.CenterPoint = new Vector2(4f, 4f);
        p.fullRunRouteBarrels.Add(barrel);
        AIActor enemy = new AIActor {
            CenterPosition = new Vector2(10.5f, 4f),
            specRigidbody = new SpeculativeRigidbody { UnitCenter = new Vector2(10.5f, 4f) },
            explosions = new[] { new ExplodeOnDeath { enabled = false,
                explosionData = new ExplosionData { pushRadius = 5f } } }
        };
        List<AIActor> enemies = new List<AIActor> { enemy };
        float clearance;
        Assert(p.FullRunBarrelThreats(enemies, out clearance) && clearance == 8f,
            "barrel threat includes physical-room mirror with no parent");
        enemy.ParentRoom = elsewhere;
        Assert(p.FullRunBarrelThreats(enemies, out clearance) && clearance == 8f,
            "barrel threat includes physical-room mirror with stale parent");
        enemy.ParentRoom = null;
        enemy.CenterPosition = enemy.specRigidbody.UnitCenter = new Vector2(10.6f, 4f);
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 8f,
            "barrel mirror uses live distance after cached reach");
        enemy.CenterPosition = new Vector2(21.5f, 4f);
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f,
            "barrel threat excludes parked mirror by physical room");
        enemy.ParentRoom = elsewhere;
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f,
            "barrel threat excludes foreign parent and physical room");
        enemy.ParentRoom = world.Room;
        enemy.specRigidbody.UnitCenter = new Vector2(10.5f, 4f);
        Assert(p.FullRunBarrelThreats(enemies, out clearance) && clearance == 8f,
            "barrel threat preserves native parent-room admission");
        enemy.ParentRoom = null;
        enemy.CenterPosition = new Vector2(-1f, 4f);
        world.roomAt = delegate(IntVector2 cell) { return cell.x < 0 ? null : world.Room; };
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f,
            "barrel threat excludes mirror without any current room");
        enemy.CenterPosition = new Vector2(10.5f, 4f);
        enemy.specRigidbody = null;
        Assert(!p.FullRunBarrelThreats(enemies, out clearance) && clearance == 0f,
            "barrel threat ignores mirror with no body");
        Assert(enemy.ParentRoom == null && !enemy.explosions[0].enabled
            && enemy.explosions[0].explosionData.pushRadius == 5f
            && barrel.specRigidbody.UnitCenter == new Vector2(4f, 4f)
            && p.combatPlayer.CenterPosition == new Vector2(2.5f, 2.5f),
            "barrel mirror admission does not mutate game state");
    }
    private static void InteractionDiagnosticChecks()
    {
        DungeonData data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        GameManager.Instance.IsLoadingLevel = false;
        Time.realtimeSinceStartup = 300f;
        RealPlayProbe p = new RealPlayProbe { FullRunMode = true };
        p.combatPlayer.CurrentRoom = data.Room;
        p.combatPlayer.CenterPosition = new Vector2(5.25f, 5.75f);
        p.combatPathStart = new IntVector2(5, 5);
        FixedInteractable target = new FixedInteractable();
        data.Room.interactionTarget = target;
        List<Vector2> candidates = new List<Vector2> { new Vector2(7.5f, 5.5f) };
        SpeculativeRigidbody body = new SpeculativeRigidbody();
        for (int i = 0; i < 20; i++)
        {
            PixelCollider collider = new PixelCollider {
                UnitBottomLeft = new Vector2(6f, 6f), UnitTopRight = new Vector2(6.5f, 6.5f) };
            body.PixelColliders.Add(collider);
            p.fullRunObstacles.Add(collider, new FullRunObstacle { body = body, collider = collider });
        }
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        int queries = native.queries, passable = native.passableQueries;
        p.ObserveFullRunInteractionRoute(data.Room, data, target, candidates, 1, 1);
        Assert(p.messages.Count == 18, "interaction diagnostic caps nearby collider records");
        Assert(p.messages[0].Contains("here=5.25,5.75 start=5,5 candidates=1 admitted=1 failedPaths=1"),
            "interaction diagnostic retains exact origin and actual search counts");
        Assert(native.passableQueries - passable == 50 && p.messages[1].Contains(":False/True/"),
            "interaction diagnostic separates native occupied and fixture gates over bounded grid");
        Assert(p.messages[2].Contains("colliderIndex=0 layer=LowObstacle")
            && p.messages[17].Contains("colliderIndex=15 layer=LowObstacle"),
            "interaction diagnostic distinguishes colliders on the same native body");
        Assert(native.queries == queries && p.combatPlayer.CenterPosition == new Vector2(5.25f, 5.75f)
            && p.combatPathStart == new IntVector2(5, 5) && body.enabled && body.PixelColliders[0].Enabled,
            "interaction diagnostic does not search paths or modify native state");
        int count = p.messages.Count;
        GameManager.Instance.Dungeon.data = new DungeonData(12, 12);
        p.ObserveFullRunInteractionRoute(data.Room, data, target, candidates, 1, 1);
        Assert(p.messages.Count == count, "interaction diagnostic rejects replacement world");
        GameManager.Instance.Dungeon.data = data;
        p.throwLog = true;
        p.ObserveFullRunInteractionRoute(data.Room, data, target, candidates, 1, 1);
        p.throwLog = false;
        Assert(p.messages.Count == count, "interaction diagnostic swallows logging failure");
        p.fullRunObstacles.Clear(); p.messages.Clear();
        native.rejectPath = true; native.requireOccupied = false; native.reachAt = null;
        IEnumerator select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 345f);
        select.MoveNext(); select.MoveNext(); select.MoveNext();
        count = p.messages.Count;
        select.MoveNext(); select.MoveNext();
        Assert(count == 2 && p.messages.Count == count, "interaction diagnostic runs once per failed reselection");
        Time.realtimeSinceStartup = 346f;
        bool timeout = false;
        try { select.MoveNext(); } catch (TimeoutException ex) { timeout = ex.Message == "FULLRUN interaction route"; }
        Assert(timeout, "interaction diagnostic preserves original reselection deadline");
        native.rejectPath = false;
    }
    private static void InteractionNativeReadyChecks()
    {
        DungeonData data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        Time.realtimeSinceStartup = 300f;
        RealPlayProbe p = new RealPlayProbe { FullRunMode = true, combatLineClear = false,
            combatProgressAt = 300f, combatMoveLogAt = 1000f };
        p.combatPlayer.CurrentRoom = data.Room;
        Vector2 here = new Vector2(1.5f, 1.5f), goal = new Vector2(2.25f, 1.75f);
        p.combatPlayer.CenterPosition = here;
        FixedInteractable target = new FixedInteractable { distance = .125f };
        FixedInteractable competitor = new FixedInteractable();
        data.Room.interactionTarget = target;
        List<Vector2> candidates = new List<Vector2> { goal };
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        native.rejectPath = true; native.requireOccupied = false; native.reachAt = null;
        int queries = native.queries;
        IEnumerator select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 345f, false);
        Assert(select.MoveNext() && select.Current == null, "native-ready selection retains neutral frame");
        Assert(!select.MoveNext() && native.queries == queries && p.fullRunWalkGoal == here,
            "native-ready selection avoids an unnecessary route");
        p.combatPlayer.forcedInput = new Vector2(1f, 0f); p.combatPlayer.usingForcedInput = true;
        IEnumerator walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "native-ready", candidates, 345f, false);
        Assert(!walk.MoveNext() && native.queries == queries,
            "native-ready walk ends away from the preselected point");
        Assert(p.combatPlayer.CenterPosition == here && p.combatPlayer.forcedInput == Vector2.zero
            && !p.combatPlayer.usingForcedInput && p.pitPlannerCalls == 0,
            "native-ready arrival releases input without moving or rolling");
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "directional", candidates, 345f);
        Assert(walk.MoveNext(), "directional interactions retain exact arrival by default");
        ((IDisposable)walk).Dispose();

        data.Room.interactionTarget = competitor;
        select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 345f, false);
        select.MoveNext();
        Assert(select.MoveNext(), "native-ready selection still rejects a competing target");
        ((IDisposable)select).Dispose();
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "competitor", candidates, 345f, false);
        Assert(walk.MoveNext(), "native-ready walk still rejects a competing target");
        ((IDisposable)walk).Dispose();
        data.Room.interactionTarget = target;
        foreach (float distance in new float[] { 1f, -1f, float.NaN, float.PositiveInfinity })
        {
            target.distance = distance;
            walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "range", candidates, 345f, false);
            Assert(walk.MoveNext(), "native-ready walk rejects invalid or out-of-range distance " + distance);
            ((IDisposable)walk).Dispose();
        }
        target.distance = .125f;
        for (int state = 0; state < 5; state++)
        {
            p.combatPlayer.IsFalling = state == 0;
            p.combatPlayer.IsGhost = state == 1;
            p.combatPlayer.IsInputOverridden = state == 2;
            GameManager.Instance.IsLoadingLevel = state == 3;
            p.combatPlayer.CurrentRoom = state == 4 ? new RoomHandler() : data.Room;
            walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "state", candidates, 345f, false);
            Assert(walk.MoveNext(), "native-ready walk rejects unavailable player/world state " + state);
            ((IDisposable)walk).Dispose();
        }
        p.combatPlayer.IsFalling = p.combatPlayer.IsGhost = p.combatPlayer.IsInputOverridden = false;
        GameManager.Instance.IsLoadingLevel = false;
        p.combatPlayer.CurrentRoom = data.Room;

        data.Room.nearestAt = delegate(Vector2 point) { return point == here ? competitor : target; };
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "reselection", candidates, 345f, false);
        Assert(walk.MoveNext() && walk.Current is IEnumerator, "native-ready mode still reselects a lost route");
        select = (IEnumerator)walk.Current;
        Assert(select.MoveNext(), "native-ready nested reselection retains neutral frame");
        data.Room.nearestAt = null;
        queries = native.queries;
        Assert(!select.MoveNext() && native.queries == queries && p.fullRunWalkGoal == here,
            "reselection preserves native-ready arrival mode");
        Assert(walk.MoveNext() && !walk.MoveNext(), "native-ready walk completes after reselection admission");

        native.rejectPath = false; native.emitEndpoint = true; p.combatLineClear = true;
        data.Room.nearestAt = delegate(Vector2 point) { return point == here ? competitor : target; };
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, goal, "approaching", candidates, 345f, false);
        Assert(walk.MoveNext() && walk.Current == null, "native-ready mode walks while target is not selected");
        data.Room.nearestAt = null;
        queries = native.queries;
        Assert(!walk.MoveNext() && native.queries == queries && p.combatPlayer.CenterPosition == here,
            "native-ready mode stops as soon as actual selection changes");
        select = p.ReselectFullRunInteractionGoal(data.Room, data, target, candidates, 301f, false);
        select.MoveNext();
        Time.realtimeSinceStartup = 302f;
        bool expired = false;
        try { select.MoveNext(); } catch (TimeoutException) { expired = true; }
        Assert(expired, "native-ready reselection retains the original deadline");
        native.emitEndpoint = false;
    }
    private static void InteractionLostRouteChecks()
    {
        DungeonData data = new DungeonData(12, 12);
        GameManager.Instance.Dungeon.data = data;
        Time.realtimeSinceStartup = 300f;
        RealPlayProbe p = new RealPlayProbe { FullRunMode = true, combatLineClear = false,
            combatProgressAt = 300f, combatMoveLogAt = 1000f };
        p.combatPlayer.CurrentRoom = data.Room;
        p.combatPlayer.CenterPosition = new Vector2(1.5f, 1.5f);
        FixedInteractable target = new FixedInteractable { distance = .5f };
        data.Room.interactionTarget = target;
        Vector2 blocked = new Vector2(5.5f, 5.5f), alternative = new Vector2(2.5f, 5.5f);
        List<Vector2> candidates = new List<Vector2> { blocked, alternative };
        Pathfinding.Pathfinder native = Pathfinding.Pathfinder.Instance;
        native.rejectPath = false; native.requireOccupied = false;
        native.reachAt = delegate(IntVector2 cell) { return cell.x == 2; };
        Assert(p.FullRunInteractionGoalAllowed(data.Room, data, target, blocked),
            "lost route may retain an admissible interaction endpoint");
        IEnumerator walk = p.WalkFullRunInteractionForTest(data.Room, data, target, blocked, "test", candidates, 345f);
        Assert(walk.MoveNext() && walk.Current is IEnumerator,
            "lost interaction path reselects despite admissible endpoint");
        IEnumerator select = (IEnumerator)walk.Current;
        Assert(select.MoveNext() && select.Current == null && p.combatPlayer.forcedInput == Vector2.zero,
            "lost interaction path starts neutral reselection");
        int count = 0;
        while (select.MoveNext() && ++count < 10) { }
        Assert(count < 10 && p.fullRunWalkGoal == alternative,
            "lost interaction path selects a complete native alternative");
        Assert(p.combatPlayer.CenterPosition == new Vector2(1.5f, 1.5f) && p.pitPlannerCalls == 0,
            "lost interaction route never moves player or rolls directly");
        Assert(walk.MoveNext() && walk.Current == null, "walk resumes after route selection");
        p.combatPlayer.CenterPosition = alternative;
        Assert(!walk.MoveNext() && !p.combatPlayer.usingForcedInput && p.combatPlayer.forcedInput == Vector2.zero,
            "reselected interaction finishes only after actual arrival");

        p.combatPlayer.CenterPosition = new Vector2(1.5f, 1.5f);
        p.combatProgressAt = 300f; p.combatRepathAt = 0f;
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, blocked, "no alternatives");
        Assert(walk.MoveNext() && walk.Current == null,
            "interaction without candidates does not invent a route");
        p.combatLineClear = true; p.combatRepathAt = 0f;
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, blocked, "clear final leg", candidates);
        Assert(walk.MoveNext() && walk.Current == null,
            "clear native final leg does not trigger reselection");
        p.combatLineClear = false; p.combatRepathAt = 0f;
        native.reachAt = null;
        native.emitEndpoint = true;
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, blocked, "remaining path", candidates);
        Assert(walk.MoveNext() && walk.Current == null && p.combatPathAt < p.combatPath.Count,
            "interaction preserves remaining native path");
        native.emitEndpoint = false; native.rejectPath = true;
        p.combatAvoidUntil = 305f;
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, blocked, "active avoidance", candidates);
        Assert(walk.MoveNext() && walk.Current == null,
            "interaction waits for current native avoidance");
        p.combatAvoidUntil = 0f;
        walk = p.WalkFullRunInteractionForTest(data.Room, data, target, blocked, "deadline", candidates, 301f);
        walk.MoveNext(); select = (IEnumerator)walk.Current;
        Assert(select != null && select.MoveNext(), "blocked interaction enters bounded reselection");
        Time.realtimeSinceStartup = 302f;
        bool expired = false;
        try { select.MoveNext(); } catch (TimeoutException) { expired = true; }
        Assert(expired, "lost interaction path preserves original absolute deadline");
        native.rejectPath = false; native.reachAt = null;
    }
    private static void BarrelGunEnvelopeChecks()
    {
        RealPlayProbe p = new RealPlayProbe();
        DungeonData data = new DungeonData(20, 20);
        GameManager.Instance.Dungeon.data = data;
        p.fullRunBarrelRouteData = data;
        KickableObject barrel = new KickableObject();
        barrel.specRigidbody.UnitCenter = new Vector2(5f, 1.5f);
        barrel.specRigidbody.PrimaryPixelCollider = new PixelCollider {
            UnitBottomLeft = new Vector2(4f, 1f), UnitTopRight = new Vector2(6f, 2f) };
        p.fullRunRouteBarrels.Add(barrel);
        Gun gun = new Gun { DefaultModule = new ProjectileModule() };
        p.combatPlayer.CurrentGun = gun;
        Vector2 direction = new Vector2(1f, 0f);
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel requires retained starter");
        p.fullRunBarrelCombatGun = new Gun();
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel requires selected starter instance");
        p.fullRunBarrelCombatGun = gun;
        Assert(p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel straight starter clearance");
        gun.barrelOffset.position = new Vector2(0f, .5f);
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel muzzle offset envelope");
        Assert(p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, false), "barrel muzzle does not alter roll envelope");
        gun.barrelOffset.position = Vector2.zero;
        gun.DefaultModule.positionOffset = new Vector2(0f, .5f);
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel module offset envelope");
        gun.DefaultModule.positionOffset = Vector2.zero;
        gun.DefaultModule.angleFromAim = 10f;
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel native angle offset envelope");
        gun.DefaultModule.angleFromAim = -10f;
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel negative angle conservative envelope");
        gun.DefaultModule.angleFromAim = 0f;
        gun.barrelOffset = null;
        Assert(!p.FullRunBarrelInputClear(Vector2.zero, direction, 10f, true), "barrel missing muzzle blocks firing");
        Assert(p.combatPlayer.CurrentGun == gun && !barrel.minor.IsBroken
            && gun.DefaultModule.angleFromAim == 0f, "barrel gate does not equip or mutate projectile");
    }

    public static int Main(string[] args)
    {
        try
        {
            string root = args[0];
            CombatStateChecks();
            BossExitChecks(root);
            FireplaceChecks(root);
            BarrelRoutingChecks();
            BarrelObservationChecks();
            BarrelMotionChecks();
            BarrelSegmentChecks();
            BarrelStopChecks();
            RouteChecks(root);
            InputReleaseChecks();
            ObstacleChecks();
            ThroneInputChecks();
            EndingHazardChecks();
            EndingChestChecks();
            BobSupportChecks();
            GroundedPixelSupportChecks();
            GroundedPixelCandidateChecks(root);
            DiagonalRollChecks(root);
            BobCarryChecks();
            CircleBobRollChecks(root);
            RoomGoalChecks();
            CombatTargetChecks();
            ArrivalChecks();
            Vector2 from = new Vector2(0f, 0f), to = new Vector2(5f, 0f);
            Vector2 lo = new Vector2(-0.7f, -0.6f), hi = new Vector2(0.7f, 0.6f);
            Assert(FullRunPlatformEnvelopeClear(from, to, lo, hi,
                new Vector2(2f, 3f), new Vector2(4f, 5f), 0f, 0.7f), "distant stationary platform permits roll");
            Assert(!FullRunPlatformEnvelopeClear(from, to, lo, hi,
                new Vector2(2f, 3f), new Vector2(4f, 5f), 4f, 0.7f), "approaching platform blocks roll envelope");
            Assert(!FullRunPlatformEnvelopeClear(from, to, lo, hi,
                new Vector2(2f, -1f), new Vector2(4f, 1f), 0f, 0.7f), "overlapping platform blocks even at reversal");
            Assert(!FullRunPlatformEnvelopeClear(from, to, lo, hi,
                new Vector2(2f, 0.7f), new Vector2(4f, 2f), 0f, 0.7f), "player extent and margin block near platform");
            Assert(FullRunPlatformEnvelopeClear(to, from, lo, hi,
                new Vector2(2f, -5f), new Vector2(4f, -3f), 1f, 0.7f), "reverse roll separated from platform");
            Assert(!FullRunPlatformEnvelopeClear(from, to, lo, hi,
                new Vector2(2f, 3f), new Vector2(4f, 5f), float.NaN, 0.7f), "invalid platform speed fails closed");
            Assert(!FullRunPlatformEnvelopeClear(from, to, lo, hi,
                new Vector2(2f, 3f), new Vector2(4f, 5f), 0f, 0f), "invalid roll duration fails closed");
            RealPlayProbe rollProbe = new RealPlayProbe();
            rollProbe.combatPlayer.specRigidbody.PrimaryPixelCollider = new PixelCollider {
                UnitBottomLeft = lo, UnitTopRight = hi };
            MovingPlatform moving = new MovingPlatform();
            moving.specRigidbody.PrimaryPixelCollider = new PixelCollider {
                UnitBottomLeft = new Vector2(2f, 3f), UnitTopRight = new Vector2(4f, 5f) };
            moving.mover = new PathMover { AbsPathSpeed = 4f };
            UnityEngine.Object.platforms = new MovingPlatform[] { moving };
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "paused platform retains resume speed bound");
            moving.specRigidbody.enabled = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "disabled moving platform does not block launch");
            moving.specRigidbody.enabled = true;
            moving.specRigidbody.gameObject.activeInHierarchy = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "inactive moving platform does not block launch");
            moving.specRigidbody.gameObject.activeInHierarchy = true;
            moving.specRigidbody.PrimaryPixelCollider.Enabled = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "disabled platform collider does not block launch");
            moving.specRigidbody.PrimaryPixelCollider.Enabled = true;
            moving.mover = null; moving.specRigidbody.PathMode = true; moving.specRigidbody.PathSpeed = 4f;
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "native path speed blocks launch");
            moving.specRigidbody.PathMode = false; moving.specRigidbody.Velocity = new Vector2(0f, -4f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "observed platform velocity blocks launch");
            moving.specRigidbody.Velocity = Vector2.zero;
            moving.specRigidbody.PrimaryPixelCollider.UnitBottomLeft = new Vector2(2f, -1f);
            moving.specRigidbody.PrimaryPixelCollider.UnitTopRight = new Vector2(4f, 1f);
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "stationary undriven bridge cannot impart roll movement");
            moving.specRigidbody.PathMode = true; moving.specRigidbody.PathSpeed = 0f;
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "paused path body overlapping roll remains blocked");
            moving.specRigidbody.PathMode = false; moving.mover = new PathMover { AbsPathSpeed = 0f };
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "inactive mover overlapping roll remains blocked");
            moving.mover = null; moving.specRigidbody.Velocity = new Vector2(float.NaN, 0f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "unknown velocity cannot bypass roll envelope");
            moving.specRigidbody.Velocity = new Vector2(float.PositiveInfinity, 0f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "infinite velocity cannot bypass roll envelope");
            moving.specRigidbody.Velocity = new Vector2(0.01f, 0f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "slow drifting bridge remains blocked");
            UnityEngine.Object.platforms = new MovingPlatform[0];
            PathingTrapController trap = new PathingTrapController();
            PixelCollider trapCollider = new PixelCollider {
                UnitBottomLeft = new Vector2(2f, -1f), UnitTopRight = new Vector2(4f, 1f), IsTrigger = true };
            trap.specRigidbody.PixelColliders.Add(trapCollider);
            UnityEngine.Object.traps = new PathingTrapController[] { trap };
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "stationary damaging trap blocks roll corridor");
            trapCollider.Enabled = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "disabled trap collider permits roll");
            trapCollider.Enabled = true; trap.specRigidbody.enabled = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "disabled trap body permits roll");
            trap.specRigidbody.enabled = true; trap.specRigidbody.gameObject.activeInHierarchy = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "inactive trap permits roll");
            trap.specRigidbody.gameObject.activeInHierarchy = true; trap.damage = 0f;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "native zero damage trap cannot knock back");
            trap.damage = 0.5f;
            trapCollider.UnitBottomLeft = new Vector2(2f, 3f); trapCollider.UnitTopRight = new Vector2(4f, 5f);
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "distant undriven trap permits roll");
            PixelCollider playerTrigger = new PixelCollider { UnitTopRight = new Vector2(0.7f, 3f) };
            rollProbe.combatPlayer.specRigidbody.PixelColliders.Add(playerTrigger);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "additional player collider participates in trap clearance");
            playerTrigger.Enabled = false;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to), "disabled player collider does not expand trap clearance");
            trap.mover = new PathMover { AbsPathSpeed = 4f };
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "paused path trap retains resume speed bound");
            trap.mover = null; trap.specRigidbody.PathMode = true; trap.specRigidbody.PathSpeed = 4f;
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "native path trap speed blocks roll");
            trap.specRigidbody.PathMode = false; trap.specRigidbody.Velocity = new Vector2(0f, -4f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "observed trap velocity blocks roll");
            trap.specRigidbody.Velocity = new Vector2(float.NaN, 0f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "unknown trap velocity fails closed");
            trap.specRigidbody.Velocity = Vector2.zero;
            trap.specRigidbody.PixelColliders.Add(new PixelCollider {
                UnitBottomLeft = new Vector2(2f, -1f), UnitTopRight = new Vector2(4f, 1f), IsTrigger = true });
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "secondary trap collider also blocks roll");
            Assert(trap.damage == 0.5f && trapCollider.Enabled && trap.specRigidbody.enabled
                && trap.specRigidbody.PixelColliders.Count == 2, "trap checks do not modify native hazard");
            trap.specRigidbody.PixelColliders.RemoveAt(1);
            trapCollider.UnitBottomLeft = new Vector2(2f, 3f);
            trapCollider.UnitTopRight = new Vector2(4f, 5f);
            trap.specRigidbody.Position.UnitPosition = new Vector2(2f, 3f);
            trap.specRigidbody.PathMode = true;
            trap.specRigidbody.PathSpeed = 4f;
            trap.specRigidbody.PathTarget = new IntVector2(12 * 16, 3 * 16);
            trap.specRigidbody.Velocity = new Vector2(4f, 0f);
            trap.mover = new PathMover { AbsPathSpeed = 4f, RoomHandler = new object(),
                Path = new SerializedPath { nodes = new List<SerializedPathNode> {
                    new SerializedPathNode { RoomPosition = new Vector2(-8f, 3f) },
                    new SerializedPathNode { RoomPosition = new Vector2(12f, 3f) } } } };
            Assert(rollProbe.FullRunRollPlatformsClear(from, to),
                "horizontal native trap path cannot approach an adjacent row");
            trap.specRigidbody.PathMode = false; trap.specRigidbody.Velocity = Vector2.zero;
            Assert(rollProbe.FullRunRollPlatformsClear(from, to),
                "paused native horizontal trap retains its path bounds");
            trap.specRigidbody.Velocity = new Vector2(0f, -4f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to),
                "free trap velocity cannot be clipped to an inactive path");
            trap.specRigidbody.Velocity = new Vector2(4f, 0f); trap.specRigidbody.PathMode = true;
            trap.mover.Path.nodes.Add(new SerializedPathNode { RoomPosition = new Vector2(12f, -4f) });
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to),
                "future path corner retains perpendicular trap motion");
            trap.mover.Path.nodes.RemoveAt(2);
            trap.specRigidbody.PathTarget = new IntVector2(12 * 16, -4 * 16);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to),
                "current native target outside serialized path is included");
            trap.specRigidbody.PathTarget = new IntVector2(12 * 16, 3 * 16);
            trap.mover.IsUsingAlternateTargets = true;
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "alternate path falls back to broad motion bound");
            trap.mover.IsUsingAlternateTargets = false;
            SerializedPathNode savedNode = trap.mover.Path.nodes[0];
            trap.mover.Path.nodes[0] = new SerializedPathNode {
                RoomPosition = savedNode.RoomPosition, UsesAlternateTarget = true };
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "alternate node cannot narrow motion bounds");
            trap.mover.Path.nodes[0] = savedNode;
            trap.mover.OnNodeReached = delegate { };
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "custom node callback retains broad bound");
            trap.mover.OnNodeReached = null;
            trap.mover.nodeOffset = new Vector2(0f, -6f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "world node offset participates in bounds");
            trap.mover.nodeOffset = new Vector2(float.NaN, 0f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "invalid node position cannot narrow bounds");
            trap.mover.nodeOffset = Vector2.zero;
            trap.specRigidbody.Velocity = new Vector2(float.NaN, 0f);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "valid path cannot mask unknown speed");
            trap.specRigidbody.Velocity = new Vector2(4f, 0f);
            trap.specRigidbody.Position.UnitPosition = new Vector2(2f, float.NaN);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "invalid current position retains broad bound");
            trap.specRigidbody.Position.UnitPosition = new Vector2(2f, 3f);
            trap.mover.RoomHandler = null;
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "missing path room retains broad bound");
            trap.mover.RoomHandler = new object();
            trap.mover.Path.nodes.RemoveAt(1);
            Assert(!rollProbe.FullRunRollPlatformsClear(from, to), "incomplete native path retains broad bound");
            UnityEngine.Object.traps = new PathingTrapController[0];
            DungeonData platformData = new DungeonData(3, 3);
            CellData pit = platformData[1, 1];
            pit.type = CellType.PIT;
            Assert(!FullRunWalkable(platformData, 1, 1), "unbridged pit is not walkable");
            SpeculativeRigidbody platform = new SpeculativeRigidbody();
            platform.PrimaryPixelCollider = new PixelCollider {
                UnitBottomLeft = new Vector2(1f, 1f), UnitTopRight = new Vector2(2f - 1f / 16f, 2f - 1f / 16f) };
            pit.platforms = new List<SpeculativeRigidbody> { null, platform };
            Assert(!FullRunBridgeReady(true, null), "missing bridge is not ready");
            Assert(!FullRunBridgeReady(false, platform), "living boss bridge is not ready");
            Assert(FullRunBridgeReady(true, platform), "enabled death bridge is ready");
            platform.enabled = false;
            Assert(!FullRunBridgeReady(true, platform), "killed flag before bridge extension is not ready");
            platform.enabled = true;
            platform.gameObject.activeInHierarchy = false;
            Assert(!FullRunBridgeReady(true, platform), "inactive death bridge is not ready");
            platform.gameObject.activeInHierarchy = true;
            platform.PrimaryPixelCollider.Enabled = false;
            Assert(!FullRunBridgeReady(true, platform), "disabled death bridge collider is not ready");
            platform.PrimaryPixelCollider.Enabled = true;
            Assert(FullRunWalkable(platformData, 1, 1), "active platform supports a complete cell");
            platform.PrimaryPixelCollider.mask = delegate(IntVector2 pixel) { return pixel.x != 16 || pixel.y != 16; };
            Assert(!FullRunWalkable(platformData, 1, 1), "platform mask rejects unsupported corner despite full bounds");
            platform.PrimaryPixelCollider.mask = delegate(IntVector2 pixel) { return pixel.x != 23 || pixel.y != 24; };
            Assert(!FullRunWalkable(platformData, 1, 1), "platform mask rejects an interior hole despite supported corners");
            platform.PrimaryPixelCollider.mask = delegate(IntVector2 pixel) { return pixel.x != 31 || pixel.y != 31; };
            Assert(!FullRunWalkable(platformData, 1, 1), "platform mask checks the last native pixel");
            platform.PrimaryPixelCollider.mask = null;
            Assert(FullRunWalkable(platformData, 1, 1), "complete native pixel mask retains bridge support");
            platform.Velocity = new Vector2(1f, 0f);
            Assert(!FullRunWalkable(platformData, 1, 1), "moving platform is not stable walking support");
            platform.Velocity = new Vector2(float.NaN, 0f);
            Assert(!FullRunWalkable(platformData, 1, 1), "unknown platform velocity fails closed");
            platform.Velocity = Vector2.zero; platform.PathMode = true; platform.PathSpeed = 2f;
            Assert(!FullRunWalkable(platformData, 1, 1), "path-driven platform is not stable walking support");
            platform.PathSpeed = 0f;
            Assert(!FullRunWalkable(platformData, 1, 1), "paused path body is not stable walking support");
            platform.PathMode = false; platform.component = new PathMover { AbsPathSpeed = 2f };
            Assert(!FullRunWalkable(platformData, 1, 1), "inactive path mover is not stable walking support");
            platform.component = null;
            Assert(FullRunWalkable(platformData, 1, 1), "stationary bridge support remains available");
            platform.PrimaryPixelCollider.UnitTopRight = new Vector2(2f - 2f / 16f, 2f - 1f / 16f);
            Assert(!FullRunWalkable(platformData, 1, 1), "platform missing one horizontal pixel is not full support");
            platform.PrimaryPixelCollider.UnitTopRight = new Vector2(2f - 1f / 16f, 2f - 2f / 16f);
            Assert(!FullRunWalkable(platformData, 1, 1), "platform missing one vertical pixel is not full support");
            platform.PrimaryPixelCollider.UnitTopRight = new Vector2(2f - 1f / 16f, 2f - 1f / 16f);
            GameManager.Instance.Dungeon.data = platformData;
            RealPlayProbe platformProbe = new RealPlayProbe();
            platformProbe.FullRunFindPath(new Vector2(0f, 0f), new Vector2(1f, 1f), false);
            Assert((Pathfinding.Pathfinder.Instance.mask & CellTypes.PIT) != 0,
                "native query considers supported pit cells");
            Assert(Pathfinding.Pathfinder.Instance.validator(new IntVector2(1, 1)),
                "native query validator accepts supported platform");
            Assert(Pathfinding.Pathfinder.MaxSteps == 100, "native query restores step budget");
            platform.enabled = false;
            Assert(!FullRunWalkable(platformData, 1, 1), "disabled bridge body is not walkable");
            Assert(!Pathfinding.Pathfinder.Instance.validator(new IntVector2(1, 1)),
                "native query validator rejects unsupported pit");
            Pathfinding.Pathfinder.Instance.throwOnQuery = true;
            try { platformProbe.FullRunFindPath(new Vector2(), new Vector2(), false); }
            catch (InvalidOperationException) { }
            Pathfinding.Pathfinder.Instance.throwOnQuery = false;
            Assert(Pathfinding.Pathfinder.MaxSteps == 100, "failed native query restores step budget");
            platform.enabled = true;
            platform.gameObject.activeInHierarchy = false;
            Assert(!FullRunWalkable(platformData, 1, 1), "inactive bridge is not walkable");
            platform.gameObject.activeInHierarchy = true;
            platform.PrimaryPixelCollider.Enabled = false;
            Assert(!FullRunWalkable(platformData, 1, 1), "disabled bridge collider is not walkable");
            platform.PrimaryPixelCollider.Enabled = true;
            platform.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1.1f, 1f);
            Assert(!FullRunWalkable(platformData, 1, 1), "partial platform overlap is not full cell support");
            platform.PrimaryPixelCollider.UnitBottomLeft = new Vector2(1f, 1f);
            pit.type = CellType.WALL;
            Assert(!FullRunWalkable(platformData, 1, 1), "platform registration cannot make walls walkable");
            Assert(!FullRunWalkable(platformData, -1, 1), "out of bounds remains blocked");
            Vector2 left = new Vector2(1.5f, 2.5f), right = new Vector2(7.5f, 2.5f);
            RealPlayProbe valid = Build(root, "three-cell-gap", Gap(10, 3, 5), 4f);
            Assert(valid.Connects(left, right) && valid.Connects(right, left), "three-cell gap has bidirectional native-distance links");
            bool distancesMatch = true;
            foreach (FullRunRollEdge edge in valid.fullRunRollEdges)
            {
                float dx = edge.to.x - edge.from.x, dy = edge.to.y - edge.from.y;
                distancesMatch &= Math.Abs(dx * dx + dy * dy - 16f) < 0.0001f;
            }
            Assert(distancesMatch, "every link preserves native roll distance");
            Assert(Build(root, "long-gap", Gap(15, 3, 11), 4f).fullRunRollEdges.Count == 0, "long gap is not traversable");
            DungeonData wall = Gap(10, 3, 5);
            for (int x = 3; x <= 5; x++) for (int y = 0; y < wall.Height; y++) wall[x, y].type = CellType.WALL;
            Assert(Build(root, "wall", wall, 4f).fullRunRollEdges.Count == 0, "walls are never roll links");
            DungeonData wallInPit = Gap(10, 3, 5);
            for (int y = 0; y < wallInPit.Height; y++) wallInPit[4, y].type = CellType.WALL;
            Assert(Build(root, "wall-in-pit", wallInPit, 4f).fullRunRollEdges.Count == 0,
                "roll cross-section rejects a wall between unsupported pit cells");
            DungeonData occupied = Gap(10, 3, 5);
            for (int x = 6; x < occupied.Width; x++) for (int y = 0; y < occupied.Height; y++) occupied[x, y].isOccupied = true;
            Assert(Build(root, "occupied", occupied, 4f).fullRunRollEdges.Count == 0, "occupied landing or launch is rejected");
            DungeonData bridge = Gap(10, 3, 5);
            for (int x = 3; x <= 5; x++) for (int y = 0; y < bridge.Height; y++) bridge[x, y].fallingPrevented = true;
            RealPlayProbe bridged = Build(root, "bridge", bridge, 4f);
            Assert(bridged.FullRunRegionAt(left) == bridged.FullRunRegionAt(right) && bridged.fullRunRollEdges.Count == 0,
                "native falling-prevented bridge is walking topology");
            DungeonData island = Gap(17, 4, 12);
            for (int x = 7; x <= 9; x++) for (int y = 0; y < island.Height; y++) island[x, y].type = CellType.FLOOR;
            RealPlayProbe chain = Build(root, "island", island, 4f);
            Vector2 middle = new Vector2(8.5f, 2.5f), far = new Vector2(15.5f, 2.5f);
            Assert(chain.Connects(left, middle) && chain.Connects(middle, far) && !chain.Connects(left, far),
                "island requires separate rolls, not a long jump");
            SpeculativeRigidbody transientBridge = new SpeculativeRigidbody {
                Velocity = new Vector2(1f, 0f),
                PrimaryPixelCollider = new PixelCollider {
                    UnitBottomLeft = new Vector2(10f, 0f),
                    UnitTopRight = new Vector2(13f - 1f / 16f, island.Height - 1f / 16f) } };
            for (int x = 10; x <= 12; x++)
                for (int y = 0; y < island.Height; y++)
                    island[x, y].platforms = new List<SpeculativeRigidbody> { transientBridge };
            RealPlayProbe movingBridge = Build(root, "moving-bridge", island, 4f);
            Assert(movingBridge.FullRunRegionAt(middle) != movingBridge.FullRunRegionAt(far)
                && movingBridge.Connects(middle, far), "moving platform cannot merge cached floor regions");
            transientBridge.PrimaryPixelCollider.UnitBottomLeft = new Vector2(10f, 20f);
            transientBridge.PrimaryPixelCollider.UnitTopRight = new Vector2(13f, 24f);
            Assert(movingBridge.FullRunRegionAt(middle) != movingBridge.FullRunRegionAt(far),
                "platform departure cannot leave cached walking connectivity");
            RealPlayProbe nativeDistance = Build(root, "live-distance-island", island, 5f);
            Assert(nativeDistance.Connects(left, middle) && nativeDistance.Connects(middle, far)
                && !nativeDistance.Connects(left, far), "observed five-unit roll can land on the narrow island");
            RealPlayProbe partialFlight = Build(root, "partial-flight", Gap(10, 3, 5), 5f, .75f);
            Assert(partialFlight.Connects(left, right), "launch can approach the edge before partial-flight roll");
            bool floorAtGrounding = true;
            foreach (FullRunRollEdge edge in partialFlight.fullRunRollEdges)
                floorAtGrounding &= partialFlight.FullRunRegionAt(edge.from + edge.direction * (5f * .75f - .2f)) == edge.toRegion;
            Assert(floorAtGrounding, "every link lands before the guaranteed airborne interval ends");
            Assert(Build(root, "insufficient-flight", Gap(10, 3, 5), 5f, .5f).fullRunRollEdges.Count == 0,
                "ground slide distance cannot bridge a pit");
            Assert(Build(root, "short-distance", Gap(10, 3, 5), 3f).fullRunRollEdges.Count == 0,
                "insufficient native distance is rejected");
            Assert(Build(root, "subcell-launch", Gap(10, 3, 5), 3.5f).Connects(left, right),
                "subcell launch retains a safe floor landing");
            foreach (float distance in new float[] { 0f, -1f, float.NaN, float.PositiveInfinity, 17f })
            {
                bool rejected = false;
                try { Build(root, "invalid-" + checks, Gap(10, 3, 5), distance); }
                catch (InvalidOperationException) { rejected = true; }
                Assert(rejected, "invalid native distance rejected: " + distance);
            }
            ReadyRollSelectionChecks(root);
            SolidBodyRollChecks();
            EndingWalkObserverChecks();
            InteractionRepathChecks();
            FireplaceCandidateChecks();
            FireplaceSwitchChecks();
            BarrelCombatChecks();
            SewerChecks();
            InteractionLostRouteChecks();
            InteractionNativeReadyChecks();
            InteractionDiagnosticChecks();
            BarrelMirrorRoomChecks();
            BarrelGunEnvelopeChecks();
            BarrelStandingChecks();
            BarrelBlockStandChecks();
            Console.WriteLine("checks=" + checks + " failures=0"); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
