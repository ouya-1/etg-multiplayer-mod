// Offline C# 5 CLR test fixture for PR14 (0x79 generic beam mesh relay).
// Compiles real product members from EtgMultiplayerCompatBeamRelay.cs,
// EtgMultiplayerPlayerMeshes.cs, EtgMultiplayerShadowPlayer.cs, and PR06 files.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace HarmonyLib
{
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public CodeInstruction(OpCode op, object arg = null) { opcode = op; operand = arg; }
    }
    static class AccessTools
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        public static FieldInfo Field(Type t, string name) { return t.GetField(name, All); }
        public static MethodInfo Method(Type t, string name) { return t.GetMethod(name, All); }
        public static MethodInfo PropertySetter(Type t, string name) { return t.GetProperty(name, All).GetSetMethod(true); }
    }
}

namespace UnityEngine
{
    public struct Vector3
    {
        public float x, y, z;
#if R2_STRESS
        public Vector2 XY() { return new Vector2(x, y); }
#endif
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static Vector3 back { get { return new Vector3(0f, 0f, -1f); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static bool operator ==(Vector3 a, Vector3 b) { return a.x == b.x && a.y == b.y && a.z == b.z; }
        public static bool operator !=(Vector3 a, Vector3 b) { return !(a == b); }
        public override bool Equals(object o) { return o is Vector3 && this == (Vector3)o; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode(); }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
    public struct Quaternion { public static Quaternion identity; }

    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public override bool Equals(object o)
        {
            if (!(o is Color32)) return false;
            Color32 c = (Color32)o;
            return r == c.r && g == c.g && b == c.b && a == c.a;
        }
        public override int GetHashCode() { return r | (g << 8) | (b << 16) | (a << 24); }
    }

    public struct Color
    {
        public float r, g, b, a;
        public static Color white { get { return new Color { r = 1f, g = 1f, b = 1f, a = 1f }; } }
        public static implicit operator Color32(Color c)
        {
            return new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(c.a * 255f));
        }
    }

    [Flags]
    public enum HideFlags { None = 0, DontSave = 52 }

    public class Object
    {
        public string name;
        public HideFlags hideFlags;
        public int GetInstanceID() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
        public static readonly List<Gun> Clones = new List<Gun>();
        public static readonly List<GameObject> DestroyedObjects = new List<GameObject>();
        public static GameObject Instantiate(GameObject prefab)
        {
            Gun copy = new Gun(prefab.gun.PickupObjectId) { Original = prefab.gun };
            Clones.Add(copy);
            return copy.gameObject;
        }
        public static void Destroy(Object obj)
        {
            GameObject go = obj as GameObject;
            if (go != null)
            {
                go.activeInHierarchy = false;
                DestroyedObjects.Add(go);
            }
        }
    }

    public class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public int childCount;
        public Quaternion localRotation;
        public Vector3 localPosition, position;
        public Transform() { }
        public Vector3 TransformPoint(Vector3 local) { return new Vector3(position.x + local.x, position.y + local.y, position.z + local.z); }
    }

    public struct Bounds
    {
        public Vector3 center;
        public Vector3 size;
        public Bounds(Vector3 c, Vector3 s) { center = c; size = s; }
    }

    public enum TextureFormat { RGBA32 }

    public class Texture : Object { }

    public class Texture2D : Texture
    {
        public Texture2D(int w, int h, TextureFormat fmt, bool mip) { }
        public void SetPixels32(Color32[] pixels) { }
        public void Apply(bool updateMipmaps, bool makeNoLongerReadable) { }
    }

    public class Shader : Object
    {
        public static Shader Find(string n) { return new Shader { name = n }; }
        public static int PropertyToID(string name) { return name != null ? name.GetHashCode() : 0; }
    }

    public class MaterialPropertyBlock
    {
        public readonly Dictionary<int, float> Floats = new Dictionary<int, float>();
        public readonly Dictionary<int, Color32> Colors = new Dictionary<int, Color32>();
        public void Clear() { Floats.Clear(); Colors.Clear(); }
        public void SetFloat(int id, float v) { Floats[id] = v; }
        public void SetColor(int id, Color32 c) { Colors[id] = c; }
    }

    public class Material : Object
    {
        public Shader shader;
        public Texture mainTexture;
        public readonly Dictionary<string, float> Floats = new Dictionary<string, float>();
        public readonly Dictionary<string, Color32> Colors = new Dictionary<string, Color32>();
        public Material(Shader s) { shader = s; }
        public Material(Material m) { shader = m != null ? m.shader : null; mainTexture = m != null ? m.mainTexture : null; }
        public bool HasProperty(string p) { return true; }
        public bool HasProperty(int id) { return true; }
        public void EnableKeyword(string k) { }
        public void SetFloat(string p, float v) { Floats[p] = v; }
        public void SetColor(string p, Color32 c) { Colors[p] = c; }
        public float GetFloat(string p) { float v; return Floats.TryGetValue(p, out v) ? v : 0f; }
        public Color32 GetColor(string p) { Color32 c; return Colors.TryGetValue(p, out c) ? c : new Color32(255, 255, 255, 255); }
    }

    public class Mesh : Object
    {
        public void GetTriangles(List<int> values, int submesh)
        {
            values.Clear();
            for (int i = 0; i < triangles.Length; i++) values.Add(triangles[i]);
        }
        public Vector3[] vertices = new Vector3[4];
        public Vector2[] uv = new Vector2[4];
        public Color32[] colors32 = new Color32[4];
        public Vector3[] normals = new Vector3[4];
        public int[] triangles = new int[] { 0, 1, 2, 0, 2, 3 };
        public Bounds bounds;
        public int vertexCount { get { return vertices != null ? vertices.Length : 0; } }
        public uint GetIndexCount(int submesh) { return submesh == 0 && triangles != null ? (uint)triangles.Length : 0u; }
        public int subMeshCount = 1;
        public void MarkDynamic() { }
        public void Clear() { vertices = new Vector3[0]; triangles = new int[0]; }
        public void Clear(bool keepVertexLayout) { Clear(); }
        public void SetVertices(List<Vector3> v) { vertices = v.ToArray(); }
        public void SetUVs(int channel, List<Vector2> u) { uv = u.ToArray(); }
        public void SetColors(List<Color32> c) { colors32 = c.ToArray(); }
        public void SetNormals(List<Vector3> n) { normals = n.ToArray(); }
        public void SetTriangles(List<int> t, int submesh, bool calculateBounds) { triangles = t.ToArray(); }
        public void RecalculateBounds() { }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject != null ? gameObject.transform : null; } }
    }

    public class MeshFilter : Component
    {
        public Mesh sharedMesh = new Mesh();
    }

    public class Renderer : Component
    {
        public bool enabled = true;
        public string sortingLayerName = "Default";
        public int sortingOrder;
        public Material sharedMaterial;
        public MaterialPropertyBlock lastPropBlock;
        public void SetPropertyBlock(MaterialPropertyBlock block) { lastPropBlock = block; }
    }

    public class TrailRenderer : Renderer
    {
        public void Clear() { }
    }

    public class MeshRenderer : Renderer { }

    public class GameObject : Object
    {
        public Gun gun;
        public bool activeSelf = true;
        public bool activeInHierarchy = true;
        public int layer;
        public readonly Transform transform = new Transform();
        public MeshFilter meshFilter;
        public MeshRenderer meshRenderer;

        public GameObject() { transform.gameObject = this; }
        public GameObject(string n) { name = n; transform.gameObject = this; }
        public void SetActive(bool active) { activeSelf = active; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class
        {
            return gun != null && gun.sprite != null && gun.sprite.renderer is T
                ? new T[] { gun.sprite.renderer as T } : new T[0];
        }

        public T GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(Gun)) return gun as T;
            if (typeof(T) == typeof(MeshFilter)) return meshFilter as T;
            if (typeof(T) == typeof(MeshRenderer)) return meshRenderer as T;
            return null;
        }

        public T AddComponent<T>() where T : Component, new()
        {
            T comp = new T();
            comp.gameObject = this;
            if (comp is MeshFilter) meshFilter = comp as MeshFilter;
            if (comp is MeshRenderer) meshRenderer = comp as MeshRenderer;
            return comp;
        }
    }

#if R2_STRESS
    public static class Random
    {
        public static float Draw;
        public static float Range(float min, float max) { return Draw; }
    }
#endif
    public static class Time
    {
        public static int frameCount = 1;
        public static float unscaledTime = 1f;
        public static float unscaledDeltaTime = .016f;
    }

    public static class Mathf
    {
        public static int FloorToInt(float n) { return (int)Math.Floor(n); }
        public static int RoundToInt(float n) { return (int)Math.Round(n); }
        public static float Abs(float n) { return Math.Abs(n); }
        public static float Max(float a, float b) { return a > b ? a : b; }
        public static float Min(float a, float b) { return a < b ? a : b; }
    }
}

public static class ShaderCache
{
    public static Shader Acquire(string n) { return new Shader { name = n }; }
}

public struct IntVector2
{
    public IntVector2(int x, int y) { }
    public static IntVector2 Zero;
    public static bool operator ==(IntVector2 a, IntVector2 b) { return a.Equals(b); }
    public static bool operator !=(IntVector2 a, IntVector2 b) { return !a.Equals(b); }
    public override bool Equals(object other) { return other is IntVector2; }
    public override int GetHashCode() { return 0; }
}

