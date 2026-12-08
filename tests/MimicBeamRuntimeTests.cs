using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Minimal engine stand-ins. The entire real mimic-beam runtime module
// (src/EtgMultiplayerMimicBeam.cs) is compiled against them; no copied
// implementation of capture/receive/render/lifecycle.
namespace UnityEngine
{
    public class Object
    {
        public string name;
        public bool destroyed;
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.destroyed = true;
            GameObject go = value as GameObject;
            if (go != null) go.activeInHierarchy = false;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public Renderer renderer { get { return gameObject.GetComponent<Renderer>(); } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInParent<T>() where T : class
        {
            for (Transform current = transform; current != null; current = current.parent)
            {
                T value = current.gameObject.GetComponent<T>();
                if (value != null) return value;
            }
            return null;
        }
    }
    public class Transform : Component
    {
        public Transform parent;
        public Vector3 position, eulerAngles;
        public Vector3 lossyScale = new Vector3(1, 1, 1);
        public Vector3 localScale { get { return lossyScale; } set { lossyScale = value; } }
        public Quaternion rotation { get { return Quaternion.Euler(0, 0, eulerAngles.z); } set { eulerAngles.z = value.z; } }
        private Vector3 Rotate(Vector3 p, float angle)
        {
            double radians = angle * Math.PI / 180;
            return new Vector3((float)(p.x * Math.Cos(radians) - p.y * Math.Sin(radians)),
                (float)(p.x * Math.Sin(radians) + p.y * Math.Cos(radians)), p.z);
        }
        public Vector3 TransformPoint(Vector3 p)
        {
            return position + Rotate(new Vector3(p.x * lossyScale.x, p.y * lossyScale.y, p.z * lossyScale.z), eulerAngles.z);
        }
        public Matrix4x4 localToWorldMatrix
        {
            get { return new Matrix4x4 { ApplyNormal = p => Rotate(new Vector3(p.x / lossyScale.x,
                p.y / lossyScale.y, p.z / lossyScale.z), eulerAngles.z) }; }
        }
    }
    public struct Matrix4x4
    {
        public Func<Vector3, Vector3> ApplyNormal;
        public Matrix4x4 inverse { get { return this; } }
        public Matrix4x4 transpose { get { return this; } }
        public Vector3 MultiplyVector(Vector3 p) { return ApplyNormal(p); }
    }
    public class GameObject : Object
    {
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public static int Created;
        public readonly Transform transform;
        public bool activeInHierarchy = true;
        public int layer;
        public GameObject(string name)
        {
            this.name = name; transform = new Transform { gameObject = this }; Created++;
        }
        public T AddComponent<T>() where T : Component, new()
        {
            T value = new T { gameObject = this }; components[typeof(T)] = value; return value;
        }
        public T GetComponent<T>() where T : class
        {
            foreach (Component value in components.Values) if (value is T) return value as T;
            return null;
        }
    }
    public class Renderer : Component
    {
        public bool enabled = true;
        public Object sharedMaterial;
        public string sortingLayerName = "Default";
        public int sortingOrder;
    }
    public class MeshRenderer : Renderer { }
    public class Material : Object
    {
        public static Material LastCreated;
        public Material() { LastCreated = this; }
        public Material(Material source) { name = source != null ? source.name : null; LastCreated = this; }
    }
    public class Mesh : Object
    {
        public static int GeometryReads;
        private Vector3[] vertexData = new Vector3[0], normalData = new Vector3[0];
        private Vector2[] uvData = new Vector2[0];
        private Color32[] colorData = new Color32[0];
        private int[] indexData = new int[0];
        public Vector3[] vertices { get { GeometryReads++; return vertexData; } set { vertexData = value; } }
        public Vector3[] normals { get { GeometryReads++; return normalData; } set { normalData = value; } }
        public static bool FailCreate;
        public Mesh() { if (FailCreate) throw new InvalidOperationException("injected mesh construction failure"); }
        public Vector2[] uv { get { GeometryReads++; return uvData; } set { uvData = value; } }
        public Color32[] colors32 { get { GeometryReads++; return colorData; } set { colorData = value; } }
        public int[] triangles { get { GeometryReads++; return indexData; } set { indexData = value; } }
        public void GetVertices(List<Vector3> target) { GeometryReads++; target.Clear(); if (vertexData != null) target.AddRange(vertexData); }
        public void GetNormals(List<Vector3> target) { GeometryReads++; target.Clear(); if (normalData != null) target.AddRange(normalData); }
        public void GetUVs(int channel, List<Vector2> target) { GeometryReads++; target.Clear(); if (channel == 0 && uvData != null) target.AddRange(uvData); }
        public void GetColors(List<Color32> target) { GeometryReads++; target.Clear(); if (colorData != null) target.AddRange(colorData); }
        public void GetTriangles(List<int> target, int submesh) { GeometryReads++; target.Clear(); if (submesh == 0 && indexData != null) target.AddRange(indexData); }
        public int vertexCount { get { return vertexData.Length; } }
        public void MarkDynamic() { }
        public void Clear() { vertices = new Vector3[0]; uv = new Vector2[0]; colors32 = new Color32[0]; triangles = new int[0]; }
        public void RecalculateBounds() { }
    }
    public class MeshFilter : Component { public Mesh sharedMesh; }
    public class BoxCollider : Component { }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
        public Vector3 normalized
        {
            get { float length = (float)Math.Sqrt(x * x + y * y + z * z);
                return length == 0 ? zero : new Vector3(x / length, y / length, z / length); }
        }
        public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
    }
    public struct Quaternion
    {
        public float z;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public static class Time { public static float unscaledTime; }
}
namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(Type type, string name) { } }
    public class Harmony
    {
        public readonly List<string> Patched = new List<string>();
        public void Patch(MethodInfo method, HarmonyMethod prefix = null, HarmonyMethod postfix = null)
        { Patched.Add(method.Name + (postfix == null ? ":not-postfix" : ":postfix")); }
    }
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        { return type.GetMethod(name, parameters); }
        public static MethodInfo Method(Type type, string name)
        { return type.GetMethod(name); }
    }
}
public partial class tk2dSpriteDefinition
{
    public Material material;
    public Material materialInst;
}
public class tk2dSpriteCollectionData : UnityEngine.Object { public tk2dSpriteDefinition[] spriteDefinitions; }
public class tk2dBaseSprite : Component
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipX, FlipY, IsPerpendicular, usesOverrideMaterial;
    public float HeightOffGround;
    public Color32 color = new Color32(255, 255, 255, 255);
}
public partial class tk2dTiledSprite : tk2dBaseSprite
{
    public bool CreateBoxCollider = true;
    public Vector2 dimensions;
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
    public void ForceRotationRebuild() { }
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimationFrame { public tk2dSpriteCollectionData spriteCollection; }
public class tk2dSpriteAnimationClip { public tk2dSpriteAnimationFrame[] frames; }
public class tk2dSpriteAnimation { public tk2dSpriteAnimationClip[] clips; }
public class tk2dSpriteAnimator : Component { public tk2dSpriteAnimation Library; }
public class HealthHaver { public bool IsDead; }
public class PlayerController : Component { }
public class SpeculativeRigidbody : Component { }
public class Projectile : Component { }
public class BeamController : Component { }
public class BasicBeamController : BeamController { }
public class AIAnimator : Component { }
public class GoopModifier : Component { }
public class AIActor : Component
{
    public object CompanionOwner;
    public bool IsGone;
    public HealthHaver healthHaver = new HealthHaver();
    public string EnemyGuid = "9189f46c47564ed588b9108965f975c9";
}
public class AIBeamShooter : Component
{
    public AIActor aiActor { get { return gameObject.GetComponent<AIActor>(); } }
    private BeamController m_beam;
    public Projectile beamProjectile;
    public ProjectileModule beamModule;
    public bool IsFiringLaser;
    public void SetBeam(BeamController beam) { m_beam = beam; }
    public BeamController LaserBeam { get { return m_beam; } }
    public void StartFiringLaser(float angle) { IsFiringLaser = true; }
    public void StopFiringLaser() { IsFiringLaser = false; }
    public void LateUpdate() { }
}
public class ProjectileModule { public List<Projectile> projectiles = new List<Projectile>(); }
public class BeholsterController : Component
{
    public AIActor aiActor { get { return GetComponent<AIActor>(); } }
    public BasicBeamController LaserBeam;
    public ProjectileModule beamModule;
    public int Starts;
    public void StartFiringLaser(float angle) { Starts++; }
    public void LateUpdate() { }
}
public static class EnemyDatabase
{
    public static readonly Dictionary<string, AIActor> Prefabs = new Dictionary<string, AIActor>();
    public static AIActor GetOrLoadByGuid(string guid)
    {
        AIActor prefab; return Prefabs.TryGetValue(guid, out prefab) ? prefab : null;
    }
}
public static class BraveResources
{
    public static readonly Dictionary<string, GameObject> Prefabs = new Dictionary<string, GameObject>();
    public static UnityEngine.Object Load(string path, string extension = ".prefab")
    {
        GameObject value; return Prefabs.TryGetValue(path, out value) ? value : null;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting, sessionStarted = true, ready = true;
        public int hostFloorCounter = 7, myFloor = 7;
        private sealed class EnemyState
        {
            public AIActor actor;
            public int floor = 7;
            public bool visible = true, gunHidden, hasCapturedBeam;
        }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<string> logs = new List<string>();
        private const byte ProtocolRevision = WireProtocol.Revision;
        private bool CanCreateEnemyDummies() { return ready; }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void LogBoth(string message) { logs.Add(message); }
        private struct StatusLogSample { }
        private void LogStatusSample(ref StatusLogSample sample, string message, float now, bool canRepeat) { LogBoth(message); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private bool TryFindEnemyActor(AIActor actor, out int id)
        {
            foreach (var pair in enemyStates)
                if (pair.Value.actor == actor && pair.Value.floor == hostFloorCounter) { id = pair.Key; return true; }
            id = -1; return false;
        }
        private static int checks, failures;
        private static void Check(bool ok, string name)
        {
            checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static tk2dSpriteCollectionData Collection(string name)
        {
            tk2dSpriteDefinition[] defs = new tk2dSpriteDefinition[4];
            for (int i = 0; i < 3; i++)
                defs[i] = new tk2dSpriteDefinition { material = new Material { name = name + "_mat" + i } };
            return new tk2dSpriteCollectionData { name = name, spriteDefinitions = defs };
        }
        private static tk2dBaseSprite MakeTemplate(tk2dSpriteCollectionData collection)
        {
            GameObject go = new GameObject("native-vfx-prefab");
            go.AddComponent<MeshRenderer>();
            tk2dBaseSprite sprite = go.AddComponent<tk2dTiledSprite>();
            sprite.Collection = collection; sprite.spriteId = 0; sprite.renderer.enabled = false;
            sprite.usesOverrideMaterial = true; sprite.renderer.sharedMaterial = new Material { name = "template" };
            go.layer = 9; go.GetComponent<Renderer>().sortingLayerName = "Foreground";
            // These components must never be cloned along with the asset's sprite.
            go.AddComponent<Projectile>();
            tk2dSpriteAnimator animator = go.AddComponent<tk2dSpriteAnimator>();
            animator.Library = new tk2dSpriteAnimation { clips = new[] { new tk2dSpriteAnimationClip {
                frames = new[] { new tk2dSpriteAnimationFrame { spriteCollection = collection } } } } };
            BraveResources.Prefabs["Global VFX/VFX_LaserSight_Enemy"] = go;
            return sprite;
        }
        private AIActor AddEnemy(int id, float x, float y)
        {
            AIActor actor = new GameObject("enemy-" + id).AddComponent<AIActor>();
            actor.transform.position = new Vector3(x, y, 3f);
            enemyStates[id] = new EnemyState { actor = actor };
            if (hosting) RegisterMimicBeamOwner(id, enemyStates[id]);
            return actor;
        }
        // A native-authority stand-in: an AIActor plus AIBeamShooter whose LaserBeam
        // is a BasicBeamController whose GameObject carries the ACTUAL custom mesh the
        // native code built this frame (MeshFilter + MeshRenderer + tiled sprite).
        private AIBeamShooter AddBeamShooter(AIActor actor, tk2dSpriteCollectionData collection, out Component beam)
        {
            AIBeamShooter shooter = actor.gameObject.AddComponent<AIBeamShooter>();
            GameObject beamObject = new GameObject("native-live-beam");
            beamObject.transform.position = new Vector3(41.5f, 40.75f, 2.75f);
            tk2dBaseSprite sprite = beamObject.AddComponent<tk2dTiledSprite>();
            sprite.Collection = collection; sprite.spriteId = 1;
            MeshFilter filter = beamObject.AddComponent<MeshFilter>();
            filter.sharedMesh = NativeMesh();
            MeshRenderer renderer = beamObject.AddComponent<MeshRenderer>();
            renderer.enabled = true; renderer.sortingLayerName = "Foreground"; renderer.sortingOrder = 4;
            beamObject.layer = 9;
            BasicBeamController controller = beamObject.AddComponent<BasicBeamController>();
            shooter.SetBeam(controller);
            beam = beamObject.GetComponent<MeshFilter>();
            return shooter;
        }
        // A native-shaped custom strip: 3 quads, the first with the flare UV window.
        internal static Mesh NativeMesh()
        {
            Mesh mesh = new Mesh();
            mesh.vertices = new[] {
                new Vector3(0, 0, 0), new Vector3(4, 0, 0), new Vector3(4, 1, 0), new Vector3(0, 1, 0),
                new Vector3(4, 0, 0), new Vector3(8, 0, 0), new Vector3(8, 1, 0), new Vector3(4, 1, 0),
                new Vector3(8, 0, 0), new Vector3(12, 0, 0), new Vector3(12, 1, 0), new Vector3(8, 1, 0) };
            mesh.normals = new Vector3[12];
            for (int i = 0; i < 12; i++) mesh.normals[i] = new Vector3(1, 1, -1).normalized;
            mesh.uv = new[] {
                new Vector2(0.125f, 0.5f), new Vector2(0.375f, 0.5f), new Vector2(0.375f, 0.75f), new Vector2(0.125f, 0.75f),
                new Vector2(0.5f, 0.5f), new Vector2(0.75f, 0.5f), new Vector2(0.75f, 0.75f), new Vector2(0.5f, 0.75f),
                new Vector2(0.5f, 0.25f), new Vector2(0.75f, 0.25f), new Vector2(0.75f, 0.5f), new Vector2(0.5f, 0.5f) };
            Color32[] colors = new Color32[12];
            for (int i = 0; i < 12; i++) colors[i] = new Color32(10, 240, 50, 250);
            mesh.colors32 = colors;
            mesh.triangles = new[] { 0, 1, 2, 2, 3, 0, 4, 5, 6, 6, 7, 4, 8, 9, 10, 10, 11, 8 };
            return mesh;
        }
        private static MimicBeamWire.Frame Last(EtgMultiplayerPlugin plugin)
        {
            // Reassemble the most recent (possibly multipart) frame from the tail of
            // the packet stream for the highest sequence present.
            uint best = 0; ushort id = 0;
            foreach (byte[] candidate in plugin.sent)
            {
                ushort cid; uint seq; int chunk, chunks, tv, ti;
                if (MimicBeamWire.TryReadFragment(candidate, ProtocolRevision, out cid, out seq, out chunk, out chunks, out tv, out ti)
                    && seq >= best) { best = seq; id = cid; }
            }
            return Reassemble(plugin, id, best);
        }
        private static void CheckLast(EtgMultiplayerPlugin plugin, Func<MimicBeamWire.Frame, bool> condition, string name)
        {
            var frame = Last(plugin);
            Check(frame != null && condition(frame), name);
        }
        internal static MimicBeamWire.Frame Reassemble(EtgMultiplayerPlugin plugin, ushort id, uint sequence)
        {
            MimicBeamWire.Frame leader = null;
            List<byte[]> parts = new List<byte[]>();
            foreach (byte[] candidate in plugin.sent)
            {
                ushort cid; uint seq; int chunk, chunks, tv, ti;
                if (!MimicBeamWire.TryReadFragment(candidate, ProtocolRevision, out cid, out seq, out chunk, out chunks, out tv, out ti)) continue;
                if (cid != id || seq != sequence) continue;
                parts.Add(candidate);
                if (leader == null && (candidate[5] & MimicBeamWire.Visible) != 0)
                {
                    leader = MimicBeamWire.HeaderOnly(candidate);
                    leader.Vertices = new MimicBeamVertex[TV(candidate)];
                    leader.Indices = new ushort[TI(candidate)];
                }
            }
            if (leader == null && parts.Count > 0) leader = MimicBeamWire.HeaderOnly(parts[0]);
            if (leader == null) return null;
            foreach (byte[] part in parts)
            {
                int sv, vc, si, ic;
                MimicBeamWire.ReadInto(part, ProtocolRevision, leader, out sv, out vc, out si, out ic);
            }
            return leader;
        }
        private static int TV(byte[] data) { return BitConverter.ToUInt16(data, 82); }
        private static int TI(byte[] data) { return BitConverter.ToUInt16(data, 84); }
        // Count packets for one (id,sequence) frame; used to prove multipart chunking.
        internal static int PacketsFor(EtgMultiplayerPlugin plugin, ushort id, uint sequence)
        {
            int count = 0;
            foreach (byte[] candidate in plugin.sent)
            {
                ushort cid; uint seq; int chunk, chunks, tv, ti;
                if (MimicBeamWire.TryReadFragment(candidate, ProtocolRevision, out cid, out seq, out chunk, out chunks, out tv, out ti)
                    && cid == id && seq == sequence) count++;
            }
            return count;
        }
        // Feed every packet for one (id,sequence) frame into the client, out of order.
        internal static void Deliver(EtgMultiplayerPlugin client, EtgMultiplayerPlugin host, ushort id,
            uint sequence, bool reverse)
        {
            List<byte[]> parts = new List<byte[]>();
            foreach (byte[] candidate in host.sent)
            {
                ushort cid; uint seq; int chunk, chunks, tv, ti;
                if (MimicBeamWire.TryReadFragment(candidate, ProtocolRevision, out cid, out seq, out chunk, out chunks, out tv, out ti)
                    && cid == id && seq == sequence) parts.Add(candidate);
            }
            if (reverse) parts.Reverse();
            foreach (byte[] part in parts) client.HandleMimicBeam(part);
        }
        private static void DeliverLast(EtgMultiplayerPlugin client, EtgMultiplayerPlugin host, ushort id, bool reverse)
        {
            var frame = Last(host);
            if (frame != null) Deliver(client, host, id, frame.Sequence, reverse);
        }
        private bool Visible(int id)
        {
            MimicBeamView view;
            return mimicBeamViews.TryGetValue(id, out view) && view.renderer.enabled;
        }
        private static byte[] Packet(ushort id, uint sequence, bool visible, uint collection)
        {
            MimicBeamWire.Frame frame = new MimicBeamWire.Frame { EnemyId = id, Sequence = sequence,
                Flags = visible ? MimicBeamWire.Visible : (byte)0, Collection = visible ? collection : 0u,
                SpriteId = 1, X = 31.5f, Y = 20.75f, Z = 2.75f, Radius = 12.5f,
                ScaleX = 1.5f, ScaleY = -1f, ScaleZ = 1f, Layer = 9, SortingLayerName = "Foreground",
                SortingOrder = 4, ColorR = 255, ColorG = 255, ColorB = 255, ColorA = 255 };
            if (visible)
            {
                Mesh mesh = NativeMesh();
                MimicBeamVertex[] vertices = new MimicBeamVertex[12];
                for (int i = 0; i < 12; i++)
                {
                    Vector3 p = mesh.vertices[i];
                    vertices[i] = new MimicBeamVertex { X = p.x, Y = p.y, Z = p.z, U = mesh.uv[i].x, V = mesh.uv[i].y,
                        R = mesh.colors32[i].r, G = mesh.colors32[i].g, B = mesh.colors32[i].b, A = mesh.colors32[i].a };
                }
                ushort[] indices = new ushort[18];
                for (int i = 0; i < 18; i++) indices[i] = (ushort)mesh.triangles[i];
                frame.Vertices = vertices; frame.Indices = indices;
            }
            else { frame.Vertices = new MimicBeamVertex[0]; frame.Indices = new ushort[0]; }
            return MimicBeamWire.Encode(frame, ProtocolRevision, 0);
        }
        public static int Main()
        {
            tk2dSpriteCollectionData collection = Collection("VFX_Enemy_Collection");
            tk2dSpriteCollectionData otherCollection = Collection("Environment_Gungeon_Collection");
            tk2dBaseSprite template = MakeTemplate(collection);
            uint key = BossChildrenWire.Key(collection.name);
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin { hosting = true };
            Instance = host;
            HarmonyLib.Harmony harmony = new HarmonyLib.Harmony();
            host.InstallMimicBeamHooks(harmony);
            Check(harmony.Patched.Count == 4 && harmony.Patched.Contains("LateUpdate:postfix")
                && harmony.Patched.Contains("StartFiringLaser:postfix")
                && harmony.Patched.Contains("StopFiringLaser:postfix"), "all native observation hooks installed");
            AIActor actor = host.AddEnemy(0, 10, 20);
            Component beam;
            AIBeamShooter shooter = host.AddBeamShooter(actor, collection, out beam);
            Time.unscaledTime = 0;
            Instance = null; MimicBeamShooterPostfix(shooter);
            Check(host.sent.Count == 0, "null plugin does not observe");
            Instance = host; host.sessionStarted = false; MimicBeamShooterPostfix(shooter);
            Check(host.sent.Count == 0, "offline does not observe");
            host.sessionStarted = true; host.hosting = false; MimicBeamShooterPostfix(shooter);
            Check(host.sent.Count == 0, "nonhost does not observe");
            host.hosting = true; host.IsClient = true; MimicBeamShooterPostfix(shooter);
            host.CaptureMimicBeam(0, actor, shooter, beam);
            Check(host.sent.Count == 0, "client cannot capture host beams");
            host.IsClient = false; host.ready = false; MimicBeamShooterPostfix(shooter);
            Check(host.sent.Count == 0, "loading does not observe");
            host.ready = true;
            // A non-mimic beam must never be admitted.
            actor.EnemyGuid = "dragun-fixture"; MimicBeamShooterPostfix(shooter);
            Check(host.sent.Count == 0, "non-mimic beam not observed");
            actor.EnemyGuid = MimicBeamGuid;
            MimicBeamShooterPostfix(shooter);
            Check(host.sent.Count >= 1, "first host beam sampled for mimic zero");
            MimicBeamWire.Frame first = Last(host);
            Check(first != null && first.EnemyId == 0 && (first.Flags & MimicBeamWire.Visible) != 0, "visible beam flagged");
            Check(first != null && Math.Abs(first.X - 41.5f) < 0.02f && Math.Abs(first.Y - 40.75f) < 0.02f && Math.Abs(first.Z - 2.75f) < 0.02f,
                "native mesh pivot captured in world axes");
            Check(first != null && first.Collection == key && first.SpriteId == 1 && first.Layer == 9, "native beam asset and layer captured");
            Check(first != null && first.SortingLayerName == "Foreground" && first.SortingOrder == 4, "authored sorting preserved");
            // The captured geometry is the ACTUAL custom mesh, not a default tiled strip.
            Check(first != null && first.Vertices.Length == 12 && first.Indices.Length == 18, "actual native vertex and index counts captured");
            Check(first != null && Math.Abs(first.Vertices[0].X - 0f) < 0.02f && Math.Abs(first.Vertices[1].X - 4f) < 0.02f,
                "vertices captured relative to the mesh pivot");
            Check(first != null && Math.Abs(first.Vertices[0].U - 0.125f) < 1e-4f && Math.Abs(first.Vertices[1].U - 0.375f) < 1e-4f,
                "nonuniform flare UV window captured");
            Check(first != null && first.Vertices[0].G == 240 && first.Vertices[0].A == 250, "per-vertex colour captured");
            Check(first != null && first.Indices[2] == 2 && first.Indices[5] == 0 && first.Indices[17] == 8, "exact native index buffer captured");
            Time.unscaledTime = 0.01f; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => host.sent.Count == PacketsFor(host, 0, frame.Sequence), "unchanged sampling rate bounded");
            Time.unscaledTime = 0.051f; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => first != null && PacketsFor(host, 0, frame.Sequence) >= 1 && frame.Sequence != first.Sequence,
                "continuous visible sample repairs loss");
            Time.unscaledTime = 0.06f; beam.GetComponent<MeshRenderer>().enabled = false; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => frame.Flags == 0, "native beam off edge immediate");
            Time.unscaledTime = 0.061f; beam.GetComponent<MeshRenderer>().enabled = true; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => (frame.Flags & MimicBeamWire.Visible) != 0, "native beam on edge immediate");
            // A short on/off churn then a leave-off: the host keeps re-asserting the
            // cease on the bounded sample interval so a dropped cease is repaired.
            Time.unscaledTime = 0.07f; beam.GetComponent<MeshRenderer>().enabled = false; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => frame.Flags == 0, "native beam off edge immediate after churn");
            Time.unscaledTime = 0.2f; host.TickMimicBeams(0.05f);
            CheckLast(host, frame => frame.Flags == 0, "short repeated ceases repair loss");
            Time.unscaledTime = 1f; host.TickMimicBeams(0.05f);
            CheckLast(host, frame => frame.Flags == 0, "ceased beam stays ceased");
            beam.GetComponent<MeshRenderer>().enabled = true; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => (frame.Flags & MimicBeamWire.Visible) != 0, "next attack reopens beam");
            host.enemyStates[0].floor = 6;
            Time.unscaledTime = 1.1f; MimicBeamShooterPostfix(shooter);
            int before = host.sent.Count; Time.unscaledTime = 1.15f; host.TickMimicBeams(0.05f);
            Check(host.sent.Count == before, "cached shooter cannot sample an old floor");
            host.enemyStates[0].floor = 7;
            actor.healthHaver.IsDead = true; Time.unscaledTime = 1.12f; MimicBeamShooterPostfix(shooter);
            CheckLast(host, frame => frame.Flags == 0, "dead actor cannot keep beam visible");
            actor.healthHaver.IsDead = false; actor.CompanionOwner = new object();
            int count = host.sent.Count; Time.unscaledTime = 1.13f;
            MimicBeamShooterPostfix(shooter);
            host.CaptureMimicBeam(0, actor, shooter, beam);
            Check(host.sent.Count == count, "companion beam not observed as enemy");
            actor.CompanionOwner = null;
            Check(shooter.IsFiringLaser == false, "observation never starts native beam firing");

            EtgMultiplayerPlugin client = new EtgMultiplayerPlugin { IsClient = true };
            Instance = client; AIActor replica = client.AddEnemy(0, 100, 40);
            Time.unscaledTime = 2f;
            byte[] live = Packet(0, 100, true, key);
            client.HandleMimicBeam(live);
            try { client.TickMimicBeams(0.016f); }
            catch (Exception error)
            {
                Check(false, "client mesh view built without error");
                Console.WriteLine(error.Message);
                return 1;
            }
            Check(true, "client mesh view built without error");
            Check(client.Visible(0) && client.mimicBeamViews.Count == 1, "client draws host beam");
            MimicBeamView view = client.mimicBeamViews[0];
            Check(view.filter != null && view.filter.sharedMesh != null && view.renderer != null, "view is a pure MeshFilter plus MeshRenderer");
            Check(view.gameObject.GetComponent<BeamController>() == null && view.gameObject.GetComponent<BasicBeamController>() == null, "client view has no native beam controller");
            Check(view.gameObject.GetComponent<AIBeamShooter>() == null, "client view has no native beam shooter");
            Check(view.gameObject.GetComponent<Projectile>() == null && view.gameObject.GetComponent<SpeculativeRigidbody>() == null
                && view.gameObject.GetComponent<GoopModifier>() == null, "client view has no attack damage or goop components");
            Check(view.gameObject.GetComponent<BoxCollider>() == null, "client view cannot create collision");
            Mesh mesh = view.filter.sharedMesh;
            Check(mesh.vertices.Length == 12 && mesh.triangles.Length == 18, "uploaded mesh keeps exact vertex and index counts");
            Check(Math.Abs(mesh.uv[0].x - 0.125f) < 1e-4f && Math.Abs(mesh.uv[1].x - 0.375f) < 1e-4f, "uploaded mesh keeps nonuniform flare UVs");
            Check(mesh.colors32[0].g == 240 && mesh.triangles[2] == 2, "uploaded mesh keeps native colour and winding");
            Check(Math.Abs(view.transform.position.x - 31.5f) < 0.02f && Math.Abs(view.transform.position.y - 20.75f) < 0.02f,
                "view sits at the captured world pivot not the actor");
            Check(view.gameObject.layer == 9 && view.renderer.sortingLayerName == "Foreground" && view.renderer.sortingOrder == 4,
                "authored layer and sorting preserved on the view");
            Check(view.material != null && view.material != template.renderer.sharedMaterial, "view uses the authored sprite material not the template laser-sight material");
            replica.transform.position = new Vector3(102, 43, 4f); Time.unscaledTime = 2.05f;
            client.TickMimicBeams(0.016f);
            Check(Math.Abs(view.transform.position.x - 31.5f) < 0.02f, "beam stays at captured world pose as replica moves");
            client.enemyStates[0].gunHidden = true; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "hidden actor cannot draw beam");
            client.enemyStates[0].gunHidden = false; client.enemyStates[0].visible = false; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "hidden replica cannot draw beam");
            client.enemyStates[0].visible = true; client.enemyStates[0].floor = 6; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "old floor replica cannot draw beam");
            client.enemyStates[0].floor = 7; replica.gameObject.activeInHierarchy = false; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "inactive replica cannot draw beam");
            replica.gameObject.activeInHierarchy = true; replica.IsGone = true; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "gone replica cannot draw beam");
            replica.IsGone = false; replica.healthHaver.IsDead = true; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "dead replica cannot draw beam");
            replica.healthHaver.IsDead = false; client.TickMimicBeams(0.016f);
            Check(client.Visible(0), "live existing lease can resume visibility");
            // Actor replacement: the id survives but the actor is not the mimic.
            replica.EnemyGuid = "dragun-fixture"; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "non-mimic actor cannot draw beam");
            replica.EnemyGuid = MimicBeamGuid; client.TickMimicBeams(0.016f);
            client.tombstones.Add(0); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "tombstone suppresses an already stored frame");
            int accepted = client.mimicBeamReceived;
            client.HandleMimicBeam(Packet(0, 101, true, key));
            Check(client.mimicBeamReceived == accepted, "tombstone rejects new frame");
            client.tombstones.Clear(); Time.unscaledTime = 2.351f; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "client lease expires without cease");
            client.HandleMimicBeam(live); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0) && client.mimicBeamReceived == accepted, "duplicate cannot revive stale renderer");
            client.HandleMimicBeam(Packet(0, 102, true, key)); client.TickMimicBeams(0.016f);
            Check(client.Visible(0), "fresh sequence restores beam");
            client.HandleMimicBeam(Packet(0, 103, false, key)); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "client cease hides in same update");
            client.HandleMimicBeam(Packet(0, 102, true, key)); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "reordered start cannot undo cease");
            client.HandleMimicBeam(Packet(9, 1, true, key)); client.TickMimicBeams(0.016f);
            Check(!client.mimicBeamViews.ContainsKey(9), "beam before spawn does not create actor");
            client.AddEnemy(9, 50, 60); client.TickMimicBeams(0.016f);
            Check(client.Visible(9), "fresh beam before spawn renders when actor arrives");
            client.HandleMimicBeam(Packet(10, 2, false, key)); client.AddEnemy(10, 50, 60);
            client.HandleMimicBeam(Packet(10, 1, true, key)); client.TickMimicBeams(0.016f);
            Check(!client.mimicBeamViews.ContainsKey(10), "cease before spawn blocks delayed start");
            int objects = GameObject.Created;
            client.HandleMimicBeam(Packet(0, 104, true, 987654321)); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0) && GameObject.Created == objects, "unknown collection fails closed without native fallback");
            MimicBeamWire.Frame invalid = Reassemble(Injected(Packet(0, 105, true, key)), 0, 105);
            invalid.SpriteId = 300;
            client.HandleMimicBeam(MimicBeamWire.Encode(invalid, ProtocolRevision, 0)); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "out of range sprite fails closed");
            invalid.Sequence = 106; invalid.SpriteId = 3;
            client.HandleMimicBeam(MimicBeamWire.Encode(invalid, ProtocolRevision, 0)); client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "null sprite definition fails closed");
            // A same-name but DISTINCT collection must be rejected, not silently used.
            client.HandleMimicBeam(Packet(0, 107, true, BossChildrenWire.Key(otherCollection.name)));
            client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "unregistered sibling collection fails closed");
            client.ready = false; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0) && !client.Visible(9), "loading immediately hides all views");
            client.ready = true; client.sessionStarted = false; client.TickMimicBeams(0.016f);
            Check(!client.Visible(0), "inactive session cannot draw");
            accepted = client.mimicBeamReceived; client.HandleMimicBeam(Packet(0, 108, true, key));
            Check(client.mimicBeamReceived == accepted, "inactive session cannot receive");
            client.sessionStarted = true; client.IsClient = false; client.HandleMimicBeam(Packet(0, 108, true, key));
            Check(client.mimicBeamReceived == accepted, "host cannot consume remote beam");
            client.IsClient = true; MimicBeamShooterPostfix(shooter);
            Check(client.sent.Count == 0 && shooter.IsFiringLaser == false, "client never emits or starts native beam logic");
            client.DropMimicBeam(0);
            Check(!client.mimicBeamViews.ContainsKey(0) && client.mimicBeamReplay.Count == 2, "mimic zero terminal clears view and watermark");
            Time.unscaledTime = 5f; client.TickMimicBeams(0.016f);
            Check(client.mimicBeamViews.Count <= 2, "idle renderers are bounded and reclaimed");
            client.ClearMimicBeams();
            Check(client.mimicBeamReplay.Count == 0 && client.mimicBeamTemplate == null && client.mimicBeamViews.Count == 0, "floor reset clears pending and active views");
            host.DropMimicBeam(0);
            Check(host.hostMimicBeams.Count == 0 && host.hostMimicBeamShooters.Count == 0, "host terminal clears shooter index");
            host.ClearMimicBeams();
            Check(host.mimicBeamSequence == 0 && host.hostMimicBeams.Count == 0, "host floor reset clears sequence");
            Check(!template.gameObject.destroyed, "cleanup never destroys native assets or sources");
            CaptureRoundtripChecks(collection);
            NativeCapacityChecks(collection);
            MultipartChecks(key);
            OverlappingGenerationChecks(key);
            ExpiryChecks(key);
            ConflictChecks(key);
            DiagnosticChecks(collection, key);
            BeholsterChecks();
            MetalGearRatFastBeamChecks();
            Console.WriteLine("Mimic beam runtime: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
        private static MimicBeamWire.Frame Multipart(uint key, uint sequence, int vertices)
        {
            var frame = Reassemble(Injected(Packet(0, sequence, true, key)), 0, sequence);
            var sample = frame.Vertices;
            frame.Vertices = new MimicBeamVertex[vertices];
            frame.Indices = new ushort[vertices / 4 * 6];
            for (int i = 0; i < vertices; i++) frame.Vertices[i] = sample[i % 4];
            for (int i = 0; i < vertices / 4; i++)
            {
                int v = i * 4, t = i * 6;
                frame.Indices[t] = (ushort)v; frame.Indices[t + 1] = (ushort)(v + 1);
                frame.Indices[t + 2] = (ushort)(v + 2); frame.Indices[t + 3] = (ushort)(v + 2);
                frame.Indices[t + 4] = (ushort)(v + 1); frame.Indices[t + 5] = (ushort)(v + 3);
            }
            return frame;
        }
        private static void MultipartChecks(uint key)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(0, 0, 0); Time.unscaledTime = 20;
            var current = Multipart(key, 20, 88);
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 0));
            client.TickMimicBeams(.05f);
            Check(!client.Visible(0) && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 20))
                && client.mimicBeamPending[MimicBeamPendingKey(0, 20)].receivedChunks == 1,
                "partial geometry cannot draw");
            bool threw = false;
            try { client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 19, 176), ProtocolRevision, 3)); }
            catch { threw = true; }
            Check(!threw && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 20))
                && client.mimicBeamPending[MimicBeamPendingKey(0, 20)].receivedChunks == 1,
                "older larger frame fragment cannot index newer smaller assembly");
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 0));
            Check(client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 20))
                && client.mimicBeamPending[MimicBeamPendingKey(0, 20)].receivedChunks == 1, "duplicate fragment cannot complete assembly");
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 1));
            client.TickMimicBeams(.05f);
            Check(client.Visible(0) && client.mimicBeamViews[0].mesh.vertices.Length == 88
                && client.mimicBeamPendingBytes == 0, "complete multipart frame draws and releases pending budget");
            byte[] duplicate = MimicBeamWire.Encode(current, ProtocolRevision, 0);
            for (int i = 0; i < 100; i++) client.HandleMimicBeam(duplicate);
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0,
                "completed duplicate fragments allocate no pending geometry");
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 19, 1024), ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0,
                "stale completed sequence allocates no pending geometry");
            current.Sequence = 21;
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 1));
            current.X += 1;
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0
                && client.mimicBeamReceived == 1, "mixed geometry headers cannot replace accepted frame");
            current.Sequence = 22;
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 1));
            client.HandleMimicBeam(MimicBeamWire.Encode(current, ProtocolRevision, 0));
            client.TickMimicBeams(.05f);
            Check(client.mimicBeamViews[0].sequence == 22, "reversed chunks complete atomically");
            var large = Multipart(key, 30, 1024);
            for (ushort id = 1; id < 200; id++)
            {
                large.EnemyId = id;
                client.HandleMimicBeam(MimicBeamWire.Encode(large, ProtocolRevision, 0));
            }
            Check(client.mimicBeamPending.Count < 110 && client.mimicBeamPendingBytes <= MimicBeamWire.MaxPendingBytes,
                "partial flood is bounded by decoded geometry allocation");
            Time.unscaledTime += .3f; client.TickMimicBeams(.05f);
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0,
                "expired partial geometry releases all retained budget");
            client.ClearMimicBeams();
            for (ushort id = 0; id < MimicBeamWire.MaxTracked; id++)
            {
                var frame = Multipart(key, uint.MaxValue, 4);
                frame.EnemyId = id;
                client.mimicBeamReplay.Accept(frame, Time.unscaledTime, false);
            }
            var overflow = Multipart(key, 1, 1024);
            overflow.EnemyId = MimicBeamWire.MaxTracked;
            client.HandleMimicBeam(MimicBeamWire.Encode(overflow, ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0,
                "full replay ledger rejects new partial owner before allocation");
            var wrapped = Multipart(key, 1, 88);
            client.HandleMimicBeam(MimicBeamWire.Encode(wrapped, ProtocolRevision, 1));
            client.HandleMimicBeam(MimicBeamWire.Encode(wrapped, ProtocolRevision, 0));
            client.TickMimicBeams(.05f);
            Check(client.mimicBeamReceived == 1 && client.mimicBeamViews[0].sequence == 1,
                "existing owner completes wrapped sequence at replay capacity");
            client.ClearMimicBeams();
            client.HandleMimicBeam(MimicBeamWire.Encode(wrapped, ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 1,
                "world reset removes preallocation sequence watermarks");
            client.ClearMimicBeams();
        }
        private static MimicBeamWire.Replay.Entry ReplayEntry(EtgMultiplayerPlugin client, ushort id)
        {
            foreach (var pair in client.mimicBeamReplay.Entries)
                if (pair.Key == id) return pair.Value;
            return null;
        }
        private static void OverlappingGenerationChecks(uint key)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(0, 0, 0);
            Time.unscaledTime = 100;
            client.HandleMimicBeam(Packet(0, 10, true, key));
            var previous = Multipart(key, 11, 100);
            Time.unscaledTime = 100.01f;
            client.HandleMimicBeam(MimicBeamWire.Encode(previous, ProtocolRevision, 0));
            for (uint sequence = 12; sequence <= 50; sequence++)
            {
                var next = Multipart(key, sequence, 100);
                next.X += sequence / 10f;
                Time.unscaledTime = 100.01f + (sequence - 11) * .05f;
                client.HandleMimicBeam(MimicBeamWire.Encode(next, ProtocolRevision, 0));
                Time.unscaledTime = 100.02f + (sequence - 11) * .05f;
                client.HandleMimicBeam(MimicBeamWire.Encode(previous, ProtocolRevision, 2));
                client.HandleMimicBeam(MimicBeamWire.Encode(previous, ProtocolRevision, 1));
                client.TickMimicBeams(.05f);
                var entry = ReplayEntry(client, 0);
                Check(entry != null && entry.Frame != null && entry.Frame.Sequence == sequence - 1
                    && Math.Abs(entry.Frame.X - previous.X) < .001f
                    && client.mimicBeamReceived == sequence - 10 && client.Visible(0),
                    "overlap continuous zero loss completes previous generation " + sequence);
                previous = next;
            }
            Time.unscaledTime += .01f;
            client.HandleMimicBeam(MimicBeamWire.Encode(previous, ProtocolRevision, 1));
            client.HandleMimicBeam(MimicBeamWire.Encode(previous, ProtocolRevision, 2));
            Check(client.mimicBeamReceived == 41 && client.mimicBeamPendingBytes == 0,
                "overlap final generation completes without retained bytes");
            client.ClearMimicBeams();
            OverlapOrderingChecks(key);
            OverlapCapacityChecks(key);
        }
        private static void ReceiveWholeBeam(EtgMultiplayerPlugin client, MimicBeamWire.Frame frame)
        {
            for (int chunk = 0; chunk < MimicBeamWire.FragmentCount(frame); chunk++)
                client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, chunk));
        }
        private static void OverlapOrderingChecks(uint key)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(0, 0, 0); client.AddEnemy(1, 0, 0);
            Time.unscaledTime = 200;
            client.HandleMimicBeam(Packet(0, 10, true, key));
            for (uint seq = 11; seq <= 13; seq++)
                client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, seq, 88), ProtocolRevision, 0));
            var other = Multipart(key, 12, 88); other.EnemyId = 1;
            client.HandleMimicBeam(MimicBeamWire.Encode(other, ProtocolRevision, 0));
            var conflict = Multipart(key, 12, 88); conflict.X++;
            client.HandleMimicBeam(MimicBeamWire.Encode(conflict, ProtocolRevision, 0));
            var entry = ReplayEntry(client, 0);
            Check(client.mimicBeamPending.Count == 2
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 13))
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(1, 12))
                && entry != null && entry.Sequence == 12 && entry.Frame != null && entry.Frame.Sequence == 10
                && entry.ReceivedAt == 200, "overlap conflict prunes only retired owner generations");
            ReceiveWholeBeam(client, Multipart(key, 11, 88));
            ReceiveWholeBeam(client, Multipart(key, 12, 88));
            Check(client.mimicBeamReceived == 1 && client.mimicBeamPending.Count == 2,
                "overlap conflicted and older tails cannot resurrect");
            ReceiveWholeBeam(client, Multipart(key, 13, 88));
            ReceiveWholeBeam(client, other);
            Check(client.mimicBeamReceived == 3 && client.mimicBeamPendingBytes == 0,
                "overlap conflict preserves newer and other owner progress");
            client.ClearMimicBeams();

            Time.unscaledTime = 300;
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 11, 88), ProtocolRevision, 0));
            Time.unscaledTime = 300.2f;
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 12, 88), ProtocolRevision, 0));
            Time.unscaledTime = 300.26f;
            client.TickMimicBeams(.05f);
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamPending.Count == 1
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 12))
                && entry != null && entry.Sequence == 11 && entry.Frame == null,
                "overlap expiry retains newer live assembly");
            ReceiveWholeBeam(client, Multipart(key, 11, 88));
            ReceiveWholeBeam(client, Multipart(key, 12, 88));
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 1 && client.mimicBeamPendingBytes == 0
                && entry != null && entry.Frame != null && entry.Frame.Sequence == 12 && entry.ReceivedAt == 300.26f,
                "overlap live assembly completes after older expiry");
            client.ClearMimicBeams();

            Time.unscaledTime = 400;
            client.HandleMimicBeam(Packet(0, uint.MaxValue - 2, true, key));
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, uint.MaxValue, 88), ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 1, 88), ProtocolRevision, 0));
            ReceiveWholeBeam(client, Multipart(key, uint.MaxValue, 88));
            Check(client.mimicBeamPending.Count == 1
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 1))
                && client.mimicBeamReceived == 2, "overlap wrapped newer head survives old completion");
            ReceiveWholeBeam(client, Multipart(key, 1, 88));
            ReceiveWholeBeam(client, Multipart(key, uint.MaxValue, 88));
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 3 && client.mimicBeamPendingBytes == 0
                && entry != null && entry.Frame != null && entry.Frame.Sequence == 1,
                "overlap wrapped completion cannot rewind");
            client.ClearMimicBeams();

            Time.unscaledTime = 500;
            var small = Multipart(key, 11, 88);
            client.HandleMimicBeam(MimicBeamWire.Encode(small, ProtocolRevision, 0));
            bool threw = false;
            try { client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 11, 176), ProtocolRevision, 3)); }
            catch { threw = true; }
            Check(!threw && client.mimicBeamPending.Count == 0 && client.mimicBeamReceived == 0,
                "same sequence larger fragment cannot index smaller assembly");
            client.ClearMimicBeams();

            client.HandleMimicBeam(MimicBeamWire.Encode(small, ProtocolRevision, 0));
            var ambiguous = Multipart(key, 0x8000000b, 88);
            client.HandleMimicBeam(MimicBeamWire.Encode(ambiguous, ProtocolRevision, 0));
            client.HandleMimicBeam(Packet(0, ambiguous.Sequence, false, key));
            Check(client.mimicBeamPending.Count == 1 && client.mimicBeamReplay.Count == 0,
                "overlap half range pending sequence rejects geometry and cease");
            client.ClearMimicBeams();

            // Newer completion supersedes older partials even when all old tails arrive.
            client.HandleMimicBeam(MimicBeamWire.Encode(small, ProtocolRevision, 0));
            ReceiveWholeBeam(client, Multipart(key, 12, 88));
            ReceiveWholeBeam(client, small);
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 1 && client.mimicBeamPendingBytes == 0
                && entry != null && entry.Frame != null && entry.Frame.Sequence == 12,
                "overlap newer completion prunes stale tails");
            client.ClearMimicBeams();

            Time.unscaledTime = 550;
            client.HandleMimicBeam(Packet(0, 10, true, key));
            client.HandleMimicBeam(MimicBeamWire.Encode(small, ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 12, 88), ProtocolRevision, 0));
            Time.unscaledTime = 550.1f;
            client.HandleMimicBeam(Packet(0, 11, false, key));
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 1 && client.mimicBeamRxCease == 0
                && entry != null && entry.Sequence == 11 && entry.Frame != null
                && entry.Frame.Sequence == 10 && entry.ReceivedAt == 550
                && client.mimicBeamPending.Count == 1
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 12)),
                "overlap same sequence cease conflict preserves complete lease and newer assembly");
            ReceiveWholeBeam(client, small);
            client.HandleMimicBeam(Packet(0, 11, false, key));
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 1 && entry != null && entry.ReceivedAt == 550,
                "overlap cease conflict cannot reopen or renew lease");
            ReceiveWholeBeam(client, Multipart(key, 12, 88));
            entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 2 && client.mimicBeamPendingBytes == 0
                && entry != null && entry.Frame != null && entry.Frame.Sequence == 12,
                "overlap newer generation recovers after cease conflict");
            client.ClearMimicBeams();
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0
                && client.mimicBeamPendingExpired.Count == 0 && client.mimicBeamPendingRemoved.Count == 0,
                "overlap world reset clears every pending buffer");
        }
        private static void OverlapCapacityChecks(uint key)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(0, 0, 0); client.AddEnemy(1, 0, 0);
            Time.unscaledTime = 600;
            Check(MimicBeamWire.MaxPendingFramesPerEnemy == 8 && MimicBeamWire.MaxPendingFrames == 384
                && MimicBeamWire.MaxPendingBytes == 4 * 1024 * 1024
                && MimicBeamWire.PendingReassemblySeconds == .25f && MimicBeamWire.StaleAfter == .35f,
                "overlap retains bounded generations and original deadlines");
            for (uint seq = 1; seq <= 9; seq++)
                client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, seq * 2, 88), ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 8
                && !client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 18)),
                "overlap owner cap rejects ninth generation without replacement");
            int bytes = client.mimicBeamPendingBytes;
            ReceiveWholeBeam(client, Multipart(key, 2, 88));
            Check(client.mimicBeamReceived == 1 && client.mimicBeamPending.Count == 7
                && client.mimicBeamPendingBytes == bytes / 8 * 7,
                "overlap owner cap preserves admitted completion");
            client.HandleMimicBeam(MimicBeamWire.Encode(Multipart(key, 18, 88), ProtocolRevision, 0));
            var other = Multipart(key, 18, 88); other.EnemyId = 1;
            client.HandleMimicBeam(MimicBeamWire.Encode(other, ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 9, "overlap owner cap does not block other enemies");
            client.HandleMimicBeam(Packet(0, 17, false, key));
            var entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 2 && client.mimicBeamPending.Count == 2
                && entry != null && entry.Sequence == 17 && entry.Frame != null && entry.Frame.Flags == 0
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 18))
                && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(1, 18)),
                "overlap cease prunes older generations and preserves newer");
            Time.unscaledTime = 600.1f;
            client.HandleMimicBeam(Packet(0, 17, false, key));
            ReceiveWholeBeam(client, Multipart(key, 14, 88));
            Check(client.mimicBeamReceived == 2 && ReplayEntry(client, 0).ReceivedAt == 600,
                "overlap cease and retired tails cannot renew lease");
            ReceiveWholeBeam(client, Multipart(key, 18, 88));
            ReceiveWholeBeam(client, other);
            Check(client.mimicBeamReceived == 4 && client.mimicBeamPendingBytes == 0,
                "overlap newer visual resumes after cease");
            client.ClearMimicBeams();

            for (ushort id = 0; id < 48; id++)
                for (uint seq = 1; seq <= 8; seq++)
                {
                    var frame = Multipart(key, seq, 88); frame.EnemyId = id;
                    client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
                }
            Check(client.mimicBeamPending.Count == 384
                && client.mimicBeamPendingBytes < MimicBeamWire.MaxPendingBytes,
                "overlap global frame cap can be reached independently of bytes");
            other.EnemyId = 48;
            other.Sequence = 9;
            client.HandleMimicBeam(MimicBeamWire.Encode(other, ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 384
                && !client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(48, 9)),
                "overlap global frame cap rejects excess geometry");
            client.HandleMimicBeam(Packet(0, 9, false, key));
            Check(client.mimicBeamReceived == 1 && client.mimicBeamRxCease == 1
                && client.mimicBeamPending.Count == 376
                && ReplayEntry(client, 0) != null && ReplayEntry(client, 0).Frame.Flags == 0,
                "overlap cease bypasses saturated owner and global geometry caps");
            client.HandleMimicBeam(MimicBeamWire.Encode(other, ProtocolRevision, 0));
            Check(client.mimicBeamPending.Count == 377, "overlap cease releases capacity for another owner");
            client.DropMimicBeam(1);
            Check(client.mimicBeamPending.Count == 369,
                "overlap terminal cleanup releases all owner generations");
            client.ClearMimicBeams();
        }
        private static void ConflictChecks(uint key)
        {
            for (int variant = 0; variant < 8; variant++)
            {
                var client = new EtgMultiplayerPlugin { IsClient = true };
                client.AddEnemy(0, 0, 0); Time.unscaledTime = 100;
                client.HandleMimicBeam(Packet(0, 10, true, key));
                var frame = Multipart(key, 20, 88);
                byte[] first = MimicBeamWire.Encode(frame, ProtocolRevision, 0);
                byte[] last = MimicBeamWire.Encode(frame, ProtocolRevision, 1);
                client.HandleMimicBeam(first);
                Time.unscaledTime = 100.1f;
                client.HandleMimicBeam((byte[])first.Clone());
                Check(client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, 20))
                    && client.mimicBeamPending[MimicBeamPendingKey(0, 20)].receivedChunks == 1
                    && client.mimicBeamPending[MimicBeamPendingKey(0, 20)].startedAt == 100, "conflict identical duplicate is inert " + variant);
                byte[] conflict = (byte[])first.Clone();
                if (variant == 0)
                {
                    conflict = (byte[])last.Clone();
                    Buffer.BlockCopy(BitConverter.GetBytes(frame.X + 1), 0, conflict, 20, 4);
                }
                else if (variant == 6 || variant == 7)
                    conflict = MimicBeamWire.Encode(Multipart(key, 20, variant == 6 ? 176 : 84), ProtocolRevision, 1);
                else conflict[new[] { 0, 104, 110, 118, 114, 984 }[variant]] ^= 1;
                Check(MimicBeamWire.ValidFragment(conflict, ProtocolRevision), "conflict input individually valid " + variant);
                client.HandleMimicBeam(conflict);
                var entry = ReplayEntry(client, 0);
                Check(entry != null && entry.Sequence == 20 && entry.Frame != null && entry.Frame.Sequence == 10
                    && entry.ReceivedAt == 100 && client.mimicBeamPendingBytes == 0
                    && client.mimicBeamPending.Count == 0, "conflict retires sequence without renewing complete lease " + variant);
                Time.unscaledTime = 100.24f;
                client.HandleMimicBeam(first); client.HandleMimicBeam(last);
                Time.unscaledTime = 100.44f;
                client.HandleMimicBeam(first); client.HandleMimicBeam(last); client.TickMimicBeams(.05f);
                Check(client.mimicBeamReceived == 1 && client.mimicBeamPending.Count == 0
                    && !client.Visible(0), "conflict cannot reopen or extend lease " + variant);
                frame.Sequence = 21;
                client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
                client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
                client.TickMimicBeams(.05f);
                Check(client.Visible(0) && client.mimicBeamReceived == 2,
                    "conflict newer sequence restores visual " + variant);
                client.ClearMimicBeams();
            }
        }
        private static void ExpiryChecks(uint key)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(0, 0, 0); Time.unscaledTime = 100;
            client.HandleMimicBeam(Packet(0, 1, true, key));
            var frame = Multipart(key, 2, 88);
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            Time.unscaledTime = 100.3f;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            var entry = ReplayEntry(client, 0);
            Check(client.mimicBeamReceived == 1 && client.mimicBeamPending.Count == 0
                && client.mimicBeamPendingBytes == 0 && client.mimicBeamDropped == 1,
                "receive expires assembly before final chunk without a tick");
            Check(entry != null && entry.Sequence == 2 && entry.Frame != null
                && entry.Frame.Sequence == 1 && entry.ReceivedAt == 100,
                "expired sequence preserves complete frame and original lease");
            client.TickMimicBeams(.05f);
            Check(client.Visible(0), "expired pending keeps still fresh complete frame visible");
            client.LogMimicBeamDetails(Time.unscaledTime);
            Check(client.logs.Exists(s => s.Contains("seq=2 frameSeq=1") && s.Contains("drawn=True")),
                "diagnostics separate ordering watermark from drawn frame");
            Time.unscaledTime = 100.36f;
            client.TickMimicBeams(.05f);
            Check(!client.Visible(0), "expired pending cannot renew complete frame lease");
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            Check(client.mimicBeamPending.Count == 0 && client.mimicBeamReceived == 1,
                "expired fragment set cannot restart after ingress cleanup");
            frame.Sequence = 3;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            client.TickMimicBeams(.05f);
            Check(client.Visible(0) && client.mimicBeamReceived == 2,
                "newer sequence restores beam after expired assembly");
            client.ClearMimicBeams();
            Time.unscaledTime = 200; frame.Sequence = uint.MaxValue;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            Time.unscaledTime = 200.3f; client.TickMimicBeams(.05f);
            entry = ReplayEntry(client, 0);
            Check(entry != null && entry.Sequence == uint.MaxValue && entry.Frame == null
                && client.mimicBeamPendingBytes == 0 && client.mimicBeamDropped == 1,
                "tick expiry retains watermark without inventing complete geometry");
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            Check(client.mimicBeamReceived == 0 && client.mimicBeamPending.Count == 0,
                "expired fragment set cannot restart after tick cleanup");
            frame.Sequence = 1;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            Check(client.mimicBeamReceived == 1, "wrapped newer frame passes expired watermark");
            client.ClearMimicBeams();
            Time.unscaledTime = 300;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            Time.unscaledTime = 300.25f;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            Check(client.mimicBeamReceived == 1, "exact pending deadline retains existing boundary");
            client.ClearMimicBeams();
            Time.unscaledTime = 400;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            foreach (float now in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 399f })
            {
                Time.unscaledTime = now;
                client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
                Check(client.mimicBeamReceived == 0 && client.mimicBeamPending.ContainsKey(MimicBeamPendingKey(0, frame.Sequence))
                    && client.mimicBeamPending[MimicBeamPendingKey(0, frame.Sequence)].startedAt == 400,
                    "invalid ingress clock cannot finish or age pending frame " + now);
            }
            Time.unscaledTime = 400.24f;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
            Time.unscaledTime = 400.26f;
            client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 1));
            Check(client.mimicBeamReceived == 0 && client.mimicBeamPending.Count == 0,
                "duplicate fragment cannot extend pending deadline");
            client.ClearMimicBeams();
            foreach (float now in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f })
            {
                Time.unscaledTime = now;
                client.HandleMimicBeam(MimicBeamWire.Encode(frame, ProtocolRevision, 0));
                Check(client.mimicBeamPending.Count == 0 && client.mimicBeamPendingBytes == 0,
                    "invalid ingress clock cannot allocate new frame " + now);
                client.ClearMimicBeams();
            }
            Time.unscaledTime = 401;
            client.HandleMimicBeam(Packet(0, 1, true, key));
            Check(client.mimicBeamReceived == 1, "reset clears expired sequence watermark");
            client.ClearMimicBeams();

            var replay = client.mimicBeamReplay;
            replay.RejectThrough(0, 0);
            Check(replay.Count == 0, "expired zero sequence cannot occupy ledger");
            for (ushort id = 0; id < MimicBeamWire.MaxTracked; id++) replay.RejectThrough(id, 2);
            replay.RejectThrough(MimicBeamWire.MaxTracked, 2);
            Check(replay.Count == MimicBeamWire.MaxTracked, "expired-only ledger bounded at replay capacity");
            replay.RejectThrough(0, 1);
            replay.RejectThrough(0, 0x80000002);
            Check(!replay.CanAcceptSequence(0, 2) && replay.CanAcceptSequence(0, 3),
                "expired watermark rejects older and half range updates");
            replay.RejectThrough(0, 3);
            Check(!replay.CanAcceptSequence(0, 3) && replay.CanAcceptSequence(0, 4),
                "existing expired owner advances at capacity");
            client.ClearMimicBeams();
        }
        private static void DiagnosticChecks(tk2dSpriteCollectionData collection, uint key)
        {
            var client = new EtgMultiplayerPlugin { IsClient = true };
            Time.unscaledTime = 500;
            for (ushort id = 0; id < 12; id++)
            {
                client.AddEnemy(id, 0, 0);
                client.HandleMimicBeam(Packet(id, 1, true, key));
            }
            client.HandleMimicBeam(Packet(0, 2, false, key));
            client.TickMimicBeams(.05f);
            Check(client.mimicBeamRxVisible == 12 && client.mimicBeamRxCease == 1,
                "diagnostics distinguish completed visible and cease receives");
            Check(client.logs.FindAll(s => s.StartsWith("Mimic beam client id=")).Count == 8,
                "diagnostics bound client details to eight owners");
            int logged = client.logs.Count;
            Time.unscaledTime += .01f; client.TickMimicBeams(.05f);
            Check(client.logs.Count == logged, "diagnostics emit no per frame detail logs");
            client.ClearMimicBeams();
            Check(client.mimicBeamRxVisible == 0 && client.mimicBeamRxCease == 0,
                "diagnostics receive counters reset with world");

            var host = new EtgMultiplayerPlugin { hosting = true };
            var actor = host.AddEnemy(0, 0, 0);
            Component beam;
            var shooter = host.AddBeamShooter(actor, collection, out beam);
            Time.unscaledTime = 600;
            host.CaptureMimicBeam(0, actor, shooter, beam);
            beam.GetComponent<MeshFilter>().sharedMesh.uv[0] = new Vector2(2, 0);
            Time.unscaledTime += .06f;
            host.CaptureMimicBeam(0, actor, shooter, beam);
            host.LogMimicBeamDetails(Time.unscaledTime);
            Check(host.mimicBeamGeometryRejected == 1
                && host.logs.Exists(s => s.Contains("status=geometry-rejected") && s.Contains("vertices=12")),
                "diagnostics expose geometry rejection rather than silent disappearance");
            beam.GetComponent<MeshRenderer>().enabled = false;
            Time.unscaledTime += .06f;
            host.CaptureMimicBeam(0, actor, shooter, beam);
            host.LogMimicBeamDetails(Time.unscaledTime);
            Check(host.mimicBeamTxVisible == 1 && host.mimicBeamTxCease == 1
                && host.logs.Exists(s => s.Contains("status=renderer-disabled")),
                "diagnostics separate host visible cease and native disabled renderer");
            host.ClearMimicBeams();
            Check(host.mimicBeamTxVisible == 0 && host.mimicBeamTxCease == 0
                && host.mimicBeamGeometryRejected == 0 && host.mimicBeamDropped == 0,
                "diagnostics host counters reset with world");
        }
        private static void CaptureRoundtripChecks(tk2dSpriteCollectionData collection)
        {
            var host = new EtgMultiplayerPlugin { hosting = true };
            var actor = host.AddEnemy(15, 100, 200);
            Component beam;
            var shooter = host.AddBeamShooter(actor, collection, out beam);
            beam.transform.eulerAngles = new Vector3(0, 0, 90);
            beam.transform.localScale = new Vector3(2, 3, 4);
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(15, -100, -200);
            Time.unscaledTime = 10;
            host.CaptureMimicBeam(15, actor, shooter, beam);
            DeliverLast(client, host, 15, true);
            client.TickMimicBeams(.05f);
            MimicBeamView view;
            client.mimicBeamViews.TryGetValue(15, out view);
            var native = beam.GetComponent<MeshFilter>().sharedMesh;
            Vector3 expected = beam.transform.TransformPoint(native.vertices[2]);
            Vector3 actual = view == null ? Vector3.zero : view.transform.TransformPoint(view.mesh.vertices[2]);
            Check(view != null && Math.Abs(expected.x - actual.x) < .02f && Math.Abs(expected.y - actual.y) < .02f
                && Math.Abs(expected.z - actual.z) < .02f, "captured rotated scaled local mesh reaches host world position");
            Vector3 expectedNormal = beam.transform.localToWorldMatrix.inverse.transpose.MultiplyVector(native.normals[2]).normalized;
            Vector3 actualNormal = view != null && view.mesh.normals.Length > 2 ? view.mesh.normals[2] : Vector3.zero;
            Check(view != null && view.mesh.normals.Length == native.normals.Length && Math.Abs(expectedNormal.x - actualNormal.x) < .0001f && Math.Abs(expectedNormal.y - actualNormal.y) < .0001f
                && Math.Abs(expectedNormal.z - actualNormal.z) < .0001f, "captured mesh normals reach view");
            int created = client.mimicBeamCreated;
            Vector3[] vertexBuffer = view == null ? null : view.vertices, normalBuffer = view == null ? null : view.normals;
            Vector2[] uvBuffer = view == null ? null : view.uv;
            Color32[] colorBuffer = view == null ? null : view.colors;
            int[] indexBuffer = view == null ? null : view.triangles;
            int sentBefore = host.sent.Count;
            Mesh.GeometryReads = 0;
            for (int i = 1; i < 40; i++)
            {
                Time.unscaledTime = 10 + i * .001f;
                host.CaptureMimicBeam(15, actor, shooter, beam);
            }
            Check(Mesh.GeometryReads == 0 && host.sent.Count == sentBefore,
                "throttled callbacks read no native geometry arrays");
            for (int i = 0; i < 100; i++)
            {
                Time.unscaledTime += .06f;
                native.vertices[1].x += .015625f;
                host.sent.Clear();
                host.CaptureMimicBeam(15, actor, shooter, beam);
                DeliverLast(client, host, 15, false);
                client.TickMimicBeams(.05f);
            }
            Check(view != null && client.mimicBeamCreated == created && client.mimicBeamViews[15] == view
                && !view.gameObject.destroyed && !view.mesh.destroyed, "continuous frames reuse owned mesh view");
            Check(view != null && view.vertices == vertexBuffer && view.normals == normalBuffer && view.uv == uvBuffer
                && view.colors == colorBuffer && view.triangles == indexBuffer,
                "same topology reuses all five upload buffers");
            Check(view != null && Math.Abs(view.mesh.vertices[1].y - 11.125f) < .02f,
                "reused upload buffers still update moving geometry");
            var latest = Last(host);
            var resized = Multipart(BossChildrenWire.Key(collection.name), latest == null ? 1 : latest.Sequence + 1, 88);
            resized.EnemyId = 15;
            for (int i = 0; i < MimicBeamWire.FragmentCount(resized); i++)
                client.HandleMimicBeam(MimicBeamWire.Encode(resized, ProtocolRevision, i));
            client.TickMimicBeams(.05f);
            Check(view != null && view.vertices != vertexBuffer && view.vertices.Length == 88 && view.triangles.Length == 132,
                "topology change resizes upload buffers");
            // Keep the following native frame newer than the synthetic size-change frame.
            host.mimicBeamSequence = resized.Sequence;
            beam.gameObject.layer = 0;
            beam.GetComponent<MeshRenderer>().sortingOrder = 9;
            Time.unscaledTime += .06f;
            host.sent.Clear(); host.CaptureMimicBeam(15, actor, shooter, beam);
            DeliverLast(client, host, 15, true); client.TickMimicBeams(.05f);
            Check(view != null && view.gameObject.layer == 0 && view.renderer.sortingOrder == 9, "reused view retains exact default layer and new sorting");
            beam.GetComponent<tk2dBaseSprite>().spriteId = 2;
            Time.unscaledTime += .06f;
            host.sent.Clear(); host.CaptureMimicBeam(15, actor, shooter, beam);
            DeliverLast(client, host, 15, false); client.TickMimicBeams(.05f);
            Check(view != null && view.gameObject.destroyed && view.mesh.destroyed && view.material.destroyed
                && client.mimicBeamViews[15].authoredMaterial == collection.spriteDefinitions[2].material,
                "changed authored material disposes prior view");
            var failing = new EtgMultiplayerPlugin { IsClient = true };
            failing.AddEnemy(15, 0, 0);
            DeliverLast(failing, host, 15, false);
            Mesh.FailCreate = true;
            try { failing.TickMimicBeams(.05f); }
            finally { Mesh.FailCreate = false; }
            Check(Last(host) != null && failing.mimicBeamViews.Count == 0 && Material.LastCreated != null
                && Material.LastCreated.destroyed, "failed construction reclaims owned material");
            client.ClearMimicBeams(); host.ClearMimicBeams(); failing.ClearMimicBeams();
        }
        private static void BeholsterChecks()
        {
            var collection = Collection("Beholster_Authored_Beam_Collection");
            var host = new EtgMultiplayerPlugin { hosting = true };
            var actor = host.AddEnemy(20, 40, 50); actor.EnemyGuid = BeholsterBeamGuid;
            var owner = actor.gameObject.AddComponent<BeholsterController>();
            Component beam;
            host.AddBeamShooter(new GameObject("test-beam-factory").AddComponent<AIActor>(), collection, out beam);
            owner.LaserBeam = beam.GetComponent<BasicBeamController>();
            var prefab = new GameObject("authored-beholster").AddComponent<AIActor>();
            var prefabOwner = prefab.gameObject.AddComponent<BeholsterController>();
            prefabOwner.beamModule = new ProjectileModule();
            var projectile = new GameObject("authored-beholster-beam").AddComponent<Projectile>();
            projectile.gameObject.AddComponent<tk2dBaseSprite>().Collection = collection;
            prefabOwner.beamModule.projectiles.Add(projectile);
            EnemyDatabase.Prefabs[BeholsterBeamGuid] = prefab;
            Time.unscaledTime = 30; Instance = host;
            BeholsterBeamPostfix(owner);
            var captured = host.sent.Count == 0 ? null : Last(host);
            Check(captured != null && captured.Collection == BossChildrenWire.Key(collection.name),
                "beholster controller beam captured without AIBeamShooter");
            Check(actor.GetComponent<AIBeamShooter>() == null && owner.Starts == 0,
                "beholster observation never starts native attack");
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(20, -30, -40).EnemyGuid = BeholsterBeamGuid;
            if (captured != null) Deliver(client, host, 20, captured.Sequence, true);
            client.TickMimicBeams(.05f);
            Check(client.Visible(20) && client.mimicBeamViews[20].authoredMaterial == collection.spriteDefinitions[1].material,
                "beholster uses exact authored beam material");
            Check(client.mimicBeamViews.ContainsKey(20) && client.mimicBeamViews[20].mesh.vertices.Length == 12
                && client.mimicBeamViews[20].gameObject.GetComponent<BeamController>() == null
                && client.mimicBeamViews[20].gameObject.GetComponent<Projectile>() == null,
                "beholster pure mesh roundtrip excludes native damage");
            int before = host.sent.Count; Time.unscaledTime += .06f; host.TickMimicBeams(.05f);
            Check(host.sent.Count > before && Last(host).Flags != 0,
                "beholster polling repairs dropped sample");
            Instance = client; BeholsterBeamPostfix(owner);
            Check(client.sent.Count == 0 && owner.Starts == 0, "client beholster observer is inert");
            owner.LaserBeam = null; Instance = host; Time.unscaledTime += .06f; host.TickMimicBeams(.05f);
            var ceased = host.sent.Count == 0 ? null : Last(host);
            if (ceased != null) Deliver(client, host, 20, ceased.Sequence, false);
            client.TickMimicBeams(.05f);
            Check(ceased != null && ceased.Flags == 0 && !client.Visible(20), "beholster removed beam sends cease");
            actor.EnemyGuid = MimicBeamGuid; owner.LaserBeam = beam.GetComponent<BasicBeamController>();
            Time.unscaledTime += .06f; before = host.sent.Count; BeholsterBeamPostfix(owner);
            Check(host.sent.Count == before, "beholster hook rejects wrong native owner");
            client.ClearMimicBeams();
            Check(client.beholsterBeamTemplate == null && !prefab.gameObject.destroyed && !projectile.gameObject.destroyed,
                "beholster reset releases cache not authored assets");
            host.ClearMimicBeams(); EnemyDatabase.Prefabs.Clear();
        }
        private static void MetalGearRatFastBeamChecks()
        {
            var collection = Collection("MGR_FastBeam_Collection");
            var host = new EtgMultiplayerPlugin { hosting = true };
            var actor = host.AddEnemy(21, 10, 20); actor.EnemyGuid = MetalGearRatBeamGuid;
            Component beam;
            var primaryShooter = host.AddBeamShooter(actor, collection, out beam);
            var secondaryGo = new GameObject("mgr-beam-hold");
            var secondaryShooter = secondaryGo.AddComponent<AIBeamShooter>();
            Component secondaryBeam;
            host.AddBeamShooter(new GameObject("temp-actor").AddComponent<AIActor>(), collection, out secondaryBeam);
            secondaryShooter.SetBeam(secondaryBeam.GetComponent<BeamController>());
            var prefab = new GameObject("authored-mgr").AddComponent<AIActor>();
            var prefabShooter = prefab.gameObject.AddComponent<AIBeamShooter>();
            var projectile = new GameObject("authored-mgr-fastbeam").AddComponent<Projectile>();
            projectile.gameObject.AddComponent<tk2dBaseSprite>().Collection = collection;
            prefabShooter.beamProjectile = projectile;
            EnemyDatabase.Prefabs[MetalGearRatBeamGuid] = prefab;
            Time.unscaledTime = 40; Instance = host;
            MimicBeamShooterPostfix(primaryShooter);
            var captured = host.sent.Count == 0 ? null : Last(host);
            Check(captured != null && captured.Collection == BossChildrenWire.Key(collection.name),
                "metal gear rat primary fast beam captured");
            int countBeforeSecondary = host.sent.Count;
            Time.unscaledTime += .06f;
            MimicBeamShooterPostfix(secondaryShooter);
            Check(host.sent.Count == countBeforeSecondary, "secondary shooter without actor link does not capture");
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.AddEnemy(21, -10, -20).EnemyGuid = MetalGearRatBeamGuid;
            if (captured != null) Deliver(client, host, 21, captured.Sequence, true);
            client.TickMimicBeams(.05f);
            Check(client.Visible(21) && client.mimicBeamViews[21].authoredMaterial == collection.spriteDefinitions[1].material,
                "metal gear rat fast beam uses authored beam material");
            client.ClearMimicBeams(); host.ClearMimicBeams(); EnemyDatabase.Prefabs.Clear();
        }
        // Deliver a packet into an isolated host so its reassembler can read it back.
        private static EtgMultiplayerPlugin Injected(byte[] packet)
        {
            EtgMultiplayerPlugin fake = new EtgMultiplayerPlugin { hosting = true };
            fake.sent.Add(packet);
            return fake;
        }
    }
    public class RequiredBeamFreePartsProbe : UnityEngine.Component { }
}
