using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static readonly Vector3 zero = new Vector3(0f, 0f, 0f);
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector3 && (Vector3)o == this; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public class Transform
    {
        public Transform parent;
        public Vector3 position;
        public List<Component> components = new List<Component>();
        public T GetComponent<T>() where T : class
        { foreach (Component component in components) if (component is T) return component as T; return null; }
        public void Add(Component component) { component.transform = this; components.Add(component); }
    }
    public class Component
    {
        public GameObject gameObject = new GameObject();
        public Transform transform;
        public T GetComponent<T>() where T : class
        { return transform == null ? null : transform.GetComponent<T>(); }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public int GetInstanceID() { return 1; }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : class { result.Clear(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class { return new T[0]; }
    }
    public class Renderer : MonoBehaviour { }
    public class GameObject { public bool activeInHierarchy = true; }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator
{
    public class RoomHandler
    {
        public bool EverHadEnemies;
        public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public readonly List<AIActor> autoAimTargets = new List<AIActor>();
        public readonly List<AIActor> registeredEvents = new List<AIActor>();
        public void RegisterEnemy(AIActor enemy)
        {
            EverHadEnemies = true;
            activeEnemies.Add(enemy);
            autoAimTargets.Add(enemy);
            registeredEvents.Add(enemy);
        }
    }
}
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
    public class HarmonyMethod
    {
        public string name;
        public HarmonyMethod(Type type, string name) { this.name = name; }
    }
    public class Harmony
    {
        public List<string> patches = new List<string>();
        public void Patch(MethodInfo original, HarmonyMethod prefix = null, HarmonyMethod finalizer = null)
        {
            patches.Add((original == null ? "<missing>" : original.DeclaringType.Name + "." + original.Name) + " prefix=" + (prefix == null ? "-" : prefix.name)
                + " finalizer=" + (finalizer == null ? "-" : finalizer.name));
        }
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public bool sessionStarted;
        public void OnEnemyEnabled(AIActor actor) { }
        private void InstallBossLightHooks(HarmonyLib.Harmony harmony) { }
        private void InstallHelicopterSnowHooks(HarmonyLib.Harmony harmony) { }
        internal static void ReleaseNativeQuarantineObstacles(NativeEnemyQuarantine quarantine) { }
        public static EtgMultiplayerPlugin Instance;
        public readonly List<string> logs = new List<string>();
        private void LogBoth(string msg) { logs.Add(msg); }
        public static List<string> Install()
        {
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            new EtgMultiplayerPlugin().InstallNativeEnemyPlacementHooks(harmony);
            return harmony.patches;
        }
    }
}
// Native shape (decompiled/WallMimicController.cs:262-299): the hideout cell comes from
// transform.position, the facing probe reads Dungeon.data and the indexer has no bounds check.
public class AIActor : MonoBehaviour { }
public class NetworkEnemyReplica : MonoBehaviour { }
public class WallMimicController : MonoBehaviour
{
    public const int Width = 64, Height = 64;
    public int configuredX = -1, configuredY = -1;
    public bool throwAfterRead;
    public void ConfigureOnPlacement(Dungeonator.RoomHandler room)
    {
        int x = (int)Math.Floor(transform.position.x), y = (int)Math.Floor(transform.position.y);
        bool[][] cells = new bool[Width][];
        for (int i = 0; i < Width; i++) cells[i] = new bool[Height];
        cells[x][y] = true;
        transform.position = transform.position + new Vector3(0.25f, 0f, 0f);
        configuredX = x; configuredY = y;
        if (throwAfterRead) throw new InvalidOperationException("native placement failure");
    }
}
public static class NativeEnemyPlacementTests
{
    private static int checks, failures;
    private static readonly Vector3 Exile = new Vector3(500f, 500f, 0f);
    private static readonly Vector3 Snap = new Vector3(0.25f, 0f, 0f);
    private static void Check(bool ok, string name)
    { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }

    // Harmony call shape: prefix, original, then finalizer with the original exception.
    private static Exception Place(WallMimicController mimic)
    {
        NativeEnemyQuarantine state = null;
        EtgMultiplayerPlugin.QuarantinedPlacementPrefix(mimic, ref state);
        Exception thrown = null;
        try { if (mimic != null) mimic.ConfigureOnPlacement(new Dungeonator.RoomHandler()); }
        catch (Exception error) { thrown = error; }
        return EtgMultiplayerPlugin.QuarantinedPlacementFinalizer(thrown, state);
    }

    private static void Register(Dungeonator.RoomHandler room, AIActor enemy)
    {
        if (EtgMultiplayerPlugin.QuarantinedEnemyRegisterPrefix(room, enemy)) room.RegisterEnemy(enemy);
    }

    // exiles < 0: no quarantine at all (host/native actor).
    private static WallMimicController Spawn(Vector3 real, int exiles, out NativeEnemyQuarantine quarantine)
    {
        Transform root = new Transform { position = real };
        WallMimicController mimic = new WallMimicController();
        root.Add(mimic);
        quarantine = null;
        if (exiles < 0) return mimic;
        quarantine = new NativeEnemyQuarantine();
        root.Add(quarantine);
        // OnEnemyEnabled runs inside Object.Instantiate, before native placement configuration.
        for (int i = 0; i < exiles; i++) { root.position = root.position + Exile; quarantine.ExileOffset += Exile; }
        return mimic;
    }

    public static int Main()
    {
        Vector3 real = new Vector3(20f, 30f, 7f);
        NativeEnemyQuarantine quarantine;
        WallMimicController mimic = Spawn(real, 1, out quarantine);
        bool controlCrash = false;
        try { mimic.ConfigureOnPlacement(new Dungeonator.RoomHandler()); }
        catch (IndexOutOfRangeException) { controlCrash = true; }
        Check(controlCrash, "control: exiled native placement indexes outside the grid");

        mimic = Spawn(real, 1, out quarantine);
        Exception error = Place(mimic);
        Check(error == null, "exiled wall mimic placement completes");
        Check(mimic.configuredX == 20 && mimic.configuredY == 30, "exiled wall mimic configures its pre-exile cell");
        Check(mimic.transform.position == real + Exile + Snap, "exiled actor returns to exile with the native snap kept");
        Check(quarantine.ExileOffset == Exile, "exile bookkeeping unchanged by placement");

        mimic = Spawn(real, 2, out quarantine);
        Check(Place(mimic) == null && mimic.configuredX == 20 && mimic.configuredY == 30
            && mimic.transform.position == real + Exile + Exile + Snap, "repeated exile undone in full");

        mimic = Spawn(real, -1, out quarantine);
        Check(Place(mimic) == null && mimic.configuredX == 20 && mimic.transform.position == real + Snap,
            "unquarantined native placement untouched");

        mimic = Spawn(real, 0, out quarantine);
        Check(Place(mimic) == null && mimic.configuredX == 20 && mimic.transform.position == real + Snap,
            "quarantine without exile untouched");

        mimic = Spawn(real, 1, out quarantine);
        mimic.throwAfterRead = true;
        error = Place(mimic);
        Check(error != null && error.Message == "native placement failure", "native placement error still propagates");
        Check(mimic.transform.position == real + Exile + Snap, "exile restored after native error");

        Check(Place(null) == null, "null original unchanged");

        Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
        Transform exiledRoot = new Transform();
        AIActor exiledEnemy = new AIActor();
        exiledRoot.Add(exiledEnemy);
        exiledRoot.Add(new NativeEnemyQuarantine());
        Register(room, exiledEnemy);
        Check(room.EverHadEnemies, "quarantined spawn retains the room history bit");
        Check(room.activeEnemies.Count == 0, "quarantined local actor is not an active room enemy");
        Check(room.autoAimTargets.Count == 0, "quarantined local actor is not an auto-aim target");
        Check(room.registeredEvents.Count == 0, "quarantined local actor emits no room registration event");

        Transform replicaRoot = new Transform();
        AIActor replica = new AIActor();
        replicaRoot.Add(replica);
        replicaRoot.Add(new NetworkEnemyReplica());
        Register(room, replica);
        Check(room.activeEnemies.Count == 1 && room.activeEnemies[0] == replica,
            "network replica without native quarantine retains room registration");
        Check(room.autoAimTargets.Count == 1 && room.registeredEvents.Count == 1,
            "ordinary room registration side effects remain");

        EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
        mimic = Spawn(real, 1, out quarantine);
        Place(mimic);
        mimic = Spawn(real, -1, out quarantine);
        Place(mimic);
        List<string> logs = EtgMultiplayerPlugin.Instance.logs;
        Check(logs.Count == 1 && logs[0].StartsWith("QUARANTINE-PLACEMENT WallMimicController count=") && logs[0].EndsWith(" ok"),
            "each quarantined placement leaves one native evidence line");

        List<string> patches = EtgMultiplayerPlugin.Install();
        Check(patches.Count == 2 && patches[0] == "WallMimicController.ConfigureOnPlacement"
            + " prefix=QuarantinedPlacementPrefix finalizer=QuarantinedPlacementFinalizer",
            "hook installed on native wall mimic placement with prefix and finalizer");
        Check(patches.Count > 1 && patches[1] == "RoomHandler.RegisterEnemy prefix=QuarantinedEnemyRegisterPrefix finalizer=-",
            "quarantine registration hook installed at the native room boundary");

        Console.WriteLine("NATIVE-PLACEMENT checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
