using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public sealed class HarmonyMethod { public string Name; public HarmonyMethod(Type t, string name) { Name = name; } }
    public sealed class Harmony
    {
        public readonly List<string> Calls = new List<string>();
        public void Patch(MethodInfo m, HarmonyMethod prefix, HarmonyMethod finalizer)
        { Calls.Add(m.DeclaringType.Name + "." + m.Name + ":" + prefix.Name + ":" + finalizer.Name); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type t, string name)
        { return t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
    }
}
namespace UnityEngine
{
    public class Component
    {
        public string name = "native";
        public Transform transform = new Transform();
        public GameObject gameObject = new GameObject();
        public AIActor actor;
        public virtual int GetInstanceID() { return 42; }
        public T GetComponent<T>() where T : class { return (this as T) ?? (actor as T); }
        public T[] GetComponents<T>() where T : class { return new T[] { this as T, actor as T }; }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public sealed class Transform { public Transform parent; public string name = "parent", position = "(1,2,0)"; }
    public static class Time { public static int frameCount = 123; }
}
public sealed class RoomHandler { public string GetRoomName() { return "nativeRoom"; } }
public sealed class HealthHaver { public bool IsBoss = true; }
public sealed class AIActor : Behaviour
{
    public string EnemyGuid = "test-guid";
    public RoomHandler ParentRoom = new RoomHandler();
    public HealthHaver healthHaver = new HealthHaver();
    public object specRigidbody = new object();
    private void HandleLootPinata(int additionalMetas = 0) { }
}
public sealed class BossStatueDeathController : Behaviour { private void OnDestroy() { } }
public sealed class DraGunController : Behaviour { private void OnDestroy() { } }
public sealed class BrokenComponent : Component
{
    public override int GetInstanceID() { throw new InvalidOperationException("snapshot failed"); }
}
public sealed class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public bool IsLoadingLevel;
    public string CurrentLevelOverrideState = "NONE";
    public object Dungeon = new object(), RewardManager = new object(), BestActivePlayer = new object();
}
public sealed partial class RealPlayProbe
{
    private static RealPlayProbe instance;
    private string output;
    private static int checks, failures;
    private static void Check(bool condition, string text)
    { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + text); } }
    public static int Main(string[] args)
    {
        RealPlayProbe p = instance = new RealPlayProbe { output = args[0] };
        Directory.CreateDirectory(p.output);
        Harmony harmony = new Harmony();
        p.InstallProbeDeathTrace(harmony);
        Check(harmony.Calls.Count == 3 && harmony.Calls[0].StartsWith("AIActor.HandleLootPinata:")
            && harmony.Calls[1].StartsWith("BossStatueDeathController.OnDestroy:")
            && harmony.Calls[2].StartsWith("DraGunController.OnDestroy:"), "three native targets");
        Check(harmony.Calls.TrueForAll(x => x.EndsWith(":ObserveProbeDeathEntry:ObserveProbeDeathFailure")), "hook sides");
        string file = Path.Combine(p.output, "death-failures.tsv");
        string state;
        AIActor actor = new AIActor { name = "owner\tline\nname" };
        ObserveProbeDeathEntry(actor, out state);
        Check(state.Contains("guid=test-guid") && state.Contains("room=nativeRoom")
            && state.Contains("health=True body=True boss=True"), "actor context");
        Check(state.Contains("parent=null") && state.Contains("component=AIActor")
            && state.Contains("enabled=True") && state.Contains("bestPlayer=True"), "owner and game context");
        Check(!state.Contains(" caller="), "ordinary room does not collect caller stack");
        Check(ObserveProbeDeathFailure(ProbeDeathMethods()[0], state, null) == null
            && File.ReadAllLines(file).Length == 1 && p.deathTraceFailures == 0, "success no failure I/O");
        actor.ParentRoom = null;
        actor.transform.parent = new Transform();
        string later;
        ObserveProbeDeathEntry(actor, out later);
        Check(later.Contains("room=null") && later.Contains("parent=parent"), "missing room and live parent");
        Check(later.Contains(" caller=") && later.Contains("ObserveProbeDeathEntry"),
            "roomless actor retains pre-call stack");
        Exception original = new NullReferenceException("native\tfailure\nline");
        Check(Object.ReferenceEquals(ObserveProbeDeathFailure(ProbeDeathMethods()[0], state, original), original),
            "original exception preserved");
        string row = File.ReadAllLines(file)[1];
        Check(row.Contains("room=nativeRoom") && !row.Contains("room=null"), "pre-call snapshot retained");
        Check(row.Split('\t').Length == 5 && row.Contains("AIActor.HandleLootPinata"), "escaped TSV and method");
        Check(row.Split('\t')[1] == "123" && row.Contains("NullReferenceException"), "frame and exception retained");
        ObserveProbeDeathEntry(new BossStatueDeathController(), out state);
        Check(state.Contains("actor=null") && state.Contains("parent=null"), "uninitialized destruction context");
        Check(!state.Contains(" caller="), "destruction-only callback does not collect caller stack");
        ObserveProbeDeathEntry(null, out state);
        Check(state == "component=null-or-destroyed", "missing component explicit");
        GameManager.HasInstance = false;
        ObserveProbeDeathEntry(actor, out state);
        Check(state.Contains("game=null"), "missing singleton safe");
        GameManager.HasInstance = true;
        ObserveProbeDeathEntry(new BrokenComponent(), out state);
        Check(state == "snapshot-error:System.InvalidOperationException"
            && File.Exists(Path.Combine(p.output, "death-trace-error.txt")), "snapshot failure separate evidence");
        for (int i = 0; i < 80; i++)
            if (!Object.ReferenceEquals(ObserveProbeDeathFailure(ProbeDeathMethods()[2], state, original), original))
                failures++;
        Check(File.ReadAllLines(file).Length == 65 && p.deathTraceFailures == 64, "failure output bounded");
        instance = new RealPlayProbe { output = Path.Combine(p.output, "missing", "directory") };
        Check(Object.ReferenceEquals(ObserveProbeDeathFailure(null, state, original), original)
            && instance.deathTraceError, "I/O failure preserves native exception");
        instance = null;
        ObserveProbeDeathEntry(actor, out state);
        Check(state == "unobserved" && Object.ReferenceEquals(ObserveProbeDeathFailure(null, state, original), original),
            "absent fixture preserves exception");
        Console.WriteLine("DEATH-TRACE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
