using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static readonly List<Object> All = new List<Object>();
        public Object() { All.Add(this); }
        private static bool Null(Object v) { return ReferenceEquals(v, null) || v.destroyed; }
        public static bool operator ==(Object a, Object b) { return Null(a) ? Null(b) : !Null(b) && ReferenceEquals(a, b); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public static implicit operator bool(Object value) { return !Null(value); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object o)
        {
            if (o == null) return;
            o.destroyed = true;
            GameObject go = o as GameObject;
            if (!ReferenceEquals(go, null))
                foreach (Component component in go.components) component.destroyed = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public new string name { get { return gameObject.name; } }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T[] GetComponents<T>() where T : Component { return gameObject.GetComponents<T>(); }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component
        { return gameObject.GetComponentsInChildren<T>(inactive); }
    }
    public class MonoBehaviour : Component
    {
        public int starts, stopCalls;
        public Coroutine StartCoroutine(System.Collections.IEnumerator routine)
        { starts++; var c = new Coroutine { routine = routine }; c.Advance(); return c; }
        public void StopCoroutine(Coroutine c) { stopCalls++; c.stopped = true; }
    }
    public class WaitForEndOfFrame { }
    public static class Time
    {
        public static float unscaledTime, readStep;
        private static float realtime;
        public static float realtimeSinceStartup
        {
            get { float value = realtime; realtime += readStep; return value; }
            set { realtime = value; }
        }
    }
    public class Coroutine
    {
        public System.Collections.IEnumerator routine;
        public bool stopped, finished;
        public void Advance() { if (!stopped && !finished) finished = !routine.MoveNext(); }
    }
    public class Collider : Component { }
    public class Transform : Component
    {
        public readonly List<Transform> children = new List<Transform>();
        public Transform parent;
        public Vector3 position, eulerAngles, lossyScale = new Vector3(1, 1, 1);
        public Quaternion rotation = Quaternion.identity;
        public Quaternion localRotation { get { return rotation; } set { rotation = value; } }
        public int childCount { get { return children.Count; } }
        public Transform GetChild(int i) { return children[i]; }
        public Vector3 TransformPoint(Vector3 p)
        {
            double z = eulerAngles.z * Math.PI / 180, x = eulerAngles.x * Math.PI / 180;
            p = new Vector3(p.x * lossyScale.x, p.y * lossyScale.y, p.z * lossyScale.z);
            p = new Vector3((float)(p.x * Math.Cos(z) - p.y * Math.Sin(z)),
                (float)(p.x * Math.Sin(z) + p.y * Math.Cos(z)), p.z);
            p = new Vector3(p.x, (float)(p.y * Math.Cos(x) - p.z * Math.Sin(x)),
                (float)(p.y * Math.Sin(x) + p.z * Math.Cos(x)));
            return new Vector3(p.x + position.x, p.y + position.y, p.z + position.z);
        }
    }
    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public int layer, hierarchyReads;
        public bool active = true;
        public bool activeInHierarchy { get { return active && !destroyed
            && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string name) { this.name = name; transform = AddComponent<Transform>(); }
        public T AddComponent<T>() where T : Component, new()
        { var v = new T { gameObject = this }; components.Add(v); return v; }
        public T GetComponent<T>() where T : Component
        { foreach (Component c in components) if (c != null && c is T) return (T)c; return null; }
        public T[] GetComponents<T>() where T : Component
        {
            var result = new List<T>();
            foreach (Component c in components) if (c != null && c is T) result.Add((T)c);
            return result.ToArray();
        }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : Component
        {
            hierarchyReads++;
            var result = new List<T>();
            if (inactive || activeInHierarchy) result.AddRange(GetComponents<T>());
            foreach (Transform child in transform.children) result.AddRange(child.gameObject.GetComponentsInChildren<T>(inactive));
            return result.ToArray();
        }
    }
    public class Shader : Object { }
    public class Material : Object
    {
        public Shader shader;
        public float opacity;
        public Material() { }
        public Material(Material source) { shader = source.shader; opacity = source.opacity; }
    }
    public class Renderer : Component
    {
        public bool enabled = true;
        public Material sharedMaterial;
        public Material material { get { return sharedMaterial; } set { sharedMaterial = value; } }
        public int sortingLayerID, sortingOrder;
    }
    public class MeshRenderer : Renderer { }
    public class TrailRenderer : Renderer { }
    public class ParticleSystem : Component { }
    public class MeshFilter : Component
    {
        public Mesh sharedMesh;
        public Mesh mesh { get { if (sharedMesh == null) sharedMesh = new Mesh(); return sharedMesh; } }
    }
    public enum MeshTopology { Triangles, Lines }
    public class Mesh : Object
    {
        public List<Vector3> vertices = new List<Vector3>();
        public List<Vector2> uv = new List<Vector2>();
        public List<Color> colors = new List<Color>();
        public List<int> triangles = new List<int>();
        public int subMeshCount = 1, reads, writes, countOverride = -1;
        public static bool FailCreate, FailUpload;
        public MeshTopology topology;
        public Mesh() { if (FailCreate) throw new InvalidOperationException("injected construction"); }
        public int vertexCount { get { return countOverride < 0 ? vertices.Count : countOverride; } }
        public MeshTopology GetTopology(int sub) { return topology; }
        public uint GetIndexCount(int sub) { return (uint)triangles.Count; }
        public void GetVertices(List<Vector3> v) { reads++; v.Clear(); v.AddRange(vertices); }
        public void GetUVs(int channel, List<Vector2> v) { reads++; v.Clear(); v.AddRange(uv); }
        public void GetColors(List<Color> v) { reads++; v.Clear(); v.AddRange(colors); }
        public void GetTriangles(List<int> v, int sub) { reads++; v.Clear(); v.AddRange(triangles); }
        public void SetVertices(List<Vector3> v)
        { if (FailUpload) throw new InvalidOperationException("injected upload"); writes++; vertices.AddRange(v); }
        public void SetUVs(int channel, List<Vector2> v) { uv.AddRange(v); }
        public void SetColors(List<Color> v) { colors.AddRange(v); }
        public int boundsRequests;
        public void SetTriangles(List<int> v, int sub, bool calculateBounds = true)
        { triangles.AddRange(v); if (calculateBounds) boundsRequests++; }
        public void MarkDynamic() { }
        public void RecalculateBounds() { boundsRequests++; }
        public void Clear() { vertices.Clear(); uv.Clear(); colors.Clear(); triangles.Clear(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 right { get { return new Vector3(1, 0, 0); } }
        public float sqrMagnitude { get { return x*x + y*y + z*z; } }
        public Vector3 normalized { get { float length = (float)Math.Sqrt(sqrMagnitude);
            return length > .00001f ? this * (1f / length) : zero; } }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x+b.x, a.y+b.y, a.z+b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x-b.x, a.y-b.y, a.z-b.z); }
        public static Vector3 operator *(Vector3 a, float b) { return new Vector3(a.x*b, a.y*b, a.z*b); }
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { return a + (b-a) * Mathf.Clamp01(t); }
    }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x=x; this.y=y; } }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r=r; this.g=g; this.b=b; this.a=a; }
        public static Color white { get { return new Color(1,1,1,1); } }
        public static Color clear { get { return new Color(); } }
        public static Color Lerp(Color x, Color y, float t) { t = Mathf.Clamp01(t);
            return new Color(x.r+(y.r-x.r)*t,x.g+(y.g-x.g)*t,x.b+(y.b-x.b)*t,x.a+(y.a-x.a)*t); }
    }
}
public class HealthHaver { public bool IsDead; }
public class AIActor : MonoBehaviour
{
    public string EnemyGuid;
    public AIBulletBank bulletBank;
    public object CompanionOwner;
    public bool IsGone;
    public HealthHaver healthHaver = new HealthHaver();
}
public class AIBulletBank : MonoBehaviour
{
    public class Entry { public string Name; public GameObject BulletObject; }
    public List<Entry> Bullets = new List<Entry>();
}
public class SpeculativeRigidbody : MonoBehaviour { public bool enabled = true; }
public class Projectile : MonoBehaviour
{
    public CustomTrailRenderer CustomTrailRenderer;
    public TrailRenderer TrailRenderer;
    public ParticleSystem ParticleTrail;
    public SpeculativeRigidbody specRigidbody;
}
public class ProjectileTrailRendererController : MonoBehaviour
{ public CustomTrailRenderer customTrailRenderer; public TrailRenderer trailRenderer; }

