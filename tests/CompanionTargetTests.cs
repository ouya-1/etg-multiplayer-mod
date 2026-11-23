using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

namespace FullInspector { public class InspectorShowIfAttribute : Attribute { public InspectorShowIfAttribute(string name) { } } }
namespace UnityEngine
{
    public partial class Component
    {
        public GameObject gameObject;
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
    public static partial class Mathf { public static float Max(float left, float right) { return Math.Max(left, right); } }
}
public enum VectorConversions { Floor }
public static class CompanionFixtureVectors
{
    public static IntVector2 IntXY(this Vector3 value) { return new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y)); }
    public static RoomHandler GetAbsoluteRoom(this Vector2 value) { return GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(new IntVector2(Mathf.FloorToInt(value.x), Mathf.FloorToInt(value.y))); }
}
public static class BraveTime { public static float DeltaTime = 0.1f; }
public class AIAnimator : Component { }
public class AIShooter : Component { public readonly List<Vector2> aims = new List<Vector2>(); public void AimAtPoint(Vector2 position) { aims.Add(position); } }
public class HealthHaver : Component { public bool IsDead, PreventAllDamage; }
public partial class GameActor : Component
{
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver;
    public Vector2 CenterPosition { get { return transform.position.XY(); } }
    public bool IsFalling, IsStealthed;
}
public class PlayerController : GameActor { public RoomHandler CurrentRoom; }
public partial class AIActor : GameActor
{
    public bool IsNormalEnemy = true, IsGone, IsHarmlessEnemy, IgnoreForRoomClear, SuppressTargetSwitch, HasBeenEngaged = true;
    public bool CanTargetEnemies = true, CanTargetPlayers;
    public PlayerController CompanionOwner;
    public BehaviorSpeculator behaviorSpeculator;
    public GameActor PlayerTarget { get; set; }
    public RoomHandler ParentRoom;
    public SpeculativeRigidbody OverrideTarget;
    public IntVector2 GridPosition { get { return transform.position.IntXY(); } }
    public int pathClears;
    public void ClearPath() { pathClears++; }
}
public class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter;
    public AIActor aiActor;
}
public partial class BehaviorSpeculator : Component
{
    private AIActor m_aiActor;
    private GameActor m_playerTarget;
    public float AttackCooldown, CooldownScale = 1;
    public void Bind(AIActor actor) { m_aiActor = actor; actor.behaviorSpeculator = this; }
}
public class Projectile : Component { public GameActor Owner; }
public class Gun { public GameActor CurrentOwner; private void DealDamageToEnemiesInArc() { } }
public class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
    public PlayerController[] AllPlayers;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController GetActivePlayerClosestToPoint(Vector2 position)
    {
        PlayerController selected = null; float distance = float.PositiveInfinity;
        foreach (PlayerController player in AllPlayers) { float current = Vector2.Distance(position, player.CenterPosition); if (current < distance) { selected = player; distance = current; } }
        return selected;
    }
}
namespace Dungeonator
{
    public class CellArea { public IntVector2 basePosition; }
    public partial class RoomHandler
    {
        public CellArea area = new CellArea();
        public List<AIActor> NativeEnemies { get { return activeEnemies; } set { activeEnemies = value; } }
        public AIActor GetRandomActiveEnemy(bool allowHarmless) { throw new NotSupportedException(); }
    }
    public class Dungeon { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly RoomHandler first = new RoomHandler { NativeEnemies = new List<AIActor>() };
        public readonly RoomHandler second = new RoomHandler { NativeEnemies = new List<AIActor>(), area = new CellArea { basePosition = new IntVector2(100, 0) } };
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
        public static int Run()
        {
            Harmony harmony = new Harmony("etgm.companion.targets.native");
            new EtgMultiplayerPlugin().InstallPlayerProjectileTargetHooks(harmony);
            InstallFixtureRoomHook(harmony);
            Check(Harmony.GetPatchInfo(AccessTools.Method(typeof(TargetPlayerBehavior), "Update")).Transpilers.Count == 1, "real product installer patches native Target Update");
            Minimum();
            Console.WriteLine("COMPANION checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1;
        }
    }
}
public static class CompanionEntry
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) { string path = Path.Combine(args[0], new AssemblyName(request.Name).Name + ".dll"); return File.Exists(path) ? Assembly.LoadFrom(path) : null; };
        try { return EtgMultiplayer.EtgMultiplayerPlugin.Run(); } catch (Exception error) { Console.WriteLine("FIXTURE-ERROR " + error); return 2; }
    }
}
