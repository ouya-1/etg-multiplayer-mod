// #304 P2 offline equivalence fixture.
//
// It runs the two REAL product scan bodies extracted verbatim by test_perf_p2_equivalence.ps1:
//   * DiscoverLocalPlayerMeshes            (legacy 0.05 s scan, array enumeration)  -> OFF semantics
//   * DiscoverLocalPlayerMeshesListReuse   (P2 0.10 s scan, reused List)          -> ON semantics
// against the same synthetic projectile/trail scene, records every CaptureLocalPlayerMesh call
// (the set the scan would capture: projectileId + spriteId + collectionId + path + kind) and
// requires the two sets to be identical on every tick. It never loads Unity, Harmony, BepInEx or
// the game: Unity types below are minimal stubs whose GetComponentsInChildren semantics match the
// engine (self + descendants, includeInactive honoured, array and List overloads agree).
//
// Scenarios:
//   1. basic scene: owned/unowned/inactive projectiles, BeamController + tk2dTiledSprite bodies,
//      skipped body sprite, inactive children, trail pass.
//   2. F2: scan -> add a BeamController and a new sprite child and a new trail -> scan again; the
//      new children must be captured by both scans (no stale sprite-content cache).
//   3. F1: after the optimized scan warms the trail memo, PerfP2ForgetTrailSprites must clear it
//      (the hook body called from ForgetReusedPlayerMeshes before its early return).
//   4. empty scene: no projectile/trail -> both scans capture nothing and do not throw.
// Writes p2-sprite-equivalence.tsv (path = args[0]) and exits 0 only when every tick has 0 diffs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using EtgMultiplayer;

namespace UnityEngine
{
    public class Object
    {
        private static int nextInstanceId = 100;
        private readonly int instanceId;
        public string name;
        public Object() { instanceId = ++nextInstanceId; }
        public int GetInstanceID() { return instanceId; }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject == null ? null : gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject == null ? null : gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        { return gameObject == null ? new T[0] : gameObject.GetComponentsInChildren<T>(includeInactive); }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : class
        { if (gameObject == null) { results.Clear(); return; } gameObject.GetComponentsInChildren<T>(includeInactive, results); }
    }

    public class Behaviour : Component { }
    public class MonoBehaviour : Behaviour { }

    public class Transform : Component
    {
        public Transform parent;
        public int siblingIndex;
        public int GetSiblingIndex() { return siblingIndex; }
    }

    public class GameObject : Object
    {
        public static int ArrayScans, ListScans;
        public bool activeInHierarchy = true;
        private readonly List<Component> components = new List<Component>();
        private readonly List<GameObject> children = new List<GameObject>();
        public Transform transform;
        public GameObject() { transform = new Transform(); transform.gameObject = this; components.Add(transform); }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public void AddChild(GameObject child)
        {
            child.transform.parent = transform;
            child.transform.siblingIndex = children.Count;
            children.Add(child);
        }
        public T GetComponent<T>() where T : class
        {
            for (int i = 0; i < components.Count; i++) if (components[i] is T) return (T)(object)components[i];
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            ArrayScans++;
            List<T> results = new List<T>();
            Collect(results, includeInactive);
            return results.ToArray();
        }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : class
        {
            ListScans++;
            results.Clear();
            Collect(results, includeInactive);
        }
        private void Collect<T>(List<T> results, bool includeInactive) where T : class
        {
            if (!includeInactive && !activeInHierarchy) return;
            for (int i = 0; i < components.Count; i++) if (components[i] is T) results.Add((T)(object)components[i]);
            for (int i = 0; i < children.Count; i++) children[i].Collect(results, includeInactive);
        }
    }
}

public class tk2dSpriteCollectionData : UnityEngine.Object { }
public class tk2dBaseSprite : UnityEngine.MonoBehaviour { public tk2dSpriteCollectionData Collection; }
public class tk2dTiledSprite : tk2dBaseSprite { }
public class BeamController : UnityEngine.MonoBehaviour { }
public class TrailController : UnityEngine.MonoBehaviour { }
public class PlayerController : UnityEngine.MonoBehaviour { }
public class Projectile : UnityEngine.MonoBehaviour { public PlayerController Owner; public tk2dBaseSprite body; }

public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}

public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}

namespace EtgMultiplayer
{
    public class NetworkProjectile { }

