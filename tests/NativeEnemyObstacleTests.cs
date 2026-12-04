using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using Pathfinding;
using UnityEngine;

namespace UnityEngine
{
    public class Transform
    {
        public Transform parent;
        public List<MonoBehaviour> components = new List<MonoBehaviour>();
        public List<Transform> children = new List<Transform>();
        public T GetComponent<T>() where T : class
        { foreach (MonoBehaviour component in components) if (component is T) return component as T; return null; }
        public void Collect<T>(List<T> result) where T : class
        {
            foreach (MonoBehaviour component in components) if (component is T) result.Add(component as T);
            foreach (Transform child in children) child.Collect(result);
        }
        public void Add(MonoBehaviour component) { component.transform = this; components.Add(component); }
        public Transform Child()
        { Transform child = new Transform { parent = this }; children.Add(child); return child; }
    }
    public class MonoBehaviour
    {
        public Transform transform;
        public bool enabled = true;
        private static int nextId;
        private readonly int instanceId = ++nextId;
        public int rendererScans, blockerScans, arrayScans;
        public int GetInstanceID() { return instanceId; }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> result) where T : class
        {
            if (!includeInactive) throw new Exception("inactive quarantine children omitted");
            if (typeof(T) == typeof(Renderer)) rendererScans++;
            if (typeof(T) == typeof(PlacedBlockerConfigurable)) blockerScans++;
            result.Clear(); transform.Collect(result);
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            arrayScans++;
            if (!includeInactive) throw new Exception("inactive quarantine children omitted");
            List<T> result = new List<T>(); transform.Collect(result); return result.ToArray();
        }
    }
    public class Renderer : MonoBehaviour { }
    public struct Vector3 { public float x, y, z; }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator { public class RoomHandler { } }
namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        { return type.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance); }
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony { public void Patch(MethodInfo method, HarmonyMethod prefix) { } }
}
namespace Pathfinding
{
    public class Pathfinder
    {
        public static Pathfinder Instance = new Pathfinder();
        public static bool HasInstance { get { return Instance != null; } }
        public Dictionary<RoomHandler, List<OccupiedCells>> registered = new Dictionary<RoomHandler, List<OccupiedCells>>();
        public HashSet<RoomHandler> dirty = new HashSet<RoomHandler>();
        public int removals;
        public void RegisterObstacle(OccupiedCells cells, RoomHandler room)
        {
            if (!registered.ContainsKey(room)) registered.Add(room, new List<OccupiedCells>());
            registered[room].Add(cells); dirty.Add(room);
        }
        public void DeregisterObstacle(OccupiedCells cells, RoomHandler room)
        { removals++; if (registered.ContainsKey(room)) registered[room].Remove(cells); dirty.Add(room); }
        public int Count(RoomHandler room) { return registered.ContainsKey(room) ? registered[room].Count : 0; }
    }
}
public class OccupiedCells
{
    private RoomHandler m_cachedRoom;
    public RoomHandler currentRoom;
    public bool outside;
    public OccupiedCells(RoomHandler room)
    { m_cachedRoom = currentRoom = room; Pathfinder.Instance.RegisterObstacle(this, room); }
    public void Clear() { m_cachedRoom = currentRoom; Pathfinder.Instance.DeregisterObstacle(this, m_cachedRoom); }
    public void FlagCells() { if (outside) throw new IndexOutOfRangeException(); }
}
public class PlacedBlockerConfigurable : MonoBehaviour
{
    private List<OccupiedCells> m_allOccupiedCells;
    public List<OccupiedCells> Cells { get { return m_allOccupiedCells; } set { m_allOccupiedCells = value; } }
    public int placements;
    public void ConfigureOnPlacement(RoomHandler room)
    { placements++; m_allOccupiedCells = new List<OccupiedCells> { new OccupiedCells(room) }; }
    public void Destroy()
    { if (m_allOccupiedCells != null) foreach (OccupiedCells cell in m_allOccupiedCells) if (cell != null) cell.Clear(); }
}
public static class NativeEnemyObstacleTests
{
    private static int checks, failures;
    private static void Check(bool ok, string name)
    { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }
    private static void Place(PlacedBlockerConfigurable blocker, RoomHandler room)
    { if (EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(blocker)) blocker.ConfigureOnPlacement(room); }
    private static PlacedBlockerConfigurable Blocker(Transform root)
    { PlacedBlockerConfigurable blocker = new PlacedBlockerConfigurable(); root.Add(blocker); return blocker; }
    private static void Tick(NativeEnemyQuarantine quarantine)
    { typeof(NativeEnemyQuarantine).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(quarantine, null); }
    private static void ScanSchedule()
    {
        Time.unscaledTime = 20f;
        Transform root = new Transform();
        NativeEnemyQuarantine first = new NativeEnemyQuarantine(); root.Add(first);
        Renderer renderer = new Renderer(); root.Add(renderer);
        first.Suppress();
        Check(!renderer.enabled && first.rendererScans == 1 && first.blockerScans == 1, "first suppression scans immediately");
        for (int frame = 0; frame < 4; frame++) { renderer.enabled = true; Tick(first); }
        Check(!renderer.enabled && first.rendererScans == 1 && first.blockerScans == 1, "warmup hides without repeated subtree scans");
        NativeEnemyQuarantine second = new NativeEnemyQuarantine(); new Transform().Add(second); second.Suppress();
        float firstAt = (float)typeof(NativeEnemyQuarantine).GetField("refreshAt", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(first);
        float secondAt = (float)typeof(NativeEnemyQuarantine).GetField("refreshAt", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(second);
        Check(firstAt != secondAt && firstAt >= 20.5f && secondAt < 21f, "recurring scans stagger by instance identity");
        Time.unscaledTime = Math.Min(firstAt, secondAt); Tick(first); Tick(second);
        Check(first.rendererScans + second.rendererScans == 3, "only one phase scans on first recurring deadline");
        Time.unscaledTime = 22f; Tick(first); Tick(second);
        Check(first.blockerScans == 1 && second.blockerScans == 1, "recurring renderer refresh never rescans obstacles");
        firstAt = (float)typeof(NativeEnemyQuarantine).GetField("refreshAt", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(first);
        secondAt = (float)typeof(NativeEnemyQuarantine).GetField("refreshAt", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(second);
        Check(firstAt != secondAt, "stalled frames preserve recurring scan phases");
        Renderer added = new Renderer(); root.Child().Add(added);
        PlacedBlockerConfigurable blocker = Blocker(root.Child());
        RoomHandler room = new RoomHandler(); blocker.Cells = new List<OccupiedCells> { new OccupiedCells(room) };
        typeof(NativeEnemyQuarantine).GetMethod("OnTransformChildrenChanged", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(first, null);
        Tick(first);
        Check(!added.enabled && blocker.Cells == null && first.blockerScans == 2, "hierarchy change immediately suppresses new renderers and obstacles");
        Check(first.arrayScans == 0 && second.arrayScans == 0, "quarantine scans use reusable buffers");
        Action lateUpdate = (Action)Delegate.CreateDelegate(typeof(Action), first,
            typeof(NativeEnemyQuarantine).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic));
        Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
            typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
        for (int iteration = 0; iteration < 64; iteration++) { Time.unscaledTime += 1f; lateUpdate(); }
        long before = allocated();
        for (int iteration = 0; iteration < 4096; iteration++) { Time.unscaledTime += 1f; lateUpdate(); }
        long bytes = allocated() - before;
        Check(bytes == 0, "recurring quarantine scan allocates zero bytes");
        Console.WriteLine("ALLOC quarantine iterations=4096 bytes=" + bytes);
    }
    public static int Main()
    {
        ScanSchedule();
        RoomHandler original = new RoomHandler(), moved = new RoomHandler();
        Transform root = new Transform();
        NativeEnemyQuarantine quarantine = new NativeEnemyQuarantine();
        root.Add(quarantine);
        PlacedBlockerConfigurable local = Blocker(root);
        Place(local, original);
        Check(local.placements == 0 && Pathfinder.Instance.Count(original) == 0, "late quarantined placement never registers");
        quarantine.enabled = false;
        Check(!EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(local), "disabled marker retains ownership");
        PlacedBlockerConfigurable child = Blocker(root.Child().Child());
        Check(!EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(child), "nested owned blocker suppressed");
        PlacedBlockerConfigurable ordinary = Blocker(new Transform());
        Place(ordinary, original);
        Check(ordinary.placements == 1 && Pathfinder.Instance.Count(original) == 1, "unmarked native placement preserved");
        bool propagated = false;
        if (ordinary.Cells != null)
        {
            ordinary.Cells[0].outside = true;
            try { ordinary.Cells[0].FlagCells(); } catch (IndexOutOfRangeException) { propagated = true; }
        }
        Check(propagated, "unowned out of bounds remains an error");
        Check(EtgMultiplayerPlugin.NativeQuarantineBlockerPrefix(null), "null original unchanged");
        Renderer hidden = new Renderer(); root.Child().Add(hidden);
        OccupiedCells first = new OccupiedCells(original) { currentRoom = moved, outside = true };
        OccupiedCells second = new OccupiedCells(original) { currentRoom = moved, outside = true };
        local.Cells = new List<OccupiedCells> { first, null, second };
        OccupiedCells nested = new OccupiedCells(moved) { currentRoom = original, outside = true };
        child.Cells = new List<OccupiedCells> { nested };
        Pathfinder.Instance.dirty.Clear();
        quarantine.Suppress();
        Check(Pathfinder.Instance.Count(original) == 1 && Pathfinder.Instance.Count(moved) == 0,
            "preexisting entries removed from original registered rooms");
        Check(Pathfinder.Instance.dirty.Contains(original) && Pathfinder.Instance.dirty.Contains(moved),
            "native deregistration dirties affected rooms");
        Check(local.Cells == null && child.Cells == null, "native destroy bookkeeping detached");
        Check(!hidden.enabled, "renderer suppression preserved");
        int removed = Pathfinder.Instance.removals;
        quarantine.Suppress(); local.Destroy(); child.Destroy();
        Check(Pathfinder.Instance.removals == removed, "repeated suppression and destroy idempotent");
        Check(Pathfinder.Instance.Count(original) == 1 && ordinary.Cells != null && ordinary.Cells.Count == 1,
            "other owner registration retained");
        EtgMultiplayerPlugin.ReleaseNativeQuarantineObstacles(null);
        Check(Pathfinder.Instance.removals == removed, "missing quarantine does not deregister");
        child.Cells = new List<OccupiedCells> { new OccupiedCells(original) };
        Pathfinder.Instance = null;
        quarantine.Suppress();
        Check(child.Cells == null, "teardown without pathfinder releases local references");
        Pathfinder.Instance = new Pathfinder();
        Place(local, moved);
        Check(Pathfinder.Instance.Count(moved) == 0, "quarantine remains suppressed across pathfinder replacement");
        Console.WriteLine("NATIVE-OBSTACLE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
