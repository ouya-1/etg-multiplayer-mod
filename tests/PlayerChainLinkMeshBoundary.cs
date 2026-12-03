using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial class Object
    {
        private string objectName;
        // In Unity a Component's name is its GameObject's name.  The product's
        // ProjectileMatches compares live/prefab names, so the model has to expose
        // the same identity instead of a per-component label.
        public virtual string name { get { return objectName; } set { objectName = value; } }
        public bool destroyed;
        public static readonly List<Object> Destroyed = new List<Object>();
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.destroyed = true;
            Destroyed.Add(value);
        }
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
    }
    public class GameObject : Object
    {
        public bool activeInHierarchy = true;
        public int layer = 8;
        public GameObject parent;
        public readonly List<GameObject> children = new List<GameObject>();
        public readonly List<Component> components = new List<Component>();
        public readonly Transform transform = new Transform();
        public GameObject() { }
        public GameObject(string label) { name = label; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T();
            component.gameObject = this;
            components.Add(component);
            return component;
        }
        public void SetParent(GameObject value)
        {
            if (parent != null) parent.children.Remove(this);
            parent = value;
            if (value != null) value.children.Add(this);
        }
        // Unity returns the object's own components first, then walks the children
        // in order.  The product's part index is the position in this enumeration,
        // so the fixture has to model the hierarchy, not a flat component bag.
        private void Collect<T>(List<T> output) where T : class
        {
            output.AddRange(components.OfType<T>());
            foreach (GameObject child in children) child.Collect(output);
        }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            Collect(found);
            return found.FirstOrDefault();
        }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        {
            List<T> found = new List<T>();
            Collect(found);
            return found.ToArray();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public override string name
        {
            get { return gameObject.name; }
            set { gameObject.name = value; }
        }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
        { return gameObject.GetComponentsInChildren<T>(includeInactive); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        { return gameObject.GetComponentInChildren<T>(includeInactive); }
        public void GetComponentsInChildren<T>(bool includeInactive, List<T> output) where T : class
        { output.Clear(); output.AddRange(GetComponentsInChildren<T>(includeInactive)); }
    }
    public class Transform
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 TransformPoint(Vector3 value)
        {
            double radians = rotation.zDegrees * Math.PI / 180;
            return position + new Vector3((float)(value.x * Math.Cos(radians) - value.y * Math.Sin(radians)),
                (float)(value.x * Math.Sin(radians) + value.y * Math.Cos(radians)), value.z);
        }
    }
    public struct Quaternion
    {
        public float zDegrees;
        public static Quaternion Euler(float pitch, float yaw, float roll)
        { return new Quaternion { zDegrees = roll }; }
        public static Vector3 operator *(Quaternion rotation, Vector3 point)
        {
            double radians = rotation.zDegrees * Math.PI / 180;
            return new Vector3((float)(point.x * Math.Cos(radians) - point.y * Math.Sin(radians)),
                (float)(point.x * Math.Sin(radians) + point.y * Math.Cos(radians)), point.z);
        }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : new Vector2(x / magnitude, y / magnitude); } }
        public static float Distance(Vector2 left, Vector2 right)
        { return (left - right).magnitude; }
        public static Vector2 operator -(Vector2 left, Vector2 right)
        { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scalar)
        { return new Vector2(value.x * scalar, value.y * scalar); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 back { get { return new Vector3(0, 0, -1); } }
        public static Vector3 right { get { return new Vector3(1, 0, 0); } }
        public static Vector3 Lerp(Vector3 start, Vector3 end, float amount)
        { return start + (end - start) * amount; }
        public static Vector3 operator *(Vector3 value, float scalar)
        { return new Vector3(value.x * scalar, value.y * scalar, value.z * scalar); }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator +(Vector3 left, Vector3 right)
        { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right)
        { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static bool operator ==(Vector3 left, Vector3 right)
        { return left.x == right.x && left.y == right.y && left.z == right.z; }
        public static bool operator !=(Vector3 left, Vector3 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector3 && this == (Vector3)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static implicit operator Color32(Color value)
        { return new Color32((byte)(value.r * 255), (byte)(value.g * 255), (byte)(value.b * 255), (byte)(value.a * 255)); }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte red, byte green, byte blue, byte alpha) { r = red; g = green; b = blue; a = alpha; }
        public static implicit operator Color(Color32 value)
        { return new Color(value.r / 255f, value.g / 255f, value.b / 255f, value.a / 255f); }
    }
    public class Shader : Object
    {
        public static Shader Find(string name) { return new Shader { name = name }; }
    }
    public class Material : Object
    {
        public Shader shader;
        public readonly Dictionary<string, float> floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public readonly List<string> writes = new List<string>();
        public Material() { }
        public Material(Shader sourceShader) { shader = sourceShader; }
        public Material(Material source)
        {
            name = source.name; shader = source.shader;
            foreach (KeyValuePair<string, float> entry in source.floats) floats.Add(entry.Key, entry.Value);
            foreach (KeyValuePair<string, Color> entry in source.colors) colors.Add(entry.Key, entry.Value);
        }
        public bool HasProperty(string property) { return floats.ContainsKey(property) || colors.ContainsKey(property); }
        public float GetFloat(string property) { return floats[property]; }
        public Color GetColor(string property) { return colors[property]; }
        public void SetFloat(string property, float value)
        {
            writes.Add(property);
            if (floats.ContainsKey(property)) floats[property] = value;
        }
        public void SetColor(string property, Color value)
        {
            writes.Add(property);
            if (colors.ContainsKey(property)) colors[property] = value;
        }
    }
    public class Renderer : Component
    {
        public bool enabled = true;
        public string sortingLayerName = "Player";
        public int sortingOrder;
        private Material currentMaterial;
        private bool instanced;
        public Material sharedMaterial
        {
            get { return currentMaterial; }
            set { currentMaterial = value; instanced = false; }
        }
        public Material material
        {
            get
            {
                if (!instanced) { currentMaterial = new Material(currentMaterial); instanced = true; }
                return currentMaterial;
            }
            set { currentMaterial = value; instanced = true; }
        }
    }
    public class MeshRenderer : Renderer { }
    public class MeshFilter : Component
    {
        // Unlike Renderer.material, MeshFilter.mesh is NOT an instancing accessor:
        // `mesh` and `sharedMesh` name the same Mesh object.  That is why the native
        // tk2dTiledSprite writing `GetComponent<MeshFilter>().mesh = ...`
        // (decompiled/tk2dTiledSprite.cs:99,235) is visible to the product reading
        // `filter.sharedMesh`.  The fixture keeps one backing field so a future reader
        // cannot accidentally "fix" a divergence that the engine does not have.
        public Mesh sharedMesh;
        public Mesh mesh
        {
            get { return sharedMesh; }
            set { sharedMesh = value; }
        }
    }
    public class Mesh : Object
    {
        private Vector3[] positions = new Vector3[0];
        private Vector2[] texcoords = new Vector2[0];
        private Color32[] colors = new Color32[0];
        private int[] indices = new int[0];
        public int subMeshCount = 1;
        public void GetTriangles(List<int> values, int submesh) { values.Clear(); values.AddRange(indices); }
        public void GetVertices(List<Vector3> values) { values.Clear(); values.AddRange(positions); }
        public void GetUVs(int channel, List<Vector2> values) { values.Clear(); values.AddRange(texcoords); }
        public void GetColors(List<Color32> values) { values.Clear(); values.AddRange(colors); }
        public int vertexCount { get { return positions.Length; } }
        public Vector3[] vertices { get { return (Vector3[])positions.Clone(); } set { positions = (Vector3[])value.Clone(); } }
        public Vector2[] uv { get { return (Vector2[])texcoords.Clone(); } set { texcoords = (Vector2[])value.Clone(); } }
        public Color32[] colors32 { get { return (Color32[])colors.Clone(); } set { colors = (Color32[])value.Clone(); } }
        public int[] triangles { get { return (int[])indices.Clone(); } set { indices = (int[])value.Clone(); } }
        public Vector3[] normals;
        public void Clear()
        {
            positions = new Vector3[0]; texcoords = new Vector2[0];
            colors = new Color32[0]; indices = new int[0];
        }
        public void MarkDynamic() { }
        public void RecalculateBounds() { }
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static int Max(int left, int right) { return Math.Max(left, right); }
        public static int CeilToInt(float value) { return (int)Math.Ceiling(value); }
        public static float PerlinNoise(float x, float y) { return 0.5f; }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Ceil(float value) { return (float)Math.Ceiling(value); }
        public static float Lerp(float start, float end, float amount) { return start + (end - start) * amount; }
    }
    public static class Random
    {
        public static float Range(float minimum, float maximum) { return (minimum + maximum) / 2; }
        public static Vector3 insideUnitSphere { get { return Vector3.zero; } }
    }
}

