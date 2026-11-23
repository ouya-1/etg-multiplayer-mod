using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
    }

    public partial class Component : Object
    {
        public readonly Transform transform = new Transform();
        public bool replica;
        public Projectile attachedProjectile;
        public Component attachedRigidbody;
        public RoomHandler absoluteRoom;
        public RoomHandler GetAbsoluteParentRoom() { return absoluteRoom; }
        public T GetComponent<T>() where T : class { return attachedProjectile as T ?? attachedRigidbody as T; }
    }

    public partial struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * 180.0 / Math.PI); }
        public static float SqrMagnitude(Vector2 value) { return value.sqrMagnitude; }
        public static Vector2 operator +(Vector2 left, Vector2 right)
        { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator *(Vector2 value, float scale)
        { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }

    public partial struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public Vector2 XY() { return new Vector2(x, y); }
    }

    public partial struct Quaternion
    {
        public float angle;
        public static Quaternion Euler(float horizontal, float vertical, float depth)
        { return new Quaternion { angle = depth }; }
    }

    public sealed partial class Transform : Object
    {
        public Vector3 position;
        public Vector3 right = new Vector3(1f, 0f, 0f);
        public Quaternion rotation;
    }

    public static partial class Mathf
    {
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
        public static float MoveTowardsAngle(float current, float target, float limit)
        {
            float difference = (target - current) % 360f;
            if (difference > 180f) difference -= 360f;
            if (difference < -180f) difference += 360f;
            return current + Math.Max(-limit, Math.Min(limit, difference));
        }
    }

    public static class Random
    {
        public static readonly Queue<int> choices = new Queue<int>();
        public static readonly List<int> upperBounds = new List<int>();
        public static int floatCalls;
        public static float value { get { floatCalls++; return 0.25f; } }
        public static int Range(int minimum, int maximum)
        {
            if (minimum != 0 || maximum <= minimum) throw new InvalidOperationException("Unexpected random bounds");
            upperBounds.Add(maximum);
            int selected = choices.Count == 0 ? 0 : choices.Dequeue();
            if (selected < minimum || selected >= maximum) throw new InvalidOperationException("Random input outside bounds");
            return selected;
        }
    }
}

public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}

public enum VectorConversions { Floor }

public static class FixtureVectorConversions
{
    public static IntVector2 IntXY(this Vector2 position, VectorConversions conversion)
    { return new IntVector2(Mathf.FloorToInt(position.x), Mathf.FloorToInt(position.y)); }
#if !PLAYER_PROJECTILE_TARGETS_CHAIN
    public static RoomHandler GetAbsoluteRoom(this Vector2 position)
    { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(position.IntXY(VectorConversions.Floor)); }
#endif
}

public static partial class BraveMathCollege
{
    public static Vector2 DegreesToVector(float angle, float magnitude)
    {
        double radians = angle * Math.PI / 180.0;
        return new Vector2((float)Math.Cos(radians) * magnitude, (float)Math.Sin(radians) * magnitude);
    }
}

