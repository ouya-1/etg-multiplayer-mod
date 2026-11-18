using System;
using System.Collections.Generic;
using System.Linq;
using EtgMultiplayer;
using UnityEngine;
using U = UnityEngine.Object;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public int GetInstanceID() { return id; }
        public bool destroyed;
        public static bool operator ==(Object a, Object b) {
            bool an = ReferenceEquals(a, null) || a.destroyed, bn = ReferenceEquals(b, null) || b.destroyed;
            return an || bn ? an == bn : ReferenceEquals(a, b);
        }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object o) {
            if (ReferenceEquals(o, null)) return;
            o.destroyed = true;
            GameObject go = o as GameObject;
            if (!ReferenceEquals(go, null)) {
                foreach (Component c in go.components) c.destroyed = true;
                foreach (Transform t in go.transform.children) Destroy(t.gameObject);
            }
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Renderer renderer { get { return GetComponent<Renderer>(); } }
        public Transform transform { get { return gameObject.transform; } }
        public string name { get { return gameObject.name; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() where T : Component { return gameObject.GetComponents<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> all = new List<GameObject>();
        public string name;
        public int layer;
        public bool active = true;
        public Transform transform;
        public readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = Add<Transform>(); all.Add(this); }
        public bool activeInHierarchy { get { return active && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public T Add<T>() where T : Component, new() {
            T c = new T { gameObject = this }; components.Add(c); return c;
        }
        public T AddComponent<T>() where T : Component, new() {
            if (typeof(T) == typeof(tk2dSprite)) { Add<MeshRenderer>(); Add<MeshFilter>(); }
            return Add<T>();
        }
        public T GetComponent<T>() where T : Component { return GetComponents<T>().FirstOrDefault(); }
        public T[] GetComponents<T>() where T : Component { return components.OfType<T>().Where(c => c != null).ToArray(); }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component {
            List<T> result = new List<T>(GetComponents<T>());
            foreach (Transform t in transform.children)
                if (inactive || t.gameObject.activeInHierarchy) result.AddRange(t.gameObject.GetComponentsInChildren<T>(inactive));
            return result.ToArray();
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 position, lossyScale = new Vector3(1, 1, 1);
        public Vector3 localScale { get { return lossyScale; } set { lossyScale = value; } }
        public Quaternion rotation = new Quaternion(0, 0, 0, 1);
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int i) { return children[i]; }
        public void Attach(Transform p) { if (parent != null) parent.children.Remove(this); parent = p; if (p != null) p.children.Add(this); }
    }
    public struct Vector3 {
        public float x,y,z;
        public Vector3(float x,float y,float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 Scale(Vector3 a, Vector3 b) { return new Vector3(a.x*b.x,a.y*b.y,a.z*b.z); }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x,a.y+b.y,a.z+b.z); }
    }
    public struct Vector4 { public float x,y,z,w; }
    public struct Quaternion {
        public float x,y,z,w;
        public Quaternion(float x,float y,float z,float w) { this.x=x; this.y=y; this.z=z; this.w=w; }
        public static Vector3 operator *(Quaternion q, Vector3 v) {
            float xx=q.x*2, yy=q.y*2, zz=q.z*2;
            return new Vector3((1-q.y*yy-q.z*zz)*v.x+(q.x*yy-q.w*zz)*v.y+(q.x*zz+q.w*yy)*v.z,
                (q.x*yy+q.w*zz)*v.x+(1-q.x*xx-q.z*zz)*v.y+(q.y*zz-q.w*xx)*v.z,
                (q.x*zz-q.w*yy)*v.x+(q.y*zz+q.w*xx)*v.y+(1-q.x*xx-q.y*yy)*v.z);
        }
    }
    public static class Application { public static bool isPlaying = true; }
    public static class Debug { public static void LogWarning(string message) {} }
    public struct Color { public float r,g,b,a; public Color(float r,float g,float b,float a) { this.r=r; this.g=g; this.b=b; this.a=a; } }
    public class Material : Object {
        public string name;
        public Shader shader;
        public float marker;
        public static readonly List<Material> copies = new List<Material>();
        public Material() {}
        public Material(Material source) { marker = source.marker; copies.Add(this); }
        public bool HasProperty(string name) { return name == "_Perpendicular"; }
        public float GetFloat(string name) { return 0; }
    }
    public class Shader : Object { public string name; }
    public class Renderer : Component { public bool enabled = true; public int sortingLayerID, sortingOrder; public Material sharedMaterial; }
    public class MeshRenderer : Renderer {}
    public class MeshFilter : Component {}
    public class Collider : Component {}
}
public class tk2dSpriteDefinition {
    public string name;
    public Vector3 position0 = new Vector3(1,2,.25f), position1 = new Vector3(-2,3,.5f),
        position2 = new Vector3(3,-4,.75f), position3 = new Vector3(-4,-5,1);
    public enum PhysicsEngine { Physics3D, Physics2D }
    public PhysicsEngine physicsEngine;
    public int materialId;
    public Material material, materialInst;
}
public class tk2dSpriteCollectionData : U {
    public string name; public tk2dSpriteDefinition[] spriteDefinitions;
    public Material[] materials, materialInsts;
    public tk2dSpriteCollectionData instance;
    public tk2dSpriteCollectionData inst { get { return instance ?? this; } }
}
public partial class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool IsOutlineSprite, FlipX, FlipY;
    public enum PerpendicularState { UNSET, PERPENDICULAR, FLAT }
    public PerpendicularState CachedPerpState;
    private bool m_forceNoTilt;
    private Transform m_transform;
    private tk2dSpriteCollectionData collectionInst { get { return Collection.inst; } }
    private Vector3 _scale { get { return scale; } }
    public float AdditionalPerpForwardPercentage, AdditionalFlatForwardPercentage;
    public readonly Vector3[] meshVertices = new Vector3[4];
    private int GetNumVertices() { return 4; }
    public int builds;
    public void ForceBuild() {
        builds++;
        if (Collection != null) SetPositions(meshVertices, null, null);
    }
    public Vector3 scale = new Vector3(1,1,1);
    public Color color = new Color(1,1,1,1);
    public float HeightOffGround;
    public enum SpriteMaterialOverrideMode { NONE, OVERRIDE_MATERIAL_SIMPLE, OVERRIDE_MATERIAL_COMPLEX }
    public SpriteMaterialOverrideMode OverrideMaterialMode;
    public bool ignoresTiltworldDepth;
    public static int failSprite = -1;
    public void SetSprite(tk2dSpriteCollectionData collection, int id) {
        if (id == failSprite) throw new InvalidOperationException("Injected sprite upload failure");
        if (Collection == collection && spriteId == id) return;
        Collection = collection; spriteId = id;
        if (collection.spriteDefinitions[id].physicsEngine == tk2dSpriteDefinition.PhysicsEngine.Physics2D)
            gameObject.Add<Collider>();
        if (OverrideMaterialMode != SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX)
            renderer.sharedMaterial = collection.spriteDefinitions[id].materialInst;
        ForceBuild();
    }
    public void UpdateZDepthAttached(float depth, float y, bool perpendicular) {
        transform.position = new Vector3(transform.position.x, transform.position.y, depth - HeightOffGround);
    }
}
public class tk2dSprite : tk2dBaseSprite {}
public class tk2dClippedSprite : tk2dSprite {}
public class AIActor : Component {
    public string EnemyGuid; public tk2dBaseSprite sprite; public Component CompanionOwner;
    public bool HasShadow;
    public GameObject ShadowPrefab, ShadowObject;
}
public class DemonWallDeathController : Component {
    public GameObject deathEyes, deathOil;
    private void OnBossDeath() { }
}

public static partial class DemonWallDeathTests
{
    private static int checks, failures;
    private static void Check(bool ok, string label) { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + label); } }
    private static bool Reject(Action action) { try { action(); return false; } catch (InvalidOperationException) { return true; } catch (ArgumentOutOfRangeException) { return true; } }
    private sealed class Fixture
    {
        public readonly GameObject root = new GameObject("DemonWall");
        public readonly tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData {
            name = DemonWallDeathSampler.CollectionName,
            spriteDefinitions = Enumerable.Range(0, 64).Select(i => new tk2dSpriteDefinition()).ToArray()
        };
        public AIActor actor;
        public DemonWallDeathController death;
        public tk2dSprite[] sprites = new tk2dSprite[6];
        public Fixture() {
            collection.materials = new[] { new Material { marker = 2 }, new Material { marker = 7 } };
            collection.materialInsts = (Material[])collection.materials.Clone();
            foreach (var definition in collection.spriteDefinitions) {
                definition.material = collection.materials[0]; definition.materialInst = collection.materialInsts[0];
            }
            actor = root.Add<AIActor>(); actor.EnemyGuid = DemonWallDeathSampler.Guid;
            death = root.Add<DemonWallDeathController>();
            string[] names = { "DemonWall", "death eyes", "death", "eyes", "mouth", "spew" };
            for (int i=0; i<6; i++) {
                GameObject go = i == 0 ? root : new GameObject(names[i]);
                if (i != 0) go.transform.Attach(root.transform);
                sprites[i] = go.Add<tk2dSprite>(); sprites[i].Collection = collection; sprites[i].spriteId = i;
                go.Add<MeshRenderer>().sharedMaterial = collection.materialInsts[0];
            }
            actor.sprite = sprites[0]; death.deathEyes = sprites[1].gameObject; death.deathOil = sprites[2].gameObject;
            actor.HasShadow = true;
            actor.ShadowPrefab = new GameObject("DemonWallShadow");
            var shadow = actor.ShadowPrefab.AddComponent<tk2dSprite>();
            var material = new Material { marker = 11 };
            shadow.Collection = new tk2dSpriteCollectionData {
                name = "Shadow_Collection", materials = new[] { material, new Material() },
                materialInsts = new[] { material, new Material() },
                spriteDefinitions = new[] { new tk2dSpriteDefinition {
                    name = "demonwall_shadow_001", material = material, materialInst = material } }
            };
            shadow.renderer.sharedMaterial = material;
        }
    }
    private static void ResourceCases()
    {
        Check(Reject(delegate { new DemonWallDeathSampler(null); }), "null actor");
        Action<Fixture>[] changes = {
            f => f.actor.EnemyGuid = "other",
            f => f.actor.sprite = null,
            f => U.Destroy(f.death),
            f => f.death.deathEyes = null,
            f => f.death.deathOil = null,
            f => f.collection.name = "other",
            f => { f.actor.sprite = new Fixture().sprites[0]; f.actor.sprite.Collection = f.collection; U.Destroy(f.sprites[0].renderer); },
            f => f.death.deathEyes = f.sprites[3].gameObject,
            f => f.death.deathOil = f.sprites[4].gameObject,
            f => f.sprites[3].gameObject.name = "renamed",
            f => { GameObject go = new GameObject("eyes"); go.transform.Attach(f.root.transform);
                go.Add<tk2dSprite>().Collection = f.collection; go.Add<MeshRenderer>().sharedMaterial = new Material(); },
            f => f.sprites[3].gameObject.Add<tk2dSprite>(),
            f => { GameObject go = new GameObject("extra"); go.transform.Attach(f.sprites[3].transform); },
            f => { U.Destroy(f.sprites[3]); f.sprites[3].gameObject.Add<tk2dClippedSprite>().Collection = f.collection; },
            f => f.sprites[3].Collection = new tk2dSpriteCollectionData { name = DemonWallDeathSampler.CollectionName },
            f => U.Destroy(f.sprites[3].renderer),
            f => f.sprites[3].renderer.sharedMaterial = null,
            f => f.sprites[3].IsOutlineSprite = true,
            f => { GameObject go = new GameObject("extra"); go.transform.Attach(f.root.transform); go.Add<MeshRenderer>(); }
        };
        for (int i=0; i<changes.Length; i++) {
            Fixture f = new Fixture(); changes[i](f);
            Check(Reject(delegate { new DemonWallDeathSampler(f.actor); }), "resource " + i);
        }
        Fixture outlines = new Fixture();
        GameObject outline = new GameObject("outline"); outline.transform.Attach(outlines.root.transform);
        outline.Add<tk2dSprite>().IsOutlineSprite = true; outline.Add<MeshRenderer>();
        Check(!Reject(delegate { new DemonWallDeathSampler(outlines.actor); }), "outline explicitly separate");
        outline.Add<MeshRenderer>();
        Check(Reject(delegate { new DemonWallDeathSampler(outlines.actor); }), "outline extra renderer rejected");
    }
    private static string RendererFailure(Fixture f)
    {
        try { new DemonWallDeathSampler(f.actor); }
        catch (InvalidOperationException error) { return error.Message; }
        return "";
    }
    private static void RendererDiagnosticCases()
    {
        Fixture f = new Fixture();
        GameObject extra = new GameObject("runtime effect");
        extra.transform.Attach(f.root.transform);
        MeshRenderer renderer = extra.Add<MeshRenderer>();
        renderer.enabled = false; extra.active = false; extra.layer = 19;
        Material material = new Material { name = "shared source", shader = new Shader { name = "native shader" } };
        renderer.sharedMaterial = material;
        int copies = Material.copies.Count;
        string error = RendererFailure(f);
        Check(error.Contains("DemonWall renderer not represented:")
            && error.Contains("rootId=" + f.root.GetInstanceID())
            && error.Contains("rendererId=" + renderer.GetInstanceID())
            && error.Contains("type=UnityEngine.MeshRenderer"), "renderer diagnostic identity");
        Check(error.Contains("pathLeafToRoot=/runtime effect#" + extra.transform.GetInstanceID() + "/DemonWall#")
            && error.Contains("components=UnityEngine.Transform,UnityEngine.MeshRenderer"), "renderer diagnostic hierarchy");
        Check(error.Contains("enabled=False active=False layer=19")
            && error.Contains("materialId=" + material.GetInstanceID())
            && error.Contains("material=shared source shader=native shader"), "renderer diagnostic visibility and material");
        Check(renderer.sharedMaterial == material && !material.destroyed && Material.copies.Count == copies
            && !extra.active && !renderer.enabled, "renderer diagnostic read only");
        renderer.sharedMaterial = null;
        error = RendererFailure(f);
        Check(error.Contains("materialId=0 material=none shader=none"), "renderer diagnostic missing material");
        renderer.sharedMaterial = new Material();
        Check(RendererFailure(f).Contains("shader=none"), "renderer diagnostic missing shader");
        var sprite = extra.Add<tk2dSprite>();
        sprite.Collection = f.collection; sprite.spriteId = 23;
        error = RendererFailure(f);
        Check(error.Contains("sprite=23 collection=Boss_Demonwall_Collection outline=False ownsRenderer=True"),
            "renderer diagnostic sprite identity");
        sprite.Collection = null;
        Check(RendererFailure(f).Contains("collection=none"), "renderer diagnostic missing collection");
        sprite.IsOutlineSprite = true;
        var second = extra.Add<MeshRenderer>();
        error = RendererFailure(f);
        Check(error.Contains("rendererId=" + second.GetInstanceID())
            && error.Contains("outline=True ownsRenderer=False"), "renderer diagnostic extra outline ownership");
        U.Destroy(sprite);
        extra.name = new string('x', 200) + "\r\n\t";
        Transform parent = f.root.transform;
        for (int i = 0; i < 20; i++) {
            GameObject node = new GameObject("branch\r\n\t" + new string('x', 200));
            node.transform.Attach(parent); parent = node.transform;
        }
        extra.transform.Attach(parent);
        for (int i = 0; i < 20; i++) extra.Add<Collider>();
        renderer.sharedMaterial = new Material { name = "line\r\n\t", shader = new Shader { name = new string('s', 200) } };
        error = RendererFailure(f);
        Check(error.Length < 4096 && error.Contains("/... components=") && error.Contains(",...")
            && error.Contains("material=line???") && !error.Contains("\r") && !error.Contains("\n")
            && !error.Contains("\t") && !error.Contains(new string('x', 97)), "renderer diagnostic bounded single line");
    }
    private static void SampleCases()
    {
        Fixture f = new Fixture();
        DemonWallDeathSampler sampler = new DemonWallDeathSampler(f.actor);
        for (int i=0; i<6; i++) {
            tk2dSprite s = f.sprites[i];
            s.spriteId = 10+i; s.transform.position = new Vector3(i, i+1, i+2);
            s.transform.rotation = new Quaternion(.1f,.2f,.3f,.9f);
            s.transform.lossyScale = new Vector3(-2,3,4); s.scale = new Vector3(5,-6,7);
            s.color = new Color(2,-1,.5f,.4f); s.HeightOffGround = -1.5f;
            s.FlipX = true; s.FlipY = true; s.IsPerpendicular = true;
            s.gameObject.layer = 22+i; s.renderer.sortingLayerID = -1981987969; s.renderer.sortingOrder = i;
        }
        sampler.Sample(1);
        Check(!sampler.Current.Ended && sampler.Current.SampledAt == 1 && sampler.Current.Parts.Length == 7
            && !sampler.Current.Parts[6].Present, "six part frame");
        for (int i=0; i<6; i++) {
            DemonWallDeathSampler.SpriteState s = sampler.Current.Parts[i];
            Check(s.Present && s.Visible && s.SpriteId == 10+i && s.Collection == f.collection
                && s.Material == f.sprites[i].renderer.sharedMaterial, "sprite identity " + i);
            Check(s.Position.x == i && s.Position.y == i+1 && s.Position.z == i+2
                && s.Rotation.x == .1f && s.Rotation.y == .2f && s.Rotation.z == .3f && s.Rotation.w == .9f,
                "world pose " + i);
            Check(s.TransformScale.x == -2 && s.TransformScale.y == 3 && s.TransformScale.z == 4
                && s.SpriteScale.x == 5 && s.SpriteScale.y == -6 && s.SpriteScale.z == 7, "independent scales " + i);
            Check(s.Color.r == 2 && s.Color.g == -1 && s.Color.b == .5f && s.Color.a == .4f
                && s.Height == -1.5f && s.FlipX && s.FlipY && s.Perpendicular, "sprite style " + i);
            Check(s.Layer == 22+i && s.SortingLayer == -1981987969 && s.SortingOrder == i, "sorting " + i);
        }
        f.sprites[1].gameObject.active = false; f.sprites[2].renderer.enabled = false;
        sampler.Sample(2);
        Check(sampler.Current.Parts[1].Present && !sampler.Current.Parts[1].Visible
            && sampler.Current.Parts[2].Present && !sampler.Current.Parts[2].Visible, "hidden not missing");
        f.root.active = false; sampler.Sample(3);
        Check(sampler.Current.Parts.Take(6).All(s => s.Present && !s.Visible)
            && !sampler.Current.Parts[6].Present, "parent inactive");
        f.root.active = true; f.sprites[1].gameObject.active = true; f.sprites[2].renderer.enabled = true;
        U.Destroy(f.actor); U.Destroy(f.death); sampler.Sample(4);
        Check(!sampler.Current.Ended && sampler.Current.Parts.Take(6).All(s => s.Visible)
            && !sampler.Current.Parts[6].Present, "actor destruction retains corpse");
        f.sprites[0].spriteId = 42; f.sprites[0].HeightOffGround = -1.5f; sampler.Sample(5);
        Check(sampler.Current.Parts[0].SpriteId == 42 && sampler.Current.Parts[0].Height == -1.5f, "corpse still updates");
        f.sprites[5].transform.Attach(null); f.sprites[5].transform.position = new Vector3(99,88,77); sampler.Sample(6);
        Check(sampler.Current.Parts[5].Position.x == 99, "detached sprite retained");
        U.Destroy(f.sprites[5].gameObject); sampler.Sample(7);
        Check(!sampler.Current.Ended && !sampler.Current.Parts[5].Present && !sampler.Current.Parts[5].Visible, "destroyed child absent");
        U.Destroy(f.root); sampler.Sample(8);
        Check(sampler.Current.Ended && sampler.Current.Parts.All(s => !s.Present && !s.Visible && s.Collection == null && s.Material == null), "root ends all parts");
    }
    private static void InvalidCases()
    {
        Action<Fixture>[] changes = {
            f => f.sprites[5].Collection = new tk2dSpriteCollectionData(),
            f => U.Destroy(f.sprites[5].renderer),
            f => f.sprites[5].renderer.sharedMaterial = null,
            f => f.sprites[5].spriteId = -1,
            f => f.sprites[5].spriteId = 64,
            f => f.collection.spriteDefinitions = null,
            f => f.collection.spriteDefinitions[5] = null,
            f => f.sprites[5].transform.position = new Vector3(float.NaN,0,0),
            f => f.sprites[5].transform.lossyScale = new Vector3(1,float.PositiveInfinity,1),
            f => f.sprites[5].scale = new Vector3(1,1,float.NegativeInfinity),
            f => f.sprites[5].transform.rotation = new Quaternion(0,0,0,float.NaN),
            f => f.sprites[5].color = new Color(1,1,float.NaN,1),
            f => f.sprites[5].HeightOffGround = float.NaN
        };
        for (int i=0; i<changes.Length; i++) {
            Fixture f = new Fixture(); DemonWallDeathSampler sampler = new DemonWallDeathSampler(f.actor);
            sampler.Sample(1); DemonWallDeathSampler.Frame previous = sampler.Current;
            f.sprites[0].spriteId = 40; changes[i](f);
            Check(Reject(delegate { sampler.Sample(2); }), "invalid state " + i);
            Check(ReferenceEquals(sampler.Current, previous) && sampler.Current.SampledAt == 1
                && sampler.Current.Parts[0].SpriteId == 0, "atomic sample " + i);
        }
        Fixture clock = new Fixture(); DemonWallDeathSampler timed = new DemonWallDeathSampler(clock.actor);
        Check(Reject(delegate { timed.Sample(-.5f); }), "initial negative clock");
        timed.Sample(2);
        float[] invalid = { -1, 1, float.NaN, float.PositiveInfinity, float.NegativeInfinity };
        for (int i=0; i<invalid.Length; i++) {
            DemonWallDeathSampler test = new DemonWallDeathSampler(new Fixture().actor); test.Sample(2);
            float now = invalid[i]; Check(Reject(delegate { test.Sample(now); }) && test.Current.SampledAt == 2, "invalid clock " + i);
        }
        timed.Sample(2); Check(timed.Current.SampledAt == 2, "equal clock");
        DemonWallDeathSampler.Frame a = timed.Current; timed.Sample(3); DemonWallDeathSampler.Frame b = timed.Current; timed.Sample(4);
        Check(ReferenceEquals(a, timed.Current) && !ReferenceEquals(a,b), "two frame buffers");
    }
    private static tk2dSprite LiveShadow(Fixture f)
    {
        var go = new GameObject("DemonWallShadow(Clone)");
        go.transform.Attach(f.root.transform);
        var sprite = go.AddComponent<tk2dSprite>();
        sprite.Collection = f.actor.ShadowPrefab.GetComponent<tk2dSprite>().Collection;
        sprite.renderer.sharedMaterial = sprite.Collection.materialInsts[0];
        f.actor.ShadowObject = go;
        return sprite;
    }
    private static void ShadowCases()
    {
        Action<Fixture>[] bad = {
            x => x.actor.HasShadow = false,
            x => x.actor.ShadowPrefab = null,
            x => x.actor.ShadowPrefab.name = "other",
            x => x.actor.ShadowPrefab.GetComponent<tk2dSprite>().Collection.name = "other",
            x => x.actor.ShadowPrefab.GetComponent<tk2dSprite>().spriteId = 1,
            x => x.actor.ShadowPrefab.GetComponent<tk2dSprite>().Collection.spriteDefinitions[0].name = "other",
            x => x.actor.ShadowObject = x.actor.ShadowPrefab,
            x => LiveShadow(x).transform.Attach(null),
            x => LiveShadow(x).Collection = new Fixture().actor.ShadowPrefab.GetComponent<tk2dSprite>().Collection,
            x => LiveShadow(x).spriteId = 1,
            x => LiveShadow(x).gameObject.Add<MeshRenderer>(),
            x => { var s = LiveShadow(x); new GameObject("extra").transform.Attach(s.transform); },
            x => LiveShadow(x).IsOutlineSprite = true,
            x => x.actor.ShadowPrefab.GetComponent<tk2dSprite>().IsOutlineSprite = true
        };
        for (int i = 0; i < bad.Length; i++) {
            var fixture = new Fixture(); bad[i](fixture);
            Check(Reject(delegate { new DemonWallDeathSampler(fixture.actor); }), "shadow enrollment " + i);
        }
        var f = new Fixture(); var shadow = LiveShadow(f);
        shadow.transform.position = new Vector3(12, -4, .125f);
        shadow.transform.lossyScale = new Vector3(2, -3, 4);
        shadow.scale = new Vector3(-2, 5, 1); shadow.HeightOffGround = .5f;
        shadow.color = new Color(.2f, .3f, .4f, .6f);
        shadow.renderer.sortingLayerID = -66451081; shadow.renderer.sortingOrder = 42;
        var sampler = new DemonWallDeathSampler(f.actor); sampler.Sample(1);
        var state = sampler.Current.Parts[6];
        Check(state.Present && state.Visible && state.Collection == shadow.Collection && state.SpriteId == 0
            && state.Position.x == 12 && state.Position.z == .125f && state.Color.a == .6f
            && state.SortingLayer == -66451081 && state.SortingOrder == 42, "shadow actual native state");
        var resources = new DemonWallDeathResources(f.actor);
        Check(resources.MaterialKey(6, state) == 3 && resources.MaterialKey(0, state) == 0,
            "shadow exact material key");
        var foreign = state; foreign.Material = new Material(state.Material);
        Check(resources.MaterialKey(6, foreign) == 0, "shadow foreign material rejected");
        foreign = state; foreign.Collection = f.collection;
        Check(resources.MaterialKey(6, foreign) == 0, "shadow foreign collection rejected");
        tk2dSpriteCollectionData collection; Material material;
        Check(resources.TryResolve(6, 0, 3, out collection, out material)
            && collection == shadow.Collection && material == shadow.renderer.sharedMaterial,
            "shadow exact client resource");
        Check(!resources.TryResolve(6, 0, 1, out collection, out material)
            && !resources.TryResolve(0, 0, 3, out collection, out material)
            && !resources.TryResolve(6, 1, 3, out collection, out material), "shadow cross part key rejected");
        DemonWallDeathWire.Frame captured, decoded;
        bool encoded = DemonWallDeathWire.Capture(0, 1, sampler.Current, resources.MaterialKey, out captured);
        byte[] packet = encoded ? DemonWallDeathWire.Encode(captured, WallRevision) : null;
        bool read = DemonWallDeathWire.TryRead(packet, WallRevision, out decoded);
        Check(read && packet.Length == 660 && decoded.Parts[6].Present
            && decoded.Parts[6].MaterialKey == 3, "shadow seventh wire record");
        var view = new DemonWallDeathVisual(0, resources);
        bool applied = false;
        bool rejected = Reject(delegate { applied = view.Apply(decoded); });
        var go = WallViews().FirstOrDefault(x => x.name.EndsWith("_6"));
        var drawn = go == null ? null : go.GetComponent<tk2dSprite>();
        Check(!rejected && applied && WallViews().Length == 7 && drawn != null
            && drawn.Collection == shadow.Collection && drawn.renderer.sharedMaterial != state.Material
            && drawn.renderer.sharedMaterial.marker == 11 && drawn.transform.position.x == 12
            && drawn.transform.position.z == .125f && drawn.transform.localScale.y == -3
            && drawn.scale.y == 5 && drawn.color.a == .6f && drawn.renderer.sortingOrder == 42,
            "shadow pure visual roundtrip");
        view.Dispose();
        shadow.transform.Attach(null); U.Destroy(f.actor); sampler.Sample(2);
        Check(sampler.Current.Parts[6].Present, "shadow retained after actor retirement");
        shadow.renderer.enabled = false; sampler.Sample(3);
        Check(sampler.Current.Parts[6].Present && !sampler.Current.Parts[6].Visible, "shadow hidden not absent");
        U.Destroy(shadow.gameObject); sampler.Sample(4);
        Check(!sampler.Current.Parts[6].Present && !sampler.Current.Ended, "shadow independent disappearance");
        f = new Fixture(); shadow = LiveShadow(f); resources = new DemonWallDeathResources(f.actor);
        shadow.Collection.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics2D;
        Check(!resources.TryResolve(6, 0, 3, out collection, out material), "shadow physics drift rejected");
        Check(Reject(delegate { new DemonWallDeathResources(f.actor); }), "shadow physics admission rejected");
        shadow.Collection.spriteDefinitions[0].physicsEngine = tk2dSpriteDefinition.PhysicsEngine.Physics3D;
        resources = new DemonWallDeathResources(f.actor);
        shadow.Collection.materialInsts[0] = new Material();
        Check(!resources.TryResolve(6, 0, 3, out collection, out material), "shadow material drift rejected");

        f = new Fixture(); shadow = LiveShadow(f);
        var authored = shadow.Collection.materials[0];
        var instance = new Material { marker = 13 };
        shadow.Collection.materialInsts[0] = instance;
        shadow.Collection.spriteDefinitions[0].materialInst = instance;
        resources = new DemonWallDeathResources(f.actor);
        sampler = new DemonWallDeathSampler(f.actor); sampler.Sample(1);
        Check(resources.MaterialKey(6, sampler.Current.Parts[6]) == 3, "shadow authored material key");
        shadow.renderer.sharedMaterial = instance; sampler.Sample(2);
        Check(resources.MaterialKey(6, sampler.Current.Parts[6]) == 3
            && resources.TryResolve(6, 0, 3, out collection, out material) && material == instance,
            "shadow instanced material key");
        view = new DemonWallDeathVisual(0, resources);
        DemonWallDeathWire.Capture(0, 1, sampler.Current, resources.MaterialKey, out captured);
        applied = false;
        rejected = Reject(delegate { applied = view.Apply(captured); });
        view.Dispose();
        Check(!rejected && applied && authored != null && instance != null,
            "shadow disposal preserves both native materials");
        ShadowHostRoundtrip();
    }

    private static void ShadowHostRoundtrip()
    {
        var host = Host(); var f = new Fixture(); var shadow = LiveShadow(f);
        shadow.transform.position = new Vector3(12, 13, .125f);
        shadow.renderer.sortingLayerID = -66451081;
        shadow.renderer.sortingOrder = 42;
        shadow.color = new Color(.1f, .2f, .3f, .4f);
        host.Enroll(7, f.actor); host.WallHostPeer(1); host.Begin(f.death);
        host.Frame(1); host.WallHostFrame(1.01f);
        shadow.renderer.enabled = false; host.Frame(1.06f); host.WallHostFrame(1.07f);
        U.Destroy(shadow.gameObject); host.Frame(1.12f); host.WallHostFrame(1.13f);
        U.Destroy(f.root); host.Frame(1.18f); host.WallHostFrame(1.19f);
        Check(host.sentWall.Count == 4 && host.WallAdapterPackets == 4,
            "shadow host emits visible hidden absent and terminal");

        var client = WallClient(); var replica = WallEnroll(client, 7);
        var clientShadow = client.testPrefab.ShadowPrefab.GetComponent<tk2dSprite>();
        client.WallReceive(host.sentWall.ElementAtOrDefault(0), 2); client.WallTick(2);
        Check(WallViews().Length == 0 && replica.actor != null, "shadow packet cannot start client death");
        client.WallTerminal(7, 2.01f); client.WallTick(2.01f);
        var go = WallViews().FirstOrDefault(x => x.name.EndsWith("_6"));
        var drawn = go == null ? null : go.GetComponent<tk2dSprite>();
        Check(WallViews().Length == 7 && drawn != null && drawn.Collection == clientShadow.Collection
            && drawn.transform.position.x == 12 && drawn.transform.position.z == .125f
            && drawn.color.a == .4f && drawn.renderer.sortingLayerID == -66451081
            && drawn.renderer.sortingOrder == 42 && client.WallErrors == 0,
            "shadow host to client exact native resource and pose");
        client.WallReceive(host.sentWall.ElementAtOrDefault(1), 2.06f); client.WallTick(2.06f);
        Check(WallViews().Length == 7 && drawn != null && !drawn.renderer.enabled,
            "shadow host hidden keeps client part");
        client.WallReceive(host.sentWall.ElementAtOrDefault(2), 2.12f); client.WallTick(2.12f);
        Check(WallViews().Length == 6 && drawn == null && !client.WallClosed(7),
            "shadow host disappearance preserves client corpse");
        client.WallReceive(host.sentWall.ElementAtOrDefault(3), 2.18f); client.WallTick(2.18f);
        Check(WallViews().Length == 0 && client.WallClosed(7) && client.WallReleased(7),
            "shadow host terminal releases client corpse");
        client.WallClear(); host.Clear();
    }
    public static int Main()
    {
        try { ResourceCases(); RendererDiagnosticCases(); SampleCases(); InvalidCases(); CaptureCases(); WallWireCases(); WallReplayCases(); WallVisualCases(); WallTransportCases(); WallHostCases(); ShadowCases(); }
        catch (Exception ex) { failures++; Console.WriteLine("UNEXPECTED " + ex); }
        Console.WriteLine("DemonWall death: " + checks + " checks, " + failures + " failures.");
        return failures == 0 ? 0 : 1;
    }
}