public class RoomHandler { }
public class Dungeon { public Dungeon data; public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return null; } }
public class GameManager
{
    public static GameManager Instance = new GameManager();
    public static bool HasInstance = true;
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
}

public class tk2dSpriteDefinition
{
    public Material material = new Material(new Shader { name = "Sprites/Default" });
    public Vector2[] uvs;
}
public class tk2dSpriteCollectionData : UnityEngine.Object
{
    public tk2dSpriteCollectionData() { name = "fixture-collection"; }
    public tk2dSpriteDefinition[] spriteDefinitions = new tk2dSpriteDefinition[] { new tk2dSpriteDefinition() };
}
public class tk2dBaseSprite
{
    public Renderer renderer = new Renderer();
    public bool FlipX;
    public int spriteId;
    public Color32 color = new Color32(255, 255, 255, 255);
    public GameObject gameObject = new GameObject();
    public tk2dSpriteCollectionData Collection = DefaultCollection;
    public static readonly tk2dSpriteCollectionData DefaultCollection = new tk2dSpriteCollectionData();
    public MeshFilter filter = new MeshFilter();
    public tk2dBaseSprite() { filter.gameObject = gameObject; renderer.gameObject = gameObject; }
    public T GetComponent<T>() where T : class { return filter as T; }
}
public class tk2dTiledSprite : tk2dBaseSprite { }

public class SpeculativeRigidbody
{
    public Action<SpeculativeRigidbody, Vector2, IntVector2> OnPostRigidbodyMovement;
    public Projectile projectile;
}
public class TrailController
{
    public SpeculativeRigidbody specRigidbody;
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public T GetComponent<T>() where T : class { return sprite as T; }
}
public class ChainLightningModifier
{
    public Projectile projectile;
    public GameObject LinkVFXPrefab;
}

public class AfterImageTrailController : Component
{
    public bool enabled = true;
    public bool spawnShadows;
}

public class VolleyReplacementSynergyProcessor : Component
{
    public bool isActiveAndEnabled;
    public ProjectileVolleyData SynergyVolley;
    public int RequiredSynergy;
}

public class ModifyProjectileSynergyProcessor : Component
{
    public bool isActiveAndEnabled;
    public int SynergyToCheck;
    public GameObject ChainLinkVFX;
}

public class FireSubBeamSynergyProcessor : Component
{
    public Projectile SubBeamProjectile;
}

public class ComplexProjectileModifier : PassiveItem
{
    public GameObject ChainLightningVFX;
}

public class BeamController : Component
{
    public Gun Gun;
    public GameActor Owner;
    public Projectile projectile;
    public static int NativeControllerCreated;
    public static int FrameUpdateInvocations;
    public BeamController() { NativeControllerCreated++; }
    public virtual void DestroyBeam() { }
    public T GetComponent<T>() where T : class { return gameObject != null ? gameObject.GetComponent<T>() : null; }
}
public class BasicBeamController : BeamController
{
    public enum BeamBoneType { Straight, Curved }
    public BeamBoneType boneType;
    public bool usesChargeDelay;
    public BasicBeamController m_reflectedBeam;
    public void FrameUpdate() { FrameUpdateInvocations++; }
}
public class RaidenBeamController : BeamController { public tk2dTiledSprite m_sprite; public tk2dBaseSprite ImpactRenderer; }
public class ReverseBeamController : BeamController { public tk2dTiledSprite m_sprite; public tk2dBaseSprite ImpactRenderer; }
public class ModuleShootData { public BeamController beam; }

public class Projectile : Component
{
    public void GetComponents<T>(List<T> output) where T : class { output.Clear(); }
    public Projectile() { name = "fixture-bullet"; gameObject = new GameObject(); }
    public GameActor Owner;
    public Gun PossibleSourceGun;
    public BeamController beam;
    public tk2dBaseSprite sprite = new tk2dTiledSprite();
    private tk2dBaseSprite[] childSprites;
    public int childScans;
    public void SetChildSprites(params tk2dBaseSprite[] sprites)
    {
        childSprites = sprites;
        transform.childCount = sprites.Length;
    }
    public bool SkipDistanceElapsedCheck;
    public T GetComponent<T>() where T : class
    {
        if (typeof(T) == typeof(BeamController)) return beam as T;
        if (typeof(T) == typeof(ChainLightningModifier)) return null;
        return null;
    }
    public T GetComponentInChildren<T>(bool inactive) where T : class { return sprite as T; }
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class
    {
        childScans++;
        if (childSprites != null && typeof(T) == typeof(tk2dBaseSprite)) return childSprites as T[];
        return sprite != null ? new T[] { sprite as T } : new T[0];
    }
    public void GetComponentsInChildren<T>(bool inactive, List<T> list) where T : class
    {
        childScans++;
        list.Clear();
        if (childSprites != null)
        {
            for (int i = 0; i < childSprites.Length; i++) list.Add(childSprites[i] as T);
        }
        else if (sprite != null) list.Add(sprite as T);
    }
}

public class ProjectileModule
{
    public int CloneSourceIndex = -1;
    public bool mirror, alternateAngle, inverted;
    public float angleFromAim, angleVariance;
    public Vector3 positionOffset;
    public enum ShootStyle { SemiAutomatic, Charged, Beam, Automatic }
    public class ChargeProjectile { public Projectile Projectile; }
    public ShootStyle shootStyle;
    public bool IsDuctTapeModule, isExternalAddedModule;
    public List<Projectile> projectiles = new List<Projectile>();
    public Projectile finalProjectile;
    public bool usesOptionalFinalProjectile;
    public List<ChargeProjectile> chargeProjectiles;
    public ProjectileVolleyData finalVolley;
}
public class ProjectileVolleyData { public List<ProjectileModule> projectiles; }
public class EncounterTrackable { public string EncounterGuid; }

public class PickupObject
{
    public int PickupObjectId;
    public EncounterTrackable encounterTrackable;
    public T GetComponent<T>() where T : class { return encounterTrackable as T; }
    public bool destroyed;
    public static bool operator ==(PickupObject a, PickupObject b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (ReferenceEquals(a, null)) return b.destroyed;
        if (ReferenceEquals(b, null)) return a.destroyed;
        return false;
    }
    public static bool operator !=(PickupObject a, PickupObject b) { return !(a == b); }
    public override bool Equals(object value) { return ReferenceEquals(this, value); }
    public override int GetHashCode() { return base.GetHashCode(); }
}
public class PlayerItem : PickupObject
{
#if R2_STRESS
    public PlayerController LastOwner;
    public bool IsCurrentlyActive, IsOnCooldown;
    public bool CanBeUsed(PlayerController p) { return p == LastOwner; }
#endif
}
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }

public class Gun : PickupObject
{
    public bool IsHeroSword, IsTrickGun;
    public int GetInstanceID() { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this); }
    public Gun Original;
    public Projectile LastProjectile { get; set; }
    public GameActor CurrentOwner;
    public readonly GameObject gameObject = new GameObject();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public bool SuppressLaserSight;
    public bool HasBeenPickedUp, LocalInfiniteAmmo, blankDuringReload, reflectDuringReload, lowersAudioWhileFiring, ceased;
    public ProjectileVolleyData RawSourceVolley, alternateVolley;
    public ProjectileVolleyData Volley { get { return RawSourceVolley; } }
    public List<int> DuctTapeMergedGunIDs;
    public List<ModuleShootData> ActiveBeams;
    public readonly Dictionary<ProjectileModule,ModuleShootData> RuntimeModuleData = new Dictionary<ProjectileModule,ModuleShootData>();
    public ProjectileModule singleModule = new ProjectileModule();
    public T[] GetComponents<T>() where T : class { return new T[0]; }
    public void GetComponents<T>(List<T> output) where T : class { output.Clear(); }
    public Gun(int id)
    {
        PickupObjectId = id;
        gameObject.gun = this;
        encounterTrackable = new EncounterTrackable { EncounterGuid = "guid-" + id };
    }
    public ProjectileModule DefaultModule { get { return RawSourceVolley == null ? singleModule : RawSourceVolley.projectiles[0]; } }
    public bool HasShootStyle(ProjectileModule.ShootStyle s)
    {
        if (RawSourceVolley == null) return singleModule.shootStyle == s;
        for (int i = 0; i < RawSourceVolley.projectiles.Count; i++)
            if (RawSourceVolley.projectiles[i] != null && RawSourceVolley.projectiles[i].shootStyle == s) return true;
        return false;
    }
    public void Initialize(PlayerController owner) { CurrentOwner = owner; }
    public void CeaseAttack(bool force, object target) { ceased = true; }
}

public class GunInventory
{
    public Gun m_currentGun, m_currentSecondaryGun;
    public List<Gun> m_guns = new List<Gun>();
    public Dictionary<Gun, float> m_gunStowedTime = new Dictionary<Gun, float>();
}
public class GameActor { }
public class PlayerController : GameActor
{
#if R2_STRESS
    public Vector2 CenterPosition = new Vector2(2f, 3f);
#endif
    public bool HasActiveBonusSynergy(int synergy) { return false; }
    public Gun CurrentGun;
    public Gun CurrentSecondaryGun;
    public GunInventory inventory = new GunInventory();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public RoomHandler m_currentRoom;
    public Transform gunAttachPoint, secondaryPivot;
    public Transform SecondaryGunPivot { get { return secondaryPivot ?? (secondaryPivot = new Transform { parent = gunAttachPoint != null ? gunAttachPoint.parent : null }); } }
}
public class PlayerSpaceshipController : PlayerController { }