    public partial class EtgMultiplayerPlugin
    {
        private readonly Dictionary<TrailController, PlayerTrailSource> localPlayerTrails =
            new Dictionary<TrailController, PlayerTrailSource>();
        private readonly List<KeyValuePair<TrailController, PlayerTrailSource>> scratchTrailSnapshot =
            new List<KeyValuePair<TrailController, PlayerTrailSource>>();
        private readonly List<tk2dBaseSprite> perfP2SpriteScratch = new List<tk2dBaseSprite>();
        internal static long PerfP2ReuseInvalidations;
        private static EtgMultiplayerPlugin instance;
        public static EtgMultiplayerPlugin Instance { get { return instance; } }
        internal static void SetInstanceForTest(EtgMultiplayerPlugin value) { instance = value; }

        internal sealed class PlayerTrailSource
        {
            public Projectile projectile;
            public NetworkProjectile description;
            public tk2dBaseSprite trailSprite;
        }

        internal sealed class CapturedMesh
        {
            public int projectileId;
            public int spriteId;
            public int collectionId;
            public string kind;
            public string path;
        }

        internal readonly List<CapturedMesh> captures = new List<CapturedMesh>();

        __ARM_MEMBERS__

        // === extracted verbatim from src/EtgMultiplayerPlayerMeshes.cs ===
        // (Append-Member DiscoverLocalPlayerMeshes)

        // === extracted verbatim from src/EtgMultiplayerPerfSwitches.cs ===
        // (Append-Member DiscoverLocalPlayerMeshesListReuse)
        // (Append-Member PerfP2ForgetTrailSprites)

        // Fixture stubs for the product members the extracted scans call. CaptureLocalPlayerMesh is
        // deliberately a recorder: P2 changes only which sprites reach it, not what it does with
        // them (the capture body is untouched by this ticket and is the same for both scans).
        private static tk2dBaseSprite PlayerShotSprite(Projectile projectile)
        {
            return projectile == null ? null : projectile.body;
        }

        // This equivalence fixture measures sprite enumeration, not native shadow replay.
        private static bool ShadowDrawsPlayerShot(PlayerController player, Projectile projectile) { return false; }

        private void CaptureLocalPlayerMesh(Projectile projectile, tk2dBaseSprite sprite, ref NetworkProjectile description)
        {
            if (sprite == null) return;
            if (description == null) description = new NetworkProjectile();
            CapturedMesh captured = new CapturedMesh();
            captured.projectileId = projectile == null ? 0 : projectile.GetInstanceID();
            captured.spriteId = sprite.GetInstanceID();
            captured.collectionId = sprite.Collection == null ? -1 : sprite.Collection.GetInstanceID();
            bool underProjectile = projectile != null && IsUnder(sprite.transform, projectile.transform);
            captured.kind = underProjectile ? (sprite == projectile.body ? "body" : "child") : "trail";
            captured.path = PathOf(sprite.transform, underProjectile ? projectile.transform : null);
            captures.Add(captured);
        }

        internal void ResetCapturesForTest() { captures.Clear(); }
        internal void ClearTrailsForTest() { localPlayerTrails.Clear(); }

        // Thin wrappers so the fixture main can call the extracted private scan bodies verbatim.
        internal void DiscoverLocalPlayerMeshesForTest() { DiscoverLocalPlayerMeshes(); }
        internal void DiscoverLocalPlayerMeshesListReuseForTest() { DiscoverLocalPlayerMeshesListReuse(); }
        internal void PerfP2ForgetTrailSpritesForTest(Projectile projectile) { PerfP2ForgetTrailSprites(projectile); }

        internal void AddTrailForTest(TrailController controller, Projectile projectile)
        {
            localPlayerTrails[controller] = new PlayerTrailSource { projectile = projectile };
        }

        internal tk2dBaseSprite PeekTrailMemoForTest(TrailController controller)
        {
            PlayerTrailSource source;
            if (!localPlayerTrails.TryGetValue(controller, out source)) return null;
            return source.trailSprite;
        }

        private static bool IsUnder(Transform value, Transform root)
        {
            Transform current = value;
            while (current != null)
            {
                if (current == root) return true;
                current = current.parent;
            }
            return false;
        }

        private static string PathOf(Transform value, Transform root)
        {
            List<string> parts = new List<string>();
            Transform current = value;
            while (current != null && parts.Count < 12)
            {
                parts.Add(current.name + "[" + current.GetSiblingIndex().ToString(CultureInfo.InvariantCulture) + "]");
                if (current == root) break;
                current = current.parent;
            }
            parts.Reverse();
            return string.Join("/", parts.ToArray());
        }
    }
}

