using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float s) { return new Vector2(a.x * s, a.y * s); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(0f, 0f, 0f); } }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public static Vector3 operator *(Vector3 v, float s) { return new Vector3(v.x * s, v.y * s, v.z * s); }
    }
    public struct Quaternion
    {
        public float z;
        public static Quaternion Euler(float x, float y, float z) { return new Quaternion { z = z }; }
    }
    public class Object
    {
        public static readonly List<Object> DestroyedObjects = new List<Object>();
        public static void Destroy(Object obj)
        {
            if (obj != null) DestroyedObjects.Add(obj);
        }
    }
    public class Transform : Object
    {
        public Vector3 eulerAngles;
        public Quaternion rotation;
        public Vector3 right = new Vector3(1f, 0f, 0f);
    }
    public class GameObject : Object
    {
        public string name = "go";
        public Transform transform = new Transform();
    }
    public class Component : Object
    {
        public GameObject gameObject = new GameObject();
        public Transform transform = new Transform();
    }
    public class Behaviour : Component
    {
        public bool enabled = true;
    }
    public class Renderer : Component
    {
        public bool enabled = true;
    }
    public class ParticleSystem : Component
    {
        public bool stopped;
        public void Stop(bool withChildren) { stopped = true; }
    }
    public static class Time
    {
        public static float unscaledTime = 10f;
    }
    public static class Mathf
    {
        public const float Rad2Deg = 57.29578f;
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float MoveTowardsAngle(float current, float target, float maxDelta) { return target; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type type, string name)
        {
            if (type == null) return null;
            return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        }
    }
}

public static class BraveTime { public static float DeltaTime = 0.05f; }
public struct IntVector2 { public int x, y; }
public class GameActor : Component { public string ActorName; }
public class AIActor : GameActor { public HealthHaver healthHaver = new HealthHaver(); }
public class HealthHaver { public bool IsDead; }
public class ActiveKnockbackData { }
public class KnockbackDoer { public AIActor aiActor; }
public class PlayerController : GameActor { public Vector3 unadjustedAimPoint; }
public class Gun : Behaviour { public int PickupObjectId; }
public class ProjectileData { public float damage = 15f, force = 10f, speed = 20f, range = 50f; }
public class ProjectileMotionModule { }
public class SpeculativeRigidbody : Behaviour
{
    public Vector2 Velocity = new Vector2(10f, 0f);
    public Vector2 UnitCenter = Vector2.zero;
    public bool CollideWithOthers = true;
    public bool CollideWithTileMap = true;
}
public class PhysicsEngine
{
    public static bool HasInstance = true;
    public static PhysicsEngine Instance = new PhysicsEngine();
    public readonly List<SpeculativeRigidbody> Deregistered = new List<SpeculativeRigidbody>();
    public void Deregister(SpeculativeRigidbody body) { if (body != null) Deregistered.Add(body); }
}
public class TrailController : Behaviour { }
public class BeamController : Behaviour { public bool HitsPlayers = true; public Gun Gun; public GameActor Owner; }
public class BasicBeamController : BeamController { public bool angularKnockback = true; }
public class BlackHoleDoer : Behaviour
{
    public bool affectsBullets = true, destroysBullets = true, affectsEnemies = true;
    public float damageToEnemiesPerSecond = 10f;
    public bool affectsPlayer = true;
    public float damageToPlayerPerSecond = 1f;
    public bool affectsDebris = true, destroysDebris = true;
}
public class ExplosionData
{
    public bool useDefaultExplosion;
    public bool doDamage = true;
    public bool doForce = true;
    public bool doDestroyProjectiles = true;
    public bool doScreenShake = true;
    public bool doExplosionRing = true;
    public bool playDefaultSFX = true;
    public float damage = 50f;
    public float damageToPlayer = 1f;
    public bool breakSecretWalls = true;
    public bool doStickyFriction = true;
    public GameObject effect = new GameObject { name = "explosion-vfx" };
    public void CopyFrom(ExplosionData src)
    {
        if (src == null) return;
        useDefaultExplosion = src.useDefaultExplosion;
        doDamage = src.doDamage;
        doForce = src.doForce;
        doDestroyProjectiles = src.doDestroyProjectiles;
        doScreenShake = src.doScreenShake;
        doExplosionRing = src.doExplosionRing;
        playDefaultSFX = src.playDefaultSFX;
        damage = src.damage;
        damageToPlayer = src.damageToPlayer;
        breakSecretWalls = src.breakSecretWalls;
        doStickyFriction = src.doStickyFriction;
        effect = src.effect;
    }
}
public class ExplosiveModifier : Behaviour
{
    public Projectile projectile;
    public bool doExplosion = true;
    public bool doDistortionWave = true;
    public ExplosionData explosionData = new ExplosionData();
}
public class SpawnProjModifier : Behaviour
{
    public bool spawnProjectilesInFlight = true;
    public bool spawnProjectilesOnCollision = true;
    public bool spawnProjecitlesOnDieInAir = true;
    public bool spawnCollisionProjectilesOnBounce = true;
}
public class BounceProjModifier : Behaviour
{
    public int numberOfBounces;
    public float chanceToDieOnBounce;
}
public class HomingModifier : Behaviour { }
public class LockOnHomingModifier : Behaviour { }