public class PickupObjectDatabase
{
    private static PickupObjectDatabase m_instance;
    public static PickupObjectDatabase Instance { get { return m_instance; } set { m_instance = value; } }
    public List<PickupObject> Objects = new List<PickupObject>();
    public static PickupObject GetById(int id)
    {
        return Instance != null && id >= 0 && id < Instance.Objects.Count ? Instance.Objects[id] : null;
    }
}
public static class StaticReferenceManager
{
    public static readonly List<Projectile> AllProjectiles = new List<Projectile>();
}

namespace BepInEx.Configuration
{
    public class ConfigEntry<T> { public T Value; }
}

namespace EtgMultiplayer
{
    internal static class PerfArms
    {
        public static bool Candidate(string name) { return false; }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class RemoteDispersalParticleEmitter
        {
            public void Clear() { }
            public void TryEmitDestructionBurst(EtgMultiplayerPlugin p, Projectile prefab, Vector3 origin, Vector3[] verts, int count, float age) { }
            public void TryEmitGenericDestructionBurst(EtgMultiplayerPlugin p, CompatBeamMeshFrame frame, float age) { }
        }

        public static EtgMultiplayerPlugin Instance;
        internal bool IsLocalTrickGunAlternate(Gun gun) { throw new InvalidOperationException("unexpected trick gun in beam fixture"); }
        private const uint Magic = 0x4554474Du;
        private const byte ProtocolRevision = 5;
        private const int MaxPeers = 3;
        private bool IsClient;
        private byte mySlot;
        private int myFloor = 1, hostFloorCounter = 1;
        private uint currentEnvelopeBinding = 1;
        private bool sessionStarted = true;
        private bool perfP2Patched;
        private bool verboseLogs;
        private long PerfP2MeshForgets;
        private BepInEx.Configuration.ConfigEntry<bool> cfgShadowPlayerGuns =
            new BepInEx.Configuration.ConfigEntry<bool> { Value = true };
        private readonly Dictionary<ShotTemplateKey, NetworkProjectile> playerShotTemplates =
            new Dictionary<ShotTemplateKey, NetworkProjectile>();
        private readonly HashSet<string> unknownPlayerShots = new HashSet<string>();
#if PR14_CANDIDATE
        private sealed class WeaponState
        {
            internal WeaponState operationReplay { get { return this; } }
            internal ushort PrimaryId, SecondaryId;
            internal ShadowShotHand primaryShot, secondaryShot;
            internal readonly Dictionary<int, RemoteSecondarySample> remoteSecondarySamples = new Dictionary<int, RemoteSecondarySample>();
        }
        private readonly WeaponState weaponsState = new WeaponState();
#else
        private readonly Dictionary<int, RemoteSecondarySample> remoteSecondarySamples = new Dictionary<int, RemoteSecondarySample>();
#endif
        private static readonly FieldInfo ShadowCurrentRoomField = null;

        private sealed class NetworkProjectile
        {
            public int owner;
            public uint id, sequence;
            public ushort template, spriteId;
            public byte module, variant, kind, flags;
            public Vector3 position;
            public float lastPacket;
        }

#if !PR14_CANDIDATE
        private sealed class PlayerShot {
            public PlayerShotOwnerLease ownerLease; public NetworkProjectile frame = new NetworkProjectile();
            public bool fallbackEligible, suppressFallbackArt, visualPrimed, appliedVisible; public tk2dBaseSprite visual;
        }
#endif
        private readonly Dictionary<ulong,PlayerShot> teammateShots = new Dictionary<ulong,PlayerShot>();
        private bool PlayerShotRenderCurrent(ulong key,PlayerShot shot){ PlayerShot v; return teammateShots.TryGetValue(key,out v)&&ReferenceEquals(v,shot); }
        private sealed class PlayerShotOwnerLease
        {
#if R2_STRESS
            public uint epoch = 1;
            public Guid session = Guid.Empty;
#endif
            public int slot;
            public int floor;
            public uint binding;
        }

        internal sealed class Peer
        {
            internal sealed class PoseGate
            {
                internal readonly PoseWatermark Watermark = new PoseWatermark();
            }
            internal sealed class PoseWatermark { internal ulong Resets; }
            internal readonly PoseGate poseGate = new PoseGate();
            public ushort floor = 1;
#if R2_STRESS
            public PeerHandle handle;
            public uint highestPlayerMeshId;
#endif
            public int assignedSlot;
            public byte charIdentity;
            public bool presFlip, presGunPlayed;
            public ushort presGunId, remoteGunId, presGunAngle, remoteGunAngle, remoteOperationId;
            public Vector2 presGunOffset, remoteGunOffset;
            public byte remoteGunState, remotePhase;
        }

        private bool GhostWantsShip() { return false; }
        private bool CanCreateEnemyDummies() { return true; }
        private void LogBoth(string msg) { }
        private static bool IsFinite(float v) { return !float.IsNaN(v) && !float.IsInfinity(v); }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void PruneDeadShadowObjects() { }
        private void DestroyShadowPeer(int slot) { shadowPeers.Remove(slot); }
        private ShadowPeerRig CreateShadowPeerRig(Peer p, GameObject ghost) { return null; }
        private void SyncShadowBodyPosition(PlayerController pc, Vector3 pos) { }
        private void DriveShadowGun(ShadowPeerRig rig, Gun gun, ref bool wasFiring, Vector3 ghostPos, ushort aim, Vector2 offset, bool wantFire) { }
        private void DriveShadowGun(int slot, ShadowPeerRig rig, Gun gun, ref bool wasFiring, ref ushort lastShot, Vector3 ghostPos, ushort aim, Vector2 offset, byte state, byte phase, ushort operationId) { }
        internal static bool ShadowShotRequiresAuthoritativeRelay(Projectile p) { return false; }
        private RemoteWeaponDescriptor DescriptorFor(int slot) { return null; }

        private Projectile ResolveProjectilePrefab(NetworkProjectile shot, object owner)
        {
            return ResolvePlayerShotPrefab(shot);
        }

#if PR14_CANDIDATE
        // Test transport boundary only. Actual routing, ledger and reassembly come from source.
        private PlayerShotOwnerLease fixtureAssocOwner;
#endif
        private bool TryPlayerShotOwner(int slot, int floor, uint binding, out PlayerShotOwnerLease lease)
        {
            lease = null;
            if (slot < 0 || slot > MaxPeers) return false;
#if PR14_CANDIDATE
            if (fixtureAssocOwner != null)
            {
                if (slot != fixtureAssocOwner.slot || floor != fixtureAssocOwner.floor || binding != fixtureAssocOwner.binding)
                    return false;
                lease = fixtureAssocOwner; return true;
            }
#endif
            lease = new PlayerShotOwnerLease { slot = slot, floor = floor, binding = binding };
            return true;
        }

        // Test helper to construct a raw 0x79 kind=3 packet without depending on candidate-only types,
        // so the exact same packet bytes run against both baseline (f74ec9da) and candidate.
        private static byte[] MakeRawGenericBeamPacket(
            byte slot, uint id, uint seq, ushort wireGunId,
            int totalVertices, int startVertex, int count, ushort pattern,
            Vector3 pos, float emission, Color32 tint, short order, byte layer,
            byte flags, byte shader, byte reserved55,
            float blackBullet, float emissiveColorPower,
            short vxQ, short vyQ, short vzQ, ushort uQ, ushort vQ, Color32 vc)
        {
            byte[] packet = new byte[64 + count * 14];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = 0x79;
            packet[5] = slot;
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(seq), 0, packet, 12, 4);
            WriteMeshShort(packet, 16, wireGunId);
            packet[18] = 0;
            packet[19] = 0;
            packet[20] = 3; // GenericBeamKind
            packet[21] = 0;
            packet[22] = flags;
            packet[23] = shader;
            WriteMeshShort(packet, 24, 0);
            WriteMeshShort(packet, 26, totalVertices);
            WriteMeshShort(packet, 28, startVertex);
            WriteMeshShort(packet, 30, pattern);
            Array.Copy(BitConverter.GetBytes(pos.x), 0, packet, 32, 4);
            Array.Copy(BitConverter.GetBytes(pos.y), 0, packet, 36, 4);
            Array.Copy(BitConverter.GetBytes(pos.z), 0, packet, 40, 4);
            Array.Copy(BitConverter.GetBytes(emission), 0, packet, 44, 4);
            packet[48] = tint.r; packet[49] = tint.g; packet[50] = tint.b; packet[51] = tint.a;
            WriteMeshShort(packet, 52, order);
            packet[54] = layer;
            packet[55] = reserved55;
            Array.Copy(BitConverter.GetBytes(blackBullet), 0, packet, 56, 4);
            Array.Copy(BitConverter.GetBytes(emissiveColorPower), 0, packet, 60, 4);
            for (int i = 0; i < count; i++)
            {
                int o = 64 + i * 14;
                WriteMeshShort(packet, o, vxQ + i);
                WriteMeshShort(packet, o + 2, vyQ);
                WriteMeshShort(packet, o + 4, vzQ);
                WriteMeshShort(packet, o + 6, uQ);
                WriteMeshShort(packet, o + 8, vQ);
                packet[o + 10] = vc.r; packet[o + 11] = vc.g; packet[o + 12] = vc.b; packet[o + 13] = vc.a;
            }
            return packet;
        }