public class tk2dSpriteDefinition
{
    public Material material;
    public Vector2 texelSize = new Vector2(.0625f, .0625f);
    public Vector3 untrimmedBoundsDataExtents = new Vector3(.25f, .125f, 0);
    public Vector2[] uvs = { new Vector2(.1f, .2f), new Vector2(.8f, .2f),
        new Vector2(.1f, .9f), new Vector2(.8f, .9f) };
    public int[] indices = { 0, 3, 1, 2, 3, 0 };
}
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public tk2dSpriteDefinition[] spriteDefinitions;
}
public class tk2dBaseSprite : Component
{
    public enum Anchor { LowerLeft, LowerCenter, LowerRight, MiddleLeft, MiddleCenter, MiddleRight, UpperLeft, UpperCenter, UpperRight }
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public Color color = Color.white;
        public MeshRenderer renderer { get { return GetComponent<MeshRenderer>(); } }
    public tk2dSpriteDefinition GetCurrentSpriteDef()
    { return Collection == null ? null : Collection.spriteDefinitions[spriteId]; }
    public void UpdateZDepth()
    {
        Vector3 position = transform.position;
        position.z = position.y;
        transform.position = position;
    }
}
public class tk2dSprite : tk2dBaseSprite { }
public class tk2dTiledSprite : tk2dBaseSprite
{
    private Vector2 size = new Vector2(4, 2);
    public Vector2 dimensions
    {
        get { return size; }
        set
        {
            size = value;
            tk2dSpriteDefinition definition = Collection.spriteDefinitions[spriteId];
            int vertexCount, indexCount;
            tk2dSpriteGeomGen.GetTiledSpriteGeomDesc(out vertexCount, out indexCount, definition, size);
            Vector3[] vertices = new Vector3[vertexCount];
            Vector2[] uv = new Vector2[vertexCount];
            int[] indices = new int[indexCount];
            Vector3 center, extents;
            tk2dSpriteGeomGen.SetTiledSpriteGeom(vertices, uv, 0, out center, out extents,
                definition, new Vector3(1, 1, 1), size, Anchor.LowerLeft, 0, .5f);
            tk2dSpriteGeomGen.SetTiledSpriteIndices(indices, 0, 0, definition, size);
            // Same member the decompiled tk2dTiledSprite uses (MeshFilter.mesh).
            GetComponent<MeshFilter>().mesh = new Mesh
            {
                vertices = vertices,
                uv = uv,
                triangles = indices,
                colors32 = Enumerable.Repeat(new Color32((byte)(color.r * 255), (byte)(color.g * 255),
                    (byte)(color.b * 255), (byte)(color.a * 255)), vertexCount).ToArray()
            };
        }
    }
}
public class BraveBehaviour : Component
{
    public Projectile projectile { get { return GetComponent<Projectile>(); } }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    protected virtual void OnDestroy() { }
}
public class SpeculativeRigidbody
{
    public Vector2 UnitCenter;
    public Projectile projectile;
    public PixelCollider HitboxPixelCollider;
    public static implicit operator bool(SpeculativeRigidbody value) { return value != null; }
}
public class PixelCollider
{
    public Vector2 UnitBottomLeft, UnitDimensions;
}
public class Projectile : Component
{
    public PlayerController Owner;
    public Gun PossibleSourceGun;
    public tk2dSpriteAnimator spriteAnimator;
    public ushort sourceId;
    public string OwnerName { get { return "fixture-owner"; } }
    public tk2dBaseSprite sprite { get { return GetComponent<tk2dBaseSprite>(); } }
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public T[] GetComponentsInChildren<T>(bool includeInactive) where T : class
    { return gameObject.GetComponentsInChildren<T>(includeInactive); }
}
public class BeamController : Component { public Gun Gun; }
public class TrailController : Component
{
    public SpeculativeRigidbody specRigidbody;
    private void Start() { }
}
public class PlayerController : UnityEngine.Object
{
    public static bool tesla;
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Gun CurrentGun;
    public static bool AnyoneHasActiveBonusSynergy(CustomSynergyType synergy, out int count)
    {
        count = tesla ? 1 : 0;
        return tesla;
    }
}
public enum CustomSynergyType { TESLA_UNBOUND }
public partial class GameManager
{
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
}
public static class BraveMathCollege
{
    public static float Atan2Degrees(Vector2 value)
    { return (float)(Math.Atan2(value.y, value.x) * 180 / Math.PI); }
}
public static class ShaderCache
{
    public static Shader Acquire(string shader) { return new Shader { name = shader }; }
}
public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
    public static readonly List<AIActor> AllEnemies = new List<AIActor>();
}
public class EnemyState { }
public static class SpawnManager
{
    public static GameObject pooled;
    public static int spawns, despawns;
    public static Action<GameObject> beforeDespawn;
    public static GameObject SpawnVFX(GameObject prefab)
    {
        spawns++;
        GameObject instance = pooled;
        pooled = null;
        if (instance == null)
        {
            instance = new GameObject("spawned-link");
            instance.AddComponent<MeshFilter>();
            instance.AddComponent<MeshRenderer>();
            instance.AddComponent<tk2dTiledSprite>();
        }
        instance.activeInHierarchy = true;
        tk2dTiledSprite source = prefab.GetComponent<tk2dTiledSprite>();
        tk2dTiledSprite sprite = instance.GetComponent<tk2dTiledSprite>();
        sprite.Collection = source.Collection;
        sprite.spriteId = source.spriteId;
        sprite.color = source.color;
        sprite.renderer.sharedMaterial = source.renderer.sharedMaterial;
        sprite.dimensions = source.dimensions;
        return instance;
    }
    public static void Despawn(GameObject instance)
    {
        if (beforeDespawn != null) beforeDespawn(instance);
        despawns++;
        instance.activeInHierarchy = false;
        pooled = instance;
    }
}
public static class tk2dSpriteGeomGen
{
    public static void GetTiledSpriteGeomDesc(
        out int numVertices, out int numIndices, tk2dSpriteDefinition definition, Vector2 dimensions)
    {
        int columns = (int)Mathf.Ceil(dimensions.x * definition.texelSize.x
            / definition.untrimmedBoundsDataExtents.x);
        int rows = (int)Mathf.Ceil(dimensions.y * definition.texelSize.y
            / definition.untrimmedBoundsDataExtents.y);
        numVertices = columns * rows * 4;
        numIndices = columns * rows * 6;
    }
    public static void SetTiledSpriteGeom(Vector3[] positions, Vector2[] uv, int offset,
        out Vector3 boundsCenter, out Vector3 boundsExtents, tk2dSpriteDefinition definition,
        Vector3 scale, Vector2 dimensions, tk2dBaseSprite.Anchor anchor,
        float colliderOffsetZ, float colliderExtentZ)
    {
        boundsCenter = Vector3.zero;
        boundsExtents = Vector3.zero;
        int count = positions.Length / 4;
        for (int quad = 0; quad < count; quad++)
        {
            float x = quad % 8 * .25f;
            float y = quad / 8 * .125f;
            positions[quad * 4] = new Vector3(x, y, 0);
            positions[quad * 4 + 1] = new Vector3(x + .25f, y, 0);
            positions[quad * 4 + 2] = new Vector3(x, y + .125f, 0);
            positions[quad * 4 + 3] = new Vector3(x + .25f, y + .125f, 0);
            for (int i = 0; i < 4; i++) uv[quad * 4 + i] = definition.uvs[i];
        }
    }
    public static void SetTiledSpriteIndices(int[] indices, int offset, int vertexStart,
        tk2dSpriteDefinition definition, Vector2 dimensions)
    {
        for (int quad = 0; quad * 6 < indices.Length; quad++)
            for (int i = 0; i < 6; i++)
                indices[quad * 6 + i] = vertexStart + quad * 4 + definition.indices[i];
    }
}

namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle>
    {
        public int id;
        public PeerHandle(int value) { id = value; }
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object other) { return other is PeerHandle && Equals((PeerHandle)other); }
        public override int GetHashCode() { return id; }
        public static implicit operator PeerHandle(int value) { return new PeerHandle(value); }
        public static implicit operator int(PeerHandle value) { return value.id; }
    }
    public partial class EtgMultiplayerPlugin
    {
        private static readonly BindingFlags Hidden =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        private static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const int PlayerShotHeaderSize = 24;
        private const int PlayerShotSourceOffset = 20;
        private bool IsClient = true, hosting, sessionStarted = true, fixtureReady = true,
            perfP2Patched, ClientRecoveryBlocked;
        private byte mySlot = 1;
        private int manualPeer = 100, myFloor = 4, hostFloorCounter = 4;
        private uint currentEnvelopeBinding = 10, sessionEpoch = 1;
        private Guid wireSessionId = new Guid("0e850d01-24db-44fb-bff1-d3ad4ee1807c");
        private long teammateShotsEnded;
        // Identity of every counter/trace hook the real HandleWorldEnvelope touches.
        // The gates below are the product's own decisions; these members only keep
        // the real handler compiling inside the fixture.
        private long envelopeRejects, envelopeSessionRejects, wireSessionRejects, envelopeFloorRejects;
        private long envChunkEpochRejectsEver, envBeginEpochRejectsEver, envEndEpochRejectsEver;
        private long envDeathEpochRejectsEver, envRemoveEpochRejectsEver, envSessionGoopOpRejects;
        private long envChunkWireRejectsEver, envBeginWireRejectsEver, envEndWireRejectsEver;
        private long envFloorRejectsChunk, envChunkFloorRejectsEver, envBeginFloorRejectsEver;
        private long envEndFloorRejectsEver, envFloorGoopOpRejects, envSrcMismatch, envSrcMismatchChunk;
        private long envChunkToDispatch;
        private const byte MsgWorldEnvelope = 0x0F, MsgPlayerState = 0x01;
        private const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
        private const byte MsgGoopChunk = 0x4E, MsgGoopBaselineBegin = 0x4D, MsgGoopBaselineEnd = 0x4F;
        private const byte MsgEnemyDeath = 0x1A, MsgEnemyRemove = 0x11, MsgGoopOps = 0x48, MsgPlayerViewport = 0x7B;
        private enum FloorPacketTraceGate { Epoch, Wire, Floor, PoseRoute, Source, Dispatch }
        private void ProfileInvalidPacket(byte type) { }
        private void TraceFloorTransitionPacket(byte type, FloorPacketTraceGate gate) { }
        private void ViewportGateRejected(string name, string detail) { }
        private void ApplyEnvelopedRemotePose(byte[] packet, PeerHandle source, WireEnvelope envelope)
        { throw new InvalidOperationException("Pose is outside this fixture."); }
        private void HandleClientWorldPacket(byte[] packet, PeerHandle source) { }
        private void HandleWorldPacket(byte[] packet, PeerHandle source)
        {
            PlayerShotOwnerLease lease;
            if (packet[4] == MsgPlayerMesh) HandlePlayerMesh(packet, out lease);
            else if (packet[4] == MsgPlayerMeshEnds) HandlePlayerMeshEnds(packet, out lease);
        }
        private readonly List<byte[]> outgoing = new List<byte[]>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private sealed class Peer
        {
            public PeerHandle handle;
            public int assignedSlot;
            public uint originBinding = 10, highestPlayerMeshId;
            public bool recoveryRequired, transportRecoveryPending;
        }
        private Peer FindPeerBySlot(int slot)
        { return peers.Values.FirstOrDefault(peer => peer.assignedSlot == slot); }
        private long PerfP2MeshForgets;
        private sealed class PlayerShot
        {
            public PlayerShotOwnerLease ownerLease;
            public tk2dSprite visual;
            public AfterImageBoundary afterImage;
        }
        private sealed class AfterImageBoundary { public void Stop() { } }
        private readonly Dictionary<string, NetworkProjectile> playerShotTemplates =
            new Dictionary<string, NetworkProjectile>();
        private readonly HashSet<string> unknownPlayerShots = new HashSet<string>();
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
#if LINK_PART33
        private readonly CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        private readonly Dictionary<Projectile, int> firedShotSources = new Dictionary<Projectile, int>();
        private int PlayerShotSourceId(Projectile projectile)
        {
            int localId;
            return firedShotSources.TryGetValue(projectile, out localId) ? localId : -1;
        }
        private bool ShadowDrawsPlayerShot(PlayerController player, Projectile projectile) { return false; }
#endif
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private struct OffsetBoundary { public void Reset() { } }
        private readonly OffsetBoundary[] playerShotSourceOffset = new OffsetBoundary[4];
        private sealed class NetworkProjectile
        {
            public uint id, sequence;
            public int owner;
            public byte kind, module, variant;
            public ushort template, spriteId;
            public Vector3 position;
            public float lastPacket;
        }
        private static class PerfArms { public static bool Candidate(string name) { return false; } }
        private void PerfP2ForgetTrailSprites(Projectile projectile) { }
        private bool LocalVitalsReady() { return fixtureReady; }
        private bool CanCreateEnemyDummies() { return true; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private int CountAssigned() { return 1; }
        private const float ProjectileSnapshotInterval = 0.05f;
        private void SendTo(byte[] packet, PeerHandle target) { outgoing.Add((byte[])packet.Clone()); }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { outgoing.Add((byte[])packet.Clone()); }
        private void BroadcastWorldPacket(byte[] packet) { outgoing.Add((byte[])packet.Clone()); }
        private void LogBoth(string message) { }
        // Boundary: the fixture only carries player shots (kind 1/2).  The real
        // ResolvePlayerShotPrefab below does the whole template/module/variant/lookup
        // work; the enemy/trap arms of the product's ResolveProjectilePrefab are not
        // reachable for a kind 1/2 record and are therefore out of scope here.  If a
        // case ever sent another kind, this boundary returns null and the receiver
        // rejects it instead of silently resolving a wrong asset.
        private Projectile ResolveProjectilePrefab(NetworkProjectile shot, EnemyState owner)
        {
            return shot != null && (shot.kind == 1 || shot.kind == 2) ? ResolvePlayerShotPrefab(shot) : null;
        }
        private static void ResetRuntime()
        {
            StaticReferenceManager.AllProjectiles.Clear();
            UnityEngine.Object.Destroyed.Clear();
            SpawnManager.pooled = null;
            SpawnManager.spawns = SpawnManager.despawns = 0;
            SpawnManager.beforeDespawn = null;
            Time.unscaledTime = 1f;
            PlayerController.tesla = false;
        }
        private static void Check(bool condition, string name)
        {
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
            if (!condition) failures++;
        }
        private static string Safe(Exception error)
        {
            try { return error.GetType().FullName + ": " + error.Message; }
            catch { return "unprintable exception"; }
        }
        private static int failures;
        private static int cases;
        // The pre-fix frame has no part33 material fields: its 56-byte header
        // cannot carry them and CaptureLocalPlayerMesh never samples them.  These
        // accessors keep both controls compilable; on the baseline they report the
        // absence explicitly (NaN) instead of inventing a value, so every part33
        // material assertion fails for the real missing feature, not a compile
        // error and not a fixture-invented number.
#if LINK_PART33
        private static float FrameBlackBullet(PlayerMeshFrame frame) { return frame.blackBullet; }
        private static float FrameEmissiveColorPower(PlayerMeshFrame frame) { return frame.emissiveColorPower; }
        private static void SetFramePart33Material(PlayerMeshFrame frame, float blackBullet, float colorPower)
        { frame.blackBullet = blackBullet; frame.emissiveColorPower = colorPower; }
        private static bool FrameCarriesPart33Material() { return true; }
#else
        private static float FrameBlackBullet(PlayerMeshFrame frame) { return float.NaN; }
        private static float FrameEmissiveColorPower(PlayerMeshFrame frame) { return float.NaN; }
        private static void SetFramePart33Material(PlayerMeshFrame frame, float blackBullet, float colorPower) { }
        private static bool FrameCarriesPart33Material() { return false; }
#endif
        // Absence must fail an assertion, never throw a dictionary KeyNotFound.
        private static LocalPlayerMesh Local(EtgMultiplayerPlugin sender, MeshFilter filter)
        {
            LocalPlayerMesh local = null;
            return filter != null && sender.localPlayerMeshes.TryGetValue(filter, out local) ? local : null;
        }
        private static bool Readable(EtgMultiplayerPlugin sender, MeshFilter filter)
        {
            LocalPlayerMesh local = Local(sender, filter);
            return local != null && EtgMultiplayerPlugin.ReadLocalPlayerMesh(filter, local);
        }
        private static void Case(string name, Action body)
        {
            cases++;
            try { ResetRuntime(); body(); Console.WriteLine("PASS " + name); }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FAIL " + name + " :: " + Safe(error)
                    + (string.IsNullOrEmpty(error.StackTrace) ? "" : " | " + error.StackTrace.Replace('\n', ' ')));
            }
            finally { Instance = null; }
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static Mesh MakeMesh(int vertices)
        {
            Mesh mesh = new Mesh
            {
                vertices = new Vector3[vertices],
                uv = new Vector2[vertices],
                colors32 = Enumerable.Repeat(new Color32(255, 255, 255, 255), vertices).ToArray(),
                triangles = new int[vertices / 4 * 6]
            };
            Vector3[] positions = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            Color32[] colors = mesh.colors32;
            int[] indices = mesh.triangles;
            for (int i = 0; i < vertices; i++)
            {
                positions[i] = new Vector3(i / 4 * .125f + (i % 2 == 1 ? .125f : 0),
                    i % 4 >= 2 ? .125f : 0, 0);
                uvs[i] = new Vector2(i % 2, i % 4 >= 2 ? 1 : 0);
                colors[i] = new Color32(255, 255, 255, 255);
            }
            int[] pattern = { 0, 3, 1, 2, 3, 0 };
            for (int i = 0; i < indices.Length; i++) indices[i] = i / 6 * 4 + pattern[i % 6];
            mesh.vertices = positions; mesh.uv = uvs; mesh.colors32 = colors; mesh.triangles = indices;
            return mesh;
        }
        private static tk2dSpriteCollectionData Collection(string label, Material material)
        {
            return new tk2dSpriteCollectionData
            {
                name = label,
                spriteDefinitions = new[] { new tk2dSpriteDefinition { material = material } }
            };
        }
        private static Projectile Prefab(ushort id, tk2dSpriteCollectionData collection,
            Material rootMaterial, Material linkMaterial)
        {
            // The gun lookup the product uses is PickupObjectDatabase.GetById(template);
            // the prefab has to be reachable through a real Gun, not a fixture-only map.
            Gun gun = new Gun { PickupObjectId = id };
            PickupObjectDatabase.Guns[id] = gun;
            gun.singleModule = new ProjectileModule();
            GameObject root = new GameObject("prefab-" + id);
            Projectile projectile = root.AddComponent<Projectile>();
            projectile.sourceId = id;
            projectile.PossibleSourceGun = gun;
            MeshFilter rootFilter = root.AddComponent<MeshFilter>();
            MeshRenderer rootRenderer = root.AddComponent<MeshRenderer>();
            tk2dSprite rootSprite = root.AddComponent<tk2dSprite>();
            rootSprite.Collection = collection;
            rootSprite.spriteId = 0;
            rootFilter.sharedMesh = MakeMesh(4);
            rootRenderer.sharedMaterial = rootMaterial;
            gun.singleModule.projectiles.Add(projectile);
            GameObject link = new GameObject("link-prefab-" + id);
            MeshFilter linkFilter = link.AddComponent<MeshFilter>();
            MeshRenderer linkRenderer = link.AddComponent<MeshRenderer>();
            tk2dTiledSprite linkSprite = link.AddComponent<tk2dTiledSprite>();
            linkSprite.Collection = collection;
            linkSprite.spriteId = 0;
            linkRenderer.sharedMaterial = linkMaterial;
            linkSprite.dimensions = new Vector2(32, 8);
            ChainLightningModifier modifier = root.AddComponent<ChainLightningModifier>();
            modifier.LinkVFXPrefab = link;
            return projectile;
        }
        private static Projectile LiveLink(Projectile prefab, PlayerController owner, Vector2 start, Vector2 end)
        {
            GameObject root = new GameObject("live-projectile");
            Projectile projectile = root.AddComponent<Projectile>();
            projectile.sourceId = prefab.sourceId;
            projectile.Owner = owner;
            // The gun that fired the shot stamps the live projectile; the product's
            // DescribePlayerShot and the receiver's resolver both go through it.
            projectile.PossibleSourceGun = prefab.PossibleSourceGun;
            MeshFilter rootFilter = root.AddComponent<MeshFilter>();
            MeshRenderer rootRenderer = root.AddComponent<MeshRenderer>();
            tk2dSprite rootSprite = root.AddComponent<tk2dSprite>();
            rootSprite.Collection = prefab.sprite.Collection;
            rootSprite.spriteId = 0;
            rootFilter.sharedMesh = MakeMesh(4);
            rootRenderer.sharedMaterial = prefab.sprite.renderer.sharedMaterial;
            projectile.specRigidbody.UnitCenter = start;
            ChainLightningModifier modifier = root.AddComponent<ChainLightningModifier>();
            modifier.LinkVFXPrefab = prefab.GetComponent<ChainLightningModifier>().LinkVFXPrefab;
            Projectile target = new GameObject("target").AddComponent<Projectile>();
            target.specRigidbody.UnitCenter = end;
            modifier.ForcedLinkProjectile = target;
            modifier.UseForcedLinkProjectile = true;
            SeedDescription(projectile);
            return projectile;
        }
        private static void SeedDescription(Projectile projectile)
        {
            // Nothing to seed: the live projectile carries PossibleSourceGun and the
            // real DescribePlayerShot looks the gun up through PickupObjectDatabase.
        }
        private static MethodInfo Native(string name)
        {
            MethodInfo method = AccessTools.Method(typeof(ChainLightningModifier), name);
            if (method == null) throw new MissingMethodException("ChainLightningModifier", name);
            return method;
        }
        private static void NativeUpdate(ChainLightningModifier modifier, Projectile target)
        { Native("UpdateLinkToProjectile").Invoke(modifier, new object[] { target }); }
        private static void NativeClear(ChainLightningModifier modifier)
        { Native("ClearLink").Invoke(modifier, null); }
        private static void PostRigidbody(ChainLightningModifier modifier)
        {
            MethodInfo method = AccessTools.Method(typeof(ChainLightningModifier), "PostRigidbodyUpdate");
            Projectile target = (Projectile)modifier.GetType().GetField("ForcedLinkProjectile", Hidden).GetValue(modifier);
            if (target != null) NativeUpdate(modifier, target); else NativeClear(modifier);
        }
        private static int NativeUpdates(ChainLightningModifier modifier)
        { return SpawnManager.spawns; }
        private static EtgMultiplayerPlugin Sender(Projectile prefab)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { fixtureReady = true };
            Instance = plugin;
            return plugin;
        }
        private static EtgMultiplayerPlugin Receiver(int slot = 1)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin
            {
                IsClient = true,
                mySlot = 2,
                fixtureReady = true,
                currentEnvelopeBinding = 10,
                sessionStarted = true,
                sessionEpoch = 1
            };
            plugin.remotePlayers[slot] = new Peer
            {
                handle = new PeerHandle(100),
                assignedSlot = slot,
                originBinding = 10
            };
            plugin.wireSessionId = new Guid("0e850d01-24db-44fb-bff1-d3ad4ee1807c");
            Instance = plugin;
            return plugin;
        }
        // Gate cases enter through the product's real 36-byte world envelope: the
        // session/epoch/wire-session/floor/source decisions all happen there, and
        // HandlePlayerMesh never sees a packet that fails them.
        private static long EnvelopeRejects(EtgMultiplayerPlugin receiver)
        {
            return receiver.envelopeFloorRejects + receiver.envelopeSessionRejects
                + receiver.wireSessionRejects + receiver.envSrcMismatch;
        }
        private static bool DeliverEnvelope(EtgMultiplayerPlugin receiver, byte[] packet,
            int slot = 1, ushort floor = 4, uint binding = 10, uint epoch = 1, Guid? wire = null)
        {
            Peer peer;
            if (!receiver.remotePlayers.TryGetValue(slot, out peer))
                receiver.remotePlayers[slot] = peer = new Peer {
                    handle = new PeerHandle(100), assignedSlot = slot, originBinding = binding };
            byte[] envelope = EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, floor,
                epoch, wire ?? receiver.wireSessionId, binding);
            receiver.HandleWorldEnvelope(envelope, peer.handle);
            return receiver.teammateMeshes.Count > 0 || receiver.pendingPlayerMeshes.Count > 0;
        }
        private static MeshFilter LinkFilter(ChainLightningModifier modifier)
        {
            tk2dTiledSprite link = Link(modifier);
            return link == null ? null : link.GetComponent<MeshFilter>();
        }
        private static tk2dTiledSprite Link(ChainLightningModifier modifier)
        {
            return (tk2dTiledSprite)typeof(ChainLightningModifier)
                .GetField("m_extantLink", Hidden).GetValue(modifier);
        }
        private static void LiveLinkCapture(EtgMultiplayerPlugin sender, Projectile live,
            NetworkProjectile description, tk2dBaseSprite sprite, byte part)
        {
            MethodInfo capture = typeof(EtgMultiplayerPlugin).GetMethod("CaptureLocalPlayerMesh", Hidden);
            ParameterInfo[] parameters = capture.GetParameters();
            // The pre-fix signature has no explicit part argument: it derives the part
            // from the sprite's collection.  Pass exactly the parameters the compiled
            // product declares so a baseline case reports the behaviour, not a
            // reflection arity error.
            if (parameters.Length == 3)
                capture.Invoke(sender, new object[] { live, sprite, description });
            else
                capture.Invoke(sender, new object[] { live, sprite, description, part });
        }
        private static void RunCases()
        {
            tk2dSpriteCollectionData collection = Collection("collection-shared",
                new Material { shader = new Shader { name = "Brave/Enemy Projectile Emissive" } });
            Material rootMaterial = new Material { shader = new Shader { name = "tk2d/CutoutVertexColorTintableTilted" } };
            Material linkMaterial = new Material { shader = new Shader { name = "Brave/Enemy Projectile Emissive" } };
            linkMaterial.floats["_EmissivePower"] = 38;
            linkMaterial.floats["_BlackBullet"] = 0;
            linkMaterial.floats["_EmissiveColorPower"] = 7;
            collection.spriteDefinitions[0].material.floats["_EmissivePower"] = 38;
            collection.spriteDefinitions[0].material.floats["_BlackBullet"] = 0;
            collection.spriteDefinitions[0].material.floats["_EmissiveColorPower"] = 7;
                Projectile prefab = Prefab(330, collection, rootMaterial, linkMaterial);
            PlayerController owner = new PlayerController();
            GameManager.Instance = new GameManager { PrimaryPlayer = owner };

            Case("native-create-part33-root-same-collection", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                MeshFilter filter = LinkFilter(modifier);
                Require(filter != null && filter.gameObject != live.gameObject,
                    "native UpdateLinkToProjectile produced no real spawned link");
                LocalPlayerMesh link = Local(sender, filter);
                Require(link != null && link.frame.part == 33,
                    "postfix registered the spawned link as explicit part33");
                Require(link.collection == collection,
                    "the link and projectile root share the same collection");
            });
            Case("native-create-reuses-one-link", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                NativeUpdate(modifier, modifier.ForcedLinkProjectile);
                tk2dTiledSprite first = Link(modifier);
                NativeUpdate(modifier, modifier.ForcedLinkProjectile);
                Require(first != null && ReferenceEquals(first, Link(modifier))
                    && sender.localPlayerMeshes.Count == 1,
                    "repeated native update created or registered a second link");
            });
            Case("native-create-default-material", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                MeshFilter filter = LinkFilter(modifier);
                Material material = Link(modifier).GetComponent<Renderer>().material;
                LocalPlayerMesh local = Local(sender, filter);
                Require(local != null && EtgMultiplayerPlugin.ReadLocalPlayerMesh(filter, local)
                    && FrameBlackBullet(local.frame) == 0
                    && FrameEmissiveColorPower(local.frame) == 7,
                    "default link did not sample the prefab's actual material");
                Require(material.GetFloat("_BlackBullet") == 0 && material.GetFloat("_EmissiveColorPower") == 7,
                    "default branch unexpectedly wrote the prefab material");
            });
            Case("native-create-tesla-material", delegate {
                PlayerController.tesla = true;
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                Material material = Link(modifier).GetComponent<Renderer>().material;
                Require(material.GetFloat("_BlackBullet") == .15f && material.GetFloat("_EmissiveColorPower") == .1f,
                    "native TESLA_UNBOUND branch did not write the cloned link material");
                MeshFilter filter = LinkFilter(modifier);
                LocalPlayerMesh local = Local(sender, filter);
                Require(local != null && EtgMultiplayerPlugin.ReadLocalPlayerMesh(filter, local)
                    && FrameBlackBullet(local.frame) == .15f
                    && FrameEmissiveColorPower(local.frame) == .1f,
                    "part33 capture did not read the native TESLA values");
            });
            Case("native-create-damages-players-material", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                modifier.DamagesPlayers = true;
                PostRigidbody(modifier);
                Material material = Link(modifier).GetComponent<Renderer>().material;
                Require(material.GetFloat("_BlackBullet") == .995f && material.GetFloat("_EmissiveColorPower") == 4.9f,
                    "native DamagesPlayers branch did not write the cloned link material");
                MeshFilter filter = LinkFilter(modifier);
                LocalPlayerMesh local = Local(sender, filter);
                Require(local != null && EtgMultiplayerPlugin.ReadLocalPlayerMesh(filter, local)
                    && FrameBlackBullet(local.frame) == .995f
                    && FrameEmissiveColorPower(local.frame) == 4.9f,
                    "part33 capture did not read the native DamagesPlayers values");
            });
            Case("native-create-tesla-only-on-first-link", delegate {
                PlayerController.tesla = false;
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                PlayerController.tesla = true;
                NativeUpdate(modifier, modifier.ForcedLinkProjectile);
                Material material = Link(modifier).GetComponent<Renderer>().material;
                Require(material.GetFloat("_BlackBullet") == 0 && material.GetFloat("_EmissiveColorPower") == 7,
                    "TESLA branch rewrote an existing link instead of only the first creation");
            });
            Case("link-29-missing-black-bullet", delegate {
                Material noBlack = new Material { shader = new Shader { name = "Brave/LitTk2dCustomFalloffTiltedCutoutEmissive" } };
                noBlack.floats["_EmissivePower"] = 42;
                noBlack.floats["_EmissiveColorPower"] = 7;
                tk2dSpriteCollectionData c29 = Collection("collection-29", new Material(noBlack));
                Projectile p29 = Prefab(29, c29, rootMaterial, noBlack);
                EtgMultiplayerPlugin sender = Sender(p29);
                Projectile live = LiveLink(p29, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                MeshFilter filter = LinkFilter(modifier);
                Material material = Link(modifier).GetComponent<Renderer>().material;
                Require(!material.floats.ContainsKey("_BlackBullet"),
                    "29 model unexpectedly acquired a _BlackBullet property");
                LocalPlayerMesh local = Local(sender, filter);
                Require(local != null && EtgMultiplayerPlugin.ReadLocalPlayerMesh(filter, local)
                    && FrameBlackBullet(local.frame) == 0
                    && FrameEmissiveColorPower(local.frame) == 7,
                    "29 wire placeholder or color power changed");
            });
            Case("link-330-zero-black-bullet", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                MeshFilter filter = LinkFilter(modifier);
                Material material = Link(modifier).GetComponent<Renderer>().material;
                Require(material.floats.ContainsKey("_BlackBullet") && material.GetFloat("_BlackBullet") == 0
                    && material.GetFloat("_EmissiveColorPower") == 7,
                    "330 default material values changed");
                LocalPlayerMesh local = Local(sender, filter);
                Require(local != null && EtgMultiplayerPlugin.ReadLocalPlayerMesh(filter, local)
                    && FrameBlackBullet(local.frame) == 0
                    && FrameEmissiveColorPower(local.frame) == 7,
                    "330 native values did not reach the captured frame");
            });
            Case("native-clear-unregisters-before-despawn", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                MeshFilter filter = LinkFilter(modifier);
                LocalPlayerMesh registered = Local(sender, filter);
                Require(registered != null, "link was not registered before clear");
                uint linkId = registered.frame.shot.id;
                bool trackedDuringDespawn = true;
                SpawnManager.beforeDespawn = delegate { trackedDuringDespawn = sender.localPlayerMeshes.ContainsKey(filter); };
                NativeClear(modifier);
                Require(!trackedDuringDespawn && SpawnManager.despawns == 1,
                    "ClearLink prefix did not unregister before the real despawn");
                Require(sender.localPlayerMeshes.Count == 0, "cleared link stayed registered");
                // ForgetLocalPlayerMesh queues the End by the *registered id*, one
                // second out.  Assert both the identity and the deadline.
                float deadline;
                Require(sender.pendingPlayerMeshEnds.TryGetValue(linkId, out deadline)
                    && deadline > Time.unscaledTime
                    && deadline <= Time.unscaledTime + 1.01f,
                    "ClearLink did not queue the existing link id with its one-second End deadline");
            });
            Case("native-clear-then-fresh-link-new-id", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                MeshFilter first = LinkFilter(modifier);
                LocalPlayerMesh firstLocal = Local(sender, first);
                Require(firstLocal != null, "link was not registered before clear");
                uint firstId = firstLocal.frame.shot.id;
                NativeClear(modifier);
                Time.unscaledTime = 2f;
                PostRigidbody(modifier);
                MeshFilter second = LinkFilter(modifier);
                Require(second != null && sender.localPlayerMeshes.ContainsKey(second)
                    && sender.localPlayerMeshes[second].frame.shot.id != firstId,
                    "fresh link after clear reused the retired registration or id (pooled MeshFilter reuse allowed)");
            });
            Case("native-owner-foreign-rejected", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                PlayerController foreign = new PlayerController();
                Projectile live = LiveLink(prefab, foreign, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                Require(LinkFilter(modifier) != null && sender.localPlayerMeshes.Count == 0,
                    "foreign-owned native link entered the local player mesh");
            });
            Case("native-owner-not-ready-rejected", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                sender.fixtureReady = false;
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                Require(LinkFilter(modifier) != null && sender.localPlayerMeshes.Count == 0,
                    "not-ready sender registered a native link");
            });
            // Part 0 is the product's own label for "a sprite that shares the root
            // body's collection" (see DiscoverLocalPlayerMeshes + CaptureLocalPlayerMesh:
            // the live body itself is skipped because 0x77 carries it, and a
            // same-collection child falls through to part 0).  This case therefore
            // proves that the new part33 link does not displace a part0 same-collection
            // sprite; it does NOT claim anything about the skipped root body.
            Case("part0-same-collection-not-displaced", delegate {
                EtgMultiplayerPlugin sender = Sender(prefab);
                Projectile live = LiveLink(prefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                ChainLightningModifier modifier = live.GetComponent<ChainLightningModifier>();
                PostRigidbody(modifier);
                // DiscoverLocalPlayerMeshes deliberately skips the *body* sprite (that is
                // the 0x77 shot channel's job); part 0 is the case where an extra child
                // shares the root's collection and is therefore not distinguishable by
                // collection.  Model exactly that and use the real discovery pass.
                GameObject sameCollectionChild = new GameObject("live-child-same-collection");
                sameCollectionChild.SetParent(live.gameObject);
                MeshFilter sameFilter = sameCollectionChild.AddComponent<MeshFilter>();
                MeshRenderer sameRenderer = sameCollectionChild.AddComponent<MeshRenderer>();
                tk2dSprite sameSprite = sameCollectionChild.AddComponent<tk2dSprite>();
                sameSprite.Collection = prefab.sprite.Collection;
                sameFilter.sharedMesh = MakeMesh(4);
                sameRenderer.sharedMaterial = rootMaterial;
                StaticReferenceManager.AllProjectiles.Add(live);
                sender.DiscoverLocalPlayerMeshes();
                LocalPlayerMesh part0 = sender.localPlayerMeshes.Values
                    .FirstOrDefault(local => local.frame.part == 0);
                LocalPlayerMesh part33 = sender.localPlayerMeshes.Values
                    .FirstOrDefault(local => local.frame.part == 33);
                Require(sender.localPlayerMeshes.Count == 2 && part0 != null && part33 != null
                    && ReferenceEquals(part0.sprite, sameSprite)
                    && !ReferenceEquals(part0.sprite, live.sprite)
                    && part0.collection == prefab.sprite.Collection
                    && part33.sprite.GetComponent<MeshFilter>() != sameFilter,
                    "part0 same-collection child capture changed or was displaced by the new link");
            });
            // Part numbers are the 1-based position in
            // GetComponentsInChildren<tk2dBaseSprite>(true), and the root sprite is
            // position 0, so the first real child is part 2 - not part 1.  The
            // receiver resolves the same way (sprites[part - 1]) on the same prefab.
            Case("part2-first-child-regression", delegate {
                tk2dSpriteCollectionData rootCollection = Collection("collection-root-331", rootMaterial);
                tk2dSpriteCollectionData childCollection = Collection("collection-child-331", rootMaterial);
                Projectile childPrefab = Prefab(331, rootCollection, rootMaterial, linkMaterial);
                GameObject child = new GameObject("child");
                child.SetParent(childPrefab.gameObject);
                MeshFilter childFilter = child.AddComponent<MeshFilter>();
                MeshRenderer childRenderer = child.AddComponent<MeshRenderer>();
                tk2dSprite childSprite = child.AddComponent<tk2dSprite>();
                childSprite.Collection = childCollection;
                childFilter.sharedMesh = MakeMesh(4);
                childRenderer.sharedMaterial = rootMaterial;
                EtgMultiplayerPlugin sender = Sender(childPrefab);
                Projectile live = LiveLink(childPrefab, owner, new Vector2(1, 2), new Vector2(5, 2));
                // The child lives on the live projectile's own hierarchy, and the
                // discovery pass is the real one.
                GameObject liveChild = new GameObject("live-child");
                liveChild.SetParent(live.gameObject);
                MeshFilter liveChildFilter = liveChild.AddComponent<MeshFilter>();
                MeshRenderer liveChildRenderer = liveChild.AddComponent<MeshRenderer>();
                tk2dSprite liveChildSprite = liveChild.AddComponent<tk2dSprite>();
                liveChildSprite.Collection = childCollection;
                liveChildFilter.sharedMesh = MakeMesh(4);
                liveChildRenderer.sharedMaterial = rootMaterial;
                StaticReferenceManager.AllProjectiles.Add(live);
                sender.DiscoverLocalPlayerMeshes();
                // The live root body is skipped by design, so only the child is here.
                Require(sender.localPlayerMeshes.Count == 1
                    && sender.localPlayerMeshes.Values.Single().frame.part == 2,
                    "first child capture changed from part2");
            });
            Case("part32-child-boundary", delegate {
                tk2dSpriteCollectionData rootCollection = Collection("collection-root-332", rootMaterial);
                Projectile wide = Prefab(332, rootCollection, rootMaterial, linkMaterial);
                EtgMultiplayerPlugin sender = Sender(wide);
                // CaptureLocalPlayerMesh scans GetComponentsInChildren<tk2dBaseSprite>
                // (root sprite first) and only indexes candidates 0..31, i.e. parts
                // 1..32.  Root is candidate 0, so 31 children put the last child at
                // index 31 (part 32) and a 32nd child at index 32 is outside the scan.
                // The product maps a live child back to the *prefab's* candidate index
                // by collection identity, so both hierarchies must reference the same
                // tk2dSpriteCollectionData objects.
                tk2dSpriteCollectionData[] childCollections = new tk2dSpriteCollectionData[31];
                for (int i = 0; i < childCollections.Length; i++)
                    childCollections[i] = Collection("collection-child-332-" + i, rootMaterial);
                tk2dSpriteCollectionData outsideCollection = Collection("collection-outside-332", rootMaterial);
                tk2dSprite boundary = null, outside = null;
                for (int i = 0; i < 31; i++)
                {
                    GameObject child = new GameObject("child-" + i);
                    child.SetParent(wide.gameObject);
                    MeshFilter filter = child.AddComponent<MeshFilter>();
                    MeshRenderer renderer = child.AddComponent<MeshRenderer>();
                    tk2dSprite sprite = child.AddComponent<tk2dSprite>();
                    sprite.Collection = childCollections[i];
                    filter.sharedMesh = MakeMesh(4);
                    renderer.sharedMaterial = rootMaterial;
                    if (i == 30) boundary = sprite;
                }
                GameObject outsideChild = new GameObject("child-outside");
                outsideChild.SetParent(wide.gameObject);
                MeshFilter outsideFilter = outsideChild.AddComponent<MeshFilter>();
                MeshRenderer outsideRenderer = outsideChild.AddComponent<MeshRenderer>();
                outside = outsideChild.AddComponent<tk2dSprite>();
                outside.Collection = outsideCollection;
                outsideFilter.sharedMesh = MakeMesh(4);
                outsideRenderer.sharedMaterial = rootMaterial;
                Projectile live = LiveLink(wide, owner, new Vector2(1, 2), new Vector2(5, 2));
                // The indexed candidates have to sit on the live projectile: the real
                // discovery walks the *live* hierarchy and then maps each collection
                // back to the prefab's candidate index.
                for (int i = 0; i < 31; i++)
                {
                    GameObject liveChild = new GameObject("live-child-" + i);
                    liveChild.SetParent(live.gameObject);
                    MeshFilter filter = liveChild.AddComponent<MeshFilter>();
                    MeshRenderer renderer = liveChild.AddComponent<MeshRenderer>();
                    tk2dSprite sprite = liveChild.AddComponent<tk2dSprite>();
                    sprite.Collection = childCollections[i];
                    filter.sharedMesh = MakeMesh(4);
                    renderer.sharedMaterial = rootMaterial;
                }
                GameObject outsideLive = new GameObject("live-child-outside");
                outsideLive.SetParent(live.gameObject);
                MeshFilter outsideLiveFilter = outsideLive.AddComponent<MeshFilter>();
                MeshRenderer outsideLiveRenderer = outsideLive.AddComponent<MeshRenderer>();
                tk2dSprite outsideLiveSprite = outsideLive.AddComponent<tk2dSprite>();
                outsideLiveSprite.Collection = outside.Collection;
                outsideLiveFilter.sharedMesh = MakeMesh(4);
                outsideLiveRenderer.sharedMaterial = rootMaterial;
                StaticReferenceManager.AllProjectiles.Add(live);
                sender.DiscoverLocalPlayerMeshes();
                Require(sender.localPlayerMeshes.Count == 31
                    && sender.localPlayerMeshes.Values.Any(local => local.frame.part == 32)
                    && sender.localPlayerMeshes.Values.All(local => local.frame.part <= 32),
                    "32nd indexed child candidate did not capture as part32");
                Require(sender.localPlayerMeshes.Values.All(local => local.collection != outside.Collection),
                    "outside child candidate was mistakenly registered");
            });
            Case("invalid-part34-rejected", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 34);
                PlayerShotOwnerLease lease;
                Require(!receiver.HandlePlayerMesh(packet, out lease) && receiver.teammateMeshes.Count == 0,
                    "part34 was accepted");
            });
            Case("invalid-part33-nan-black-bullet", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33);
                Array.Copy(BitConverter.GetBytes(float.NaN), 0, packet, 56, 4);
                PlayerShotOwnerLease lease;
                Require(!receiver.HandlePlayerMesh(packet, out lease) && receiver.teammateMeshes.Count == 0,
                    "NaN _BlackBullet was accepted");
            });
            Case("invalid-part33-infinite-color-power", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33);
                Array.Copy(BitConverter.GetBytes(float.PositiveInfinity), 0, packet, 60, 4);
                PlayerShotOwnerLease lease;
                Require(!receiver.HandlePlayerMesh(packet, out lease) && receiver.teammateMeshes.Count == 0,
                    "infinite _EmissiveColorPower was accepted");
            });
            Case("invalid-part33-out-of-range-material", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33);
                Array.Copy(BitConverter.GetBytes(50001f), 0, packet, 56, 4);
                PlayerShotOwnerLease lease;
                Require(!receiver.HandlePlayerMesh(packet, out lease) && receiver.teammateMeshes.Count == 0,
                    "out-of-range _BlackBullet was accepted");
            });
            Case("same-sequence-material-conflict", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33, 76);
                PlayerShotOwnerLease lease;
                Require(receiver.HandlePlayerMesh(packet, out lease), "first fragment was rejected");
                Require(receiver.pendingPlayerMeshes.Count == 1,
                    "multi-fragment frame did not stay pending");
                byte[] duplicate = (byte[])packet.Clone();
                Require(receiver.HandlePlayerMesh(duplicate, out lease),
                    "identical duplicate chunk was not acknowledged");
                // The duplicate really did re-enter SameMeshFragment (chunk 0 was
                // already received): the frame is still one chunk, never two, and no
                // conflict was counted.  If the product had treated it as a fresh
                // chunk the frame would have committed here instead of staying pending.
                PlayerMeshFrame stillPending = receiver.pendingPlayerMeshes.Values.Single();
                Require(stillPending.chunks == 1 && stillPending.received[0] && !stillPending.received[1]
                    && receiver.meshConflictRejects == 0 && receiver.teammateMeshes.Count == 0,
                    "duplicate chunk did not take the same-fragment acknowledgement path");
                byte[] conflict = (byte[])packet.Clone();
                Array.Copy(BitConverter.GetBytes(0.995f), 0, conflict, 56, 4);
                Array.Copy(BitConverter.GetBytes(4.9f), 0, conflict, 60, 4);
                // SameMeshPayload rejects one (id, sequence) carrying two different
                // part33 materials; the original pending frame must survive intact.
                Require(!receiver.HandlePlayerMesh(conflict, out lease)
                    && receiver.teammateMeshes.Count == 0 && receiver.pendingPlayerMeshes.Count == 1,
                    "same-sequence material conflict did not reject the frame");
                // Metadata conflicts are caught before the chunk check, so this must
                // NOT be a SameMeshFragment (vertex) rejection.
                Require(receiver.meshConflictRejects == 0,
                    "material conflict was rejected as a vertex-fragment conflict instead");
                Require(receiver.HandlePlayerMesh(SecondPacket(prefab, 1, 1, 33, 76), out lease)
                    && receiver.teammateMeshes.Count == 1
                    && FrameBlackBullet(receiver.teammateMeshes.Values.Single().frame) == 0,
                    "conflicting material displaced the original pending frame");
            });
            Case("same-sequence-vertex-conflict", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33, 76);
                PlayerShotOwnerLease lease;
                Require(receiver.HandlePlayerMesh(packet, out lease), "first fragment was rejected");
                byte[] conflict = (byte[])packet.Clone();
                // Change one vertex component inside the already-received chunk; the
                // metadata is untouched, so only SameMeshFragment can catch this.
                short original = BitConverter.ToInt16(conflict, 64);
                Array.Copy(BitConverter.GetBytes((short)(original + 1)), 0, conflict, 64, 2);
                Require(!receiver.HandlePlayerMesh(conflict, out lease),
                    "a conflicting vertex in the same chunk was accepted");
                Require(receiver.meshConflictRejects == 1 && receiver.pendingPlayerMeshes.Count == 0
                    && receiver.teammateMeshes.Count == 0,
                    "vertex conflict did not take the SameMeshFragment rejection path");
                // Plan 8.4 step 5: the rejected sequence stays rejected.
                Require(receiver.rejectedMeshSequences.ContainsKey(PlayerShotKey(1, 1))
                    && receiver.rejectedMeshSequences[PlayerShotKey(1, 1)] == 1,
                    "rejected sequence was not remembered");
                Require(receiver.HandlePlayerMesh(SecondPacket(prefab, 1, 1, 33, 76), out lease)
                    && receiver.teammateMeshes.Count == 0,
                    "old fragments resurrected a sequence rejected for conflicting content");
            });
            Case("part33-fragment-assembly", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33, 76);
                PlayerShotOwnerLease lease;
                Require(receiver.HandlePlayerMesh(packet, out lease) && receiver.teammateMeshes.Count == 0,
                    "first of two fragments must not commit");
                Require(receiver.HandlePlayerMesh(SecondPacket(prefab, 1, 1, 33, 76), out lease)
                    && receiver.teammateMeshes.Count == 1, "two-fragment part33 did not commit");
                RemotePlayerMesh remote = receiver.teammateMeshes.Values.Single();
                Require(remote.frame.part == 33 && FrameBlackBullet(remote.frame) == 0
                    && FrameEmissiveColorPower(remote.frame) == 7 && remote.material.floats.ContainsKey("_BlackBullet"),
                    "committed part33 did not carry the native material payload");
                // Assert through the renderer, not the product's own field: the drawn
                // material must be the one the product wrote, and its values must be
                // the assembled ones.  In Unity Renderer.material is an instanced
                // clone of sharedMaterial, so the clone is asserted separately from the
                // shared object here instead of assuming they are the same value store.
                Renderer drawn = remote.renderer;
                Require(drawn != null && ReferenceEquals(drawn.sharedMaterial, remote.material),
                    "the drawn renderer does not use the material the product wrote");
                Material visible = drawn.material;
                Require(visible != null && !ReferenceEquals(visible, remote.material)
                    && visible.floats.ContainsKey("_BlackBullet") && visible.GetFloat("_BlackBullet") == 0
                    && visible.GetFloat("_EmissiveColorPower") == 7,
                    "the instanced visible material does not carry the assembled part33 values");
            });
            Case("part33-expiry-and-end", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33, 76);
                PlayerShotOwnerLease lease;
                Require(receiver.HandlePlayerMesh(packet, out lease), "part33 first fragment was rejected");
                Require(receiver.HandlePlayerMesh(SecondPacket(prefab, 1, 1, 33, 76), out lease),
                    "part33 did not commit");
                // Expiry is the receiver's 0.75 s visual lease (TickPlayerMeshes).
                receiver.teammateMeshes.Values.Single().frame.shot.lastPacket =
                    Time.unscaledTime - .76f;
                receiver.TickPlayerMeshes(0.05f);
                Require(receiver.teammateMeshes.Count == 0, "part33 did not expire after its lease");
                receiver = Receiver(1);
                Require(receiver.HandlePlayerMesh(packet, out lease)
                    && receiver.HandlePlayerMesh(SecondPacket(prefab, 1, 1, 33, 76), out lease)
                    && receiver.teammateMeshes.Count == 1, "part33 re-seed before End failed");
                Require(receiver.HandlePlayerMeshEnds(EndPacket(1, 1), out lease)
                    && receiver.teammateMeshes.Count == 0,
                    "part33 slot retirement did not release the rendered link");
            });
            Case("part33-floor-mismatch", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                long before = EnvelopeRejects(receiver);
                Require(!DeliverEnvelope(receiver, Packet(prefab, null, 1, 1, 33), floor: 5)
                    && receiver.pendingPlayerMeshes.Count == 0 && receiver.teammateMeshes.Count == 0
                    && EnvelopeRejects(receiver) == before + 1,
                    "part33 crossed floors without the real envelope floor gate");
                // A 4-vertex frame is one complete chunk, so the same floor must commit
                // it outright; a floor reject would leave nothing behind.
                Require(DeliverEnvelope(receiver, Packet(prefab, null, 1, 1, 33), floor: 4)
                    && receiver.pendingPlayerMeshes.Count == 0 && receiver.teammateMeshes.Count == 1
                    && receiver.teammateMeshes.Values.Single().frame.part == 33
                    && EnvelopeRejects(receiver) == before + 1,
                    "part33 on the receiver's own floor was rejected (pending="
                    + receiver.pendingPlayerMeshes.Count + " rendered=" + receiver.teammateMeshes.Count
                    + " floorRejects=" + receiver.envelopeFloorRejects
                    + " sessionRejects=" + receiver.envelopeSessionRejects
                    + " wireRejects=" + receiver.wireSessionRejects
                    + " srcMismatch=" + receiver.envSrcMismatch + ")");
            });
            Case("part33-refresh-refused", delegate {
                EtgMultiplayerPlugin receiver = Receiver();
                byte[] packet = Packet(prefab, null, 1, 1, 33, 76);
                PlayerShotOwnerLease lease;
                Require(receiver.HandlePlayerMesh(packet, out lease), "part33 first fragment was rejected");
                Require(receiver.HandlePlayerMesh(SecondPacket(prefab, 1, 1, 33, 76), out lease),
                    "part33 second fragment did not complete the frame");
                byte[] newer = Packet(prefab, null, 1, 2, 33, 76);
                Array.Copy(BitConverter.GetBytes(7f), 0, newer, 56, 4);
                Require(receiver.HandlePlayerMesh(newer, out lease),
                    "newer part33 frame did not open a pending slot");
                // The rendered sequence and its material stay on the committed frame
                // while the newer frame is still incomplete.
                RemotePlayerMesh rendered = receiver.teammateMeshes.Values.Single();
                Require(rendered.frame.shot.sequence == 1 && FrameBlackBullet(rendered.frame) == 0
                    && FrameEmissiveColorPower(rendered.frame) == 7
                    && rendered.renderer.material.GetFloat("_BlackBullet") == 0,
                    "uncommitted part33 material replaced the rendered link");
                PlayerMeshFrame pendingNewer = receiver.pendingPlayerMeshes.Values.Single();
                Require(pendingNewer.shot.sequence == 2 && FrameBlackBullet(pendingNewer) == 7,
                    "the newer frame's own material was not held in its pending slot");
            });
        }
        private static byte[] Packet(Projectile prefab, string unused, uint id, uint sequence, byte part, int total = 4)
        {
            return PacketAt(prefab, id, sequence, part, total, 0);
        }
        private static byte[] PacketAt(Projectile prefab, uint id, uint sequence, byte part, int total, int start)
        {
            NetworkProjectile description = new NetworkProjectile
            {
                id = id,
                sequence = sequence,
                kind = 1,
                template = prefab.sourceId,
                module = 0,
                variant = 0,
                spriteId = 0,
                position = new Vector3(1, 2, 3)
            };
            PlayerMeshFrame frame = new PlayerMeshFrame
            {
                shot = description,
                part = part,
                flags = 3,
                shader = 0,
                pattern = 0x39C,
                order = 4,
                layer = 8,
                emission = 38,
                tint = new Color32(255, 255, 255, 255)
            };
            if (part == 33) SetFramePart33Material(frame, 0, 7);
            Mesh mesh = MakeMesh(total);
            frame.vertices = mesh.vertices; frame.uv = mesh.uv; frame.colors = mesh.colors32;
            EtgMultiplayerPlugin builder = Sender(prefab);
            int count = Math.Min(72, total - start);
            byte[] packet = builder.BuildPlayerMeshPacket(frame, start, count);
            packet[5] = 1;
            return packet;
        }
        private static byte[] SecondPacket(Projectile prefab, uint id, uint sequence, byte part, int total)
        {
            return PacketAt(prefab, id, sequence, part, total, 72);
        }
        // Layout copied from the product's own sender in TickPlayerMeshes (0x7A:
        // magic, type, slot, count, revision, then count*uint ids).
        private static byte[] EndPacket(int slot, uint id)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = MsgPlayerMeshEnds; packet[5] = (byte)slot; packet[6] = 1; packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            return packet;
        }
        public static int Main()
        {
            try
            {
                HarmonyLib.Harmony harmony = new HarmonyLib.Harmony("etgm.fixture.chain-link-mesh");
                EtgMultiplayerPlugin hookInstaller = new EtgMultiplayerPlugin();
                Instance = hookInstaller;
                try { hookInstaller.InstallPlayerMeshHooks(harmony); }
                catch (Exception installError)
                {
                    Console.WriteLine("HOOK install-error=" + Safe(installError));
                    throw;
                }
                MethodInfo update = AccessTools.Method(typeof(ChainLightningModifier), "UpdateLinkToProjectile");
                MethodInfo clear = AccessTools.Method(typeof(ChainLightningModifier), "ClearLink");
                HarmonyLib.Patches info = update == null ? null : HarmonyLib.Harmony.GetPatchInfo(update);
                HarmonyLib.Patches clearInfo = clear == null ? null : HarmonyLib.Harmony.GetPatchInfo(clear);
                int linkPostfixes = info == null ? 0 : info.Postfixes.Count;
                int clearPrefixes = clearInfo == null ? 0 : clearInfo.Prefixes.Count;
                Console.WriteLine("HOOK patch postfixes=" + linkPostfixes + " clearPrefixes=" + clearPrefixes);
#if LINK_PART33
                // Candidate: the hooks exist and must be the product's own.
                Require(linkPostfixes == 1, "UpdateLinkToProjectile postfix was not installed");
                Require(clearPrefixes == 1, "ClearLink prefix was not installed");
#else
                // Baseline: InstallPlayerMeshHooks has no chain-link hooks at all.
                // Record the absence and still run every case, so the baseline fails
                // on the missing behaviour rather than on an install assertion.
                Require(linkPostfixes == 0 && clearPrefixes == 0,
                    "pre-fix baseline unexpectedly already patched the link methods");
#endif
                RunCases();
            }
            catch (Exception error)
            {
                failures++;
                Console.WriteLine("FATAL " + Safe(error));
            }
            Console.WriteLine("CHAIN_LINK_MESH cases=" + cases + " failures=" + failures
                + " errors=0 nativeUnity=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
