using System;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public static List<GameObject> created = new List<GameObject>();
        public bool destroyed;
        public string name = "";
        public bool activeSelf = true;
        public Transform transform = new Transform();
        public bool activeInHierarchy { get { return activeSelf; } }
        public void SetActive(bool value) { activeSelf = value; }
        public GameObject() { transform.gameObject = this; }
        public GameObject(string name) : this() { this.name = name; created.Add(this); }
        public int layer;
        public List<object> components = new List<object>();
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool inactive)
        { var found = new List<T>(); Collect(found); return found.ToArray(); }
        private void Collect<T>(List<T> found)
        {
            foreach (object component in components)
            {
                if (component is T) found.Add((T)component);
                else if (component is GameObject) ((GameObject)component).Collect(found);
            }
        }
        public T GetComponentInChildren<T>(bool inactive) where T : class
        { var all = GetComponentsInChildren<T>(inactive); return all.Length == 0 ? null : all[0]; }
        public T AddComponent<T>() where T : Component, new() { var c = new T(); c.gameObject = this; components.Add(c); return c; }
        public void AddChild(GameObject child) { components.Add(child); child.transform.parent = transform; }
    }
    public class Object
    {
        public static void Destroy(GameObject go) { go.destroyed = true; }
        public static void DestroyImmediate(Component c) { if (c != null && c.gameObject != null) c.gameObject.components.Remove(c); }
        public static GameObject Instantiate(GameObject prefab) { var go = new GameObject(prefab.name); go.components.AddRange(prefab.components); return go; }
        public static GameObject Instantiate(GameObject prefab, Transform parent)
        {
            var go = new GameObject(prefab.name);
            foreach (object c in prefab.components)
            {
                if (c is ParticleSystem) go.AddComponent<ParticleSystem>();
                else if (c is ParticleSystemRenderer) go.AddComponent<ParticleSystemRenderer>();
                else if (c is ParticleKiller) go.AddComponent<ParticleKiller>();
                else if (c is GameObject) go.AddChild(Instantiate((GameObject)c, go.transform));
            }
            go.transform.parent = parent; return go;
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion
    {
        public float x, y, z;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { x = x, y = y, z = z }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Transform : Component
    {
        public Vector3 position, localScale, localPosition, eulerAngles;
        public Vector3 lossyScale { get { return localScale; } }
        public Quaternion rotation, localRotation;
        public Transform parent;
    }
    public class Component
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class Renderer : Component { public object sharedMaterial; public bool enabled = true; public int sortingOrder; public string name { get { return gameObject == null ? "" : gameObject.name; } } }
    public class ParticleSystemRenderer : Renderer { }
    public class ParticleSystem : Component
    {
        public float time;
        public uint randomSeed;
        public bool playOnAwake = true;
        public bool useAutoRandomSeed = true;
        public MainModule main = new MainModule();
        public struct MainModule { public bool playOnAwake { get; set; } public bool useAutoRandomSeed { get; set; } public uint randomSeed { get; set; } }
        public readonly List<string> calls = new List<string>();
        public void Simulate(float age, bool withChildren, bool restart)
        { calls.Add("simulate:" + age + ":" + restart); time = restart ? age : time + age; }
        public void Play() { calls.Add("play"); }
        public void Pause() { calls.Add("pause"); }
        public void Pause(bool withChildren) { calls.Add("pause"); }
        public void Stop(bool withChildren) { calls.Add("stop"); }
        public void Clear(bool withChildren) { calls.Add("clear"); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class SpeculativeRigidbody : MonoBehaviour { }
    public class ParticleKiller : MonoBehaviour { }
}
public class tk2dSpriteDefinition
{
    public enum PhysicsEngine { Physics3D, Physics2D }
    public enum ColliderType { None, Box }
    public PhysicsEngine physicsEngine; public ColliderType colliderType;
}
public class tk2dSpriteCollectionData
{
    public string name;
    public tk2dSpriteDefinition[] spriteDefinitions = { new tk2dSpriteDefinition() };
}
public class tk2dBaseSprite : MonoBehaviour
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public Renderer renderer = new Renderer();
    public bool FlipX, FlipY, IsPerpendicular, usesOverrideMaterial, ignoresTiltworldDepth;
    public float HeightOffGround;
    public Color32 color;
    public Vector3 scale;
    public int SortingOrder;
}
public class tk2dSprite : tk2dBaseSprite
{
    public static tk2dSprite AddComponent(GameObject go, tk2dSpriteCollectionData collection, int spriteId)
    { var s = new tk2dSprite(); s.gameObject = go; s.Collection = collection; s.spriteId = spriteId; go.components.Add(s); s.renderer.gameObject = go; go.components.Add(s.renderer); return s; }
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
    public void UpdateZDepthAttached(float z, float y, bool perpendicular) { }
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimation Library; }
public class NamedVFXPool { public string name; public VFXPool vfxPool; public Transform anchorTransform; }
public class AIAnimator : Component { public List<NamedVFXPool> OtherVFX = new List<NamedVFXPool>(); }
public partial class AIActor : Component { public string EnemyGuid; }
public class DraGunIntroDoer : Component { }
public class DraGunController : Component { }
public class DraGunThirdEyeController : Component { public List<ParticleSystem> particleSystems = new List<ParticleSystem>(); }
public class DraGunDeathController : Component { public List<GameObject> explosionVfx = new List<GameObject>(); }
public class VFXPool
{
    public VFXComplex[] effects;
    public List<GameObject> spawned = new List<GameObject>();
    public void ForEach(Action<GameObject> action) { foreach (var instance in spawned) action(instance); }
}
public class VFXComplex { public VFXObject[] effects; }
public class VFXObject { public GameObject effect; }

public static class DragunIntroSamplerVisualTests
{
    static int checks;
    static void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException error) { Check(error.Message.Contains(message), message + " (" + error.Message + ")"); return; }
        throw new Exception("Expected " + message);
    }
    static readonly Dictionary<string, tk2dSpriteCollectionData> collections = new Dictionary<string, tk2dSpriteCollectionData>();
    static tk2dSpriteCollectionData Collection(string name)
    {
        tk2dSpriteCollectionData cached;
        if (collections.TryGetValue(name, out cached)) return cached;
        var defs = new tk2dSpriteDefinition[512];
        for (int i = 0; i < defs.Length; i++) defs[i] = new tk2dSpriteDefinition();
        cached = new tk2dSpriteCollectionData { name = name, spriteDefinitions = defs };
        collections[name] = cached;
        return cached;
    }
    static tk2dSprite Sprite(GameObject go, string collection, int spriteId)
    {
        var sprite = new tk2dSprite { gameObject = go, Collection = Collection(collection), spriteId = spriteId };
        sprite.renderer.gameObject = go;
        go.components.Add(sprite);
        go.components.Add(sprite.renderer);
        return sprite;
    }
    static AIActor Prefab()
    {
        var actor = new AIActor { gameObject = new GameObject("DraGun(Clone)") };
        actor.gameObject.components.Add(new DraGunIntroDoer());
        actor.gameObject.components.Add(new AIAnimator());
        return actor;
    }
    public static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
    }
    static void Run()
    {
        // --- Sampler -----------------------------------------------------------
        var actor = Prefab();
        var resources = new DragunIntroResources(actor);
        var sampler = new DragunIntroSampler(resources.DeclaredParticles);
        var actorGo = actor.gameObject;
        var dummy = new GameObject("IntroDummy");
        dummy.transform.parent = actorGo.transform;
        actorGo.AddChild(dummy);
        var actorBody = Sprite(actorGo, "Boss_DraGun_Collection", 5);
        var poofLeft = Sprite(dummy, "VFX_Enemy_Collection", 442);
        var poofRight = Sprite(dummy, "VFX_Enemy_Collection", 455);
        var pool = new VFXPool { effects = new[] { new VFXComplex {
            effects = new[] { new VFXObject { effect = dummy } } } } };
        actor.GetComponent<AIAnimator>().OtherVFX.Add(new NamedVFXPool { vfxPool = pool });
        pool.spawned.Add(dummy);
        var live = new DragunIntroResources(actor).LiveRoots();
        Check(live.Count == 1 && live[0] == dummy && !live.Contains(actorGo),
            "native pool provenance excludes static B6 body");
        // The sampler admits the two poof sprites by (collection, sprite); the lane
        // has no per-object key, so both must resolve to the declared collection.
        var frame = sampler.Sample(7, new[] { actorGo }, false);
        Check(frame.Enemy == 7 && frame.Sequence != 0 && !frame.Ended, "sampled frame envelope");
        Check(frame.Parts.Length == 3, "sampled all visible sprites");
        Check(DragunIntroWire.Encode(frame, WireProtocol.Revision) != null, "sampled frame encodes");
        // Every sampled part carries the exact authored collection key.
        bool sawPoof = false;
        foreach (DragunIntroWire.Part part in frame.Parts)
        {
            Check(part.Kind == DragunIntroWire.KindSprite, "sampled sprite kind");
            Check(part.Collection == BossChildrenWire.Key("Boss_DraGun_Collection")
                || part.Collection == BossChildrenWire.Key("VFX_Enemy_Collection"), "sampled authored collection");
            if (part.Sprite == 442) sawPoof = true;
        }
        Check(sawPoof, "runtime poof sprite carried by (collection, spriteId)");
        // An inactive sprite is sampled but marked hidden, so the client can hide it.
        poofRight.renderer.enabled = false;
        var hidden = sampler.Sample(7, new[] { actorGo }, false);
        foreach (DragunIntroWire.Part part in hidden.Parts)
            if (part.Sprite == 455) Check((part.Flags & 1) == 0, "inactive poof marked hidden");
        // Sequence advances monotonically across samples.
        Check(hidden.Sequence != frame.Sequence, "sequence advances");
        // A completed, fully hidden frame terminates.
        actorBody.renderer.enabled = false; poofLeft.renderer.enabled = false;
        var ended = sampler.Sample(7, new[] { actorGo }, true);
        Check(ended.Ended && ended.Parts.Length == 0, "completed empty frame terminates");

        // An undeclared native particle renderer under the sampled tree must fail
        // loudly rather than be silently dropped.
        var strayFx = new GameObject("StrayFx");
        strayFx.components.Add(new ParticleSystem { gameObject = strayFx });
        strayFx.components.Add(new ParticleSystemRenderer { gameObject = strayFx });
        actorGo.AddChild(strayFx);
        Reject(delegate { sampler.Sample(7, new[] { actorGo }, false); }, "not represented");
        actorGo.components.Remove(strayFx);

        // --- Visual ------------------------------------------------------------
        var visualResources = new DragunIntroResources(actor);
        actorGo.AddChild(dummy);
        var visual = new DragunIntroVisual(7, visualResources);
        // A poof frame draws a sprite resolved from the declared collection.
        var poofFrame = new DragunIntroWire.Frame { Enemy = 7, Sequence = 1, Parts = new[] {
            new DragunIntroWire.Part { Id = 1, Kind = DragunIntroWire.KindSprite,
                Collection = BossChildrenWire.Key("VFX_Enemy_Collection"), Sprite = 442,
                Flags = 1, X = 1, Y = 2, Z = 3, ScaleX = 1, ScaleY = 1, A = 255 } } };
        visual.Apply(poofFrame);
        Check(GameObject.created.Exists(g => g.name.StartsWith("EtgmDragunIntroSprite_7_1")), "poof sprite drawn");
        var drawn = GameObject.created.FindLast(g => g.name == "EtgmDragunIntroSprite_7_1").GetComponent<tk2dSprite>();
        poofFrame.Sequence = 2;
        poofFrame.Parts[0].Sprite = 455;
        poofFrame.Parts[0].SpriteScaleX = .7f;
        poofFrame.Parts[0].ScaleX = 2f;
        visual.Apply(poofFrame);
        Check(drawn.spriteId == 455, "existing poof advances authoritative frame");
        Check(drawn.scale.x == .7f && drawn.transform.localScale.x == 2f, "sprite and transform scales independent");
        // A stale frame is refused.
        Reject(delegate { visual.Apply(poofFrame); }, "Dragun frame is not newer");
        // An undeclared resource is refused before any renderer changes.
        var badFrame = new DragunIntroWire.Frame { Enemy = 7, Sequence = 3, Parts = new[] {
            new DragunIntroWire.Part { Id = 2, Kind = DragunIntroWire.KindSprite,
                Collection = BossChildrenWire.Key("Unknown_Collection"), Sprite = 0, Flags = 1 } } };
        Reject(delegate { visual.Apply(badFrame); }, "Dragun resource not declared");
        // A foreign owner is refused.
        var foreign = new DragunIntroWire.Frame { Enemy = 9, Sequence = 4, Parts = new DragunIntroWire.Part[0] };
        Reject(delegate { visual.Apply(foreign); }, "Dragun frame enemy mismatch");
        // Disposal is idempotent.
        visual.Dispose();
        visual.Dispose();
        ParticleRoundtrip();

        Console.WriteLine("DRAGUN-INTRO-SAMPLER-VISUAL PASS checks=" + checks + " nativeNetworkExecution=False");
    }

    static void ParticleRoundtrip()
    {
        var actor = Prefab();
        var eye = actor.gameObject.AddComponent<DraGunThirdEyeController>();
        var native = new GameObject("authored_eye");
        native.transform.position = new Vector3(10, 20, -20);
        native.transform.eulerAngles = new Vector3(180, 15, 25);
        native.transform.localScale = new Vector3(2, 3, 4);
        var system = native.AddComponent<ParticleSystem>();
        var renderer = native.AddComponent<ParticleSystemRenderer>();
        native.AddComponent<ParticleKiller>();
        eye.particleSystems.Add(system);
        system.time = 1.5f; system.randomSeed = uint.MaxValue;
        var resources = new DragunIntroResources(actor);
        var sampler = new DragunIntroSampler(resources.DeclaredParticles);
        var assembler = new DragunIntroWire.Assembler(7);
        var visual = new DragunIntroVisual(7, resources);
        var capture = sampler.Sample(7, resources.LiveRoots(), false);
        var frame = assembler.Accept(DragunIntroWire.Encode(capture, WireProtocol.Revision)[0], WireProtocol.Revision);
        visual.Apply(frame);
        var staging = GameObject.created.FindLast(g => g.name.StartsWith("EtgmDragunIntroEffect_7_"));
        var clone = GameObject.created.FindLast(g => g.name == "authored_eye" && g != native);
        var drawn = clone.GetComponent<ParticleSystem>();
        Check(staging.activeSelf && staging.transform.position.x == 10 && staging.transform.position.z == -20,
            "captured particle visible at authoritative world position");
        Check(staging.transform.rotation.x == 180 && staging.transform.rotation.y == 15
            && staging.transform.rotation.z == 25 && staging.transform.localScale.z == 4,
            "captured particle full orientation");
        Check(drawn.time == 1.5f && drawn.randomSeed == uint.MaxValue && drawn.calls.Contains("pause")
            && !drawn.calls.Contains("play"), "captured particle paused at authoritative age and seed");
        Check(clone.GetComponent<ParticleKiller>() == null && native.GetComponent<ParticleKiller>() != null
            && system.calls.Count == 0, "particle clone does not run native source or killer");
        system.time = .25f; system.randomSeed = 0;
        frame = assembler.Accept(DragunIntroWire.Encode(sampler.Sample(7, resources.LiveRoots(), false),
            WireProtocol.Revision)[0], WireProtocol.Revision);
        visual.Apply(frame);
        Check(drawn.time == .25f && drawn.randomSeed == 0, "captured particle pooled restart and zero seed");
        renderer.enabled = false;
        visual.Apply(assembler.Accept(DragunIntroWire.Encode(sampler.Sample(7, resources.LiveRoots(), false),
            WireProtocol.Revision)[0], WireProtocol.Revision));
        Check(staging.destroyed, "captured absent particle removed");
        visual.Dispose();
    }
}