        private static byte[] MakeEndsPacket(byte slot, uint id)
        {
            byte[] packet = new byte[12];
            Array.Copy(BitConverter.GetBytes(Magic), 0, packet, 0, 4);
            packet[4] = 0x7A;
            packet[5] = slot;
            packet[6] = 1;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, 8, 4);
            return packet;
        }

        private static int totalChecks;
        private static int failedChecks;

        private static void Check(string name, bool condition, string detail = null)
        {
            totalChecks++;
            if (!condition)
            {
                failedChecks++;
                Console.WriteLine("FAIL " + name + (detail != null ? " (" + detail + ")" : ""));
            }
        }

        private static EtgMultiplayerPlugin SetupPlugin(string stockSlots, out Gun stockGun, out Gun undeclaredExtGun, out Gun declaredExtGun, out PassiveItem extPassive)
        {
            CompatApi.InstalledPickups = null;
            CompatApi.ShadowSafeGunIds.Clear();
            // Reset Pickups catalog cleanly via reflection
            FieldInfo byKeyField = typeof(CompatPickupCatalog).GetField("byKey", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo byIdField = typeof(CompatPickupCatalog).GetField("byId", BindingFlags.NonPublic | BindingFlags.Instance);
            ((Dictionary<string, int>)byKeyField.GetValue(CompatApi.Pickups)).Clear();
            ((Dictionary<int, string>)byIdField.GetValue(CompatApi.Pickups)).Clear();

            PickupObjectDatabase db = new PickupObjectDatabase();
            stockGun = null;
            for (int i = 0; i < stockSlots.Length; i++)
            {
                char ch = stockSlots[i];
                if (ch == '-') db.Objects.Add(null);
                else if (ch == 'G')
                {
                    Gun g = new Gun(i);
                    db.Objects.Add(g);
                    if (stockGun == null) stockGun = g;
                }
                else
                {
                    PassiveItem pi = new PassiveItem { PickupObjectId = i, encounterTrackable = new EncounterTrackable { EncounterGuid = "item-" + i } };
                    db.Objects.Add(pi);
                }
            }
            while (db.Objects.Count < 900) db.Objects.Add(null);

            // External guns at 900 (undeclared) and 901 (declared shadow-safe), plus external passive at 902
            undeclaredExtGun = new Gun(900);
            db.Objects.Add(undeclaredExtGun);
            declaredExtGun = new Gun(901);
            db.Objects.Add(declaredExtGun);
            extPassive = new PassiveItem { PickupObjectId = 902, encounterTrackable = new EncounterTrackable { EncounterGuid = "ext-passive-902" } };
            db.Objects.Add(extPassive);

            PickupObjectDatabase.Instance = db;
            RememberStockShadowGuns(db);

            CompatApi.RegisterPickup("mod:undeclared_beam", 900);
            CompatApi.RegisterShadowSafeGun("mod:safe_beam", 901);
            CompatApi.RegisterPickup("mod:beam_passive", 902);

            CompatPickupCatalog catalog = CompatPickupDiscovery.Build(db.Objects, CompatApi.Pickups);
            CompatApi.InstalledPickups = catalog;
            CompatPickupWireMap map = CompatPickupWireMap.Build(db.Objects, catalog);
            map.BindShadowGuns(db.Objects, stockShadowGuns, catalog, CompatApi.ShadowSafeGunIds);

            EtgMultiplayerPlugin mod = new EtgMultiplayerPlugin();
            mod.pickupWireMap = map;
            mod.IsClient = true;
            mod.mySlot = 1;
            Instance = mod;
            return mod;
        }

        // Standard quad pattern: (0,1,2) and (0,2,3) -> 0 | (1<<2) | (2<<4) | (0<<6) | (2<<8) | (3<<10) = 0x0E24
        private const ushort QuadPattern = 0x0E24;

#if PR14_CANDIDATE
        private sealed class FakeBeamRenderSink : ICompatBeamRenderSink
        {
            public int ApplyCalls;
            public int DestroyCalls;
            public int NextHandleId = 1;
            public readonly Dictionary<int, CompatBeamMeshFrame> Live = new Dictionary<int, CompatBeamMeshFrame>();

            public object Apply(object existingHandle, CompatBeamMeshFrame frame)
            {
                ApplyCalls++;
                int id = existingHandle != null ? (int)existingHandle : NextHandleId++;
                CompatBeamMeshFrame copy = new CompatBeamMeshFrame();
                copy.Header = frame.Header;
                copy.VertexCount = frame.VertexCount;
                copy.Vertices = new CompatBeamVertex[frame.VertexCount];
                Array.Copy(frame.Vertices, copy.Vertices, frame.VertexCount);
                Live[id] = copy;
                return id;
            }

            public void Destroy(object handle)
            {
                DestroyCalls++;
                if (handle != null) Live.Remove((int)handle);
            }
        }
#endif

        private static void CheckJournalWireMap()
        {
            string prefix = new string('x', 1020);
            var first = new Gun(900);
            var second = new Gun(901);
            var items = new List<PickupObject>(new PickupObject[902]);
            items[900] = first;
            items[901] = second;
            first.encounterTrackable.EncounterGuid = prefix + "A";
            second.encounterTrackable.EncounterGuid = prefix + "B";
            var registrations = new CompatPickupCatalog();
            var catalog = CompatPickupDiscovery.Build(items, registrations);
            var host = CompatPickupWireMap.Build(items, catalog);
            host.BindShadowGuns(items, null, catalog, new HashSet<int> { 900 });
            int firstWire = host.ToWirePickupId(900, true);
            int secondWire = host.ToWirePickupId(901, true);
            Check("journal/distinct-long-guns", !host.HasUnnamedExternal && firstWire >= 824 && secondWire >= 824 && firstWire != secondWire);
            Check("journal/not-shadow-permission", host.ShadowGun(900) == null && host.ShadowGun(901) == null);

            first.encounterTrackable.EncounterGuid = prefix + "B";
            second.encounterTrackable.EncounterGuid = prefix + "A";
            catalog = CompatPickupDiscovery.Build(items, registrations);
            var peer = CompatPickupWireMap.Build(items, catalog);
            peer.BindShadowGuns(items, null, catalog, new HashSet<int>());
            Check("journal/swapped-slots", peer.CatalogStamp == host.CatalogStamp && peer.LayoutStamp == host.LayoutStamp
                && peer.FromWirePickupId(firstWire, true) == 901
                && peer.FromWirePickupId(secondWire, true) == 900);
            second.encounterTrackable.EncounterGuid = prefix + "C";
            Check("journal/different-tail", CompatPickupWireMap.Build(items, CompatPickupDiscovery.Build(items, registrations)).CatalogStamp != host.CatalogStamp);

            first.encounterTrackable.EncounterGuid = new string('x', 90);
            second.encounterTrackable.EncounterGuid = new string('界', 31);
            catalog = CompatPickupDiscovery.Build(items, registrations);
            string key;
            int resolved;
            Check("journal/old-field", catalog.TryGetKey(900, out key) && key.Length == 128
                && catalog.TryResolveField(System.Text.Encoding.ASCII.GetBytes(key), 0, key.Length, out resolved) && resolved == 900);
            Check("journal/local-only", catalog.TryGetKey(901, out key) && key.Length > 128
                && !catalog.TryResolveField(System.Text.Encoding.ASCII.GetBytes(key), 0, key.Length, out resolved));
            Check("journal/explicit-limit", !registrations.Register("m:" + new string('x', 127), 900));
            first.encounterTrackable.EncounterGuid = second.encounterTrackable.EncounterGuid;
            catalog = CompatPickupDiscovery.Build(items, registrations);
            Check("journal/duplicate-refused", !catalog.TryGetKey(900, out key) && !catalog.TryGetKey(901, out key)
                && CompatPickupWireMap.Build(items, catalog).HasUnnamedExternal);
            registrations.Register("mod:explicit", 900);
            catalog = CompatPickupDiscovery.Build(items, registrations);
            Check("journal/explicit-does-not-hide-duplicate", catalog.TryGetKey(900, out key) && key == "mod:explicit" && !catalog.TryGetKey(901, out key));
            second.encounterTrackable.EncounterGuid = prefix + "\ud800";
            Check("journal/malformed-refused", !CompatPickupDiscovery.Build(items, registrations).TryGetKey(901, out key));
        }

        public static int Main(string[] args)
        {
            string slots = args[0];
            Gun stockGun, undeclaredExtGun, declaredExtGun;
            PassiveItem extPassive;
            EtgMultiplayerPlugin mod = SetupPlugin(slots, out stockGun, out undeclaredExtGun, out declaredExtGun, out extPassive);

#if ASSOC_HANDOFF
            mod.TestAssocHandoff(stockGun);
            Console.WriteLine("HANDOFF checks="+totalChecks+" failures="+failedChecks);
            return failedChecks==0 ? 0 : 1;
#elif R2_STRESS
            try { return mod.RunR2Stress(); }
            catch (Exception error) { Console.Error.WriteLine("FAIL " + error.Message); return 1; }
#else
            CheckJournalWireMap();
            int undeclaredWire = mod.pickupWireMap.ToWirePickupId(900, true);
            int declaredWire = mod.pickupWireMap.ToWirePickupId(901, true);
            int passiveWire = mod.pickupWireMap.ToWirePickupId(902, false);
            Check("pr06/wire-map-ready", undeclaredWire >= 824 && declaredWire >= 824 && passiveWire >= 824);

            // ================================================================
            // GROUP 1: 0x79 kind=3 generic beam multi-chunk out-of-order receive
            // ================================================================
            {
                BeamController.NativeControllerCreated = 0;
                BeamController.FrameUpdateInvocations = 0;
                UnityEngine.Object.Clones.Clear();
                Time.unscaledTime = 10f;

                int totalVerts = 160; // 3 chunks: 72, 72, 16
                byte[] c0 = MakeRawGenericBeamPacket(2, 5001u, 1u, (ushort)undeclaredWire,
                    totalVerts, 0, 72, QuadPattern, new Vector3(12.5f, -4.25f, 0.5f), 8f,
                    new Color32(10, 200, 255, 255), 5, 8, 1 | 2 | 4, 1, 0, 0f, 0f,
                    64, 128, 0, 16384, 32768, new Color32(255, 100, 50, 255));
                byte[] c1 = MakeRawGenericBeamPacket(2, 5001u, 1u, (ushort)undeclaredWire,
                    totalVerts, 72, 72, QuadPattern, new Vector3(12.5f, -4.25f, 0.5f), 8f,
                    new Color32(10, 200, 255, 255), 5, 8, 1 | 2 | 4, 1, 0, 0f, 0f,
                    200, 128, 0, 16384, 32768, new Color32(255, 100, 50, 255));
                byte[] c2 = MakeRawGenericBeamPacket(2, 5001u, 1u, (ushort)undeclaredWire,
                    totalVerts, 144, 16, QuadPattern, new Vector3(12.5f, -4.25f, 0.5f), 8f,
                    new Color32(10, 200, 255, 255), 5, 8, 1 | 2 | 4, 1, 0, 0f, 0f,
                    400, 128, 0, 16384, 32768, new Color32(255, 100, 50, 255));

                long beforeFrames = mod.playerMeshFramesReceived;
                PlayerShotOwnerLease lease;
                // Deliver out-of-order: c2, c0, c1
                bool ok2 = mod.HandlePlayerMesh(c2, out lease);
                bool ok0 = mod.HandlePlayerMesh(c0, out lease);
                bool ok1 = mod.HandlePlayerMesh(c1, out lease);

                Check("generic-beam/accept-chunk-2", ok2);
                Check("generic-beam/accept-chunk-0", ok0);
                Check("generic-beam/accept-chunk-1", ok1);
                Check("generic-beam/committed-frame", mod.playerMeshFramesReceived == beforeFrames + 1,
                    "frames=" + (mod.playerMeshFramesReceived - beforeFrames));
                Check("generic-beam/no-native-beam-controller", BeamController.NativeControllerCreated == 0);
                Check("generic-beam/no-frame-update", BeamController.FrameUpdateInvocations == 0);
                Check("generic-beam/no-gun-clone", UnityEngine.Object.Clones.Count == 0);
            }

            // ================================================================
            // GROUP 2: Unresolved external beam capture fallback + PR06 stable wireId
            //          and 0 Hz dedup for vanilla / declared shadow-safe guns
            // ================================================================
            {
                mod.ClearPlayerMeshState();
                StaticReferenceManager.AllProjectiles.Clear();
                PlayerController primary = new PlayerController();
                GameManager.Instance.PrimaryPlayer = primary;

                // 2a: Undeclared external mod beam with unresolved custom collection & null root body
                Projectile extBeamProj = new Projectile();
                extBeamProj.Owner = primary;
                extBeamProj.PossibleSourceGun = undeclaredExtGun;
                extBeamProj.beam = new BasicBeamController { Gun = undeclaredExtGun, Owner = primary };
                tk2dTiledSprite childBeamSprite = new tk2dTiledSprite();
                childBeamSprite.Collection = new tk2dSpriteCollectionData { name = "custom-external-beam-atlas" };
                extBeamProj.sprite = null; // root sprite null!
                extBeamProj.SetChildSprites(childBeamSprite);
                StaticReferenceManager.AllProjectiles.Add(extBeamProj);

                mod.DiscoverLocalPlayerMeshes();
                Check("capture/undeclared-ext-beam-captured", mod.localPlayerMeshes.Count == 1,
                    "count=" + mod.localPlayerMeshes.Count);
                if (mod.localPlayerMeshes.Count == 1)
                {
                    LocalPlayerMesh captured = null;
                    foreach (LocalPlayerMesh m in mod.localPlayerMeshes.Values) captured = m;
                    Check("capture/undeclared-ext-beam-kind-3", captured.frame.shot.kind == 3,
                        "kind=" + captured.frame.shot.kind);
                    Check("capture/undeclared-ext-beam-pr06-wireid", captured.frame.shot.template == (ushort)undeclaredWire,
                        "template=" + captured.frame.shot.template + " expected=" + undeclaredWire);
                }

                // 2b: Non-gun (item/companion) beam falls back to NoRemoteGun (0xFFFF)
                mod.ClearPlayerMeshState();
                StaticReferenceManager.AllProjectiles.Clear();
                Projectile itemBeamProj = new Projectile();
                itemBeamProj.Owner = primary;
                itemBeamProj.PossibleSourceGun = null;
                itemBeamProj.beam = new BasicBeamController { Gun = null, Owner = primary };
                tk2dTiledSprite itemSprite = new tk2dTiledSprite();
                itemSprite.Collection = new tk2dSpriteCollectionData { name = "custom-item-beam-atlas" };
                itemBeamProj.sprite = itemSprite;
                StaticReferenceManager.AllProjectiles.Add(itemBeamProj);

                mod.DiscoverLocalPlayerMeshes();
                Check("capture/non-gun-beam-captured", mod.localPlayerMeshes.Count == 1,
                    "count=" + mod.localPlayerMeshes.Count);
                if (mod.localPlayerMeshes.Count == 1)
                {
                    LocalPlayerMesh captured = null;
                    foreach (LocalPlayerMesh m in mod.localPlayerMeshes.Values) captured = m;
                    Check("capture/non-gun-beam-kind-3", captured.frame.shot.kind == 3);
                    Check("capture/non-gun-beam-nogun-wireid", captured.frame.shot.template == 0xFFFF);
                }

                // 2c: Vanilla gun beam with ShadowPlayerGunsEnabled=true -> 0 Hz (NOT captured on 0x79)
                mod.ClearPlayerMeshState();
                StaticReferenceManager.AllProjectiles.Clear();
                Projectile vanillaBeamProj = new Projectile();
                vanillaBeamProj.Owner = primary;
                vanillaBeamProj.PossibleSourceGun = stockGun;
                vanillaBeamProj.beam = new BasicBeamController { Gun = stockGun, Owner = primary };
                stockGun.CurrentOwner = primary;
                stockGun.LastProjectile = vanillaBeamProj;
                RememberFiredShot(stockGun, new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Beam });
                StaticReferenceManager.AllProjectiles.Add(vanillaBeamProj);

                mod.DiscoverLocalPlayerMeshes();
                Check("dedup/vanilla-shadow-beam-0hz", mod.localPlayerMeshes.Count == 0,
                    "count=" + mod.localPlayerMeshes.Count);
#if PR14_CANDIDATE
                mod.coopPastDuelActive = true;
                mod.DiscoverLocalPlayerMeshes();
                Check("fallback/duel-vanilla-beam-relayed", mod.localPlayerMeshes.Count == 1);
                mod.coopPastDuelActive = false;
#endif

                // 2d: CompatApi.RegisterShadowSafeGun-declared external gun beam -> 0 Hz (NOT captured on 0x79)
                mod.ClearPlayerMeshState();
                StaticReferenceManager.AllProjectiles.Clear();
                Projectile safeExtBeamProj = new Projectile();
                safeExtBeamProj.Owner = primary;
                safeExtBeamProj.PossibleSourceGun = declaredExtGun;
                safeExtBeamProj.beam = new BasicBeamController { Gun = declaredExtGun, Owner = primary };
                declaredExtGun.CurrentOwner = primary;
                declaredExtGun.LastProjectile = safeExtBeamProj;
                RememberFiredShot(declaredExtGun, new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Beam });
                StaticReferenceManager.AllProjectiles.Add(safeExtBeamProj);

                mod.DiscoverLocalPlayerMeshes();
                Check("dedup/declared-safe-ext-beam-0hz", mod.localPlayerMeshes.Count == 0,
                    "count=" + mod.localPlayerMeshes.Count);

                // 2e: Duct-tape beam module on vanilla gun -> MUST fall back to 0x79
                mod.ClearPlayerMeshState();
                StaticReferenceManager.AllProjectiles.Clear();
                Projectile ductBeamProj = new Projectile();
                ductBeamProj.Owner = primary;
                ductBeamProj.PossibleSourceGun = stockGun;
                ductBeamProj.beam = new BasicBeamController { Gun = stockGun, Owner = primary };
                stockGun.LastProjectile = ductBeamProj;
                RememberFiredShot(stockGun, new ProjectileModule { shootStyle = ProjectileModule.ShootStyle.Beam, IsDuctTapeModule = true });
                StaticReferenceManager.AllProjectiles.Add(ductBeamProj);

                mod.DiscoverLocalPlayerMeshes();
                Check("fallback/duct-tape-beam-relayed", mod.localPlayerMeshes.Count == 1,
                    "count=" + mod.localPlayerMeshes.Count);
#if PR14_CANDIDATE
                mod.ClearPlayerMeshState();
                StaticReferenceManager.AllProjectiles.Clear();
                Projectile ordinary = new Projectile { Owner = primary, sprite = new tk2dBaseSprite() };
                StaticReferenceManager.AllProjectiles.Add(ordinary);
                mod.DiscoverLocalPlayerMeshes();
                Check("capture/childless-ordinary-skips-scan", ordinary.childScans == 0);
                ordinary.SetChildSprites(new tk2dTiledSprite());
                mod.DiscoverLocalPlayerMeshes();
                Check("capture/ordinary-with-child-scans", ordinary.childScans == 1);
#endif
            }

            // ================================================================
            // GROUP 3: Red Light #3 — Undeclared external beam NEVER instantiates
            //          native controller and NEVER runs FrameUpdate / OnPostRigidbodyMovement
            // ================================================================
            {
                UnityEngine.Object.Clones.Clear();
                PlayerController shadowPc = new PlayerController();
                shadowPlayerSet.Add(shadowPc);
                int postMoveCalls = 0;
                shadowPc.specRigidbody.OnPostRigidbodyMovement = delegate(SpeculativeRigidbody body, Vector2 delta, IntVector2 px)
                {
                    postMoveCalls++;
                };

                ShadowPeerRig rig = new ShadowPeerRig
                {
                    pc = shadowPc,
                    root = new GameObject("ShadowRoot"),
                    charIdentity = 0
                };
                mod.shadowPeers[2] = rig;

                Peer remotePeer = new Peer
                {
                    assignedSlot = 2,
                    charIdentity = 0,
                    remoteGunId = 900, // undeclared external beam gun
                    remoteGunState = 1,
                    remotePhase = PhaseFire
                };

                GameObject ghost = new GameObject("Ghost");
                mod.TickShadowPlayer(remotePeer, ghost);

                Check("redlight3/undeclared-gun-not-instantiated", UnityEngine.Object.Clones.Count == 0 && rig.activeGun == null);
                Check("redlight3/no-post-movement-for-undeclared-gun", postMoveCalls == 0,
                    "postMoveCalls=" + postMoveCalls);

                // Now switch remote peer to vanilla stockGun -> approved shadow gun SHOULD run post-movement
                remotePeer.remoteGunId = (ushort)stockGun.PickupObjectId;
                mod.TickShadowPlayer(remotePeer, ghost);
                Check("redlight3/approved-stock-gun-instantiated", rig.activeGun != null);
                Check("redlight3/approved-stock-gun-drives-post-movement", postMoveCalls == 1,
                    "postMoveCalls=" + postMoveCalls);

                // Check ShadowBeamEffectEnter return type and blocking behavior on BasicBeamController.FrameUpdate
#if PR14_BASELINE
                Type beamHooks = typeof(EtgMultiplayerPlugin);
#else
                Type beamHooks = typeof(ShadowBeamHooks);
#endif
                MethodInfo enterMethod = beamHooks.GetMethod("ShadowBeamEffectEnter", BindingFlags.Public | BindingFlags.Static);
                MethodInfo exitMethod = beamHooks.GetMethod("ShadowBeamEffectExit", BindingFlags.Public | BindingFlags.Static);
                Check("redlight3/beam-enter-is-bool-prefix", enterMethod != null && enterMethod.ReturnType == typeof(bool),
                    "returnType=" + (enterMethod != null ? enterMethod.ReturnType.Name : "null"));

                if (enterMethod != null && enterMethod.ReturnType == typeof(bool))
                {
                    bool enterTakesState = enterMethod.GetParameters().Length == 2;
                    BasicBeamController undeclaredShadowBeam = new BasicBeamController { Gun = undeclaredExtGun, Owner = shadowPc };
                    shadowBeams.Add(undeclaredShadowBeam);
                    object[] args1 = enterTakesState ? new object[] { undeclaredShadowBeam, false } : new object[] { undeclaredShadowBeam };
                    bool allowUndeclared = (bool)enterMethod.Invoke(null, args1);
                    Check("redlight3/block-undeclared-shadow-beam-frameupdate", !allowUndeclared);

                    BasicBeamController nullGunShadowBeam = new BasicBeamController { Gun = null, Owner = shadowPc };
                    object[] args2 = enterTakesState ? new object[] { nullGunShadowBeam, false } : new object[] { nullGunShadowBeam };
                    bool allowNullGun = (bool)enterMethod.Invoke(null, args2);
                    Check("redlight3/block-null-gun-shadow-beam-frameupdate", !allowNullGun);

                    BasicBeamController approvedShadowBeam = new BasicBeamController { Gun = declaredExtGun, Owner = shadowPc };
                    shadowBeams.Add(approvedShadowBeam);
                    object[] args3 = enterTakesState ? new object[] { approvedShadowBeam, false } : new object[] { approvedShadowBeam };
                    bool allowApproved = (bool)enterMethod.Invoke(null, args3);
                    exitMethod.Invoke(null, new object[] { enterTakesState ? (bool)args3[1] : allowApproved });
                    Check("redlight3/allow-declared-safe-shadow-beam-frameupdate", allowApproved);

                    BasicBeamController localPlayerBeam = new BasicBeamController { Gun = undeclaredExtGun, Owner = GameManager.Instance.PrimaryPlayer };
                    object[] args4 = enterTakesState ? new object[] { localPlayerBeam, false } : new object[] { localPlayerBeam };
                    bool allowLocal = (bool)enterMethod.Invoke(null, args4);
                    Check("redlight3/allow-local-player-beam-frameupdate", allowLocal);
                }

                shadowPlayerSet.Remove(shadowPc);
                shadowBeams.Clear();
                mod.shadowPeers.Remove(2);
            }