public static class PerfP2EquivalenceTests
{
    private static int checks;
    private static int failures;
    private static int ticks;
    private static int rows;
    private static int diffs;
    private static StreamWriter tsv;

    public static int Main(string[] args)
    {
        string output = args != null && args.Length > 0 ? args[0] : "p2-sprite-equivalence.tsv";
        string mode = args.Length > 1 ? args[1] : "default";
        try
        {
            PerfArms.Tick(mode == "A" || mode == "B" ? 5f : 0f);
            Check("arm-A-gate", PerfArms.Candidate("A") == (mode == "A"));
            Check("arm-B-gate", PerfArms.Candidate("B") == (mode == "B"));
            tsv = new StreamWriter(output, false, new UTF8Encoding(false));
            tsv.WriteLine("tick" + "\t" + "projectileId" + "\t" + "spriteKind" + "\t" + "childPath"
                + "\t" + "collectionId" + "\t" + "equal" + "\t" + "legacyPresent" + "\t"
                + "optimizedPresent" + "\t" + "scenario");
            tsv.Flush();
            RunBasicScene();
            RunAddChildrenAfterWarmup();
            RunTrailMemoInvalidation();
            RunEmptyScene();
            Check("actual-array-scan-branch", mode == "A" ? GameObject.ArrayScans == 0 : GameObject.ArrayScans > 0);
            Check("actual-list-scan-branch", GameObject.ListScans > 0);
            tsv.Flush();
            Console.WriteLine("P2-EQUIV-SUMMARY scenarios=4 ticks=" + ticks.ToString(CultureInfo.InvariantCulture)
                + " rows=" + rows.ToString(CultureInfo.InvariantCulture)
                + " diffs=" + diffs.ToString(CultureInfo.InvariantCulture)
                + " checks=" + checks.ToString(CultureInfo.InvariantCulture)
                + " failures=" + failures.ToString(CultureInfo.InvariantCulture)
                + " result=" + (diffs == 0 && failures == 0 ? "PASS" : "FAIL"));
        }
        catch (Exception e)
        {
            failures++;
            Console.WriteLine("P2-EQUIV-SUMMARY exception=" + e.GetType().Name + " message=" + e.Message);
            Console.WriteLine("P2-EQUIV-SUMMARY result=FAIL");
        }
        finally
        {
            if (tsv != null) { tsv.Flush(); tsv.Close(); }
        }
        return diffs == 0 && failures == 0 ? 0 : 1;
    }

    private sealed class Scene
    {
        public EtgMultiplayerPlugin mod;
        public PlayerController player;
        public Projectile p1, p2, p3, p4;
        public tk2dBaseSprite p2ChildA, p2ChildB, p2InactiveChild;
        public TrailController trail;
        public tk2dBaseSprite trailSprite;
    }

    private static Scene BuildScene()
    {
        Scene scene = new Scene();
        scene.mod = new EtgMultiplayerPlugin();
        EtgMultiplayerPlugin.SetInstanceForTest(scene.mod);
        scene.player = new PlayerController();
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer = scene.player;
        StaticReferenceManager.AllProjectiles.Clear();

        scene.p1 = MakeProjectile("p1", scene.player, false, false);
        scene.p2 = MakeProjectile("p2", scene.player, true, false);
        scene.p2ChildA = AddSprite(scene.p2, "p2-child-a", false);
        scene.p2ChildB = AddSprite(scene.p2, "p2-child-b", false);
        scene.p2InactiveChild = AddSprite(scene.p2, "p2-child-inactive", true);
        scene.p3 = MakeProjectile("p3", null, false, false);
        scene.p4 = MakeProjectile("p4", scene.player, false, true);

        scene.trail = new TrailController();
        GameObject trailObject = new GameObject();
        trailObject.name = "trail";
        trailObject.Attach(scene.trail);
        scene.trailSprite = new tk2dBaseSprite();
        scene.trailSprite.Collection = new tk2dSpriteCollectionData();
        trailObject.Attach(scene.trailSprite);
        scene.mod.AddTrailForTest(scene.trail, scene.p2);
        return scene;
    }

