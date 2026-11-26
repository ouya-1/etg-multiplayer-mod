using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return RuntimeHelpers.GetHashCode(this); }
        public static void Destroy(Object value, float delay = 0f) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
    }
    public class Component : Object
    {
        private GameObject attached;
        public GameObject gameObject
        {
            get { if (ReferenceEquals(attached, null)) { attached = new GameObject(); attached.Attach(this); } return attached; }
            set { attached = value; }
        }
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class { return new T[0]; }
    }
    public class MonoBehaviour : Component
    {
        public bool enabled = true;
        public bool isActiveAndEnabled { get { return enabled && gameObject.activeInHierarchy; } }
        public Coroutine StartCoroutine(IEnumerator iterator) { return FixtureScheduler.Start(iterator); }
    }
    public sealed class Coroutine { }
    public sealed class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        public readonly Transform transform;
        public bool activeSelf = true, activeInHierarchy = true;
        public GameObject(string name = "fixture", params Type[] types)
        {
            transform = new Transform { gameObject = this };
            foreach (Type type in types) Attach((Component)Activator.CreateInstance(type));
        }
        public void Attach(Component component) { component.gameObject = this; components.Add(component); }
        public T AddComponent<T>() where T : Component
        { T component = (T)Activator.CreateInstance(typeof(T), true); Attach(component); return component; }
        public T GetComponent<T>() where T : class { foreach (Component item in components) if (item is T) return item as T; return null; }
        public T GetComponentInChildren<T>() where T : class { return GetComponent<T>(); }
        public T[] GetComponentsInChildren<T>() where T : class { return new T[0]; }
        public void SetLayerRecursively(int layer) { }
        public void SetActive(bool value) { activeSelf = activeInHierarchy = value; }
    }
    public sealed class Transform : Component
    {
        public Vector3 position;
        public Quaternion rotation;
        public Transform parent;
        public Transform Find(string name) { return null; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 up { get { return new Vector2(0, 1); } }
        public static Vector2 down { get { return new Vector2(0, -1); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public Vector2 normalized { get { return magnitude == 0 ? zero : this / magnitude; } }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return new Vector2(value.x / scale, value.y / scale); }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 zero { get { return new Vector3(); } }
    }
    public struct Quaternion
    {
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth) { return new Quaternion(); }
    }
    public static class Mathf
    {
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static float Clamp(float value, float low, float high) { return Math.Max(low, Math.Min(high, value)); }
        public static int Clamp(int value, int low, int high) { return Math.Max(low, Math.Min(high, value)); }
        public static float Clamp01(float value) { return Clamp(value, 0, 1); }
        public static float Round(float value) { return (float)Math.Round(value); }
    }
    public static class Time { public static float unscaledTime; }
    public class WaitForSeconds { public readonly float seconds; public WaitForSeconds(float value) { seconds = value; } }
    public class ParticleSystem : Component { }
    public class Renderer { public bool enabled = true; }
    public class AnimationCurve { public float Evaluate(float time) { return time; } }
    public static class Random { public static float Range(float low, float high) { return low; } }
    public static class LayerMask { public static int NameToLayer(string name) { return 0; } }
    public sealed class SerializeField : Attribute { }
}

public static class FixtureScheduler
{
    private sealed class Job { public IEnumerator iterator; public float due; }
    private static readonly List<Job> jobs = new List<Job>();
    public static int Count { get { return jobs.Count; } }
    public static Coroutine Start(IEnumerator iterator)
    {
        Job job = new Job { iterator = iterator };
        if (Resume(job)) jobs.Add(job);
        return new Coroutine();
    }
    private static bool Resume(Job job)
    {
        if (!job.iterator.MoveNext()) { IDisposable disposable = job.iterator as IDisposable; if (disposable != null) disposable.Dispose(); return false; }
        WaitForSeconds wait = job.iterator.Current as WaitForSeconds;
        job.due = Time.unscaledTime + (wait == null ? 0 : wait.seconds);
        return true;
    }
    public static void Step(float seconds)
    {
        Time.unscaledTime += seconds;
        Job[] ready = jobs.ToArray();
        foreach (Job job in ready)
            if (Time.unscaledTime >= job.due && !Resume(job)) jobs.Remove(job);
    }
    public static void Clear()
    {
        foreach (Job job in jobs) { IDisposable disposable = job.iterator as IDisposable; if (disposable != null) disposable.Dispose(); }
        jobs.Clear();
    }
}

