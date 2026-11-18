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
        public void SetActive(bool value) { activeSelf = value; }
        public GameObject() { transform.gameObject = this; }
        public GameObject(string name) : this() { this.name = name; created.Add(this); }
        public int layer;
        public List<object> components = new List<object>();
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool inactive)
        {
            var found = new List<T>(); Collect(found); return found.ToArray();
        }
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
        public T AddComponent<T>() where T : Component, new()
        { var c = new T(); c.gameObject = this; components.Add(c); return c; }
        public void AddChild(GameObject child) { components.Add(child); child.transform.parent = transform; }
    }
    public class Object
    {
        public static void Destroy(GameObject go) { go.destroyed = true; }
        public static void Destroy(Component component) { if (component != null && component.gameObject != null) component.gameObject.components.Remove(component); }
        public static void DestroyImmediate(Component component) { if (component != null && component.gameObject != null) component.gameObject.components.Remove(component); }
        public static GameObject Instantiate(GameObject prefab) { var go = new GameObject(prefab.name); go.components.AddRange(prefab.components); return go; }
        public static GameObject Instantiate(GameObject prefab, Transform parent)
        {
            var go = new GameObject(prefab.name);
            foreach (object component in prefab.components) go.components.Add(component);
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
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion(); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Transform : Component
    {
        public Vector3 position, localScale, localPosition;
        public Vector3 lossyScale { get { return localScale; } }
        public Vector3 eulerAngles;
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
    public class Renderer : Component { public object sharedMaterial; public bool enabled = true; public int sortingOrder; }
    public class MeshRenderer : Renderer { }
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
        { calls.Add("simulate:" + age + ":" + restart + ":seed=" + randomSeed); time = restart ? age : time + age; }
        public void Play() { calls.Add("play"); }
        public void Pause() { calls.Add("pause"); }
        public void Pause(bool withChildren) { calls.Add("pause"); }
        public void Stop(bool withChildren) { calls.Add("stop"); }
        public void Clear(bool withChildren) { calls.Add("clear"); }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class Material { public string name; }
    public class SpeculativeRigidbody : MonoBehaviour { }
    public class ParticleKiller : MonoBehaviour { }
    public class Collider : Component { public bool enabled = true; }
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
public class tk2dBaseSprite : Component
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
    { var s = new tk2dSprite(); s.gameObject = go; s.Collection = collection; s.spriteId = spriteId; go.components.Add(s); return s; }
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
public class DraGunIntroDoer : Component { public tk2dSpriteAnimator introDummy; }
public class DraGunController : Component
{
    public bool isAdvanced, SpotlightEnabled;
    public GameObject SpotlightSprite;
    public Material SpotlightMaterial;
    private AdditionalBraveLight m_spotlight;
}
public class AdditionalBraveLight : Component { }
public class DraGunDeathController : Component { public List<GameObject> explosionVfx = new List<GameObject>(); }
public class DraGunThirdEyeController : Component { public List<ParticleSystem> particleSystems = new List<ParticleSystem>(); }
public class VFXPool
{
    public VFXComplex[] effects;
    public List<GameObject> spawned = new List<GameObject>();
    public void ForEach(Action<GameObject> action) { foreach (var instance in spawned) action(instance); }
}
public class VFXComplex { public VFXObject[] effects; }
public class VFXObject { public GameObject effect; }

public static class DragunIntroResourcesTests
{
    static int checks;
    static void Check(bool value, string name) { checks++; if (!value) throw new Exception(name); }
    static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException error) { Check(error.Message.Contains(message), message); return; }
        throw new Exception("Expected " + message);
    }
    static tk2dSprite Sprite(string collectionName, int spriteId = 0)
    {
        var defs = new tk2dSpriteDefinition[512];
        for (int i = 0; i < defs.Length; i++) defs[i] = new tk2dSpriteDefinition();
        var sprite = new tk2dSprite { gameObject = new GameObject(),
            Collection = new tk2dSpriteCollectionData { name = collectionName, spriteDefinitions = defs }, spriteId = spriteId };
        sprite.gameObject.components.Add(sprite);
        sprite.renderer.gameObject = sprite.gameObject;
        sprite.gameObject.components.Add(sprite.renderer);
        return sprite;
    }
    static VFXPool Pool(tk2dSprite sprite)
    { return new VFXPool { effects = new[] { new VFXComplex { effects = new[] { new VFXObject { effect = sprite.gameObject } } } } }; }
    static AIActor Prefab(tk2dSprite body)
    {
        var actor = new AIActor { gameObject = body.gameObject };
        actor.gameObject.components.Add(new DraGunIntroDoer());
        actor.gameObject.components.Add(new AIAnimator());
        return actor;
    }
    static DragunIntroWire.Part Part(string collectionName, byte flags = 0, ushort sprite = 0, int layer = -1)
    {
        DragunIntroWire.Part part = new DragunIntroWire.Part {
            Collection = BossChildrenWire.Key(collectionName), Flags = flags, Sprite = sprite };
        if (layer >= 0) part.Layer = (byte)layer;
        return part;
    }
    public static void Main()
    {
        try { Run(); }
        catch (Exception error) { Console.WriteLine("FAIL " + error.Message); Environment.Exit(1); }
    }
    static void Run()
    {
        // Admission requires the native Dragun controllers.
        Reject(delegate { new DragunIntroResources(null); }, "Dragun prefab missing");
        var bare = new AIActor { gameObject = new GameObject() };
        Reject(delegate { new DragunIntroResources(bare); }, "Dragun native controllers missing");

        // Static B6 body children are not resources for this transient lane.
        var body = Sprite("Boss_DraGun_Collection", 3);
        var actor = Prefab(body);
        var resources = new DragunIntroResources(actor);
        Reject(delegate { resources.Resolve(Part("Boss_DraGun_Collection", 0, 3)); }, "Dragun resource not declared");
        var effect = Sprite("Effect_Collection", 3);
        actor.GetComponent<AIAnimator>().OtherVFX.Add(new NamedVFXPool { vfxPool = Pool(effect) });
        resources = new DragunIntroResources(actor);
        var resolved = resources.Resolve(Part("Effect_Collection", 0, 3));
        Check(resolved != null && resolved.Collection.name == "Effect_Collection", "authored pool effect resolves");
        // An undeclared collection fails closed.
        Reject(delegate { resources.Resolve(Part("Unknown_Collection")); }, "Dragun resource not declared");
        // A spriteId outside the declared collection fails closed.
        Reject(delegate { resources.Resolve(Part("Effect_Collection", 0, 999)); }, "Dragun sprite resource unavailable");

        // Two authored sprites sharing a collection name but backed by different
        // collection instances are an ambiguous identity and are refused.
        var clash = Sprite("Effect_Collection", 1);
        effect.gameObject.AddChild(clash.gameObject);
        Reject(delegate { new DragunIntroResources(actor); }, "Dragun collection identity ambiguous");
        effect.gameObject.components.Remove(clash.gameObject);

        // The intro hand-poof is reachable from AIAnimator.OtherVFX and resolves by
        // (collection, sprite) even though it is instantiated at runtime, because the
        // authored pool admits that collection's frame.
        var poof = Sprite("VFX_Enemy_Collection", 442);
        var animator = actor.GetComponent<AIAnimator>();
        animator.OtherVFX.Add(new NamedVFXPool { name = "IntroHandPoofLeft", vfxPool = Pool(poof) });
        resources = new DragunIntroResources(actor);
        var poofResolved = resources.Resolve(Part("VFX_Enemy_Collection", 0, 442));
        Check(poofResolved != null && poofResolved.Collection.name == "VFX_Enemy_Collection",
            "intro hand-poof reachable via AIAnimator.OtherVFX");

        // #318/room-customAmbient: one collection holding two authored effects that differ ONLY in
        // layer is no longer "ambiguous" once the frame carries the host's layer - the client picks
        // exactly the object that was sampled. Without a layer on the record the old refusal stays.
        var glock = Sprite("VFX_Enemy_Collection", 442);
        // Same collection *instance* (a second instance is refused as an ambiguous identity), same
        // spriteId, only the layer differs - exactly the shape VFX_Enemy_Collection ships with.
        glock.Collection = poof.Collection;
        glock.gameObject.layer = 22;
        animator.OtherVFX.Add(new NamedVFXPool { name = "GlockFront", vfxPool = Pool(glock) });
        resources = new DragunIntroResources(actor);
        Reject(delegate { resources.Resolve(Part("VFX_Enemy_Collection", 0, 442)); },
            "Dragun material or layer ambiguous");
        var layeredPoof = resources.Resolve(Part("VFX_Enemy_Collection", 0, 442, 0));
        Check(layeredPoof != null && object.ReferenceEquals(layeredPoof.Source, poof),
            "layer selects the sampled effect out of a shared collection");
        var layeredGlock = resources.Resolve(Part("VFX_Enemy_Collection", 0, 442, 22));
        Check(layeredGlock != null && object.ReferenceEquals(layeredGlock.Source, glock),
            "layer selects the other effect in the same collection and spriteId");
        Reject(delegate { resources.Resolve(Part("VFX_Enemy_Collection", 0, 442, 7)); },
            "Dragun resource layer not declared");

        // Death pools and static body are outside this lane's ownership.
        var death = Sprite("VFX_Death_Collection", 1);
        actor.gameObject.components.Add(new DraGunDeathController { explosionVfx = { death.gameObject } });
        var container = new GameObject("wrapper");
        container.name = "wrapper";
        Reject(delegate { new DragunIntroResources(actor).Resolve(Part("VFX_Death_Collection", 0, 1)); },
            "Dragun resource not declared");

        // ThirdEye particle roots are admitted by exact authored object identity and
        // resolve only through the particle kind.
        var eyeGo = new GameObject("ThirdEye");
        eyeGo.components.Add(new ParticleSystem { gameObject = eyeGo });
        eyeGo.components.Add(new ParticleSystemRenderer { gameObject = eyeGo, sortingOrder = 4 });
        body.gameObject.AddChild(eyeGo);
        var eye = actor.gameObject.AddComponent<DraGunThirdEyeController>();
        eye.particleSystems.Add(eyeGo.GetComponent<ParticleSystem>());
        resources = new DragunIntroResources(actor);
        Check(resources.DeclaredParticles.Any(p => object.ReferenceEquals(p, eyeGo)), "third-eye declared");
        var particlePart = new DragunIntroWire.Part { Kind = DragunIntroWire.KindParticle,
            Collection = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + "ThirdEye"), Sprite = 0 };
        var particleResolved = resources.Resolve(particlePart);
        Check(particleResolved != null && particleResolved.IsParticle
            && object.ReferenceEquals(particleResolved.ParticlePrefab, eyeGo), "third-eye particle resolves");
        Check(resources.LiveRoots().Count == 1 && resources.LiveRoots()[0] == eyeGo,
            "unspawned pool prefabs excluded from live roots");
        var poolParticle = new GameObject("pool_particle");
        poolParticle.AddComponent<ParticleSystem>();
        poolParticle.AddComponent<ParticleSystemRenderer>();
        var particlePool = new VFXPool { effects = new[] { new VFXComplex {
            effects = new[] { new VFXObject { effect = poolParticle } } } } };
        animator.OtherVFX.Add(new NamedVFXPool { vfxPool = particlePool });
        resources = new DragunIntroResources(actor);
        Check(resources.DeclaredParticles.Contains(poolParticle) && !resources.LiveRoots().Contains(poolParticle),
            "declared particle prefab is not a live particle");
        var spawned = new GameObject("runtime_pool_instance");
        particlePool.spawned.Add(spawned);
        Check(resources.LiveRoots().Contains(spawned), "live roots use native pool instance references");
        // A particle key cannot be resolved as a sprite part: the particle resource
        // carries no tk2d sprite collection, so the sprite branch fails closed.
        Reject(delegate {
            resources.Resolve(new DragunIntroWire.Part { Collection = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + "ThirdEye") });
        }, "Dragun sprite resource unavailable");

        // A particle prefab must be a pure visual: an unlisted gameplay behaviour makes
        // the whole admission fail rather than silently carry gameplay.
        var unsafeGo = new GameObject("Unsafe");
        unsafeGo.components.Add(new ParticleSystem { gameObject = unsafeGo });
        unsafeGo.components.Add(new ParticleSystemRenderer { gameObject = unsafeGo });
        unsafeGo.components.Add(new SpeculativeRigidbody { gameObject = unsafeGo });
        body.gameObject.AddChild(unsafeGo);
        eye.particleSystems.Add(unsafeGo.GetComponent<ParticleSystem>());
        Reject(delegate { new DragunIntroResources(actor); }, "Dragun particle effect is not a pure visual");
        body.gameObject.components.Remove(unsafeGo);
        eye.particleSystems.Remove(unsafeGo.GetComponent<ParticleSystem>());

        Console.WriteLine("DRAGUN-INTRO-RESOURCES PASS checks=" + checks + " nativeNetworkExecution=False");
    }
}