public class Projectile : Behaviour
{
    public GameActor Owner;
    public ProjectileData baseData = new ProjectileData();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public ProjectileMotionModule OverrideMotionModule;
    public Vector2 LastVelocity;
    public bool SkipDistanceElapsedCheck;
    public bool SuppressHitEffects;
    public bool collidesWithPlayer = true;
    public bool collidesWithEnemies = true;
    public bool collidesWithProjectiles = true;
    public bool pierceMinorBreakables = true;
    public bool AppliesPoison = true, AppliesFire = true, AppliesFreeze = true;
    public bool AppliesStun = true, AppliesBleed = true, AppliesCheese = true, AppliesCharm = true;
    public event Action<Projectile> OnDestruction;

    public BeamController beam;
    public BlackHoleDoer blackHole;
    public ExplosiveModifier explosive;
    public SpawnProjModifier spawner;
    public BounceProjModifier bounce;
    public HomingModifier homing;
    public LockOnHomingModifier lockOn;
    public readonly List<TrailController> trails = new List<TrailController>();
    public readonly List<Renderer> renderers = new List<Renderer>();

    public bool HasDestructionListeners { get { return OnDestruction != null; } }

    public T GetComponent<T>() where T : class
    {
        if (typeof(T) == typeof(BeamController)) return beam as T;
        if (typeof(T) == typeof(BlackHoleDoer)) return blackHole as T;
        if (typeof(T) == typeof(ExplosiveModifier)) return explosive as T;
        if (typeof(T) == typeof(SpawnProjModifier)) return spawner as T;
        if (typeof(T) == typeof(BounceProjModifier)) return bounce as T;
        if (typeof(T) == typeof(HomingModifier)) return homing as T;
        if (typeof(T) == typeof(LockOnHomingModifier)) return lockOn as T;
        return null;
    }

    public void GetComponentsInChildren<T>(bool includeInactive, List<T> results) where T : class
    {
        results.Clear();
        if (typeof(T) == typeof(TrailController))
        {
            for (int i = 0; i < trails.Count; i++) results.Add(trails[i] as T);
        }
        else if (typeof(T) == typeof(Renderer))
        {
            for (int i = 0; i < renderers.Count; i++) results.Add(renderers[i] as T);
        }
    }
}