namespace Dungeonator
{
    public class RoomHandler { public RoomArea area = new RoomArea(); }
    public class RoomArea { public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory; }
    public class PrototypeDungeonRoom { public enum RoomCategory { NORMAL, BOSS } }
}
public static class FixtureVectors
{
    public static readonly RoomHandler Room = new RoomHandler(), OtherRoom = new RoomHandler();
    public static Vector2 XY(this Vector3 value) { return new Vector2(value.x, value.y); }
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
    public static Vector3 WithZ(this Vector3 value, float depth) { return new Vector3(value.x, value.y, depth); }
    public static Vector2 PositionVector2(this Transform value) { return value.position.XY(); }
    public static float ToAngle(this Vector2 value) { return (float)(Math.Atan2(value.y, value.x) * 180 / Math.PI); }
    public static RoomHandler GetAbsoluteRoom(this Vector3 value) { return value.x > 50 ? OtherRoom : Room; }
}
public class ShowInInspectorIf : Attribute { public ShowInInspectorIf(string name, bool value) { } }
public class BraveBehaviour : MonoBehaviour
{
    public Projectile attachedProjectile;
    public Projectile projectile { get { return attachedProjectile; } }
    public SpeculativeRigidbody specRigidbody;
    public tk2dBaseSprite sprite;
    protected virtual void OnDestroy() { }
}
public class GameActor : BraveBehaviour
{
    public HealthHaver healthHaver;
    public void ApplyEffect(GameActorEffect effect, float sourcePartialAmount = 1f, Projectile sourceProjectile = null)
    {
        throw new NotSupportedException("Status effects are outside the direct explosion damage regression fixture.");
    }
}
public class AIActor : GameActor
{
    public bool HasOverrideDodgeRollDeath;
    public string OverrideDodgeRollDeath;
    public float LocalTimeScale = 1f;
    public bool nativeEngaged, IsGone, UniquePlayerTargetFlag;
    public int engagedSetterCalls;
    public GameActor CompanionOwner;
    public GameObject ShadowObject;
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public bool HasBeenEngaged
    {
        [MethodImpl(MethodImplOptions.NoInlining)] get { return nativeEngaged; }
        set { engagedSetterCalls++; nativeEngaged = value; }
    }
    public void ClearPath() { }
}
public class BehaviorSpeculator { public bool IsInterruptable; public void Interrupt() { } public void Stun(float time) { } }
public class PlayerController : GameActor
{
    public PlayerStats stats = new PlayerStats();
    public Gun CurrentGun;
    public RoomHandler CurrentRoom = FixtureVectors.Room;
    public bool DodgeRollIsBlink, IsDodgeRolling, IsEthereal;
}
public class PlayerStats
{
    public enum StatType { DamageToBosses }
    public float bossMultiplier = 3f;
    public float GetStatValue(StatType type) { return bossMultiplier; }
}
public class Gun { public int PickupObjectId = 19; }
public class PunchoutGunController { }
public class AIBeamShooter { }
public class Projectile : BraveBehaviour
{
    public GameActor Owner;
    public bool AppliesFreeze, AppliesFire, AppliesPoison;
    public List<GameActorEffect> statusEffectsToApply;
    public float ModifiedDamage = 7;
    public string OwnerName { get { return "primaryplayer"; } }
    public Vector2 LastVelocity;
    public void DieInAir() { UnityEngine.Object.Destroy(this); }
}
public class GameActorEffect { public string effectIdentifier; }
public class GameActorFreezeEffect : GameActorEffect { public float FreezeAmount; }
public class GameActorFireEffect : GameActorEffect { }
public class GameActorHealthEffect : GameActorEffect { }
public class CollisionData { public Vector2 Contact; }
[Flags] public enum CoreDamageTypes { None = 0, Fire = 4, Ice = 8, Poison = 0x10 }
public enum DamageCategory { Normal = 0, DoT = 1, Collision = 2, Environment = 3, BlackBullet = 4, Unstoppable = 5 }
public class PixelCollider
{
    public Vector2 UnitCenter, UnitBottomLeft, UnitDimensions, UnitTopCenter;
}
public class SpeculativeRigidbody : MonoBehaviour
{
    public bool CollideWithOthers = true;
    public Vector2 UnitCenter, Velocity;
    public GameActor gameActor;
    public Projectile projectile { get { return GetComponent<Projectile>(); } }
    public PixelCollider HitboxPixelCollider;
    public readonly List<PixelCollider> PixelColliders = new List<PixelCollider>();
}
public class HealthHaver : BraveBehaviour
{
    public AIActor aiActor;
    public GameActor gameActor;
    public KnockbackDoer knockbackDoer;
    public float currentHealth = 100;
    public bool IsBoss, IsDead, vulnerable = true;
    public string overrideDeathAnimation;
    public bool IsAlive { get { return !IsDead; } }
    public int calls;
    public float lastDamage;
    public Vector2 lastDirection;
    public string lastSource;
    public CoreDamageTypes lastTypes;
    public DamageCategory lastCategory;
    public bool lastFrames, lastCaps;
    public PixelCollider lastCollider;
    public readonly List<SpeculativeRigidbody> bodies = new List<SpeculativeRigidbody>();
    public int NumBodyRigidbodies { get { return bodies.Count; } }
    public SpeculativeRigidbody GetBodyRigidbody(int index) { return bodies[index]; }
    public float GetCurrentHealth() { return currentHealth; }
    public HealthHaver healthHaver { get { return this; } }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, string sourceName,
        CoreDamageTypes damageTypes = CoreDamageTypes.None, DamageCategory damageCategory = DamageCategory.Normal,
        bool ignoreInvulnerabilityFrames = false, PixelCollider hitPixelCollider = null, bool ignoreDamageCaps = false)
    {
        calls++; lastDamage = damage; lastDirection = direction; lastSource = sourceName;
        lastTypes = damageTypes; lastCategory = damageCategory;
        lastFrames = ignoreInvulnerabilityFrames; lastCollider = hitPixelCollider; lastCaps = ignoreDamageCaps;
        if (vulnerable) currentHealth = Math.Max(0, currentHealth - damage);
    }
}
public class KnockbackDoer : Component { public void ApplyKnockback(Vector2 direction, float force) { } }
public class ExplosionData
{
    public bool useDefaultExplosion, usesComprehensiveDelay, isFreezeExplosion, rotateEffectToNormal,
        playDefaultSFX, doExplosionRing, doForce, IsChandelierExplosion, preventPlayerForce,
        doDestroyProjectiles, breakSecretWalls, forcePreventSecretWallDamage, doScreenShake, doStickyFriction;
    public bool doDamage = true;
    public float comprehensiveDelay = .2f, explosionDelay = .1f, damageRadius = 5, pushRadius = 5,
        freezeRadius, damageToPlayer, damage = 12, force, debrisForce;
    public GameActorFreezeEffect freezeEffect;
    public GameObject effect;
    public object ss;
    public readonly List<SpeculativeRigidbody> ignoreList = new List<SpeculativeRigidbody>();
    public float GetDefinedDamageRadius() { return damageRadius; }
}
public class ExplosionManager : MonoBehaviour
{
    public static ExplosionManager Instance = new ExplosionManager();
    public bool ready = true;
    public int QueueCount;
    public void Queue(Exploder value) { QueueCount++; }
    public bool IsExploderReady(Exploder value) { return ready; }
    public void Dequeue() { QueueCount--; }
}
public class MatterAntimatterProjectileModifier : BraveBehaviour
{
    public bool isAntimatter;
    public ExplosionData antimatterExplosion;
    private bool m_hasAnnihilated;
    public void OnPreCollision(SpeculativeRigidbody myRigidbody, PixelCollider myPixelCollider,
        SpeculativeRigidbody otherRigidbody, PixelCollider otherPixelCollider)
    {
        if (m_hasAnnihilated || !otherRigidbody.projectile) return;
        MatterAntimatterProjectileModifier component = otherRigidbody.GetComponent<MatterAntimatterProjectileModifier>();
        if (component != null && component.isAntimatter != isAntimatter)
        {
            m_hasAnnihilated = true;
            component.m_hasAnnihilated = true;
            otherRigidbody.projectile.DieInAir();
            projectile.DieInAir();
            Vector3 vector = ((myRigidbody.UnitCenter + otherRigidbody.UnitCenter) / 2f).ToVector3ZUp();
            if (isAntimatter) Exploder.Explode(vector, antimatterExplosion, Vector2.zero);
            else Exploder.Explode(vector, component.antimatterExplosion, Vector2.zero);
        }
    }
}
public class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
    public PlayerController BestActivePlayer { get { return PrimaryPlayer; } }
    public PlayerController[] AllPlayers { get { return new[] { PrimaryPlayer }; } }
    public LevelOverrideState CurrentLevelOverrideState;
    public bool IsLoadingLevel;
    public Dungeon Dungeon = new Dungeon();
    public CameraController MainCameraController;
}
public class Dungeon : MonoBehaviour { public SharedSettings sharedSettingsPrefab = new SharedSettings(); }
public class SharedSettings
{
    public ExplosionData DefaultExplosionData = new ExplosionData();
    public GameActorFreezeEffect DefaultFreezeExplosionEffect = new GameActorFreezeEffect();
    public object DefaultFreezeGoop, DefaultFireGoop, DefaultPoisonGoop;
}
public class CameraController { public void DoScreenShake(object settings, Vector3 position) { } }
public static class BraveTime { public static float DeltaTime = .1f; }
public static class BraveMathCollege
{
    public static float Atan2Degrees(Vector2 value) { return value.ToAngle(); }
    public static float DistToRectangle(Vector2 point, Vector2 corner, Vector2 size)
    {
        float horizontal = Math.Max(corner.x - point.x, Math.Max(0, point.x - corner.x - size.x));
        float vertical = Math.Max(corner.y - point.y, Math.Max(0, point.y - corner.y - size.y));
        return (float)Math.Sqrt(horizontal * horizontal + vertical * vertical);
    }
}
public class DeadlyDeadlyGoopManager
{
    public static DeadlyDeadlyGoopManager GetGoopManagerForGoopType(object type) { return new DeadlyDeadlyGoopManager(); }
    public void TimedAddGoopCircle(Vector2 center, float radius) { }
    public static void FreezeGoopsCircle(Vector2 center, float radius) { }
    public static void IgniteGoopsCircle(Vector2 center, float radius) { }
}
public static class StaticReferenceManager
{
    public static List<HealthHaver> AllHealthHavers = new List<HealthHaver>();
    public static List<MinorBreakable> AllMinorBreakables;
    public static List<MajorBreakable> AllMajorBreakables;
    public static List<RatTrapdoor> AllRatTrapdoors = new List<RatTrapdoor>();
}
public class MinorBreakable : Component { public bool resistsExplosions, OnlyBrokenByCode; public Vector2 CenterPoint; public void Break(Vector2 normal) { } }
public class MajorBreakable : MonoBehaviour
{
    public bool IgnoreExplosions, IsSecretDoor;
    public Vector2 CenterPoint;
    public void ApplyDamage(float damage, Vector2 normal, bool isSourceEnemy, bool isExplosion, bool ForceDamageOverride = false) { }
}
public class RatTrapdoor : Component { public void OnNearbyExplosion(Vector3 position) { } }
public class StickyFrictionManager
{
    public static readonly StickyFrictionManager Instance = new StickyFrictionManager();
    public void RegisterExplosionStickyFriction() { }
}
public class PassiveItem
{
    public static readonly Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
}
public class HelmetItem { public const float EXPLOSION_RADIUS_MULTIPLIER = .5f; }
public static class StringTableManager { public static string GetEnemiesString(string key) { return key; } }
public enum TrackedStats { ENEMIES_KILLED_WITH_CHANDELIERS }
public class GameStatsManager
{
    public static readonly GameStatsManager Instance = new GameStatsManager();
    public void RegisterStatChange(TrackedStats stat, float value) { }
}
public static class SpawnManager { public static GameObject SpawnVFX(GameObject prefab, Vector3 position, Quaternion rotation) { return new GameObject(); } }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class ExplosionDebrisLauncher : Component { public void Launch() { } public void Launch(Vector2 normal) { } }
public class tk2dBaseSprite : Component
{
    public bool FlipX;
    public float HeightOffGround;
    public int spriteId;
    public Renderer renderer = new Renderer();
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimator : Component { public object CurrentClip; public int CurrentFrame; public float ClipFps; public SpriteLibrary Library; }
public class SpriteLibrary { public object[] clips; }

namespace EtgMultiplayer
{
    public struct PeerHandle { }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private PunchoutGunController punchoutDamageController;
        private int applyingFreezeHitSlot = -1;
        private bool IsClient, hosting, sessionStarted = true, settlementPending, settlementFinalized, CheckpointLocalBlocked;
        private Guid wireSessionId = Guid.NewGuid();
        private uint sessionEpoch = 1;
        private int myFloor = 2, hostFloorCounter = 2;
        private byte mySlot = 1;
        private PeerHandle manualPeer;
        private const int MaxPeers = 3;
        private const string MineCartCrushSource = "Minecart Damage";
        private sealed class Peer { public byte assignedSlot = 1; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<int, PendingEnemyPose> pendingEnemyPoses = new Dictionary<int, PendingEnemyPose>();
        private readonly Dictionary<int, object> pendingEnemySpawns = new Dictionary<int, object>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly List<EnemySample> enemySamplePool = new List<EnemySample>();
        private bool listenFailed;
        private int snapRxCount, snapInvalidCount, snapUndefinedFlagCount, enemyPoseRejects,
            enemyMissingClears, enemyStaleRejects, unseenSnapWarnings, snapChunksSent;
        private readonly System.Diagnostics.Stopwatch profileClock = System.Diagnostics.Stopwatch.StartNew();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly List<byte[]> acks = new List<byte[]>();
        private byte[] snapshot;
        private bool BeforePlayerDamage(HealthHaver health, ref object observation) { return health.gameActor is PlayerController; }
        private bool IsGhostDamage(HealthHaver health, string source) { return false; }
        private int SessionPlayerCount() { return 2; }
        private bool LocalCartCrushDamage(HealthHaver health) { return false; }
        private int EnvironmentAttributionSlot() { return -1; }
        private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { acks.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { snapshot = packet; }
        private static double ProfileSeconds(long ticks) { return (double)ticks / System.Diagnostics.Stopwatch.Frequency; }
        private void ProfileCombatHit(double apply, double index) { }
        private void PerfDeferredWork(double elapsed, string name) { }
        private void PerfBusinessApplied(float receivedAt, string name) { }
        private bool IsEnemyTombstoned(int id) { return false; }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void ProfileEntityRecords(int count) { }
        private void ProfileInvalidPacket(byte type) { }
        private void ProfileMergedSample() { }
        private void ProfileStaleSample(int count) { }
        private void LogBoth(string message) { }
        private void ApplyEnemyPresence(EnemyState state) { }
        private void ApplyEnemyVisibility(EnemyState state) { }
        private static bool SampleEnemyBeamHoldActive(EnemyState state) { return false; }
    }
}
