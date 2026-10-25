using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

// Complete product members and governor are compiled unchanged. Native objects,
// prefab resolution and the shared monotonic clock are controlled boundaries.
namespace System.Diagnostics
{
    public static class Stopwatch
    {
        public const long Frequency = 1000000;
        public static long Ticks;
        public static long GetTimestamp() { return Ticks; }
        public static double Milliseconds { get { return Ticks / 1000.0; } }
        public static void Advance(double ms) { Ticks += (long)Math.Round(ms * 1000); }
    }
}
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1, 1); } }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
        // #248 F13 (a2)：抽取的 CreateRemoteProjectileCore 用 (target - pos) / delta 与 v*dt 形态。
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static implicit operator Vector2(Vector3 a) { return new Vector2(a.x, a.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 right { get { return new Vector3(1, 0, 0); } }
        public static implicit operator Vector3(Vector2 a) { return new Vector3(a.x, a.y, 0); }
    }
    public struct Quaternion
    {
        public Vector3 angles;
        public static Quaternion Euler(float x, float y, float z)
        { return new Quaternion { angles = new Vector3(x, y, z) }; }
        // #323：产品的补种公式照 decompiled/SpawnProjModifier.cs:307 写成
        // `Quaternion.Euler(0,0,angle) * Vector3.right * 10f`，这里给出同语义的二维旋转。
        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            float rad = q.angles.z * 0.017453292f;
            float c = (float)Math.Cos(rad), s = (float)Math.Sin(rad);
            return new Vector3(c * v.x - s * v.y, s * v.x + c * v.y, v.z);
        }
    }
    public sealed class Transform
    {
        public Vector3 position, eulerAngles;
        public object parent;
        public Quaternion rotation { set { eulerAngles = value.angles; } }
    }
    public class MonoBehaviour { public bool enabled = true; }
    public sealed class GameObject
    {
        public bool activeInHierarchy = true;
        public Projectile projectile;
        public readonly MonoBehaviour other = new MonoBehaviour();
        // A component the prefab ships *already disabled*: the mod never switches it on and
        // must leave it off when the object is parked.  Shipping state, not mod state.
        public readonly MonoBehaviour preDisabled = new MonoBehaviour { enabled = false };
        public T GetComponent<T>() where T : class { return projectile as T; }
        public T[] GetComponentsInChildren<T>(bool inactive) where T : class
        {
            return (T[])(object)new MonoBehaviour[]
            { projectile, projectile.specRigidbody, projectile.sprite, other, preDisabled };
        }
    }
    public static class Object
    {
        public static int destroyed;
        public static void Destroy(GameObject value) { if (!value.activeInHierarchy) return; value.activeInHierarchy = false; destroyed++; }
    }
    public static class Time { public static float unscaledTime; }
}
public static class BraveTime { public static float DeltaTime = 1f / 60; }
public enum CoreDamageTypes { None, Poison }
public static class CollisionLayer
{
    public const int HighObstacle = 1, LowObstacle = 2, EnemyCollider = 3, EnemyHitBox = 4;
}
public static class CollisionMask { public static int LayerToMask(params int[] values) { return 123; } }
public sealed class SpeculativeRigidbody : MonoBehaviour
{
    public Vector2 Velocity;
    public bool CollideWithTileMap = true;
    public int reinitializations, ignoredLayers;
    public void Reinitialize() { reinitializations++; }
    public void AddCollisionLayerIgnoreOverride(int layers) { ignoredLayers = layers; }
}
public sealed class SpriteCollection { public int[] spriteDefinitions = new int[8]; }
// #248 F13 (a2)：抽取的 CreateRemoteProjectileCore / RestoreReusedComponentState 引用的组件类型。
// audit / visual-only 分支默认关闭，这些类型的数组不会被真的转换执行；只要类型存在即可编译。
public class Renderer : MonoBehaviour { }
public class Collider : MonoBehaviour { }
public sealed class Rigidbody2D : MonoBehaviour { public bool simulated = true; }
public class tk2dSpriteAnimator : MonoBehaviour { }
public class tk2dBaseSprite : MonoBehaviour
{
    public SpriteCollection Collection = new SpriteCollection();
    public int spriteId;
    public Vector3 scale;
    public bool FlipX, FlipY;
}
public sealed class ProjectileData { public float damage, range, speed; }
// decompiled/BulletScriptSettings.cs:4-29：原生用它把 prefab 排除在对象池之外。
public sealed class BulletScriptSettings { public bool preventPooling; }
public class Projectile : MonoBehaviour
{
    public readonly Transform transform = new Transform();
    public readonly GameObject gameObject;
    public readonly ProjectileData baseData = new ProjectileData();
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly tk2dBaseSprite sprite = new tk2dBaseSprite();
    public BulletScriptSettings BulletScriptSettings = new BulletScriptSettings();
    public object Owner, Shooter;
    public CoreDamageTypes damageTypes;
    public bool IsBlackBullet, collidesWithPlayer, collidesWithEnemies = true, collidesWithProjectiles = true;
    public int collisionMaskUpdates, starts, despawns;
    // #323：原生 Start 的幂等门（decompiled/Projectile.cs:698-704）。池广播里那次 Start 之后
    // 再显式调用不会二次初始化——这正是真实窗口「日志 11 条 NRE、弹丸仍能用」的原因。
    private bool m_initialized;
    public Projectile() { gameObject = new GameObject { projectile = this }; }
    public virtual void Start()
    {
        if (m_initialized) return;
        m_initialized = true;
        starts++;
        if (SpawnManager.mode == 3) throw new InvalidOperationException("native Start fixture failure");
    }
    // 原生 OnSpawned（decompiled/Projectile.cs:2841-2892）：只在 enabled 为真时走虚 Start。
    public void OnSpawned()
    {
        if (enabled) Start();
    }
    public void UpdateCollisionMask() { collisionMaskUpdates++; }
    // #248 F13 (a2)：产品现在在 Projectile 上做 GetComponentsInChildren<Rigidbody2D>(true)。
    public T[] GetComponentsInChildren<T>(bool inactive) where T : class
    { return gameObject.GetComponentsInChildren<T>(inactive); }
    public void BecomeBlackBullet() { IsBlackBullet = true; }
    public void ReturnFromBlackBullet() { IsBlackBullet = false; }
    // The native despawn event (`Projectile.OnDespawned` -> `Cleanup`): the pool
    // broadcasts it, and the fixture mirrors it so the reuse path exercises a real
    // despawn rather than a bare deactivation.
    public void OnDespawned() { despawns++; m_initialized = false; }
    // A component this mod disables on a borrowed replica; it must be restored before
    // the object is re-issued, otherwise "reuse" would leak the previous shot's state.
    public sealed class SuppressedBehaviour : MonoBehaviour { }
}
// #323：反编译版 `RobotechProjectile.Start` 只复刻与缺陷有关的两条
// （decompiled/RobotechProjectile.cs:72-131）：`initialOverrideTargetPoint` 有值走 override
// 分支（:76-80），否则 Owner 为空时解引用 `base.Owner.transform.position`（:106）——真实窗口的 NRE 点。
public sealed class RobotechProjectile : Projectile
{
    public Vector2? initialOverrideTargetPoint;
    public int ownerDereferences;
    public override void Start()
    {
        base.Start();
        if (initialOverrideTargetPoint.HasValue) return;
        if (Owner == null)
        {
            ownerDereferences++;
            throw new NullReferenceException("RobotechProjectile.Start: base.Owner is null");
        }
    }
}
public sealed class AIActor { public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
// The native pool authority is what tells a borrowed object from a fresh one
// (`SpawnManager.LastPrefabPool`, set by `PrefabPool.SpawnInstance:209`). The fixture
// mirrors only the shape the product reads: a spawn pool with a group transform.
namespace PathologicalGames
{
    public sealed class SpawnPool
    {
        public Transform group;
    }
}
// Models the native pool boundary: `SpawnProjectile(..., ignoresPools: false)` borrows
// through the pool (`SpawnManager.SpawnProjectile` -> `PoolManager.Spawn`,
// decompiled/SpawnManager.cs:233) and `SpawnManager.Despawn` returns an object the same
// pool despawned. Anything the pool never saw stays on the real creation/destroy path.
public static class SpawnManager
{
    public static int mode;
    public static double costMs = .05;
    public static readonly List<Projectile> spawned = new List<Projectile>();
    public static readonly List<Projectile> despawned = new List<Projectile>();
    public static readonly List<Projectile> freshCreated = new List<Projectile>();
    // #323: the fourth argument the product passed for the last spawn, and the replicas that
    // came out of a raw Instantiate (ignoresPools: true) - the engine pool never saw them,
    // so Despawn must refuse them exactly like the native boundary does.
    public static bool lastIgnoresPools;
    public static readonly List<Projectile> unpooledCreated = new List<Projectile>();
    // #323: SpawnPool.Spawn broadcasts OnSpawned for every borrow
    // (decompiled/PathologicalGames/SpawnPool.cs:230,246).  Unity swallows a managed
    // exception thrown inside that native->managed broadcast (it logs the stack and keeps
    // going), so the fixture records the exception instead of handing it to the caller.
    // Only the cases that model the pool turn this on; the rest keep the pre-#323 shape.
    public static bool broadcastOnPoolBorrow;
    public static int broadcastExceptions;
    // Mirrors the native `LastPrefabPool` (`PrefabPool`): its `spawnPool` names the pool
    // the borrow came from, and `spawnPool.group` is the transform despawned objects are
    // parked under (`decompiled/PathologicalGames/PrefabPool.cs:209`).
    public sealed class PooledPrefab
    {
        public PathologicalGames.SpawnPool spawnPool;
    }
    public static readonly PooledPrefab LastPrefabPool = new PooledPrefab
    { spawnPool = new PathologicalGames.SpawnPool { group = new Transform() } };
    public static GameObject SpawnProjectile(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools)
    {
        System.Diagnostics.Stopwatch.Advance(costMs);
        lastIgnoresPools = ignoresPools;
        if (mode == 1) return null;
        if (mode == 2) throw new InvalidOperationException("native spawn fixture failure");
        // The cloned instance keeps the prefab runtime type (native Instantiate does the same),
        // so a RobotechProjectile prefab can only ever produce RobotechProjectile replicas.
        Projectile template = prefab != null ? prefab.projectile : null;
        Projectile projectile = null;
        if (!ignoresPools)
        {
            // The pool only hands back objects it previously despawned, and it
            // re-activates/repositions them while keeping the pool group as parent
            // (`PrefabPool.SpawnInstance`).  Pools are per-prefab, so the type must match too.
            for (int i = 0; i < despawned.Count; i++)
            {
                Projectile candidate = despawned[i];
                if (candidate.gameObject.activeInHierarchy) continue;
                if (!object.ReferenceEquals(candidate.transform.parent, LastPrefabPool.spawnPool.group)) continue;
                if (template != null && !object.ReferenceEquals(candidate.GetType(), template.GetType())) continue;
                projectile = candidate;
                despawned.RemoveAt(i);
                projectile.transform.rotation = rotation;
                projectile.gameObject.activeInHierarchy = true;
                break;
            }
        }
        if (projectile == null)
        {
            projectile = CloneOf(template);
            if (ignoresPools) unpooledCreated.Add(projectile);
            else freshCreated.Add(projectile);
        }
        projectile.transform.position = position;
        projectile.transform.rotation = rotation;
        spawned.Add(projectile);
        if (!ignoresPools && broadcastOnPoolBorrow)
        {
            try { projectile.OnSpawned(); }
            catch (Exception) { broadcastExceptions++; }
        }
        return projectile.gameObject;
    }
    // The runtime type of an Instantiate clone (native Object.Instantiate copies the type).
    private static Projectile CloneOf(Projectile template)
    {
        if (template is RobotechProjectile) return new RobotechProjectile();
        return new Projectile();
    }
    public static bool Despawn(GameObject instance)
    {
        Projectile projectile = instance.projectile;
        // `SpawnManager.Despawn` returns false (and the caller destroys) for an object
        // the pool never tracked: `freshCreated` membership is that boundary.
        if (projectile == null || !freshCreated.Contains(projectile) || instance.activeInHierarchy == false) return false;
        instance.activeInHierarchy = false;
        // The pool parks the object under its own group (`PrefabPool.DespawnInstance`).
        projectile.transform.parent = LastPrefabPool.spawnPool.group;
        descriptorBroadcast(instance);
        despawned.Add(projectile);
        return true;
    }
    // A pool authority broadcasts `OnDespawned` (`PrefabPool.DespawnInstance:154`).
    public static Action<GameObject> descriptorBroadcast;
}
namespace EtgMultiplayer
{
    public sealed class ProjectileReflectionReplicaState { }
    public sealed class ProjectileReflectionLeaseLookup { }
    public sealed class ProjectileReflectionMessageDelivery { }
    public partial class EtgMultiplayerPlugin
    {
        private struct ProjectileResourceKey { }
        private sealed class EnemyState { public AIActor actor = new AIActor(); }
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly Dictionary<ProjectileResourceKey, Projectile> enemyBulletTemplates =
            new Dictionary<ProjectileResourceKey, Projectile>();
        private readonly HashSet<int> missingEnemyIds = new HashSet<int>();
        private readonly Projectile prefab = new Projectile();
        // #323: a prefab whose Start is a subclass override (decompiled/RobotechProjectile.cs:72-131).
        private readonly Projectile robotechPrefab = new RobotechProjectile();
        private bool robotechTemplate;
        private bool worldReady = true;
        private long pendingProjectileTemplateDrops, pendingProjectileOverflowDrops, pendingProjectileTemplateRetries;
        private long trapBulletIndexMisses, deadOwnerBulletSpawns, clientTrapReplicas, projectileCreationFailures;
        private float trapAuthoritySeenAt;
        private static int checks, failures;
        private static string selected = "all";

