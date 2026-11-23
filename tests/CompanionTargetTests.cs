using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Dungeonator;
using UnityEngine;
using Pathfinding;

namespace FullInspector { public class InspectorShowIfAttribute : Attribute { public InspectorShowIfAttribute(string name) { } } }
namespace UnityEngine
{
    public partial class Component
    {
        public GameObject gameObject;
        public AIShooter aiShooter { get { return GetComponent<AIShooter>(); } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        public readonly List<Component> components = new List<Component>();
        public T Add<T>() where T : Component, new() { T value = new T(); value.gameObject = this; components.Add(value); return value; }
        public T GetComponent<T>() where T : class { foreach (Component value in components) if (value is T) return value as T; return null; }
    }
    public partial class Transform
    {
        public Vector3 position;
        public Transform parent;
        public GameObject owner;
        public T GetComponent<T>() where T : class { return owner == null ? null : owner.GetComponent<T>(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() { return new Vector2(x, y); }
    }
    public static partial class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Min(float left, float right) { return Math.Min(left, right); }
        public static float Lerp(float left, float right, float amount) { return left + (right - left) * Math.Max(0, Math.Min(1, amount)); }
    }
    public partial struct Vector2
    {
        public Vector2 normalized { get { return magnitude == 0 ? zero : this * (1 / magnitude); } }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public Vector2 WithX(float value) { return new Vector2(value, y); }
        public Vector3 ToVector3ZUp(float depth) { return new Vector3(x, y, depth); }
    }
    public struct Color { public static Color red; }
    public static class Debug { public static void Log(string text) { } }
}
public enum VectorConversions { Floor }
public static class CompanionFixtureVectors
{
    public static IntVector2 IntXY(this Vector3 value, VectorConversions conversion = VectorConversions.Floor) { return new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y)); }
    public static IntVector2 ToIntVector2(this Vector2 value, VectorConversions conversion) { return new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y)); }
    public static RoomHandler GetAbsoluteRoom(this Vector2 value) { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y))); }
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return value.XY().GetAbsoluteRoom(); }
}
public partial struct IntVector2
{
    public Vector2 ToCenterVector2() { return new Vector2(x + 0.5f, y + 0.5f); }
    public static bool operator ==(IntVector2 left, IntVector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(IntVector2 left, IntVector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is IntVector2 && this == (IntVector2)value; }
    public override int GetHashCode() { return x ^ y; }
}
namespace Pathfinding
{
    public delegate bool CellValidator(IntVector2 position);
    public class Path { public float InaccurateLength; public bool WillReachFinalGoal = true; }
}
public static class BraveUtility
{
    public enum LogVerbosity { IMPORTANT }
    public static void Log(string message, Color color, LogVerbosity verbosity) { throw new InvalidOperationException(message); }
}
public static class BraveTime { public static float DeltaTime = 0.1f; }
public class AIAnimator : Component
{
    public float CurrentClipProgress;
    public bool IsPlaying(string animation) { return false; }
    public void PlayUntilFinished(string animation) { }
}
public class tk2dSpriteAnimator : Component
{
    public bool Playing;
    public bool IsPlaying(string animation) { return false; }
    public void Play(string animation) { }
}
public class tk2dBaseSprite { public Vector2 WorldTopCenter; }
public static class SpawnManager { public static void Despawn(GameObject root) { } }
public static class ResourceCache { public static object Acquire(string path) { throw new NotSupportedException("Fear VFX is outside fixture scenarios"); } }
public class AIShooter : Component { public Gun EquippedGun; public readonly List<Vector2> aims = new List<Vector2>(); public void AimAtPoint(Vector2 position) { aims.Add(position); } }
public class HealthHaver : Component { public bool IsDead, PreventAllDamage; }
public partial class GameActor : Component
{
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver;
    public BehaviorSpeculator behaviorSpeculator;
    public Vector2 CenterPosition { get { return transform.position.XY(); } }
    public bool IsFalling, IsStealthed;
}
public class PlayerController : GameActor { public RoomHandler CurrentRoom; public bool IsInCombat, IsOverPitAtAll, IsInMinecart; }
public partial class AIActor : GameActor
{
    public bool IsNormalEnemy = true, IsGone, IsHarmlessEnemy, IgnoreForRoomClear, SuppressTargetSwitch, HasBeenEngaged = true;
    public bool IsWorthShootingAt = true;
    public bool CanTargetEnemies = true, CanTargetPlayers;
    public PlayerController CompanionOwner;
    public GameActor PlayerTarget { get; set; }
    public RoomHandler ParentRoom;
    public SpeculativeRigidbody OverrideTarget;
    public IntVector2 GridPosition { get { return transform.position.IntXY(); } }
    public int pathClears;
    public delegate void MovementModifier(ref Vector2 voluntary, ref Vector2 involuntary);
    public MovementModifier MovementModifiers;
    public float DustUpInterval, LocalDeltaTime = 0.1f;
    public bool IsOverPitAtAll, FallingProhibited, BehaviorOverridesVelocity, PathComplete = true;
    public Vector2 BehaviorVelocity, SpawnPosition;
    public IntVector2 SpawnGridPosition, Clearance = new IntVector2(1, 1);
    public CellTypes PathableTiles = CellTypes.FLOOR;
    public Pathfinding.Path Path;
    public bool HasLineOfSightToTarget = true;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public readonly List<Vector2> pathRequests = new List<Vector2>();
    public void PathfindToPosition(Vector2 position, Vector2? overrideTarget = null, bool smooth = false,
        CellValidator cellValidator = null, object pathOptions = null, CellTypes? overrideTiles = null) { pathRequests.Add(position); }
    public void CompanionWarp(Vector2 position) { throw new NotSupportedException("Warp not part of target-to-seek fixture"); }
    public GameObject PlayEffectOnActor(GameObject effect, Vector2 position, bool attached, bool alreadyMiddleCenter) { throw new NotSupportedException("Fear VFX not exercised"); }
    public void ClearPath() { pathClears++; }
}
public class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
    public AIActor aiActor;
    public Vector2 Velocity;
    public bool CollideWithOthers = true;
    public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
}
public enum ColliderType { HitBox }
public class CompanionController : Component { public bool IsBeingPet; public GameActor m_pettingDoer; public Vector2 m_petOffset; }
public partial class BehaviorSpeculator : Component
{
    private AIActor m_aiActor;
    private GameActor m_playerTarget;
    public float AttackCooldown, CooldownScale = 1;
    public bool PreventMovement, IsInterruptable = true;
    public FleePlayerData FleePlayerData;
    public float LocalDeltaTime { get { return m_aiActor.LocalDeltaTime; } }
    public List<BehaviorBase> OverrideBehaviors = new List<BehaviorBase>(), OtherBehaviors = new List<BehaviorBase>();
    public List<TargetBehaviorBase> TargetBehaviors = new List<TargetBehaviorBase>();
    public List<MovementBehaviorBase> MovementBehaviors = new List<MovementBehaviorBase>();
    public List<AttackBehaviorBase> AttackBehaviors = new List<AttackBehaviorBase>();
    public void Bind(AIActor actor) { m_aiActor = actor; actor.behaviorSpeculator = this; }
    public void Interrupt() { throw new NotSupportedException("Fear interrupt not exercised"); }
    public void StartNativeBehaviors()
    {
        m_behaviors.AddRange(TargetBehaviors); m_behaviors.AddRange(MovementBehaviors);
        StartBehaviors();
    }
    public void TickNativeBehaviors(float delta)
    {
        m_tickTimer = delta; m_aiActor.LocalDeltaTime = delta;
        UpkeepBehaviors(true); UpdateBehaviors(true, false);
    }
}
public class Projectile : Component { public GameActor Owner; }
public class Gun : Component { public GameActor CurrentOwner; private void DealDamageToEnemiesInArc() { } }
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
    public Dungeon Dungeon = new Dungeon();
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsLoadingLevel;
    public enum LevelOverrideState { NONE, END_TIMES }
    public LevelOverrideState CurrentLevelOverrideState;
    public PlayerController GetActivePlayerClosestToPoint(Vector2 position)
    {
        PlayerController selected = null; float distance = float.PositiveInfinity;
        foreach (PlayerController player in AllPlayers) { float current = Vector2.Distance(position, player.CenterPosition); if (current < distance) { selected = player; distance = current; } }
        return selected;
    }
}
namespace Dungeonator
{
    [Flags] public enum CellTypes { FLOOR = 1, PIT = 2 }
    public class CellData { public bool IsPlayerInaccessible, isExitCell; public bool IsPassable = true; }
    public class CellArea { public IntVector2 basePosition; }
    public partial class RoomHandler
    {
        public CellArea area = new CellArea();
        public List<AIActor> NativeEnemies { get { return activeEnemies; } set { activeEnemies = value; } }
        public AIActor GetRandomActiveEnemy(bool allowHarmless) { throw new NotSupportedException(); }
        public IntVector2? GetNearestAvailableCell(Vector2 position, IntVector2 clearance, CellTypes tiles, bool canPassOccupied, CellValidator validator) { throw new NotSupportedException("Path solver not exercised"); }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly RoomHandler first = new RoomHandler { NativeEnemies = new List<AIActor>() };
        public readonly RoomHandler second = new RoomHandler { NativeEnemies = new List<AIActor>(), area = new CellArea { basePosition = new IntVector2(100, 0) } };
        public readonly CellData cell = new CellData();
        public CellData this[IntVector2 position] { get { return CheckInBoundsAndValid(position) ? cell : null; } }
        public bool CheckInBoundsAndValid(IntVector2 cell) { return cell.x >= -50 && cell.x < 200 && cell.y >= -50 && cell.y < 50; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return !CheckInBoundsAndValid(cell) ? null : cell.x < 100 ? first : second; }
    }
}
namespace EtgMultiplayer
{
    internal class ReplicaRootPlayback { public void Restore() { } }
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true;
        private int myFloor = 7;
        private sealed class EnemyState { public AIActor actor; public int floor = 7; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private static int checks, failures;
        private static void Check(bool condition, string label) { checks++; Console.WriteLine((condition ? "PASS " : "FAIL ") + label); if (!condition) failures++; }
        private static T Actor<T>(float horizontal) where T : GameActor, new()
        {
            GameObject root = new GameObject(); T actor = root.Add<T>();
            actor.transform.owner = root; actor.transform.position = new Vector3(horizontal, 0, 0);
            actor.specRigidbody = root.Add<SpeculativeRigidbody>(); actor.specRigidbody.UnitCenter = actor.CenterPosition; actor.specRigidbody.aiActor = actor as AIActor;
            actor.healthHaver = root.Add<HealthHaver>(); return actor;
        }
        private static EtgMultiplayerPlugin Fresh()
        {
            Instance = new EtgMultiplayerPlugin(); GameManager.Instance = new GameManager();
            PlayerController player = Actor<PlayerController>(0); GameManager.Instance.PrimaryPlayer = player;
            player.CurrentRoom = GameManager.Instance.Dungeon.data.first; GameManager.Instance.AllPlayers = new[] { player };
            return Instance;
        }
        private AIActor Enemy(float position, int floor = 7, bool marker = true)
        {
            AIActor actor = Actor<AIActor>(position);
            if (marker) actor.gameObject.Add<NetworkEnemyReplica>();
            enemyStates.Add(enemyStates.Count, new EnemyState { actor = actor, floor = floor }); return actor;
        }
        private static TargetPlayerBehavior Target(AIActor companion)
        {
            companion.gameObject.Add<AIAnimator>(); BehaviorSpeculator speculator = companion.gameObject.Add<BehaviorSpeculator>(); speculator.Bind(companion);
            TargetPlayerBehavior target = new TargetPlayerBehavior(); target.Init(companion.gameObject, companion, null); target.Start(); return target;
        }
        private static void Minimum()
        {
            EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0);
            companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
            AIActor farther = plugin.Enemy(30), nearest = plugin.Enemy(20);
            TargetPlayerBehavior target = Target(companion);
            BehaviorResult result = target.Update();
            Check(ReferenceEquals(companion.PlayerTarget, nearest) && ReferenceEquals(companion.TargetRigidbody, nearest.specRigidbody), "native Target Init Update selects nearest remote body beyond Radius");
            Check(result == BehaviorResult.SkipRemainingClassBehaviors, "native target result retained");
            Check(GameManager.Instance.PrimaryPlayer.CurrentRoom.NativeEnemies.Count == 0 && nearest.ParentRoom == null && farther.ParentRoom == null, "query does not register or parent network bodies");
            nearest.IsGone = true; target.ObjectPermanence = false; target.SetDeltaTime(0.1f); target.Upkeep(); target.Update();
            Check(ReferenceEquals(companion.PlayerTarget, nearest), "native SearchInterval prevents early refresh");
            target.SetDeltaTime(0.2f); target.Upkeep(); target.Update();
            Check(ReferenceEquals(companion.PlayerTarget, farther), "native Upkeep resumes filtered nearest selection");
        }
        private static void Movement()
        {
            foreach (bool syncEnemies in new[] { true, false })
            {
                EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0);
                companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
                GameManager.Instance.PrimaryPlayer.transform.position = new Vector3(2, 0, 0);
                GameManager.Instance.PrimaryPlayer.specRigidbody.UnitCenter = GameManager.Instance.PrimaryPlayer.CenterPosition;
                AIActor remote = plugin.Enemy(20);
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                plugin.networkRooms.Add(NetworkRoomKey(room.area.basePosition), new NetworkRoom { flags = (byte)(syncEnemies ? 4 : 0), enemies = 0 });
                companion.gameObject.Add<AIAnimator>(); BehaviorSpeculator speculator = companion.gameObject.Add<BehaviorSpeculator>(); speculator.Bind(companion);
                speculator.TargetBehaviors.Add(new TargetPlayerBehavior { Radius = 35, LineOfSight = true, ObjectPermanence = true, SearchInterval = 0.25f });
                speculator.MovementBehaviors.Add(new CompanionFollowPlayerBehavior { DisableInCombat = true, PathInterval = 0.25f,
                    IdealRadius = 3, CatchUpRadius = 8, CatchUpAccelTime = 3, CatchUpSpeed = 6, CatchUpMaxSpeed = 10 });
                speculator.MovementBehaviors.Add(new SeekTargetBehavior { CustomRange = -1, StopWhenInRange = false, LineOfSight = true,
                    ReturnToSpawn = false, PathInterval = 0.25f, SpecifyRange = false });
                speculator.StartNativeBehaviors(); speculator.TickNativeBehaviors(0.1f);
                Check(ReferenceEquals(companion.PlayerTarget, remote), "scheduler selects distant network target " + syncEnemies);
                Check(room.HasActiveEnemies(RoomHandler.ActiveEnemyType.All) == syncEnemies && !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear),
                    "existing production room prefix reads All flags separately from clear count " + syncEnemies);
                Check(companion.pathRequests.Count == (syncEnemies ? 1 : 0) && (!syncEnemies ||
                    Vector2.Distance(companion.pathRequests[0], remote.CenterPosition) == 0),
                    "native Follow yields to Seek only with synchronized enemy flag " + syncEnemies);
                Check(room.NativeEnemies.Count == 0 && remote.ParentRoom == null && companion.CenterPosition.x == 0,
                    "movement records path request without room registration or simulated travel " + syncEnemies);
            }
        }
        private static void NativeFilters()
        {
            foreach (string gate in new[] { "gone", "harmless", "nonnormal", "prevent", "destroyed", "no-health", "ignored-clear", "not-worth", "unengaged", "initial-dead" })
            {
                EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0);
                companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
                AIActor nearer = plugin.Enemy(5), farther = plugin.Enemy(20);
                if (gate == "gone") nearer.IsGone = true;
                if (gate == "harmless") nearer.IsHarmlessEnemy = true;
                if (gate == "nonnormal") nearer.IsNormalEnemy = false;
                if (gate == "prevent") nearer.healthHaver.PreventAllDamage = true;
                if (gate == "destroyed") nearer.destroyed = true;
                if (gate == "no-health") nearer.healthHaver = null;
                if (gate == "ignored-clear") nearer.IgnoreForRoomClear = true;
                if (gate == "not-worth") nearer.IsWorthShootingAt = false;
                if (gate == "unengaged") nearer.HasBeenEngaged = false;
                if (gate == "initial-dead") nearer.healthHaver.IsDead = true;
                TargetPlayerBehavior target = Target(companion); target.Update();
                bool reject = gate == "gone" || gate == "harmless" || gate == "nonnormal" || gate == "prevent" || gate == "destroyed";
                Check(ReferenceEquals(companion.PlayerTarget, reject ? farther : nearer), "native candidate filter preserved " + gate);
            }
            foreach (bool stealth in new[] { true, false })
            {
                EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0);
                companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
                GameManager.Instance.PrimaryPlayer.IsStealthed = stealth;
                AIActor enemy = plugin.Enemy(20); TargetPlayerBehavior target = Target(companion); target.Update();
                Check(companion.PlayerTarget == (stealth ? null : enemy), "native owner stealth gate preserved " + stealth);
            }
            EtgMultiplayerPlugin selfPlugin = Fresh(); AIActor self = selfPlugin.Enemy(0); self.CompanionOwner = GameManager.Instance.PrimaryPlayer;
            AIActor other = selfPlugin.Enemy(20); Target(self).Update();
            Check(ReferenceEquals(self.PlayerTarget, other), "native excludes querying actor from candidates");
        }
        private static void OwnerAndRoom()
        {
            foreach (string mode in new[] { "local", "host", "no-session", "no-plugin", "foreign", "unowned", "native-player-target" })
            {
                EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0);
                companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
                AIActor replica = plugin.Enemy(20), native = Actor<AIActor>(10);
                RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom; room.NativeEnemies.Add(native);
                if (mode == "host") plugin.IsClient = false;
                if (mode == "no-session") plugin.sessionStarted = false;
                if (mode == "no-plugin") Instance = null;
                if (mode == "foreign") companion.CompanionOwner = Actor<PlayerController>(0);
                if (mode == "unowned") companion.CompanionOwner = null;
                if (mode == "native-player-target") { companion.CanTargetEnemies = false; companion.CanTargetPlayers = true; }
                Target(companion).Update();
                GameActor expected = mode == "local" ? replica : mode == "native-player-target" ? (GameActor)GameManager.Instance.PrimaryPlayer : native;
                Check(ReferenceEquals(companion.PlayerTarget, expected), "actual query preserves owner and mode gate " + mode);
                Check(room.NativeEnemies.Count == 1 && room.NativeEnemies[0] == native && replica.ParentRoom == null,
                    "owner mode never registers replica " + mode);
            }
            foreach (bool nullList in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(105);
                companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
                plugin.Enemy(105.1f, 6); plugin.Enemy(105.2f, 7, false); plugin.Enemy(99); plugin.Enemy(201);
                plugin.enemyStates.Add(98, new EnemyState());
                AIActor wanted = plugin.Enemy(115);
                wanted.ParentRoom = GameManager.Instance.Dungeon.data.first;
                if (nullList) GameManager.Instance.Dungeon.data.second.NativeEnemies = null;
                Target(companion).Update();
                Check(ReferenceEquals(companion.PlayerTarget, wanted), "actual selector uses companion room floor and replica marker " + nullList);
                Check(wanted.GetAbsoluteParentRoom() == GameManager.Instance.Dungeon.data.second && wanted.ParentRoom == GameManager.Instance.Dungeon.data.first,
                    "native absolute-parent query uses position not stale ParentRoom " + nullList);
            }
        }
        private static void Retention()
        {
            foreach (string change in new[] { "closer", "gone", "dead", "prevent", "falling", "stealth", "other-room", "distance-jump", "no-permanence" })
            {
                EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0);
                companion.IsNormalEnemy = false; companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
                AIActor first = plugin.Enemy(20); TargetPlayerBehavior target = Target(companion); target.Update();
                AIActor second = plugin.Enemy(10);
                if (change == "gone") first.IsGone = true;
                if (change == "dead") first.healthHaver.IsDead = true;
                if (change == "prevent") first.healthHaver.PreventAllDamage = true;
                if (change == "falling") first.IsFalling = true;
                if (change == "stealth") first.IsStealthed = true;
                if (change == "other-room") { first.transform.position = new Vector3(120, 0, 0); first.specRigidbody.UnitCenter = first.CenterPosition; }
                if (change == "distance-jump") { first.transform.position = new Vector3(24, 0, 0); first.specRigidbody.UnitCenter = first.CenterPosition; }
                if (change == "no-permanence") target.ObjectPermanence = false;
                target.SetDeltaTime(0.1f); target.Upkeep(); target.Update();
                Check(ReferenceEquals(companion.PlayerTarget, first), "retention does not skip native search interval " + change);
                target.SetDeltaTime(0.2f); target.Upkeep(); BehaviorResult result = target.Update();
                GameActor expected = change == "closer" || change == "gone" ? first :
                    change == "dead" || change == "prevent" || change == "falling" ? null : (GameActor)second;
                Check(ReferenceEquals(companion.PlayerTarget, expected), "native retention invalidation preserved " + change);
                if (expected == null) Check(result == BehaviorResult.SkipRemainingClassBehaviors && companion.pathClears == 1,
                    "native invalid target clears path and postpones reacquisition " + change);
            }
        }
        private static void SeparateScratchAndIl()
        {
            MethodInfo update = AccessTools.Method(typeof(TargetPlayerBehavior), "Update");
            List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(update);
            MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies", new[] { typeof(RoomHandler.ActiveEnemyType) });
            int index = before.FindIndex(instruction => instruction.Calls(query));
            Check(index >= 0 && before.Count(instruction => instruction.Calls(query)) == 1, "native target has one room query edge");
            DynamicMethod labels = new DynamicMethod("companionLabels", typeof(void), Type.EmptyTypes);
            Label label = labels.GetILGenerator().DefineLabel(); before[index].labels.Add(label);
            before[index].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            List<CodeInstruction> after = CompanionTargetsTranspiler(before).ToList();
            FieldInfo field = AccessTools.Field(typeof(BehaviorBase), "m_aiActor");
            Check(field.IsFamily && after[index].opcode == OpCodes.Ldarg_0 && after[index + 1].opcode == OpCodes.Ldfld &&
                Equals(after[index + 1].operand, field) && after[index + 2].Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CompanionRoomTargets")),
                "transpiler appends actual protected companion field after native room and type");
            Check(after[index].labels.SequenceEqual(before[index].labels) && after[index].blocks.SequenceEqual(before[index].blocks) &&
                after[index + 1].labels.Count == 0 && after[index + 2].blocks.Count == 0,
                "transpiler transfers query branch and exception metadata");
            Check(before.Take(index).Concat(before.Skip(index + 1)).SequenceEqual(after.Take(index).Concat(after.Skip(index + 3))),
                "transpiler preserves all non-query native instructions");
            EtgMultiplayerPlugin plugin = Fresh(); AIActor companion = Actor<AIActor>(0); companion.CompanionOwner = GameManager.Instance.PrimaryPlayer;
            AIActor first = plugin.Enemy(20), second = plugin.Enemy(120); Target(companion).Update();
            List<AIActor> candidates = plugin.companionTargets;
            Projectile projectile = new Projectile { Owner = GameManager.Instance.PrimaryPlayer };
            List<AIActor> projectileCandidates = PlayerProjectileRoomTargets(GameManager.Instance.Dungeon.data.second, RoomHandler.ActiveEnemyType.All, projectile);
            List<AIActor> meleeCandidates = PlayerMeleeRoomTargets(GameManager.Instance.Dungeon.data.second, RoomHandler.ActiveEnemyType.All,
                new Gun { CurrentOwner = GameManager.Instance.PrimaryPlayer });
            Check(candidates.Count == 1 && candidates[0] == first && projectileCandidates.Count == 1 && projectileCandidates[0] == second &&
                meleeCandidates.Count == 1 && meleeCandidates[0] == second && !ReferenceEquals(candidates, projectileCandidates) && !ReferenceEquals(candidates, meleeCandidates),
                "companion scratch survives projectile and melee room queries");
        }
        public static int Run()
        {
            Harmony harmony = new Harmony("etgm.companion.targets.native");
            new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(harmony);
            InstallFixtureRoomHook(harmony);
            Patches patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(TargetPlayerBehavior), "Update"));
            Check(patches != null && patches.Transpilers.Count == 1, "real product installer patches native Target Update");
            Minimum();
            Movement();
            NativeFilters(); OwnerAndRoom(); Retention(); SeparateScratchAndIl();
            Console.WriteLine("COMPANION checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1;
        }
    }
}
public static class CompanionEntry
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) { string path = System.IO.Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll"); return File.Exists(path) ? Assembly.LoadFrom(path) : null; };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); } catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
