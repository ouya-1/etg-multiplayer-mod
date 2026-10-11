using System;
using System.IO;
using System.Reflection;
using Dungeonator;
using UnityEngine;

namespace HarmonyLib
{
    public sealed class HarmonyMethod { public HarmonyMethod(Type t, string name) { } }
    public sealed class Harmony { public void Patch(MethodInfo m, HarmonyMethod postfix = null, HarmonyMethod finalizer = null) { } }
    public static class AccessTools
    {
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name); }
    }
}
namespace UnityEngine
{
    public class Component { public string name; public virtual int GetInstanceID() { return 17; } }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public sealed class Transform { public string name = "registeredRoot"; public string position = "(4,5,0)"; public Transform root { get { return this; } } }
    public static class Time { public static int frameCount = 7; }
}
namespace Dungeonator
{
    public sealed class RoomArea { public string basePosition = "(0,0)"; }
    public sealed class RoomHandler { public RoomArea area = new RoomArea(); public string label = "nativeRoom"; public string GetRoomName() { return label; } }
    public sealed class DungeonData { public int Width = 80, Height = 60; }
    public sealed class Dungeon { public DungeonData data = new DungeonData(); }
}
namespace Pathfinding { public sealed class Pathfinder { public void RegisterObstacle() { } } }
public sealed class GameManager
{
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
}
public sealed class PixelCollider { public string UnitBottomLeft = "(4,5)", UnitTopRight = "(5,6)"; }
public sealed class SpeculativeRigidbody : Component
{
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public SpeculativeRigidbody() { name = "nativeObstacle"; }
    public T[] GetComponents<T>() where T : class { return new T[] { this as T }; }
}
public sealed class OccupiedCells
{
    public SpeculativeRigidbody m_specRigidbody = new SpeculativeRigidbody();
    public PixelCollider m_pixelCollider = new PixelCollider();
    public RoomHandler m_cachedRoom = new RoomHandler();
    public bool m_usesCustom;
    public string m_customBasePosition = "(1,2)", m_customDimensions = "(2,3)";
    public void FlagCells() { }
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
        p.InstallProbeObstacleTrace(new HarmonyLib.Harmony());
        string file = Path.Combine(p.output, "obstacle-failures.tsv");
        OccupiedCells cells = new OccupiedCells();
        ObserveProbeObstacleRegistration(cells, cells.m_cachedRoom);
        string original = p.obstacleOrigins[cells];
        cells.m_pixelCollider.UnitBottomLeft = "(-1000,0)";
        cells.m_cachedRoom = new RoomHandler { label = "laterFloor" };
        ObserveProbeObstacleRegistration(cells, cells.m_cachedRoom);
        Check(p.obstacleOrigins[cells] == original && original.Contains("nativeRoom"), "first registration retained across floors");
        Check(ObserveProbeObstacleFailure(cells, null) == null && File.ReadAllLines(file).Length == 1, "successful calls have no failure I/O");
        Exception failure = new IndexOutOfRangeException("original\tfailure\nwith newline");
        for (int i = 1; i <= 9; i++)
            Check(Object.ReferenceEquals(ObserveProbeObstacleFailure(cells, failure), failure), "original exception preserved");
        string[] lines = File.ReadAllLines(file);
        Check(lines.Length == 5 && lines[4].Split('\t')[3] == "8", "power-of-two rate limit");
        Check(lines[1].Split('\t').Length == 7 && lines[1].Contains("original failure with newline"), "TSV fields escaped");
        Check(lines[1].Contains("registeredRoot") && lines[1].Contains("SpeculativeRigidbody")
            && lines[1].Contains("laterFloor") && lines[1].Contains("(-1000,0)"), "current owner and bounds recorded");
        Check(cells.m_pixelCollider.UnitBottomLeft == "(-1000,0)" && cells.m_cachedRoom.label == "laterFloor"
            && cells.m_specRigidbody.gameObject.activeInHierarchy, "native geometry and activity untouched");
        for (int i = 0; i < 4200; i++) ObserveProbeObstacleRegistration(new OccupiedCells(), cells.m_cachedRoom);
        Check(p.obstacleOrigins.Count == 4096, "registration memory bounded");
        for (int i = 0; i < 70; i++) ObserveProbeObstacleFailure(new OccupiedCells(), failure);
        Check(p.obstacleFailures.Count == 64, "failure owner memory bounded");
        string prior = p.output;
        p.output = Path.Combine(prior, "missing-parent", "invalid-output");
        Check(Object.ReferenceEquals(ObserveProbeObstacleFailure(cells, failure), failure), "output failure preserves native exception");
        // Use a new count-1 owner after replacing the diagnostic fixture.
        instance = p = new RealPlayProbe { output = p.output };
        Check(Object.ReferenceEquals(ObserveProbeObstacleFailure(new OccupiedCells(), failure), failure)
            && p.obstacleTraceFailed, "diagnostic exception contained");
        instance = null;
        Check(Object.ReferenceEquals(ObserveProbeObstacleFailure(cells, failure), failure), "missing fixture preserves native exception");
        Console.WriteLine("OBSTACLE-TRACE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