        // ------------------------------------------------------------------
        // #248 F13 (a2) 最小桩：产品 #246/#248 抽取成员（HandleProjectileSnapshot/TickRemoteProjectiles/
        // CreateRemoteProjectileCore/DestroyRemoteProjectile）引用而本夹具不含的成员。只补名字/类型，
        // 不复制产品逻辑；23 条出生断言仍走抽取的真实成员。逐入口白名单见 impl-receipt。
        private const int ProjectileHeaderSize = 16;
        private const int ProjectileSourceOffset = 12;
        private const int MaxProjectileSnapshotRecords = 23;
        // 夹具常量：产品值为 src/EtgMultiplayerProtocol.cs 的 `Revision`（#250 后=138，#254 后=139，#332 后=140）。
        // 本编译单元不含 Protocol.cs，故在夹具固定同一数值并在回执标注来源。
        private const byte ProtocolRevision = 140;
        private long projectileSnapshotShapeRejected;
        private SourceOffsetEstimator projectileSourceOffset;
        private long sourceClockNetGaps, sourceClockSourceStalls;
        private long sourceClockRelocations, sourceClockAnomalies;
        private long projectileTombstoneSkips, projectileCreateTombstoneSkips;
        private long projectileLateCreateAttempted, projectileLateCreateRecovered;
        private static bool auditLogged;
        private readonly Dictionary<uint, float> lateCreateProjectileIds = new Dictionary<uint, float>();
        private static readonly bool legacyReplicaClock = false;
        private static readonly bool replicaStarveDiag = false;
        private static readonly bool replicaJumpCap = true;
        private static readonly bool visualOnlyReplicas = false;
        private float replicaPresentationTime = -1f;
        private int replicaStarveCoalesced;
        private bool birthGroupScanCapture;
        private static readonly bool birthGroupOff = false;
        private long birthGroupPrepareFailures, clientTrapModuleReplicas;
        private static readonly bool auditNoReplicaProjectile = false;
        private static readonly bool auditNoReplicaAnimator = false;
        private static readonly bool auditNoReplicaRender = false;
        private static readonly bool auditNoReplicaRigidbody = false;
        private static readonly bool auditNoReplicaCreation = false;
        private void TickBirthGroups() { }
        private void SourceClockCountMode(byte mode) { }
        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint sourceMillis, float receivedAt,
            float displayTime, byte mode, byte flags) { }
        private void ReplicaStarveObserve(int starved, float maxAge) { }
        private void PruneLateCreateProjectiles() { }
        private void RememberLateCreateProjectile(uint id) { }
        private void AdvanceReplicaPresentationClock() { }
        private void ApplyPreparedHide(NetworkProjectile state, Projectile projectile, GameObject go) { }
        private static uint TrapBulletHash(NetworkProjectile state) { return 0u; }
        private byte TrapBulletKindOf(uint hash) { return 0; }
        private void HandleBirthGroupSeal(byte[] packet) { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total,
            int chunkIndex) { }
        private bool CanCreateEnemyDummies() { return worldReady; }
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private void ProfileEntityRecords(int count) { }
        private Projectile ResolveProjectilePrefab(NetworkProjectile state, EnemyState owner)
        {
            if (state.template == 99 || (state.template == 98 && (owner == null || owner.actor == null)) ||
                (state.template == 97 && owner != null && owner.actor != null)) return null;
            return robotechTemplate ? robotechPrefab : prefab;
        }
        private bool ResolveResourceKey(NetworkProjectile state, out ProjectileResourceKey key)
        { key = new ProjectileResourceKey(); return false; }
        private void RememberBulletTemplate(NetworkProjectile state, Projectile value) { }
        private void RememberClientReflectionProjection(Projectile projectile, uint id) { }
        private void ApplyProjectileReflectionComponents(NetworkProjectile state) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void WatchProjectile(Projectile projectile) { }
        private void PerfDangerSpawn(double ms) { }
        private void PerfRemoteProjectileSpawn() { }
        private void PerfDangerTerminal(double ms) { }
        // #323 pre-existing gate repair (main HEAD 25ff0ac9): the product file has called the
        // parked Meduzi visual hooks since commit 62a41bc7 (wip #84) and reads the `hosting`
        // field of src/EtgMultiplayerMod.cs:535, while this fixture predates that commit (last
        // fixture change b3e5d890).  Additive name/type stubs only: no behaviour, no assertion is
        // added or changed, and the pre-existing cases keep their meaning.
        private bool hosting;
        private void TickMeduziProjectileVisuals() { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void RetireMeduziArc(uint id, Projectile projectile) { }
        private void LogBoth(string text) { }

        private static EtgMultiplayerPlugin Fresh()
        {
            SpawnManager.mode = 0;
            SpawnManager.costMs = .05;
            SpawnManager.spawned.Clear();
            SpawnManager.despawned.Clear();
            SpawnManager.freshCreated.Clear();
            SpawnManager.unpooledCreated.Clear();
            SpawnManager.broadcastOnPoolBorrow = false;
            SpawnManager.broadcastExceptions = 0;
            SpawnManager.lastIgnoresPools = false;
            // The native pool broadcasts OnDespawned to the object it parks
            // (decompiled/PathologicalGames/PrefabPool.cs:154): the fixture delivers the
            // same event so the despawn half of the lifecycle is real.
            SpawnManager.descriptorBroadcast = delegate(GameObject go)
            { if (go.projectile != null) go.projectile.OnDespawned(); };
            UnityEngine.Object.destroyed = 0;
            System.Diagnostics.Stopwatch.Ticks = 10000000;
            Time.unscaledTime = 10;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.enemyStates[1] = new EnemyState();
            return plugin;
        }
        // #323 condition 1: the predicate may query reflection only on the first sighting of a
        // Type.  Resetting the product cache lets one case prove the count stays flat afterwards.
        private static void ResetCustomStartCache()
        {
            BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            FieldInfo cache = typeof(EtgMultiplayerPlugin).GetField("customStartTypes", flags);
            if (cache != null) cache.SetValue(null, new Dictionary<Type, bool>());
            FieldInfo counter = typeof(EtgMultiplayerPlugin).GetField("customStartTypeReflections", flags);
            if (counter != null) counter.SetValue(null, 0L);
        }
        private void Begin(int frame = 0)
        {
            System.Diagnostics.Stopwatch.Ticks = 10000000 + frame * 16667;
            Time.unscaledTime = 10 + frame / 60f;
            workGovernor.BeginFrame(System.Diagnostics.Stopwatch.Milliseconds);
            workGovernor.Enter(FrameWorkGovernor.PhaseState, System.Diagnostics.Stopwatch.Milliseconds);
        }
        private void End()
        {
            workGovernor.Exit(System.Diagnostics.Stopwatch.Milliseconds);
            workGovernor.EndFrame(System.Diagnostics.Stopwatch.Milliseconds, 1000.0 / 60);
        }
        private int Depth()
        {
            return (int)typeof(FrameWorkGovernor).GetField("depth",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(workGovernor);
        }
        private NetworkProjectile State(uint id, ushort template = 1)
        {
            return new NetworkProjectile { id = id, owner = 1, template = template, flags = 2,
                position = new Vector3(id, 0, -1), velocity = new Vector2(3, 0), damage = 7,
                damageTypes = CoreDamageTypes.Poison, lastPacket = Time.unscaledTime,
                receivedAt = Time.unscaledTime };
        }
        private void Receive(uint id, uint sequence = 1)
        {
            // #248 F13 (a2) 夹具适配 #246 线上格式：16B 头（[5]=ProtocolRevision、[7]=0、
            // [12..15]=sourceMillis）+ 48B 记录，尾字节精确。旧 12B 头会被产品形状门整包拒绝。
            byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize];
            packet[4] = 0x30;
            packet[5] = ProtocolRevision;
            packet[6] = 1;
            packet[7] = 0;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(1000u), 0, packet, ProjectileSourceOffset, 4);
            int r = ProjectileHeaderSize;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, r, 4);
            packet[r + 4] = 1;              // owner=1（低字节）
            packet[r + 7] = 2;              // flags=collidesWithPlayer
            packet[r + 8] = 1;              // template=1
            Array.Copy(BitConverter.GetBytes((float)id), 0, packet, r + 12, 4); // position.x
            Array.Copy(BitConverter.GetBytes(7f), 0, packet, r + 28, 4);        // damage
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, r + 40, 4);        // scale.x
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, r + 44, 4);        // scale.y
            HandleProjectileSnapshot(packet);
        }
        private static void Check(string name, Action body)
        {
            if (selected != "all" && selected != name) return;
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error.Message); }
        }
        private static void Require(bool ok, string detail)
        { if (!ok) throw new InvalidOperationException(detail); }

        public static int Main(string[] args)
        {
            if (args.Length > 0) selected = args[0];
            Check("snapshots-do-not-jump-pending", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[1] = p.State(1);
                p.Begin();
                p.Receive(2);
                Require(SpawnManager.spawned.Count == 0 && p.pendingProjectiles.Count == 2,
                    "snapshot materialized ahead of the pending drain");
            });
            Check("refresh-keeps-original-arrival", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.worldReady = false;
                p.Receive(1);
                Time.unscaledTime = 10.1f;
                p.Receive(1, 2);
                Require(p.pendingProjectiles[1].receivedAt == 10 && p.pendingProjectiles[1].sequence == 2,
                    "refresh reset queue age");
            });
            Check("older-pending-first", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[2] = p.State(2);
                NetworkProjectile old = p.State(1);
                old.receivedAt -= .1f;
                p.pendingProjectiles[1] = old;
                p.Begin();
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count > 0 && SpawnManager.spawned[0].transform.position.x == 1,
                    "dictionary slot order won over arrival order");
            });
            Check("missing-prefix-does-not-starve-ready", delegate {
                EtgMultiplayerPlugin p = Fresh();
                for (uint id = 1; id <= 24; id++) p.pendingProjectiles[id] = p.State(id, 99);
                p.pendingProjectiles[25] = p.State(25);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(p.remoteProjectiles.ContainsKey(25), "ready entry behind 24 missing templates was not considered");
            });
            Check("missing-template-does-not-spend-create-slot", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1, 99)), "missing template created");
                Require(p.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile) == 0,
                    "failed resolution spent a materialization slot");
            });
            Check("live-owner-only-template-enters-pending-drain", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[1] = p.State(1, 98);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(p.remoteProjectiles.ContainsKey(1) && p.pendingProjectiles.Count == 0,
                    "pending preflight ignored the live owner's runtime bullet bank");
            });
            Check("live-owner-miss-can-use-resource-template", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.pendingProjectiles[1] = p.State(1, 97);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(p.remoteProjectiles.ContainsKey(1) && p.pendingProjectiles.Count == 0,
                    "live-owner lookup prevented the existing resource fallback");
            });
            Check("shared-budget-exhausted-before-create", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)) && SpawnManager.spawned.Count == 0,
                    "creation started after the shared burst budget was spent");
            });
            Check("deferred-ownerless-create-is-not-counted-as-spawn", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.enemyStates.Clear();
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)) && p.deadOwnerBulletSpawns == 0,
                    "budget deferral inflated the ownerless spawn counter");
            });
            Check("deferred-replacement-keeps-existing-replica", delegate {
                EtgMultiplayerPlugin p = Fresh();
                NetworkProjectile old = p.State(1);
                old.projectile = new Projectile();
                p.remoteProjectiles[1] = old;
                p.remoteProjectileIds[old.projectile] = 1;
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)) && ReferenceEquals(p.remoteProjectiles[1], old) &&
                    UnityEngine.Object.destroyed == 0, "refused replacement destroyed the existing replica");
            });
            Check("next-frame-rearms-but-closed-frame-refuses", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                System.Diagnostics.Stopwatch.Advance(5);
                Require(!p.CreateRemoteProjectile(p.State(1)), "spent frame granted creation");
                p.End();
                Require(!p.CreateRemoteProjectile(p.State(1)), "closed frame granted creation");
                p.Begin(1);
                Require(p.CreateRemoteProjectile(p.State(1)), "next frame did not rearm creation");
            });
            Check("creation-requires-open-enabled-frame", delegate {
                EtgMultiplayerPlugin p = Fresh();
                Require(!p.CreateRemoteProjectile(p.State(1)), "creation before first frame");
                p.Begin();
                p.End();
                Require(!p.CreateRemoteProjectile(p.State(1)), "unused closed frame granted creation");
                p.Begin(1);
                p.workGovernor.Enabled = false;
                Require(!p.CreateRemoteProjectile(p.State(1)) && SpawnManager.spawned.Count == 0 &&
                    p.workGovernor.CreateGranted(FrameWorkGovernor.CreateClassProjectile) == 0,
                    "disabled governor granted or counted creation");
            });
            Check("slow-native-create-stops-batch", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.costMs = 6;
                for (uint id = 1; id <= 12; id++) p.pendingProjectiles[id] = p.State(id);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == 1 && p.pendingProjectiles.Count == 11,
                    "more native work started after one indivisible overrun");
                Require(p.Depth() == 1, "creation phase leaked into caller");
            });
            Check("null-native-create-closes-phase", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.mode = 1;
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1)), "null spawn reported success");
                Require(p.Depth() == 1, "null spawn left a create phase open");
            });
            Check("throwing-native-create-closes-phase", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.mode = 2;
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1)), "throwing spawn reported success");
                Require(p.Depth() == 1 && p.projectileCreationFailures == 1, "spawn exception lost phase/error accounting");
            });
            Check("failed-start-removes-half-created-replica", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.mode = 3;
                p.Begin();
                Require(!p.CreateRemoteProjectile(p.State(1)), "failed Start reported success");
                Require(p.remoteProjectiles.Count == 0 && p.remoteProjectileIds.Count == 0 &&
                    UnityEngine.Object.destroyed == 1 && p.Depth() == 1, "half-created object or timing scope survived");
            });
            Check("terminal-before-create-never-revives", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.worldReady = false;
                p.Receive(1);
                p.DestroyRemoteProjectile(1, true);
                p.worldReady = true;
                p.Begin();
                p.Receive(1, 2);
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == 0 && p.pendingProjectiles.Count == 0 &&
                    p.removedProjectileIds.Contains(1), "late snapshot revived a terminal");
            });
            Check("damage-owner-collision-and-visual-preserved", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin();
                NetworkProjectile state = p.State(1);
                state.flags = 15;
                state.spriteId = 3;
                Require(p.CreateRemoteProjectile(state), "valid replica not created");
                Projectile projectile = state.projectile;
                Require(projectile.baseData.damage == 7 && projectile.damageTypes == CoreDamageTypes.Poison &&
                    ReferenceEquals(projectile.Owner, p.enemyStates[1].actor) &&
                    ReferenceEquals(projectile.Shooter, p.enemyStates[1].actor.specRigidbody) &&
                    projectile.collidesWithPlayer && !projectile.collidesWithEnemies && !projectile.collidesWithProjectiles &&
                    projectile.specRigidbody.enabled && projectile.specRigidbody.reinitializations == 1 &&
                    projectile.IsBlackBullet && projectile.sprite.spriteId == 3 && projectile.sprite.FlipX &&
                    projectile.sprite.FlipY && !projectile.gameObject.other.enabled, "native initialization contract changed");
                Require(p.Depth() == 1, "successful create phase leaked");
            });
            Check("512-cheap-replicas-drain-within-12-model-frames", delegate {
                EtgMultiplayerPlugin p = Fresh();
                for (uint id = 1; id <= 512; id++) p.pendingProjectiles[id] = p.State(id);
                int frames = 0;
                while (p.pendingProjectiles.Count > 0 && frames < 12)
                {
                    p.Begin(frames++);
                    foreach (NetworkProjectile state in p.pendingProjectiles.Values) state.lastPacket = Time.unscaledTime;
                    p.TickRemoteProjectiles();
                    p.End();
                }
                Console.WriteLine("MODEL created=" + p.remoteProjectiles.Count + " frames=" + frames +
                    " nativeCostMs=0.05 peak=" + p.workGovernor.CreatePeakPerFrame(FrameWorkGovernor.CreateClassProjectile) +
                    " maxUnionMs=" + p.workGovernor.MaxUnionMs);
                Require(p.remoteProjectiles.Count == 512 && p.pendingProjectiles.Count == 0,
                    "cheap known-template burst is still constrained by eight replicas per frame");
                Require(p.workGovernor.MaxUnionMs <= FrameWorkGovernor.BurstBudgetMs + .05,
                    "batch escaped the measured shared budget");
            });
            Check("zero-cost-still-has-hard-count-limit", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.costMs = 0;
                int limit = p.workGovernor.CreateQuotaFor(FrameWorkGovernor.CreateClassProjectile);
                for (uint id = 1; id <= limit + 2; id++) p.pendingProjectiles[id] = p.State(id);
                p.Begin();
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == limit && p.pendingProjectiles.Count == 2,
                    "zero-clock batch lost the count guard");
                p.pendingProjectiles[(uint)(limit + 3)] = p.State((uint)(limit + 3));
                p.TickRemoteProjectiles();
                Require(SpawnManager.spawned.Count == limit && p.pendingProjectiles.Count == 3,
                    "a repeated drain obtained a second quota in the same frame");
            });
            Check("normal-replica-lifecycle-reuses-pooled-object", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin(0);
                NetworkProjectile first = p.State(1);
                first.flags = 15;
                first.spriteId = 3;
                Require(p.CreateRemoteProjectile(first), "first replica not created");
                Projectile pooled = first.projectile;
                Require(SpawnManager.freshCreated.Count == 1,
                    "first replica was not a genuine fresh creation");
                // The mod disables the component it wants off, and leaves the component the
                // prefab already shipped disabled alone.
                Require(!pooled.gameObject.other.enabled && !pooled.gameObject.preDisabled.enabled,
                    "create did not leave exactly the mod-owned component disabled");
                // Retire the id: the object must go back to the pool alive-and-parked,
                // not through Object.Destroy.
                p.DestroyRemoteProjectile(1, true);
                Require(SpawnManager.despawned.Count == 1 && ReferenceEquals(SpawnManager.despawned[0], pooled)
                    && !pooled.gameObject.activeInHierarchy && UnityEngine.Object.destroyed == 0,
                    "retired replica was destroyed instead of returned to the pool");
                Require(p.remoteProjectiles.Count == 0 && p.remoteProjectileIds.Count == 0,
                    "retired replica left a live mapping behind");
                // Parked shape: the mod's component is back on, the prefab's own disabled
                // component was never ours to switch on and is still off.
                Require(pooled.gameObject.other.enabled && !pooled.gameObject.preDisabled.enabled,
                    "parked object did not keep the prefab's own disabled components off");
                // A new network id for the same prefab must borrow the pooled object.
                p.worldReady = true;
                p.Begin(1);
                NetworkProjectile second = p.State(2);
                second.flags = 2;
                second.spriteId = 5;
                second.damage = 11;
                Require(p.CreateRemoteProjectile(second), "second replica not created");
                Require(ReferenceEquals(second.projectile, pooled)
                    && SpawnManager.freshCreated.Count == 1,
                    "the second id did not reuse the pooled object");
                Require(pooled.gameObject.activeInHierarchy && pooled.starts == 2,
                    "reused object was not re-activated and re-started");
                // The new shot owns the object: new damage, new visual, and no stale
                // mapping from the previous id.
                Require(pooled.baseData.damage == 11 && pooled.sprite.spriteId == 5
                    && pooled.collidesWithPlayer && !pooled.collidesWithEnemies
                    && pooled.specRigidbody.enabled && pooled.specRigidbody.reinitializations == 2
                    && !pooled.gameObject.other.enabled && !pooled.gameObject.preDisabled.enabled,
                    "reused object kept the previous shot's damage/collision/visual state");
                Require(p.remoteProjectileIds[pooled] == 2 && p.remoteProjectiles.ContainsKey(2)
                    && !p.remoteProjectiles.ContainsKey(1),
                    "reused object kept the retired network id mapping");
            });
            Check("suppressed-component-state-restored-on-reuse", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin(0);
                NetworkProjectile first = p.State(1);
                Require(p.CreateRemoteProjectile(first), "first replica not created");
                Projectile pooled = first.projectile;
                // Two components, two origins: `other` ships enabled and is ours to switch
                // off; `preDisabled` ships off and is not ours at all.
                Require(!pooled.gameObject.other.enabled && !pooled.gameObject.preDisabled.enabled,
                    "create did not leave exactly the mod-owned component disabled");
                p.DestroyRemoteProjectile(1, true);
                // The object is parked with only the mod's own change put back: restoring
                // "every disabled component" would wrongly switch the prefab's off component
                // on, which is the defect this check exists to catch.
                Require(pooled.gameObject.other.enabled,
                    "mod-written disabled state was parked with the pooled object");
                Require(!pooled.gameObject.preDisabled.enabled,
                    "parked object had a prefab-disabled component switched on");
                p.worldReady = true;
                p.Begin(1);
                Require(p.CreateRemoteProjectile(p.State(2)), "second replica not created");
                Require(!pooled.gameObject.other.enabled && !pooled.gameObject.preDisabled.enabled,
                    "reused object leaked the previous disabled state into native consumers");
                // And the second retire must restore the same set again, so the tracking is
                // re-established per borrow rather than consumed once.
                p.DestroyRemoteProjectile(2, true);
                Require(pooled.gameObject.other.enabled && !pooled.gameObject.preDisabled.enabled,
                    "second park did not restore exactly the mod-owned component");
            });
            Check("unpooled-resource-keeps-real-create-and-destroy", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.Begin(0);
                NetworkProjectile first = p.State(1);
                Require(p.CreateRemoteProjectile(first), "first replica not created");
                Projectile orphan = first.projectile;
                // A resource the engine pool never saw: the fixture refuses the despawn,
                // so the product must fall back to the real Destroy rather than assume
                // reuse happened.
                SpawnManager.freshCreated.Remove(orphan);
                p.DestroyRemoteProjectile(1, true);
                Require(UnityEngine.Object.destroyed == 1 && !orphan.gameObject.activeInHierarchy
                    && SpawnManager.despawned.Count == 0,
                    "unpooled replica was not destroyed on retire");
                Require(orphan.despawns == 0, "unpooled path claimed a pool despawn event");
            });
            // ----------------------------------------------------------------
            // #323: the client replica must not let the native pool run a subclass Start
            // before the mod has written Owner/Shooter.  These four cases model
            // SpawnPool.Spawn's BroadcastMessage("OnSpawned") (decompiled/PathologicalGames/
            // SpawnPool.cs:230,246) and the native deferred-init contract of AIBulletBank
            // (decompiled/AIBulletBank.cs:327-333,341-352).
            // ----------------------------------------------------------------
            Check("deferred-init-criterion-caches-per-type", delegate {
                EtgMultiplayerPlugin p = Fresh();
                ResetCustomStartCache();
                Require(EtgMultiplayerPlugin.PrefabNeedsDeferredReplicaInit(p.robotechPrefab),
                    "custom-Start prefab was not deferred");
                Require(EtgMultiplayerPlugin.customStartTypeReflections == 1,
                    "first sighting did not query reflection exactly once");
                Require(EtgMultiplayerPlugin.PrefabNeedsDeferredReplicaInit(p.robotechPrefab),
                    "repeat call changed the verdict");
                Require(EtgMultiplayerPlugin.customStartTypeReflections == 1,
                    "repeat call queried reflection again (per-spawn reflection)");
                Require(!EtgMultiplayerPlugin.PrefabNeedsDeferredReplicaInit(p.prefab),
                    "plain Projectile was deferred");
                Require(!EtgMultiplayerPlugin.PrefabNeedsDeferredReplicaInit(null),
                    "null prefab was deferred");
                Require(EtgMultiplayerPlugin.customStartTypeReflections == 1,
                    "plain/null queries touched reflection");
                Projectile flagged = new Projectile();
                flagged.BulletScriptSettings.preventPooling = true;
                Require(EtgMultiplayerPlugin.PrefabNeedsDeferredReplicaInit(flagged),
                    "native preventPooling prefab was not deferred");
                Require(EtgMultiplayerPlugin.customStartTypeReflections == 1,
                    "preventPooling short-circuit still queried reflection");
            });
            Check("prevent-pooling-prefab-defers-with-plain-start", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.prefab.BulletScriptSettings.preventPooling = true;
                SpawnManager.broadcastOnPoolBorrow = true;
                p.Begin();
                NetworkProjectile state = p.State(1);
                Require(p.CreateRemoteProjectile(state), "preventPooling replica not created");
                Require(SpawnManager.lastIgnoresPools && SpawnManager.unpooledCreated.Count == 1
                    && SpawnManager.freshCreated.Count == 0,
                    "preventPooling prefab was still borrowed from the pool");
                Require(SpawnManager.broadcastExceptions == 0 && state.projectile.starts == 1,
                    "preventPooling replica was initialised by a pool broadcast");
            });
            Check("custom-start-prefab-defers-native-init", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.robotechTemplate = true;
                SpawnManager.broadcastOnPoolBorrow = true;
                p.Begin();
                NetworkProjectile state = p.State(1);
                Require(p.CreateRemoteProjectile(state), "robotech replica not created");
                RobotechProjectile robotech = state.projectile as RobotechProjectile;
                Require(robotech != null, "replica lost the prefab runtime type");
                // The defect itself first: the pool broadcast must never run the subclass Start
                // before the owner is written (this is the 11x NullReferenceException).
                Require(SpawnManager.broadcastExceptions == 0,
                    "the pool broadcast ran RobotechProjectile.Start with a null owner");
                Require(SpawnManager.lastIgnoresPools && SpawnManager.unpooledCreated.Count == 1
                    && SpawnManager.freshCreated.Count == 0,
                    "custom-Start prefab was borrowed from the pool");
                Require(robotech.starts == 1 && robotech.ownerDereferences == 0,
                    "native initialisation did not run exactly once with the owner in place");
                Require(ReferenceEquals(robotech.Owner, p.enemyStates[1].actor)
                    && ReferenceEquals(robotech.Shooter, p.enemyStates[1].actor.specRigidbody),
                    "replica owner links were not written before Start");
                Require(!robotech.initialOverrideTargetPoint.HasValue,
                    "a live owner was overridden by the ownerless seed");
            });
            Check("ownerless-custom-start-replica-seeds-target-point", delegate {
                EtgMultiplayerPlugin p = Fresh();
                p.enemyStates.Clear();
                p.robotechTemplate = true;
                SpawnManager.broadcastOnPoolBorrow = true;
                p.Begin();
                NetworkProjectile state = p.State(1);
                Require(p.CreateRemoteProjectile(state), "ownerless robotech replica not created");
                RobotechProjectile robotech = state.projectile as RobotechProjectile;
                Require(robotech != null && robotech.Owner == null, "ownerless replica kept an owner");
                Require(SpawnManager.broadcastExceptions == 0,
                    "the pool broadcast ran RobotechProjectile.Start with a null owner");
                Require(robotech.initialOverrideTargetPoint.HasValue,
                    "ownerless replica got no initialOverrideTargetPoint");
                Vector2 seeded = robotech.initialOverrideTargetPoint.Value;
                // spawn position = state.position = (1,0); angle 0 -> +10 along +x
                // (decompiled/SpawnProjModifier.cs:307).
                Require(Math.Abs(seeded.x - 11f) < .001f && Math.Abs(seeded.y) < .001f,
                    "seeded target point is not spawn + 10 along the spawn angle");
                Require(SpawnManager.broadcastExceptions == 0 && robotech.starts == 1
                    && robotech.ownerDereferences == 0,
                    "ownerless Start still dereferenced a null owner");
            });
            Check("plain-projectile-still-borrows-pool", delegate {
                EtgMultiplayerPlugin p = Fresh();
                SpawnManager.broadcastOnPoolBorrow = true;
                p.Begin(0);
                NetworkProjectile first = p.State(1);
                Require(p.CreateRemoteProjectile(first), "plain replica not created");
                Projectile pooled = first.projectile;
                Require(!SpawnManager.lastIgnoresPools && SpawnManager.freshCreated.Count == 1
                    && SpawnManager.unpooledCreated.Count == 0,
                    "plain Projectile stopped borrowing the engine pool (#25 regression)");
                Require(SpawnManager.broadcastExceptions == 0 && pooled.starts == 1,
                    "plain replica lost its first native Start");
                p.DestroyRemoteProjectile(1, true);
                Require(SpawnManager.despawned.Count == 1 && ReferenceEquals(SpawnManager.despawned[0], pooled),
                    "plain replica was not parked in the pool");
                p.Begin(1);
                Require(p.CreateRemoteProjectile(p.State(2)), "second plain replica not created");
                Require(ReferenceEquals(p.remoteProjectiles[2].projectile, pooled)
                    && SpawnManager.freshCreated.Count == 1 && !SpawnManager.lastIgnoresPools,
                    "plain replica did not reuse the pooled object");
                Require(pooled.starts == 2 && SpawnManager.broadcastExceptions == 0,
                    "pooled reuse did not re-run the native Start exactly once");
            });
            Console.WriteLine("PROJECTILE_CREATION checks=" + checks + " failures=" + failures);
            return checks == 0 || failures != 0 ? 1 : 0;
        }
    }
}
