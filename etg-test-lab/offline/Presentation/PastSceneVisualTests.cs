using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
    public class Object
    {
        public bool Destroyed;
        public static void Destroy(Object value) { if (value != null) value.Destroyed = true; }
        public static void DestroyImmediate(Object value) { Destroy(value); }
        public int GetInstanceID() { return GetHashCode(); }
        internal static class SceneQuery<T>
        {
            internal static T[] Results = new T[0];
            internal static int Calls;
        }
        public static T[] FindObjectsOfType<T>()
        {
            SceneQuery<T>.Calls++;
            return SceneQuery<T>.Results;
        }
        public static T FindObjectOfType<T>() { return default(T); }
        // Unity 的 pseudo-null：销毁后的对象与 null 相等。产品里 `root != null` 靠的就是这条语义，
        // 桩不实现它，「销毁后能否重建」就测不出来。
        public static bool operator ==(Object left, Object right)
        {
            bool leftDead = ReferenceEquals(left, null) || left.Destroyed;
            bool rightDead = ReferenceEquals(right, null) || right.Destroyed;
            if (leftDead || rightDead) return leftDead && rightDead;
            return ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return other is Object && this == (Object)other; }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static GameObject Instantiate(GameObject value, Transform parent)
        {
            GameObject root = new GameObject(value.name);
            ParticleSystem original = value.GetComponent<ParticleSystem>();
            if (original != null) root.AddComponent<ParticleSystem>();
            root.transform.parent = parent;
            return root;
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
    }
    public struct Bounds { public Vector3 size; }
    public struct Vector4
    {
        public float x, y, z, w;
        public Vector4(float horizontal, float vertical, float depth, float alpha) { x = horizontal; y = vertical; z = depth; w = alpha; }
    }
    public struct Quaternion
    {
        public Vector3 EulerAngles;
        public static Quaternion Euler(float horizontal, float vertical, float depth)
        { return new Quaternion { EulerAngles = new Vector3(horizontal, vertical, depth) }; }
        public static Quaternion Euler(Vector3 value) { return new Quaternion { EulerAngles = value }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform
        {
            get
            {
                if (this == null) throw new InvalidOperationException("Destroyed component has no native transform.");
                return gameObject.transform;
            }
        }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
    }
    public class Transform : Component
    {
        public Vector3 position;
        public Vector3 localScale = new Vector3(1f, 1f, 1f);
        public Transform parent;
        public Transform root { get { return parent == null ? this : parent.root; } }
        public Quaternion rotation;
        public Vector3 eulerAngles { get { return rotation.EulerAngles; } }
        public Vector3 lossyScale { get { return localScale; } }
        public int childCount { get { return 0; } }
        public Transform GetChild(int index) { throw new InvalidOperationException(); }
        public Vector3 TransformPoint(Vector3 value) { return new Vector3(value.x + position.x, value.y + position.y, value.z + position.z); }
    }
    public class GameObject : Object
    {
        public static readonly List<GameObject> Created = new List<GameObject>();
        public string name;
        public int layer;
        public bool activeInHierarchy = true;
        public readonly Transform transform;
        private readonly List<Component> components = new List<Component>();
        public GameObject(string identity)
        {
            name = identity;
            transform = new Transform { gameObject = this };
            components.Add(transform);
            Created.Add(this);
        }
        public void SetActive(bool active) { activeInHierarchy = active; }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this };
            components.Add(value);
            if (value is ParticleSystem) AddComponent<ParticleSystemRenderer>();
            return value;
        }
        public T GetComponent<T>() where T : Component
        {
            foreach (Component value in components) if (value is T) return value as T;
            return null;
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component
        {
            List<T> values = new List<T>();
            foreach (Component component in components) if (component is T) values.Add(component as T);
            return values.ToArray();
        }
    }
    public class MonoBehaviour : Component { }
    public class Texture : Object { public string name; public int width, height; }
    public class Shader : Object { public string name; }
    // #619：tk2d 图集纹理没有名字，主机改用 collectionName#spriteId 作为身份。
    public class tk2dSpriteFromTexture : Component { public Texture texture; }
    public class tk2dSpriteCollectionData : Object
    {
        public bool Transient;
        public string spriteCollectionName = "";
        public tk2dSpriteDefinition[] spriteDefinitions = new tk2dSpriteDefinition[0];
        public Material[] materialInsts = new Material[0];
    }
    public class tk2dSpriteDefinition { public int materialId; }
    public class tk2dBaseSprite : Component
    {
        public tk2dSpriteCollectionData Collection;
        public int spriteId;
    }
    public class Material : Object
    {
        private readonly Dictionary<string, object> properties = new Dictionary<string, object>();
        public Shader shader;
        public Texture mainTexture;
        public string[] shaderKeywords = new string[0];
        // Unity 的 `Material(Shader)` 走 `Internal_CreateWithShader`，shader 为 null 时
        // 直接抛 NRE（w25/w26 实测 `Material..ctor <0x00024>` → `Internal_CreateWithShader`）。
        // 桩必须照做，否则「建材质时崩掉、数组半填」这条路径完全测不出来。
        public Material(Shader value)
        {
            if (value == null) throw new NullReferenceException("Internal_CreateWithShader");
            shader = value;
        }
        public bool HasProperty(string name) { return properties.ContainsKey(name); }
        public float GetFloat(string name) { return (float)properties[name]; }
        public void SetFloat(string name, float value) { properties[name] = value; }
        public Vector4 GetVector(string name) { return (Vector4)properties[name]; }
        public void SetVector(string name, Vector4 value) { properties[name] = value; }
        public Texture GetTexture(string name) { return (Texture)properties[name]; }
        public void SetTexture(string name, Texture value) { properties[name] = value; }
    }
    public class Renderer : Component
    {
        public bool enabled = true;
        public int sortingLayerID, sortingOrder;
        public Material[] sharedMaterials = new Material[0];
        public Material sharedMaterial { get { return sharedMaterials.Length == 0 ? null : sharedMaterials[0]; } set { sharedMaterials = new[] { value }; } }
    }
    public class MeshRenderer : Renderer { }
    public class ParticleSystemRenderer : Renderer { }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public class Mesh : Object
    {
        public Vector3[] vertices = new Vector3[0];
        public Vector2[] uv = new Vector2[0];
        public Vector2[] uv2 = new Vector2[0];
        public Vector3[] normals = new Vector3[0];
        public Color32[] colors32 = new Color32[0];
        public int subMeshCount;
        public Bounds bounds;
        private readonly Dictionary<int, int[]> triangles = new Dictionary<int, int[]>();
        public void MarkDynamic() { }
        public void Clear(bool keepVertexLayout = true)
        {
            triangles.Clear();
            vertices = normals = new Vector3[0];
            uv = uv2 = new Vector2[0];
            colors32 = new Color32[0];
        }
        public void SetVertices(List<Vector3> values) { vertices = values.ToArray(); }
        public void SetUVs(int channel, List<Vector2> values)
        {
            if (channel == 0) uv = values.ToArray();
            else if (channel == 1) uv2 = values.ToArray();
            else throw new ArgumentOutOfRangeException("channel");
        }
        public void SetColors(List<Color32> values) { colors32 = values.ToArray(); }
        public void SetNormals(List<Vector3> values) { normals = values.ToArray(); }
        public int automaticBounds, explicitBounds, slotsAtBounds;
        public void SetTriangles(int[] values, int submesh, bool calculateBounds = true)
        { triangles[submesh] = values; if (calculateBounds) automaticBounds++; }
        public int[] GetTriangles(int submesh) { return triangles[submesh]; }
        public void RecalculateBounds() { explicitBounds++; slotsAtBounds = triangles.Count; }
    }
    public enum ParticleSystemSimulationSpace { Local, World, Custom }
    public enum ParticleSystemScalingMode { Hierarchy, Local, Shape }
    public class ParticleSystem : Component
    {
        public class MainModule
        {
            public bool playOnAwake;
            public ParticleSystemSimulationSpace simulationSpace;
            public Transform customSimulationSpace;
            public ParticleSystemScalingMode scalingMode;
            public int maxParticles;
        }
        public class Module { public bool enabled; }
        public readonly MainModule main = new MainModule();
        public readonly Module emission = new Module(), shape = new Module(), colorOverLifetime = new Module(),
            colorBySpeed = new Module(), sizeOverLifetime = new Module(), sizeBySpeed = new Module(),
            rotationOverLifetime = new Module(), rotationBySpeed = new Module(), velocityOverLifetime = new Module(),
            forceOverLifetime = new Module(), collision = new Module(), subEmitters = new Module(), noise = new Module();
        public struct Particle
        {
            public Vector3 position;
            public float startSize, rotation, startLifetime, remainingLifetime;
            public uint randomSeed;
            public Color32 startColor;
            public float GetCurrentSize(ParticleSystem system) { return startSize; }
            public Color32 GetCurrentColor(ParticleSystem system) { return startColor; }
        }
        public Particle[] Snapshot = new Particle[0];
        public int particleCount { get { return Snapshot.Length; } }
        public int GetParticles(Particle[] particles) { Array.Copy(Snapshot, particles, Snapshot.Length); return Snapshot.Length; }
        public void SetParticles(Particle[] particles, int count) { Snapshot = particles; }
        public void Stop(bool children) { }
        public void Clear(bool children) { Snapshot = new Particle[0]; }
        public void Pause(bool children) { }
    }
}

