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
        public static void Destroy(Material material) { material.destroyed = true; }
        public static void DestroyImmediate(Component c) { if (c != null && c.gameObject != null) c.gameObject.components.Remove(c); }
        public static GameObject Instantiate(GameObject prefab)
        {
            var go = new GameObject(prefab.name); go.layer= prefab.layer;
            foreach (var source in prefab.components.OfType<tk2dSprite>())
            {
                var sprite = tk2dSprite.AddComponent(go, source.Collection, source.spriteId);
                sprite.color=source.color; sprite.scale=source.scale; sprite.HeightOffGround=source.HeightOffGround;
            }
            return go;
        }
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
        public Vector3(float x, float y) : this(x,y,0) { }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { x = x, y = y, z = z }; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
        public static Vector3 operator +(Vector3 first, Vector2 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z); }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public float ToAngle() { return (float)Math.Atan2(y, x); }
        public Vector3 ToVector3ZisY() { return new Vector3(x, y, y); }
        public static Vector2 SmoothDamp(Vector2 current, Vector2 target, ref Vector2 velocity, float smoothTime, float speed, float delta) { return target; }
    }
    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float x, float y, float z, float w) { this.x=x; this.y=y; this.z=z; this.w=w; }
    }
    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static float Lerp(float first, float second, float fraction) { return first + (second - first) * Clamp01(fraction); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color32(Color color) { return new Color32((byte)Math.Round(color.r*255),(byte)Math.Round(color.g*255),(byte)Math.Round(color.b*255),(byte)Math.Round(color.a*255)); }
        public static implicit operator Color(Color32 color) { return new Color(color.r/255f,color.g/255f,color.b/255f,color.a/255f); }
    }
    public class Transform : Component
    {
        public Vector3 localScale = new Vector3(1,1,1), localPosition, eulerAngles;
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.position + localPosition; }
            set { var origin = parent == null ? Vector3.zero : parent.position; localPosition = new Vector3(value.x-origin.x,value.y-origin.y,value.z-origin.z); }
        }
        public Vector3 lossyScale { get { return parent == null ? localScale : new Vector3(localScale.x*parent.lossyScale.x,localScale.y*parent.lossyScale.y,localScale.z*parent.lossyScale.z); } }
        public Quaternion rotation, localRotation;
        private Transform currentParent;
        public Transform parent
        {
            get { return currentParent; }
            set
            {
                if (currentParent != null) currentParent.gameObject.components.Remove(gameObject);
                currentParent = value;
                if (value != null && !value.gameObject.components.Contains(gameObject)) value.gameObject.components.Add(gameObject);
            }
        }
    }
    public class Component
    {
        public AIActor aiActor;
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class Renderer : Component { public Material sharedMaterial; public bool enabled = true; public int sortingOrder; public string name { get { return gameObject == null ? "" : gameObject.name; } } }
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
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public Color(float r, float g, float b) : this(r, g, b, 1f) { }
        public static Color white { get { return new Color(1f, 1f, 1f, 1f); } }
    }
    public static class RenderSettings { public static Color ambientLight; }
    // Only the fade surface the Dragun near-death lane touches: the material plus the
    // colour it stores, mirroring Pixelator.FadeMaterial/FadeColor.
    public class Texture { }
    public class Shader { }
    public class Material
    {
        public bool destroyed;
        public string name;
        public Material() { }
        public Material(Material source) { name = source.name; shader = source.shader; CopyPropertiesFromMaterial(source); }
        public Dictionary<string, Vector4> vectors = new Dictionary<string, Vector4>();
        public Vector4 GetVector(string name) { return vectors[name]; }
        public void SetVector(string name, Vector4 value) { vectors[name] = value; }
        public void CopyPropertiesFromMaterial(Material source)
        { mainTexture = source.mainTexture; colors = new Dictionary<string, Color>(source.colors); vectors = new Dictionary<string, Vector4>(source.vectors); }
        public Texture mainTexture;
        public Shader shader;
        public Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public Color GetColor(string name) { Color value; return colors.TryGetValue(name, out value) ? value : new Color(0f, 0f, 0f, 0f); }
        public void SetColor(string name, Color value) { colors[name] = value; }
    }
    public class MonoBehaviour : Component { public bool enabled = true; }
    public class SpeculativeRigidbody : MonoBehaviour { }
    public class ParticleKiller : MonoBehaviour { }
}
public class tk2dSpriteDefinition
{
    public Material materialInst;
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
    public tk2dSpriteDefinition CurrentSprite { get { return Collection.spriteDefinitions[spriteId]; } }
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public Renderer renderer = new Renderer();
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool usesOverrideMaterial
    {
        get { return OverrideMaterialMode != SpriteMaterialOverrideMode.NONE; }
        set { if (!value) OverrideMaterialMode = SpriteMaterialOverrideMode.NONE;
            else if (OverrideMaterialMode == SpriteMaterialOverrideMode.NONE) OverrideMaterialMode = SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE; }
    }
    public bool FlipX, FlipY, ignoresTiltworldDepth;
    private bool perpendicular;
    public int builds;
    public Quaternion builtRotation;
    public Vector3 builtScale;
    public bool IsPerpendicular { get { return perpendicular; } set { perpendicular = value; builds++; builtRotation = transform.rotation; builtScale = transform.lossyScale; } }
    public float HeightOffGround;
    public Color32 color;
    public Vector3 scale;
    public int SortingOrder;
    public void ForceUpdateMaterial()
    {
        Material atlas = CurrentSprite.materialInst;
        renderer.sharedMaterial = atlas;
    }
}
public class tk2dSprite : tk2dBaseSprite
{
    public static tk2dSprite AddComponent(GameObject go, tk2dSpriteCollectionData collection, int spriteId)
    { var s = new tk2dSprite(); s.gameObject = go; s.Collection = collection; s.spriteId = spriteId; go.components.Add(s); s.renderer.gameObject = go; go.components.Add(s.renderer); return s; }
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    {
        bool changed = Collection != collection || spriteId != id;
        Collection = collection; spriteId = id;
        if (!changed) return;
        if (OverrideMaterialMode == SpriteMaterialOverrideMode.NONE || renderer.sharedMaterial == null) ForceUpdateMaterial();
        else if (OverrideMaterialMode == SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE && renderer.sharedMaterial != CurrentSprite.materialInst)
            renderer.sharedMaterial.mainTexture = CurrentSprite.materialInst.mainTexture;
    }
    public void UpdateZDepthAttached(float z, float y, bool perpendicular) { }
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator { public tk2dSpriteAnimation Library; }
public class NamedVFXPool { public string name; public VFXPool vfxPool; public Transform anchorTransform; }
public class AIAnimator : Component { public List<NamedVFXPool> OtherVFX = new List<NamedVFXPool>(); }
public partial class AIActor : Component { public string EnemyGuid; public Dungeonator.RoomHandler ParentRoom; public TargetBody TargetRigidbody; }
public class TargetBody { public static implicit operator bool(TargetBody value) { return value != null; } public Vector2 GetUnitCenter(ColliderType type) { return new Vector2(20, 12); } }
public enum ColliderType { HitBox }
public static class BraveTime { public static float DeltaTime = 1f/60; }
public static class GameManager { public static LightingOptions Options = new LightingOptions(); public class LightingOptions { public int LightingQuality=1; } }
public partial class SpotlightAttackInput { public DraGunController controller; public AIActor BulletBank; public int Tick; private object Wait(int ticks) { return ticks; } }
public class DraGunIntroDoer : Component { }
public partial class DraGunController : Component
{
    public bool IsNearDeath, IsTransitioning, isAdvanced, SpotlightEnabled;
    public Vector2 SpotlightPos, SpotlightVelocity;
    public float SpotlightSpeed, SpotlightSmoothTime, SpotlightRadius=3f, SpotlightShrink;
    public GameObject SpotlightSprite, headShootPoint;
    public Material SpotlightMaterial;
    private AdditionalBraveLight m_spotlight;
    private GameObject m_spotlightSprite;
    private float m_elapsedSpotlight;
}
public class AdditionalBraveLight : Component
{
    public float LightIntensity, LightRadius;
    public Color LightColor;
    public Material CustomLightMaterial;
    public bool UsesCustomMaterial;
    public static implicit operator bool(AdditionalBraveLight value) { return value != null; }
    public void Initialize() { if (!Pixelator.Instance.AdditionalBraveLights.Contains(this)) Pixelator.Instance.AdditionalBraveLights.Add(this); }
}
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

// Native singleton the near-death lane reads/writes (#92 G1). HasInstance/FadeMaterial are
// the exact liveness gates the product code uses.
public class Pixelator
{
    public List<AdditionalBraveLight> AdditionalBraveLights = new List<AdditionalBraveLight>();
    public static Pixelator m_instance = new Pixelator();
    public float fade = 1f;
    public Material fadeMaterial = new Material();
    public static Pixelator Instance
    {
        get { return m_instance; }
        set { m_instance = value; }
    }
    public static bool HasInstance { get { return m_instance != null; } }
    public Material FadeMaterial { get { return fadeMaterial; } }
    public Color FadeColor
    {
        get { return fadeMaterial.GetColor("_FadeColor"); }
        set { fadeMaterial.SetColor("_FadeColor", value); }
    }
}

namespace Dungeonator
{
    public class RoomHandler { public CellArea area; }
    public class CellArea { public RuntimePrototypeRoomData runtimePrototypeData; public bool IsProceduralRoom; }
}
// The real `RuntimePrototypeRoomData` lives in the GLOBAL namespace (decompiled/RuntimePrototypeRoomData.cs:4),
// not in Dungeonator. Keep the stub where the product type actually is, or the sliced source binds to a
// namespace that does not exist in the game assembly.
public class RuntimePrototypeRoomData
{
    public bool usesCustomAmbient;
    // #318/room-customAmbient: the client mirrors the host's authored ambient into its own prototype
    // so the native HandleCurrentRoomExtraData keeps lerping from this end.
    public UnityEngine.Color customAmbient;
}

public static class DragunIntroSamplerVisualTests
{
    static int checks;
    static int spotlightFailures;
    static void SpotlightCheck(bool value, string name)
    {
        checks++;
        if (!value) { spotlightFailures++; Console.WriteLine("FAIL " + name); }
    }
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
    static VFXPool Rooted(GameObject root)
    {
        return new VFXPool { effects = new[] { new VFXComplex {
            effects = new[] { new VFXObject { effect = root } } } } };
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
    static void Spotlight()
    {
        var actor = Prefab();
        actor.TargetRigidbody = new TargetBody();
        var controller = actor.gameObject.AddComponent<DraGunController>();
        controller.isAdvanced = true;
        controller.aiActor = actor;
        controller.headShootPoint = new GameObject("headShootPoint");
        controller.headShootPoint.transform.position = new Vector3(3, 9, 9);
        controller.SpotlightMaterial = new Material { name = "GBuffer_Custom_DragunSpotlight" };
        controller.SpotlightSprite = new GameObject("VFX_AdvancedDraGun_SpotLightSprite");
        controller.SpotlightSprite.layer = 22;
        var source = Sprite(controller.SpotlightSprite, "Dolphin_Enemy_Projectiles", 108);
        source.color = new Color32(255,255,255,255);
        var resources = new DragunIntroResources(actor);
        var sampler = new DragunIntroSampler(resources.DeclaredParticles);
        var visual = new DragunIntroVisual(15, resources);
        var assembler = new DragunIntroWire.Assembler(15);
        var input = new SpotlightAttackInput { controller = controller, BulletBank = actor };
        var attack = input.Activate();
        attack.MoveNext();
        SpotlightCheck((int)attack.Current == 30 && !controller.SpotlightEnabled, "spotlight remains absent before native tick30");
        attack.MoveNext();
        input.Tick = 30;
        var shrink = input.Shrink();
        shrink.MoveNext();
        input.Tick = 34;
        shrink.MoveNext();
        controller.UpdateSpotlight();
        var hostLight = GameObject.created.Last(go => go.name == "dragunSpotlight").GetComponent<AdditionalBraveLight>();
        var frame = sampler.Sample(15, resources.LiveRoots(), false);
        SpotlightCheck(frame.Parts.Length == 2, "native tick30 sprite and light enter declared capture");
        var encoded = DragunIntroWire.Encode(frame, WireProtocol.Revision);
        visual.Apply(assembler.Accept(encoded[0], WireProtocol.Revision));
        var light = GameObject.created.Where(go => go.name.StartsWith("EtgmDragunSpotlight_15_") && !go.destroyed).Select(go => go.GetComponent<AdditionalBraveLight>()).FirstOrDefault();
        var drawn = GameObject.created.Where(go => go.name.StartsWith("EtgmDragunIntroSprite_15_") && !go.destroyed).Select(go => go.GetComponent<tk2dSprite>()).FirstOrDefault();
        SpotlightCheck(drawn != null && drawn.spriteId == 108 && drawn.gameObject.layer == 22 && drawn.transform.localScale.x == 4f/9f, "authored circle layer and native shrink replay");
        SpotlightCheck(light != null && light.transform.position.x == 20 && light.transform.position.y == 12 && light.transform.position.z == 12
            && light.LightIntensity == hostLight.LightIntensity && light.LightRadius == 7.25f, "actual tracked light position intensity and radius replay");
        SpotlightCheck(light != null && !ReferenceEquals(light.CustomLightMaterial, controller.SpotlightMaterial)
            && light.CustomLightMaterial.GetVector("_LightOrigin").x == 3 && Pixelator.Instance.AdditionalBraveLights.Contains(light), "owned material and Pixelator registration");
        controller.headShootPoint.transform.position = new Vector3(7,10,10);
        input.Tick = 38;
        shrink.MoveNext();
        GameManager.Options.LightingQuality = 0;
        controller.UpdateSpotlight();
        frame = sampler.Sample(15, resources.LiveRoots(), false);
        visual.Apply(assembler.Accept(DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision));
        SpotlightCheck(light != null && light.LightIntensity == hostLight.LightIntensity && light.CustomLightMaterial.GetVector("_LightOrigin").x == 7
            && drawn.transform.localScale.x == 8f/9f, "movement low-quality ramp and shrink update");
        SpotlightCheck(assembler.Accept(encoded[0], WireProtocol.Revision) == null, "stale spotlight cannot overwrite newer sample");
        input.Tick = 479;
        shrink.MoveNext();
        controller.UpdateSpotlight();
        frame = sampler.Sample(15, resources.LiveRoots(), false);
        visual.Apply(assembler.Accept(DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision));
        SpotlightCheck(drawn != null && drawn.transform.localScale.x == 0 && light != null && light.LightIntensity > 0,
            "native last tick zeroes circle while retaining light contribution");
        controller.SpotlightEnabled = false;
        frame = sampler.Sample(15, resources.LiveRoots(), false);
        SpotlightCheck(hostLight.gameObject.activeSelf && frame.Parts.Length == 2,
            "attack flag ends before native Update but active sprite and light remain sampled");
        visual.Apply(assembler.Accept(DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision));
        SpotlightCheck(!light.gameObject.destroyed && !drawn.gameObject.destroyed,
            "client retains active contributions until the native light root deactivates");
        controller.UpdateSpotlight();
        frame = sampler.Sample(15, resources.LiveRoots(), false);
        visual.Apply(assembler.Accept(DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision));
        SpotlightCheck(light != null && light.gameObject.destroyed && light.CustomLightMaterial.destroyed && drawn.gameObject.destroyed
            && !hostLight.gameObject.destroyed && !hostLight.gameObject.activeSelf, "off destroys only client contribution");
        controller.SpotlightEnabled = true;
        controller.UpdateSpotlight();
        frame = sampler.Sample(15, resources.LiveRoots(), false);
        visual.Apply(assembler.Accept(DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision));
        var next = GameObject.created.Where(go => go.name.StartsWith("EtgmDragunSpotlight_15_") && !go.destroyed).Select(go => go.GetComponent<AdditionalBraveLight>()).FirstOrDefault();
        SpotlightCheck(next != null && next != light && next.LightIntensity == hostLight.LightIntensity, "next attack recreates spotlight with reset ramp");
        visual.Dispose();
        SpotlightCheck(next != null && next.gameObject.destroyed && !controller.SpotlightMaterial.destroyed && !hostLight.gameObject.destroyed, "retirement releases client contribution only");
        var ordinary = Prefab();
        ordinary.gameObject.AddComponent<DraGunController>();
        SpotlightCheck(new DragunIntroResources(ordinary).LiveRoots().Count == 0, "ordinary Dragun null spotlight resources remain valid");
        GameManager.Options.LightingQuality = 1;
    }
    public static void Main()
    {
        try { Spotlight(); Run(); Console.WriteLine("SPOTLIGHT failures=" + spotlightFailures); if (spotlightFailures > 0) Environment.Exit(1); }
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
        int builds = drawn.builds;
        poofFrame.Sequence++;
        visual.Apply(poofFrame);
        Check(drawn.builds == builds, "stable poof skips native rebuild");
        poofFrame.Sequence++;
        poofFrame.Parts[0].Angle = 41f;
        visual.Apply(poofFrame);
        Check(drawn.builds == ++builds && drawn.builtRotation.z == 41f, "poof builds using this frame rotation");
        poofFrame.Sequence++;
        poofFrame.Parts[0].ScaleY = -3f;
        visual.Apply(poofFrame);
        Check(drawn.builds == ++builds && drawn.builtScale.y == -3f, "poof builds using this frame scale");
        drawn.CurrentSprite.materialInst = new Material();
        poofFrame.Sequence++;
        visual.Apply(poofFrame);
        Check(drawn.builds == builds && drawn.renderer.sharedMaterial == drawn.CurrentSprite.materialInst, "changed atlas material bound without rebuild");
        drawn.CurrentSprite.materialInst.mainTexture = new Texture();
        poofFrame.Sequence++;
        visual.Apply(poofFrame);
        Check(drawn.builds == builds && drawn.renderer.sharedMaterial.mainTexture == drawn.CurrentSprite.materialInst.mainTexture, "changed bound texture visible without rebuild");
        poofFrame.Sequence++;
        visual.Apply(poofFrame);
        Check(drawn.builds == builds, "stable atlas skips native rebuild");
        // Disposal is idempotent.
        visual.Dispose();
        visual.Dispose();
        OverrideOwnership();
        LayerSelection();
        ParticleRoundtrip();
        ScreenWindow();

        Console.WriteLine("DRAGUN-INTRO-SAMPLER-VISUAL PASS checks=" + checks + " nativeNetworkExecution=False");
    }

    static void OverrideOwnership()
    {
        var actor = Prefab();
        var root = new GameObject("override-poof");
        var source = Sprite(root, "OverridePoof_Collection", 10);
        source.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE;
        var authoredTexture = new Texture();
        var authored = new Material { mainTexture = authoredTexture, shader = new Shader() };
        authored.SetColor("_Color", new Color(.2f, .3f, .4f, .5f));
        source.renderer.sharedMaterial = authored;
        source.Collection.spriteDefinitions[10].materialInst = new Material { mainTexture = new Texture() };
        source.Collection.spriteDefinitions[11].materialInst = new Material { mainTexture = new Texture() };
        actor.gameObject.GetComponent<AIAnimator>().OtherVFX.Add(new NamedVFXPool { name = "override-poof", vfxPool = Rooted(root) });
        var visual = new DragunIntroVisual(81, new DragunIntroResources(actor));
        var frame = new DragunIntroWire.Frame { Enemy = 81, Sequence = 1, Parts = new[] {
            new DragunIntroWire.Part { Id = 1, Kind = DragunIntroWire.KindSprite,
                Collection = BossChildrenWire.Key(source.Collection.name), Sprite = 10, Flags = 17 },
            new DragunIntroWire.Part { Id = 2, Kind = DragunIntroWire.KindSprite,
                Collection = BossChildrenWire.Key(source.Collection.name), Sprite = 11, Flags = 17 } } };
        visual.Apply(frame);
        var first = GameObject.created.FindLast(item => item.name == "EtgmDragunIntroSprite_81_1").GetComponent<tk2dSprite>();
        var second = GameObject.created.FindLast(item => item.name == "EtgmDragunIntroSprite_81_2").GetComponent<tk2dSprite>();
        Material firstOwned = first.renderer.sharedMaterial, secondOwned = second.renderer.sharedMaterial;
        Check(authored.mainTexture == authoredTexture, "override source texture remains borrowed and unchanged");
        Check(firstOwned != authored && secondOwned != authored && firstOwned != secondOwned, "same resource instances own distinct override materials");
        Check(firstOwned.mainTexture == source.Collection.spriteDefinitions[10].materialInst.mainTexture
            && secondOwned.mainTexture == source.Collection.spriteDefinitions[11].materialInst.mainTexture, "same resource instances keep their own native SIMPLE atlas");
        Check(firstOwned.shader == authored.shader && firstOwned.GetColor("_Color").a == .5f, "override shader and properties copied");
        int builds = first.builds;
        frame.Sequence++;
        visual.Apply(frame);
        Check(first.renderer.sharedMaterial == firstOwned && second.renderer.sharedMaterial == secondOwned && first.builds == builds, "stable override does not allocate material or build mesh");
        source.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
        frame.Sequence++;
        visual.Apply(frame);
        Check(first.OverrideMaterialMode == source.OverrideMaterialMode && firstOwned.mainTexture == authoredTexture
            && secondOwned.mainTexture == authoredTexture, "COMPLEX keeps authored texture instead of atlas");
        authored.mainTexture = new Texture();
        authored.SetColor("_Color", new Color(.1f, .2f, .3f, .7f));
        frame.Sequence++;
        visual.Apply(frame);
        Check(firstOwned.mainTexture == authored.mainTexture && secondOwned.mainTexture == authored.mainTexture
            && firstOwned.GetColor("_Color").a == .7f && first.builds == builds, "COMPLEX in-place properties visible without mesh rebuild");
        var replacement = new Material { mainTexture = new Texture(), shader = new Shader() };
        source.renderer.sharedMaterial = replacement;
        frame.Sequence++;
        visual.Apply(frame);
        Check(firstOwned.destroyed && secondOwned.destroyed && !authored.destroyed, "source replacement retires only owned materials");
        firstOwned = first.renderer.sharedMaterial; secondOwned = second.renderer.sharedMaterial;
        source.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.NONE;
        frame.Parts[0].Flags = frame.Parts[1].Flags = 1;
        frame.Sequence++;
        visual.Apply(frame);
        Check(firstOwned.destroyed && secondOwned.destroyed && !replacement.destroyed
            && first.renderer.sharedMaterial == first.CurrentSprite.materialInst, "NONE restores native atlas and retires owned overrides");
        source.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
        frame.Parts[0].Flags = frame.Parts[1].Flags = 17;
        frame.Sequence++;
        visual.Apply(frame);
        firstOwned = first.renderer.sharedMaterial; secondOwned = second.renderer.sharedMaterial;
        frame.Parts = new[] { frame.Parts[1] };
        frame.Sequence++;
        visual.Apply(frame);
        Check(firstOwned.destroyed && !secondOwned.destroyed && !replacement.destroyed, "pruning retires only absent instance owned material");
        visual.Dispose();
        Check(secondOwned.destroyed && !replacement.destroyed && !authored.destroyed, "dispose preserves all borrowed source materials");
    }

    // #92 G1: the native near-death screen state (white flash + crackton ambient) has no
    // other lane. It must ride the existing 0xBB records, appear only inside the window, and
    // leave the client's own light exactly as it found it.
    static void ScreenWindow()
    {
        var actor = Prefab();
        var controller = actor.gameObject.AddComponent<DraGunController>();
        var resources = new DragunIntroResources(actor);
        var sampler = new DragunIntroSampler(resources.DeclaredParticles);
        RenderSettings.ambientLight = new Color(.9f, .9f, .9f, 1f);
        Pixelator.Instance.fade = .4f;
        Pixelator.Instance.FadeColor = Color.white;
        Check(sampler.SampleScreen(actor) == null, "screen records exist only inside the near-death window");
        controller.IsNearDeath = true;
        var screen = sampler.SampleScreen(actor);
        Check(screen != null && screen.Length == 2, "near-death snapshot carries ambient and fade");
        Check(screen[0].Kind == DragunIntroWire.KindAmbient && screen[0].Id == DragunIntroWire.ScreenAmbientId
            && Math.Abs(screen[0].X - .9f) < 1e-4f, "ambient record carries host ambient light");
        Check(screen[1].Kind == DragunIntroWire.KindFade && screen[1].Id == DragunIntroWire.ScreenFadeId
            && Math.Abs(screen[1].X - .4f) < 1e-4f, "fade record carries host fade");
        controller.IsNearDeath = false;
        controller.IsTransitioning = true;
        Check(sampler.SampleScreen(actor) != null, "transitioning conversion also opens the window");
        controller.IsTransitioning = false;

        var frame = sampler.Sample(7, resources.LiveRoots(), false, screen);
        bool sawAmbient = false, sawFade = false;
        foreach (DragunIntroWire.Part part in frame.Parts)
        {
            if (part.Kind == DragunIntroWire.KindAmbient) sawAmbient = true;
            if (part.Kind == DragunIntroWire.KindFade) sawFade = true;
        }
        Check(sawAmbient && sawFade, "screen records ride the ordinary frame");
        Check(DragunIntroWire.Encode(frame, WireProtocol.Revision) != null, "screen frame is representable");
        var assembled = new DragunIntroWire.Assembler(7).Accept(
            DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision);
        Check(assembled != null && assembled.Parts.Length == frame.Parts.Length, "screen frame assembles");

        // Client replay writes the host's native values...
        var visual = new DragunIntroVisual(7, resources);
        RenderSettings.ambientLight = new Color(.5f, .5f, .5f, 1f);
        Pixelator.Instance.fade = 1f;
        Pixelator.Instance.FadeColor = Color.white;
        visual.Apply(assembled);
        Check(Math.Abs(RenderSettings.ambientLight.r - .9f) < 1e-4f, "client ambient follows the host ambient");
        Check(Math.Abs(Pixelator.Instance.fade - .4f) < 1e-4f, "client fade follows the host fade");
        // ...and a window without screen records puts the client's own light back.
        var plain = sampler.Sample(7, null, false);
        visual.Apply(new DragunIntroWire.Assembler(7).Accept(
            DragunIntroWire.Encode(plain, WireProtocol.Revision)[0], WireProtocol.Revision));
        Check(Math.Abs(RenderSettings.ambientLight.r - .5f) < 1e-4f, "window close restores the client ambient");
        Check(Math.Abs(Pixelator.Instance.fade - 1f) < 1e-4f, "window close restores the client fade");

        // #318/room-customAmbient: the host sets usesCustomAmbient/customAmbient on ITS room
        // prototype inside DragunCracktonMap.HandleAmbient; a replica never runs that coroutine, so
        // the client's copy keeps the pre-fight values and the native HandleCurrentRoomExtraData has
        // nothing to lerp toward. The sampler carries the flag in the ambient part's Angle and the
        // authoritative colour in X/Y/Z; the client mirrors both into its own prototype.
        var room = new Dungeonator.RoomHandler { area = new Dungeonator.CellArea {
            runtimePrototypeData = new RuntimePrototypeRoomData { usesCustomAmbient = false,
                customAmbient = new Color(.1f, .1f, .1f, 1f) } } };
        // The sampler reads the flag off the AUTHORITY's own prototype, so the host side has to
        // report it true for the record to carry Angle=1.
        actor.ParentRoom = new Dungeonator.RoomHandler { area = new Dungeonator.CellArea {
            runtimePrototypeData = new RuntimePrototypeRoomData { usesCustomAmbient = true } } };
        var roomAmbient = new DragunIntroVisual(7, resources) { CurrentRoom = room };
        controller.IsNearDeath = true;
        RenderSettings.ambientLight = new Color(.9f, .9f, .9f, 1f);
        roomAmbient.Apply(new DragunIntroWire.Assembler(7).Accept(
            DragunIntroWire.Encode(sampler.Sample(7, resources.LiveRoots(), false,
                sampler.SampleScreen(actor)), WireProtocol.Revision)[0], WireProtocol.Revision));
        Check(room.area.runtimePrototypeData.usesCustomAmbient,
            "client mirrors the host's usesCustomAmbient so the native lerp has a target");
        Check(Math.Abs(room.area.runtimePrototypeData.customAmbient.r - .9f) < 1e-4f,
            "client mirrors the host's customAmbient colour");
        roomAmbient.Dispose();
        Check(!room.area.runtimePrototypeData.usesCustomAmbient
            && Math.Abs(room.area.runtimePrototypeData.customAmbient.r - .1f) < 1e-4f,
            "dispose restores the client's own room prototype values");

        // A peer that cannot build the authored resource set still applies the host's screen
        // state: Ambient/Fade are snapshots, not resources. One unrepresented sprite must not
        // throw away the whole near-death screen state.
        var screenOnly = new DragunIntroVisual(7, null);
        RenderSettings.ambientLight = new Color(.2f, .2f, .2f, 1f);
        Pixelator.Instance.fade = 1f;
        screenOnly.Apply(new DragunIntroWire.Assembler(7).Accept(
            DragunIntroWire.Encode(frame, WireProtocol.Revision)[0], WireProtocol.Revision));
        Check(Math.Abs(RenderSettings.ambientLight.r - .9f) < 1e-4f,
            "no-resource peer still follows the host ambient");
        Check(Math.Abs(Pixelator.Instance.fade - .4f) < 1e-4f,
            "no-resource peer still follows the host fade");
        screenOnly.Dispose();
        Check(Math.Abs(RenderSettings.ambientLight.r - .2f) < 1e-4f,
            "no-resource peer restores its own ambient on dispose");

        // The authoritative 0xAF death view owns Pixelator: the near-death lane yields.
        controller.IsNearDeath = true;
        var yielded = sampler.Sample(7, null, false, sampler.SampleScreen(actor));
        controller.IsNearDeath = false;
        Pixelator.Instance.fade = .25f;
        visual.YieldToDeathView = delegate { return true; };
        visual.Apply(new DragunIntroWire.Assembler(7).Accept(
            DragunIntroWire.Encode(yielded, WireProtocol.Revision)[0], WireProtocol.Revision));
        Check(Math.Abs(Pixelator.Instance.fade - .25f) < 1e-4f, "near-death lane yields the fade to the death view");
        // Dispose must not put a saved fade back on top of a death view either.
        var visual2 = new DragunIntroVisual(7, resources);
        controller.IsNearDeath = true;
        Pixelator.Instance.fade = .1f;
        var shipped = sampler.Sample(7, null, false, sampler.SampleScreen(actor));
        controller.IsNearDeath = false;
        Pixelator.Instance.fade = .7f;
        visual2.Apply(new DragunIntroWire.Assembler(7).Accept(
            DragunIntroWire.Encode(shipped, WireProtocol.Revision)[0], WireProtocol.Revision));
        Check(Math.Abs(Pixelator.Instance.fade - .1f) < 1e-4f, "client fade takes the shipped value");
        visual2.YieldToDeathView = delegate { return true; };
        visual2.Dispose();
        Check(Math.Abs(Pixelator.Instance.fade - .1f) < 1e-4f, "dispose never restores over a death view");
        visual.Dispose();
        RenderSettings.ambientLight = new Color(.5f, .5f, .5f, 1f);
        Pixelator.Instance.fade = 1f;
        Pixelator.Instance.FadeColor = Color.white;
    }

    // #318/room-customAmbient: the two authored effects that share VFX_Enemy_Collection differ only
    // in layer; the client must draw the one the host sampled, and must not lose the frame.
    static void LayerSelection()
    {
        var actor = Prefab();
        var poofGo = new GameObject("VFX_DraGun_IntroHandPoofRight");
        poofGo.layer = 0;
        var poof = Sprite(poofGo, "VFX_Enemy_Collection", 442);
        var glockGo = new GameObject("VFX_DraGun_GlockFront_Muzzleflash");
        glockGo.layer = 22;
        var glock = Sprite(glockGo, "VFX_Enemy_Collection", 442);
        glock.Collection = poof.Collection;
        var animator = actor.GetComponent<AIAnimator>();
        VFXPool poofPool = Rooted(poofGo);
        VFXPool glockPool = Rooted(glockGo);
        // Live roots are native pool instances, not declared prefabs (same contract the
        // "declared particle prefab is not a live particle" check pins).
        poofPool.spawned.Add(poofGo);
        glockPool.spawned.Add(glockGo);
        animator.OtherVFX.Add(new NamedVFXPool { vfxPool = poofPool });
        animator.OtherVFX.Add(new NamedVFXPool { vfxPool = glockPool });
        var resources = new DragunIntroResources(actor);
        var sampler = new DragunIntroSampler(resources.DeclaredParticles);
        var assembler = new DragunIntroWire.Assembler(9);
        var visual = new DragunIntroVisual(9, resources);
        var frame = assembler.Accept(DragunIntroWire.Encode(
            sampler.Sample(9, resources.LiveRoots(), false), WireProtocol.Revision)[0], WireProtocol.Revision);
        int staged = 0;
        foreach (var part in frame.Parts) if (part.Layer == 22) staged++;
        Check(staged == 1, "the frame carries the sampled layer, not the collection default");
        visual.Apply(frame);
        // Each mirrored sprite is staged on its own GameObject whose layer is copied from the
        // resource the client resolved - so layer 22 existing at all proves the layer-selected
        // resolution was used instead of the ambiguous-collection refusal.
        int drawnAt22 = 0, drawnAt0 = 0;
        foreach (var go in GameObject.created)
        {
            if (!go.name.StartsWith("EtgmDragunIntroSprite_9_")) continue;
            if (go.layer == 22) drawnAt22++;
            else if (go.layer == 0) drawnAt0++;
        }
        Check(drawnAt22 == 1 && drawnAt0 == 1,
            "both effects in the shared collection are drawn on their own layers");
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