public class InputGuidedProjectile : Projectile { public float dumbfireTime; public float trackingSpeed = 180f; public float m_dumbfireTimer; }
public class RobotechProjectile : Projectile { }
public class HomingProjectile : Projectile { }
public class BeeProjectile : Projectile { }
public class BoomerangProjectile : Projectile { }
public class CerebralBoreProjectile : Projectile
{
    public ExplosionData explosionData = new ExplosionData();
    public ParticleSystem SparksSystem = new ParticleSystem();
    public bool m_hasExploded;
    public AIActor m_targetEnemy = new AIActor();
    public bool HasExploded { get { return m_hasExploded; } }
    public AIActor TargetEnemy { get { return m_targetEnemy; } }
    public int ExplodeCalls;
    public void SimulateDelayedOnDestroy()
    {
        if (!m_hasExploded && explosionData != null && explosionData.doDamage)
            ExplodeCalls++;
    }
}
public class SharkProjectile : Projectile { }
public class TigerProjectile : Projectile { }
public class OrbitingSubprojectile : Projectile { }
public class HelixProjectile : Projectile { }
public class WaveProjectile : Projectile { }
public class ConvergeProjectile : Projectile { }
public class ArcProjectile : Projectile { }
public class GrenadeProjectile : Projectile { }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static EtgMultiplayerPlugin Instance;
        private bool hosting, IsClient;
        private static int shadowActionDepth;
        private const ushort NoRemoteGun = 0xFFFF;
        private bool ShadowPlayerGunsEnabled = true;

        private sealed class NetworkProjectile
        {
            public ushort template;
            public byte module;
            public byte variant;
        }
        private sealed class PlayerShot
        {
            public NetworkProjectile frame;
            public bool shell;
        }

        private readonly Dictionary<ushort, Projectile> testPrefabs = new Dictionary<ushort, Projectile>();
        private int FromWireGunId(ushort wire) { return wire == NoRemoteGun ? -1 : (int)wire; }
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame)
        {
            if (frame == null) return null;
            Projectile p;
            return testPrefabs.TryGetValue(frame.template, out p) ? p : null;
        }

        private static int passed;
        private static int failed;

        private static void Check(bool cond, string name)
        {
            if (cond) passed++;
            else { failed++; Console.WriteLine("FAIL: " + name); }
        }

        public static int Main()
        {
            var plugin = new EtgMultiplayerPlugin();
            Instance = plugin;
            plugin.hosting = true;
            Projectile hostBullet = new Projectile();
            hostBullet.baseData.force = 12f;
            NeutralizeShadowProjectile(hostBullet);
            Check(hostBullet.baseData.force == 12f && hostBullet.baseData.damage == 0f, "host-shadow-retains-knockback-only");
            plugin.IsClient = true;
            Projectile clientBullet = new Projectile();
            clientBullet.baseData.force = 12f;
            NeutralizeShadowProjectile(clientBullet);
            Check(clientBullet.baseData.force == 0f, "client-shadow-cannot-knockback");
            plugin.IsClient = false;
            KnockbackDoer knockback = new KnockbackDoer { aiActor = new AIActor() };
            ActiveKnockbackData result = new ActiveKnockbackData();
            shadowEffectDepth = 1;
            Check(ShadowSourcedKnockbackPrefix(knockback, ref result), "host-shadow-live-enemy-knockback");
            plugin.IsClient = true;
            Check(!ShadowSourcedKnockbackPrefix(knockback, ref result) && result == null, "client-shadow-knockback-result-null");
            plugin.IsClient = false;
            knockback.aiActor.healthHaver.IsDead = true;
            Check(!ShadowSourcedKnockbackPrefix(knockback, ref result), "dead-enemy-knockback-blocked");
            knockback.aiActor = null;
            Check(!ShadowSourcedKnockbackPrefix(knockback, ref result), "non-enemy-knockback-blocked");
            shadowEffectDepth = 0;
            shadowActionDepth = 1;
            Check(!ShadowSourcedKnockbackPrefix(knockback, ref result), "shadow-action-without-projectile-blocked");
            shadowActionDepth = 0;
            Check(ShadowSourcedKnockbackPrefix(knockback, ref result), "ordinary-knockback-preserved");

            // 1. Cerebral Bore observer destruction isolation
            UnityEngine.Object.DestroyedObjects.Clear();
            PhysicsEngine.Instance.Deregistered.Clear();
            var bore = new CerebralBoreProjectile();
            bore.explosive = new ExplosiveModifier { projectile = bore, doExplosion = true, doDistortionWave = true };
            bore.spawner = new SpawnProjModifier();
            var trail = new TrailController();
            var rend = new Renderer();
            bore.trails.Add(trail);
            bore.renderers.Add(rend);
            bore.OnDestruction += delegate(Projectile x) { };

            Check(ShadowShotRequiresAuthoritativeRelay(bore), "bore-requires-authoritative-relay");
            NeutralizeShadowProjectile(bore);

            Check(IsShadowProjectile(bore), "bore-tracked-as-shadow-until-ondestroy");
            Check(bore.HasExploded, "bore-marked-has-exploded-on-discard");
            Check(bore.TargetEnemy == null, "bore-target-cleared-on-discard");
            Check(bore.SparksSystem.stopped, "bore-sparks-stopped-on-discard");
            Check(bore.explosionData != null && !bore.explosionData.doDamage && !bore.explosionData.doForce
                && !bore.explosionData.doDestroyProjectiles && !bore.explosionData.doScreenShake
                && !bore.explosionData.breakSecretWalls && !bore.explosionData.playDefaultSFX
                && bore.explosionData.effect == null && bore.explosionData.damage == 0f,
                "bore-explosion-data-silent-noop");
            Check(!bore.explosive.doExplosion && !bore.explosive.doDistortionWave && !bore.explosive.enabled,
                "bore-explosive-modifier-disabled");
            Check(!ShadowExplosiveModifierExplodePrefix(bore.explosive), "bore-explosive-explode-prefix-blocks");
            Check(!bore.spawner.spawnProjectilesInFlight && !bore.spawner.spawnProjectilesOnCollision
                && !bore.spawner.spawnProjecitlesOnDieInAir && !bore.spawner.spawnCollisionProjectilesOnBounce
                && !bore.spawner.enabled, "bore-spawn-proj-modifier-disabled");
            Check(!bore.enabled && bore.SuppressHitEffects && !bore.collidesWithEnemies
                && !bore.collidesWithPlayer && !bore.collidesWithProjectiles, "bore-projectile-disabled-and-silent");
            Check(!bore.HasDestructionListeners, "bore-ondestruction-event-cleared");
            Check(!bore.specRigidbody.enabled && !bore.specRigidbody.CollideWithOthers && !bore.specRigidbody.CollideWithTileMap
                && bore.specRigidbody.Velocity.sqrMagnitude == 0f && PhysicsEngine.Instance.Deregistered.Contains(bore.specRigidbody),
                "bore-rigidbody-disabled-and-deregistered");
            Check(!trail.enabled && !rend.enabled, "bore-trail-and-renderer-disabled");
            Check(UnityEngine.Object.DestroyedObjects.Contains(bore.gameObject), "bore-gameobject-destroyed");

            // Simulate delayed end-of-frame OnDestroy (shadowActionDepth == 0)
            int depthBefore = shadowEffectDepth;
            ShadowCerebralBoreOnDestroyPrefix(bore);
            Check(shadowEffectDepth == depthBefore + 1, "bore-ondestroy-enters-shadow-effect-depth");
            bore.SimulateDelayedOnDestroy();
            Check(bore.ExplodeCalls == 0, "bore-delayed-ondestroy-zero-explosions");
            ShadowProjectileOnDestroyExit(bore);
            Check(shadowEffectDepth == depthBefore, "bore-ondestroy-exits-shadow-effect-depth");
            Check(!IsShadowProjectile(bore), "bore-forgotten-after-ondestroy");

            // Real non-shadow ExplosiveModifier must still pass prefix
            var realProj = new Projectile();
            realProj.explosive = new ExplosiveModifier { projectile = realProj, doExplosion = true };
            Check(ShadowExplosiveModifierExplodePrefix(realProj.explosive), "real-explosive-modifier-allowed");

            // 2. Single-route classification across all 14 subclasses, modifiers, bounce, and beams
            Projectile[] relayTypes = new Projectile[] {
                new InputGuidedProjectile(), new RobotechProjectile(), new HomingProjectile(),
                new BeeProjectile(), new BoomerangProjectile(), new CerebralBoreProjectile(),
                new SharkProjectile(), new TigerProjectile(), new OrbitingSubprojectile(),
                new HelixProjectile(), new WaveProjectile(), new ConvergeProjectile(),
                new ArcProjectile(), new GrenadeProjectile()
            };
            for (int i = 0; i < relayTypes.Length; i++)
                Check(ShadowShotRequiresAuthoritativeRelay(relayTypes[i]), "relay-subclass-" + relayTypes[i].GetType().Name);

            Check(ShadowShotRequiresAuthoritativeRelay(new Projectile { OverrideMotionModule = new ProjectileMotionModule() }), "override-motion-module-relays");
            Check(ShadowShotRequiresAuthoritativeRelay(new Projectile { homing = new HomingModifier() }), "homing-modifier-relays");
            Check(ShadowShotRequiresAuthoritativeRelay(new Projectile { lockOn = new LockOnHomingModifier() }), "lockon-homing-modifier-relays");
            Check(ShadowShotRequiresAuthoritativeRelay(new Projectile { bounce = new BounceProjModifier { numberOfBounces = 1 } }), "bounce-count-relays");
            Check(ShadowShotRequiresAuthoritativeRelay(new Projectile { bounce = new BounceProjModifier { chanceToDieOnBounce = 0.5f } }), "bounce-chance-relays");
            Check(!ShadowShotRequiresAuthoritativeRelay(new Projectile { bounce = new BounceProjModifier { numberOfBounces = 0, chanceToDieOnBounce = 0f } }), "zero-bounce-stays-shadow");
            Check(!ShadowShotRequiresAuthoritativeRelay(new Projectile()), "plain-projectile-stays-shadow");
            Check(!ShadowShotRequiresAuthoritativeRelay(new Projectile { beam = new BeamController(), homing = new HomingModifier(), bounce = new BounceProjModifier { numberOfBounces = 3 } }),
                "beam-controller-never-classified-as-projectile-relay");

            // Kept shadow projectile gets SkipDistanceElapsedCheck = true and visual-only explosion
            var kept = new Projectile();
            kept.explosive = new ExplosiveModifier { projectile = kept, doExplosion = true };
            NeutralizeShadowProjectile(kept);
            Check(kept.SkipDistanceElapsedCheck, "kept-shadow-skips-distance-check");
            Check(kept.explosive.doExplosion && !kept.explosive.explosionData.doDamage && kept.explosive.explosionData.effect != null,
                "kept-shadow-keeps-visual-only-explosion");
            Check(!UnityEngine.Object.DestroyedObjects.Contains(kept.gameObject), "kept-shadow-not-destroyed");

            // 3. Dynamic shooter-only modifier latch vs mixed volley vs duct-tape vs PR13 shell
            Time.unscaledTime = 100f;
            var rig = new ShadowPeerRig { activeGun = new Gun { PickupObjectId = 15 }, activeGunId = 15 };
            plugin.shadowPeers[1] = rig;
            plugin.testPrefabs[15] = new Projectile(); // Normal non-relay prefab on gun 15
            plugin.testPrefabs[20] = new Projectile(); // Duct-tape donor gun 20
            plugin.testPrefabs[30] = new HomingProjectile(); // Intrinsic relay prefab

            // 3a. PR13 shell (shot.shell == true) must NOT latch activeGun
            plugin.NoteTeammateAuthoritativeShot(1, new PlayerShot { shell = true, frame = new NetworkProjectile { template = 15 } });
            Check(rig.activeDynamicRelayUntil == 0f, "pr13-shell-does-not-latch-shadow-gun");

            // 3b. Duct-taped donor gun (template 20 != activeGunId 15) must NOT latch activeGun 15
            plugin.NoteTeammateAuthoritativeShot(1, new PlayerShot { shell = false, frame = new NetworkProjectile { template = 20 } });
            Check(rig.activeDynamicRelayUntil == 0f, "duct-tape-donor-does-not-latch-primary-gun");

            // 3c. Mixed volley intrinsic relay module on gun 30 must NOT latch dynamic override
            rig.activeGunId = 30;
            plugin.NoteTeammateAuthoritativeShot(1, new PlayerShot { shell = false, frame = new NetworkProjectile { template = 30 } });
            Check(rig.activeDynamicRelayUntil == 0f, "intrinsic-relay-prefab-does-not-latch-whole-gun");

            // 3d. Dynamic modifier on gun 15 (non-relay prefab sent over 0x77) DOES latch activeGun 15
            rig.activeGunId = 15;
            plugin.NoteTeammateAuthoritativeShot(1, new PlayerShot { shell = false, frame = new NetworkProjectile { template = 15 } });
            Check(rig.activeDynamicRelayUntil > Time.unscaledTime, "dynamic-modifier-0x77-latches-active-gun");
            Check(ShouldDiscardShadowProjectile(false, Time.unscaledTime < rig.activeDynamicRelayUntil),
                "dynamic-latch-discards-shadow-duplicate");
            Check(!ShouldDiscardShadowProjectile(false, false), "no-latch-keeps-normal-shadow");

            // 4. Semi-automatic hold-to-fire vs 3x pose resend quick tap
            float timer = 0f;
            // 4a. Real sustained hold accumulates past cooldown (0.25s)
            bool fired = false;
            for (int tick = 0; tick < 6; tick++)
            {
                if (StepSemiAutoHoldTimer(true, true, true, false, 0.05f, 0.25f, ref timer))
                    fired = true;
            }
            Check(fired, "semi-auto-sustained-hold-triggers-repeat");

            // 4b. Single quick tap extended by 3x pose resend (wantFire=true, sustainedHold=false) NEVER auto-repeats
            timer = 0.20f;
            bool tapRepeated = false;
            for (int tick = 0; tick < 10; tick++)
            {
                if (StepSemiAutoHoldTimer(true, false, true, false, 0.05f, 0.25f, ref timer))
                    tapRepeated = true;
            }
            Check(!tapRepeated && timer == 0f, "semi-auto-quick-tap-resend-never-repeats");

            // 4c. Charged gun never triggers semi-auto repeat
            timer = 0.20f;
            Check(!StepSemiAutoHoldTimer(true, true, true, true, 0.10f, 0.25f, ref timer) && timer == 0f,
                "charged-gun-never-semi-auto-repeats");

            // 4d. Non-semi-auto gun never triggers semi-auto repeat
            timer = 0.20f;
            Check(!StepSemiAutoHoldTimer(true, true, false, false, 0.10f, 0.25f, ref timer) && timer == 0f,
                "full-auto-never-semi-auto-repeats");

            // 4e. Trigger release resets timer
            timer = 0.20f;
            Check(!StepSemiAutoHoldTimer(false, true, true, false, 0.10f, 0.25f, ref timer) && timer == 0f,
                "release-resets-semi-auto-timer");

            Console.WriteLine("HOTFIX_B_1958_CLR passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