#if PR14_CANDIDATE
            // ================================================================
            // GROUP 4 (Candidate): Codec round-trip, pure-render receiver lifecycle,
            //          comprehensive negative controls & zero-GC hot-path verification
            // ================================================================
            RunCandidateDeepSuite(mod, undeclaredWire, declaredWire, passiveWire);
            mod.CheckAssociationFragments((ushort)undeclaredWire);
#endif

            Console.WriteLine("SUMMARY checks=" + totalChecks + " failures=" + failedChecks);
            return failedChecks == 0 ? 0 : 1;
#endif
        }

#if PR14_CANDIDATE
        private bool AssocFragment(ushort gun, uint mesh, int start, uint shot, ulong sourceLease, out PlayerShotOwnerLease installed)
        {
            byte[] plain = MakeRawGenericBeamPacket(2,mesh,1,gun,76,start,start == 0 ? 72 : 4,QuadPattern,
                new Vector3(1,1,0),0,new Color32(),0,22,1,0,0,0,0,64,0,0,3,4,new Color32());
            byte[] input = plain;
            if (shot != 0 && !CompatBeamMeshCodec.TryWrapTrail(true,plain,shot,sourceLease,out input))
                throw new Exception("fixture association failed");
            CompatBeamMeshCodec.TrailPacket route;
            if (!CompatBeamMeshCodec.TryReadRoute(true,input,IsCompletePlayerMesh,out route))
                throw new Exception("fixture normalize failed");
            return HandleRoutedPlayerMesh(route,out installed);
        }

        private void CheckAssociationFragments(ushort gun)
        {
            ClearPlayerMeshState();
            fixtureAssocOwner = new PlayerShotOwnerLease { slot=2, floor=myFloor, binding=currentEnvelopeBinding };
            PlayerShotOwnerLease accepted;
            long conflicts=meshConflictRejects, frames=playerMeshFramesReceived;
            const ulong lease = 0xfedcba9876543210UL;
            Check("assoc/tail-first",AssocFragment(gun,uint.MaxValue,72,12,lease,out accepted) && accepted!=null);
            Check("assoc/incomplete",playerMeshFramesReceived==frames);
            Check("assoc/wrong-source-lease",!AssocFragment(gun,uint.MaxValue,0,12,lease-1,out accepted) && accepted==null);
            Check("assoc/wrong-shot",!AssocFragment(gun,uint.MaxValue,0,13,lease,out accepted) && accepted==null);
            Check("assoc/plain-cannot-downgrade",!AssocFragment(gun,uint.MaxValue,0,0,0,out accepted));
            Check("assoc/other-mesh-same-shot-wrong-lease",!AssocFragment(gun,1,0,12,lease-1,out accepted));
            Check("assoc/counted",meshConflictRejects==conflicts+4 && playerMeshFramesReceived==frames);
            Check("assoc/correct-completes",AssocFragment(gun,uint.MaxValue,0,12,lease,out accepted) && accepted!=null && playerMeshFramesReceived==frames+1);
            Check("assoc/wrap-distinct-mesh",AssocFragment(gun,1,0,12,lease,out accepted) && accepted!=null);
            Check("assoc/plain-first",AssocFragment(gun,2,72,0,0,out accepted) && accepted!=null);
            Check("assoc/no-upgrade",!AssocFragment(gun,2,0,12,lease,out accepted));
            Check("assoc/end-first",HandlePlayerMeshEnds(MakeEndsPacket(2,3),out accepted) && accepted!=null);
            Check("assoc/end-first-no-resurrection",AssocFragment(gun,3,0,14,lease+1,out accepted) && accepted==null);
            currentEnvelopeBinding++;
            Check("assoc/stale-scope",!AssocFragment(gun,4,72,12,lease,out accepted));
            RetirePlayerMeshes(2);
            fixtureAssocOwner = new PlayerShotOwnerLease {slot=2, floor=myFloor, binding=currentEnvelopeBinding};
            Check("assoc/fresh-scope",AssocFragment(gun,1,0,12,lease-1,out accepted) && accepted!=null);
            fixtureAssocOwner=null;
            Console.WriteLine("Association fragment checks=15 (real route, owner boundary modeled; not 77/79 render handoff)");
        }

        private static void RunCandidateDeepSuite(EtgMultiplayerPlugin mod, int undeclaredWire, int declaredWire, int passiveWire)
        {
            byte[] impact = new byte[CompatBeamMeshWire.ImpactSize];
            int offset = CompatBeamMeshWire.ImpactOffset;
            impact[4] = 0x79; impact[7] = ProtocolRevision; impact[6] = 4; impact[26] = 4; impact[8] = 1;
            impact[12] = 1; impact[16] = 7; impact[20] = 6;
            impact[offset] = 3; impact[offset+1] = 1; impact[offset+4] = 2; impact[offset+8] = 1;
            Check("impact/quad", impact.Length == 130 && IsCompletePlayerMesh(impact));
            CompatBeamMeshCodec.TrailPacket impactRoute;
            Check("impact/not-trail", CompatBeamMeshCodec.TryReadRoute(false,impact,IsCompletePlayerMesh,out impactRoute)
                && object.ReferenceEquals(impactRoute.Canonical,impact) && impactRoute.Associated==null);
            foreach (int index in new int[] { 6, 26, offset, offset+1, offset+4, offset+8 })
            {
                byte[] broken = (byte[])impact.Clone(); broken[index] = 0;
                Check("impact/missing-"+index, !IsCompletePlayerMesh(broken));
            }
            foreach (int index in new int[] { 22, 28, offset, offset+1, offset+2 })
            {
                byte[] broken = (byte[])impact.Clone(); broken[index] = 16;
                Check("impact/invalid-"+index, !IsCompletePlayerMesh(broken));
            }
            impact[offset+4] = 1;
            Check("impact/self-reference", !IsCompletePlayerMesh(impact));
            impact[offset+4] = 2;
            Array.Resize(ref impact, impact.Length - 1);
            Check("impact/truncated", !IsCompletePlayerMesh(impact));
            // 4a: Policy truth table
            Check("policy/non-primary-never-relayed",
                !CompatBeamRelayPolicy.ShouldRelayLocalBeamVia0x79(true, false, false, false, false));
            Check("policy/shadow-safe-gun-0hz",
                !CompatBeamRelayPolicy.ShouldRelayLocalBeamVia0x79(true, false, true, true, false));
            Check("policy/undeclared-ext-gun-relayed",
                CompatBeamRelayPolicy.ShouldRelayLocalBeamVia0x79(true, false, true, false, false));
            Check("policy/duct-tape-relayed",
                CompatBeamRelayPolicy.ShouldRelayLocalBeamVia0x79(true, false, true, true, true));
            Check("policy/spaceship-relayed",
                CompatBeamRelayPolicy.ShouldRelayLocalBeamVia0x79(true, true, true, true, false));
            Check("policy/shadow-disabled-relayed",
                CompatBeamRelayPolicy.ShouldRelayLocalBeamVia0x79(false, false, true, true, false));
            Check("policy/wire-gun-id-valid",
                CompatBeamRelayPolicy.IsValidReceivedWireGunId(mod.pickupWireMap, undeclaredWire)
                && CompatBeamRelayPolicy.IsValidReceivedWireGunId(mod.pickupWireMap, CompatBeamMeshWire.NoGunWireId)
                && !CompatBeamRelayPolicy.IsValidReceivedWireGunId(mod.pickupWireMap, passiveWire)
                && !CompatBeamRelayPolicy.IsValidReceivedWireGunId(mod.pickupWireMap, 60000)
                && !CompatBeamRelayPolicy.IsValidReceivedWireGunId(null, undeclaredWire)
                && CompatBeamRelayPolicy.IsValidReceivedWireGunId(null, CompatBeamMeshWire.NoGunWireId));

            // 4b: Codec round-trip (single-chunk and multi-chunk) + receiver pure-render lifecycle
            FakeBeamRenderSink sink = new FakeBeamRenderSink();
            CompatBeamMeshReceiver recv = new CompatBeamMeshReceiver(sink);
            byte[] buf = new byte[CompatBeamMeshWire.MaxPacketBytes];

            int vCount = 152; // 3 chunks: 72, 72, 8
            CompatBeamVertex[] verts = new CompatBeamVertex[vCount];
            for (int i = 0; i < vCount; i++)
            {
                verts[i] = new CompatBeamVertex
                {
                    X = (i - 76) * 0.25f,
                    Y = (i % 4) * 0.5f,
                    Z = 0.125f,
                    U = (i % 4) * 0.25f,
                    V = (i % 2) * 0.5f,
                    R = (byte)(i & 255),
                    G = 180,
                    B = 90,
                    A = 255
                };
            }

            CompatBeamMeshHeader hdr = default(CompatBeamMeshHeader);
            hdr.Slot = 2;
            hdr.Id = 77u;
            hdr.Sequence = 10u;
            hdr.WireGunId = (ushort)undeclaredWire;
            hdr.Kind = CompatBeamMeshWire.GenericBeamKind;
            hdr.Flags = CompatBeamMeshWire.FlagVisible | CompatBeamMeshWire.FlagTintColor;
            hdr.Shader = 2;
            hdr.Pattern = QuadPattern;
            hdr.PosX = 33.5f; hdr.PosY = -14.25f; hdr.PosZ = 0f;
            hdr.Emission = 12.5f;
            hdr.TintR = 255; hdr.TintG = 64; hdr.TintB = 32; hdr.TintA = 255;
            hdr.SortingOrder = 11;
            hdr.Layer = 9;

            Check("codec/validate-valid-frame", CompatBeamMeshCodec.ValidateForEncode(hdr, verts, vCount, MaxPeers));

            byte[][] chunks = new byte[3][];
            int[] starts = new int[] { 0, 72, 144 };
            int[] counts = new int[] { 72, 72, 8 };
            for (int c = 0; c < 3; c++)
            {
                int written;
                bool encOk = CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts,
                    vCount, starts[c], counts[c], MaxPeers, buf, out written);
                Check("codec/encode-chunk-" + c, encOk && written == CompatBeamMeshCodec.PacketLength(counts[c]));
                chunks[c] = new byte[written];
                Array.Copy(buf, chunks[c], written);
            }

            int outSlot; uint outId; bool committed;
            Check("recv/ingest-c2", recv.IngestPacket(chunks[2], chunks[2].Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 20f, out outSlot, out outId, out committed) && !committed);
            Check("recv/ingest-c0", recv.IngestPacket(chunks[0], chunks[0].Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 20.02f, out outSlot, out outId, out committed) && !committed);
            Check("recv/ingest-c1", recv.IngestPacket(chunks[1], chunks[1].Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 20.04f, out outSlot, out outId, out committed) && committed);
            Check("recv/active-count-1", recv.ActiveCount == 1 && recv.PendingCount == 0 && recv.PendingBytesTotal == 0);
            Check("recv/sink-applied-once", sink.ApplyCalls == 1 && sink.Live.Count == 1);

            CompatBeamMeshFrame activeFrame;
            Check("recv/get-active-frame", recv.TryGetActiveFrame(2, 77u, out activeFrame));
            Check("recv/roundtrip-header", activeFrame.Header.WireGunId == (ushort)undeclaredWire
                && activeFrame.Header.PosX == 33.5f && activeFrame.Header.PosY == -14.25f
                && activeFrame.Header.Emission == 12.5f && activeFrame.Header.SortingOrder == 11
                && activeFrame.VertexCount == vCount);
            Check("recv/roundtrip-vertex-0", Math.Abs(activeFrame.Vertices[0].X - verts[0].X) < 0.02f
                && activeFrame.Vertices[0].R == verts[0].R && activeFrame.Vertices[0].G == 180);
            Check("recv/roundtrip-vertex-last", Math.Abs(activeFrame.Vertices[vCount - 1].X - verts[vCount - 1].X) < 0.02f
                && activeFrame.Vertices[vCount - 1].R == verts[vCount - 1].R);

            // 4c: Sequence update reuses render handle in-place (ApplyCalls increments, Live.Count stays 1)
            hdr.Sequence = 11u;
            hdr.PosX = 40f;
            int wSingle;
            Check("codec/encode-single-chunk-update", CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 4, 0, 4, MaxPeers, buf, out wSingle));
            Check("recv/update-in-place", recv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 20.10f, out outSlot, out outId, out committed)
                && committed && sink.ApplyCalls == 2 && sink.Live.Count == 1 && sink.DestroyCalls == 0);

            // 4d: Explicit EndBeam destroys render handle and latches ended so late fragments cannot resurrect
            recv.EndBeam(2, 77u);
            Check("lifecycle/end-destroys-handle", recv.ActiveCount == 0 && sink.Live.Count == 0 && sink.DestroyCalls == 1);
            hdr.Sequence = 12u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 4, 0, 4, MaxPeers, buf, out wSingle);
            Check("lifecycle/ended-latch-blocks-resurrection",
                recv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 20.20f, out outSlot, out outId, out committed)
                && !committed && recv.ActiveCount == 0 && sink.Live.Count == 0);

            // 4e: Pending timeout (0.25s) frees pending bytes; active stale timeout (1.25s) destroys beam
            hdr.Id = 78u; hdr.Sequence = 1u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 144, 0, 72, MaxPeers, buf, out wSingle);
            Check("lifecycle/pending-open", recv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 30f, out outSlot, out outId, out committed)
                && !committed && recv.PendingCount == 1 && recv.PendingBytesTotal == 144 * CompatBeamMeshWire.VertexPendingBytes);
            recv.Tick(30.30f);
            Check("lifecycle/pending-expired", recv.PendingCount == 0 && recv.PendingBytesTotal == 0);

            hdr.Id = 79u; hdr.Sequence = 1u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 4, 0, 4, MaxPeers, buf, out wSingle);
            Check("lifecycle/active-open", recv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 40f, out outSlot, out outId, out committed)
                && committed && recv.ActiveCount == 1);
            recv.Tick(41.30f);
            Check("lifecycle/active-stale-destroyed", recv.ActiveCount == 0 && sink.Live.Count == 0 && sink.DestroyCalls == 2);

            // 4f: RetireSlot & Clear clean up cleanly
            hdr.Id = 80u; hdr.Sequence = 1u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 4, 0, 4, MaxPeers, buf, out wSingle);
            recv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 50f, out outSlot, out outId, out committed);
            hdr.Slot = 3; hdr.Id = 81u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 4, 0, 4, MaxPeers, buf, out wSingle);
            recv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 50f, out outSlot, out outId, out committed);
            Check("lifecycle/two-slots-active", recv.ActiveCount == 2);
            recv.RetireSlot(2);
            Check("lifecycle/retire-slot-2", recv.ActiveCount == 1 && sink.Live.Count == 1);
            recv.Clear();
            Check("lifecycle/clear-all", recv.ActiveCount == 0 && sink.Live.Count == 0 && recv.PendingBytesTotal == 0);

            // 4g: Negative controls & malformed / forged input rejection
            hdr.Slot = 2; hdr.Id = 90u; hdr.Sequence = 1u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 4, 0, 4, MaxPeers, buf, out wSingle);
            byte[] validBase = new byte[wSingle];
            Array.Copy(buf, validBase, wSingle);

            // Truncated header & truncated payload & trailing garbage
            Check("neg/null-packet", !recv.IngestPacket(null, 0, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            Check("neg/truncated-header", !recv.IngestPacket(validBase, 32, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            Check("neg/truncated-payload", !recv.IngestPacket(validBase, validBase.Length - 4, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            byte[] trailing = new byte[validBase.Length + 4];
            Array.Copy(validBase, trailing, validBase.Length);
            Check("neg/trailing-garbage", !recv.IngestPacket(trailing, trailing.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));

            // Wrong magic / type / revision
            byte[] bad = (byte[])validBase.Clone(); bad[0] ^= 0xFF;
            Check("neg/wrong-magic", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[4] = 0x77;
            Check("neg/wrong-msgtype", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[7] = (byte)(ProtocolRevision + 1);
            Check("neg/wrong-revision", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));

            // Forged shooter (self slot, > MaxPeers, id=0, seq=0)
            bad = (byte[])validBase.Clone(); bad[5] = 1; // localSlot == 1
            Check("neg/forged-self-slot", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[5] = 4; // > MaxPeers(3)
            Check("neg/forged-over-max-slot", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[8] = bad[9] = bad[10] = bad[11] = 0;
            Check("neg/zero-id", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[12] = bad[13] = bad[14] = bad[15] = 0;
            Check("neg/zero-sequence", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));

            // Illegal wireGunId (non-gun passive wireId, unknown wireId)
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 16, passiveWire);
            Check("neg/non-gun-wireid", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 16, 55555);
            Check("neg/unknown-wireid", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));

            // Illegal vertex counts, over-cap total, unaligned start, reserved byte, flags/shader/layer/part/pattern
            bad = (byte[])validBase.Clone(); bad[6] = 0;
            Check("neg/zero-chunk-count", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 26, 2052);
            Check("neg/over-max-vertices", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 28, 4);
            Check("neg/unaligned-chunk-start", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[55] = 1;
            Check("neg/nonzero-reserved-byte", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[22] = 0x20;
            Check("neg/invalid-flags", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[23] = 3;
            Check("neg/invalid-shader", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[54] = 32;
            Check("neg/invalid-layer", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); bad[21] = 1;
            Check("neg/invalid-part", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 30, 0);
            Check("neg/invalid-quad-pattern", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));

            // NaN / Infinity / out-of-range position & emission & vertex offset
            bad = (byte[])validBase.Clone(); Array.Copy(BitConverter.GetBytes(float.NaN), 0, bad, 32, 4);
            Check("neg/nan-position", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); Array.Copy(BitConverter.GetBytes(float.PositiveInfinity), 0, bad, 36, 4);
            Check("neg/inf-position", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); Array.Copy(BitConverter.GetBytes(1e6f), 0, bad, 32, 4);
            Check("neg/huge-position", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); Array.Copy(BitConverter.GetBytes(float.NegativeInfinity), 0, bad, 44, 4);
            Check("neg/inf-emission", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); Array.Copy(BitConverter.GetBytes(60000f), 0, bad, 44, 4);
            Check("neg/huge-emission", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 64, short.MinValue);
            Check("neg/vertex-short-min", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));
            bad = (byte[])validBase.Clone(); WriteMeshShort(bad, 64, 32704); // 511.0f >= 511f
            Check("neg/vertex-over-511", !recv.IngestPacket(bad, bad.Length, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 60f, out outSlot, out outId, out committed));

            // Encoder rejection of NaN/Inf, |v|>=511f, invalid UV, >MaxVertices
            CompatBeamVertex[] badVerts = new CompatBeamVertex[4];
            badVerts[0].X = float.NaN;
            Check("neg/encode-nan-vertex", !CompatBeamMeshCodec.ValidateForEncode(hdr, badVerts, 4, MaxPeers));
            badVerts[0].X = 511f;
            Check("neg/encode-511-vertex", !CompatBeamMeshCodec.ValidateForEncode(hdr, badVerts, 4, MaxPeers));
            badVerts[0].X = 1f; badVerts[0].U = 1.5f;
            Check("neg/encode-uv-gt-1", !CompatBeamMeshCodec.ValidateForEncode(hdr, badVerts, 4, MaxPeers));
            badVerts[0].U = -0.1f;
            Check("neg/encode-uv-lt-0", !CompatBeamMeshCodec.ValidateForEncode(hdr, badVerts, 4, MaxPeers));

            // Conflicting duplicate chunk & sequence tombstone
            hdr.Id = 91u; hdr.Sequence = 5u;
            int w0, w1;
            byte[] conflictC0 = new byte[CompatBeamMeshCodec.PacketLength(72)];
            byte[] conflictC0Bad = new byte[CompatBeamMeshCodec.PacketLength(72)];
            byte[] conflictC1 = new byte[CompatBeamMeshCodec.PacketLength(72)];
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 144, 0, 72, MaxPeers, conflictC0, out w0);
            Array.Copy(conflictC0, conflictC0Bad, w0);
            conflictC0Bad[64 + 10] ^= 0x55; // alter vertex color in duplicate chunk 0
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 144, 72, 72, MaxPeers, conflictC1, out w1);

            Check("neg/conflict-open", recv.IngestPacket(conflictC0, w0, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 70f, out outSlot, out outId, out committed) && !committed);
            Check("neg/conflict-reject-duplicate", !recv.IngestPacket(conflictC0Bad, w0, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 70.01f, out outSlot, out outId, out committed));
            Check("neg/conflict-tombstone-blocks-late-c1",
                recv.IngestPacket(conflictC1, w1, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 70.02f, out outSlot, out outId, out committed)
                && !committed && recv.PendingCount == 0 && recv.PendingBytesTotal == 0);

            // 4h: Hot-path zero-GC allocation check (steady-state single-chunk encode + ingest + tick)
            FakeBeamRenderSink noopSink = new FakeBeamRenderSink();
            CompatBeamMeshReceiver hotRecv = new CompatBeamMeshReceiver(null);
            hdr.Id = 200u; hdr.Sequence = 1u;
            CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 16, 0, 16, MaxPeers, buf, out wSingle);
            hotRecv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 100f, out outSlot, out outId, out committed);
            hotRecv.Tick(100.05f);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long memBefore = GC.GetTotalMemory(true);
            int gen0Before = GC.CollectionCount(0);
            for (int iter = 0; iter < 1000; iter++)
            {
                hdr.Sequence = (uint)(2 + iter);
                CompatBeamMeshCodec.TryEncodeChunk(Magic, ProtocolRevision, hdr, verts, 16, 0, 16, MaxPeers, buf, out wSingle);
                hotRecv.IngestPacket(buf, wSingle, Magic, ProtocolRevision, MaxPeers, 1, mod.pickupWireMap, 100f + iter * 0.001f, out outSlot, out outId, out committed);
                hotRecv.Tick(100f + iter * 0.001f);
            }
            int gen0After = GC.CollectionCount(0);
            long memAfter = GC.GetTotalMemory(false);
            Check("perf/hot-path-zero-gc-gen0", gen0After == gen0Before && (memAfter - memBefore) == 0,
                "gen0Delta=" + (gen0After - gen0Before) + " bytesDelta=" + (memAfter - memBefore));
        }
#endif
    }
}
