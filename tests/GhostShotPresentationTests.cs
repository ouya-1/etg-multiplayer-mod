using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public string name;
        public static implicit operator bool(Object value) { return value != null && !value.destroyed; }
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
        public static void DestroyImmediate(Object value) { Destroy(value); }
        public static GameObject Instantiate(GameObject source) { return source.Clone(); }
        public static GameObject Instantiate(GameObject source, Vector3 position, Quaternion rotation)
        {
            GameObject result = source.Clone();
            result.transform.position = position;
            result.transform.rotation = rotation;
            return result;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : Component { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>(bool includeInactive = false) where T : Component { return gameObject.GetComponentInChildren<T>(includeInactive); }
    }
    public class GameObject : Object
    {
        public Transform transform;
        public bool active = true;
        public int layer;
        public readonly List<Component> components = new List<Component>();
        public GameObject() { transform = new Transform { gameObject = this }; }
        public void SetActive(bool value) { active = value; }
        public T Add<T>() where T : Component, new() { var part = new T { gameObject = this }; components.Add(part); return part; }
        public T GetComponent<T>() where T : Component
        {
            foreach (Component part in components) if (part is T && !part.destroyed) return (T)part;
            return null;
        }
        public T GetComponentInChildren<T>(bool includeInactive = false) where T : Component
        {
            T part = GetComponent<T>();
            if (part != null) return part;
            foreach (Transform child in transform.children)
            {
                if (!includeInactive && !child.gameObject.active) continue;
                part = child.gameObject.GetComponentInChildren<T>(includeInactive);
                if (part != null) return part;
            }
            return null;
        }
        public GameObject Clone()
        {
            var copy = new GameObject { name = name, layer = layer, active = active };
            copy.transform.localPosition = transform.localPosition;
            copy.transform.localRotation = transform.localRotation;
            copy.transform.localScale = transform.localScale;
            foreach (Component part in components)
            {
                if (part is Projectile) copy.Add<Projectile>();
                else if (part is SpeculativeRigidbody) copy.Add<SpeculativeRigidbody>();
                else if (part is MeshRenderer)
                {
                    MeshRenderer renderer = copy.Add<MeshRenderer>();
                    renderer.sharedMaterial = ((MeshRenderer)part).sharedMaterial;
                    renderer.enabled = ((MeshRenderer)part).enabled;
                }
                else if (part is tk2dSprite) copy.Add<tk2dSprite>();
            }
            foreach (Transform child in transform.children) child.gameObject.Clone().transform.SetParent(copy.transform, false);
            Projectile projectile = copy.GetComponent<Projectile>();
            if (projectile != null) { Projectile.awakes++; projectile.Awake(); }
            return copy;
        }
    }
    public class Transform
    {
        public GameObject gameObject;
        public Transform parent;
        public readonly List<Transform> children = new List<Transform>();
        public Vector3 localPosition, localScale = new Vector3(1, 1, 1);
        public Quaternion localRotation;
        public Quaternion rotation { get { return localRotation; } set { localRotation = value; } }
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.position + localPosition; }
            set { localPosition = parent == null ? value : value - parent.position; }
        }
        public void SetParent(Transform value, bool worldPositionStays) { parent = value; value.children.Add(this); }
        public Transform Find(string value) { foreach (Transform child in children) if (child.gameObject.name == value) return child; return null; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3(first.x - second.x, first.y - second.y, first.z - second.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public float ToAngle() { return (float)(Math.Atan2(y, x) * 180 / Math.PI); }
    }
    public struct Vector4 { public float x, y, z, w; public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public struct Quaternion { public float angle; public static Quaternion Euler(float x, float y, float z) { return new Quaternion { angle = z }; } }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color clear { get { return new Color(); } }
    }
    public class Material : Object
    {
        public string shader;
        public int renderQueue = 3000;
        public readonly Dictionary<string, Color> colors = new Dictionary<string, Color>();
        public readonly Dictionary<string, Vector4> vectors = new Dictionary<string, Vector4>();
        public Material() { }
        public Material(Material source) { shader = source.shader; renderQueue = source.renderQueue; }
        public void SetColor(string property, Color value) { colors[property] = value; }
        public void SetVector(string property, Vector4 value) { vectors[property] = value; }
    }
    public class MeshRenderer : Component
    {
        public bool enabled = true;
        public string sortingLayerName;
        public Material sharedMaterial = new Material();
        public Material material { get { return sharedMaterial; } set { sharedMaterial = value; } }
    }
}
public class BraveCache { public bool hasSprite; public tk2dBaseSprite sprite; }
public partial class BraveBehaviour : Component
{
    private readonly BraveCache cache = new BraveCache();
    private BraveCache GetCache() { return cache; }
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public tk2dSpriteAnimator spriteAnimator;
}
public class tk2dSpriteAnimator : Component { }
public class tk2dBaseSprite : BraveBehaviour
{
    public Vector3 scale = new Vector3(1, 1, 1);
    public float HeightOffGround;
    public bool usesOverrideMaterial;
    public Color color;
    public MeshRenderer renderer { get { return GetComponent<MeshRenderer>(); } }
    public void UpdateZDepth() { Vector3 current = transform.position; transform.position = new Vector3(current.x, current.y, current.y - HeightOffGround); }
}
public class tk2dSprite : tk2dBaseSprite { }
public class ProjectileData { public float damage; }
public class BulletScriptSettings { }
public partial class Projectile : BraveBehaviour
{
    public static int awakes;
    public static float CurrentProjectileDepth = .8f;
    public bool enabled = true, PenetratesInternalWalls;
    public ProjectileData baseData;
    public BulletScriptSettings BulletScriptSettings;
    private Transform m_transform;
    private float m_cachedInitialDamage;
    private MeshRenderer m_renderer;
    private void OnPreTileCollision() { }
    private void OnPreCollision(SpeculativeRigidbody first, PixelCollider firstCollider, SpeculativeRigidbody second, PixelCollider secondCollider) { }
    private void OnTileCollision() { }
    private void OnRigidbodyCollision() { }
}
public class AIActor { public bool IsNormalEnemy = true; public object CompanionOwner; }
public class PixelCollider { public bool IsTrigger; public int CollisionLayerIgnoreOverride; }
public enum CollisionLayer { PlayerHitBox }
public enum ColliderType { HitBox }
public static class CollisionMask { public static int LayerToMask(CollisionLayer layer) { return 1; } }
public class CollisionData { }
public class SpeculativeRigidbody : BraveBehaviour
{
    public delegate void OnPreTileCollisionDelegate();
    public delegate void OnPreRigidbodyCollisionDelegate(SpeculativeRigidbody first, PixelCollider firstCollider, SpeculativeRigidbody second, PixelCollider secondCollider);
    public delegate void OnTileCollisionDelegate();
    public delegate void OnRigidbodyCollisionDelegate();
    public OnPreTileCollisionDelegate OnPreTileCollision;
    public OnPreRigidbodyCollisionDelegate OnPreRigidbodyCollision;
    public OnTileCollisionDelegate OnTileCollision;
    public OnRigidbodyCollisionDelegate OnRigidbodyCollision;
    public Action<CollisionData> OnCollision;
    public Action<SpeculativeRigidbody, SpeculativeRigidbody, CollisionData> OnTriggerCollision;
    public bool enabled = true, CollideWithTileMap, CollideWithOthers, CanPush, CanBePushed, UpdateCollidersOnRotation, UpdateCollidersOnScale;
    public Vector2 Velocity;
    public tk2dBaseSprite TK2DSprite;
    public AIActor aiActor;
    public List<PixelCollider> PixelColliders = new List<PixelCollider> { new PixelCollider() };
    public void Reinitialize() { }
    public Vector2 GetUnitCenter(ColliderType type) { return transform.position; }
}
public static class PhysicsEngine { public static bool SkipCollision; }
public static class DepthLookupManager { public static void ProcessRenderer(MeshRenderer renderer) { renderer.sortingLayerName = "Player"; } }
public static class ShaderCache { public static string Acquire(string name) { return name; } }
public static class BraveMathCollege { public static Vector2 DegreesToVector(float angle, float speed) { return new Vector2((float)Math.Cos(angle * Math.PI / 180) * speed, (float)Math.Sin(angle * Math.PI / 180) * speed); } }
public class Gun { public Module DefaultModule = new Module(); public class Module { public List<Projectile> projectiles = new List<Projectile>(); } }
public static class PickupObjectDatabase { public static Gun gun; public static object GetById(int id) { return gun; } }
public class GameManager { public static GameManager Instance = new GameManager(); public bool IsLoadingLevel, IsFoyer, IsPaused; public PlayerController PrimaryPlayer; }
public class PlayerController : BraveBehaviour { public bool IsGhost, AcceptingNonMotionInput, SuppressThisClick; public int PlayerIDX; }
public static class Time { public static float timeScale = 1; }
public static class BraveTime { public static float DeltaTime = .1f; }
public static class GungeonActions { public enum GungeonActionType { Shoot } }
public class BraveInput
{
    public class Actions { public Actions ShootAction { get { return this; } } public bool IsPressed; }
    public Actions ActiveActions = new Actions();
    public static BraveInput GetInstanceForPlayer(int index) { throw new InvalidOperationException("input outside presentation test"); }
    public bool GetButtonUp(GungeonActions.GungeonActionType action) { return false; }
    public bool GetButtonDown(GungeonActions.GungeonActionType action) { return false; }
    public bool GetButton(GungeonActions.GungeonActionType action) { return false; }
    public void ConsumeButtonUp(GungeonActions.GungeonActionType action) { }
    public void ConsumeButtonDown(GungeonActions.GungeonActionType action) { }
}

namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4D475445; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private const int GhostShotGunId = 197;
        private const float GhostShotScale = .7f, GhostShotAlpha = .7f, GhostShotSpeed = 18, GhostShotInterval = .2f, GhostShotLifetime = GhostShotWire.MaxAge, PeerTimeout = 8;
        private static readonly Color GhostFormColor = new Color(.65f, .65f, .65f, 1);
        private static readonly System.Reflection.MethodInfo GhostShotAimMethod = null;
        private sealed class CoopLife { public bool downed = true; public Guid identity = Guid.NewGuid(); public int deaths = 1; }
        private sealed class Peer { public int assignedSlot; public float lastRx; public bool recoveryRequired; }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>(), remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<uint, GhostShot> ghostShots = new Dictionary<uint, GhostShot>();
        private readonly Dictionary<SpeculativeRigidbody, GhostShot> ghostShotBodies = new Dictionary<SpeculativeRigidbody, GhostShot>();
        private readonly Dictionary<int, GhostShotEmitter> ghostShotEmitters = new Dictionary<int, GhostShotEmitter>();
        private readonly List<GhostShot> scratchGhostShots = new List<GhostShot>();
        private uint ghostShotSampleSequence, receivedGhostShotSequence, localGhostShotSequence;
        private float nextLocalGhostShotAt, ghostShotSendTimer, ghostShotTime;
        private long ghostShotHits, ghostShotBlocked, ghostShotIntents;
        private int hostFloorCounter = 3, myFloor = 3, mySlot = 1;
        private bool hosting, IsClient = true, sessionStarted = true, settlementPending, settlementFinalized, gameOverRequested, localDowned, CheckpointLocalBlocked;
        private CoopLife localVitals = new CoopLife();
        private object manualPeer;
        private bool LocalVitalsReady() { return true; }
        private bool BackgroundInputGuardActive() { return false; }
        private void GhostShotCollision(CollisionData collision) { }
        private void AcceptGhostShotIntent(int slot, GhostShotIntent intent) { throw new InvalidOperationException("input outside presentation test"); }
        private void SendWorldPacket(byte[] packet, object target) { }
        private bool BroadcastWorldPacket(byte[] packet) { return true; }
        private void BroadcastGhostShotState() { }
        private static int checks, failures;
        private static void Check(bool condition, string label) { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } }
        private static void InstallPrefab()
        {
            var root = new GameObject { name = "Pea_Projectile", layer = 10 };
            root.Add<SpeculativeRigidbody>();
            Projectile prefab = root.Add<Projectile>();
            var sprite = new GameObject { name = "Sprite", layer = 22 };
            sprite.transform.SetParent(root.transform, false);
            sprite.Add<MeshRenderer>();
            sprite.Add<tk2dSprite>();
            var light = new GameObject { name = "light" };
            light.transform.SetParent(sprite.transform, false);
            PickupObjectDatabase.gun = new Gun();
            PickupObjectDatabase.gun.DefaultModule.projectiles.Add(prefab);
        }
        private static byte[] State(int slot, uint sequence)
        {
            return GhostShotWire.BuildState(ProtocolRevision, sequence, new List<GhostShotFrame> {
                new GhostShotFrame { Id = 1, Slot = slot, Episode = 1, RequestSequence = 1, X = 12, Y = 24, Angle = 0 }
            });
        }
        private static EtgMultiplayerPlugin Client(int emitter)
        {
            var client = new EtgMultiplayerPlugin();
            client.coopLives[emitter] = new CoopLife();
            client.remotePlayers[emitter] = new Peer { assignedSlot = emitter };
            return client;
        }
        public static int Main()
        {
            InstallPrefab();
            Projectile prefab = PickupObjectDatabase.gun.DefaultModule.projectiles[0];
            Check(prefab.sprite == null && prefab.GetComponentInChildren<tk2dBaseSprite>(true) != null,
                "native getter cannot resolve prefab child before Awake");
            var host = new EtgMultiplayerPlugin { hosting = true, IsClient = false };
            var physical = new GhostShot { frame = GhostShotWire.ReadStateFrame(State(0, 1), 0) };
            host.CreateGhostShotView(physical, true);
            Check(physical.sprite != null && physical.body != null && physical.view.GetComponent<Projectile>() == null,
                "host whole-root clone invokes native Awake before removing Projectile");
            Check(prefab.sprite == null, "cloning host root does not populate asset cache");
            int nativeAwakes = Projectile.awakes;
            GameManager.Instance.PrimaryPlayer = new GameObject().Add<PlayerController>();
            for (int emitter = 0; emitter < 4; emitter++)
            {
                var client = Client(emitter);
                try { client.HandleGhostShotState(State(emitter, 1)); }
                catch (NullReferenceException) { Check(false, "client creates view from cold prefab slot " + emitter); continue; }
                Check(client.ghostShots.Count == 1, "state creates client visual slot " + emitter);
                GhostShot shot = client.ghostShots[1];
                GameObject view = shot.view;
                Check(view.GetComponentInChildren<Projectile>() == null && view.GetComponentInChildren<SpeculativeRigidbody>() == null
                    && Projectile.awakes == nativeAwakes, "client sprite clone cannot enter projectile lifecycle slot " + emitter);
                Check(shot.sprite.gameObject.layer == 22 && shot.sprite.renderer.enabled && view.active
                    && shot.sprite.renderer.sortingLayerName == "Player", "client layer and renderer enabled slot " + emitter);
                Check(shot.material.shader == "Brave/PlayerShader" && shot.material.renderQueue == physical.material.renderQueue
                    && shot.material.colors["_FlatColor"].r == .65f && shot.material.vectors["_SpecialFlags"].x == 1
                    && shot.sprite.color.a == .7f && shot.sprite.scale.x == .7f, "client material matches physical ghost slot " + emitter);
                client.TickGhostShots(.1f);
                Check(client.ghostShots.Count == 1 && Math.Abs(view.transform.position.x - 13.8f) < .001f
                    && Math.Abs(shot.sprite.transform.position.z - 23.2f) < .001f,
                    "real tick keeps emitter echo and remote views positioned slot " + emitter);
                client.HandleGhostShotState(State(emitter, 2));
                Check(ReferenceEquals(view, client.ghostShots[1].view) && view.transform.position.x == 12,
                    "subsequent snapshot updates original renderer slot " + emitter);
                client.HandleGhostShotEnd(GhostShotWire.BuildEnd(ProtocolRevision, new GhostShotTerminal {
                    Id = 1, Slot = emitter, SampleSequence = 3, Outcome = GhostShotWire.Hit, X = 13, Y = 24 }));
                Check(client.ghostShots.Count == 0 && view.destroyed && !view.active && shot.material.destroyed,
                    "terminal retires client renderer and material slot " + emitter);
            }
            if (failures == 0)
            {
                for (int reason = 0; reason < 7; reason++)
                {
                    var client = Client(0);
                    client.HandleGhostShotState(State(0, 1));
                    GameObject view = client.ghostShots[1].view;
                    if (reason == 0) client.coopLives[0].downed = false;
                    if (reason == 1) client.coopLives[0].identity = Guid.NewGuid();
                    if (reason == 2) client.coopLives[0].deaths++;
                    if (reason == 3) client.myFloor++;
                    if (reason == 4) client.remotePlayers[0].lastRx = 9;
                    if (reason == 5) client.sessionStarted = false;
                    if (reason == 6) client.ghostShots[1].frame.Age = GhostShotLifetime;
                    client.TickGhostShots(.1f);
                    Check(client.ghostShots.Count == 0 && view.destroyed, "real lifecycle retires view reason " + reason);
                }
            }
            Console.WriteLine("RESULT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
