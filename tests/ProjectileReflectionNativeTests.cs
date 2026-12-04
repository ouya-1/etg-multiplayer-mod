using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public partial struct Vector2
    {
        public static Vector2 Lerp(Vector2 from, Vector2 to, float amount) { return from + (to - from) * Math.Max(0f, Math.Min(1f, amount)); }
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 one { get { return new Vector2(1f, 1f); } }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
        public static Vector2 operator /(Vector2 a, float b) { return new Vector2(a.x / b, a.y / b); }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 ClampMagnitude(Vector2 value, float maximum)
        { return value.magnitude > maximum && value.magnitude > 0 ? value * (maximum / value.magnitude) : value; }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
    }
    public sealed class GameObject { public bool activeInHierarchy = true; }
    public struct Quaternion
    {
        public float z;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public sealed class Transform
    {
        public Vector3 position, eulerAngles;
        public Quaternion rotation { set { eulerAngles.z = value.z; } }
    }
    public static class Time { public static float unscaledTime = 10f, timeScale = 1f, unscaledDeltaTime = 0.05f; public static int frameCount; }
    public static partial class Mathf
    {
        public static float Abs(float value) { return Math.Abs(value); }
        public static float DeltaAngle(float from, float to) { float delta = (to - from) % 360f; return delta > 180f ? delta - 360f : delta < -180f ? delta + 360f : delta; }
        public static int Clamp(int x, int a, int b) { return Math.Max(a, Math.Min(b, x)); }
        public static float Clamp(float x, float a, float b) { return Math.Max(a, Math.Min(b, x)); }
        public static float Repeat(float value, float length) { return value - (float)Math.Floor(value / length) * length; }
    }
    public static class Object
    {
        public static void Destroy(GameObject obj) { obj.activeInHierarchy = false; }
    }
}
public static class BraveTime { public static float DeltaTime = 1f / 60f; }
public static class DrawSmoothing
{
    public static void Clear(Projectile projectile) { }
    public static void Corrected(Projectile projectile, Vector2 expected, Vector2 target) { }
}
public sealed class BulletScriptSource { public void Initialize() { } public void Update() { } public void OnDestroy() { } }
public sealed class ExplosiveModifier { public void Explode(Vector2 normal) { } }
public class GameActor
{
    public readonly SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public readonly Transform transform = new Transform();
}
public struct Position { public float UnitX, UnitY; }
public enum ColliderType { HitBox }
public sealed partial class PlayerController : GameActor
{
    // Legacy helper for the compatibility profile, not the shipped two-argument API.
    public static int CustomPostProcessCalls;
    public void CustomPostProcessProjectile(Projectile projectile) { CustomPostProcessCalls++; }
}
public sealed partial class AIActor : GameActor { }
public sealed class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public sealed class AIShooter { public Action<Projectile> PostProcessProjectile; }
public sealed partial class SpeculativeRigidbody
{
    public Position m_position;
    public Position Position { get { return m_position; } }
    public Vector2 UnitCenter;
    public void UpdateColliderPositions() { UnitCenter = new Vector2(m_position.UnitX, m_position.UnitY); }
    public Vector2 GetUnitCenter(ColliderType type) { return UnitCenter; }
    public readonly HashSet<SpeculativeRigidbody> exceptions = new HashSet<SpeculativeRigidbody>();
    public void DeregisterSpecificCollisionException(SpeculativeRigidbody body) { exceptions.Remove(body); }
    public void RegisterSpecificCollisionException(SpeculativeRigidbody body) { exceptions.Add(body); }
    public bool enabled = true;
    public Vector2 Velocity = new Vector2(10f, 0f);
    public int reinitialized;
    // The shipped collision handler reads the projectile off the rigidbody it
    // was handed, so the stand-in keeps that same link.
    public Projectile projectile;
    // The shipped rigidbody is a Component, so the entry reaches the
// projectile through GetComponent exactly as it does in the game.
        public T GetComponent<T>() where T : class
        {
            if (typeof(T) == typeof(Projectile)) return projectile as T;
            return null;
        }
        public void Reinitialize() { reinitialized++; }
}
public sealed class ProjectileData { public float damage = 1f; }
[Flags] public enum CoreDamageTypes { None = 0, Poison = 1 }
public sealed partial class Sprite
{
    public Vector3 scale = Vector3.one;
    public int spriteId;
    public bool FlipX, FlipY;
    public SpriteCollection Collection = new SpriteCollection();
}
public sealed class SpriteCollection { public object[] spriteDefinitions = new object[16]; }
public sealed class tk2dSpriteAnimator
{
    public float OverrideTimeScale = -1f;
    // The shipped no-argument guard query, on the stand-in the product's guard
    // adaptation matches by declaring type.
    public bool invulnerable;
    public bool QueryInvulnerabilityFrame() { return invulnerable; }
}
public sealed class CustomTrailRenderer
{
    public float lifeTime;
    public bool emit;
}
public sealed class ProjectileTrailRendererController
{
    internal bool isStopping;
    public CustomTrailRenderer customTrailRenderer;
}
public sealed partial class Projectile
{
    public readonly GameObject gameObject = new GameObject();
    public readonly Transform transform = new Transform();
    public readonly ProjectileData baseData = new ProjectileData();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public Sprite sprite = new Sprite();
    public ProjectileTrailRendererController TrailRendererController;
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public AgunimReflectProjectile[] agunimComponents = new AgunimReflectProjectile[0];
    public int getComponentsCalls;
    public T[] GetComponents<T>() where T : class
    {
        getComponentsCalls++;
        return typeof(T) == typeof(AgunimReflectProjectile) ? (T[])(object)agunimComponents : new T[0];
    }
    public T GetComponent<T>() where T : class
    {
        return typeof(T) == typeof(AgunimReflectProjectile) && agunimComponents != null && agunimComponents.Length > 0
            ? agunimComponents[0] as T : null;
    }
    private GameActor owner;
    public GameActor Owner
    {
        get { return owner; }
        set { owner = value; EtgMultiplayer.EtgMultiplayerPlugin.ShadowProjectileOwnerSet(this, value); }
    }
    public SpeculativeRigidbody Shooter;
    public bool allowSelfShooting = true;
    public int bulletScriptRemovals;
    public void RemoveBulletScriptControl() { bulletScriptRemovals++; }
    public void SetNewShooter(SpeculativeRigidbody shooter)
    {
        specRigidbody.DeregisterSpecificCollisionException(Shooter);
        if (!allowSelfShooting) specRigidbody.RegisterSpecificCollisionException(shooter);
        Shooter = shooter;
    }
    public CoreDamageTypes damageTypes;
    public bool enabled = true, collidesWithPlayer = true, collidesWithEnemies, collidesWithProjectiles;
    public bool IsBlackBullet;
    public bool IsReflectedBySword { get; set; }
    // The shipped Projectile exposes the id of the sword slash that last reflected
    // it as an Int32 property with a real get_/set_ accessor pair and no backing
    // field of the same name. A plain field would let the stand-in compile while
    // proving nothing about a transpiler that has to see the setter call, so the
    // stand-in carries the property -- and the private backing field keeps the name
    // different, exactly like the shipped type.
    private int lastReflectedSlashId;
    public int LastReflectedSlashId
    {
        get { return lastReflectedSlashId; }
        set { lastReflectedSlashId = value; }
    }
    public float AdditionalScaleMultiplier = 1f;
    private float speed = 10f;
    private Vector2 lastVelocity = new Vector2(10f, 0f);
    public Action onMotionWrite;
    public float Speed
    {
        get { return speed; }
        set { if (onMotionWrite != null) onMotionWrite(); speed = value; }
    }
    public Vector2 LastVelocity
    {
        get { return lastVelocity; }
        set { if (onMotionWrite != null) onMotionWrite(); lastVelocity = value; }
    }
    private Vector2 direction = new Vector2(1f, 0f);
    public Action onDirectionRead;
    public Vector2 Direction
    {
        get { Action read = onDirectionRead; onDirectionRead = null; if (read != null) read(); return direction; }
        set { if (onMotionWrite != null) onMotionWrite(); direction = value; }
    }
    public Action<Projectile> OnDestruction, reflected;
    public Action spawnInitializing;
    public int calls, updates, spawned, spawnInitializations, despawned;
    public bool receivedRetarget;
    public float receivedMinimum, receivedScale, receivedDamage, receivedSpread;
    public int collisionMaskUpdates;
    public bool maskHitsPlayers, maskHitsEnemies;
    public void UpdateCollisionMask()
    {
        collisionMaskUpdates++;
        maskHitsPlayers = collidesWithPlayer;
        maskHitsEnemies = collidesWithEnemies;
    }
    public void BecomeBlackBullet() { IsBlackBullet = true; }
    public void ReturnFromBlackBullet() { IsBlackBullet = false; }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { updates++; }
    // Model only the native enabled gate, not Projectile.Start or pool initialization.
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnSpawned()
    {
        spawned++;
        if (enabled) {
            spawnInitializations++;
            if (spawnInitializing != null) spawnInitializing();
            specRigidbody.enabled = true;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void OnDespawned() { despawned++; }
    public void Die() { if (OnDestruction != null) OnDestruction(this); gameObject.activeInHierarchy = false; }
#if !SWORD_ENTRY
    public void DieInAir(bool suppressInAirEffects, bool allowActorSpawns, bool allowProjectileSpawns, bool killedEarly) { Die(); }
    public void HandleDestruction() { Die(); }
    public void HandleHitEffectsTileMap() { }
    public void HandleHitEffectsEnemy() { }
    public void HandleHitEffectsObject() { }
    public void OnDestroy() { }
#endif
}
public partial class PassiveReflectItem
{
    // Deliberately assigned post-state, not a copy of the game's reflection implementation.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void ReflectBullet(Projectile p, bool retargetReflectedBullet, GameActor newOwner,
        float minReflectedBulletSpeed, float scaleModifier = 1f, float damageModifier = 1f, float spread = 0f)
    {
        p.calls++;
        p.receivedRetarget = retargetReflectedBullet;
        p.receivedMinimum = minReflectedBulletSpeed; p.receivedScale = scaleModifier;
        p.receivedDamage = damageModifier; p.receivedSpread = spread;
        p.Owner = newOwner; p.Shooter = newOwner.specRigidbody;
        p.Direction = new Vector2(-1f, 0f); p.Speed = 25f;
        p.specRigidbody.Velocity = new Vector2(-25f, 0f);
        p.baseData.damage = 90f; p.damageTypes = CoreDamageTypes.Poison;
        p.sprite.scale = new Vector3(2f, 2f, 1f); p.sprite.spriteId = 3;
        p.AdditionalScaleMultiplier = 2f; p.transform.eulerAngles = new Vector3(0f, 0f, 180f);
        p.collidesWithPlayer = newOwner is AIActor; p.collidesWithEnemies = !p.collidesWithPlayer;
        if (p.reflected != null) p.reflected(p);
    }
}
public sealed class AIBulletBank
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    // 形参名要与产品 postfix 的命名注入一致（Harmony 按名字绑定 "bulletName"；#248 F13 a2）。
    public GameObject CreateProjectileFromBank(Vector2 a, float b, string bulletName, string d, bool e, bool f, bool g)
    { return new GameObject(); }
    public void BulletSpawnedHandler(object bullet) { }
}
public partial class Gun
{
    public void ShootSingleProjectile() { }
    public void BeginFiringBeam() { }
}
public sealed class CartTurretController
{
    [MethodImpl(MethodImplOptions.NoInlining)] public void Update() { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte RoomChallengeProjectileKind = 16;
        private readonly Dictionary<Projectile, object> firedShotSources = new Dictionary<Projectile, object>();
        private readonly Dictionary<BulletScriptSource, object> enemyScriptOwners = new Dictionary<BulletScriptSource, object>();
        private readonly HashSet<int> meduziBankCaptureLogs = new HashSet<int>();
        private sealed class GunSoulFrame { public int phase; }
        private sealed class GunSoulPlan { public bool worldStarted; public GunSoulFrame frame = new GunSoulFrame(); }
        private GunSoulPlan gunSoulReset;
        private void InstallProjectileDestroyAudioHooks(Harmony harmony) { }
        private void InstallMeleeBlankHooks(Harmony harmony) { }
        private void InstallNativeCombatOwnerHooks(Harmony harmony) { }
        private void InstallMeduziProjectileHooks(Harmony harmony) { }
        private static void ForgetShadowProjectile(Projectile projectile) { }
        private void ClearProjectileDestroyAudio() { }
        private void ClearRemoteProjectilePresentation() { }
        private void ClearMeduziProjectileVisuals() { }
        private void RetireMeduziArc(uint id, Projectile projectile) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void ApplyMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void CaptureMeduziProjectileVisual(uint id, Projectile projectile) { }
        private void TickMeduziProjectileVisuals() { }
        private void TickRemoteProjectilePresentation(Projectile projectile, float delta) { }
        private void StopRemoteProjectilePresentation(Projectile projectile, bool terminal, byte effects, bool nativeDestruction = false) { }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte effects) { }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool terminal) { }
        private static EtgMultiplayerPlugin Instance;
        private bool hosting = true, IsClient, sessionStarted = true;
        private uint sessionEpoch = 1, binding = 7;
        private int hostFloorCounter = 1, myFloor;
        private byte mySlot;
        private sealed class EnemyState { public AIActor actor; public int floor; }
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private Guid wireSessionId = new Guid("10000000-0000-0000-0000-000000000001");
        private Guid incarnation = new Guid("20000000-0000-0000-0000-000000000002");
        private Guid branch = new Guid("30000000-0000-0000-0000-000000000003");
        private const uint Magic = 0x4D475445;
        private const byte MsgProjectileRemove = 0x31;
        private bool allowCapture = true;
        private GameActor ownerAtCapture;
        private readonly List<string> log = new List<string>();
        private readonly List<byte[]> removedPackets = new List<byte[]>();
        private readonly List<uint> published = new List<uint>();
        private readonly Dictionary<AIShooter, Action<Projectile>> projectileShooterHooks =
            new Dictionary<AIShooter, Action<Projectile>>();
        private readonly HashSet<Projectile> watchedProjectiles = new HashSet<Projectile>();
        private sealed class ShadowPeerRig { public PlayerController pc; }
        private readonly Dictionary<int, ShadowPeerRig> shadowPeers = new Dictionary<int, ShadowPeerRig>();
        private static readonly HashSet<PlayerController> shadowPlayerSet = new HashSet<PlayerController>();
        private static int shadowActionDepth;
        private static void NeutralizeShadowProjectile(Projectile projectile) { projectile.baseData.damage = 0f; }
        private HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly HashSet<uint> localProjectileContacts = new HashSet<uint>();
        private readonly Dictionary<uint, object> pendingProjectileContacts = new Dictionary<uint, object>();
        private readonly Dictionary<int, object> enemyBulletTemplates = new Dictionary<int, object>();
        private readonly Dictionary<int, object> enemyBulletTemplateUse = new Dictionary<int, object>();
        private readonly Dictionary<int, object> descriptorCatalog = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ownerResourceKeys = new Dictionary<int, object>();
        private readonly Dictionary<int, object> trapBulletTemplates = new Dictionary<int, object>();
        private readonly Dictionary<int, object> trapAuthorityLogLast = new Dictionary<int, object>();
        private uint descriptorCatalogFingerprint;
        private object catalogAssembly;
        private int ownerResourceIndexSize, trapBulletIndexEntries, trapAuthorityLogSuppressed;
        private int enemyBulletTemplateResources, enemyBulletTemplateLiveRefs, enemyBulletTemplatePendingRefs;
        private float trapBulletIndexNextScanAt, trapAuthoritySeenAt, projectileSendTimer;
        private readonly Dictionary<int, object> cartTurretAimLogAt = new Dictionary<int, object>();
        private static int checks, failures, otherPrefixes, otherPostfixes;
        public static void OtherReflectionPrefix() { otherPrefixes++; }
        public static void OtherReflectionPostfix() { otherPostfixes++; }
        public static bool OtherReflectionVeto() { return false; }
        public static void OtherReflectionFailingPostfix()
        { throw new InvalidOperationException("fixture-other-postfix"); }
        private uint LocalOriginBinding() { return binding; }
        private Guid EnsureLocalIncarnation() { return incarnation; }
        private Guid CurrentBranchId() { return branch; }
        private void LogBoth(string text) { log.Add(text); }
        private void CaptureEnemyProjectile(Projectile p)
        {
            ownerAtCapture = p.Owner;
            if (allowCapture && p.Owner is AIActor) RegisterHostProjectile(p, 42, 0, 0, 0, 0);
        }
        private bool BroadcastWorldPacket(byte[] bytes)
        {
            bytes = (byte[])bytes.Clone();
            if (bytes[4] == MsgProjectileRemove) removedPackets.Add(bytes);
            else
            {
                worldSnapshots.Add(bytes);
                for (int i = 0; i < bytes[6]; i++)
                    published.Add(BitConverter.ToUInt32(bytes, 12 + i * ProjectileRecordSize));
            }
            return true;
        }
        private void ForgetLocalPlayerShot(Projectile p, bool captureFinalPosition = true) { }
        private void ForgetReusedPlayerMeshes(Projectile p) { }
        private void QueueProjectileContact(uint id, bool killedEarly = false) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void RemoveMineFlayerTrailCapture(uint id) { }
        private void ClearMineFlayerTrailCaptures() { }
        private void ClearMineFlayerTrailStreams() { }
        private void ClearMineFlayerTrailSender() { }
        private void ClearPlayerShotState() { }
        private void ClearCatalogSendCursors() { }
        // #248 F13 (a2)：产品 InstallProjectileHooks 用 typeof(...).GetMethod("<name>") 安装这些钩子，
        // 名字必须唯一且签名与产品当前一致，否则 GetMethod 抛 AmbiguousMatch/null（Hook 安装即失败）。
        public static void CartTurretUpdatePostfix(CartTurretController __instance) { }
        public static void EnemyBankProjectileCreated(AIBulletBank __instance, string bulletName, GameObject __result) { }
        public static void MeduziBulletSpawned() { }
        public static void EnemyBulletScriptInitializing() { }
        public static void EnemyBulletScriptDestroyed() { }
        public static void ObserveRemoteProjectileAirDeath() { }
        public static void ObserveRemoteProjectileDestruction() { }
        public static void ObserveRemoteProjectileExplosion() { }
        public static void ObserveRemoteProjectileTileImpact() { }
        public static void ObserveRemoteProjectileEnemyImpact() { }
        public static void ObserveRemoteProjectileObjectImpact() { }
        public static IEnumerable<CodeInstruction> ObserveGunShotModule(IEnumerable<CodeInstruction> instructions) { return instructions; }
        public static void OnWatchedProjectileDestroying() { }
        public static void ProjectileTrapFirePrefix(out bool __state) { __state = false; }
        public static void ProjectileTrapFirePostfix(bool __state) { }
        public static void SpawnProjectileCapturePostfix(GameObject __0, GameObject __result) { }
        private static EtgMultiplayerPlugin Plugin()
        {
            Time.unscaledTime = 10f;
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            Instance = new EtgMultiplayerPlugin();
            return Instance;
        }
        private static Projectile Shot()
        {
            AIActor enemy = new AIActor();
            return new Projectile { Owner = enemy, Shooter = enemy.specRigidbody };
        }
        private static void Reflect(Projectile p, GameActor owner)
        { PassiveReflectItem.ReflectBullet(p, true, owner, 10f, 1.5f, 2f, 3f); }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
        private static void Case(string name, Action body)
        {
            checks++;
            try { body(); Console.WriteLine("PASS " + name); }
            catch (Exception e) { failures++; Console.WriteLine("FAIL " + name + ": " + e.Message); }
        }
        private static HostProjectileReflection Applied(EtgMultiplayerPlugin plugin, Projectile p)
        {
            HostProjectileReflection entry;
            Require(plugin.hostProjectileReflections.TryGetValue(p, out entry), "No host native-call binding.");
            Require(entry.authority.Phase == ProjectileReflectionPhase.Stable
                && entry.endpoint.ExecutionState == TxnState.Executed && entry.endpoint.CanSimulate,
                "Native call did not commit a simulatable result.");
            return entry;
        }
        private static Projectile RegisteredShot(EtgMultiplayerPlugin plugin, int enemyId)
        {
            Projectile p = Shot();
            plugin.enemyStates.Add(enemyId, new EnemyState { actor = (AIActor)p.Owner, floor = plugin.hostFloorCounter });
            return p;
        }
        private static ProjectileReflectionLease WithVersion(HostProjectileReflection entry, ulong version)
        {
            ProjectileReflectionLease lease = entry.authority.CurrentLease;
            return new ProjectileReflectionLease(lease.WireSession, lease.Branch, lease.AuthorityIncarnation,
                lease.Floor, lease.ProjectileId, version);
        }
        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        // The install-only diagnostic drives the real installer and then stops. It never
        // calls RunNativeHookTests, never reports business checks, and never touches Unity
        // or Wwise, so its only verdict is whether InstallProjectileHooks returned. It is
        // routed from inside the ordinary entry so the capture wrapper wraps it exactly
        // like a normal run.
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunNativeHookInstallOnly()
        {
            Harmony harmony = new Harmony("etgm.tests.projectile-reflection-install-only");
            try
            {
                Plugin().InstallProjectileHooks(harmony);
            }
            catch (Exception installFailure)
            {
                // The failure keeps travelling. The outer capture is what records the real
                // exception chain and its message, so swallowing it here would destroy
                // exactly the evidence this diagnostic exists to collect. No substitute
                // exception is created and nothing is reduced to a type name: the marker
                // is written first, then the original exception is rethrown unchanged.
                Console.WriteLine("REFLECTION_NATIVE_INSTALL_ONLY=FAIL INSTALLED=0"
                    + " DIAGNOSTIC=1 INSTALL_ONLY=1 CHECKS=0");
                Console.WriteLine("REFLECTION_NATIVE_INSTALL_ONLY_REASON="
                    + System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
                        installFailure.GetType().FullName ?? "unknown")));
                throw;
            }
            Console.WriteLine("REFLECTION_NATIVE_INSTALL_ONLY=PASS INSTALLED=1"
                + " DIAGNOSTIC=1 INSTALL_ONLY=1 CHECKS=0");
            return 0;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int RunNativeHookTests(bool retirementReview = false)
        {
            Harmony harmony = new Harmony("etgm.tests.projectile-reflection-native");
            Plugin().InstallProjectileHooks(harmony);
            try
            {
                Case("hook-is-installed-by-projectile-installer", delegate {
                    Patches patches = Harmony.GetPatchInfo(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"));
                    Require(patches != null && patches.Owners.Contains(harmony.Id), "Native reflection prefix missing.");
                });
                Case("standalone-native-call-unchanged", delegate {
                    Instance = null; Projectile p = Shot(); Reflect(p, new PlayerController());
                    Require(p.calls == 1, "Standalone body did not run once.");
                });
                Case("client-path-remains-explicitly-unintegrated", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); plugin.IsClient = true;
                    Projectile p = Shot(); Reflect(p, new PlayerController());
                    Require(p.calls == 1 && plugin.hostProjectileReflections.Count == 0, "Client behavior was silently replaced.");
                });
                Case("inactive-session-does-not-create-authority", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); plugin.sessionStarted = false;
                    Projectile p = Shot(); Reflect(p, new PlayerController());
                    Require(p.calls == 1 && plugin.hostProjectileReflections.Count == 0, "Inactive session acquired a lease.");
                });
                Case("unregistered-resource-keeps-native-path", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); plugin.allowCapture = false;
                    Projectile p = Shot(); Reflect(p, new PlayerController());
                    Require(p.calls == 1 && plugin.hostProjectileReflections.Count == 0, "Unknown world object was suppressed.");
                });
                Case("world-registration-precedes-owner-change", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); GameActor old = p.Owner;
                    Reflect(p, new PlayerController());
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(ReferenceEquals(plugin.ownerAtCapture, old) && entry.stopped.owner == old
                        && plugin.published.Count == 1 && p.calls == 1, "Capture followed native ownership mutation.");
                });
                Case("all-native-arguments-preserved", delegate {
                    Plugin(); Projectile p = Shot(); PlayerController owner = new PlayerController();
                    Reflect(p, owner);
                    Require(p.Owner == owner && p.Shooter == owner.specRigidbody && p.receivedRetarget
                        && p.receivedMinimum == 10f && p.receivedScale == 1.5f
                        && p.receivedDamage == 2f && p.receivedSpread == 3f, "Native arguments changed.");
                });
                Case("stopped-state-captured-with-simulation-disabled", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool stopped = false;
                    plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                    p.onDirectionRead = delegate {
                        HostProjectileReflection entry = plugin.hostProjectileReflections[p];
                        stopped = !p.enabled && !p.specRigidbody.enabled && !entry.endpoint.CanSimulate
                            && !NetworkProjectileUpdate(p);
                    };
                    Reflect(p, new PlayerController());
                    Require(stopped && p.enabled && p.specRigidbody.enabled && p.calls == 1,
                        "Stop/capture/grant did not bracket the native body.");
                });
                Case("native-result-includes-reflected-callback", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    p.reflected = delegate(Projectile shot) { shot.baseData.damage += 7f; shot.Speed += 2f; };
                    Reflect(p, new PlayerController());
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(entry.applied.damage == 97f && entry.applied.speed == 27f
                        && entry.applied.spriteId == 3 && entry.applied.enemyCollision
                        && !entry.applied.playerCollision && entry.stopped.damage == 1f,
                        "Result was sampled before the native callback.");
                });
                Case("caller-postprocessing-stays-synchronous", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); int ammo = 0;
                    Reflect(p, new PlayerController());
                    Require(p.calls == 1 && plugin.nativeReflectionApplied == 1, "Caller resumed before reflection.");
                    ammo++; p.transform.position.x += p.Direction.x * 0.5f; p.baseData.damage += 3f;
                    Require(ammo == 1 && p.transform.position.x == -0.5f && p.baseData.damage == 93f
                        && Applied(plugin, p).applied.damage == 90f, "Caller effects were duplicated or reordered.");
                });
                Case("other-harmony-hooks-run-once-per-native-call", delegate {
                    Harmony other = new Harmony("etgm.tests.projectile-reflection-observer");
                    otherPrefixes = otherPostfixes = 0;
                    try
                    {
                        other.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherReflectionPrefix")),
                            postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherReflectionPostfix")));
                        EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                        Reflect(p, new PlayerController());
                        Require(p.calls == 1 && otherPrefixes == 1 && otherPostfixes == 1
                            && plugin.nativeReflectionApplied == 1,
                            "The native bridge repeated another Harmony prefix or postfix.");
                    }
                    finally { other.UnpatchSelf(); }
                });
                Case("other-prefix-cancellation-is-preserved", delegate {
                    Harmony other = new Harmony("etgm.tests.projectile-reflection-veto");
                    try
                    {
                        other.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                            prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherReflectionVeto"))
                                { priority = Priority.First });
                        EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                        Reflect(p, new PlayerController());
                        Require(p.calls == 0 && plugin.hostProjectileReflections.Count == 0,
                            "A cancelled original call acquired native authority.");
                    }
                    finally { other.UnpatchSelf(); }
                });
                Case("other-postfix-failure-is-not-committed-or-suppressed", delegate {
                    Harmony other = new Harmony("etgm.tests.projectile-reflection-postfix-failure");
                    try
                    {
                        other.Patch(AccessTools.Method(typeof(PassiveReflectItem), "ReflectBullet"),
                            postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("OtherReflectionFailingPostfix")));
                        EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); bool propagated = false;
                        try { Reflect(p, new PlayerController()); }
                        catch (InvalidOperationException e) { propagated = e.Message == "fixture-other-postfix"; }
                        Require(propagated && p.calls == 1 && plugin.nativeReflectionApplied == 0
                            && plugin.hostProjectileReflections[p].endpoint.ExecutionState == TxnState.Indeterminate
                            && !p.enabled && !p.specRigidbody.enabled, "Another postfix failure was committed or suppressed.");
                    }
                    finally { other.UnpatchSelf(); }
                });
                Case("ai-return-keeps-the-actual-native-owner", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    Reflect(p, new PlayerController()); AIActor enemy = new AIActor(); Reflect(p, enemy);
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(p.calls == 2 && entry.applied.owner == enemy && entry.applied.shooter == enemy.specRigidbody
                        && entry.applied.playerCollision && !entry.applied.enemyCollision
                        && entry.authority.CurrentLease.Version == 3, "AI return was replaced by the host player.");
                });
                Case("multiple-reflections-keep-world-resource-identity", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    Reflect(p, new PlayerController()); uint id = plugin.hostProjectileIds[p];
                    for (int i = 0; i < 12; i++) Reflect(p, new PlayerController());
                    Require(p.calls == 13 && Applied(plugin, p).authority.CurrentLease.Version == 14
                        && plugin.hostProjectileIds[p] == id && plugin.hostProjectiles[id].owner == 42
                        && plugin.hostProjectiles.Count == 1, "Native owner overwrote the resource identity.");
                });
                Case("same-projectile-native-reentry-is-not-reexecuted", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    p.reflected = delegate(Projectile shot) {
                        if (shot.calls == 1) Reflect(shot, new AIActor());
                    };
                    Reflect(p, new PlayerController());
                    Require(p.calls == 1 && plugin.nativeReflectionReentryRejected == 1
                        && p.Owner is PlayerController && plugin.nativeReflectionApplied == 1, "Reentry ran a second native body.");
                });
                Case("different-projectile-native-reentry-remains-independent", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(), other = Shot();
                    p.reflected = delegate(Projectile shot) { Reflect(other, new PlayerController()); };
                    Reflect(p, new PlayerController());
                    Require(p.calls == 1 && other.calls == 1 && plugin.nativeReflectionApplied == 2
                        && Applied(plugin, p).id != Applied(plugin, other).id, "Nested independent reflection lost its permit.");
                });
                Case("native-partial-failure-is-not-retried", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    p.reflected = delegate(Projectile shot) { throw new InvalidOperationException("fixture-native-partial"); };
                    bool propagated = false;
                    try { Reflect(p, new PlayerController()); }
                    catch (InvalidOperationException e) { propagated = e.Message == "fixture-native-partial"; }
                    Reflect(p, new PlayerController()); p.Update();
                    HostProjectileReflection entry = plugin.hostProjectileReflections[p];
                    Require(propagated && p.calls == 1 && entry.endpoint.ExecutionState == TxnState.Indeterminate
                        && plugin.nativeReflectionApplied == 0 && !p.enabled && !p.specRigidbody.enabled
                        && p.updates == 0 && plugin.nativeReflectionIndeterminate == 1, "Partial native work was retried or allowed to simulate.");
                });
                Case("invalid-prestate-does-not-enter-native-body", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); p.Speed = float.NaN;
                    Reflect(p, new PlayerController());
                    Require(p.calls == 0 && plugin.nativeReflectionApplied == 0 && !NetworkProjectileUpdate(p),
                        "Invalid stopped state acquired native execution.");
                });
                Case("native-callback-destruction-does-not-resurrect", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    p.reflected = delegate(Projectile shot) { shot.Die(); };
                    Reflect(p, new PlayerController());
                    Require(p.calls == 1 && !p.gameObject.activeInHierarchy && plugin.hostProjectileReflections.Count == 0
                        && plugin.hostProjectiles.Count == 0 && plugin.removedPackets.Count == 1
                        && plugin.nativeReflectionApplied == 0, "Native terminal resurrected or falsely committed.");
                });
                Case("spawned-hook-retires-old-binding", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); Reflect(p, new PlayerController());
                    HostProjectileReflection old = Applied(plugin, p); p.OnSpawned();
                    Require(!old.endpoint.CanSimulate && old.authority.Phase == ProjectileReflectionPhase.Retired
                        && plugin.hostProjectileReflections.Count == 0 && plugin.hostProjectiles.Count == 0,
                        "Pool spawn kept the old binding.");
                    p.Owner = new AIActor(); Reflect(p, new PlayerController());
                    Require(Applied(plugin, p).id != old.id && p.calls == 2, "Pool reuse kept the old world id.");
                });
                Case("despawned-hook-retires-old-binding", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); Reflect(p, new PlayerController()); p.OnDespawned();
                    Require(plugin.hostProjectileReflections.Count == 0 && plugin.hostProjectiles.Count == 0
                        && p.despawned == 1, "Pool despawn missed retirement.");
                });
                Case("world-removal-retires-native-authority", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); Reflect(p, new PlayerController());
                    HostProjectileReflection old = Applied(plugin, p); plugin.RemoveHostProjectile(old.id);
                    Require(!old.endpoint.CanSimulate && plugin.hostProjectileReflections.Count == 0
                        && plugin.removedPackets.Count == 1, "World terminal left native authority alive.");
                });
                Case("world-clear-retires-native-authority", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); Reflect(p, new PlayerController());
                    HostProjectileReflection old = Applied(plugin, p); plugin.ClearProjectileState();
                    Require(!old.endpoint.CanSimulate && plugin.hostProjectileReflections.Count == 0
                        && plugin.hostProjectiles.Count == 0, "World clear left a native-call lease.");
                });
                foreach (string changed in new string[] { "epoch", "floor", "binding", "session", "role", "branch", "incarnation" })
                {
                    string field = changed;
                    Case("scope-change-during-native-" + field, delegate {
                        EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                        p.reflected = delegate(Projectile shot) {
                            if (field == "epoch") plugin.sessionEpoch++;
                            if (field == "floor") plugin.hostFloorCounter++;
                            if (field == "binding") plugin.binding++;
                            if (field == "session") plugin.wireSessionId = Guid.NewGuid();
                            if (field == "role") plugin.IsClient = true;
                            if (field == "branch") plugin.branch = Guid.NewGuid();
                            if (field == "incarnation") plugin.incarnation = Guid.NewGuid();
                        };
                        Reflect(p, new PlayerController());
                        Require(p.calls == 1 && plugin.nativeReflectionApplied == 0
                            && !plugin.hostProjectileReflections[p].endpoint.CanSimulate
                            && !NetworkProjectileUpdate(p) && !p.specRigidbody.enabled && !p.enabled,
                            "Stale native callback committed or kept its rigidbody simulating.");
                    });
                }
                Case("clear-during-stop-prevents-native-application", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot();
                    plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                    p.onDirectionRead = plugin.ClearProjectileState;
                    Reflect(p, new PlayerController());
                    Require(p.calls == 0 && plugin.hostProjectileReflections.Count == 0
                        && plugin.nativeReflectionApplied == 0, "Revoked stopped snapshot reached native code.");
                });
                Case("reuse-inside-native-does-not-quarantine-new-birth", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); uint newId = 0;
                    p.reflected = delegate(Projectile shot) {
                        shot.OnSpawned(); shot.Owner = new AIActor();
                        plugin.RegisterHostProjectile(shot, 51, 0, 0, 0, 0);
                        newId = plugin.hostProjectileIds[shot];
                    };
                    Reflect(p, new PlayerController());
                    Require(p.calls == 1 && p.enabled && p.specRigidbody.enabled && newId > 1
                        && plugin.hostProjectiles[newId].owner == 51 && plugin.hostProjectileReflections.Count == 0,
                        "Old completion disabled the pooled birth.");
                });
                Case("normal-world-update-still-runs", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); p.Update();
                    Reflect(p, new PlayerController()); p.Update();
                    Require(p.updates == 2 && Applied(plugin, p).endpoint.CanSimulate, "Committed host simulation stayed blocked.");
                });
                Case("portable-stop-keeps-enemy-zero-distinct-from-none", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(ProjectileReflectionObservationCodec.TryReadObservation(entry.stopped.encoded,
                        WithVersion(entry, 1), out frame), "Stopped observation was not portable.");
                    Require(frame.Owner.Kind == ProjectileReflectionActorKind.Enemy && frame.Owner.EnemyId == 0
                        && frame.Shooter.Equals(frame.Owner) && frame.Damage == 1f
                        && entry.stopped.hash == ProjectileReflectionObservationCodec.Hash(entry.stopped.encoded),
                        "Enemy zero or canonical stopped hash was lost.");
                });
                Case("portable-invocation-binds-current-player-and-arguments", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionInvocation invocation;
                    Require(ProjectileReflectionObservationCodec.TryReadInvocation(entry.invocation,
                        WithVersion(entry, 1), out invocation), "Invocation was not portable.");
                    Require(invocation.NewOwner.Kind == ProjectileReflectionActorKind.Player
                        && invocation.NewOwner.Player.Equals(entry.local) && invocation.Retarget
                        && invocation.MinimumSpeed == 10f && invocation.Scale == 1.5f
                        && invocation.Damage == 2f && invocation.Spread == 3f,
                        "Invocation changed player identity or native arguments.");
                });
                Case("portable-applied-observation-includes-native-callback", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    p.reflected = delegate(Projectile shot) {
                        shot.baseData.damage += 7f; shot.Speed += 2f; shot.LastVelocity = new Vector2(-27f, 2f);
                        shot.collidesWithProjectiles = true; shot.IsBlackBullet = true;
                    };
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(ProjectileReflectionObservationCodec.TryReadObservation(entry.applied.encoded,
                        WithVersion(entry, 2), out frame), "Applied observation was not portable.");
                    Require(frame.Owner.Player.Equals(entry.local) && frame.Shooter.Equals(frame.Owner)
                        && frame.Damage == 97f && frame.Speed == 27f && frame.VelocityX == -25f
                        && frame.DirectionX == -1f && frame.LastVelocityX == -27f && frame.LastVelocityY == 2f
                        && frame.DamageTypes == (int)CoreDamageTypes.Poison && frame.Angle == 180f
                        && frame.AdditionalScale == 2f && frame.ScaleX == 2f && frame.SpriteId == 3
                        && frame.EnemyCollision && !frame.PlayerCollision && frame.ProjectileCollision && frame.Black
                        && entry.applied.hash == ProjectileReflectionObservationCodec.Hash(entry.applied.encoded),
                        "Portable result omitted native callback state or retained a reference hash.");
                });
                Case("portable-replicas-ignore-process-reference-identity", delegate {
                    EtgMultiplayerPlugin a = Plugin(); Projectile pa = RegisteredShot(a, 0);
                    Reflect(pa, GameManager.Instance.PrimaryPlayer); HostProjectileReflection ea = Applied(a, pa);
                    EtgMultiplayerPlugin b = Plugin(); Projectile pb = RegisteredShot(b, 0);
                    Reflect(pb, GameManager.Instance.PrimaryPlayer); HostProjectileReflection eb = Applied(b, pb);
                    Require(!ReferenceEquals(ea.applied.owner, eb.applied.owner)
                        && !ReferenceEquals(ea.stopped.owner, eb.stopped.owner)
                        && SameBytes(ea.invocation, eb.invocation) && SameBytes(ea.stopped.encoded, eb.stopped.encoded)
                        && SameBytes(ea.applied.encoded, eb.applied.encoded)
                        && ea.stopped.hash == eb.stopped.hash && ea.applied.hash == eb.applied.hash,
                        "Equivalent identities depended on native object addresses.");
                });
                Case("portable-ai-return-keeps-resource-and-owner-separate", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    AIActor enemy = (AIActor)p.Owner;
                    Reflect(p, GameManager.Instance.PrimaryPlayer); Reflect(p, enemy);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(ProjectileReflectionObservationCodec.TryReadObservation(entry.applied.encoded,
                        WithVersion(entry, 3), out frame) && frame.Owner.Kind == ProjectileReflectionActorKind.Enemy
                        && frame.Owner.EnemyId == 0 && frame.Shooter.Equals(frame.Owner)
                        && plugin.hostProjectiles[entry.id].owner == 42,
                        "Native return identity was confused with the world resource descriptor.");
                });
                Case("portable-owner-and-shooter-can-name-different-actors", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    AIActor enemy = (AIActor)p.Owner;
                    p.reflected = delegate(Projectile shot) { shot.Shooter = enemy.specRigidbody; };
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(ProjectileReflectionObservationCodec.TryReadObservation(entry.applied.encoded,
                        WithVersion(entry, 2), out frame) && frame.Owner.Kind == ProjectileReflectionActorKind.Player
                        && frame.Shooter.Kind == ProjectileReflectionActorKind.Enemy && frame.Shooter.EnemyId == 0,
                        "Shooter was replaced by the owner instead of resolving its actual body.");
                });
                Case("portable-none-requires-actual-null-references", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = Shot(); p.Owner = null; p.Shooter = null;
                    plugin.RegisterHostProjectile(p, 42, 0, 0, 0, 0);
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(ProjectileReflectionObservationCodec.TryReadObservation(entry.stopped.encoded,
                        WithVersion(entry, 1), out frame) && frame.Owner.Kind == ProjectileReflectionActorKind.None
                        && frame.Shooter.Kind == ProjectileReflectionActorKind.None, "Null references were not explicit.");
                });
                Case("unknown-player-is-not-exported-as-the-local-player", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    Reflect(p, new PlayerController());
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(entry.invocation == null && entry.applied.encoded == null
                        && entry.stopped.encoded != null && p.calls == 1,
                        "An unknown player was impersonated or the native path was suppressed.");
                });
                Case("unknown-shooter-is-not-exported-as-none", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    p.reflected = delegate(Projectile shot) { shot.Shooter = new SpeculativeRigidbody(); };
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(entry.invocation != null && entry.applied.encoded == null && entry.applied.hash != 0,
                        "Unknown shooter received a portable identity.");
                });
                Case("stale-floor-enemy-is-not-exported", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    plugin.enemyStates[0].floor--;
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(entry.stopped.encoded == null && entry.applied.encoded != null,
                        "Previous-floor enemy identity leaked into the current lease.");
                });
                Case("unknown-invocation-clears-the-previous-export", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    Require(Applied(plugin, p).invocation != null, "Known invocation was missing.");
                    Reflect(p, new GameActor());
                    HostProjectileReflection entry = Applied(plugin, p);
                    Require(entry.invocation == null && entry.applied.encoded == null && p.calls == 2,
                        "A previous export was reused for an unknown native owner.");
                });
                Case("portable-observation-rejects-another-lease-version", delegate {
                    EtgMultiplayerPlugin plugin = Plugin(); Projectile p = RegisteredShot(plugin, 0);
                    Reflect(p, GameManager.Instance.PrimaryPlayer);
                    HostProjectileReflection entry = Applied(plugin, p);
                    ProjectileReflectionObservation frame;
                    Require(!ProjectileReflectionObservationCodec.TryReadObservation(entry.stopped.encoded,
                        WithVersion(entry, 2), out frame) && frame == null,
                        "Stopped observation was accepted as the applied version.");
                });
                RunNativeCallerTests(harmony);
                RunAgunimStateTests();
                RunReflectionQuarantineTests();
                RunReflectionReplicaTests();
                RunReflectionLeaseDiscoveryTests();
                if (retirementReview) RunRetirementReviewTests();
            }
            finally
            {
                try
                {
                    // The finalizer depends on the prefix's __state local.
                    foreach (MethodBase method in new List<MethodBase>(Harmony.GetAllPatchedMethods()))
                        harmony.Unpatch(method, HarmonyPatchType.Finalizer, harmony.Id);
                    harmony.UnpatchSelf();
                }
                catch (Exception e)
                {
                    Console.WriteLine("UNPATCH_ERROR_TYPE=" + e.GetType().FullName);
                    Console.WriteLine("UNPATCH_ERROR_MESSAGE=" + e.Message);
                    if (e.InnerException != null)
                    {
                        Console.WriteLine("UNPATCH_INNER_TYPE=" + e.InnerException.GetType().FullName);
                        Console.WriteLine("UNPATCH_INNER_MESSAGE=" + e.InnerException.Message);
                    }
                    throw;
                }
                Instance = null;
            }
            Case("fixture-removes-all-owned-patches", delegate {
                foreach (MethodBase method in Harmony.GetAllPatchedMethods())
                {
                    Patches patches = Harmony.GetPatchInfo(method);
                    Require(patches == null || !patches.Owners.Contains(harmony.Id),
                        "A fixture-owned patch remained installed after cleanup.");
                }
            });
            Console.WriteLine("REFLECTION_NATIVE_CHECKS=" + checks + " FAIL=" + failures
                + " HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class ReflectionNativeTestEntry
{
    public static int Main(string[] args)
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e) {
            string path = Path.Combine(args[0], new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(path) ? Assembly.LoadFrom(path) : null;
        };
#if REFLECTION_PARENT_SHAPES
        if (args.Length != 3 || args[1] != "parent-shapes")
            throw new InvalidOperationException("The parent-shape profile cannot run a compatibility suite.");
        return EtgMultiplayer.EtgMultiplayerPlugin.RunParentShapeReview(args[2]);
#else
        if (args.Length > 1 && args[1] == "install-only")
        {
            // Routed before the suite entry on purpose: the diagnostic must be unable to
            // fall through into RunNativeHookTests.
            return EtgMultiplayer.EtgMultiplayerPlugin.RunNativeHookInstallOnly();
        }
        return EtgMultiplayer.EtgMultiplayerPlugin.RunNativeHookTests(
            args.Length > 1 && args[1] == "retirement-review");
#endif
    }
}
