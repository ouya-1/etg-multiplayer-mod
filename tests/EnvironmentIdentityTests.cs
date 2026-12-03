using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3
    {
        public float x, y;
        public Vector3(float x, float y) { this.x = x; this.y = y; }
        public static explicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public static class Mathf
    {
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Sqrt(float value) { return (float)Math.Sqrt(value); }
    }
    public static class Time { public static float unscaledTime; }
    public class Transform { public Vector3 position; }
    public class Component
    {
        private static int nextId;
        public int instanceId = ++nextId, kickableId, tableId;
        public Transform transform = new Transform();
        public int GetInstanceID() { return instanceId; }
    }
}
public struct IntVector2
{
    public int x, y;
    public static IntVector2 Zero { get { return new IntVector2(); } }
}
public class RoomArea { public IntVector2 basePosition; }
public class RoomHandler { public RoomArea area = new RoomArea(); }
public static class IdentityScene
{
    public static RoomHandler room;
    public static RoomHandler GetAbsoluteRoom(this Vector3 position) { return room; }
}
public class MinorBreakable : Component { public bool enabled = true, IsBroken; }
public class MajorBreakable : Component { }
public class BreakableObject : Component { }
public class FlippableCover : Component { }
public class BasicTrapController : Component { }
public class HangingObjectController : Component { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool IsNpcPersonalReward(Component component) { return false; }
        private static EtgMultiplayerPlugin Instance;
        private readonly List<MinorBreakable> minorList = new List<MinorBreakable>();
        private readonly List<MajorBreakable> majorList = new List<MajorBreakable>();
        private readonly List<BreakableObject> breakableList = new List<BreakableObject>();
        private readonly List<FlippableCover> tableList = new List<FlippableCover>();
        private readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
        private readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
        private readonly bool[] environmentKindWarm = new bool[8];
        private readonly List<int> environmentFrozenIdKeyScratch = new List<int>();
        private readonly HashSet<int> environmentFrozenIdLiveScratch = new HashSet<int>();
        private long environmentFrozenIdHits, environmentFrozenIdOverflows, environmentFrozenIdPruned;
        private long environmentIndexMisses, environmentIndexHits, environmentIndexStale, environmentListWalkItems;
        private int environmentResolveListLive, environmentResolveNearestX1000;
        private byte environmentResolveSource;
        private bool environmentResolveIndexStale, environmentResolveCacheExpired;
        private bool sceneReady = true, rebuildAvailable, rebuildBlocked;
        private int rebuildCalls;

        private static int KickableEnvironmentId(Component item) { return item.kickableId; }
        private static int TableId(FlippableCover item) { return item == null ? 0 : item.tableId; }
        private bool EnvironmentSceneReady() { return sceneReady; }
        private void ProfileLookup() { }
        private void LogEnvironmentResolveMiss(int id, byte kind, Vector2 position) { }
        private bool EnvironmentIndexRebuild(byte kind, float cooldown, out bool blocked)
        {
            rebuildCalls++;
            blocked = rebuildBlocked;
            if (!rebuildAvailable || blocked) return false;
            environmentKindWarm[kind] = true;
            return true;
        }

        private static int checks, failures;
        private static void Check(string name, bool pass)
        {
            checks++;
            if (!pass) failures++;
            Console.WriteLine((pass ? "PASS " : "FAIL ") + name);
        }
        private static EtgMultiplayerPlugin Scene()
        {
            Time.unscaledTime = 0;
            IdentityScene.room = null;
            var p = new EtgMultiplayerPlugin();
            Instance = p;
            for (int i = 0; i < p.environmentKindWarm.Length; i++) p.environmentKindWarm[i] = true;
            return p;
        }
        private MinorBreakable Minor(float x, float y)
        {
            var item = new MinorBreakable();
            item.transform.position = new Vector3(x, y);
            minorList.Add(item);
            FreezeEnvironmentId(EnvironmentMinor, item);
            return item;
        }
        private Component Find(int id, byte kind, float x, float y)
        {
            return FindEnvironmentObject(id, kind, new Vector2(x, y), 1);
        }
        public static int Main()
        {
            var p = Scene();
            var absent = p.Minor(60.6f, 189.5f);
            var neighbor = p.Minor(60.909f, 189.603f);
            int id = EnvironmentId(EnvironmentMinor, absent);
            int neighborId = EnvironmentId(EnvironmentMinor, neighbor);
            p.minorList.Remove(absent);
            Check("missing-candle-does-not-resolve-neighbor", p.Find(id, EnvironmentMinor, 60.6f, 189.5f) == null);
            Check("missing-id-does-not-alias-index", !p.environmentIndex.ContainsKey(id));
            Check("neighbor-retains-own-identity", EnvironmentId(EnvironmentMinor, neighbor) == neighborId && neighborId != id);

            p = Scene();
            var late = p.Minor(3, 4);
            id = EnvironmentId(EnvironmentMinor, late);
            var position = new Vector2(3, 4);
            Check("receive misses skip scene rebuild and list walk",
                p.FindEnvironmentObject(id, EnvironmentMinor, position, 1, true) == null
                && p.rebuildCalls == 0 && p.environmentListWalkItems == 0 && p.environmentIndexMissingUntil.Count == 0);
            Check("update resolves and seeds the exact late target", p.Find(id, EnvironmentMinor, 3, 4) == late);
            Check("next receive resolves the exact indexed target",
                p.FindEnvironmentObject(id, EnvironmentMinor, position, 1, true) == late && p.rebuildCalls == 0);

            p = Scene();
            absent = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, absent);
            p.minorList.Remove(absent);
            neighbor = p.Minor(.25f, 0);
            Check("list-only-missing-id-refuses-neighbor",
                p.SearchEnvironmentLists(id, EnvironmentMinor, new Vector2(0, 0)) == null);
            p.rebuildAvailable = true;
            Check("rebuild-cannot-alias-neighbor", p.Find(id, EnvironmentMinor, 0, 0) == null && p.rebuildCalls == 1);