public static partial class MineFlayerTrailTests
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
    private static bool Throws(Action action)
    { try { action(); return false; } catch (InvalidOperationException) { return true; } catch (ArgumentException) { return true; } }
    private static T Field<T>(object owner, string name)
    { return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner); }
    private static bool Near(float a, float b) { return Math.Abs(a-b) < .0001f; }
    private static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name);
        go.transform.parent = parent.transform; parent.transform.children.Add(go.transform); return go;
    }
    private static Projectile Bullet(Material material)
    {
        var go = new GameObject("MineFlayer_FakeBounce_Projectile");
        var p = go.AddComponent<Projectile>();
        p.specRigidbody = go.AddComponent<SpeculativeRigidbody>();
        p.CustomTrailRenderer = Child(Child(go, "Sprite"), "trail").AddComponent<CustomTrailRenderer>();
        p.CustomTrailRenderer.material = material; p.CustomTrailRenderer.specRigidbody = p.specRigidbody;
        go.AddComponent<ProjectileTrailRendererController>().customTrailRenderer = p.CustomTrailRenderer;
        return p;
    }
    private sealed class Fixture
    {
        public readonly AIActor actor;
        public readonly Projectile template, live;
        public readonly Material material = new Material { shader = new Shader(), opacity = .375f };
        public Fixture()
        {
            actor = new GameObject("MineFlayer").AddComponent<AIActor>();
            actor.EnemyGuid = MineFlayerTrailResources.Guid;
            actor.bulletBank = actor.gameObject.AddComponent<AIBulletBank>();
            template = Bullet(material); live = Bullet(material);
            actor.bulletBank.Bullets.Add(new AIBulletBank.Entry { Name = "default", BulletObject = new GameObject("default") });
            actor.bulletBank.Bullets.Add(new AIBulletBank.Entry { Name = "bounce", BulletObject = template.gameObject });
        }
        public MineFlayerTrailResources Resources() { return new MineFlayerTrailResources(actor); }
        public Mesh Start(int count)
        {
            var go = live.CustomTrailRenderer.gameObject;
            var mesh = new Mesh();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = new Material(material); renderer.sortingOrder = -7; renderer.sortingLayerID = -1981987969;
            go.layer = 22;
            Fill(mesh, count);
            return mesh;
        }
    }
    private static void Fill(Mesh mesh, int count)
    {
        mesh.Clear();
        for (int i=0; i<count; i++)
        {
            mesh.vertices.Add(new Vector3(i+1, i+2, i+3));
            mesh.uv.Add(new Vector2(i*.037f, i%2));
            mesh.colors.Add(new Color(1.25f, .173941f, .623581f, .81972f-i*.0001f));
        }
        // Independent literal topology oracle, not the product helper.
        for (int i=2; i<count; i+=2) mesh.triangles.AddRange(new[] { i-2, i-1, i, i+1, i, i-1 });
    }
    private static void ResourceTests()
    {
        var f = new Fixture();
        var resource = f.Resources();
        Check(resource.Template == f.template && resource.Material == f.material, "exact bank resource");
        Check(resource.Bind(f.live) == f.live.CustomTrailRenderer, "live serialized reference");
        Check(Throws(() => resource.Bind(f.template)), "prefab not live source");
        Action<Fixture>[] bad = {
            x => x.actor.EnemyGuid = "other",
            x => x.actor.bulletBank.Bullets[1].Name = "other",
            x => x.actor.bulletBank.Bullets.Add(x.actor.bulletBank.Bullets[1]),
            x => x.actor.bulletBank.Bullets[1].BulletObject = null,
            x => Child(x.template.gameObject, "Sprite"),
            x => Child(x.template.transform.GetChild(0).gameObject, "trail"),
            x => x.template.CustomTrailRenderer.gameObject.AddComponent<Collider>(),
            x => x.template.CustomTrailRenderer.gameObject.AddComponent<CustomTrailRenderer>(),
            x => Child(x.template.CustomTrailRenderer.gameObject, "extra"),
            x => Child(x.template.gameObject, "other").AddComponent<CustomTrailRenderer>(),
            x => x.template.GetComponent<ProjectileTrailRendererController>().customTrailRenderer = x.live.CustomTrailRenderer,
            x => x.template.CustomTrailRenderer.specRigidbody = x.live.specRigidbody,
            x => x.template.CustomTrailRenderer = x.live.CustomTrailRenderer,
            x => x.template.ParticleTrail = x.template.gameObject.AddComponent<ParticleSystem>(),
            x => x.template.TrailRenderer = x.template.gameObject.AddComponent<TrailRenderer>(),
            x => x.material.shader = null,
            x => x.template.CustomTrailRenderer.gameObject.AddComponent<MeshFilter>(),
            x => x.template.GetComponent<ProjectileTrailRendererController>().trailRenderer = x.template.gameObject.AddComponent<TrailRenderer>()
        };
        for (int i=0; i<bad.Length; i++)
        { var x = new Fixture(); bad[i](x); Check(Throws(() => x.Resources()), "resource rejection " + i); }
        f.live.CustomTrailRenderer.material = new Material(f.material);
        Check(Throws(() => resource.Bind(f.live)), "material identity not name");
        UnityEngine.Object.Destroy(f.live);
        Check(Throws(() => resource.Bind(f.live)), "destroyed source bind");
    }
    private static void SamplerTests()
    {
        var f = new Fixture();
        var sampler = new MineFlayerTrailSampler(f.Resources(), f.live);
        sampler.Sample();
        Check(!sampler.Current.Visible && sampler.Current.Count == 0, "before native start empty");
        var mesh = f.Start(6);
        f.live.CustomTrailRenderer.transform.position = new Vector3(10,20,30);
        f.live.CustomTrailRenderer.transform.lossyScale = new Vector3(2,3,4);
        f.live.CustomTrailRenderer.transform.eulerAngles = new Vector3(180,0,90);
        sampler.Sample();
        var frame = sampler.Current;
        Check(frame.Visible && frame.Count == 6 && frame.Layer == 22
            && frame.SortingOrder == -7 && frame.SortingLayer == -1981987969, "render state capture");
        Check(Near(frame.Positions[0].x,4) && Near(frame.Positions[0].y,18)
            && Near(frame.Positions[0].z,18), "native world transform");
        Check(frame.UV[5].x == mesh.uv[5].x && frame.UV[5].y == 1
            && frame.Colors[0].r == 1.25f && frame.Colors[0].g == .173941f
            && frame.Colors[0].a == .81972f, "full precision uv and color");
        Check(mesh.vertices[0].x == 1 && mesh.writes == 0, "source geometry read only");
        f.live.CustomTrailRenderer.emit = false;
        sampler.Sample();
        Check(sampler.Current.Visible && sampler.Current.Count == 6, "native stopped emission retains mesh");
        f.live.CustomTrailRenderer.emit = true;
        int reads = mesh.reads;
        f.live.CustomTrailRenderer.GetComponent<MeshRenderer>().enabled = false;
        sampler.Sample();
        Check(!sampler.Current.Visible && sampler.Current.Count == 0 && mesh.reads == reads, "disabled renderer empty without read");
        f.live.CustomTrailRenderer.GetComponent<MeshRenderer>().enabled = true;
        f.live.gameObject.active = false;
        sampler.Sample();
        Check(!sampler.Current.Visible && mesh.reads == reads, "inactive hierarchy empty without read");
        f.live.gameObject.active = true;
        foreach (int n in new[] {4, 2048, 6, 0})
        {
            Fill(mesh,n); sampler.Sample();
            Check(sampler.Current.Count == n && sampler.Current.Visible == (n!=0), "bounded geometry " + n);
        }
        mesh.subMeshCount = 0; sampler.Sample();
        Check(sampler.Current.Count == 0, "cleared mesh no submesh");
        mesh.subMeshCount = 1;
        Fill(mesh,2050); reads=mesh.reads;
        Check(Throws(() => sampler.Sample()) && mesh.reads==reads, "oversize rejected before getters");
        Action<Mesh>[] malformed = {
            m => m.countOverride = 2049,
            m => Fill(m,3),
            m => m.triangles[5] = 0,
            m => m.uv.RemoveAt(5),
            m => m.colors.RemoveAt(5),
            m => m.vertices[5] = new Vector3(float.NaN,0,0),
            m => m.uv[5] = new Vector2(float.PositiveInfinity,0),
            m => m.colors[5] = new Color(0,0,float.NaN,0),
            m => m.subMeshCount = 2,
            m => m.topology = MeshTopology.Lines,
            m => m.triangles.RemoveAt(5)
        };
        for (int i=0; i<malformed.Length; i++)
        {
            Fill(mesh,6); mesh.countOverride=-1; mesh.subMeshCount=1; mesh.topology=MeshTopology.Triangles;
            sampler.Sample(); var old=sampler.Current; var point=old.Positions[5];
            malformed[i](mesh);
            Check(Throws(() => sampler.Sample()) && ReferenceEquals(old,sampler.Current)
                && old.Count == 6 && old.Visible && old.Positions[5].x == point.x, "atomic rejection " + i);
        }
        mesh.countOverride = -1; Fill(mesh,6);
        f.live.CustomTrailRenderer.transform.position = new Vector3(float.NaN,0,0);
        Check(Throws(() => sampler.Sample()), "invalid transformed position");
        f.live.CustomTrailRenderer.transform.position = new Vector3();
        Fill(mesh,2048); sampler.Sample(); var a=sampler.Current.Positions;
        bool full=true;
        for (int i=0; i<2048; i++)
        {
            Vector3 expected=f.live.CustomTrailRenderer.transform.TransformPoint(mesh.vertices[i]);
            full &= Near(a[i].x,expected.x) && Near(a[i].y,expected.y) && Near(a[i].z,expected.z)
                && sampler.Current.UV[i].x==mesh.uv[i].x && sampler.Current.UV[i].y==mesh.uv[i].y
                && sampler.Current.Colors[i].r==mesh.colors[i].r && sampler.Current.Colors[i].g==mesh.colors[i].g
                && sampler.Current.Colors[i].b==mesh.colors[i].b && sampler.Current.Colors[i].a==mesh.colors[i].a;
        }
        Check(full, "all full capacity vertices captured");
        sampler.Sample(); var b=sampler.Current.Positions;
        bool reuse = !ReferenceEquals(a,b);
        for (int i=0; i<100; i++)
        {
            Fill(mesh,i%2==0 ? 4 : 2048); sampler.Sample();
            reuse &= ReferenceEquals(sampler.Current.Positions, i%2==0 ? a : b);
        }
        Check(reuse, "double buffer reuse changing topology");
        UnityEngine.Object.Destroy(f.live.CustomTrailRenderer.GetComponent<MeshRenderer>());
        Check(Throws(() => sampler.Sample()), "destroyed renderer rejected");
        UnityEngine.Object.Destroy(f.live.CustomTrailRenderer);
        Check(Throws(() => sampler.Sample()), "destroyed trail rejected");
    }
    private static void VisualTests()
    {
        var f = new Fixture(); var native=f.Start(6);
        var resources=f.Resources(); var sampler=new MineFlayerTrailSampler(resources,f.live);
        sampler.Sample(); var frame=sampler.Current;
        var view=new MineFlayerTrailVisual(resources);
        var root=Field<GameObject>(view,"root"); var mesh=Field<Mesh>(view,"mesh");
        var renderer=Field<MeshRenderer>(view,"renderer"); var material=Field<Material>(view,"material");
        Check(root.GetComponents<Component>().Length == 3 && root.GetComponents<MonoBehaviour>().Length == 0
            && root.GetComponents<Collider>().Length == 0, "pure mesh view");
        Check(material != f.material && material.shader == f.material.shader
            && material.opacity == .375f && !renderer.enabled, "owned authored material initially hidden");
        Check(view.Apply(frame) && renderer.enabled && root.layer == 22
            && renderer.sortingOrder == -7 && renderer.sortingLayerID == -1981987969, "view render state");
        Check(mesh.boundsRequests == 1, "visible upload requests bounds once");
        Check(mesh.vertices[5].x == frame.Positions[5].x && mesh.uv[5].x == frame.UV[5].x
            && mesh.colors[5].g == frame.Colors[5].g && mesh.colors[5].a == frame.Colors[5].a, "exact view upload");
        Check(string.Join(",",mesh.triangles) == "0,1,2,3,2,1,2,3,4,5,4,3", "connected strip topology");
        var p=Field<List<Vector3>>(view,"positions"); var u=Field<List<Vector2>>(view,"uv");
        var c=Field<List<Color>>(view,"colors"); var indices=Field<List<int>>(view,"indices");
        Fill(native,2048); sampler.Sample(); view.Apply(sampler.Current);
        bool full=mesh.vertices.Count==2048 && mesh.triangles.Count==native.triangles.Count;
        for (int i=0; i<2048; i++)
            full &= mesh.vertices[i].x==sampler.Current.Positions[i].x
                && mesh.vertices[i].y==sampler.Current.Positions[i].y
                && mesh.vertices[i].z==sampler.Current.Positions[i].z
                && mesh.uv[i].x==sampler.Current.UV[i].x && mesh.uv[i].y==sampler.Current.UV[i].y
                && mesh.colors[i].r==sampler.Current.Colors[i].r && mesh.colors[i].g==sampler.Current.Colors[i].g
                && mesh.colors[i].b==sampler.Current.Colors[i].b && mesh.colors[i].a==sampler.Current.Colors[i].a;
        for (int i=0; i<mesh.triangles.Count; i++) full &= mesh.triangles[i]==native.triangles[i];
        Check(full, "all full capacity vertices replayed");
        int capacity=p.Capacity, uvCapacity=u.Capacity, colorCapacity=c.Capacity, indexCapacity=indices.Capacity;
        bool reused=true;
        for (int i=0; i<100; i++)
        {
            Fill(native, i%2==0 ? 4 : 2048); sampler.Sample(); reused &= view.Apply(sampler.Current);
            reused &= ReferenceEquals(p,Field<List<Vector3>>(view,"positions")) && p.Capacity==capacity
                && u.Capacity==uvCapacity && c.Capacity==colorCapacity && indices.Capacity==indexCapacity;
        }
        Check(mesh.boundsRequests == mesh.writes, "changing topology requests bounds once per upload");
        Check(reused, "view buffers reused across topology changes");
        Fill(native,6); sampler.Sample(); frame=sampler.Current;
        Action<MineFlayerTrailSampler.Snapshot>[] malformed = {
            x => x.Count = -1, x => x.Count = 2049, x => x.Count = 3,
            x => x.Visible = false, x => x.Layer = 32, x => x.SortingOrder = 32768,
            x => x.Positions = null, x => x.UV = new Vector2[1], x => x.Colors = null,
            x => x.Positions[5] = new Vector3(float.NaN,0,0),
            x => x.UV[5] = new Vector2(0,float.NegativeInfinity),
            x => x.Colors[5] = new Color(float.NaN,0,0,0)
        };
        for (int i=0; i<malformed.Length; i++)
        {
            var bad=new MineFlayerTrailSampler.Snapshot { Count=6,Visible=true,Layer=22,
                Positions=(Vector3[])frame.Positions.Clone(), UV=(Vector2[])frame.UV.Clone(), Colors=(Color[])frame.Colors.Clone() };
            int writes=mesh.writes; malformed[i](bad);
            Check(!view.Apply(bad) && mesh.writes==writes, "view validates before upload " + i);
        }
        view.Hide();
        Check(!renderer.enabled && mesh.vertices.Count==0 && view.Apply(frame), "hide clear and recover");
        Fill(native,0); sampler.Sample();
        int priorBounds = mesh.boundsRequests;
        Check(view.Apply(sampler.Current) && !renderer.enabled && mesh.triangles.Count==0, "empty view clear");
        Check(mesh.boundsRequests == priorBounds + 1, "empty upload requests fresh bounds once");
        view.Dispose(); view.Dispose();
        Check(root.destroyed && mesh.destroyed && material.destroyed && !f.material.destroyed
            && !native.destroyed && !view.Apply(frame), "dispose owned only once");
        resources = new Fixture().Resources();
        int before=UnityEngine.Object.All.Count; Mesh.FailCreate=true;
        bool threw=Throws(() => new MineFlayerTrailVisual(resources)); Mesh.FailCreate=false;
        GameObject staged=null;
        for (int i=before; i<UnityEngine.Object.All.Count; i++)
            if (UnityEngine.Object.All[i] is GameObject) staged=(GameObject)UnityEngine.Object.All[i];
        Check(threw && staged != (object)null && staged.destroyed, "partial construction cleanup");
        resources = new Fixture().Resources();
        var failed=new MineFlayerTrailVisual(resources); var failedRoot=Field<GameObject>(failed,"root");
        Mesh.FailUpload=true; threw=Throws(() => failed.Apply(frame)); Mesh.FailUpload=false;
        Check(threw && failedRoot.destroyed && !failed.Apply(frame), "upload failure cleanup");
    }
    public static int Main()
    {
        try { ResourceTests(); SamplerTests(); NativeTrailTests(); VisualTests(); CaptureTests(); WireTests(); ReplayTests(); TransportTests(); SenderTests(); HostTests(); }
        catch (Exception ex) { failures++; Console.WriteLine("UNEXPECTED " + ex); }
        Console.WriteLine("Mine Flayer trails: " + checks + " checks, " + failures + " failures.");
        return failures==0 ? 0 : 1;
    }
}