    private static Projectile MakeProjectile(string name, PlayerController owner, bool beam, bool inactive)
    {
        Projectile projectile = new Projectile();
        GameObject obj = new GameObject();
        obj.name = name;
        obj.activeInHierarchy = !inactive;
        obj.Attach(projectile);
        projectile.Owner = owner;
        tk2dBaseSprite body = new tk2dBaseSprite();
        body.Collection = new tk2dSpriteCollectionData();
        obj.Attach(body);
        projectile.body = body;
        if (beam) obj.Attach(new BeamController());
        StaticReferenceManager.AllProjectiles.Add(projectile);
        return projectile;
    }

    private static tk2dBaseSprite AddSprite(Projectile projectile, string name, bool inactiveChild)
    {
        GameObject child = new GameObject();
        child.name = name;
        child.activeInHierarchy = !inactiveChild;
        projectile.gameObject.AddChild(child);
        tk2dBaseSprite sprite = new tk2dBaseSprite();
        sprite.Collection = new tk2dSpriteCollectionData();
        child.Attach(sprite);
        return sprite;
    }

    private static List<EtgMultiplayerPlugin.CapturedMesh> RunScan(Scene scene, bool optimized)
    {
        scene.mod.ResetCapturesForTest();
        if (optimized) scene.mod.DiscoverLocalPlayerMeshesListReuseForTest();
        else scene.mod.DiscoverLocalPlayerMeshesForTest();
        return new List<EtgMultiplayerPlugin.CapturedMesh>(scene.mod.captures);
    }

    private static void RunBasicScene()
    {
        Scene scene = BuildScene();
        for (int tick = 0; tick < 3; tick++)
        {
            ticks++;
            List<EtgMultiplayerPlugin.CapturedMesh> legacy = RunScan(scene, false);
            List<EtgMultiplayerPlugin.CapturedMesh> optimized = RunScan(scene, true);
            Check("basic/legacy-captures", legacy.Count > 0);
            Check("basic/optimized-captures", optimized.Count == legacy.Count);
            Compare("basic", tick, legacy, optimized);
        }
    }

    private static void RunAddChildrenAfterWarmup()
    {
        Scene scene = BuildScene();
        ticks++;
        List<EtgMultiplayerPlugin.CapturedMesh> before = RunScan(scene, true);
        int beforeCount = before.Count;

        // F2: children appear after warm-up. P2 keeps no sprite-content cache, so the next scan must
        // see them; the legacy scan must agree exactly.
        GameObject late = new GameObject();
        late.name = "p2-late-beam";
        scene.p2.gameObject.AddChild(late);
        tk2dBaseSprite lateSprite = new tk2dBaseSprite();
        lateSprite.Collection = new tk2dSpriteCollectionData();
        late.Attach(lateSprite);
        scene.p2.gameObject.Attach(new BeamController());

        TrailController lateTrail = new TrailController();
        GameObject lateTrailObject = new GameObject();
        lateTrailObject.name = "late-trail";
        lateTrailObject.Attach(lateTrail);
        tk2dBaseSprite lateTrailSprite = new tk2dBaseSprite();
        lateTrailSprite.Collection = new tk2dSpriteCollectionData();
        lateTrailObject.Attach(lateTrailSprite);
        scene.mod.AddTrailForTest(lateTrail, scene.p2);

        List<EtgMultiplayerPlugin.CapturedMesh> legacy = RunScan(scene, false);
        List<EtgMultiplayerPlugin.CapturedMesh> optimized = RunScan(scene, true);
        Check("f2/late-child-sprite-captured", ContainsSprite(optimized, lateSprite.GetInstanceID()));
        Check("f2/late-trail-sprite-captured", ContainsSprite(optimized, lateTrailSprite.GetInstanceID()));
        Check("f2/legacy-sees-late-children", ContainsSprite(legacy, lateSprite.GetInstanceID())
            && ContainsSprite(legacy, lateTrailSprite.GetInstanceID()));
        Check("f2/scan-grew", optimized.Count > beforeCount);
        Compare("f2-after-warmup", ticks - 1, legacy, optimized);
    }