public partial class tk2dBaseSprite : Component { public Vector2 WorldCenter; }
public class BraveBehaviour : Component
{
    public tk2dBaseSprite sprite;
    protected virtual void OnDestroy() { }
}
public partial class PlayerController : Component
{
    public RoomHandler CurrentRoom;
    public Vector3 unadjustedAimPoint;
}
public class AIActor : BraveBehaviour
{
    public PlayerController CompanionOwner;
    public Vector2 CenterPosition;
    public bool IsWorthShootingAt = true;
    public bool IsGone, IgnoreForRoomClear, dead;
    public bool vulnerable = true;
    public bool UniquePlayerTargetFlag;
    public bool IsHarmlessEnemy;
}
public partial class Projectile : Component
{
    public Component Owner;
    public Vector2 LastPosition;
    public float LocalDeltaTime = 0.1f;
    public bool shouldRotate = true;
    public Func<Vector2, Vector2> ModifyVelocity;
    public ProjectileMotionModule OverrideMotionModule;
}
public class HelixProjectile : Projectile
{
    public float adjusted;
    public int adjustments;
    public void AdjustRightVector(float angle) { adjusted += angle; adjustments++; }
}
public class CerebralBoreProjectile : Projectile
{
    protected void AcquireTarget() { }
}
public class BehaviorBase { protected AIActor m_aiActor; }
public class TargetPlayerBehavior : BehaviorBase
{
    public void Update() { }
}
public class SpawnProjModifier : Component
{
    private Projectile p;
    private void Update() { }
}
public class InstantlyDamageAllProjectile : Projectile
{
    private void Move() { }
}
public class Gun : Component
{
    public object CurrentOwner;
    private void DealDamageToEnemiesInArc() { }
}
#if !PLAYER_PROJECTILE_TARGETS_CHAIN
public class ChainBulletsModifier : Component
{
    private void DoChain(Projectile projectile, SpeculativeRigidbody hit) { }
}
#if !PLAYER_PROJECTILE_TARGETS_SPAWN
public sealed class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
}
#endif
#endif
public class ProjectileMotionModule
{
    public float adjusted;
    public int adjustments;
    public void AdjustRightVector(float angle) { adjusted += angle; adjustments++; }
}
public partial class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer = new PlayerController();
    public Dungeon Dungeon = new Dungeon();
}

namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { All, RoomClear }
        public List<AIActor> enemies = new List<AIActor>();
        public int queries;
        public ActiveEnemyType lastType;
        public AIActor GetRandomActiveEnemy(bool allowHarmless = true)
        { throw new NotSupportedException("Spawn suite must extract the native random query"); }
        public void ApplyActionToNearbyEnemies(Vector2 position, float radius, Action<AIActor, float> action)
        { throw new NotSupportedException("Instant area behavior belongs to its dedicated fixture"); }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type)
        {
            queries++;
            lastType = type;
            return enemies;
        }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly RoomHandler first = new RoomHandler();
        public readonly RoomHandler second = new RoomHandler();
        public bool CheckInBoundsAndValid(IntVector2 cell)
        { return cell.x >= -50 && cell.x < 200 && cell.y >= -50 && cell.y < 50; }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell)
        { return !CheckInBoundsAndValid(cell) ? null : cell.x < 100 ? first : second; }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true;
        private int myFloor = 7;
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor;
            public bool visible, hittable;
        }
        private static bool IsNetworkEnemyReplica(Component component) { return component.replica; }
        private static int checks, failures, errors;

        private sealed class AssertionFailure : Exception
        {
            public AssertionFailure(string message) : base(message) { }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new AssertionFailure(message); }

        private static void Check(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (AssertionFailure failure)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " | " + failure.Message);
            }
            catch (Exception error)
            {
                errors++;
                Console.WriteLine("ERROR " + name + " | " + error);
            }
        }

        private static EtgMultiplayerPlugin Fresh()
        {
            GameManager.Instance = new GameManager();
            GameManager.Instance.PrimaryPlayer.CurrentRoom = GameManager.Instance.Dungeon.data.first;
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }

        private AIActor AddTarget(float horizontal, float vertical, int floor = 7, bool replica = true)
        {
            AIActor actor = new AIActor { CenterPosition = new Vector2(horizontal, vertical), replica = replica };
            enemyStates.Add(enemyStates.Count + 1, new EnemyState { actor = actor, floor = floor });
            return actor;
        }

        private static Projectile LocalProjectile(float horizontal = 0f)
        {
            return new Projectile { Owner = GameManager.Instance.PrimaryPlayer,
                LastPosition = new Vector2(horizontal, 0f) };
        }

        private static HomingModifier Bind(Projectile projectile, float radius = 10f, float angularVelocity = 540f)
        {
            HomingModifier modifier = new HomingModifier { HomingRadius = radius, AngularVelocity = angularVelocity,
                attachedProjectile = new Projectile { Owner = new PlayerController() },
                sprite = new tk2dBaseSprite { WorldCenter = projectile.LastPosition } };
            modifier.AssignProjectile(projectile);
            AccessTools.Method(typeof(HomingModifier), "Start").Invoke(modifier, null);
            Require(projectile.ModifyVelocity != null && modifier.attachedProjectile.ModifyVelocity == null,
                "native Start did not bind the assigned projectile");
            return modifier;
        }

        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.001f; }

        public static int Run(string mode)
        {
            try
            {
                if (mode != "candidate" && mode != "no-hook") throw new ArgumentException("Unknown mode");
                if (mode == "candidate")
                    new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(new Harmony("etgm.1030.homing.fixture"));
            }
            catch (Exception error)
            {
                Console.WriteLine("ERROR installation | " + error);
                return 2;
            }

            Check("il-query-stack-and-preservation", delegate {
                MethodInfo native = AccessTools.Method(typeof(HomingModifier), "ModifyVelocity");
                MethodInfo query = AccessTools.Method(typeof(RoomHandler), "GetActiveEnemies",
                    new Type[] { typeof(RoomHandler.ActiveEnemyType) });
                MethodInfo adapter = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerProjectileRoomTargets");
                FieldInfo field = AccessTools.Field(typeof(HomingModifier), "m_projectile");
                ILGenerator generator;
                List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(native, out generator);
                Require(original.Count(instruction => instruction.Calls(query)) == 1,
                    "native source must have one exact room query");
                int queryIndex = original.FindIndex(instruction => instruction.Calls(query));
                Label target = generator.DefineLabel();
                original[queryIndex].labels.Add(target);
                List<CodeInstruction> changed = PlayerProjectileTargetsTranspiler(original, native).ToList();
                Require(changed.Count == original.Count + 2 && changed[queryIndex].opcode == OpCodes.Ldarg_0
                    && changed[queryIndex + 1].opcode == OpCodes.Ldfld && Equals(changed[queryIndex + 1].operand, field)
                    && changed[queryIndex + 2].Calls(adapter), "query stack is not room,type,this.m_projectile");
                Require(field.IsFamily && changed[queryIndex].labels.Contains(target)
                    && changed[queryIndex].blocks.SequenceEqual(original[queryIndex].blocks)
                    && changed.Count(instruction => instruction.Calls(query)) == 0,
                    "protected field or branch metadata was lost");
                Require(original.Take(queryIndex).Concat(original.Skip(queryIndex + 1)).SequenceEqual(
                    changed.Take(queryIndex).Concat(changed.Skip(queryIndex + 3))),
                    "transpiler changed instructions outside the room query");
            });

            Check("client-normal-resource-turns", delegate {
                float[] radii = { 10f, 6f, 5f };
                float[] angular = { 540f, 500f, 600f };
                for (int index = 0; index < radii.Length; index++)
                {
                    EtgMultiplayerPlugin plugin = Fresh();
                    plugin.AddTarget(0f, radii[index] / 2f);
                    Projectile projectile = LocalProjectile();
                    HomingModifier modifier = Bind(projectile, radii[index], angular[index]);
                    Vector2 velocity = projectile.ModifyVelocity(new Vector2(10f, 0f));
                    float expected = angular[index] * 0.5f * projectile.LocalDeltaTime;
                    Require(Near(velocity.ToAngle(), expected) && Near(velocity.magnitude, 10f)
                        && Near(modifier.transform.rotation.angle, expected), "local replica did not produce the native turn");
                    Require(GameManager.Instance.Dungeon.data.first.queries == 0,
                        "client local homing queried native room enemies");
                }
            });

            Check("assign-projectile-room-floor", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                plugin.AddTarget(105f, -0.1f, 6);
                plugin.AddTarget(105f, -0.2f, 7, false);
                plugin.AddTarget(99f, 0f);
                plugin.AddTarget(105f, 3f);
                Projectile projectile = LocalProjectile(105f);
                Bind(projectile);
                Vector2 velocity = projectile.ModifyVelocity(new Vector2(10f, 0f));
                Require(velocity.y > 0f && Near(velocity.ToAngle(), 37.8f),
                    "assigned projectile did not use its room and current-floor replica");
                Require(GameManager.Instance.PrimaryPlayer.CurrentRoom == GameManager.Instance.Dungeon.data.first,
                    "fixture did not separate owner and projectile rooms");
                Require(GameManager.Instance.Dungeon.data.first.queries == 0
                    && GameManager.Instance.Dungeon.data.second.queries == 0, "replica query fell back to native enemies");
            });

            Check("selector-retains-native-filter-inputs", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor ordinary = plugin.AddTarget(0f, 3f);
                AIActor unworthy = plugin.AddTarget(0f, 2f); unworthy.IsWorthShootingAt = false;
                AIActor gone = plugin.AddTarget(0f, 1f); gone.IsGone = true;
                ordinary.IgnoreForRoomClear = true;
                ordinary.dead = true;
                ordinary.vulnerable = false;
                plugin.AddTarget(1f, 1f, 8);
                plugin.AddTarget(1f, 1f, 7, false);
                plugin.AddTarget(105f, 1f);
                plugin.AddTarget(300f, 1f);
                List<AIActor> targets = PlayerProjectileRoomTargets(GameManager.Instance.Dungeon.data.first,
                    RoomHandler.ActiveEnemyType.All, LocalProjectile());
                Require(targets.Count == 3 && targets.Contains(ordinary) && targets.Contains(unworthy) && targets.Contains(gone),
                    "selector added target filters beyond replica floor and room membership");
                Require(!plugin.enemyStates[1].visible && !plugin.enemyStates[1].hittable,
                    "fixture did not cover invisible and unhittable target inputs");
            });

            Check("selector-scratch-reuse-no-room-mutation", delegate {
                EtgMultiplayerPlugin plugin = Fresh();
                AIActor first = plugin.AddTarget(0f, 3f);
                AIActor second = plugin.AddTarget(105f, 3f);
                RoomHandler firstRoom = GameManager.Instance.Dungeon.data.first;
                RoomHandler secondRoom = GameManager.Instance.Dungeon.data.second;
                AIActor native = new AIActor(); firstRoom.enemies.Add(native);
                Projectile projectile = LocalProjectile();
                List<AIActor> firstList = PlayerProjectileRoomTargets(firstRoom, RoomHandler.ActiveEnemyType.All, projectile);
                Require(firstList.Count == 1 && firstList[0] == first, "first query membership is wrong");
                List<AIActor> secondList = PlayerProjectileRoomTargets(secondRoom, RoomHandler.ActiveEnemyType.All, projectile);
                Require(ReferenceEquals(firstList, secondList) && secondList.Count == 1 && secondList[0] == second,
                    "scratch list was allocated again or retained the previous room");
                plugin.enemyStates.Remove(2);
                Require(PlayerProjectileRoomTargets(secondRoom, RoomHandler.ActiveEnemyType.All, projectile).Count == 0,
                    "retired replica survived the next query");
                Require(firstRoom.enemies.Count == 1 && firstRoom.enemies[0] == native && secondRoom.enemies.Count == 0,
                    "adapter mutated native room registration");
            });

            Check("fallback-native-query-identity", delegate {
                for (int modeIndex = 0; modeIndex < 5; modeIndex++)
                {
                    EtgMultiplayerPlugin plugin = Fresh();
                    Projectile projectile = LocalProjectile();
                    RoomHandler room = GameManager.Instance.Dungeon.data.first;
                    plugin.AddTarget(0f, 3f);
                    if (modeIndex == 0) Instance = null;
                    if (modeIndex == 1) plugin.sessionStarted = false;
                    if (modeIndex == 2) plugin.IsClient = false;
                    if (modeIndex == 3) projectile.Owner = new PlayerController();
                    if (modeIndex == 4) projectile.Owner = new AIActor();
                    Require(ReferenceEquals(PlayerProjectileRoomTargets(room, RoomHandler.ActiveEnemyType.RoomClear, projectile), room.enemies)
                        && room.queries == 1 && room.lastType == RoomHandler.ActiveEnemyType.RoomClear,
                        "fallback changed native list identity or query type");
                }
            });

            Check("fallback-native-algorithm", delegate {
                for (int modeIndex = 0; modeIndex < 5; modeIndex++)
                {
                    EtgMultiplayerPlugin plugin = Fresh();
                    plugin.AddTarget(0f, 1f);
                    RoomHandler room = GameManager.Instance.Dungeon.data.first;
                    room.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -5f) });
                    Projectile projectile = LocalProjectile();
                    if (modeIndex == 0) Instance = null;
                    if (modeIndex == 1) plugin.sessionStarted = false;
                    if (modeIndex == 2) plugin.IsClient = false;
                    if (modeIndex == 3) projectile.Owner = new PlayerController();
                    if (modeIndex == 4) projectile.Owner = null;
                    Bind(projectile);
                    Require(Near(projectile.ModifyVelocity(new Vector2(10f, 0f)).ToAngle(), -27f) && room.queries == 1,
                        "out-of-scope homing stopped using the native algorithm and room list");
                }
            });

            Check("native-target-filters-and-radius", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.IsClient = false;
                RoomHandler room = GameManager.Instance.Dungeon.data.first;
                room.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -1f), IsWorthShootingAt = false });
                room.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -2f), IsGone = true });
                AIActor chosen = new AIActor { CenterPosition = new Vector2(0f, 5f), IgnoreForRoomClear = true };
                room.enemies.Add(chosen);
                room.enemies.Add(new AIActor { CenterPosition = new Vector2(0f, -8f) });
                Projectile projectile = LocalProjectile(); Bind(projectile);
                Vector2 input = new Vector2(10f, 0f);
                Require(Near(projectile.ModifyVelocity(input).ToAngle(), 27f), "native target filters or nearest rule changed");
                room.enemies.Clear(); chosen.CenterPosition = new Vector2(0f, 10f); room.enemies.Add(chosen);
                Require(projectile.ModifyVelocity(input) == input, "native radius boundary changed");
            });

            Check("native-helix-motion-module", delegate {
                EtgMultiplayerPlugin plugin = Fresh(); plugin.AddTarget(0f, 5f);
                HelixProjectile helix = new HelixProjectile { Owner = GameManager.Instance.PrimaryPlayer,
                    OverrideMotionModule = new ProjectileMotionModule() };
                HomingModifier modifier = Bind(helix);
                Vector2 input = new Vector2(10f, 0f);
                Vector2 velocity = helix.ModifyVelocity(input);
                Require(helix.adjustments == 1 && Near(helix.adjusted, 27f)
                    && helix.OverrideMotionModule.adjustments == 1 && Near(helix.OverrideMotionModule.adjusted, 27f),
                    "native homing did not dispatch Helix and motion-module adjustments");
                Require(velocity == input && Near(modifier.transform.rotation.angle, 0f), "Helix native velocity branch changed");
                Projectile ordinary = LocalProjectile(); ordinary.shouldRotate = false;
                ordinary.OverrideMotionModule = new ProjectileMotionModule();
                HomingModifier ordinaryModifier = Bind(ordinary);
                Require(Near(ordinary.ModifyVelocity(input).ToAngle(), 27f)
                    && ordinary.OverrideMotionModule.adjustments == 1 && Near(ordinaryModifier.transform.rotation.angle, 0f),
                    "ordinary override or shouldRotate branch changed");
            });

            Check("empty-replica-list-preserves-input", delegate {
                Fresh();
                Projectile projectile = LocalProjectile(); Bind(projectile);
                Vector2 input = new Vector2(7f, -4f);
                Require(projectile.ModifyVelocity(input) == input, "empty room invented steering");
            });

            Console.WriteLine("PLAYER_PROJECTILE_TARGETS checks=" + checks + " failures=" + failures
                + " errors=" + errors + " nativeUnity=false");
            return errors != 0 ? 2 : failures != 0 ? 1 : 0;
        }
    }
}

public static class PlayerProjectileTargetsTests
{
    public static int Main(string[] args)
    { return EtgMultiplayer.EtgMultiplayerPlugin.Run(args.Length == 0 ? "candidate" : args[0]); }
}
