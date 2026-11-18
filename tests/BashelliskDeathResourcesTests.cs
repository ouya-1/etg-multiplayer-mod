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
        public bool activeInHierarchy { get { return activeSelf && !destroyed
            && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public Transform transform = new Transform();
        public void SetActive(bool value) { activeSelf = value; }
        public GameObject() { transform.gameObject = this; }
        public GameObject(string name) : this() { this.name = name; created.Add(this); }
        public int layer;
        public List<object> components = new List<object>();
        public T GetComponent<T>() { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool inactive)
        {
            var found = new List<T>();
            Collect(found);
            return found.ToArray();
        }
        private void Collect<T>(List<T> found)
        {
            foreach (object component in components)
            {
                if (component is T) found.Add((T)component);
                else if (component is GameObject) ((GameObject)component).Collect(found);
            }
        }
        public T GetComponentInChildren<T>(bool inactive)
        { var all = GetComponentsInChildren<T>(inactive); return all.Length == 0 ? default(T) : all[0]; }
        public T AddComponent<T>() where T : Component, new()
        { var c = new T { gameObject = this }; components.Add(c); return c; }
    }
    public partial class Object
    {
        public static void Destroy(GameObject go) { go.destroyed = true; }
        public static void DestroyImmediate(Component component) { component.gameObject.components.Remove(component); }
        public static GameObject Instantiate(GameObject prefab)
        { var go = new GameObject(prefab.name); go.components.AddRange(prefab.components); return go; }
        // Instantiating under an inactive parent in Unity yields a clone that is
        // inactive in the hierarchy; the stand-in records the parent so a test can
        // assert the clone was born inactive.
        public static GameObject Instantiate(GameObject prefab, Transform parent)
        {
            var go = new GameObject(prefab.name);
            foreach (object component in prefab.components)
            {
                if (component is ParticleKiller) go.components.Add(new ParticleKiller { gameObject = go });
                else if (component is ParticleSystem) go.components.Add(new ParticleSystem { gameObject = go });
                else if (component is ParticleSystemRenderer) go.components.Add(new ParticleSystemRenderer { gameObject = go });
                else go.components.Add(component);
            }
            go.transform.parent = parent;
            return go;
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static Vector3 zero { get { return new Vector3(); } }
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    public struct Quaternion
    {
        public float eulerX, eulerY, eulerZ;
        public float x { get { return eulerX; } }
        public float y { get { return eulerY; } }
        public float z { get { return eulerZ; } }
        public float w { get { return 1f; } }
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z)
        { return new Quaternion { eulerX = x, eulerY = y, eulerZ = z }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Vector3 position, localScale, localPosition, lossyScale, eulerAngles;
        public Quaternion rotation, localRotation;
        public Transform parent;
        public List<Transform> children = new List<Transform>();
        public int childCount { get { return children.Count; } }
        public int GetSiblingIndex() { return parent == null ? 0 : parent.children.IndexOf(this); }
        public Transform GetChild(int index) { return children[index]; }
    }
    public class Component
    {
        public GameObject gameObject = new GameObject();
        public T GetComponent<T>() { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class Renderer { public Material sharedMaterial; public bool enabled = true; public GameObject gameObject; public int sortingOrder, sortingLayerID; }
    public class MeshRenderer : Renderer { }
    public class ParticleSystemRenderer : Renderer { }
    public class ParticleSystem : Component
    {
        public static bool failStop;
        public float time;
        public uint randomSeed;
        public bool playOnAwake = true;
        public bool useAutoRandomSeed = true;
        public MainModule main = new MainModule();
        public struct MainModule { private bool _playOnAwake; public bool playOnAwake { get { return _playOnAwake; } set { _playOnAwake = value; } } }
        public readonly System.Collections.Generic.List<string> calls = new System.Collections.Generic.List<string>();
        public void Simulate(float age, bool withChildren, bool restart)
        { calls.Add("simulate:" + age + ":" + restart + ":seed=" + randomSeed); if (restart) time = age; else time += age; }
        public void Simulate(float age, bool withChildren)
        { Simulate(age, withChildren, false); }
        public void Play() { calls.Add("play"); }
        public void Pause() { calls.Add("pause"); }
        public void Pause(bool withChildren) { calls.Add("pause"); }
        public void Stop(bool withChildren) { if (failStop) throw new InvalidOperationException("particle stop failed"); calls.Add("stop"); }
        public void Clear(bool withChildren) { calls.Add("clear"); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class SpeculativeRigidbody : MonoBehaviour { }
    public class ParticleKiller : MonoBehaviour { }
    public class UnlistedBehaviour : MonoBehaviour { }
    public class Collider : Component { public bool enabled = true; }
    public class Collider2D : Component { public bool enabled = true; }
}
public class tk2dSpriteDefinition
{
    public enum PhysicsEngine { Physics3D, Physics2D }
    public enum ColliderType { None, Box }
    public PhysicsEngine physicsEngine; public ColliderType colliderType;
    public int materialId;
    public Material material, materialInst;
}
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public tk2dSpriteCollectionData inst;
    public Material[] materials, materialInsts;
    public tk2dSpriteDefinition[] spriteDefinitions = { new tk2dSpriteDefinition() };
    public tk2dSpriteCollectionData()
    {
        inst = this;
        var material = new Material(new Shader { name = "legacy" });
        materials = new[] { material }; materialInsts = new[] { material };
        spriteDefinitions[0].material = material; spriteDefinitions[0].materialInst = material;
    }
}
public class tk2dBaseSprite : Component
{
    public tk2dSpriteDefinition CurrentSprite { get { return Collection.inst.spriteDefinitions[spriteId]; } }
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public Transform transform = new Transform();
    public Vector3 scale;
    public Color32 color;
    public float HeightOffGround;
    public bool FlipX, FlipY;
    private bool perpendicular;
    public int orientationBuilds;
    public bool IsPerpendicular { get { return perpendicular; } set { perpendicular = value; orientationBuilds++; } }
    public Renderer renderer = new Renderer();
    public tk2dSpriteCollectionData Collection;
    public bool usesOverrideMaterial
    {
        get { return OverrideMaterialMode != SpriteMaterialOverrideMode.NONE; }
        set { if (!value) OverrideMaterialMode = SpriteMaterialOverrideMode.NONE;
            else if (OverrideMaterialMode == SpriteMaterialOverrideMode.NONE)
                OverrideMaterialMode = SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE; }
    }
    public bool ignoresTiltworldDepth;
    public int SortingOrder, spriteId;
    public static bool failSet;
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    {
        if (failSet) throw new InvalidOperationException("set failed");
        Collection = collection; spriteId = id;
        var authored = collection.inst.spriteDefinitions[id].materialInst;
        if (OverrideMaterialMode == SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE && renderer.sharedMaterial != null)
            renderer.sharedMaterial.mainTexture = authored.mainTexture;
        else if (OverrideMaterialMode != SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX || renderer.sharedMaterial == null)
            renderer.sharedMaterial = authored;
    }
    public void UpdateZDepthAttached(float z, float y, bool perpendicular)
    // Adversarial setter write, not a reproduction of native depth calculation.
    { if (renderer.sharedMaterial != null) renderer.sharedMaterial.SetFloat("_Perpendicular", perpendicular ? 1 : 0); }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dClippedSprite : tk2dBaseSprite
{
    public bool CreateBoxCollider;
    public Vector2 clipBottomLeft, clipTopRight = new Vector2(1, 1);
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimation Library; }
public partial class AIActor : Component { }
public class BashelliskSegment : Component { public MajorBreakable majorBreakable; }
public class BashelliskHeadController { public List<BashelliskSegment> segmentPrefabs = new List<BashelliskSegment>(); }
public class BashelliskDeathController { public VFXPool HeadVfx; }
public class MajorBreakable { public VFXPool breakVfx; }
public class VFXPool { public VFXComplex[] effects; }
public class VFXComplex { public VFXObject[] effects; }
public class VFXObject { public GameObject effect; }
public static class ShaderCache
{
    private static readonly Dictionary<string, Shader> shaders = new Dictionary<string, Shader>();
    public static Shader Acquire(string name)
    {
        Shader shader;
        if (!shaders.TryGetValue(name, out shader)) shaders.Add(name, shader = new Shader { name = name });
        return shader;
    }
}

public static class BashelliskDeathResourcesTests
{
    static int checks;
    static void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException error) { Check(error.Message.Contains(message), message); return; }
        throw new Exception("Expected " + message);
    }
    static tk2dSprite Sprite(string name)
    {
        var sprite = new tk2dSprite { Collection = new tk2dSpriteCollectionData { name = name } };
        sprite.gameObject.components.Add(sprite); return sprite;
    }
    static VFXPool Pool(tk2dSprite sprite)
    { return new VFXPool { effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = sprite.gameObject } } } } }; }
    static AIActor Prefab(tk2dSprite sprite)
    {
        var actor = new AIActor { gameObject = sprite.gameObject };
        actor.gameObject.components.Add(new BashelliskHeadController());
        actor.gameObject.components.Add(new BashelliskDeathController());
        return actor;
    }
    static BashelliskDeathWire.Part Part(string name, byte flags = 0)
    { return new BashelliskDeathWire.Part { Collection = BossChildrenWire.Key(name), Flags = flags }; }
    static GameObject Particle(string name, params object[] extra)
    {
        var go = new GameObject();
        go.name = name;
        go.components.Add(new ParticleSystem { gameObject = go });
        go.components.Add(new ParticleSystemRenderer { gameObject = go });
        foreach (object item in extra) go.components.Add(item);
        return go;
    }
    public static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
    }
    static void Run()
    {
        var head = Sprite("head"); var actor = Prefab(head);
        var headEffect = Sprite("head-effect"); var tail = Sprite("tail"); var tailEffect = Sprite("tail-effect");
        actor.GetComponent<BashelliskDeathController>().HeadVfx = Pool(headEffect);
        actor.GetComponent<BashelliskHeadController>().segmentPrefabs.Add(new BashelliskSegment {
            gameObject = tail.gameObject, majorBreakable = new MajorBreakable { breakVfx = Pool(tailEffect) } });
        var animated = new tk2dSpriteCollectionData { name = "animated" };
        tailEffect.gameObject.components.Add(new tk2dSpriteAnimator { Library = new tk2dSpriteAnimation {
            clips = new[] { new tk2dSpriteAnimationClip { frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = animated } } } } } });
        var resources = new BashelliskDeathResources(actor);
        Check(resources.Resolve(Part("head")).Source == head, "exact head");
        Check(resources.Resolve(Part("tail")).Source == tail, "exact segment");
        Check(resources.Resolve(Part("head-effect")).Source == headEffect, "declared head VFX");
        Check(resources.Resolve(Part("tail-effect")).Source == tailEffect, "declared segment VFX");
        Check(resources.Resolve(Part("animated")).Collection == animated, "animation collection");
        var clipped = new tk2dClippedSprite { Collection = head.Collection };
        actor.gameObject.components.Add(clipped);
        resources = new BashelliskDeathResources(actor);
        var clippedPart = Part("head"); clippedPart.Kind = BashelliskDeathWire.KindClippedSprite;
        Check(resources.Resolve(clippedPart).Source == clipped, "clipped resource uses exact sprite type");
        Check(resources.Resolve(Part("head")).Source == head, "plain resource cannot borrow clipped type");
        clipped.CreateBoxCollider = true;
        Reject(() => new BashelliskDeathResources(actor), "clipped resource creates collider");
        clipped.CreateBoxCollider = false;
        actor.gameObject.components.Remove(clipped);
        resources = new BashelliskDeathResources(actor);
        Reject(() => resources.Resolve(clippedPart), "unavailable");
        Reject(() => resources.Resolve(Part("unrelated")), "not declared");
        Reject(() => resources.Resolve(Part("head", 16)), "unavailable");
        var outside = Part("head"); outside.Sprite = 1;
        Reject(() => resources.Resolve(outside), "unavailable");
        head.Collection.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
        head.Collection.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.Box;
        Reject(() => resources.Resolve(Part("head")), "creates collider");
        head.Collection.spriteDefinitions[0].colliderType = tk2dSpriteDefinition.ColliderType.None;
        head.usesOverrideMaterial = true;
        Reject(() => resources.Resolve(Part("head", 16)), "material missing");
        head.renderer.sharedMaterial = new Material(new Shader());
        Check(resources.Resolve(Part("head", 16)).Source == head, "exact override");
        var second = Sprite("head"); second.Collection = head.Collection; second.usesOverrideMaterial = true;
        second.renderer.sharedMaterial = new Material(new Shader()); actor.gameObject.components.Add(second);
        resources = new BashelliskDeathResources(actor);
        Reject(() => resources.Resolve(Part("head", 16)), "ambiguous");
        second.renderer.sharedMaterial = head.renderer.sharedMaterial;
        Check(resources.Resolve(Part("head", 16)) != null, "equivalent material accepted");
        second.gameObject.layer = 3;
        Reject(() => resources.Resolve(Part("head", 16)), "ambiguous");
        second.Collection = new tk2dSpriteCollectionData { name = "head" };
        Reject(() => new BashelliskDeathResources(actor), "collection identity ambiguous");
        Reject(() => new BashelliskDeathResources(null), "prefab missing");
        Reject(() => new BashelliskDeathResources(new AIActor()), "controllers missing");
        Check(head.renderer.sharedMaterial != null && tailEffect.Collection.name == "tail-effect", "resources not mutated");
        // Native head death effect VFX_Ring_Explosion_001 carries the particle child
        // vfx_explosion_subsidiary_001 (ParticleSystem + ParticleSystemRenderer). The
        // resolver declares that exact authored root and exposes it by its key, so a
        // KindParticle part resolves to the effect prefab itself, not to a sprite.
        var effectRoot = Sprite("head");
        var particleChild = Particle("vfx_explosion_subsidiary_001");
        effectRoot.gameObject.components.Add(particleChild);
        var particleActor = new AIActor { gameObject = effectRoot.gameObject };
        particleActor.gameObject.components.Add(new BashelliskHeadController());
        particleActor.gameObject.components.Add(new BashelliskDeathController());
        var particleResources = new BashelliskDeathResources(particleActor);
        Check(particleResources.DeclaredParticles.Count == 1
            && object.ReferenceEquals(particleResources.DeclaredParticles[0], particleChild),
            "declared authored particle root");
        var particlePart = new BashelliskDeathWire.Part { Kind = BashelliskDeathWire.KindParticle,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001") };
        var particleResource = particleResources.Resolve(particlePart);
        Check(particleResource.IsParticle && object.ReferenceEquals(particleResource.ParticlePrefab, particleChild),
            "particle part resolves to exact prefab");
        // The particle key is namespaced: it can never be resolved as a sprite, and a
        // sprite part can never resolve to the particle prefab.
        Reject(() => particleResources.Resolve(new BashelliskDeathWire.Part {
            Kind = BashelliskDeathWire.KindSprite,
            Collection = BossChildrenWire.Key(BashelliskDeathWire.ParticleKeyPrefix + "vfx_explosion_subsidiary_001") }),
            "unavailable");
        // A particle root that is not a pure visual (carries a rigidbody) is refused.
        var gameplayParticle = Particle("gameplay_particle", new SpeculativeRigidbody());
        var gameplayRoot = Sprite("head");
        gameplayRoot.gameObject.components.Add(gameplayParticle);
        var gameplayActor = new AIActor { gameObject = gameplayRoot.gameObject };
        gameplayActor.gameObject.components.Add(new BashelliskHeadController());
        gameplayActor.gameObject.components.Add(new BashelliskDeathController());
        Reject(() => new BashelliskDeathResources(gameplayActor), "not a pure visual");
        // Purity is decided by component ownership, not by disabling colliders: a
        // collider-bearing particle node is refused outright, proving a disabled
        // collider would not have been enough.
        var colliderParticle = Particle("collider_particle", new Collider { enabled = false });
        var colliderRoot = Sprite("head");
        colliderRoot.gameObject.components.Add(colliderParticle);
        var colliderActor = new AIActor { gameObject = colliderRoot.gameObject };
        colliderActor.gameObject.components.Add(new BashelliskHeadController());
        colliderActor.gameObject.components.Add(new BashelliskDeathController());
        Reject(() => new BashelliskDeathResources(colliderActor), "not a pure visual");
        // API-compat: a ParticleSystemRenderer with no sibling ParticleSystem is not a
        // legal effect node, and is refused by name (a bare renderer is neither the
        // sprite path nor the particle path).
        var bareRenderer = new GameObject();
        bareRenderer.name = "bare_renderer";
        bareRenderer.components.Add(new ParticleSystemRenderer { gameObject = bareRenderer });
        var bareRoot = Sprite("head");
        bareRoot.gameObject.components.Add(bareRenderer);
        var bareActor = new AIActor { gameObject = bareRoot.gameObject };
        bareActor.gameObject.components.Add(new BashelliskHeadController());
        bareActor.gameObject.components.Add(new BashelliskDeathController());
        Reject(() => new BashelliskDeathResources(bareActor), "particle renderer without a particle system");
        // API-compat: the node the shipped bundles actually contain is exactly
        // [Transform, ParticleSystem, ParticleSystemRenderer, MonoBehaviour ParticleKiller].
        // A node that additionally carries an un-allowlisted MonoBehaviour (e.g. an
        // unreviewed gameplay script) is refused as 'not a pure visual' - proving the
        // allowlist is component-ownership based, not a ParticleSystemRenderer type test.
        var unlisted = Particle("unlisted_particle", new UnlistedBehaviour());
        var unlistedRoot = Sprite("head");
        unlistedRoot.gameObject.components.Add(unlisted);
        var unlistedActor = new AIActor { gameObject = unlistedRoot.gameObject };
        unlistedActor.gameObject.components.Add(new BashelliskHeadController());
        unlistedActor.gameObject.components.Add(new BashelliskDeathController());
        Reject(() => new BashelliskDeathResources(unlistedActor), "not a pure visual");
        Console.WriteLine("BASHELLISK-RESOURCES PASS checks=" + checks + " nativeUnityExecution=False");
    }
}
