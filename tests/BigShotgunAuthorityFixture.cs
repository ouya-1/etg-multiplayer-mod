using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        internal bool destroyed;
        private static readonly List<Object> retiring = new List<Object>();
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object first, Object second) { return (!(bool)first && !(bool)second) || ReferenceEquals(first, second); }
        public static bool operator !=(Object first, Object second) { return !(first == second); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) retiring.Add(value); }
        public static void FlushDestroy()
        {
            foreach (Object value in retiring.ToArray())
            {
                GameObject root = value as GameObject;
                if (root != null) root.Retire(); else value.destroyed = true;
            }
            retiring.Clear();
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentsInChildren<T>(true).FirstOrDefault(); }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class
        { return gameObject.GetComponentsInChildren<T>(includeInactive).FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : class { return gameObject.GetComponentsInChildren<T>(includeInactive); }
    }
    public class Behaviour : Component { public bool enabled = true; }
    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator iterator) { return FixtureScheduler.Start(this, iterator); }
    }
    public class Coroutine { }
    public class GameObject : Object
    {
        internal readonly List<Component> components = new List<Component>();
        public static readonly List<GameObject> all = new List<GameObject>();
        public readonly Transform transform;
        public string name;
        public int layer;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string value = "fixture")
        { name = value; transform = new Transform { gameObject = this }; components.Add(transform); all.Add(this); }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T { gameObject = this }; components.Add(component); return component; }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>(bool includeInactive = false) where T : class
        {
            List<T> values = new List<T>();
            if (includeInactive || activeInHierarchy) values.AddRange(components.OfType<T>());
            foreach (Transform child in transform.children) values.AddRange(child.gameObject.GetComponentsInChildren<T>(includeInactive));
            return values.ToArray();
        }
        public void SetActive(bool active) { activeSelf = active; }
        internal void Retire()
        {
            foreach (Transform child in transform.children.ToArray()) child.gameObject.Retire();
            destroyed = true; foreach (Component component in components) component.destroyed = true;
        }
    }
    public class Transform : Component
    {
        internal readonly List<Transform> children = new List<Transform>();
        private Transform owner;
        private Vector3 local;
        public Vector3 localScale = Vector3.one;
        public Quaternion rotation = Quaternion.identity;
        public Transform parent
        {
            get { return owner; }
            set
            {
                Vector3 world = position;
                if (owner != null) owner.children.Remove(this);
                owner = value; if (owner != null) owner.children.Add(this);
                position = world;
            }
        }
        public Vector3 position { get { return owner == null ? local : owner.position + local; } set { local = owner == null ? value : value - owner.position; } }
        public Vector3 localPosition { get { return local; } set { local = value; } }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
        public static Vector2 operator +(Vector2 first, Vector2 second) { return new Vector2(first.x + second.x, first.y + second.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1, 1, 1); } }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3(first.x + second.x, first.y + second.y, first.z + second.z); }
        public static Vector3 operator -(Vector3 first, Vector3 second) { return new Vector3(first.x - second.x, first.y - second.y, first.z - second.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static Vector3 Lerp(Vector3 first, Vector3 second, float ratio) { return first + (second - first) * Mathf.Clamp(ratio, 0, 1); }
        public Vector2 XY() { return this; }
    }
    public struct Quaternion
    {
        public float angle;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth)
        { if (horizontal != 0 || vertical != 0) throw new NotSupportedException("Fixture supports native Z rotation only"); return new Quaternion { angle = depth }; }
        public static Quaternion operator *(Quaternion first, Quaternion second) { return new Quaternion { angle = first.angle + second.angle }; }
    }
    public static class Mathf
    {
        public static float Min(float first, float second) { return Math.Min(first, second); }
        public static float Max(float first, float second) { return Math.Max(first, second); }
        public static float Pow(float value, float power) { return (float)Math.Pow(value, power); }
        public static float Clamp(float value, float low, float high) { return Math.Max(low, Math.Min(high, value)); }
        public static int Clamp(int value, int low, int high) { return Math.Max(low, Math.Min(high, value)); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
    public static class Time { public static float unscaledTime, deltaTime; }
    public class Texture : Object { }
    public class Texture2D : Texture { }
    public class Material : Object
    {
        public readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>();
        public void SetTexture(string key, Texture value) { textures[key] = value; }
    }
    public class Renderer : Behaviour { public readonly Material material = new Material(); }
}

public static class FixtureScheduler
{
    private sealed class Job { public MonoBehaviour owner; public IEnumerator iterator; public Action context; }
    private static readonly List<Job> jobs = new List<Job>();
    public static Action Context;
    public static int Count { get { return jobs.Count; } }
    public static Coroutine Start(MonoBehaviour owner, IEnumerator iterator)
    {
        Job job = new Job { owner = owner, iterator = iterator, context = Context };
        if (iterator.MoveNext()) jobs.Add(job); else Dispose(job);
        return new Coroutine();
    }
    private static void Dispose(Job job) { IDisposable disposable = job.iterator as IDisposable; if (disposable != null) disposable.Dispose(); }
    public static void Step(float delta)
    {
        Time.deltaTime = delta; Time.unscaledTime += delta;
        foreach (Job job in jobs.ToArray())
        {
            if (job.context != null) job.context();
            if (!job.owner || !job.iterator.MoveNext()) { jobs.Remove(job); Dispose(job); }
        }
        UnityEngine.Object.FlushDestroy();
    }
    public static void Clear() { foreach (Job job in jobs) Dispose(job); jobs.Clear(); Context = null; }
}
public struct IntVector2
{
    public int x, y;
    public IntVector2(int horizontal, int vertical) { x = horizontal; y = vertical; }
}
namespace Dungeonator
{
    public partial class RoomHandler
    {
        public RoomArea area = new RoomArea();
        public enum ActiveEnemyType { All }
        public readonly List<AIActor> activeEnemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType kind) { return activeEnemies; }
    }
    public class RoomArea { public IntVector2 basePosition = new IntVector2(100, 200); }
    public class Dungeon : MonoBehaviour { public DungeonData data = new DungeonData(); }
    public class DungeonData
    {
        public readonly Dictionary<IntVector2, RoomHandler> rooms = new Dictionary<IntVector2, RoomHandler>();
        public bool CheckInBoundsAndValid(IntVector2 cell) { return rooms.ContainsKey(cell); }
        public RoomHandler GetAbsoluteRoomFromPosition(IntVector2 cell) { return rooms[cell]; }
    }
}
public class EnemyIdentifier : Attribute { }
public class BraveBehaviour : MonoBehaviour
{
    private tk2dBaseSprite image;
    public tk2dBaseSprite sprite
    {
        get { if (destroyed) throw new InvalidOperationException("Retired actor sprite read"); return image; }
        set { image = value; }
    }
    public bool StealthDeath;
    public HealthHaver healthHaver;
    public BehaviorSpeculator behaviorSpeculator;
}
public class GameActor : BraveBehaviour { public Vector2 CenterPosition { get { return transform.position; } } }
public partial class AIActor : GameActor
{
    public string EnemyGuid;
    public Texture2D optionalPalette;
    public bool IsNormalEnemy = true, IsGone;
    public RoomHandler ParentRoom;
    public RoomHandler GetAbsoluteParentRoom() { return ParentRoom; }
}
class FlippableCover { }
public class PlayerController : GameActor
{
    public RoomHandler CurrentRoom;
    public Gun CurrentGun;
    public PlayerStats stats = new PlayerStats();
    public bool IsGhost;
    public MineCartController currentMineCart;
    public void ProcessHandAttachment() { throw new NotSupportedException("Prepared thrown-gun hand attachment is outside fixture"); }
}
public class MineCartController : MonoBehaviour
{
    public enum CartOccupationState { EMPTY, PLAYER }
    public CartOccupationState occupation;
    public SpeculativeRigidbody specRigidbody;
}
public class SpeculativeRigidbody : MonoBehaviour { public Vector2 UnitCenter; }
public class PlayerStats
{
    public enum StatType { AmmoCapacityMultiplier, DamageToBosses }
    public float ammoCapacity = 1;
    public float GetStatValue(StatType stat) { return ammoCapacity; }
}
public partial class Gun : BraveBehaviour
{
    public bool IsReloading = true, CanGainAmmo = true, InfiniteAmmo, RequiresFundsToShoot;
    public int PickupObjectId = 601, ammo = 10, maxAmmo = 50, ClipShotsRemaining;
    public GameActor m_owner;
    public GameActor CurrentOwner { get { return m_owner; } set { m_owner = value; } }
    public Transform m_localAttachPoint;
    public Action<PlayerController, Gun> OnAmmoChanged;
    private bool m_isPreppedForThrow;
    private float m_prepThrowTime;
    private tk2dBaseSprite m_sprite;
    private void HandleSpriteFlip(bool flip) { throw new NotSupportedException("Prepared thrown-gun sprite flip is outside fixture"); }
}
public class BehaviorSpeculator : Behaviour { public int interrupts; public void InterruptAndDisable() { interrupts++; enabled = false; } }
public class HealthHaver : BraveBehaviour
{
    public bool SuppressDeathSounds, IsDead, IsBoss;
    public bool throwOnDamage;
    public bool reportFixtureDamage;
    public int calls;
    public int observedApplyingHitSlot = -99;
    public string lastSource;
    public float currentHealth = 100;
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types = CoreDamageTypes.None,
        DamageCategory category = DamageCategory.Normal, bool ignoreInvulnerabilityFrames = false,
        PixelCollider collider = null, bool ignoreDamageCaps = false)
    {
        calls++; lastSource = source;
        observedApplyingHitSlot = EtgMultiplayer.EtgMultiplayerPlugin.FixtureApplyingHitSlot();
        IsDead = damage > 0;
        if (reportFixtureDamage)
        {
            object state = null;
            bool apply = EtgMultiplayer.EtgMultiplayerPlugin.NetworkDamagePrefix(this, 5, Vector2.zero, source,
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, false, ref state);
            if (apply)
            {
                currentHealth = Math.Max(0, currentHealth - 5);
                EtgMultiplayer.EtgMultiplayerPlugin.NetworkDamagePostfix(this, state);
            }
        }
        if (throwOnDamage) throw new FixtureNativeDamageFault();
    }
    public float GetCurrentHealth() { return currentHealth; }
    public float FixtureHealth { get { return currentHealth; } }
}
public sealed class FixtureNativeDamageFault : Exception { }
public enum CoreDamageTypes { None }
public enum DamageCategory { Normal, Unstoppable }
public class PixelCollider { }
public class tk2dSpriteCollectionData : UnityEngine.Object { }
public class tk2dBaseSprite : MonoBehaviour
{
    public tk2dSpriteCollectionData Collection;
    public int spriteId;
    public bool FlipY;
    public Vector2 centerOffset = new Vector2(.25f, .5f);
    public Renderer renderer;
    public Vector2 WorldCenter { get { return (Vector2)transform.position + centerOffset; } }
    public void SetSprite(tk2dSpriteCollectionData collection, int id)
    { Collection = collection; spriteId = id; if (renderer == null) renderer = gameObject.AddComponent<Renderer>(); }
}
public class tk2dSprite : tk2dBaseSprite { }
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public Dungeon Dungeon;
}
public class SpawnManager { public static SpawnManager Instance = new SpawnManager(); public Transform VFX = new GameObject("vfx").transform; }
public static class BraveTime { public static float DeltaTime { get { return Time.deltaTime; } } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public static class PickupObjectDatabase
{
    public static Gun template;
    public static UnityEngine.Object GetById(int id) { return id == 601 ? template : null; }
}

namespace EtgMultiplayer
{
    public struct PeerHandle { public int Slot; public bool IsValid { get { return Slot >= 0; } } }
    public struct TorchEvent { public bool Request; public int Slot, Id; public uint Revision; public float X, Y; }
    public struct DemonFaceWaterEvent { public bool Request; public int Slot, Id; public uint Sequence; public float X, Y; }
    public struct FireplaceEvent { public byte Slot; }
    public struct KickableEvent { public byte Slot; }
    public static class TorchWire
    {
        public const byte EnvironmentKind = 14;
        public static TorchEvent Read(byte[] packet) { throw new NotSupportedException("Unrelated torch branch"); }
        public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException("Unrelated torch validation"); }
    }
    public static class DemonFaceWaterWire
    {
        public const byte EnvironmentKind = 15;
        public static DemonFaceWaterEvent Read(byte[] packet) { throw new NotSupportedException("Unrelated water branch"); }
        public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException("Unrelated water validation"); }
    }
    public static class FireplaceWire
    {
        public const byte EnvironmentKind = 9;
        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out FireplaceEvent value) { throw new NotSupportedException("Unrelated fireplace branch"); }
    }
    public static class KickableWire
    {
        public const byte EnvironmentKind = 10;
        public static bool TryRead(byte[] packet, uint magic, byte revision, bool request, out KickableEvent value) { throw new NotSupportedException("Unrelated kickable branch"); }
    }
    public static class NpcBlocknerWire
    {
        public const byte EnvironmentKind = 17;
        public static bool Valid(byte[] packet, byte revision) { throw new NotSupportedException("Unrelated Blockner validation"); }
    }
    public static class CrestDoorWire { public const byte EnvironmentKind = 11; }
    public static class PressureDoorWire { public const byte EnvironmentKind = 8; }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool IsClient, hosting, sessionStarted = true, TransportReady = true, HasManualPeer = true;
        private bool vitalsReady = true, sceneReady = true;
        private byte mySlot;
        private uint sessionEpoch = 1;
        private int myFloor = 2, hostFloorCounter = 2;
        private float environmentSnapshotTimer;
        private PeerHandle manualPeer = new PeerHandle { Slot = 0 };
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private sealed class Peer
        {
            public int assignedSlot, environmentInFlight;
            public uint connectionGeneration = 1;
            public Guid participantId = Guid.NewGuid();
            public PeerHandle handle;
            public EnvironmentTransactionLedger environmentLedger = new EnvironmentTransactionLedger();
            public TransactionLedger blankLedger = new TransactionLedger();
        }
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private sealed class NpcPersonalVariant { public int source; }
        private sealed class Delivery { public byte[] packet; public int destination; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Peer, TransactionLedger> cursePotReportLedgers = new Dictionary<Peer, TransactionLedger>();
        private readonly List<Delivery> sent = new List<Delivery>();
        private const byte EnvironmentCursePot = 13, EnvironmentTruthChestUnsealed = 8, EnvironmentSellPit = 16,
            EnvironmentChestCarried = 7, EnvironmentDragunBridge = 7;
        private const int MaxPeers = 3;
        private readonly Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
        private int replayedEnvironment;
        private const string MineCartCrushSource = "Minecart Damage";
        private bool settlementPending, settlementFinalized;
        private HealthHaver devolvingHealth = null;
        private sealed class PlayerDamageObservation { public float health, armor; public uint projectile; }
        private sealed class PlayerRunStats { public Guid participantId; public int slot; public bool departed; public double damageDealt; public uint revision; }
        private bool BeforePlayerDamage(HealthHaver health, ref object observation) { return false; }
        private void AfterPlayerDamage(HealthHaver health, PlayerDamageObservation observation) { }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private int SessionPlayerCount() { return 2; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private bool CheckpointLocalBlocked { get { return false; } }
        private byte[] WrapWorldPacket(byte[] inner) { return inner; }
        private void NoteEnemyDeathCredit(HealthHaver health, DamageObservation observation) { }
        private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        private void QueueEnemyHit(int id, EnemyState enemy, float damage, Vector2 direction, CoreDamageTypes damageTypes,
            DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps, byte flags) { }
        private const float FireplacePositionWaitSeconds = 1;
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private bool LocalVitalsReady() { return vitalsReady; }
        private bool EnvironmentSceneReady() { return sceneReady; }
        private static bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        private static bool ValidNpcPersonalVariantPacket(byte[] packet) { throw Outside(); }
        private void HandleNpcPersonalVariantRequest(byte[] packet, Peer connection) { throw Outside(); }
        private byte ApplyNpcPersonalVariant(NpcPersonalVariant variant, Guid owner) { throw Outside(); }
        private void CompleteNpcPersonalVariant(uint transaction, byte status) { throw Outside(); }
        private void HandleCursePotRequest(byte[] packet, Peer connection) { throw Outside(); }
        private bool EnvironmentRequestAnswersWithoutWork(int id, byte kind) { throw Outside(); }
        private byte ReplyEnvironmentTerminalState(int id, uint transaction, PeerHandle source) { throw Outside(); }
        private static bool IsEnvironmentDirection(byte direction) { return direction < 4; }
        private byte ApplyTruthChestRequest(int id) { throw Outside(); }
        private byte ApplyNpcBlocknerRequest(byte[] packet, int slot) { throw Outside(); }
        private byte ApplyFireplaceRequest(byte[] packet, int slot, bool wait) { throw Outside(); }
        private byte ApplyKickableRequest(byte[] packet, int slot) { throw Outside(); }
        private byte ApplyTorchRequest(TorchEvent value) { throw Outside(); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent value) { throw Outside(); }
        private byte ApplyEnvironmentRequest(byte[] packet, int slot, uint transaction, PeerHandle source) { throw Outside(); }
        private const byte EnvironmentLedgerRetryable = 5;
        private void SettleChestKey(uint txn, byte status) { }
        private bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        private bool HasChestKeyEscrow(uint txn) { return false; }
        private void CancelUnsentChestKeys(float now) { }
        private void DiscardHostBlankQueue(Peer connection) { }
        private void HandleNpcBlocknerState(byte[] packet) { throw Outside(); }
        private void HandleSellPitState(byte[] packet) { throw Outside(); }
        private void HandleCursePotState(byte[] packet) { throw Outside(); }
        private void HandleDemonFaceWaterState(DemonFaceWaterEvent value) { throw Outside(); }
        private void HandleCrestDoorState(byte[] packet) { throw Outside(); }
        private void HandleKickableState(byte[] packet) { throw Outside(); }
        private void HandleFireplaceState(byte[] packet) { throw Outside(); }
        private void HandlePressureDoorState(byte[] packet) { throw Outside(); }
        private void HandleTorchState(TorchEvent value) { throw Outside(); }
        private bool EnvironmentReplayAllowed() { return true; }
        private bool TryReplayChestCarrySource(int id, Vector2 position) { throw Outside(); }
        private bool ReadFoldingTableSource(EnvironmentState state, int wire) { throw Outside(); }
        private bool TrySpawnFoldingTable(object spawn) { throw Outside(); }
        private bool TryReplayChestOpen(int id, Vector2 position) { throw Outside(); }
        private bool TryReplayMajorHitPoints(int id, Vector2 position, float health) { throw Outside(); }
        private void TryReplayDragunBridge(EnvironmentState state) { throw Outside(); }
        private void DeferEnvironmentReplay(int id, byte[] packet) { throw Outside(); }
        private void ClearPendingEnvironmentReplay(int id) { pendingEnvironmentReplays.Remove(id); }
        private bool TryReplayEnvironmentState(byte[] packet)
        { if (packet[25] != EnvironmentMinor || packet[24] != EnvironmentBroken) throw Outside(); replayedEnvironment++; return true; }
        private void LogBoth(string message) { }
        private static Exception Outside() { return new NotSupportedException("Unrelated Environment branch entered"); }
        private void EnvironmentLogThrottled(string key, string message) { }
        private void ProfileRetry() { }
        private double ProfileSeconds(long ticks) { return 0; }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float received, string name) { }
        private void SendWorldPacket(byte[] packet, PeerHandle destination)
        { sent.Add(new Delivery { packet = (byte[])packet.Clone(), destination = destination.Slot }); }
        public static int FixtureApplyingHitSlot()
        {
            if (Instance == null) return -1;
            FieldInfo field = AccessTools.Field(Instance.GetType(), "applyingEffectAttributionSlot");
            int attribution = field == null ? -1 : Convert.ToInt32(field.GetValue(Instance));
            return attribution >= 0 ? attribution : Instance.applyingHitSlot;
        }
        private sealed class FixtureAssertion : Exception { public FixtureAssertion(string message) : base(message) { } }
        private static int cases, failures, errors;
        private static readonly MethodInfo NativeAwake = AccessTools.Method(typeof(BigShotgunController), "Awake");
        private static readonly MethodInfo NativeLate = AccessTools.Method(typeof(BigShotgunController), "LateUpdate");
        private static readonly MethodInfo NativeSuck = AccessTools.Method(typeof(BigShotgunController), "HandleEnemySuck");
        private static readonly MethodInfo NativeCopy = AccessTools.Method(typeof(BigShotgunController), "CreateEmptySprite");
        private sealed class NativeWorld
        {
            public GameManager manager;
            public RoomHandler room;
            public PlayerController player;
            public Gun gun;
            public BigShotgunController controller;
            public AIActor target;
        }
        private static void Require(bool condition, string message) { if (!condition) throw new FixtureAssertion(message); }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < .0001f; }
        private static void Case(string name, Action body)
        {
            cases++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (FixtureAssertion error) { failures++; Console.WriteLine("FAIL " + name + " | " + error.Message); }
            catch (Exception error) { errors++; Console.WriteLine("ERROR " + name + " | " + error); }
            finally { FixtureScheduler.Clear(); UnityEngine.Object.FlushDestroy(); Instance = null; }
        }
        private static NativeWorld SetupNative()
        {
            FixtureScheduler.Clear(); GameObject.all.Clear(); Time.unscaledTime = 0; Time.deltaTime = .125f; Instance = null;
            SpawnManager.Instance = new SpawnManager();
            NativeWorld world = new NativeWorld(); world.room = new RoomHandler();
            world.player = new GameObject("player").AddComponent<PlayerController>(); world.player.CurrentRoom = world.room;
            world.manager = new GameManager { PrimaryPlayer = world.player, Dungeon = new GameObject("dungeon").AddComponent<Dungeon>() };
            GameManager.Instance = world.manager;
            world.gun = new GameObject("original gun").AddComponent<Gun>(); world.gun.CurrentOwner = world.player;
            world.gun.m_localAttachPoint = new GameObject("primary hand").transform; world.gun.m_localAttachPoint.position = new Vector3(10, 0, 0);
            world.player.CurrentGun = world.gun;
            world.controller = world.gun.gameObject.AddComponent<BigShotgunController>(); world.controller.TargetEnemies = new[] { "matching" };
            NativeAwake.Invoke(world.controller, null);
            world.target = Actor("matching", world.room, new Vector3(3, 4, 0));
            world.room.activeEnemies.Add(world.target);
            return world;
        }
        private static AIActor Actor(string guid, RoomHandler room, Vector3 position)
        {
            AIActor actor = new GameObject("enemy").AddComponent<AIActor>(); actor.EnemyGuid = guid; actor.ParentRoom = room;
            actor.transform.position = position; actor.gameObject.layer = 17;
            actor.healthHaver = actor.gameObject.AddComponent<HealthHaver>();
            actor.behaviorSpeculator = actor.gameObject.AddComponent<BehaviorSpeculator>();
            actor.sprite = actor.gameObject.AddComponent<tk2dSprite>(); actor.sprite.SetSprite(new tk2dSpriteCollectionData(), 42);
            actor.optionalPalette = new Texture2D(); return actor;
        }
        private static void Late(NativeWorld world) { NativeLate.Invoke(world.controller, null); }
        private static Transform CopyRoot() { return GameObject.all.Single(root => root && root.name == "image parent").transform; }
        private static void CompleteNative() { for (int frame = 0; frame < 4; frame++) FixtureScheduler.Step(.125f); }
        private static void NativeCases()
        {
            Case("native-late-query-filter-start-erase", delegate {
                NativeWorld world = SetupNative(); AIActor other = Actor("other", world.room, new Vector3(1, 1, 0)); world.room.activeEnemies.Add(other);
                Late(world);
                Require(FixtureScheduler.Count == 1 && CopyRoot() && world.target.healthHaver.calls == 1
                    && world.target.healthHaver.lastSource == "Erasure" && world.target.healthHaver.SuppressDeathSounds
                    && world.target.StealthDeath && world.target.behaviorSpeculator.interrupts == 1 && other.healthHaver.calls == 0,
                    "actual LateUpdate/ProcessEnemy chain changed");
                Require(world.gun.ammo == 10, "ammo granted before coroutine finished");
                UnityEngine.Object.FlushDestroy(); Require(!world.target, "native erase boundary did not retire actor");
                CompleteNative(); Require(world.gun.ammo == 11 && FixtureScheduler.Count == 0, "native completion did not add one ammo");
            });
            Case("native-half-second-yield-boundary", delegate {
                NativeWorld world = SetupNative(); Late(world); Transform copy = CopyRoot();
                Require(Near(copy.position.x, 3.671875f) && Near(copy.localScale.x, .94375f), "first native interpolation step changed");
                for (int frame = 0; frame < 3; frame++) FixtureScheduler.Step(.125f);
                Require(copy && world.gun.ammo == 10 && FixtureScheduler.Count == 1 && Near(copy.position.x, 10)
                    && Near(copy.localScale.x, .1f), "completion happened before final native yield resumed");
                FixtureScheduler.Step(.125f);
                Require(!copy && world.gun.ammo == 11 && FixtureScheduler.Count == 0 && Near(Time.unscaledTime, .5f),
                    "native half-second completion or destruction changed");
            });
            Case("native-copy-sprite-palette-hierarchy", delegate {
                NativeWorld world = SetupNative(); Transform copy = (Transform)NativeCopy.Invoke(world.controller, new object[] { world.target });
                tk2dBaseSprite sprite = copy.GetComponentInChildren<tk2dBaseSprite>();
                Require(copy.gameObject.name == "image parent" && copy.parent == null && sprite.gameObject.name == "suck image"
                    && sprite.transform.parent == copy && sprite.gameObject.layer == 17 && sprite.Collection == world.target.sprite.Collection
                    && sprite.spriteId == 42 && Near(sprite.transform.position.x, 3) && Near(copy.position.x, 3.25f)
                    && sprite.renderer.material.textures["_PaletteTex"] == world.target.optionalPalette,
                    "real CreateEmptySprite did not preserve sprite resource palette or wrapper offset");
            });
            Case("native-switch-gun-keeps-original", delegate {
                NativeWorld world = SetupNative(); Late(world);
                Gun replacement = new GameObject("replacement").AddComponent<Gun>(); replacement.CurrentOwner = world.player;
                world.player.CurrentGun = replacement; world.gun.IsReloading = false; world.gun.gameObject.SetActive(false);
                world.gun.m_localAttachPoint.position = new Vector3(20, 0, 0);
                FixtureScheduler.Step(.125f); Require(Near(CopyRoot().position.x, 7.4375f), "suck stopped tracking original gun hand");
                for (int frame = 0; frame < 3; frame++) FixtureScheduler.Step(.125f);
                Require(world.gun.ammo == 11 && replacement.ammo == 10, "ammo moved to current gun or disabled original lost coroutine");
            });
            Case("native-destroy-gun-no-ammo-copy-finishes", delegate {
                NativeWorld world = SetupNative(); Late(world); Transform copy = CopyRoot(); Vector3 before = copy.position;
                UnityEngine.Object.Destroy(world.gun.gameObject); UnityEngine.Object.FlushDestroy();
                FixtureScheduler.Step(.125f); Require(copy && Near(copy.position.x, before.x) && world.gun.ammo == 10, "destroyed gun moved copy or gained ammo");
                for (int frame = 0; frame < 3; frame++) FixtureScheduler.Step(.125f);
                Require(!copy && FixtureScheduler.Count == 0 && world.gun.ammo == 10, "Dungeon coroutine did not finish after gun destruction");
            });
            Case("native-retired-target-not-reread", delegate {
                NativeWorld world = SetupNative(); Late(world); Transform copy = CopyRoot();
                UnityEngine.Object.FlushDestroy(); world.room.activeEnemies.Clear();
                Require(!world.target && copy, "retirement boundary not reached");
                CompleteNative(); Require(world.gun.ammo == 11 && !copy, "native iterator reread retired target after copy creation");
            });
            Case("native-copy-destroyed-still-awards-original", delegate {
                NativeWorld world = SetupNative(); Late(world); UnityEngine.Object.Destroy(CopyRoot().gameObject); UnityEngine.Object.FlushDestroy();
                CompleteNative(); Require(world.gun.ammo == 11, "copy loss changed native ammo rule");
            });
            Case("native-reload-owner-room-gates", delegate {
                foreach (int gate in new[] { 0, 1, 2 })
                {
                    NativeWorld world = SetupNative();
                    if (gate == 0) world.gun.IsReloading = false;
                    if (gate == 1) world.gun.CurrentOwner = world.target;
                    if (gate == 2) world.player.CurrentRoom = null;
                    Late(world); Require(FixtureScheduler.Count == 0 && world.target.healthHaver.calls == 0, "native entry gate changed");
                }
            });
            Case("native-strict-radius-and-negative", delegate {
                NativeWorld world = SetupNative(); world.target.transform.position = new Vector3(8, 0, 0); Late(world);
                Require(FixtureScheduler.Count == 0, "native radius boundary included");
                world.controller.SuckRadius = -1; Late(world); Require(FixtureScheduler.Count == 1, "negative native radius lost unlimited behavior");
            });
            Case("native-gainammo-cap-and-disabled", delegate {
                foreach (int mode in new[] { 0, 1, 2 })
                {
                    NativeWorld world = SetupNative();
                    if (mode == 0) world.gun.ammo = world.gun.maxAmmo;
                    if (mode == 1) world.gun.CanGainAmmo = false;
                    if (mode == 2) world.gun.InfiniteAmmo = true;
                    int before = world.gun.ammo; Late(world); CompleteNative(); Require(world.gun.ammo == before, "actual Gun.GainAmmo boundary changed");
                }
            });
        }
        private sealed class NetworkWorld
        {
            public EtgMultiplayerPlugin plugin;
            public NativeWorld native;
            public void Use()
            {
                Instance = plugin; GameManager.Instance = native.manager;
                FixtureScheduler.Context = delegate { Instance = plugin; GameManager.Instance = native.manager; };
            }
            public void Late() { Use(); NativeLate.Invoke(native.controller, null); }
            public void Tick(float delta = .8f) { Use(); Time.unscaledTime += delta; FixtureEnvironmentTick(delta); }
            private void FixtureEnvironmentTick(float delta) { plugin.FixtureEnvironmentTick(delta); }
            public byte[] Request()
            {
                Require(plugin.sent.Any(item => item.packet[4] == MsgEnvironmentState), "client did not submit a real kind18 request");
                return plugin.sent.Last(item => item.packet[4] == MsgEnvironmentState).packet;
            }
            public void Receive(byte[] packet, int slot = 1)
            {
                Use();
                if (!FixtureCompletePacket(packet)) return;
                if (packet[4] == MsgEnvironmentAck) plugin.FixtureReceiveAck(packet);
                else if (plugin.IsClient) plugin.FixtureReceiveState(packet);
                else plugin.FixtureReceiveRequest(packet, plugin.peers[new PeerHandle { Slot = slot }]);
            }
            public byte[] Ack(int slot = 1)
            {
                Require(plugin.sent.Any(item => item.packet[4] == MsgEnvironmentAck && item.destination == slot), "host did not emit exact transaction ACK");
                return plugin.sent.Last(item => item.packet[4] == MsgEnvironmentAck && item.destination == slot).packet;
            }
        }
        private static NetworkWorld Network(bool client, int slot)
        {
            NativeWorld world = new NativeWorld { room = new RoomHandler() };
            world.player = new GameObject("player" + slot).AddComponent<PlayerController>(); world.player.CurrentRoom = world.room;
            world.manager = new GameManager { PrimaryPlayer = world.player, Dungeon = new GameObject("dungeon" + slot).AddComponent<Dungeon>() };
            world.gun = new GameObject("gun" + slot).AddComponent<Gun>(); world.gun.CurrentOwner = world.player;
            world.gun.m_localAttachPoint = new GameObject("hand" + slot).transform; world.gun.m_localAttachPoint.position = new Vector3(10, 0, 0);
            world.player.CurrentGun = world.gun;
            world.controller = world.gun.gameObject.AddComponent<BigShotgunController>(); world.controller.TargetEnemies = new[] { "matching" };
            NativeAwake.Invoke(world.controller, null); world.target = Actor("matching", world.room, new Vector3(3, 4, 0));
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = client, hosting = !client, mySlot = (byte)slot };
            plugin.enemyStates.Add(7, new EnemyState { actor = world.target, floor = 2 });
            if (client) world.target.gameObject.AddComponent<NetworkEnemyReplica>(); else world.room.activeEnemies.Add(world.target);
            world.manager.Dungeon.data.rooms[new IntVector2(3, 4)] = world.room;
            foreach (int remote in new[] { 1, 2 })
            {
                Peer peer = new Peer { assignedSlot = remote, handle = new PeerHandle { Slot = remote } }; plugin.peers.Add(peer.handle, peer);
            }
            return new NetworkWorld { native = world, plugin = plugin };
        }
        private static void NetworkSetup(out NetworkWorld client, out NetworkWorld host)
        {
            FixtureScheduler.Clear(); GameObject.all.Clear(); Time.unscaledTime = 0; Time.deltaTime = .125f;
            SpawnManager.Instance = new SpawnManager(); client = Network(true, 1); host = Network(false, 0);
            PickupObjectDatabase.template = host.native.gun; client.Use();
        }
        private static void ExactAck(byte[] ack, byte[] request, byte status)
        {
            Require(ack.Length == 40 && BitConverter.ToUInt32(ack, 0) == Magic && ack[4] == MsgEnvironmentAck
                && ack[6] == status && ack[7] == ProtocolRevision && BitConverter.ToUInt32(ack, 8) == BitConverter.ToUInt32(request, 12)
                && BitConverter.ToInt32(ack, 12) == BitConverter.ToInt32(request, 8), "ACK did not name exact request and result");
        }
        private static byte[] Submit(NetworkWorld client)
        {
            client.Late(); byte[] request = client.Request();
            Require(request.Length == 40 && request[4] == MsgEnvironmentState && request[5] == client.plugin.mySlot
                && request[25] == 18 && request[24] == EnvironmentTrapRequest && request[6] == 0 && request[7] == ProtocolRevision
                && BitConverter.ToInt32(request, 8) == 7 && BitConverter.ToUInt32(request, 12) == 1
                && Near(BitConverter.ToSingle(request, 16), 0) && Near(BitConverter.ToSingle(request, 20), 0)
                && BitConverter.ToInt32(request, 28) == 100 && BitConverter.ToInt32(request, 32) == 200
                && Near(BitConverter.ToSingle(request, 36), 8), "request lost origin room radius or entity identity");
            Require(client.native.target.healthHaver.calls == 0 && client.native.gun.ammo == 10 && FixtureScheduler.Count == 0,
                "client executed native erase or suck before confirmed ACK");
            Require(!CopyRoot().gameObject.activeSelf, "pending native snapshot is not hidden");
            return request;
        }
        private static void Accept(NetworkWorld client, NetworkWorld host, byte[] request)
        {
            AIActor target = host.plugin.enemyStates[BitConverter.ToInt32(request, 8)].actor;
            int callsBefore = target.healthHaver.calls;
            host.Receive(request); Require(host.plugin.pendingHostEnvironmentCount == 1 && target.healthHaver.calls == callsBefore,
                "host did not defer real kind18 request");
            host.Tick(); ExactAck(host.Ack(), request, EnvironmentAckApplied); client.Receive(host.Ack());
        }
        private static void BusinessCases()
        {
            Case("product-installer-real-targets", delegate {
                MethodInfo install = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallBigShotgunHooks");
                Require(install != null, "BigShotgun installer absent");
                foreach (MethodInfo method in new[] { NativeLate, AccessTools.Method(typeof(BigShotgunController), "ProcessEnemy"), NativeCopy })
                    Require(Harmony.GetPatchInfo(method).Owners.Contains("etgm.fixture.bigshotgun.1144"), "real native method was not patched");
                Require(PatchProcessor.GetCurrentInstructions(NativeLate).Count(instruction => instruction.Calls(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BigShotgunEnemyAction"))) == 1,
                    "LateUpdate range call was not replaced once");
            });
            Case("request-host-drain-ack-native-completion", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); Transform snapshot = CopyRoot();
                Material material = snapshot.GetComponentInChildren<tk2dSprite>().renderer.material;
                Accept(client, host, request);
                Require(host.native.target.healthHaver.calls == 1 && snapshot.gameObject.activeSelf && FixtureScheduler.Count == 1
                    && client.plugin.pendingEnvironmentRequests.Count == 0 && client.native.gun.ammo == 10, "ACK did not resume original native iterator");
                CompleteNative(); Require(!snapshot && !material && client.native.gun.ammo == 11 && host.native.gun.ammo == 10,
                    "confirmed client suck completion changed or retained its owned material");
            });
            Case("retired-target-snapshot-survives-ack", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); Transform snapshot = CopyRoot();
                tk2dBaseSprite image = snapshot.GetComponentInChildren<tk2dBaseSprite>(); Texture palette = image.renderer.material.textures["_PaletteTex"];
                UnityEngine.Object.Destroy(client.native.target.gameObject); UnityEngine.Object.FlushDestroy(); client.plugin.enemyStates.Remove(7);
                Require(!client.native.target && snapshot && !snapshot.gameObject.activeSelf, "retired target setup failed");
                Accept(client, host, request); CompleteNative();
                Require(client.native.gun.ammo == 11 && !snapshot && image.spriteId == 42 && image.renderer.material.textures["_PaletteTex"] == palette,
                    "confirmed snapshot reread retired actor or changed saved sprite");
            });
            Case("duplicate-request-before-after-drain-and-ack", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                host.Receive(request); host.Receive(request); ExactAck(host.Ack(), request, EnvironmentAckBusy); client.Receive(host.Ack());
                Require(FixtureScheduler.Count == 0 && client.plugin.pendingEnvironmentRequests.Count == 1 && host.plugin.pendingHostEnvironmentCount == 1,
                    "queued duplicate was acknowledged as successful work");
                host.Tick(); byte[] ack = host.Ack(); ExactAck(ack, request, EnvironmentAckApplied); client.Receive(ack); client.Receive(ack);
                host.Receive(request); ExactAck(host.Ack(), request, EnvironmentAckApplied); client.Receive(host.Ack());
                CompleteNative(); Require(host.native.target.healthHaver.calls == 1 && client.native.gun.ammo == 11, "duplicate repeated erase coroutine or ammo");
            });
            Case("two-clients-same-enemy-same-transaction", delegate {
                NetworkWorld first, host; NetworkSetup(out first, out host); NetworkWorld second = Network(true, 2);
                first.Late(); byte[] firstRequest = first.Request(); second.Late(); byte[] secondRequest = second.Request();
                Require(BitConverter.ToUInt32(firstRequest, 12) == BitConverter.ToUInt32(secondRequest, 12), "fixture did not exercise independent equal transaction numbers");
                host.Receive(firstRequest, 1); host.Receive(secondRequest, 2); host.Tick();
                ExactAck(host.Ack(1), firstRequest, EnvironmentAckApplied); ExactAck(host.Ack(2), secondRequest, EnvironmentAckUnknown);
                first.Receive(host.Ack(1)); second.Receive(host.Ack(2)); UnityEngine.Object.FlushDestroy(); CompleteNative();
                Require(host.native.target.healthHaver.calls == 1 && first.native.gun.ammo == 11 && second.native.gun.ammo == 10,
                    "two participants consumed one target twice");
            });
            Case("repeated-lateupdate-one-pending", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                client.Late(); client.Late(); Require(client.plugin.sent.Count == 1 && GameObject.all.Count(root => root && root.name == "image parent") == 1,
                    "repeated LateUpdate duplicated pending snapshot");
                Accept(client, host, request); CompleteNative(); client.Late(); Require(client.plugin.sent.Count == 1, "confirmed target requested again");
            });
            Case("switch-gun-before-ack-keeps-original", delegate { SwitchOrDestroy(false, false); });
            Case("switch-gun-during-native-keeps-original", delegate { SwitchOrDestroy(false, true); });
            Case("destroy-gun-before-ack-cleans-copy", delegate { SwitchOrDestroy(true, false); });
            Case("destroy-gun-during-native-no-ammo", delegate { SwitchOrDestroy(true, true); });
            Case("failed-ack-statuses-no-ammo", delegate {
                foreach (byte status in new byte[] { 0, 2, 3 })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); Transform copy = CopyRoot();
                    Material material = copy.GetComponentInChildren<tk2dSprite>().renderer.material;
                    host.plugin.SendEnvironmentAck(new PeerHandle { Slot = 1 }, status, 1, 7, 0); client.Receive(host.Ack());
                    UnityEngine.Object.FlushDestroy(); Require(!copy && !material && FixtureScheduler.Count == 0 && client.native.gun.ammo == 10
                        && client.plugin.pendingEnvironmentRequests.Count == 0, "failure ACK retained snapshot or awarded ammo");
                }
            });
            Case("busy-retry-same-transaction-success", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                host.plugin.pendingHostEnvironmentCount = PendingHostRequestCapacity; host.Receive(request); ExactAck(host.Ack(), request, EnvironmentAckBusy);
                client.Receive(host.Ack()); Require(client.plugin.pendingEnvironmentRequests.Count == 1 && !CopyRoot().gameObject.activeSelf,
                    "Busy consumed pending snapshot");
                host.plugin.pendingHostEnvironmentCount = 0; client.Tick(); byte[] retry = client.Request();
                Require(BitConverter.ToUInt32(retry, 12) == 1 && client.plugin.environmentRequestRetries == 1, "retry did not use original transaction");
                Accept(client, host, retry); CompleteNative(); Require(client.native.gun.ammo == 11, "retry completion lost ammo");
            });
            Case("retry-timeout-cleans-copy-no-late-ack-award", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); Transform copy = CopyRoot();
                Material material = copy.GetComponentInChildren<tk2dSprite>().renderer.material;
                client.Tick(4.99f); Require(copy && client.plugin.pendingEnvironmentRequests.Count == 1, "request expired before five seconds");
                client.Tick(.8f); UnityEngine.Object.FlushDestroy();
                Require(!copy && !material && client.plugin.pendingEnvironmentRequests.Count == 0
                    && client.plugin.environmentRequestExpired == 1 && client.native.gun.ammo == 10,
                    "actual retry timeout did not retire snapshot");
                host.plugin.SendEnvironmentAck(new PeerHandle { Slot = 1 }, EnvironmentAckApplied, 1, 7, 0); client.Receive(host.Ack());
                Require(FixtureScheduler.Count == 0 && client.native.gun.ammo == 10, "late success ACK revived expired request");
            });
            Case("exact-transaction-ack-and-wire-gate", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                host.plugin.SendEnvironmentAck(new PeerHandle { Slot = 1 }, EnvironmentAckApplied, 2, 7, 0); client.Receive(host.Ack());
                byte[] invalid = (byte[])host.Ack().Clone(); invalid[0] ^= 1; client.Receive(invalid);
                Require(client.plugin.pendingEnvironmentRequests.Count == 1 && FixtureScheduler.Count == 0, "unrelated or malformed ACK consumed pending");
                Accept(client, host, request); CompleteNative(); Require(client.native.gun.ammo == 11, "exact ACK did not complete");
            });
            Case("client-paced-send-retains-snapshot", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); client.plugin.environmentSendTokens = 0;
                client.Late(); Require(GameObject.all.Any(root => root && root.name == "image parent" && !root.activeSelf), "paced request did not capture native snapshot");
                Require(client.plugin.pendingEnvironmentSends.Count == 1 && client.plugin.pendingEnvironmentRequests.Count == 0, "paced send registered before actual dispatch");
                client.plugin.ClearPendingEnvironmentRequestsForObject(7, EnvironmentTrapRequest);
                Require(client.plugin.pendingEnvironmentSends.Count == 1, "environment object clear removed queued enemy request");
                client.Tick(); client.Tick(); byte[] request = client.Request(); Accept(client, host, request); CompleteNative();
                Require(client.native.gun.ammo == 11, "paced dispatch lost business completion");
            });
            Case("environment-object-clear-preserves-enemy-request", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); Submit(client);
                byte[] state = client.plugin.BuildEnvironmentRequestPacket(7, EnvironmentMinor, 0, Vector2.zero, 1);
                state[24] = EnvironmentBroken; client.Receive(state); client.Receive(state);
                Require(client.plugin.pendingEnvironmentRequests.Count == 1 && !CopyRoot().gameObject.activeSelf
                    && client.plugin.environmentStates[7].destroyed && client.plugin.replayedEnvironment == 1,
                    "same integer environment id canceled enemy request or replayed twice");
            });
            Case("session-clear-pending-and-paced", delegate {
                foreach (bool paced in new[] { false, true })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host);
                    if (paced) client.plugin.environmentSendTokens = 0;
                    client.Late(); Require(GameObject.all.Any(root => root && root.name == "image parent"), "client did not capture pending snapshot");
                    Transform copy = CopyRoot(); Material material = copy.GetComponentInChildren<tk2dSprite>().renderer.material;
                    client.plugin.FixtureClearEnvironment(); UnityEngine.Object.FlushDestroy();
                    Require(!copy && !material && client.plugin.pendingEnvironmentRequests.Count == 0 && client.plugin.pendingEnvironmentSends.Count == 0,
                        "actual environment clear did not release pending snapshot and transaction");
                    host.plugin.SendEnvironmentAck(new PeerHandle { Slot = 1 }, EnvironmentAckApplied, 1, 7, 0); client.Receive(host.Ack());
                    Require(FixtureScheduler.Count == 0 && client.native.gun.ammo == 10, "cleared request accepted late success");
                }
            });
            Case("host-epoch-floor-generation-recheck", delegate {
                foreach (int change in new[] { 0, 1, 2 })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); host.Receive(request);
                    if (change == 0) host.plugin.sessionEpoch++;
                    if (change == 1) host.plugin.hostFloorCounter++;
                    if (change == 2) host.plugin.peers[new PeerHandle { Slot = 1 }].connectionGeneration++;
                    host.Tick(); ExactAck(host.Ack(), request, EnvironmentAckUnknown); client.Receive(host.Ack()); UnityEngine.Object.FlushDestroy();
                    Require(host.native.target.healthHaver.calls == 0 && client.native.gun.ammo == 10 && FixtureScheduler.Count == 0,
                        "stale queued request ran native business");
                }
            });
            Case("host-disconnect-discards-queue-ledger", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); host.Receive(request);
                Peer peer = host.plugin.peers[new PeerHandle { Slot = 1 }]; host.plugin.FixtureDiscardConnection(peer); host.Tick();
                Require(host.plugin.pendingHostEnvironmentCount == 0 && peer.environmentLedger.Count == 0 && peer.environmentInFlight == 0
                    && host.native.target.healthHaver.calls == 0, "connection cleanup retained admitted work");
            });
            Case("host-current-target-room-radius-floor-list", delegate {
                foreach (int change in new[] { 0, 1, 2, 3, 4 })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                    if (change == 0) host.native.target.EnemyGuid = "other";
                    if (change == 1) host.native.target.ParentRoom = new RoomHandler { area = new RoomArea { basePosition = new IntVector2(9, 9) } };
                    if (change == 2) host.native.target.transform.position = new Vector3(8, 0, 0);
                    if (change == 3) host.plugin.enemyStates[7].floor = 9;
                    if (change == 4) host.plugin.enemyStates.Remove(7);
                    host.Receive(request); host.Tick(); ExactAck(host.Ack(), request, EnvironmentAckUnknown); client.Receive(host.Ack()); UnityEngine.Object.FlushDestroy();
                    Require(host.native.target.healthHaver.calls == 0 && client.native.gun.ammo == 10 && FixtureScheduler.Count == 0, "host ignored current target eligibility");
                }
            });
            Case("host-local-versus-client-same-enemy", delegate {
                foreach (bool clientWins in new[] { false, true })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                    if (clientWins) { host.Receive(request); host.Tick(); }
                    host.Late(); host.Late();
                    Require(host.native.target && host.native.controller, "Destroy must remain delayed through same-frame competition");
                    if (!clientWins) { host.Receive(request); host.Tick(); }
                    ExactAck(host.Ack(), request, clientWins ? EnvironmentAckApplied : EnvironmentAckUnknown); client.Receive(host.Ack());
                    Require(host.native.target.healthHaver.calls == 1 && FixtureScheduler.Count == 1, "same-frame competition started a second erase or coroutine");
                    CompleteNative(); Require(host.native.gun.ammo == (clientWins ? 10 : 11) && client.native.gun.ammo == (clientWins ? 11 : 10),
                        "host-local/client winner duplicated ammo award");
                }
            });
            Case("client-room-floor-marker-negative-radius", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host);
                client.plugin.enemyStates[7].floor = 9; client.Late(); Require(client.plugin.sent.Count == 0, "wrong-floor replica selected");
                client.plugin.enemyStates[7].floor = 2; client.native.manager.Dungeon.data.rooms[new IntVector2(3, 4)] = new RoomHandler();
                client.Late(); Require(client.plugin.sent.Count == 0, "wrong-room replica selected");
                client.native.manager.Dungeon.data.rooms[new IntVector2(3, 4)] = client.native.room;
                client.native.target.GetComponent<NetworkEnemyReplica>().destroyed = true; client.Late(); Require(client.plugin.sent.Count == 0, "non-replica selected");
                GameObject parent = new GameObject(); parent.AddComponent<NetworkEnemyReplica>(); client.native.target.transform.parent = parent.transform;
                client.native.target.transform.position = new Vector3(40, 40, 0); client.native.manager.Dungeon.data.rooms[new IntVector2(40, 40)] = client.native.room;
                client.native.controller.SuckRadius = -1; client.Late(); byte[] request = client.Request();
                host.native.target.transform.position = new Vector3(40, 40, 0); Accept(client, host, request); CompleteNative();
                Require(client.native.gun.ammo == 11, "negative radius or ancestor marker lost native semantics");
            });
            Case("readiness-and-transport-block-pending", delegate {
                foreach (int gate in new[] { 0, 1, 2, 3 })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host);
                    if (gate == 0) client.plugin.vitalsReady = false;
                    if (gate == 1) client.plugin.TransportReady = false;
                    if (gate == 2) client.plugin.HasManualPeer = false;
                    if (gate == 3) for (int index = 0; index < PendingEnvironmentSendsCapacity; index++) client.plugin.pendingEnvironmentSends.Add(new byte[40]);
                    client.Late(); Require(client.plugin.sent.Count == 0 && !GameObject.all.Any(root => root && root.name == "image parent")
                        && client.native.target.healthHaver.calls == 0, "unready request allocated copy or erased locally");
                }
            });
            Case("wire-request-validation-and-slot", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client);
                foreach (int offset in new[] { 0, 4, 6, 7, 24, 26, 27 })
                {
                    byte[] invalid = (byte[])request.Clone(); invalid[offset] ^= 1;
                    Require(!FixtureCompletePacket(invalid), "actual request shape gate accepted malformed field");
                }
                byte[] mismatch = (byte[])request.Clone(); mismatch[5] = 2; host.Receive(mismatch, 1);
                Require(host.plugin.pendingHostEnvironmentCount == 0, "host accepted mismatched sender slot");
                byte[] unknownKind = (byte[])request.Clone(); unknownKind[25] = 255; host.Receive(unknownKind);
                Require(host.plugin.pendingHostEnvironmentCount == 0, "host admitted unknown Environment kind");
                foreach (float invalidRadius in new[] { float.NaN, float.PositiveInfinity })
                {
                    byte[] invalid = (byte[])request.Clone(); BitConverter.GetBytes(invalidRadius).CopyTo(invalid, 36);
                    Require(!FixtureCompletePacket(invalid), "wire accepted nonfinite radius");
                }
            });
            Case("offline-foreign-session-fallback-controls", delegate {
                foreach (int mode in new[] { 0, 1, 2 })
                {
                    NativeWorld world = SetupNative();
                    if (mode != 0)
                    {
                        EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin { IsClient = true, sessionStarted = mode != 2 };
                        Instance = plugin;
                        if (mode == 1)
                        {
                            PlayerController foreign = new GameObject().AddComponent<PlayerController>(); foreign.CurrentRoom = world.room;
                            world.gun.CurrentOwner = foreign;
                        }
                    }
                    Late(world); CompleteNative();
                    Require(world.target.healthHaver.calls == 1 && world.gun.ammo == 11, "offline foreign-owner or session fallback changed");
                }
            });
            Case("host-direct-kind18-route-and-zero-entity", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host);
                EnemyState enemy = host.plugin.enemyStates[7]; host.plugin.enemyStates.Remove(7); host.plugin.enemyStates.Add(0, enemy);
                byte[] request = client.plugin.BuildEnvironmentRequestPacket(0, 18, 0, Vector2.zero, 1);
                request[24] = EnvironmentTrapRequest;
                BitConverter.GetBytes(100).CopyTo(request, 28); BitConverter.GetBytes(200).CopyTo(request, 32); BitConverter.GetBytes(8f).CopyTo(request, 36);
                host.Receive(request);
                Require(host.plugin.pendingHostEnvironmentCount == 1, "host actual handler did not admit kind18 entity zero");
                host.Tick(); ExactAck(host.Ack(), request, EnvironmentAckApplied);
                Require(host.native.target.healthHaver.calls == 1, "kind18 real drain did not erase target");
            });
            Case("two-snapshots-scoped-iterator-isolation", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host);
                AIActor second = Actor("matching", client.native.room, new Vector3(2, 3, 0)); second.gameObject.AddComponent<NetworkEnemyReplica>(); second.sprite.spriteId = 99;
                client.plugin.enemyStates.Add(8, new EnemyState { actor = second, floor = 2 });
                client.native.manager.Dungeon.data.rooms[new IntVector2(2, 3)] = client.native.room;
                AIActor hostSecond = Actor("matching", host.native.room, new Vector3(2, 3, 0)); host.plugin.enemyStates.Add(8, new EnemyState { actor = hostSecond, floor = 2 });
                client.Late(); Require(client.plugin.sent.Count == 2, "client did not capture two distinct snapshot requests");
                Transform[] copies = GameObject.all.Where(root => root && root.name == "image parent").Select(root => root.transform).ToArray();
                foreach (Delivery delivery in client.plugin.sent.ToArray()) host.Receive(delivery.packet);
                host.Tick();
                foreach (Delivery delivery in host.plugin.sent.ToArray().Reverse()) client.Receive(delivery.packet);
                Require(FixtureScheduler.Count == 2 && copies.All(copy => copy.gameObject.activeSelf)
                    && copies.Select(copy => copy.GetComponentInChildren<tk2dBaseSprite>().spriteId).OrderBy(id => id).SequenceEqual(new[] { 42, 99 }),
                    "scoped native iterators crossed snapshot identities");
                CompleteNative(); Require(client.native.gun.ammo == 12 && copies.All(copy => !copy), "parallel native copies leaked or duplicated ammo");
            });
            Case("same-reload-new-target-still-submits", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); Accept(client, host, request); CompleteNative();
                Require(client.native.gun.IsReloading, "fixture ended reload before new target arrived");
                AIActor lateTarget = Actor("matching", client.native.room, new Vector3(2, 3, 0)); lateTarget.gameObject.AddComponent<NetworkEnemyReplica>();
                client.plugin.enemyStates.Add(8, new EnemyState { actor = lateTarget, floor = 2 }); client.native.manager.Dungeon.data.rooms[new IntVector2(2, 3)] = client.native.room;
                AIActor authority = Actor("matching", host.native.room, new Vector3(2, 3, 0)); host.plugin.enemyStates.Add(8, new EnemyState { actor = authority, floor = 2 });
                client.Late(); byte[] next = client.Request();
                Require(client.plugin.sent.Count == 2 && BitConverter.ToInt32(next, 8) == 8 && BitConverter.ToUInt32(next, 12) == 2,
                    "same reload suppressed newly arriving enemy");
                Accept(client, host, next); CompleteNative(); Require(client.native.gun.ammo == 12 && authority.healthHaver.calls == 1, "new target did not complete separately");
            });
            Case("erase-attribution-slot-and-finally-restore", delegate {
                foreach (bool fail in new[] { false, true })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host); client.plugin.mySlot = 2;
                    byte[] request = Submit(client); host.plugin.applyingHitSlot = 3; host.native.target.healthHaver.throwOnDamage = fail;
                    host.Receive(request, 2); bool fault = false;
                    try { host.Tick(); }
                    catch (FixtureNativeDamageFault) { fault = true; }
                    Require(fault == fail && host.native.target.healthHaver.calls == 1
                        && host.native.target.healthHaver.observedApplyingHitSlot == 2 && host.plugin.applyingHitSlot == 3,
                        "actual erase did not observe requesting slot or restore previous slot in finally");
                    if (fail)
                    {
                        Require(!host.plugin.sent.Any(item => item.packet[4] == MsgEnvironmentAck) && FixtureScheduler.Count == 0,
                            "throwing native sink fabricated a successful ACK");
                    }
                    else { ExactAck(host.Ack(2), request, EnvironmentAckApplied); client.Receive(host.Ack(2)); CompleteNative(); }
                }
            });
            Case("real-combat-physical-slot-attribution", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); client.plugin.mySlot = 2;
                byte[] request = Submit(client); host.native.target.healthHaver.reportFixtureDamage = true;
                host.plugin.environmentActorSlot = 1; host.plugin.environmentActorExpiresAt = Time.unscaledTime + 4;
                host.Receive(request, 2); host.Tick();
                Require(host.plugin.hostAttributionSlot == 2 && host.plugin.hostAttributionTotal == 5
                    && host.plugin.GetRunStats(2).damageDealt == 5 && host.plugin.GetRunStats(1).damageDealt == 0
                    && host.plugin.applyingHitSlot == -1,
                    "real Combat prefix/postfix did not prefer explicit erase slot over environment window");
                ExactAck(host.Ack(2), request, EnvironmentAckApplied); client.Receive(host.Ack(2)); CompleteNative();
            });
            Case("host-native-erase-attribution-zero", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host);
                host.native.target.healthHaver.reportFixtureDamage = true; host.Late();
                Require(host.native.target.healthHaver.observedApplyingHitSlot == 0 && host.plugin.applyingHitSlot == -1
                    && host.plugin.hostAttributionSlot == 0 && host.plugin.GetRunStats(0).damageDealt == 5,
                    "host session primary native erase was not attributed to slot zero or restored");
                CompleteNative(); Require(host.native.gun.ammo == 11, "host native completion regressed");
            });
            Case("nested-host-hit-outranks-erase-attribution", delegate {
                NetworkWorld client, host; NetworkSetup(out client, out host); client.plugin.mySlot = 2;
                byte[] request = Submit(client); host.native.target.healthHaver.reportFixtureDamage = true;
                host.plugin.applyingHitSlot = 3; host.Receive(request, 2); host.Tick();
                Require(host.plugin.hostAttributionSlot == 3 && host.plugin.GetRunStats(3).damageDealt == 5
                    && host.plugin.GetRunStats(2).damageDealt == 0 && host.plugin.applyingHitSlot == 3,
                    "nested applied hit was overwritten by the outer erase attribution");
                ExactAck(host.Ack(2), request, EnvironmentAckApplied); client.Receive(host.Ack(2)); CompleteNative();
            });
            Case("offline-native-erase-keeps-erasure-source", delegate {
                NativeWorld world = SetupNative(); Late(world);
                Require(world.target.healthHaver.lastSource == "Erasure" && world.target.healthHaver.observedApplyingHitSlot == -1,
                    "offline native erase changed source or invented multiplayer attribution");
                CompleteNative(); Require(world.gun.ammo == 11, "offline native completion regressed");
            });
            Case("settlement-gate-keeps-attribution-without-lifting-suppression", delegate {
                foreach (bool settlement in new[] { false, true })
                {
                    NetworkWorld client, host; NetworkSetup(out client, out host); client.plugin.mySlot = 2;
                    byte[] request = Submit(client); host.native.target.healthHaver.reportFixtureDamage = true;
                    host.plugin.settlementPending = settlement; host.Receive(request, 2);
                    float before = host.native.target.healthHaver.currentHealth;
                    Require(host.native.target.healthHaver.observedApplyingHitSlot == -99 && before == 100f,
                        "fixture called a real sink before the case");
                    host.Tick();
                    ExactAck(host.Ack(2), request, EnvironmentAckApplied);
                    client.Receive(host.Ack(2)); CompleteNative();
                    Require(host.native.target.healthHaver.currentHealth == (settlement ? 100f : 95f),
                        settlement ? "settlement gate let native erasure damage through"
                            : "non-settlement erasure damage was suppressed");
                    if (settlement)
                        Require(host.plugin.GetRunStats(2).damageDealt == 0,
                            "suppressed settlement damage was still recorded");
                    else
                        Require(host.plugin.hostAttributionSlot == 2 && host.plugin.GetRunStats(2).damageDealt == 5,
                            "erasure attribution was not carried into the real postfix");
                    host.plugin.settlementPending = false;
                }
            });
        }
        private static void SwitchOrDestroy(bool destroy, bool afterAck)
        {
            NetworkWorld client, host; NetworkSetup(out client, out host); byte[] request = Submit(client); Transform copy = CopyRoot();
            if (afterAck) Accept(client, host, request);
            Gun original = client.native.gun; Gun replacement = new GameObject("new gun").AddComponent<Gun>(); client.native.player.CurrentGun = replacement;
            original.IsReloading = false; original.gameObject.SetActive(false);
            if (destroy)
            {
                UnityEngine.Object.Destroy(original.gameObject); UnityEngine.Object.FlushDestroy();
                Require(!original && !client.native.controller, "gun destruction did not make controller fake-null");
            }
            if (!afterAck) Accept(client, host, request);
            CompleteNative(); Require(original.ammo == (destroy ? 10 : 11) && replacement.ammo == 10 && !copy,
                "original gun lifecycle or captured snapshot completion changed");
        }
        public static int Main(string[] arguments)
        {
            NativeCases();
            if (arguments.Length > 0 && arguments[0] == "Business")
            {
                MethodInfo installer = AccessTools.Method(typeof(EtgMultiplayerPlugin), "InstallBigShotgunHooks");
                if (installer != null) installer.Invoke(new EtgMultiplayerPlugin(), new object[] { new Harmony("etgm.fixture.bigshotgun.1144") });
                BusinessCases();
            }
            Console.WriteLine("BIG_SHOTGUN_AUTHORITY cases=" + cases + " failures=" + failures + " errors=" + errors + " nativeUnity=false");
            return errors > 0 ? 2 : failures > 0 ? 1 : 0;
        }
    }
}
