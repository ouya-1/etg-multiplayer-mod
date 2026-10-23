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
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            if (!includeInactive) throw new Exception("inactive quarantine children omitted");
            List<T> result = new List<T>(); transform.Collect(result); return result.ToArray();
        }
    }
    public class Renderer : MonoBehaviour { }
    public static class Time { public static float unscaledTime; }
}
namespace Dungeonator { public class RoomHandler { } }
namespace EtgMultiplayer
{
    // #310 offline stubs: shipping code provides these from EtgMultiplayerMod.cs / EtgMultiplayerPerfArms.cs.
    // The harness compiles only the obstacle and quarantine owners, so declare the referenced members here.
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public string quarantineStats;
        public void LogQuarantineStats(string stats) { quarantineStats = stats; }
    }
    // ETGM_PERF_ARMS unset means arm 0 baseline: Candidate is always false, so arm C never runs.
    public static class PerfArms { public static bool Candidate(string item) { return false; } }
}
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
    public static int Main()
    {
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
