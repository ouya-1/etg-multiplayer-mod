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
        public static implicit operator bool(Object value) { return value != null; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.Destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.Destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value)
        {
            value.Destroyed = true;
            GameObject root = value as GameObject;
            if (!ReferenceEquals(root, null))
                foreach (Component component in root.Components) component.Destroyed = true;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 operator +(Vector2 left, Vector2 right)
        { return new Vector2(left.x + right.x, left.y + right.y); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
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
        public static Vector3 operator *(Vector3 value, float scale)
        { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static bool operator ==(Vector3 left, Vector3 right)
        { return left.x == right.x && left.y == right.y && left.z == right.z; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
        public override bool Equals(object other) { return other is Vector3 && this == (Vector3)other; }
        public override int GetHashCode() { return x.GetHashCode(); }
    }
    public class GameObject : Object
    {
        public bool activeSelf = true;
        public readonly List<Component> Components = new List<Component>();
        public readonly Transform transform;
        public GameObject() { transform = new Transform(); Add(transform); }
        public T Add<T>(T component) where T : Component
        { component.gameObject = this; component.transform = transform; Components.Add(component); return component; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform;
        public T GetComponent<T>() where T : Component
        {
            foreach (Component component in gameObject.Components) if (component is T) return (T)component;
            return null;
        }
    }
    public class Transform : Component { public Transform parent; public Vector3 position; }
    public class Behaviour : Component
    {
        public bool enabled = true;
        public bool isActiveAndEnabled { get { return this != null && enabled && gameObject.activeSelf; } }
    }
    public class WaitForSecondsRealtime
    {
        public readonly float Deadline;
        public WaitForSecondsRealtime(float duration) { Deadline = Time.realtimeSinceStartup + duration; }
    }
    public class Coroutine { }
    public class MonoBehaviour : Behaviour
    {
        private sealed class Pending
        {
            public IEnumerator Routine;
            public float Due;
        }
        private readonly List<Pending> routines = new List<Pending>();
        public int Starts, Stops, Resumes;
        public int PendingCoroutines { get { return routines.Count; } }
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            Starts++;
            Pending pending = new Pending { Routine = routine };
            if (Resume(pending)) routines.Add(pending);
            return new Coroutine();
        }
        public void StopCoroutine(IEnumerator routine)
        { Stops++; routines.RemoveAll(pending => ReferenceEquals(pending.Routine, routine)); }
        private bool Resume(Pending pending)
        {
            Resumes++;
            if (!pending.Routine.MoveNext()) return false;
            WaitForSecondsRealtime delay = pending.Routine.Current as WaitForSecondsRealtime;
            pending.Due = delay == null ? Time.realtimeSinceStartup : delay.Deadline;
            return true;
        }
        public void Advance(float elapsed)
        {
            Time.realtimeSinceStartup += elapsed;
            foreach (Pending pending in routines.ToArray())
                if (pending.Due <= Time.realtimeSinceStartup && !Resume(pending)) routines.Remove(pending);
        }
    }
    public static class Time { public static float realtimeSinceStartup, timeScale = 1f; }
    public class ParticleSystem : Component
    {
        public struct Particle { public Vector3 position, velocity; }
        public struct MainModule { public int maxParticles; }
        public MainModule main = new MainModule { maxParticles = 16 };
        public Particle[] Particles = new Particle[0];
        public int Reads, Writes;
        public int GetParticles(Particle[] destination)
        { Reads++; Array.Copy(Particles, destination, Particles.Length); return Particles.Length; }
        public void SetParticles(Particle[] source, int count)
        { Writes++; Particles = new Particle[count]; Array.Copy(source, Particles, count); }
    }
    [AttributeUsage(AttributeTargets.Class)]
    public class ExecuteInEditMode : Attribute { }
}
public static class Vector3Extensions
{
    public static RoomHandler GetAbsoluteRoom(this Vector3 position)
    { return GameManager.Instance.Dungeon.GetRoom(position); }
}
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public class Dungeon
{
    public readonly RoomHandler First = new RoomHandler(), Second = new RoomHandler();
    public int Lookups;
    public RoomHandler GetRoom(Vector3 position) { Lookups++; return position.x < 100f ? First : Second; }
}
public class HealthHaver : Component
{
    public bool IsBoss = true;
    public float Health = 100f;
    public bool IsDead { get { return Health <= 0f; } }
}
public class SpeculativeRigidbody : Component
{
    public Vector2 Offset = new Vector2(2f, 3f);
    public Vector2 UnitCenter
    { get { return new Vector2(transform.position.x + Offset.x, transform.position.y + Offset.y); } }
}
public class AIActor : MonoBehaviour
{
    public HealthHaver healthHaver;
    public SpeculativeRigidbody specRigidbody;
}
public class NativeEnemyQuarantine : Component { public Vector3 ExileOffset; }
public class WallMimicController : Component { public void ConfigureOnPlacement(RoomHandler room) { } }
namespace Dungeonator
{
    public class RoomHandler
    {
        public enum ActiveEnemyType { All }
        public bool EverHadEnemies;
        public int Queries, Registrations;
        public List<AIActor> activeEnemies;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void RegisterEnemy(AIActor enemy)
        {
            Registrations++;
            EverHadEnemies = true;
            if (activeEnemies == null) activeEnemies = new List<AIActor>();
            activeEnemies.Add(enemy);
        }
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { Queries++; return activeEnemies; }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : MonoBehaviour
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient = true;
        private int myFloor = 1;
        private sealed class EnemyState { public AIActor actor; public int floor; public string guid; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private void InstallBossLightHooks(Harmony harmony) { }
        private void LogBoth(string message) { }
        public void Install(Harmony harmony) { InstallNativeEnemyPlacementHooks(harmony); }
        public void SetNetworkState(int identity, AIActor actor, int floor, string guid)
        { enemyStates[identity] = new EnemyState { actor = actor, floor = floor, guid = guid }; }
        public void RemoveNetworkState(int identity) { enemyStates.Remove(identity); }
        public void EnterFloor(int floor) { myFloor = floor; }
    }
}
public static class HelicopterSnowTests
{
    private const string HelicopterGuid = "41ee1c8538e8474a82a74c4aff99c712";
    private static int checks, failures;
    private static void Check(bool passed, string description)
    { checks++; if (!passed) { failures++; Console.WriteLine("FAIL " + description); } }
    private static void Near(float actual, float expected, string description)
    { Check(Math.Abs(actual - expected) < 0.00001f, description); }
    private static void Call(HelicopterSnowController helper, string method)
    { AccessTools.Method(typeof(HelicopterSnowController), method).Invoke(helper, null); }
    private static AIActor Bound(HelicopterSnowController helper)
    { return (AIActor)AccessTools.Field(typeof(HelicopterSnowController), "m_helicopter").GetValue(helper); }
    private static int Waiting(EtgMultiplayerPlugin plugin)
    { return ((IDictionary)AccessTools.Field(typeof(EtgMultiplayerPlugin), "helicopterSnowWaits").GetValue(plugin)).Count; }
    private static EtgMultiplayerPlugin Fresh()
    {
        GameManager.Instance = new GameManager();
        Time.realtimeSinceStartup = 0f; Time.timeScale = 1f;
        EtgMultiplayerPlugin.Instance = new GameObject().Add(new EtgMultiplayerPlugin());
        return EtgMultiplayerPlugin.Instance;
    }
    private static AIActor Boss(float horizontal)
    {
        GameObject root = new GameObject();
        root.transform.position = new Vector3(horizontal, 20f, 0f);
        AIActor actor = root.Add(new AIActor());
        actor.healthHaver = root.Add(new HealthHaver());
        actor.specRigidbody = root.Add(new SpeculativeRigidbody());
        return actor;
    }
    private static HelicopterSnowController Snow(float horizontal)
    {
        GameObject root = new GameObject();
        root.transform.position = new Vector3(horizontal, 40f, 15f);
        root.Add(new ParticleSystem());
        HelicopterSnowController helper = root.Add(new HelicopterSnowController { VortexRadius = 10f, VortexSpeed = 0.05f });
        Call(helper, "OnEnable");
        Call(helper, "Start");
        return helper;
    }
    private static void Restart(HelicopterSnowController helper)
    { helper.enabled = true; helper.gameObject.activeSelf = true; Call(helper, "OnEnable"); }
    private static void Particle(HelicopterSnowController helper, Vector3 position)
    { helper.GetComponent<ParticleSystem>().Particles = new[] { new ParticleSystem.Particle { position = position } }; }
    private static void Case(string description, Action body)
    {
        try { body(); }
        catch (Exception error) { failures++; Console.WriteLine("FAIL case " + description + ": " + error.GetBaseException()); }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run()
    {
        EtgMultiplayerPlugin plugin = Fresh();
        plugin.Install(new Harmony("etgm.helicopter-snow"));
        Patches enable = Harmony.GetPatchInfo(AccessTools.Method(typeof(HelicopterSnowController), "OnEnable"));
        Check(enable != null && enable.Prefixes.Count == 1, "native enable has the real installed Harmony prefix");
        foreach (string method in new[] { "Start", "Update", "ProcessParticles" })
        {
            Patches patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(HelicopterSnowController), method));
            Check(patches == null || patches.Owners.Count == 0, "native " + method + " remains unpatched");
        }
        Case("late binding and native particle behavior", delegate {
            plugin = Fresh();
            AIActor quarantined = Boss(10f);
            quarantined.gameObject.Add(new NativeEnemyQuarantine());
            RoomHandler room = GameManager.Instance.Dungeon.First;
            room.RegisterEnemy(quarantined);
            Check(room.EverHadEnemies && room.activeEnemies == null && room.Registrations == 0,
                "actual placement prefix keeps quarantined actor out of the native list");
            HelicopterSnowController helper = Snow(18f);
            Check(helper.enabled && Bound(helper) == null && Waiting(plugin) == 1 && plugin.PendingCoroutines == 1,
                "empty room waits while the native snow controller stays enabled");
            Check(room.Queries == 0, "client binding does not consult the native enemy list");
            Particle(helper, new Vector3(13f, 24.5f, 0f)); Call(helper, "Update");
            Check(helper.GetComponent<ParticleSystem>().Reads == 1 && helper.GetComponent<ParticleSystem>().Writes == 1,
                "complete native Start and particle update execute while waiting");
            Check(helper.GetComponent<ParticleSystem>().Particles[0].velocity == Vector3.zero,
                "unbound native snow has no vortex");
            int resumes = plugin.Resumes; plugin.Advance(0.05f);
            Check(plugin.Resumes == resumes, "binding retry is delayed instead of scanning every update");
            AIActor wrongFloor = Boss(10f); plugin.SetNetworkState(1, wrongFloor, 2, HelicopterGuid);
            plugin.Advance(0.06f); Check(Bound(helper) == null, "wrong floor cannot bind"); plugin.RemoveNetworkState(1);
            resumes = plugin.Resumes; plugin.Advance(0.05f);
            Check(plugin.Resumes == resumes, "second retry respects native absolute realtime deadline");
            AIActor wrongGuid = Boss(10f); plugin.SetNetworkState(2, wrongGuid, 1, "different-boss");
            plugin.Advance(0.11f); Check(Bound(helper) == null, "wrong GUID cannot bind"); plugin.RemoveNetworkState(2);
            AIActor wrongRoom = Boss(110f); plugin.SetNetworkState(3, wrongRoom, 1, HelicopterGuid);
            plugin.Advance(0.11f); Check(Bound(helper) == null, "other room cannot bind"); plugin.RemoveNetworkState(3);
            AIActor destroyed = Boss(10f); UnityEngine.Object.Destroy(destroyed.gameObject);
            plugin.SetNetworkState(4, destroyed, 1, HelicopterGuid);
            plugin.Advance(0.11f); Check(Bound(helper) == null, "destroyed network actor cannot bind"); plugin.RemoveNetworkState(4);
            AIActor boss = Boss(10f); plugin.SetNetworkState(0, boss, 1, HelicopterGuid);
            Time.timeScale = 0f; plugin.Advance(0.11f);
            Check(ReferenceEquals(Bound(helper), boss), "late network actor with identity zero binds during paused intro");
            Check(Waiting(plugin) == 0 && plugin.PendingCoroutines == 0, "successful binding releases registration and coroutine");
            Particle(helper, new Vector3(13f, 24.5f, 0f)); Call(helper, "Update");
            Check(helper.WorldSpaceVortexCenter == new Vector3(12f, 24.5f, 0f),
                "native center follows actual rigidbody center plus 1.5");
            Near(helper.GetComponent<ParticleSystem>().Particles[0].velocity.y, 0.05f / 1.01f,
                "native particle receives authored vortex acceleration");
            boss.transform.position = new Vector3(30f, 25f, 0f);
            Particle(helper, new Vector3(32f, 30.5f, 0f)); Call(helper, "Update");
            Check(helper.WorldSpaceVortexCenter == new Vector3(32f, 29.5f, 0f), "moving network boss moves native vortex center");
            Near(helper.GetComponent<ParticleSystem>().Particles[0].velocity.x, -0.05f / 1.01f,
                "native vortex direction moves with the boss");
            Particle(helper, new Vector3(42f, 29.5f, 0f)); Call(helper, "Update");
            Check(helper.GetComponent<ParticleSystem>().Particles[0].velocity == Vector3.zero, "native radius boundary remains excluded");
            boss.healthHaver.Health = 0f; plugin.RemoveNetworkState(0);
            Particle(helper, new Vector3(33f, 29.5f, 0f)); Call(helper, "Update");
            Near(helper.GetComponent<ParticleSystem>().Particles[0].velocity.y, 0.05f / 1.01f,
                "dying body retains native vortex until object destruction");
            UnityEngine.Object.Destroy(boss.gameObject);
            Particle(helper, new Vector3(33f, 29.5f, 0f)); Call(helper, "Update");
            Check(helper.GetComponent<ParticleSystem>().Particles[0].velocity == Vector3.zero,
                "Unity null after destruction stops native vortex");
            int lookups = GameManager.Instance.Dungeon.Lookups; resumes = plugin.Resumes;
            plugin.SetNetworkState(5, Boss(30f), 1, HelicopterGuid);
            for (int frame = 0; frame < 30; frame++) { Call(helper, "Update"); plugin.Advance(0.11f); }
            Check(plugin.Resumes == resumes && GameManager.Instance.Dungeon.Lookups == lookups && Waiting(plugin) == 0,
                "destroyed bound boss does not restart scanning or attach a replacement");
            Check(room.activeEnemies == null && room.Registrations == 0, "binding never registers a network actor as a native enemy");
        });
        Case("disable and immediate reenable", delegate {
            plugin = Fresh(); HelicopterSnowController helper = Snow(10f);
            helper.enabled = false; Restart(helper);
            Check(plugin.Stops == 1 && plugin.PendingCoroutines == 1 && Waiting(plugin) == 1,
                "reenable cancels old pending coroutine before its next poll");
            AIActor boss = Boss(10f); plugin.SetNetworkState(8, boss, 1, HelicopterGuid); plugin.Advance(0.11f);
            Check(ReferenceEquals(Bound(helper), boss) && Waiting(plugin) == 0 && plugin.PendingCoroutines == 0,
                "reenabled helper has one successful binding");
            helper.enabled = false; plugin.RemoveNetworkState(8); Restart(helper);
            Check(Bound(helper) == null && Waiting(plugin) == 1, "reenable clears previous live actor binding");
            AIActor next = Boss(10f); plugin.SetNetworkState(9, next, 1, HelicopterGuid); plugin.Advance(0.11f);
            Check(ReferenceEquals(Bound(helper), next), "new enable binds the current network actor");
        });
        Case("disabled waiting helper", delegate {
            plugin = Fresh(); HelicopterSnowController helper = Snow(10f); helper.enabled = false;
            plugin.SetNetworkState(1, Boss(10f), 1, HelicopterGuid); plugin.Advance(0.11f);
            Check(Waiting(plugin) == 0 && plugin.PendingCoroutines == 0 && Bound(helper) == null,
                "disabled controller terminates its pending registration");
            Restart(helper);
            Check(Bound(helper) != null && Waiting(plugin) == 0, "enable after completed cancellation can bind immediately");
        });
        Case("inactive and destroyed objects", delegate {
            plugin = Fresh(); HelicopterSnowController inactive = Snow(10f); inactive.gameObject.activeSelf = false;
            plugin.Advance(0.11f);
            Check(Waiting(plugin) == 0 && plugin.PendingCoroutines == 0, "inactive game object releases waiting coroutine");
            Restart(inactive); UnityEngine.Object.Destroy(inactive.gameObject); plugin.Advance(0.11f);
            Check(Waiting(plugin) == 0 && plugin.PendingCoroutines == 0, "destroyed game object releases waiting registration");
            HelicopterSnowController component = Snow(10f); UnityEngine.Object.Destroy(component); plugin.Advance(0.11f);
            Check(Waiting(plugin) == 0 && plugin.PendingCoroutines == 0, "destroyed component releases waiting registration");
        });
        Case("floor and role change", delegate {
            plugin = Fresh(); HelicopterSnowController helper = Snow(10f); plugin.EnterFloor(2);
            plugin.SetNetworkState(1, Boss(10f), 2, HelicopterGuid); plugin.Advance(0.11f);
            Check(Waiting(plugin) == 0 && Bound(helper) == null, "waiting old-floor helper cannot bind a new-floor actor");
            Restart(helper); Check(Bound(helper) != null, "new enable uses current floor");
            plugin = Fresh(); helper = Snow(10f); plugin.IsClient = false; plugin.Advance(0.11f);
            Check(Waiting(plugin) == 0 && plugin.PendingCoroutines == 0, "leaving client role ends pending wait");
        });
        Case("host native path", delegate {
            plugin = Fresh(); plugin.IsClient = false;
            AIActor native = Boss(10f); GameManager.Instance.Dungeon.First.RegisterEnemy(native);
            plugin.SetNetworkState(0, Boss(10f), 1, HelicopterGuid);
            HelicopterSnowController helper = Snow(10f);
            Check(ReferenceEquals(Bound(helper), native) && plugin.Starts == 0 && Waiting(plugin) == 0,
                "host uses native room boss and starts no binding coroutine");
            Check(GameManager.Instance.Dungeon.First.Queries == 1, "host executes original native OnEnable");
            Particle(helper, new Vector3(13f, 24.5f, 0f)); Call(helper, "Update");
            Near(helper.GetComponent<ParticleSystem>().Particles[0].velocity.y, 0.05f / 1.01f,
                "host native vortex remains unchanged");
            EtgMultiplayerPlugin.Instance = null;
            HelicopterSnowController offline = Snow(10f);
            Check(ReferenceEquals(Bound(offline), native), "missing plugin preserves offline original OnEnable");
        });
        Console.WriteLine("HELICOPTER-SNOW checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
    public static int Main(string[] arguments)
    {
        string core = arguments[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string dependency = Path.Combine(core, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        try { return Run(); }
        catch (Exception error)
        {
            while (error != null)
            {
                Console.WriteLine("FIXTURE-ERROR " + error.GetType().FullName + ": " + error.Message);
                error = error.InnerException;
            }
            return 2;
        }
    }
}