    private static void RunTrailMemoInvalidation()
    {
        Scene scene = BuildScene();
        ticks++;
        RunScan(scene, true);
        Check("f1/trail-memo-warm", scene.mod.PeekTrailMemoForTest(scene.trail) != null);
        // F1 hook body extracted verbatim: called from ForgetReusedPlayerMeshes before its early
        // return; must clear the memo even when no local mesh is registered for the projectile.
        scene.mod.PerfP2ForgetTrailSpritesForTest(scene.p2);
        Check("f1/trail-memo-cleared", scene.mod.PeekTrailMemoForTest(scene.trail) == null);
        List<EtgMultiplayerPlugin.CapturedMesh> legacy = RunScan(scene, false);
        List<EtgMultiplayerPlugin.CapturedMesh> optimized = RunScan(scene, true);
        Check("f1/trail-memo-rewarmed", scene.mod.PeekTrailMemoForTest(scene.trail) != null);
        Compare("f1-invalidation", ticks - 1, legacy, optimized);
    }

    private static void RunEmptyScene()
    {
        Scene scene = BuildScene();
        StaticReferenceManager.AllProjectiles.Clear();
        StaticReferenceManager.AllProjectiles.Add(null); // null entries must be skipped, not crash
        scene.mod.ClearTrailsForTest();
        scene.mod.ResetCapturesForTest();
        ticks++;
        List<EtgMultiplayerPlugin.CapturedMesh> legacy = RunScan(scene, false);
        List<EtgMultiplayerPlugin.CapturedMesh> optimized = RunScan(scene, true);
        Check("empty/legacy-none", legacy.Count == 0);
        Check("empty/optimized-none", optimized.Count == 0);
        Compare("empty", ticks - 1, legacy, optimized);
    }

    private static bool ContainsSprite(List<EtgMultiplayerPlugin.CapturedMesh> captures, int spriteId)
    {
        for (int i = 0; i < captures.Count; i++) if (captures[i].spriteId == spriteId) return true;
        return false;
    }

    private static void Compare(string scenario, int tick, List<EtgMultiplayerPlugin.CapturedMesh> legacy,
        List<EtgMultiplayerPlugin.CapturedMesh> optimized)
    {
        Dictionary<string, EtgMultiplayerPlugin.CapturedMesh> legacyMap = Map(legacy);
        Dictionary<string, EtgMultiplayerPlugin.CapturedMesh> optimizedMap = Map(optimized);
        List<string> keys = new List<string>();
        foreach (string key in legacyMap.Keys) keys.Add(key);
        foreach (string key in optimizedMap.Keys) if (!legacyMap.ContainsKey(key)) keys.Add(key);
        keys.Sort(StringComparer.Ordinal);
        for (int i = 0; i < keys.Count; i++)
        {
            EtgMultiplayerPlugin.CapturedMesh a, b;
            bool hasLegacy = legacyMap.TryGetValue(keys[i], out a);
            bool hasOptimized = optimizedMap.TryGetValue(keys[i], out b);
            EtgMultiplayerPlugin.CapturedMesh chosen = hasLegacy ? a : b;
            bool equal = hasLegacy == hasOptimized && (!hasLegacy || a.collectionId == b.collectionId);
            if (!equal) diffs++;
            rows++;
            tsv.WriteLine(tick.ToString(CultureInfo.InvariantCulture) + "\t"
                + chosen.projectileId.ToString(CultureInfo.InvariantCulture) + "\t"
                + chosen.kind + "\t" + chosen.path + "\t"
                + chosen.collectionId.ToString(CultureInfo.InvariantCulture) + "\t"
                + (equal ? "1" : "0") + "\t" + (hasLegacy ? "1" : "0") + "\t"
                + (hasOptimized ? "1" : "0") + "\t" + scenario);
        }
        if (legacyMap.Count != optimizedMap.Count) diffs++;
        tsv.Flush();
    }

    private static Dictionary<string, EtgMultiplayerPlugin.CapturedMesh> Map(List<EtgMultiplayerPlugin.CapturedMesh> captures)
    {
        Dictionary<string, EtgMultiplayerPlugin.CapturedMesh> map =
            new Dictionary<string, EtgMultiplayerPlugin.CapturedMesh>();
        for (int i = 0; i < captures.Count; i++)
        {
            EtgMultiplayerPlugin.CapturedMesh item = captures[i];
            string key = item.projectileId.ToString(CultureInfo.InvariantCulture) + ":"
                + item.spriteId.ToString(CultureInfo.InvariantCulture) + ":" + item.kind + ":" + item.path;
            map[key] = item;
        }
        return map;
    }

    private static void Check(string name, bool condition)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine("P2-EQUIV " + (condition ? "PASS " : "FAIL ") + name);
    }
}