            p = Scene();
            absent = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, absent);
            p.minorList.Remove(absent);
            p.Minor(.25f, 0);
            Check("zero-id-cannot-select-native-object", p.Find(0, EnvironmentMinor, 0, 0) == null);
            Check("negative-id-cannot-select-native-object", p.Find(-1, EnvironmentMinor, 0, 0) == null);

            p = Scene();
            var moved = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, moved);
            neighbor = p.Minor(.25f, 0);
            moved.transform.position = new Vector3(200, 200);
            Check("frozen-identity-survives-native-drift", EnvironmentId(EnvironmentMinor, moved) == id);
            Check("exact-drifted-object-beats-neighbor", Object.ReferenceEquals(p.Find(id, EnvironmentMinor, 0, 0), moved));
            Check("exact-object-seeds-index", Object.ReferenceEquals(p.environmentIndex[id], moved));
            p.minorList.Remove(moved);
            Check("exact-live-index-does-not-require-list", Object.ReferenceEquals(p.Find(id, EnvironmentMinor, 0, 0), moved));

            p = Scene();
            moved = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, moved);
            moved.enabled = false;
            Check("disabled-exact-object-still-has-identity", Object.ReferenceEquals(p.Find(id, EnvironmentMinor, 0, 0), moved));
            moved.IsBroken = true;
            Check("broken-exact-object-remains-terminal-target", Object.ReferenceEquals(p.Find(id, EnvironmentMinor, 0, 0), moved));

            p = Scene();
            moved = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, moved);
            neighbor = p.Minor(.25f, 0);
            p.minorList.Remove(moved);
            p.environmentIndex[id] = neighbor;
            Check("stale-index-cannot-rebind-wrong-object", p.Find(id, EnvironmentMinor, 0, 0) == null);
            Check("stale-index-is-retired", p.environmentIndexStale == 1 && !p.environmentIndex.ContainsKey(id));
            p.minorList.Insert(0, null);
            p.SearchEnvironmentLists(id, EnvironmentMinor, new Vector2(0, 0));
            Check("destroyed-list-entry-is-pruned", p.minorList.Count == 1);

            p = Scene();
            moved = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, moved);
            p.environmentKindWarm[EnvironmentMinor] = false;
            Check("cold-list-is-not-authoritative", p.Find(id, EnvironmentMinor, 0, 0) == null);
            int attempts = p.rebuildCalls;
            Time.unscaledTime = .49f;
            p.rebuildAvailable = true;
            Check("negative-cache-respects-backoff", p.Find(id, EnvironmentMinor, 0, 0) == null && p.rebuildCalls == attempts);
            Time.unscaledTime = .5f;
            Check("late-exact-target-recovers-after-cache-expiry", Object.ReferenceEquals(p.Find(id, EnvironmentMinor, 0, 0), moved));
            Check("recovered-target-clears-negative-cache", !p.environmentIndexMissingUntil.ContainsKey(id));

            p = Scene();
            moved = p.Minor(0, 0);
            id = EnvironmentId(EnvironmentMinor, moved);
            p.environmentKindWarm[EnvironmentMinor] = false;
            p.rebuildBlocked = true;
            p.rebuildAvailable = true;
            Check("budget-deferral-cannot-select-neighbor", p.Find(id, EnvironmentMinor, 0, 0) == null);
            Check("budget-deferral-does-not-poison-negative-cache", !p.environmentIndexMissingUntil.ContainsKey(id));
            p.rebuildBlocked = false;
            Check("next-budget-admission-resolves-exact-target", Object.ReferenceEquals(p.Find(id, EnvironmentMinor, 0, 0), moved));
            p.sceneReady = false;
            Check("unready-world-cannot-use-old-index", p.Find(id, EnvironmentMinor, 0, 0) == null);

            p = Scene();
            moved = p.Minor(0, 0);
            int authored = EnvironmentId(EnvironmentMinor, moved);
            moved.kickableId = 1234567;
            Check("kickable-binding-remains-authoritative", EnvironmentId(EnvironmentMinor, moved) == moved.kickableId);
            Check("kickable-identity-resolves-exact-object", Object.ReferenceEquals(p.Find(moved.kickableId, EnvironmentMinor, 0, 0), moved));
            Check("superseded-authored-id-cannot-select-kickable", p.Find(authored, EnvironmentMinor, 0, 0) == null);
            Check("wrong-kind-cannot-select-minor", p.Find(moved.kickableId, EnvironmentMajor, 0, 0) == null);

            p = Scene();
            var major = new MajorBreakable();
            p.majorList.Add(major);
            id = EnvironmentId(EnvironmentMajor, major);
            Check("major-exact-path-unchanged", Object.ReferenceEquals(p.Find(id, EnvironmentMajor, 0, 0), major));
            Check("major-missing-path-unchanged", p.Find(id + 1, EnvironmentMajor, 0, 0) == null);
            var obj = new BreakableObject();
            p.breakableList.Add(obj);
            id = EnvironmentId(EnvironmentObject, obj);
            Check("breakable-object-exact-path-unchanged", Object.ReferenceEquals(p.Find(id, EnvironmentObject, 0, 0), obj));
            var table = new FlippableCover { tableId = 71 };
            table.transform.position = new Vector3(100, 100);
            p.tableList.Add(table);
            Check("table-exact-drift-path-unchanged", Object.ReferenceEquals(p.Find(71, EnvironmentTableSpawn, 0, 0), table));
            Check("table-missing-path-unchanged", p.Find(72, EnvironmentTableSpawn, 0, 0) == null);

            p = Scene();
            p.Find(0, EnvironmentMinor, 0, 0);
            Check("zero-id-does-not-touch-lookup", p.rebuildCalls == 0
                && p.environmentIndexMisses == 0 && p.environmentIndexMissingUntil.Count == 0);
            p.Find(-1, EnvironmentMinor, 0, 0);
            Check("negative-id-does-not-touch-lookup", p.rebuildCalls == 0
                && p.environmentIndexMisses == 0 && p.environmentIndexMissingUntil.Count == 0);

            Component[] targets = { new MinorBreakable(), new MajorBreakable(), new BreakableObject(),
                new FlippableCover { tableId = 127 }, new BasicTrapController(), new HangingObjectController() };
            byte[] kinds = { EnvironmentMinor, EnvironmentMajor, EnvironmentObject, EnvironmentTableSpawn,
                EnvironmentTrap, EnvironmentTrap };
            string[] names = { "minor", "major", "object", "table", "trap", "hanging" };
            for (int i = 0; i < targets.Length; i++)
            {
                p = Scene();
                id = targets[i] is FlippableCover ? TableId((FlippableCover)targets[i])
                    : EnvironmentId(kinds[i], targets[i]);
                p.environmentIndex[id] = targets[i];
                Check("cached-" + names[i] + "-exact-kind",
                    Object.ReferenceEquals(p.Find(id, kinds[i], 0, 0), targets[i]));
                byte wrongKind = kinds[i] == EnvironmentMinor ? EnvironmentMajor : EnvironmentMinor;
                Check("cached-" + names[i] + "-wrong-kind",
                    p.Find(id, wrongKind, 0, 0) == null && !p.environmentIndex.ContainsKey(id));
            }

            p = Scene();
            moved = p.Minor(1, 1);
            id = EnvironmentId(EnvironmentMinor, moved);
            moved.transform.position = new Vector3(2, 2);
            p.FreezeEnvironmentId(EnvironmentMinor, moved);
            Check("refreeze-cannot-change-live-identity", EnvironmentId(EnvironmentMinor, moved) == id);
            p.environmentFrozenIdLiveScratch.Clear();
            p.PruneFrozenEnvironmentIds(EnvironmentMinor);
            Check("removed-native-instance-retires-frozen-id", !p.environmentFrozenIdByInstance.ContainsKey(moved.GetInstanceID()));
            p.FreezeEnvironmentId(EnvironmentMinor, moved);
            Check("reclaimed-instance-uses-new-authored-identity", EnvironmentId(EnvironmentMinor, moved) != id);
            Console.WriteLine("ENVIRONMENT-IDENTITY checks=" + checks + " failures=" + failures
                + " nativeUnityExecution=false sceneScan=fixture transport=fixture");
            return failures == 0 ? 0 : 1;
        }
    }
}
