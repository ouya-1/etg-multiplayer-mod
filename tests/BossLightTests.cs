using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.Destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.Destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static readonly Vector3 zero = new Vector3();
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static bool operator ==(Vector3 left, Vector3 right)
        { return left.x == right.x && left.y == right.y && left.z == right.z; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode(); }
        public IntVector2 IntXY(VectorConversions convert = VectorConversions.Round)
        {
            return convert == VectorConversions.Floor
                ? new IntVector2 { x = (int)Math.Floor(x), y = (int)Math.Floor(y) }
                : new IntVector2 { x = (int)Math.Round(x), y = (int)Math.Round(y) };
        }
    }
    public class GameObject : Object { public bool activeInHierarchy = true; }
    public class Component : Object
    {
        public Transform transform;
        public GameObject gameObject;
        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in transform.Components) if (component is T) return (T)component;
            return null;
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position;
        public readonly List<Component> Components = new List<Component>();
        public Transform() { transform = this; }
        public void Add(Component component) { component.transform = this; Components.Add(component); }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour
    {
        private readonly List<IEnumerator> routines = new List<IEnumerator>();
        public int StartedCoroutines;
        public int PendingCoroutines { get { return routines.Count; } }
        public void StartCoroutine(IEnumerator routine)
        { StartedCoroutines++; if (routine.MoveNext()) routines.Add(routine); }
        public void StepCoroutines()
        {
            IEnumerator[] pending = routines.ToArray(); routines.Clear();
            foreach (IEnumerator routine in pending) if (routine.MoveNext()) routines.Add(routine);
        }
    }
    public class Light : Behaviour { public float intensity; }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class RequireComponent : Attribute { public RequireComponent(Type component) { } }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string text) { } }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float Lerp(float start, float end, float amount) { return start + (end - start) * Clamp01(amount); }
        public static float PingPong(float value, float length)
        { return length - Math.Abs(value % (2f * length) - length); }
    }
}
public enum VectorConversions { Round, Floor }
public struct IntVector2 { public int x, y; }
public class BraveBehaviour : MonoBehaviour { protected virtual void OnDestroy() { } }
public class TimeInvariantMonoBehaviour : BraveBehaviour { protected virtual void InvariantUpdate(float delta) { } }
public class SpotLightHelper : Behaviour { public float rotationSpeed; }
public static class BraveTime { public static float DeltaTime = 0.5f; public static float ScaledTimeSinceStartup; }
public class HealthHaver : Component
{
    public bool IsBoss = true;
    public float Current = 100f, Maximum = 100f, Armor;
    public Action HealthChanging;
    public bool IsDead { get { return GetCurrentHealth() <= 0f && Armor <= 0f; } }
    public float GetCurrentHealth() { return Current; }
    public float GetMaxHealth() { return Maximum; }
    public float GetCurrentHealthPercentage() { return Current / Maximum; }
    public void ForceSetCurrentHealth(float value)
    { if (HealthChanging != null) HealthChanging(); Current = Math.Min(value, Maximum); }
    public void SetHealthMaximum(float value) { Maximum = value; }
}
public class AIActor : Behaviour { public HealthHaver healthHaver = new HealthHaver(); public string EnemyGuid = "gull"; }
public class WallMimicController : Component { public void ConfigureOnPlacement(RoomHandler room) { } }
public class NativeEnemyQuarantine : Component { public Vector3 ExileOffset; }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public class Dungeon
{
    public readonly Dictionary<int, RoomHandler> Rooms = new Dictionary<int, RoomHandler>();
    public RoomHandler GetRoomFromPosition(IntVector2 cell)
    { RoomHandler room; Rooms.TryGetValue(cell.x / 100, out room); return room; }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public List<AIActor> activeEnemies;
        public bool EverHadEnemies;
        public int Registrations;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void RegisterEnemy(AIActor enemy)
        {
            Registrations++;
            EverHadEnemies = true;
            if (activeEnemies == null) activeEnemies = new List<AIActor>();
            activeEnemies.Add(enemy);
        }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType kind) { return activeEnemies; }
        public List<T> GetComponentsAbsoluteInRoom<T>() where T : Behaviour
        {
            throw new InvalidOperationException("Boss death must not scan the scene");
        }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient = true, hosting, sessionStarted;
        private int myFloor = 1, enemyHealthFailed;
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private void LogBoth(string message) { }
        private void OnEnemyEnabled(AIActor actor) { }
        private void InstallHelicopterSnowHooks(Harmony harmony) { }
        public void Install(Harmony harmony) { InstallNativeEnemyPlacementHooks(harmony); }
        public void AddBoss(int identity, AIActor actor, int floor)
        { enemyStates[identity] = new EnemyState { actor = actor, floor = floor }; }
        public void MirrorHealth(int identity, float current, float maximum)
        { WriteEnemyHealth(enemyStates[identity].actor.healthHaver, current, maximum, identity); }
        public void ReceiveDeath(int identity)
        { NoteEnemyVfxDying(identity, enemyStates[identity].actor); enemyStates.Remove(identity); }
        public void RegisterDying(int identity, AIActor actor) { NoteEnemyVfxDying(identity, actor); }
        public bool HasDyingRegistration(ushort identity, AIActor actor)
        {
            EnemyVfxDyingBody body;
            return enemyVfxDyingNoted > 0 && enemyVfxDying.TryGetValue(identity, out body)
                && ReferenceEquals(body.actor, actor);
        }
    }
}
public static class BossLightTests
{
    private static int checks, failures;
    private static void Check(bool result, string description)
    { checks++; if (!result) { failures++; Console.WriteLine("FAIL " + description); } }
    private static object Field(BossLightHelper helper, string name)
    { return AccessTools.Field(typeof(BossLightHelper), name).GetValue(helper); }
    private static void Update(BossLightHelper helper)
    { if (helper.enabled) AccessTools.Method(typeof(BossLightHelper), "InvariantUpdate").Invoke(helper, new object[] { 0.5f }); }
    private static EtgMultiplayerPlugin Fresh()
    {
        GameManager.Instance = new GameManager();
        GameManager.Instance.Dungeon.Rooms.Add(0, new RoomHandler());
        GameManager.Instance.Dungeon.Rooms.Add(1, new RoomHandler());
        EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
        return EtgMultiplayerPlugin.Instance;
    }
    private static AIActor Boss(float horizontal)
    {
        AIActor actor = new AIActor();
        Transform root = new Transform { position = new Vector3(horizontal, 0f, 0f) };
        root.Add(actor); root.Add(actor.healthHaver);
        return actor;
    }
    private static BossLightHelper Lamp(float horizontal)
    {
        BossLightHelper helper = new BossLightHelper { MaxRotation = 120f, PulseMaxIntensity = 8f };
        Transform root = new Transform { position = new Vector3(horizontal, 0f, 0f) };
        root.Add(helper); root.Add(new Light { intensity = 2f }); root.Add(new SpotLightHelper { rotationSpeed = 20f });
        return helper;
    }
    private static void Case(string name, Action body)
    {
        try { body(); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.GetBaseException().GetType().Name); }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run()
    {
        EtgMultiplayerPlugin plugin = Fresh();
        plugin.Install(new Harmony("etgm.boss-light.1382"));
        Patches start = Harmony.GetPatchInfo(AccessTools.Method(typeof(BossLightHelper), "Start"));
        Patches terminal = Harmony.GetPatchInfo(AccessTools.Method(typeof(EtgMultiplayerPlugin), "NoteEnemyVfxDying"));
        Check(start != null && start.Prefixes.Count == 1, "real Harmony binds native Start");
        Check(terminal == null || terminal.Prefixes.Count + terminal.Postfixes.Count + terminal.Transpilers.Count == 0,
            "plugin death registration uses an ordinary call without a self patch");
        Case("late-boss-binding", delegate {
            plugin = Fresh();
            BossLightHelper helper = Lamp(10f);
            helper.Start();
            Check(!helper.enabled && plugin.PendingCoroutines == 1, "empty native room waits without indexing its null roster");
            plugin.AddBoss(1, Boss(110f), 1);
            plugin.AddBoss(2, Boss(10f), 2);
            AIActor ordinary = Boss(10f); ordinary.healthHaver.IsBoss = false;
            plugin.AddBoss(3, ordinary, 1);
            plugin.StepCoroutines();
            Check(!helper.enabled && Field(helper, "m_bossHealth") == null, "other room, other floor and ordinary enemies do not bind");
            AIActor boss = Boss(10f); plugin.AddBoss(0, boss, 1);
            plugin.StepCoroutines();
            Check(helper.enabled && ReferenceEquals(Field(helper, "m_bossHealth"), boss.healthHaver), "late network boss including identity zero binds");
            Check((float)Field(helper, "m_startRotation") == 20f && (float)Field(helper, "m_startIntensity") == 2f,
                "native initial lighting parameters are retained");
            RoomHandler room = GameManager.Instance.Dungeon.Rooms[0];
            Check(room.activeEnemies == null && room.Registrations == 0, "binding does not register a gameplay enemy");
            plugin.MirrorHealth(0, 25f, 100f); Update(helper);
            Check(helper.GetComponent<SpotLightHelper>().rotationSpeed == 95f, "actual native update consumes mirrored health percentage");
            plugin.MirrorHealth(0, 10f, 100f); Update(helper);
            Check(helper.GetComponent<Light>().intensity > 2f, "actual native low-health pulse remains active");
            boss.healthHaver.Armor = 2f;
            bool registeredBeforeLighting = false;
            boss.healthHaver.HealthChanging = delegate { registeredBeforeLighting = plugin.HasDyingRegistration(0, boss); };
            plugin.ReceiveDeath(0);
            Check(registeredBeforeLighting, "lighting terminal runs after the actual body registration and counter update");
            Check(boss.healthHaver.IsDead, "accepted terminal supplies dead health and armor before a final health packet");
            Update(helper);
            Check((bool)Field(helper, "m_isDead") && helper.StartedCoroutines == 1, "native death coroutine begins exactly once");
            boss.Destroyed = true; boss.healthHaver.Destroyed = true;
            for (int frame = 0; frame < 24; frame++) { helper.StepCoroutines(); Update(helper); }
            Check(helper.StartedCoroutines == 1 && helper.PendingCoroutines == 0, "native death sequence finishes after replica destruction");
            Check(helper.GetComponent<SpotLightHelper>().rotationSpeed == 0f && helper.GetComponent<Light>().intensity == 2f,
                "native death returns rotation and pulse to their authored endpoints");
        });
        Case("terminal-before-binding-poll", delegate {
            plugin = Fresh(); BossLightHelper helper = Lamp(10f); helper.Start();
            AIActor boss = Boss(10f); plugin.AddBoss(4, boss, 1); plugin.ReceiveDeath(4);
            plugin.StepCoroutines(); Update(helper);
            Check(helper.enabled && ReferenceEquals(Field(helper, "m_bossHealth"), boss.healthHaver)
                && (bool)Field(helper, "m_isDead") && plugin.PendingCoroutines == 0,
                "spawn and terminal in one receive pump bind before the live state disappears");
        });
        Case("health-before-terminal", delegate {
            plugin = Fresh(); AIActor boss = Boss(10f); plugin.AddBoss(7, boss, 1);
            BossLightHelper helper = Lamp(10f); helper.Start();
            plugin.MirrorHealth(7, 0f, 100f); Update(helper);
            Check((bool)Field(helper, "m_isDead") && helper.StartedCoroutines == 1,
                "final synchronized health can start the native death sequence before removal");
            plugin.ReceiveDeath(7); Update(helper);
            Check(helper.StartedCoroutines == 1, "later terminal does not restart a running native death sequence");
        });
        Case("terminal-before-light-start", delegate {
            plugin = Fresh(); AIActor boss = Boss(10f); plugin.AddBoss(9, boss, 1);
            BossLightHelper helper = Lamp(10f);
            plugin.ReceiveDeath(9);
            Check(boss.healthHaver.Current == 100f, "terminal does not touch health before a light is registered");
            helper.Start(); Update(helper);
            Check(helper.enabled && helper.StartedCoroutines == 1 && plugin.PendingCoroutines == 0,
                "native Start binds a light to a same-room terminal already in the dying registry");
        });
        Case("terminal-before-first-light-update", delegate {
            plugin = Fresh(); AIActor boss = Boss(10f); plugin.AddBoss(8, boss, 1);
            BossLightHelper helper = Lamp(10f); helper.Start(); plugin.ReceiveDeath(8);
            boss.Destroyed = true; boss.healthHaver.Destroyed = true;
            Update(helper);
            Check(helper.StartedCoroutines == 1 && (bool)Field(helper, "m_isDead"),
                "native managed health getters preserve the terminal after replica destruction");
        });
        Case("scope-and-lifetime", delegate {
            plugin = Fresh(); BossLightHelper helper = Lamp(10f); helper.Start();
            AIActor other = Boss(110f); plugin.AddBoss(5, other, 1); plugin.ReceiveDeath(5);
            Check(other.healthHaver.Current == 100f && !helper.enabled, "unrelated room death does not alter health or bind the light");
            helper.Destroyed = true;
            AIActor boss = Boss(10f); plugin.AddBoss(6, boss, 1); plugin.ReceiveDeath(6);
            Check(boss.healthHaver.Current == 100f && Field(helper, "m_bossHealth") == null,
                "cached destroyed light is ignored during a same-room terminal");
            plugin.StepCoroutines();
            Check(plugin.PendingCoroutines == 0, "destroyed waiting room light releases its coroutine");
        });
        Case("dungeon-transition", delegate {
            plugin = Fresh(); BossLightHelper oldHelper = Lamp(10f); oldHelper.Start();
            RoomHandler room = GameManager.Instance.Dungeon.Rooms[0];
            GameManager.Instance.Dungeon = new Dungeon();
            GameManager.Instance.Dungeon.Rooms.Add(0, room);
            BossLightHelper helper = Lamp(10f); helper.Start();
            AIActor boss = Boss(10f); plugin.AddBoss(6, boss, 1); plugin.ReceiveDeath(6); plugin.StepCoroutines();
            Check(Field(oldHelper, "m_bossHealth") == null && plugin.PendingCoroutines == 0,
                "replacing Dungeon clears old registrations and stops their bind polling");
            Check(ReferenceEquals(Field(helper, "m_bossHealth"), boss.healthHaver) && boss.healthHaver.IsDead,
                "current dungeon registration receives terminal even at a reused room position");
        });
        Case("room-cell-boundary", delegate {
            plugin = Fresh();
            BossLightHelper left = Lamp(99.25f); left.Start();
            BossLightHelper right = Lamp(99.75f); right.Start();
            AIActor rightBoss = Boss(110f); plugin.AddBoss(6, rightBoss, 1); plugin.ReceiveDeath(6);
            Check(ReferenceEquals(Field(right, "m_bossHealth"), rightBoss.healthHaver) && rightBoss.healthHaver.IsDead
                && Field(left, "m_bossHealth") == null,
                "native rounding puts the light above the half-cell boundary in the next room only");
            AIActor leftBoss = Boss(10f); plugin.AddBoss(7, leftBoss, 1); plugin.ReceiveDeath(7);
            Check(ReferenceEquals(Field(left, "m_bossHealth"), leftBoss.healthHaver) && leftBoss.healthHaver.IsDead,
                "native rounding keeps the light below the half-cell boundary in the original room");
        });
        Case("world-reset", delegate {
            plugin = Fresh(); BossLightHelper helper = Lamp(10f); helper.Start();
            AccessTools.Method(typeof(EtgMultiplayerPlugin), "ClearBossLightHelpers").Invoke(plugin, null);
            AIActor boss = Boss(10f); plugin.AddBoss(6, boss, 1); plugin.ReceiveDeath(6); plugin.StepCoroutines();
            Check(boss.healthHaver.Current == 100f && Field(helper, "m_bossHealth") == null && plugin.PendingCoroutines == 0,
                "explicit world reset forgets cached lights in the same Dungeon");
        });
        Case("rejected-registration", delegate {
            plugin = Fresh(); BossLightHelper helper = Lamp(10f); helper.Start();
            AIActor boss = Boss(10f);
            plugin.RegisterDying(-1, boss); plugin.RegisterDying(65536, boss); plugin.RegisterDying(0, null);
            Check(boss.healthHaver.Current == 100f && !helper.enabled,
                "invalid death registrations cannot trigger lighting initialization or terminal health");
        });
        Case("host-native-path", delegate {
            plugin = Fresh(); plugin.IsClient = false; plugin.hosting = true;
            AIActor boss = Boss(10f); RoomHandler room = GameManager.Instance.Dungeon.Rooms[0]; room.RegisterEnemy(boss);
            BossLightHelper helper = Lamp(10f); helper.Start();
            Check(helper.enabled && ReferenceEquals(Field(helper, "m_bossHealth"), boss.healthHaver)
                && plugin.PendingCoroutines == 0, "host executes native Start normally");
            plugin.AddBoss(6, boss, 1); plugin.ReceiveDeath(6);
            Check(boss.healthHaver.Current == 100f, "host health is never changed by the client presentation hook");
        });
        Console.WriteLine("BOSS-LIGHT checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
    public static int Main(string[] arguments)
    {
        string core = arguments[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        return Run();
    }
}