public static class ShaderCache
{
    // 真实实现是 `Shader.Find(name)`，找不到返回 null（`decompiled/ShaderCache.cs:13-21`）。
    // 桩必须能表达「取不到」，否则 `new Material(null)` 这条路径测不出来。
    public static readonly HashSet<string> Missing = new HashSet<string>();
    public static Shader Acquire(string name)
    {
        return Missing.Contains(name) ? null : new Shader { name = name };
    }
}

public static class Resources
{
    // #619：客机取不到 shader 时会到全量已加载资源里再捞一次
    // （`Shader.Find` 只认索引过的，`FindObjectsOfTypeAll` 认已加载的）。
    public static readonly List<Shader> Loaded = new List<Shader>();
    public static T[] FindObjectsOfTypeAll<T>() where T : UnityEngine.Object
    {
        List<T> found = new List<T>();
        foreach (UnityEngine.Object value in Loaded)
            if (value is T) found.Add((T)value);
        return found.ToArray();
    }
}

public static class PastSceneVisualTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }
    public static int Main()
    {
        try { Run(); return 0; }
        catch (Exception error) { Console.Error.WriteLine("PastSceneVisualTests FAIL " + checks + ": " + error.Message); return 1; }
    }
    private static void Run()
    {
        GameObject native = new GameObject("Clockhair/hour-hand");
        Mesh sourceMesh = new Mesh { vertices = new[] { new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 2f, 0f) },
            uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f) },
            uv2 = new[] { new Vector2(0.5f, 0f), new Vector2(1f, 0.5f), new Vector2(0.5f, 1f) },
            normals = new[] { new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, -1f) },
            colors32 = new[] { new Color32(11, 23, 37, 53), new Color32(61, 71, 89, 97), new Color32(101, 127, 139, 149) }, subMeshCount = 1 };
        sourceMesh.SetTriangles(new[] { 0, 1, 2 }, 0);
        native.AddComponent<MeshFilter>().sharedMesh = sourceMesh;
        MeshRenderer source = native.AddComponent<MeshRenderer>();
        Material original = new Material(ShaderCache.Acquire("Brave/LitTk2dCustomFalloff"));
        original.mainTexture = new Texture { name = "native-clockhair" };
        original.shaderKeywords = new[] { "BRIGHTNESS_CLAMP_OFF" };
        original.SetVector("_LocalTime", new Vector4(1f, 2f, 3f, 4f));
        original.SetFloat("_PositionX", 13.25f);
        source.sharedMaterial = original;
        source.sortingLayerID = 73; source.sortingOrder = -31; native.layer = 17;
        native.transform.position = new Vector3(12f, 17f, -3f);
        native.transform.rotation = Quaternion.Euler(0f, 0f, 270f);
        native.transform.localScale = new Vector3(2f, 3f, 1f);
        PastSceneWire.Frame frame = PastSceneCapture.ReadRenderer(source, 73, "Clockhair/hour/");
        Check(frame.Id == 73 && frame.Source == "Clockhair/hour/" && frame.Visible, "actual source identity");
        Check(frame.Values[0] == 12f && frame.Values[1] == 17f && frame.Values[5] == 270f && frame.Values[7] == 3f, "hand world pose");
        Check(frame.Vertices[7] == 2f && frame.Uv2[3] == 0.5f && frame.Normals[8] == -1f && frame.Colors[11] == 149, "geometry UV2 normals RGBA");
        PastSceneVisual visual = new PastSceneVisual(frame, null, name => new Texture { name = name });
        visual.Apply(frame);
        GameObject replay = GameObject.Created[GameObject.Created.Count - 1];
        Mesh applied = replay.GetComponent<MeshFilter>().sharedMesh;
        MeshRenderer renderer = replay.GetComponent<MeshRenderer>();
        Check(replay.layer == 17 && renderer.sortingLayerID == 73 && renderer.sortingOrder == -31, "render layer replay");
        Check(replay.transform.position.y == 17f && replay.transform.eulerAngles.z == 270f, "actual hand replay");
        Check(applied.vertices[2].y == 2f && applied.uv2[1].y == 0.5f && applied.colors32[2].a == 149, "render geometry replay");
        Check(!ReferenceEquals(renderer.sharedMaterial, original) && renderer.sharedMaterial.GetFloat("_PositionX") == 13.25f, "owned material value");
        Check(renderer.sharedMaterial.GetVector("_LocalTime").w == 4f && renderer.sharedMaterial.shaderKeywords[0] == "BRIGHTNESS_CLAMP_OFF", "material vector keyword");
        source.enabled = false;
        frame = PastSceneCapture.ReadRenderer(source, 73, "Clockhair/hour/");
        visual.Apply(frame);
        Check(!renderer.enabled, "visibility terminal");
        Material owned = renderer.sharedMaterial;
        visual.Dispose();
        Check(replay.Destroyed && owned.Destroyed && applied.Destroyed && !original.Destroyed && !native.Destroyed, "owned cleanup");
        GameObject fog = new GameObject("marine-fog");
        fog.transform.position = new Vector3(10f, 20f, 30f);
        ParticleSystem system = fog.AddComponent<ParticleSystem>();
        system.main.simulationSpace = ParticleSystemSimulationSpace.Local;
        system.Snapshot = new[] { new ParticleSystem.Particle { position = new Vector3(1f, 2f, 3f), startSize = 1.5f,
            startLifetime = 5f, remainingLifetime = 2f, rotation = 37f, randomSeed = 0x12ab89cd,
            startColor = new Color32(17, 33, 65, 129) } };
        ParticleSystemRenderer fogRenderer = fog.GetComponent<ParticleSystemRenderer>();
        fogRenderer.sharedMaterial = new Material(ShaderCache.Acquire("Brave/ParticleLit"));
        frame = PastSceneCapture.ReadRenderer(fogRenderer, 93, "marine-fog/bits/");
        Check(frame.Kind == PastSceneWire.Particles && frame.Vertices[0] == 11f && frame.Vertices[1] == 22f && frame.Vertices[2] == 33f, "world particle positions");
        Check(frame.Vertices[7] == 0x89cd && frame.Vertices[8] == 0x12ab && frame.Colors[3] == 129, "particle exact seed color");
        visual = new PastSceneVisual(frame, null, name => null);
        visual.Apply(frame);
        replay = GameObject.Created[GameObject.Created.Count - 1];
        ParticleSystem appliedSystem = replay.GetComponent<ParticleSystem>();
        Check(appliedSystem.Snapshot[0].position.z == 33f && appliedSystem.Snapshot[0].remainingLifetime == 2f
            && appliedSystem.Snapshot[0].randomSeed == 0x12ab89cd, "particle replay fact");
        Check(!appliedSystem.emission.enabled && !appliedSystem.collision.enabled
            && appliedSystem.main.simulationSpace == ParticleSystemSimulationSpace.World, "no autonomous particle authority");
        visual.Dispose();
        Check(replay.Destroyed && !fog.Destroyed, "particle owned cleanup");
        // #619：客机换层时 Unity 会销毁这些 root（它们没有 DontDestroyOnLoad），
        // 而 `pastSceneViews` 仍持有条目。字典查得到就复用 ⇒ 此后每帧 `root.layer=` 抛 NRE，
        // 九十多帧里一帧也没写进去（w19/w22/w23/w24 各约 9 万次）。
        Check(!visual.IsAlive(), "disposed visual reports dead");
        visual = new PastSceneVisual(frame, null, name => null);
        Check(visual.IsAlive(), "fresh visual reports alive");
        UnityEngine.Object.Destroy(GameObject.Created[GameObject.Created.Count - 1]);
        Check(!visual.IsAlive(), "scene-unloaded root reports dead");
        // 重建不是目的，重建后能正常把帧写进去才是。旧对象已销毁，新建一个同 id 的
        // visual 必须重新走完整 Apply 路径，且不再抛异常。用 mesh 帧验几何那条分支。
        PastSceneWire.Frame meshFrame = PastSceneCapture.ReadRenderer(native.GetComponent<MeshRenderer>(), 73, "Clockhair/hour/");
        Check(meshFrame.Kind == PastSceneWire.Mesh && meshFrame.Vertices.Length == 9, "mesh frame fixture");
        PastSceneVisual rebuilt = new PastSceneVisual(meshFrame, null, name => null);
        rebuilt.Apply(meshFrame);
        GameObject rebuiltRoot = GameObject.Created[GameObject.Created.Count - 1];
        Mesh rebuiltMesh = rebuiltRoot.GetComponent<MeshFilter>().sharedMesh;
        Check(rebuiltMesh.automaticBounds == 0 && rebuiltMesh.explicitBounds == 1 && rebuiltMesh.slotsAtBounds == 1,
            "one submesh requests bounds only after indices");
        Check(rebuiltRoot.layer == meshFrame.Layer && rebuiltRoot.transform.position.y == meshFrame.Values[1], "rebuilt applies layer and pose");
        Check(rebuiltMesh.vertices.Length == 3 && rebuiltMesh.subMeshCount == meshFrame.Triangles.Length, "rebuilt writes geometry");
        Check(rebuilt.IsAlive(), "rebuilt stays alive");
        meshFrame.Triangles = new[] { new[] { 0, 2, 1 }, new int[0], new[] { 1, 2, 0 } };
        meshFrame.Materials = new[] { meshFrame.Materials[0], new PastSceneWire.MaterialState { Shader = "middle" },
            new PastSceneWire.MaterialState { Shader = "last" } };
        rebuilt.Apply(meshFrame);
        Check(rebuiltMesh.subMeshCount == 3 && rebuiltMesh.GetTriangles(0)[1] == 2
            && rebuiltMesh.GetTriangles(1).Length == 0 && rebuiltMesh.GetTriangles(2)[0] == 1
            && rebuiltRoot.GetComponent<MeshRenderer>().sharedMaterials[2].shader.name == "last", "submesh indices and material slots stay aligned");
        Check(rebuiltMesh.automaticBounds == 0 && rebuiltMesh.explicitBounds == 2 && rebuiltMesh.slotsAtBounds == 3,
            "multi-submesh frame requests final bounds once after every slot");
        meshFrame.Triangles = new int[0][];
        meshFrame.Materials = new PastSceneWire.MaterialState[0];
        rebuilt.Apply(meshFrame);
        Check(rebuiltMesh.subMeshCount == 0 && rebuiltMesh.explicitBounds == 3 && rebuiltMesh.slotsAtBounds == 0
            && rebuiltMesh.automaticBounds == 0, "zero-submesh frame still refreshes bounds after clear");
        rebuilt.Dispose();
        // #619：`ShaderCache.Acquire` 取不到时返回 null，`new Material(null)` 不抛、
        // 但材质是坏的，此后每帧 ApplyMaterial 都 NRE（w25 实测 22,857 次）。这里验
        // 「取不到的名字会被记下来」，好让产品在诊断行里报出具体是哪个 shader。
        PastSceneVisual.TakeMissingShaderNames();
        ShaderCache.Missing.Add("Brave/AbsentShader");
        PastSceneWire.Frame absent = PastSceneCapture.ReadRenderer(native.GetComponent<MeshRenderer>(), 91, "Clockhair/hour/");
        absent.Materials[0].Shader = "Brave/AbsentShader";
        PastSceneVisual broken = new PastSceneVisual(absent, null, name => null);
        broken.Apply(absent);
        string[] missed = PastSceneVisual.TakeMissingShaderNames();
        Check(missed.Length == 1 && missed[0] == "Brave/AbsentShader", "missing shader name recorded");
        Check(PastSceneVisual.TakeMissingShaderNames().Length == 0, "missing shader names drain once");
        MeshRenderer missingRenderer = GameObject.Created[GameObject.Created.Count - 1].GetComponent<MeshRenderer>();
        Shader lateShader = new Shader { name = "Brave/AbsentShader" };
        Resources.Loaded.Add(lateShader);
        Time.unscaledTime = 1.99f;
        broken.Apply(absent);
        Check(missingRenderer.sharedMaterials[0] == null, "unchanged material slot waits out shader cooldown");
        Time.unscaledTime = 2f;
        broken.Apply(absent);
        Check(missingRenderer.sharedMaterials[0].shader == lateShader, "unchanged material slot acquires late shader after expiry");
        broken.Dispose();
        // 主机侧 `ReadMaterial(null)` 返回默认 `MaterialState`，其 `Shader` 是空串；
        // 客机 `Shader.Find("")` 同样返回 null。这条路径与「找不到具名 shader」不同，
        // 但后果一样：材质是坏的、每帧 ApplyMaterial 都 NRE。名字记成空串即可定位。
        ShaderCache.Missing.Add("");
        PastSceneWire.Frame blank = PastSceneCapture.ReadRenderer(native.GetComponent<MeshRenderer>(), 92, "Clockhair/hour/");
        blank.Materials[0].Shader = "";
        PastSceneVisual blankVisual = new PastSceneVisual(blank, null, name => null);
        blankVisual.Apply(blank);
        string[] blankMissed = PastSceneVisual.TakeMissingShaderNames();
        Check(blankMissed.Length == 1 && blankMissed[0] == "", "empty shader name recorded distinctly");
        // 取不到 shader 不能把 view 变成永久故障：第二帧必须能正常走完（不抛异常），
        // 且 `replace` 不会因为半填数组而为假。修前 w25 单窗 37,495 次 ApplyMaterial NRE
        // 就是「半填 → replace 永假 → 每帧用 null 槽」造成的。
        blankVisual.Apply(blank);
        blankVisual.Apply(blank);
        Check(blankVisual.IsAlive(), "visual survives repeated frames with a missing shader");
        ShaderCache.Missing.Clear();
        // #619 w36：巨型激光用的 `Brave/LitTk2dCustomFalloffTiltedCutoutEmissive` 输出几乎
        // 全靠 emissive 项。主机 `_EmissivePower` 读到 17.0，客机是 0.0，于是同一份几何与贴图
        // 在客机上只剩一块不发光的基础色（用户截图直接看到的就是这个）。这两个属性必须进名单。
        Material emissive = new Material(new Shader { name = "Brave/LitTk2dCustomFalloffTiltedCutoutEmissive" });
        emissive.SetFloat("_EmissivePower", 17f);
        emissive.SetFloat("_EmissiveColorPower", 4.9f);
        PastSceneWire.MaterialState emissiveState = PastSceneCapture.ReadMaterial(emissive);
        bool sawPower = false, sawColorPower = false;
        foreach (PastSceneWire.Property property in emissiveState.Properties)
        {
            if (property.Name == "_EmissivePower" && property.Values[0] == 17f) sawPower = true;
            if (property.Name == "_EmissiveColorPower" && property.Values[0] == 4.9f) sawColorPower = true;
        }
        Check(sawPower, "emissive power captured");
        Check(sawColorPower, "emissive color power captured");
        // #619：结局隧道用的 `Standard` / `tk2d/LitCutoutVertexColor` /
        // `Particles/Alpha Blended Premultiply` 在客机那一刻没有任何对象引用，
        // `Shader.Find` 取不到，材质缺 shader → Unity 画成洋红（用户截图）。
        // 补一条「已加载但未被 Shader.Find 索引」的兜底路径。
        ShaderCache.Missing.Add("Standard");
        Resources.Loaded.Add(new Shader { name = "Standard" });
        PastSceneWire.Frame tunnelFrame = PastSceneCapture.ReadRenderer(native.GetComponent<MeshRenderer>(), 93, "credits-tunnel/Quad/");
        tunnelFrame.Materials[0].Shader = "Standard";
        PastSceneVisual tunnel = new PastSceneVisual(tunnelFrame, null, name => null);
        tunnel.Apply(tunnelFrame);
        Check(PastSceneVisual.TakeMissingShaderNames().Length == 0, "loaded shader found past Shader.Find");
        tunnel.Dispose();
        // #619：这不是「纹理没名字」的问题。2026-11-08 直读全部 asset bundle 得到：
        // **303 张 Texture2D 都叫 `atlas0`**（其中 126 张的容器路径都以 `.../atlas0.png`
        // 结尾，只差目录），而 304 个 `tk2dSpriteCollectionData` 的 `spriteCollectionName`
        // 全部唯一。按名字传纹理，客机会命中 303 张里的任意一张，同样的 UV 采到无关像素
        // ——巨型激光画成重复菱形（用户截图 2026-11-08 第四组）。
        // 修法是传 collection 名。这里刻意用**有名字的** atlas0 纹理：
        // 名字非空正是线上真实情况，旧代码只在一个永远不会发生的「名字为空」分支里
        // 才回退，所以这条断言必须用非空名字才抓得住。
        Material atlas = new Material(new Shader { name = "Brave/LitTk2dCustomFalloffTiltedCutoutEmissive" });
        atlas.mainTexture = new Texture { name = "atlas0" };
        tk2dSpriteCollectionData collection = new tk2dSpriteCollectionData { spriteCollectionName = "Boss_Final_Pilot_Collection" };
        collection.spriteDefinitions = new[] { new tk2dSpriteDefinition { materialId = 0 } };
        collection.materialInsts = new[] { atlas };
        GameObject beamObject = new GameObject("beam");
        tk2dBaseSprite beamSprite = beamObject.AddComponent<tk2dBaseSprite>();
        beamSprite.Collection = collection;
        beamSprite.spriteId = 0;
        MeshRenderer beamRenderer = beamObject.AddComponent<MeshRenderer>();
        PastSceneWire.MaterialState identity = PastSceneCapture.ReadMaterial(atlas, beamRenderer);
        Check(identity.Texture == "Boss_Final_Pilot_Collection", "tk2d atlas texture identified by collection, not by the shared name atlas0");
        Resources.Loaded.Clear();
        ShaderCache.Missing.Clear();
        Console.WriteLine("PastSceneVisualTests PASS " + checks + " nativeUnityExecution=false");
    }
}
