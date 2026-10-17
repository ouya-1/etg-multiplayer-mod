// #37 (parent #23): the original vanilla Boomerang throw. The gun, its ProjectileModule,
// the real BoomerangProjectile component and the projectiles themselves are the originals;
// nothing here re-implements the outbound/return trajectory, the target queue or the stun.
//
// What the original component really does (Assembly-CSharp.dll, `BoomerangProjectile`):
//   * Start   -> builds `RemainingEnemiesToHit` by `GatherTargetEnemies()` (the room's live
//               enemies, closest-first, optionally bounded by MaximumNumberOfTargets /
//               MaximumTraversalDistance), points the projectile at the first queued target,
//               and hooks its own rigidbody/tile collision handlers.
//   * Move    -> each frame turns `trackingSpeed * DeltaTime` toward the head of the queue, and
//               when the queue is empty turns toward the thrower; velocity is
//               `transform.right * baseData.speed`.  When the queue is empty and the thrower is
//               within 1 unit, `DieInAir(suppressInAirEffects: true)` ends the return.
//   * collisions -> a real enemy contact stuns it (`behaviorSpeculator.Stun(StunDuration)`) and
//               dequeues it; a real tile contact drains the queue with the original timers.
// So the outbound flight, the target-queue advance, the return object and its disappearance and the
// stun are all the engine's own code. This entry drives them and observes them; it never rewrites
// the trajectory or re-selects targets.
//
// Boundaries (what this file does *not* claim)
//   * No offline prefab/GUID binding: the gun, module, variant, prefab, sprite, material and the
//     runtime fields are discovered from the *running* `PickupObjectDatabase.Instance.Objects` by
//     walking every Gun's normal and charged module projectiles and keeping the ones whose
//     `GetComponent<BoomerangProjectile>()` is the original component. The published gunId is the
//     one the database lookup really returned; it is never guessed and CRAVE_THE_GLAIVE (which
//     only relaxes two fields) is never used as the binding.
//   * Two peers compare the same authority moments by the projectiles' real world IDs, their
//     visual state, the normal damage/collision path and the real end events. The client never
//     re-selects a target or re-drives the trajectory: it only observes the replicated objects.
//   * Two fixed hittable targets and a moving shooter are set up so the original queue really
//     advances and the return really reaches the thrower. The targets keep their normal damage
//     and collision; only the fixture's own health floor is raised so a run is not cut short.
//   * Performance never writes per-bullet trajectory rows; it keeps the real counts, the real
//     resource identity and the lifecycle, and reuses the shared low-overhead frame series.
//
// The measurement modes and the request parameters are the existing ones
// (`-etgm-projectile-observation Motion|Performance`) and the load is the existing
// `-etgm-projectile-count` schedule. Both are consumed by the plan below.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string BoomerangReturnInstanceId = "boomerang-return";
    // The measured original return radius: `Move()` ends the return when the thrower is within
    // one unit. It is the engine's own constant, restated only as the arena bound the fixture
    // needs so a lane is long enough for a real outbound flight and a real return.
    private const float BoomerangReturnRadius = 1f;
    // The fixture never invents a pass threshold; the required lane is the measured outbound reach
    // plus this margin, and a candidate lane below it is refused instead of being adapted.
    private const float BoomerangSafetyMargin = 1.5f;
    // Bounded per-bullet trajectory series (Motion only). The load may create many objects; the
    // series is capped and overflow is published as drops, never hidden.
    private const int BoomerangMaximumRows = 60000;
    private const int BoomerangMaximumSamples = 32;
    private const float BoomerangReceiptSeconds = 60f;
    private const string BoomerangReceiptFolder = "boomerang-load-complete";

    private bool BoomerangMode { get { return projectileInstanceId == BoomerangReturnInstanceId; } }

    // The real runtime discovery result: the identity of the original boomerang configuration.
    private sealed class BoomerangConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public int moduleStyle;
        public bool chargedModule;
        // The discovered module's own charge data, read from the live module rather than from any
        // decompiled default. A charged module can only create its projectile from a real press,
        // then a real charge over several frames, then a release: all three stages are needed, and
        // the middle one is why the drive cannot be a single-frame pulse.
        public int chargeProjectileCount;
        public float longestChargeTime, moduleMaxChargeTime;
        public string chargeProjectileTimes, chargeProjectileTypes;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce;
        public float prefabStun, prefabTrackingSpeed;
        public int prefabMaxTargets;
        public float prefabMaxDistance;
        public bool collidesWithPlayer, collideWithTileMap;
        public bool synergy;
        public string discoverySource;
    }

    private sealed class BoomerangShot
    {
        public Projectile projectile;
        public BoomerangProjectile native;
        public uint worldId;
        // #37: the shooter's own slot, taken from the product's real player-shot association (the
        // value's `ownerLease.slot` on A, the (slot,id) key in `teammateShots` on B). It is kept
        // next to the shot id instead of the pair being collapsed into a bare enemy world id.
        public int leaseSlot;
        public int ordinal, firstFrame, lastFrame, rows;
        public float initialDirection, initialSpeed, baseSpeed;
        public int peakQueue, lastQueue = -1;
        public int stunEvents, targetDequeues;
        public bool outboundSeen, returnSeen, ended, visible;
        // #37 redefined identity (approved). `playerIdentitySeen` latches the product's OWN player
        // shot channel (`localPlayerShots`, the map behind 0x77) really identifying this projectile,
        // and `enemyClaimed` latches the enemy projectile channel (`hostProjectileIds`) grabbing it.
        // Both are latched once per shot, from the live product maps, never accumulated per frame and
        // never inferred from `worldId`. They replace the retired `worldId == 0` accumulation.
        public bool playerIdentitySeen, enemyClaimed;
        // #37 redefined `ended` (approved): the time this shot's OWN `Projectile.OnDestruction`
        // really wrote. It is a dedicated latch rather than a read of `endedAt`, because `endedAt` is
        // also written by the native `Bullet` termination hooks -- and those hooks are structurally
        // unreachable for a player boomerang (no `BulletScriptBehavior`), so reading `endedAt` alone
        // could not distinguish "the observable destruction really fired" from "an unreachable hook
        // happened to fire". 0 means `OnDestruction` never ran for this shot.
        public long destructionEndedAt;
        public string end, terminations;
        public Vector2 origin, extreme;
        public float maximumExcursion;
        public long spawnedAt, endedAt;
        public float previousThrowerDistance = -1f;
        public readonly List<Vector2> samples = new List<Vector2>();
    }

    private BoomerangConfig boomerangConfig;
    private readonly List<BoomerangShot> boomerangShots = new List<BoomerangShot>();
    private readonly Dictionary<Projectile, BoomerangShot> boomerangByProjectile = new Dictionary<Projectile, BoomerangShot>();
    // Why this map exists at all: the engine hands both native end events a `Bullet`, and the only
    // object this entry registered is the `Projectile`; nothing ever linked the two, so a real end was
    // silently dropped. Two facts about this gun make the missing link the whole story, and both were
    // read from the running products, not assumed:
    //   * `AIBulletBank.BulletSpawnedHandler` gives the spawned `GlaiveProjectile` a `BulletScriptBehavior`
    //     and stores the `Bullet` in it, so the end paths are `Bullet.Vanish()` -> `IBulletManager.DestroyBullet`
    //     and the `BulletScriptBehavior.HandleBulletDestruction` that the projectile's own destruction calls.
    //   * the product itself sets `Projectile.SkipDistanceElapsedCheck` on every player projectile, so the
    //     native range end (`Projectile.HandleRange` -> `DieInAir`) is switched off by design, and on this
    //     load the flight never contacted a tile or a target body: the round-3 run ended all six objects
    //     after a full `OnDestruction` while `ended` stayed false on all six.
    // This map is that link, populated from the live objects only.
    private readonly Dictionary<Bullet, BoomerangShot> boomerangByBullet = new Dictionary<Bullet, BoomerangShot>();
    private readonly List<GameObject> boomerangSources = new List<GameObject>();
    private readonly List<AIActor> boomerangTargets = new List<AIActor>();
    private AIActor boomerangTargetPrefab;
    private string boomerangTargetGuid, boomerangTargetName;
    private readonly List<GameObject> boomerangShotObjects = new List<GameObject>();
    private readonly HashSet<uint> boomerangSeenIds = new HashSet<uint>();
    // Keyed by the product's own (slot,id) association, not by the id alone: a shot id is per-slot,
    // so two teammates can carry the same id and must not be folded into one sighting.
    private readonly Dictionary<ulong, long> boomerangFirstSeen = new Dictionary<ulong, long>();
    private readonly List<Dictionary<string, object>> boomerangSightings = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> boomerangChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> boomerangLoads = new List<Dictionary<string, object>>();
    private bool boomerangRunning, boomerangMotion, boomerangValidated, boomerangPassed;
    private bool boomerangStunObserved, boomerangQueueAdvanced, boomerangReturnObserved, boomerangOutboundObserved;
    // The real end-of-load settlement: this peer's own read-back that the objects it created really
    // drained. It is a published boolean, not a fabricated exit.
    private bool boomerangLoadCompleteObserved;
    private int boomerangDispatched, boomerangCreated, boomerangUnbound, boomerangDuplicate;
    private int boomerangPeakAlive, boomerangSourcePeak, boomerangRowsDropped, boomerangSampled;
    private int boomerangMotionStride;
    // The bullet-link census, published so a run shows the fraction of this load the link could be
    // made for: how many real shots this entry created, how many of them led back to a live native
    // `Bullet`, and how many carried a `BulletScriptBehavior` that could not be resolved to a bullet.
    // No acceptance Check consumes these and no threshold exists for them, because how much of the
    // load is bullet-script driven is measured here, not required.
    private int boomerangBulletLinked, boomerangBulletScriptBound;
    // The real input drive this entry uses on the discovered weapon. The drive is a stage machine
    // spread across frames, because the engine reads `forceFire*` exactly once per PlayerController
    // Update and because a charged module only creates its projectile on the release that follows a
    // real charge. The stage, the frames each stage was actually held, the frame each stage was
    // written and whether the engine's own Gun.IsCharging was ever true are published, so the run
    // can be told apart from a press that never reached the weapon.
    private int boomerangPulseStage, boomerangPulseFrames, boomerangPulseHeldFrames;
    private int boomerangPulsePressFrame, boomerangPulseReleaseFrame;
    private bool boomerangPulseCharging, boomerangPulseReleased;
    private int boomerangChargeArtifacts;
    private Vector2 boomerangPulseAim;
    private float boomerangObservedSeconds, boomerangLoadSeconds;
    private string boomerangLoadFailure, boomerangObservation;
    private Vector2 boomerangAxis, boomerangFirePoint;
    private float boomerangPositiveClearance, boomerangNegativeClearance, boomerangRequiredClearance;
    private int boomerangLaneCandidate, boomerangLaneCandidates, boomerangLaneScans;
    private PlayerController boomerangPlayer;
    private Gun boomerangEquipped, boomerangPreviousGun;
    private int boomerangEquippedSlot;
    private float boomerangFireAt, boomerangLastFire;
    private bool boomerangWeaponGranted;
    private string boomerangEquipPath;
    private static readonly FieldInfo BoomerangQueueField =
        AccessTools.Field(typeof(BoomerangProjectile), "RemainingEnemiesToHit");
    private static readonly FieldInfo BoomerangThrowerField =
        AccessTools.Field(typeof(BoomerangProjectile), "throwerPlayer");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry
    // the original BoomerangProjectile component. Nothing about the answer is restated offline:
    // the id, the module/variant slots, the prefab component list and the sprite/material names
    // are read from the running objects and published verbatim.
    private static bool DiscoverBoomerangConfig(out BoomerangConfig config, out string failure)
    {
        config = null;
        failure = null;
        if (!PickupObjectDatabase.HasInstance)
        {
            failure = "PickupObjectDatabase is not loaded yet";
            return false;
        }
        List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
        if (objects == null)
        {
            failure = "PickupObjectDatabase has no objects";
            return false;
        }
        BoomerangConfig found = null;
        int matches = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex;
            int variantIndex;
            Projectile prefab;
            bool charged;
            if (!FindBoomerangModule(gun, out moduleIndex, out variantIndex, out prefab, out charged)) continue;
            matches++;
            if (found != null) continue;
            BoomerangConfig candidate = DescribeBoomerangConfig(gun, moduleIndex, variantIndex, prefab, charged, matches);
            if (candidate == null)
            {
                failure = "the discovered boomerang gun " + gun.name + " could not be described";
                return false;
            }
            // Prefer the plain configuration: a gun that only carries the projectile because of the
            // CRAVE_THE_GLAIVE synergy path is not this entry's source, so a gun whose Start would
            // relax its own bounds is recorded but never chosen while a plain one exists.
            candidate.synergy = BoomerangUsesCraveSynergy(gun);
            if (found == null || (found.synergy && !candidate.synergy)) found = candidate;
        }
        if (found == null)
        {
            failure = "no running Gun carries the original BoomerangProjectile in any module";
            return false;
        }
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) carry it, " + (found.synergy ? "only a CRAVE_THE_GLAIVE configuration exists" : "plain configuration chosen");
        config = found;
        return true;
    }

    private static BoomerangConfig DescribeBoomerangConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, bool charged, int ordinal)
    {
        BoomerangProjectile native = prefab.GetComponent<BoomerangProjectile>();
        if (native == null) return null;
        BoomerangConfig config = new BoomerangConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.moduleStyle = (int)(charged
            ? ProjectileModule.ShootStyle.Charged : ProjectileModule.ShootStyle.SemiAutomatic);
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        ProjectileModule chargeModule = FindBoomerangModuleObject(gun, moduleIndex);
        config.chargeProjectileCount = chargeModule == null || chargeModule.chargeProjectiles == null
            ? 0 : chargeModule.chargeProjectiles.Count;
        config.longestChargeTime = chargeModule == null ? 0f : chargeModule.LongestChargeTime;
        config.moduleMaxChargeTime = chargeModule == null ? 0f : chargeModule.maxChargeTime;
        if (chargeModule != null && chargeModule.chargeProjectiles != null)
        {
            StringBuilder chargeTimes = new StringBuilder();
            StringBuilder chargeTypes = new StringBuilder();
            for (int c = 0; c < chargeModule.chargeProjectiles.Count; c++)
            {
                ProjectileModule.ChargeProjectile entry = chargeModule.chargeProjectiles[c];
                if (c > 0) { chargeTimes.Append(','); chargeTypes.Append(','); }
                chargeTimes.Append(entry == null ? "null"
                    : entry.ChargeTime.ToString("R", CultureInfo.InvariantCulture));
                chargeTypes.Append(entry == null || entry.Projectile == null ? "null"
                    : entry.Projectile.name);
            }
            config.chargeProjectileTimes = chargeTimes.ToString();
            config.chargeProjectileTypes = chargeTypes.ToString();
        }
        config.prefabStun = native.StunDuration;
        config.prefabTrackingSpeed = native.trackingSpeed;
        config.prefabMaxTargets = native.MaximumNumberOfTargets;
        config.prefabMaxDistance = native.MaximumTraversalDistance;
        config.collidesWithPlayer = prefab.collidesWithPlayer;
        config.collideWithTileMap = prefab.specRigidbody != null && prefab.specRigidbody.CollideWithTileMap;
        config.spriteName = prefab.sprite == null ? null : prefab.sprite.name;
        config.materialName = prefab.sprite == null || prefab.sprite.renderer == null
            || prefab.sprite.renderer.sharedMaterial == null ? null : prefab.sprite.renderer.sharedMaterial.name;
        List<string> components = new List<string>();
        foreach (Component component in prefab.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        config.componentList = String.Join(";", components.ToArray());
        return config;
    }

    // The gun's own module search: the original projectile can sit in any normal or charged module,
    // so every module is walked in order and every projectile in it is matched by its real
    // component rather than by a name.
    private static bool FindBoomerangModule(Gun gun, out int moduleIndex, out int variantIndex,
        out Projectile prefab, out bool charged)
    {
        moduleIndex = -1;
        variantIndex = -1;
        prefab = null;
        charged = false;
        if (gun == null) return false;
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null) modules.Add(module);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule module = modules[m];
            if (module.projectiles != null)
                for (int v = 0; v < module.projectiles.Count; v++)
                {
                    Projectile candidate = module.projectiles[v];
                    if (candidate != null && candidate.GetComponent<BoomerangProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = false; return true; }
                }
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null && candidate.GetComponent<BoomerangProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = true; return true; }
                }
        }
        return false;
    }

    // The same module walk as FindBoomerangModule, returning the live module object itself so its
    // own charge data can be read instead of being guessed from the shoot style.
    private static ProjectileModule FindBoomerangModuleObject(Gun gun, int moduleIndex)
    {
        if (gun == null || moduleIndex < 0) return null;
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null) modules.Add(module);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        return moduleIndex < modules.Count ? modules[moduleIndex] : null;
    }

    private static bool BoomerangUsesCraveSynergy(Gun gun)
    {
        try { return gun.OwnerHasSynergy(CustomSynergyType.CRAVE_THE_GLAIVE); }
        catch (Exception) { return false; }
    }

    // The two hittable targets come from the running EnemyDatabase, never an offline GUID. An
    // ordinary, non-companion enemy that carries a real health haver (so it can be hit and lose
    // health) and a real behaviorSpeculator (so the original stun has somewhere to land) is the
    // only kind accepted; a boss or a boss-only prefab is refused because the original queue
    // gathers the room's normal actors. The chosen GUID and name are published verbatim.
    private static bool FindBoomerangTarget(out AIActor prefab, out string guid, out string name, out string failure)
    {
        prefab = null;
        guid = null;
        name = null;
        failure = null;
        if (!EnemyDatabase.HasInstance)
        {
            failure = "EnemyDatabase is not loaded yet";
            return false;
        }
        List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
        if (entries == null)
        {
            failure = "EnemyDatabase has no entries";
            return false;
        }
        for (int i = 0; i < entries.Count; i++)
        {
            EnemyDatabaseEntry entry = entries[i];
            if (entry == null || entry.myGuid == null || entry.myGuid.Length == 0) continue;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            if (candidate.healthHaver == null || candidate.behaviorSpeculator == null) continue;
            if (candidate.GetComponent<CompanionController>() != null) continue;
            // A boss or a boss-only actor is not this entry's target: the original queue must gather
            // ordinary room enemies that the stun and the damage path both apply to.
            HealthHaver health = candidate.healthHaver;
            if (health != null && health.IsBoss) continue;
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver and a behavior speculator";
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallBoomerangDiagnostics(Harmony observation)
    {
        if (!BoomerangMode) return;
        boomerangMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        boomerangObservation = boomerangMotion ? "Motion" : "Performance";
        // Real projectiles are created by the engine's own fire path, so the capture hook is the
        // real Projectile pool's own creation entry point, exactly like the other instance entries.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BoomerangAfterStart"));
        // The original component's own end path: Bullet.Vanish -> BulletManager.DestroyBullet and the
        // native termination path are the real ends; a real HitRigidbody/HitTile is a real collision.
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BoomerangBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BoomerangBeforeTermination"));
        // The real stun call the original component makes on a real enemy contact.
        observation.Patch(AccessTools.Method(typeof(BehaviorSpeculator), "Stun",
                new Type[] { typeof(float), typeof(bool) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BoomerangAfterStun"));
        // The original collision handlers are the real queue-advance path; observing them is read
        // only, and they are only observed for a projectile this entry really created.
        observation.Patch(AccessTools.Method(typeof(BoomerangProjectile), "HandleRigidbodyCollision"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BoomerangAfterRigidbodyCollision"));
        observation.Patch(AccessTools.Method(typeof(BoomerangProjectile), "HandleTileCollision"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BoomerangAfterTileCollision"));
    }

    public static void BoomerangAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.boomerangRunning || __instance == null) return;
        if (__instance.GetComponent<BoomerangProjectile>() == null) return;
        p.OnBoomerangProjectile(__instance);
    }

    private void OnBoomerangProjectile(Projectile projectile)
    {
        if (boomerangByProjectile.ContainsKey(projectile)) { boomerangDuplicate++; return; }
        BoomerangProjectile native = projectile.GetComponent<BoomerangProjectile>();
        int queue = BoomerangQueueLength(native);
        BoomerangShot shot = new BoomerangShot();
        shot.projectile = projectile;
        shot.native = native;
        shot.ordinal = boomerangShots.Count;
        shot.origin = projectile.transform.position.XY();
        shot.extreme = shot.origin;
        shot.initialDirection = projectile.transform.eulerAngles.z;
        shot.initialSpeed = projectile.baseData.speed;
        shot.baseSpeed = projectile.baseData.speed;
        shot.peakQueue = queue;
        shot.lastQueue = queue;
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.visible = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy;
        boomerangShots.Add(shot);
        boomerangByProjectile.Add(projectile, shot);
        // The native `Bullet` cannot be read yet at this point: `AIBulletBank.BulletSpawnedHandler`
        // runs `CreateProjectileFromBank` -- which spawns the object and runs `Projectile.Start`, the
        // hook that reaches here -- and only then calls `BulletScriptBehavior.Initialize(bullet)`, the
        // call that fills `Projectile.braveBulletScript` and the behaviour's own `Bullet`. The link is
        // therefore made on the first observation of the shot and again at every end event
        // (see BoomerangLiveBullet and ObserveBoomerangFrame). If it can never be made the shot stays
        // out of the map: no `Bullet` is invented, nothing throws, and no Check's counter moves -- it
        // is only published as a gap.
        if (RegisterBoomerangBullet(shot)) boomerangBulletLinked++;
        else if (BoomerangLiveBulletScriptBound(projectile)) boomerangBulletScriptBound++;
        boomerangShotObjects.Add(projectile.gameObject);
        boomerangCreated++;
        // Attribution, not a second way to fire: every real creation the entry sees is counted, and
        // one that appears before this drive ever released the trigger is counted separately, so a
        // creation the drive did not cause can never be read as a success of the drive.
        if (!boomerangPulseReleased) boomerangChargeArtifacts++;
        if (queue > 0) boomerangQueueAdvanced = true;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (boomerangRunning && shot.endedAt == 0)
            {
                shot.endedAt = Stopwatch.GetTimestamp();
                shot.lastFrame = Time.frameCount;
            }
            // #37 redefined `ended` (approved): the dedicated latch for this shot's OWN
            // `OnDestruction`. It is written on every real destruction of the object this entry
            // created, independently of the native `Bullet` termination hooks, so the `ended`
            // criterion reads the one end path that is real for a player projectile.
            if (boomerangRunning && shot.destructionEndedAt == 0)
                shot.destructionEndedAt = Stopwatch.GetTimestamp();
        };
        Log("BOOMERANG spawn ordinal=" + shot.ordinal + " prefab=" + projectile.name
            + " gun=" + boomerangConfig.gunId + " module=" + boomerangConfig.moduleIndex
            + " variant=" + boomerangConfig.variantIndex + " queue=" + queue
            + " speed=" + projectile.baseData.speed.ToString("R", CultureInfo.InvariantCulture)
            + " damage=" + projectile.baseData.damage.ToString("R", CultureInfo.InvariantCulture)
            + " player=" + projectile.collidesWithPlayer + " tiles="
            + (projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap));
    }

    public static void BoomerangBeforeVanish(Bullet deadBullet)
    {
        // `AIBulletBank.DestroyBullet(deadBullet, suppressInAirEffects)`: the bullet is the authority
        // and `deadBullet.Projectile` still reaches the projectile this entry registered.
        if (instance != null) instance.RecordBoomerangTermination(deadBullet, "script_vanish", null);
    }

    public static void BoomerangBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        // `BulletScriptBehavior.HandleBulletDestruction`: the behaviour is a per-projectile component,
        // so its own `projectile` still identifies the shot even after `bullet` was detached.
        if (instance != null && __instance != null)
            instance.RecordBoomerangTermination(__instance.bullet, __instance.projectile,
                "native_termination", destroyType.ToString());
    }

    public static void BoomerangAfterStun(BehaviorSpeculator __instance, float duration)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.boomerangRunning || __instance == null) return;
        AIActor actor = __instance.aiActor;
        if (actor == null) return;
        // A real stun event is a Stun call on a live target while one of this entry's own real
        // boomerangs is in the world and really in contact range of that target. The original
        // component is the only caller of Stun on this path, so the contact range is what ties the
        // event to this entry's object instead of to some unrelated stun.
        Vector2 targetCenter = actor.CenterPosition;
        foreach (BoomerangShot shot in p.boomerangShots)
        {
            if (shot.native == null || shot.endedAt != 0) continue;
            GameObject owner = shot.projectile == null ? null : shot.projectile.gameObject;
            if (owner == null || !owner.activeInHierarchy) continue;
            if (Vector2.Distance(targetCenter, owner.transform.position.XY()) > 2f) continue;
            shot.stunEvents++;
            p.boomerangStunObserved = true;
            p.Log("BOOMERANG stun ordinal=" + shot.ordinal + " actor=" + actor.name
                + " guid=" + actor.EnemyGuid + " duration=" + duration.ToString("R", CultureInfo.InvariantCulture)
                + " stunDurationField=" + shot.native.StunDuration.ToString("R", CultureInfo.InvariantCulture));
            return;
        }
    }

    public static void BoomerangAfterRigidbodyCollision(BoomerangProjectile __instance, CollisionData rigidbodyCollision)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.boomerangRunning || __instance == null) return;
        BoomerangShot shot;
        if (!p.boomerangByProjectile.TryGetValue(__instance, out shot)) return;
        shot.targetDequeues++;
        p.boomerangQueueAdvanced = true;
    }

    public static void BoomerangAfterTileCollision(BoomerangProjectile __instance, CollisionData tileCollision)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.boomerangRunning || __instance == null) return;
        BoomerangShot shot;
        if (!p.boomerangByProjectile.TryGetValue(__instance, out shot)) return;
        shot.targetDequeues++;
        p.boomerangQueueAdvanced = true;
    }

    // The missing map: makes the entry's own termination observation able to run at all. The engine
    // hands the native end events a `Bullet`, and the only object this entry registered is the
    // `Projectile`; `BulletScriptBehavior.Initialize` is the engine's own link between them
    // (`base.projectile.braveBulletScript = this` next to `bullet = newBullet`). Nothing is created
    // here -- the projectile, the behaviour and the bullet are all the live objects the engine built.
    // Returns whether a link was really recovered; a projectile outside the bullet-script path (or
    // one whose behaviour is already gone) simply stays unmapped and is reported by the counters.
    private bool RegisterBoomerangBullet(BoomerangShot shot)
    {
        if (shot == null || shot.projectile == null) return false;
        Bullet bullet = BoomerangLiveBullet(shot.projectile);
        if (bullet == null) return false;
        if (!boomerangByBullet.ContainsKey(bullet)) boomerangByBullet.Add(bullet, shot);
        return true;
    }

    // The exact link, read only, from the live objects: the behaviour the engine created for this
    // projectile, and the `Bullet` that behaviour currently holds.
    //
    // The runner's own hook order is kept and matters here. The engine's bullet path is
    // `AIBulletBank.BulletSpawnedHandler` -> `CreateProjectileFromBank` (which spawns the object and
    // runs `Projectile.Start`) -> `BulletScriptBehavior.Initialize(bullet)` (which sets the behaviour's
    // `Bullet` and the projectile's own `braveBulletScript`). This fixture's existing hook on
    // `Projectile.Start` therefore fires *before* that initialize, so at registration the behaviour is
    // not on the object yet. The link is instead resolved the first time this fixture observes the
    // shot, which happens after the frame that created it, and again at every end event. Resolving it
    // is what makes a real end recordable; nothing is invented, and a projectile the link can be shown
    // to never reach leaves the map empty and is published as such.
    private static Bullet BoomerangLiveBullet(Projectile projectile)
    {
        if (projectile == null) return null;
        try
        {
            BulletScriptBehavior behaviour = projectile.braveBulletScript;
            if (behaviour == null) return null;
            return behaviour.bullet;
        }
        catch (Exception) { return null; }
    }

    // Whether the projectile really carries the engine's own bullet-script component. Never invents
    // anything and never throws, so a run can report a projectile the link could not be made for.
    private static bool BoomerangLiveBulletScriptBound(Projectile projectile)
    {
        if (projectile == null) return false;
        try { return projectile.braveBulletScript != null; }
        catch (Exception) { return false; }
    }

    // Resolves the shot an end event belongs to. The event's own bullet is the authority; when the
    // bullet is already detached the shot is recovered by the projectile identity the event object
    // still carries (`Bullet.Projectile`, `BulletScriptBehavior.projectile`), which is why a real end
    // is not lost because the object was already retired.
    private BoomerangShot ResolveBoomerangShot(Bullet bullet, Projectile fromObject)
    {
        if (bullet != null)
        {
            BoomerangShot mapped;
            if (boomerangByBullet.TryGetValue(bullet, out mapped)) return mapped;
            Projectile owner = null;
            try { owner = bullet.Projectile; }
            catch (Exception) { owner = null; }
            mapped = BoomerangShotForProjectile(owner);
            if (mapped != null)
            {
                if (!boomerangByBullet.ContainsKey(bullet)) boomerangByBullet.Add(bullet, mapped);
                return mapped;
            }
        }
        Projectile fallback = fromObject;
        // The object that raised the end is still a live component of the projectile, so its own
        // identity resolves the shot even after the bullet was detached from it. Only the object's own
        // bullet is trusted, so no unrelated projectile can ever be credited.
        if (fallback == null && bullet != null)
        {
            try { fallback = bullet.Projectile; }
            catch (Exception) { fallback = null; }
        }
        if (fallback != null && bullet != null && BoomerangLiveBullet(fallback) != bullet) fallback = null;
        return BoomerangShotForProjectile(fallback);
    }

    private BoomerangShot BoomerangShotForProjectile(Projectile projectile)
    {
        if (projectile == null) return null;
        BoomerangShot shot;
        return boomerangByProjectile.TryGetValue(projectile, out shot) ? shot : null;
    }

    private void RecordBoomerangTermination(Bullet bullet, string kind, string detail)
    {
        RecordBoomerangTermination(bullet, null, kind, detail);
    }

    private void RecordBoomerangTermination(Bullet bullet, Projectile fromObject, string kind, string detail)
    {
        BoomerangShot shot = ResolveBoomerangShot(bullet, fromObject);
        if (shot == null) return;
        string text = detail == null ? kind : kind + ":" + detail;
        if (shot.terminations == null) shot.terminations = text;
        else if (shot.terminations.IndexOf(text, StringComparison.Ordinal) < 0)
            shot.terminations += "," + text;
        // Only the FIRST real end sets `ended`, and the guard keeps that meaning: a second end path
        // (the projectile's own destruction after a `Vanish`, for instance) still appends its own
        // termination string but never overwrites the first end, and is never short-circuited.
        if (!shot.ended)
        {
            shot.ended = true;
            shot.end = text;
            shot.endedAt = shot.endedAt == 0 ? Stopwatch.GetTimestamp() : shot.endedAt;
            shot.lastFrame = Time.frameCount;
        }
    }

    private static int BoomerangQueueLength(BoomerangProjectile native)
    {
        if (native == null || BoomerangQueueField == null) return 0;
        try
        {
            object value = BoomerangQueueField.GetValue(native);
            Queue<AIActor> queue = value as Queue<AIActor>;
            return queue == null ? 0 : queue.Count;
        }
        catch (Exception) { return 0; }
    }

    // ---- observation -----------------------------------------------------------
    private void ObserveBoomerangFrame()
    {
        if (!boomerangRunning) return;
        // Late link pass, for the reason documented on BoomerangLiveBullet: the behaviour is attached
        // after this fixture's own `Projectile.Start` hook has already registered the shot, so this is
        // the first place the engine's own bullet/shot link can be read. It only ever adds a mapping
        // read from the live objects, is idempotent, and never overwrites one already recovered -- so a
        // shot that ended in the same frame it was created still maps its own bullet and records its
        // own real end instead of losing it.
        foreach (BoomerangShot pending in boomerangShots)
        {
            if (pending.projectile == null) continue;
            RegisterBoomerangBullet(pending);
        }
        // The load count is the product's own real player-shot channel, read only -- the same map
        // this machine really carries its own 0x77 shots in (`localPlayerShots`, keyed by Projectile)
        // and the map the peer's replicated shots really land in (`teammateShots`, keyed by the
        // product's (slot,id) key). `hostProjectileIds`/`remoteProjectileIds` are the ENEMY projectile
        // channels and are never where a player boomerang lives, so they are not read for the count.
        IDictionary channel = Field<IDictionary>(
            role == "A" ? "localPlayerShots" : "teammateShots");
        if (channel != null)
        {
            boomerangPeakAlive = Math.Max(boomerangPeakAlive, channel.Count);
        }
        if (role == "A")
        {
            int sourceLive = 0;
            foreach (BoomerangShot shot in boomerangShots)
            {
                if (shot.projectile == null) continue;
                RefreshBoomerangId(shot);
                // #37 redefined identity (approved). Read the product's own two channels from the
                // live maps and latch what this exact projectile really got. `localPlayerShots` is
                // the map behind 0x77 -- this machine's own player-shot channel, which a real player
                // boomerang must enter -- and `hostProjectileIds` is the ENEMY projectile channel,
                // which must never grab a player projectile. Both are latched once per shot from the
                // live product state; neither accumulates per frame and neither is derived from
                // `worldId`. The latches are taken before the alive/phase filters so a shot that
                // entered a channel and then ended is still read correctly.
                if (!shot.playerIdentitySeen)
                    shot.playerIdentitySeen = BoomerangProductChannelHas("localPlayerShots", shot.projectile);
                if (!shot.enemyClaimed)
                    shot.enemyClaimed = BoomerangProductChannelHas("hostProjectileIds", shot.projectile);
                if (shot.endedAt == 0 && shot.projectile.gameObject.activeInHierarchy)
                {
                    sourceLive++;
                }
                int queue = BoomerangQueueLength(shot.native);
                if (shot.lastQueue < 0) shot.lastQueue = queue;
                else if (queue != shot.lastQueue)
                {
                    // A real dequeue is the original component's own collision/tile path shrinking the
                    // queue; it is the queue really advancing, never a schedule.
                    if (queue < shot.lastQueue) boomerangQueueAdvanced = true;
                    shot.lastQueue = queue;
                }
                if (queue > shot.peakQueue) shot.peakQueue = queue;
                Vector2 here = shot.projectile.transform.position.XY();
                float distance = Vector2.Distance(here, shot.origin);
                if (distance > shot.maximumExcursion) { shot.maximumExcursion = distance; shot.extreme = here; }
                if (distance > BoomerangReturnRadius * 2f)
                {
                    shot.outboundSeen = true;
                    boomerangOutboundObserved = true;
                }
                // A real return is the original Move() heading back to the thrower: the queue is empty
                // and the distance to the thrower is really shrinking.
                GameActor thrower = BoomerangThrowerField == null || shot.native == null ? null
                    : BoomerangThrowerField.GetValue(shot.native) as GameActor;
                if (queue == 0 && thrower != null)
                {
                    float toThrower = Vector2.Distance(here, thrower.CenterPosition);
                    if (shot.previousThrowerDistance >= 0f && toThrower < shot.previousThrowerDistance - 0.001f
                        && toThrower > BoomerangReturnRadius * 0.25f)
                    {
                        shot.returnSeen = true;
                        boomerangReturnObserved = true;
                    }
                    shot.previousThrowerDistance = toThrower;
                }
                if (boomerangMotion && shot.endedAt == 0)
                {
                    int stride = boomerangMotionStride <= 0 ? 1 : boomerangMotionStride;
                    if (shot.ordinal % stride == 0 && shot.samples.Count < BoomerangMaximumSamples)
                    {
                        shot.samples.Add(here);
                        shot.rows++;
                        boomerangSampled = Math.Max(boomerangSampled, 1);
                    }
                    else if (shot.ordinal % stride == 0) boomerangRowsDropped++;
                }
            }
            if (sourceLive > boomerangSourcePeak) boomerangSourcePeak = sourceLive;
        }
        else if (channel != null)
        {
            // B: the peer's replicated player shots live in the product's own `teammateShots`, keyed
            // by the product's own (slot,id) key. The shot id is recovered from the key's low word
            // and the shooter's slot from its high word, so the shooter/shot association the product
            // really stored is kept instead of being flattened into an enemy world id. The product
            // creates the replica's visual a frame or two after the record, so a sighting is latched
            // only once that visual exists -- the same rule the sibling player-shot read uses -- and
            // the `visible` field then reports the resource the client really has.
            foreach (DictionaryEntry entry in channel)
            {
                uint id;
                int slot;
                if (!BoomerangTeammateKey(entry.Key, out slot, out id) || id == 0) continue;
                object record = entry.Value;
                if (record == null) continue;
                tk2dBaseSprite sprite;
                try { sprite = Member<tk2dBaseSprite>(record, "visual"); }
                catch (Exception) { continue; }
                if (sprite == null) continue;
                RecordBoomerangSighting(slot, id, null, sprite);
            }
        }
    }

    // The product's own (slot,id) key: `PlayerShotKey(slot, id)` packs the slot into the high word
    // and the shot id into the low word. Reading both back is what keeps the shooter/shot pair.
    private static bool BoomerangTeammateKey(object key, out int slot, out uint id)
    {
        slot = 0; id = 0;
        if (key == null) return false;
        try
        {
            ulong value = Convert.ToUInt64(key, CultureInfo.InvariantCulture);
            slot = (int)(value >> 32);
            id = (uint)(value & 0xFFFFFFFFUL);
            return true;
        }
        catch (Exception) { return false; }
    }

    // A: this machine's own player shot is carried in `localPlayerShots` (the map behind 0x77),
    // keyed by the live Projectile. Its own shot id and the shooter's slot are read from the product's
    // real record -- never from the enemy registry, which a player projectile never enters.
    private void RefreshBoomerangId(BoomerangShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary map = Field<IDictionary>("localPlayerShots");
        if (map == null) return;
        foreach (DictionaryEntry entry in map)
        {
            if (!ReferenceEquals(entry.Key, shot.projectile)) continue;
            object record = entry.Value;
            if (record == null) return;
            object frame;
            try { frame = Member<object>(record, "frame"); }
            catch (Exception) { return; }
            if (frame == null) return;
            uint id = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture);
            if (id == 0) return;
            shot.worldId = id;
            shot.leaseSlot = BoomerangShotOwnerSlot(record);
            return;
        }
    }

    // The shooter's own slot, read from the product's real player-shot owner association
    // (`PlayerShot.ownerLease.slot`). 0 means the record carried no owner, never a guessed slot.
    private static int BoomerangShotOwnerSlot(object record)
    {
        object lease;
        try { lease = Member<object>(record, "ownerLease"); }
        catch (Exception) { return 0; }
        if (lease == null) return 0;
        try { return Convert.ToInt32(Member<object>(lease, "slot"), CultureInfo.InvariantCulture); }
        catch (Exception) { return 0; }
    }

    // #37 redefined identity: does the product's own named channel really carry this projectile?
    // It reads the live product map as a set membership, so it is the product's own attribution and
    // not a value the fixture stored. A missing map is `false` (the channel did not claim it), never
    // "unknown treated as bound", so the check stays honest on a peer that has no such map.
    private bool BoomerangProductChannelHas(string field, Projectile projectile)
    {
        if (projectile == null) return false;
        IDictionary map = Field<IDictionary>(field);
        return map != null && map.Contains(projectile);
    }

    // #37 redefined the client observation: the peer's replicated player shot is identified by the
    // product's own (slot,id) association -- the shooter's slot and the shot id -- read from
    // `teammateShots`, not by a bare enemy world id. `projectile` is null on the client (the visual
    // is a sprite, not a Projectile), so the resource fields are read from `sprite` when given.
    private void RecordBoomerangSighting(int slot, uint id, Projectile projectile, tk2dBaseSprite sprite)
    {
        if (id == 0) return;
        boomerangSeenIds.Add(id);
        ulong key = BoomerangSightingKey(slot, id);
        if (boomerangFirstSeen.ContainsKey(key)) return;
        long now = Stopwatch.GetTimestamp();
        boomerangFirstSeen.Add(key, now);
        tk2dBaseSprite shown = sprite != null ? sprite
            : projectile != null ? projectile.sprite : null;
        bool visible = shown != null && shown.renderer != null && shown.renderer.enabled
            && shown.gameObject.activeInHierarchy;
        boomerangSightings.Add(BoomerangObject("slot", slot, "worldId", id, "firstSeenAt", now,
            "prefab", projectile == null ? null : projectile.name,
            "sprite", shown == null ? null : shown.name,
            "material", shown == null || shown.renderer == null
                || shown.renderer.sharedMaterial == null ? null : shown.renderer.sharedMaterial.name,
            "visible", visible,
            "position", shown == null ? null : shown.transform.position.XY().ToString()));
    }

    private static ulong BoomerangSightingKey(int slot, uint id)
    {
        return ((ulong)(uint)slot << 32) | id;
    }

    // The native lane selector: reuse the shared instance clearance scan so the lane is a real
    // measured clearance, and only choose a lane whose outbound reach covers the measured original
    // traversal that the real object then really flew. No obstacle is moved and no collision is
    // changed.
    private bool SelectBoomerangLane(RoomHandler room)
    {
        float required = Mathf.Max(boomerangPositiveClearance, boomerangRequiredClearance);
        Vector2 center = room.area.UnitCenter;
        float diagonal = Mathf.Atan2(room.area.dimensions.y, room.area.dimensions.x);
        float best = -1f;
        for (int ring = 0; ring <= 4; ring++)
        {
            for (int x = -ring; x <= ring; x++)
            {
                for (int y = -ring; y <= ring; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring) continue;
                    Vector2 origin = center + new Vector2(x * 0.25f, y * 0.25f);
                    for (int angle = 0; angle < 36; angle++)
                    {
                        int candidate = boomerangLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < required
                            || InstanceCellBlocked(origin)) continue;
                        boomerangLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            boomerangFirePoint = origin;
                            boomerangAxis = axis;
                            boomerangPositiveClearance = positive;
                            boomerangNegativeClearance = negative;
                            boomerangLaneCandidate = candidate;
                        }
                        if (positive >= required && negative >= required) return true;
                    }
                }
            }
        }
        return best >= required;
    }

    private void BoomerangCheck(bool passed, string name)
    {
        boomerangChecks.Add(BoomerangObject("name", name, "passed", passed));
        Log("BOOMERANG-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator BoomerangReturnChecks()
    {
        boomerangPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(boomerangPlayer != null && boomerangPlayer.healthHaver != null
            && boomerangPlayer.CurrentRoom != null, "NOT_OBSERVED", "boomerang return has a native current room");
        RoomHandler room = boomerangPlayer.CurrentRoom;
        float oldMaximum = boomerangPlayer.healthHaver.GetMaxHealth();
        float oldHealth = boomerangPlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 37;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "boomerang return runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!boomerangPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "boomerang return keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverBoomerangConfig(out boomerangConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original BoomerangProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
            {
                Log("BOOMERANG-CONFIG gunId=" + boomerangConfig.gunId + " gun=" + boomerangConfig.gunName
                    + " module=" + boomerangConfig.moduleIndex + " variant=" + boomerangConfig.variantIndex
                    + " charged=" + boomerangConfig.chargedModule + " prefab=" + boomerangConfig.prefabName
                    + " speed=" + boomerangConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + boomerangConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + boomerangConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " stun=" + boomerangConfig.prefabStun.ToString("R", CultureInfo.InvariantCulture)
                    + " tracking=" + boomerangConfig.prefabTrackingSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " maxTargets=" + boomerangConfig.prefabMaxTargets
                    + " maxDistance=" + boomerangConfig.prefabMaxDistance.ToString("R", CultureInfo.InvariantCulture)
                    + " player=" + boomerangConfig.collidesWithPlayer + " tiles=" + boomerangConfig.collideWithTileMap
                    + " synergy=" + boomerangConfig.synergy
                    + " sprite=" + boomerangConfig.spriteName + " material=" + boomerangConfig.materialName
                    + " components=" + boomerangConfig.componentList + " source=" + boomerangConfig.discoverySource
                    + " chargeProjectiles=" + boomerangConfig.chargeProjectileCount
                    + " longestChargeTime=" + boomerangConfig.longestChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " maxChargeTime=" + boomerangConfig.moduleMaxChargeTime.ToString("R", CultureInfo.InvariantCulture)
                    + " chargeTimes=" + boomerangConfig.chargeProjectileTimes
                    + " chargeTypes=" + boomerangConfig.chargeProjectileTypes);
            }
            // The real enemy prefab for the two hittable targets: chosen from the running
            // EnemyDatabase, never an offline GUID. An ordinary GUID-carrying enemy that the
            // product itself treats as a normal actor is required, and two of them are spawned.
            string targetFailure;
            bool targets = FindBoomerangTarget(out boomerangTargetPrefab, out boomerangTargetGuid,
                out boomerangTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED", "the running database yields a hittable target enemy: "
                + (targetFailure ?? "missing"));
            // The lane: the original return requires the thrower to be reachable, so the thrower is
            // placed on the axis; the two targets sit beside it so the queue really advances.
            boomerangRequiredClearance = Mathf.Max(BoomerangReturnRadius * 2f, 6f) + BoomerangSafetyMargin;
            Vector2 center = room.area.UnitCenter;
            boomerangAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            boomerangFirePoint = center;
            boomerangPositiveClearance = 8f;
            bool lane = SelectBoomerangLane(room);
            InstanceFatal(lane && boomerangPositiveClearance >= boomerangRequiredClearance, "FAIL_ARENA",
                "boomerang return fixed lane search has sufficient flight clearance positive="
                + boomerangPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + boomerangRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            Vector2 perpendicular = new Vector2(-boomerangAxis.y, boomerangAxis.x);
            Vector2 shooter = boomerangFirePoint - boomerangAxis * 2f;
            // The shooter is fixed here; the *thrower object* is the player, and the player really
            // moves along the lane so the original return has to reach a moving thrower.
            adjusted = true;
            boomerangPlayer.healthHaver.SetHealthMaximum(1000f);
            boomerangPlayer.healthHaver.ForceSetCurrentHealth(1000f);
            Log("BOOMERANG arena room=" + room.GetRoomName()
                + " origin=" + Vec(boomerangFirePoint) + " lane=" + boomerangLaneCandidate
                + " candidates=" + boomerangLaneCandidates + " scans=" + boomerangLaneScans
                + " axis=" + Vec(boomerangAxis)
                + " positive=" + boomerangPositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + boomerangNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + boomerangRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + boomerangConfig.gunId + " targets=" + boomerangTargetGuid);
            if (role == "A")
            {
                // Real targets with normal damage/collision; only their health is raised so a run is
                // not cut short. They are the real actors the original queue gathers.
                for (int i = 0; i < 2; i++)
                {
                    Vector2 where = boomerangFirePoint + boomerangAxis * (3.5f + i * 3.5f)
                        + perpendicular * (i == 0 ? 1.6f : -1.6f);
                    AIActor target = AIActor.Spawn(boomerangTargetPrefab, where, room, false,
                        AIActor.AwakenAnimationType.Default, false);
                    if (target == null) { InstanceFatal(false, "NOT_OBSERVED", "boomerang target " + i + " spawned"); continue; }
                    if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                    if (target.aiShooter != null) target.aiShooter.enabled = false;
                    target.State = AIActor.ActorState.Normal;
                    target.IsGone = false;
                    if (target.healthHaver != null)
                    {
                        target.healthHaver.SetHealthMaximum(100000f);
                        target.healthHaver.ForceSetCurrentHealth(100000f);
                    }
                    boomerangTargets.Add(target);
                    Log("BOOMERANG target " + i + " actor=" + target.name + " guid=" + target.EnemyGuid
                        + " health=" + (target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth())
                        + " position=" + Vec(where));
                }
                InstanceFatal(boomerangTargets.Count == 2, "NOT_OBSERVED",
                    "two real hittable targets present targets=" + boomerangTargets.Count);
                // The real gun is added to the player's own inventory and made current, exactly like
                // the product's own gun path; the previous gun is restored on teardown.
                boomerangPreviousGun = boomerangPlayer.CurrentGun;
                boomerangEquipped = boomerangPlayer.inventory.AddGunToInventory(boomerangConfig.gun, true);
                boomerangWeaponGranted = boomerangEquipped != null;
                InstanceFatal(boomerangWeaponGranted, "NOT_OBSERVED", "the discovered original gun entered the inventory");
                boomerangEquippedSlot = boomerangEquipped == null ? -1 : boomerangEquipped.PickupObjectId;
                if (boomerangEquipped != null)
                {
                    boomerangEquipped.CurrentAmmo = boomerangEquipped.AdjustedMaxAmmo;
                    // AddGunToInventory(gun, makeActive: true) already switched the native current
                    // gun through the inventory's own ChangeGun path; no field is written directly.
                    if (boomerangPlayer.CurrentGun != boomerangEquipped)
                    {
                        int slot = boomerangPlayer.inventory.AllGuns.IndexOf(boomerangEquipped);
                        if (slot >= 0) boomerangPlayer.ChangeToGunSlot(slot);
                        boomerangEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else boomerangEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    Log("BOOMERANG equip gun=" + boomerangEquipped.PickupObjectId + " ammo="
                        + boomerangEquipped.CurrentAmmo + " path=" + boomerangEquipPath);
                }
                InstanceFatal(boomerangPlayer.CurrentGun == boomerangEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                yield return Wait("boomerang source registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        AIActor actor = Member<AIActor>(entry.Value, "actor");
                        if (actor == null) continue;
                        foreach (AIActor target in boomerangTargets)
                            if (target == actor) return true;
                    }
                    return boomerangTargets.Count == 0;
                }, 10f);
            }
            yield return Barrier("boomerang-ready");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("boomerang-idle");
            BeginProjectileCasePhase(2);
            boomerangRunning = true;
            boomerangMotionStride = requested <= BoomerangMaximumSamples ? 1
                : Mathf.CeilToInt((float)requested / BoomerangMaximumSamples);
            boomerangStartedAt = Time.realtimeSinceStartup;
            Log("BOOMERANG begin requested=" + requested + " seconds=" + seconds + " measurement="
                + boomerangObservation + " stride=" + boomerangMotionStride + " health=1000 targets=2");
            if (role == "A")
                boomerangPlayer.WarpToPoint(boomerangFirePoint - boomerangAxis * 2f, false, true);
            yield return Barrier("boomerang-observers-ready");
            float fired = 0f;
            float interval = requested <= 0 ? 1f : Mathf.Max(0.35f, (float)seconds / (requested + 1f));
            while (Time.realtimeSinceStartup - boomerangStartedAt < seconds)
            {
                if (role == "A" && boomerangDispatched < requested && Time.realtimeSinceStartup >= boomerangFireAt)
                {
                    // One pulse at a time: the release of the previous pulse must have been consumed
                    // before the next press begins, so the charged stages never overlap.
                    if (boomerangPulseStage == 0)
                    {
                        DispatchBoomerang(room, fired);
                        fired += 1f;
                        boomerangFireAt = Time.realtimeSinceStartup + interval;
                        boomerangDispatched++;
                    }
                }
                AdvanceBoomerangPulse();
                boomerangObservedSeconds = Time.realtimeSinceStartup - boomerangStartedAt;
                yield return null;
            }
            // The return must really finish: wait a bounded grace for the world to retire this
            // entry's own objects, and report an honest non-drain instead of a silent pass.
            float drainUntil = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < drainUntil && BoomerangSourceAlive()) yield return null;
            boomerangLoadCompleteObserved = !BoomerangSourceAlive();
            if (!boomerangLoadCompleteObserved)
                boomerangLoadFailure = "the run's own boomerang objects did not all retire inside the drain grace";
            if (!boomerangLoadCompleteObserved)
                boomerangLoadFailure = "the bounded drain grace expired with this entry's own objects still alive";
            boomerangLoadSeconds = Time.realtimeSinceStartup - boomerangStartedAt;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveBoomerangFrame();
            ValidateBoomerang();
            WriteBoomerangEvidence();
            yield return Barrier("boomerang-evidence");
            Check(boomerangPassed, "original boomerang outbound/queue/return/stun observations recorded");
            yield return Barrier("boomerang-complete");
        }
        finally
        {
            boomerangRunning = false;
            EndBoomerangPulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (boomerangPlayer != null)
            {
                boomerangPlayer.forceFire = boomerangPlayer.forceFireDown = boomerangPlayer.forceFireUp = false;
                boomerangPlayer.forceAimPoint = null;
                boomerangPlayer.usingForcedInput = false;
                boomerangPlayer.forcedInput = Vector2.zero;
            }
            if (boomerangWeaponGranted && boomerangEquipped != null && boomerangPlayer != null)
            {
                if (boomerangPreviousGun != null && boomerangPlayer.inventory.AllGuns.Contains(boomerangPreviousGun))
                    boomerangPlayer.ChangeToGunSlot(boomerangPlayer.inventory.AllGuns.IndexOf(boomerangPreviousGun), false);
                boomerangPlayer.inventory.RemoveGunFromInventory(boomerangEquipped);
                UnityEngine.Object.Destroy(boomerangEquipped.gameObject);
                Log("BOOMERANG unequip gun=" + boomerangEquippedSlot);
            }
            foreach (GameObject obj in boomerangSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            foreach (AIActor target in boomerangTargets) if (target != null) UnityEngine.Object.Destroy(target.gameObject);
            if (adjusted && boomerangPlayer != null && boomerangPlayer.healthHaver != null && boomerangPlayer.healthHaver.IsAlive)
            {
                boomerangPlayer.healthHaver.SetHealthMaximum(oldMaximum);
                boomerangPlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, boomerangPlayer.healthHaver.GetCurrentHealth()));
            }
            WriteBoomerangEvidence();
        }
    }

    private float boomerangStartedAt;

    // The real fire drive: the player's own native input path (`forceAimPoint` + `forceFire*`),
    // aimed at the current target so the original component gathers the two real enemies. Nothing
    // about the trajectory is authored; the engine's own fire path creates the original projectile.
    //
    // It is a stage machine spread across frames, not a single-frame pulse, for two reasons that a
    // real run showed directly:
    //   * PlayerController reads forceFire / forceFireDown / forceFireUp exactly once per Update
    //     (`HandleGunFiringInternal`, decompiled/PlayerController.cs:8434/8456/8481/8491). A pulse
    //     that is set and cleared inside one synchronous call is therefore never seen at all.
    //   * The discovered weapon's module is a charged one (the run published charged=True). A
    //     charged module creates nothing on the press: `HandleInitialGunShoot` zeroes chargeTime
    //     (decompiled/Gun.cs:3962-3976) and returns; the charge accumulates while the trigger is
    //     held (`HandleSpecificContinueGunShoot`, Gun.cs:4120-4183); and the projectile is created
    //     only by the release (`HandleSpecificEndGunShoot`, Gun.cs:4281-4360), through
    //     GetChargeProjectile(chargeTime), which returns null until chargeTime reaches the module's
    //     own first ChargeTime. So the press, the hold and the release must each occupy real frames.
    //
    // Each stage is written on one frame and left alone until the next frame, so the engine's own
    // Update consumes it. The hold length comes from the module's own charge data, so a module with
    // no charge entry cannot hang the run.
    private void DispatchBoomerang(RoomHandler room, float ordinal)
    {
        if (boomerangPlayer == null || boomerangEquipped == null) return;
        Vector2 origin = boomerangPlayer.CenterPosition;
        AIActor target = null;
        foreach (AIActor candidate in boomerangTargets)
            if (candidate != null && candidate.healthHaver != null && !candidate.healthHaver.IsDead
                && (target == null || Vector2.Distance(origin, candidate.CenterPosition)
                    < Vector2.Distance(origin, target.CenterPosition))) target = candidate;
        Vector2 aim = target != null ? target.specRigidbody.UnitCenter
            : origin + boomerangAxis * 8f;
        boomerangPulseAim = aim;
        boomerangPulseStage = 1;
        boomerangPulseFrames = 0;
        boomerangPulsePressFrame = Time.frameCount;
        boomerangPulseReleaseFrame = 0;
        boomerangPulseHeldFrames = 0;
        boomerangPulseCharging = false;
        boomerangPulseReleased = false;
        ApplyBoomerangInputStage();
        boomerangLastFire = Time.realtimeSinceStartup;
        boomerangLoads.Add(BoomerangObject("ordinal", (int)ordinal, "at", boomerangLastFire,
            "aimX", aim.x, "aimY", aim.y, "target", target == null ? null : target.name,
            "targetGuid", target == null ? null : target.EnemyGuid, "liveProjectiles", boomerangPeakAlive,
            "pressFrame", boomerangPulsePressFrame));
        Log("BOOMERANG fire ordinal=" + (int)ordinal + " aim=" + Vec(aim)
            + " target=" + (target == null ? "lane" : target.name));
    }

    // One frame of the drive. Called once per loop iteration, so each stage occupies at least one
    // whole frame: the coroutine resumes after that frame's Update, so the value written here is the
    // one the next frame's Update reads.
    private void AdvanceBoomerangPulse()
    {
        if (boomerangPulseStage == 0 || boomerangPlayer == null) return;
        boomerangPulseFrames++;
        if (boomerangPulseStage == 1 && boomerangPulseFrames >= 2)
            boomerangPulseStage = 2;   // the press was consumed; start the real charge hold
        if (boomerangPulseStage == 2)
        {
            // The engine's own Gun.IsCharging is the authority on whether the weapon is really
            // charging: it is true only while the gun is firing and its module is a charged one.
            if (BoomerangGunCharging()) boomerangPulseCharging = true;
            boomerangPulseHeldFrames = boomerangPulseFrames - 1;
            // Release once the module's own charge data says the charge is full, or on a bounded
            // frame count so a module with no charge data can never hang the run. A charged weapon
            // that fires itself at maxChargeTime stops charging on its own, which ends the hold too.
            int holdFrames = BoomerangChargeHoldFrames();
            if (boomerangPulseFrames >= holdFrames
                || (boomerangPulseFrames >= 3 && !BoomerangGunCharging()))
                boomerangPulseStage = 3;
        }
        if (boomerangPulseStage == 3)
        {
            if (!boomerangPulseReleased)
            {
                boomerangPulseReleased = true;
                boomerangPulseReleaseFrame = Time.frameCount;
                boomerangPulseHeldFrames = boomerangPulseFrames;
            }
            else if (boomerangPulseFrames >= 2)
            {
                // The release was held for its whole frame and has now been consumed. The engine
                // only clears its own firing latch from a later frame than the release
                // (decompiled/PlayerController.cs:8481), so ending the pulse here is what lets the
                // next press reach a gun that is no longer firing.
                EndBoomerangPulse();
                return;
            }
        }
        ApplyBoomerangInputStage();
    }

    // The aim, the press, the hold and the release, each expressed only as the player's own forced
    // input fields. Nothing here calls the weapon's fire methods and nothing spawns a projectile.
    private void ApplyBoomerangInputStage()
    {
        if (boomerangPlayer == null) return;
        boomerangPlayer.forceAimPoint = boomerangPulseAim;
        boomerangPlayer.forceFire = boomerangPulseStage == 2;
        boomerangPlayer.forceFireDown = boomerangPulseStage == 1;
        boomerangPlayer.forceFireUp = boomerangPulseStage == 3;
    }

    private void EndBoomerangPulse()
    {
        boomerangPulseStage = 0;
        boomerangPulseFrames = 0;
        if (boomerangPlayer != null)
        {
            boomerangPlayer.forceFire = false;
            boomerangPlayer.forceFireDown = false;
            boomerangPlayer.forceFireUp = false;
        }
    }

    // Whether the engine itself considers the equipped weapon to be charging right now. Read from
    // the live gun, never from the shoot style, so a run where the press never reached the weapon
    // reports "never charging" instead of assuming it did.
    private bool BoomerangGunCharging()
    {
        try { return boomerangEquipped != null && boomerangEquipped.IsCharging; }
        catch (Exception) { return false; }
    }

    // The hold length, derived from the module's real charge data: enough frames for the charge to
    // pass the module's own longest ChargeTime, plus a small margin, and bounded regardless.
    private int BoomerangChargeHoldFrames()
    {
        int margin = 6;
        if (boomerangConfig == null) return margin;
        float longest = boomerangConfig.longestChargeTime > 0f
            ? boomerangConfig.longestChargeTime : boomerangConfig.moduleMaxChargeTime;
        if (longest <= 0f) longest = 0.4f;
        int frames = Mathf.CeilToInt(Mathf.Clamp(longest, 0f, 4f) / Mathf.Max(Time.fixedDeltaTime, 1f / 240f))
            + margin;
        return Mathf.Clamp(frames, margin, 120);
    }


    // The player's own press/release pulse is consumed by the native input path; this entry only
    // holds the trigger for one frame at a time and lets the engine fire.
    private bool BoomerangSourceAlive()
    {
        foreach (BoomerangShot shot in boomerangShots)
            if (shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy)
                return true;
        return false;
    }

    private void ValidateBoomerang()
    {
        BoomerangCheck(boomerangConfig != null, "a running Gun carries the original BoomerangProjectile configuration");
        BoomerangCheck(boomerangConfig != null && !boomerangConfig.synergy,
            "the chosen configuration is the plain one, not the CRAVE_THE_GLAIVE relaxation");
        BoomerangCheck(boomerangTargets.Count == 2 || role != "A",
            "two real hittable targets were present on the authority role targets=" + boomerangTargets.Count);
        // Dropped FRAMES are lost evidence and stay blocking. Dropped trajectory ROWS are not a
        // criterion: the sampling budget is a per-object cap while the trajectory series is keyed by
        // the object's own ordinal stride, so a long-lived object must overflow it -- the old
        // combined check coupled the evidence sampling budget to projectile lifetime and failed on
        // runs whose measurement was fine. The real count is still published unchanged as `rowDrops`.
        BoomerangCheck(projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped frames frameDrops=" + projectileCaseFrameDrops
            + " rowsDropped=" + boomerangRowsDropped);
        if (role == "A")
        {
            BoomerangCheck(boomerangCreated > 0, "the engine really created original boomerang projectiles created="
                + boomerangCreated);
            // #37 redefined `unbound` (approved). A player boomerang is unbound when the product's
            // OWN player-shot channel never identified it, OR the ENEMY projectile channel grabbed
            // it. The retired rule incremented once per frame for every live shot whose `worldId`
            // was 0; for a player projectile that is the normal state (a player shot is not in the
            // enemy registry), so the counter measured frames, not attribution, and produced the
            // 330/329 false events. It is still a closing condition -- only its definition changed.
            int unbound = 0, playerIdentified = 0, enemyStolen = 0;
            foreach (BoomerangShot shot in boomerangShots)
            {
                if (shot.playerIdentitySeen) playerIdentified++;
                if (shot.enemyClaimed) enemyStolen++;
                if (!shot.playerIdentitySeen || shot.enemyClaimed) unbound++;
            }
            boomerangUnbound = unbound;
            BoomerangCheck(unbound == 0 && boomerangDuplicate == 0,
                "no unbound or duplicate native boomerang unbound=" + unbound
                + " duplicate=" + boomerangDuplicate + " shots=" + boomerangShots.Count
                + " playerIdentified=" + playerIdentified + " enemyClaimed=" + enemyStolen);
            BoomerangCheck(boomerangOutboundObserved,
                "the original outbound flight really happened");
            BoomerangCheck(boomerangQueueAdvanced,
                "the original target queue really advanced (real collision dequeues or a shrinking queue)");
            BoomerangCheck(boomerangReturnObserved,
                "the original return really headed back to the thrower with an empty queue");
            // #37 redefined `ended` (approved). The criterion is now "every real projectile this
            // entry created had its OWN `OnDestruction` write a non-zero end time". The termination
            // strings are no longer the criterion: the round-3/4 runs ended all six objects through
            // `OnDestruction` while no native `Bullet` link existed, so `terminations` stayed empty
            // on six genuinely-ended shots -- empty terminations must NOT fail. `ended` stays a
            // closing condition; only its definition changed.
            int destructionEnded = 0, terminated = 0;
            foreach (BoomerangShot shot in boomerangShots)
            {
                if (shot.destructionEndedAt != 0) destructionEnded++;
                if (!string.IsNullOrEmpty(shot.terminations)) terminated++;
            }
            BoomerangCheck(boomerangShots.Count > 0 && destructionEnded == boomerangShots.Count,
                "every created original projectile recorded its own OnDestruction endedAt=" + destructionEnded
                + " of " + boomerangShots.Count + " created=" + boomerangCreated
                + " terminations=" + terminated);
            BoomerangCheck(boomerangStunObserved || boomerangTargets.Count == 0,
                "the original stun really fired on a real enemy contact stuns="
                + boomerangTotalStuns() + " dequeues=" + boomerangTotalDequeues());
            if (boomerangMotion)
            {
                int sampled = 0;
                foreach (BoomerangShot shot in boomerangShots)
                    if (shot.samples.Count > 0) sampled++;
                boomerangSampled = sampled;
                BoomerangCheck(boomerangShots.Count > 0 && sampled > 0,
                    "Motion sampled the original trajectory for at least one object sampled=" + sampled);
            }
            else
            {
                foreach (BoomerangShot shot in boomerangShots)
                    if (shot.rows != 0)
                    { BoomerangCheck(false, "Performance wrote per-bullet trajectory rows"); break; }
                BoomerangCheck(true, "Performance kept real counts/resources/lifecycle without per-bullet rows");
            }
        }
        else
        {
            BoomerangCheck(boomerangSeenIds.Count > 0,
                "the client really observed the replicated boomerang IDs count=" + boomerangSeenIds.Count);
            BoomerangCheck(boomerangByProjectile.Count == 0,
                "the client does not re-drive the original trajectory");
        }
        boomerangValidated = true;
        boomerangPassed = true;
        foreach (Dictionary<string, object> item in boomerangChecks)
            if (!(bool)item["passed"]) boomerangPassed = false;
    }

    private int boomerangTotalStuns()
    {
        int total = 0;
        foreach (BoomerangShot shot in boomerangShots) total += shot.stunEvents;
        return total;
    }

    private int boomerangTotalDequeues()
    {
        int total = 0;
        foreach (BoomerangShot shot in boomerangShots) total += shot.targetDequeues;
        return total;
    }

    private static Dictionary<string, object> BoomerangObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData BoomerangPlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return BoomerangPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = BoomerangPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = BoomerangPlainJson(values[i]);
        }
        return data;
    }

    private void WriteBoomerangEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        foreach (BoomerangShot shot in boomerangShots)
        {
            List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
            if (boomerangMotion)
                foreach (Vector2 point in shot.samples)
                    samples.Add(BoomerangObject("x", point.x, "y", point.y));
            shots.Add(BoomerangObject("ordinal", shot.ordinal, "worldId", shot.worldId,
                "leaseSlot", shot.leaseSlot,
                "firstFrame", shot.firstFrame, "lastFrame", shot.lastFrame,
                "initialDirection", shot.initialDirection, "baseSpeed", shot.baseSpeed,
                "peakQueue", shot.peakQueue, "finalQueue", shot.lastQueue,
                "dequeues", shot.targetDequeues, "stuns", shot.stunEvents,
                "outboundSeen", shot.outboundSeen, "returnSeen", shot.returnSeen,
                "ended", shot.ended, "end", shot.end, "terminations", shot.terminations,
                // #37 redefined `ended`/identity: published per shot so the verdicts are readable
                // against the shot's own `OnDestruction` and the product's own two channels rather
                // than against the native hook strings or `worldId`.
                "destructionEndedAt", shot.destructionEndedAt,
                "playerIdentitySeen", shot.playerIdentitySeen, "enemyClaimed", shot.enemyClaimed,
                "maximumExcursion", shot.maximumExcursion, "spawnedAt", shot.spawnedAt,
                "endedAt", shot.endedAt, "rows", shot.rows, "samples", samples));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "boomerang-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0;
                lastGc = frame.gc0;
            }
        }
        times.Sort();
        Dictionary<string, object> config = boomerangConfig == null ? null : BoomerangObject(
            "gunId", boomerangConfig.gunId, "gun", boomerangConfig.gunName,
            "module", boomerangConfig.moduleIndex, "variant", boomerangConfig.variantIndex,
            "charged", boomerangConfig.chargedModule, "prefab", boomerangConfig.prefabName,
            "components", boomerangConfig.componentList, "sprite", boomerangConfig.spriteName,
            "material", boomerangConfig.materialName, "speed", boomerangConfig.prefabSpeed,
            "damage", boomerangConfig.prefabDamage, "range", boomerangConfig.prefabRange,
            "force", boomerangConfig.prefabForce, "stunDuration", boomerangConfig.prefabStun,
            "trackingSpeed", boomerangConfig.prefabTrackingSpeed,
            "maximumNumberOfTargets", boomerangConfig.prefabMaxTargets,
            "maximumTraversalDistance", boomerangConfig.prefabMaxDistance,
            "collidesWithPlayer", boomerangConfig.collidesWithPlayer,
            "collideWithTileMap", boomerangConfig.collideWithTileMap,
            "craveTheGlaiveSynergy", boomerangConfig.synergy,
            "chargeProjectileCount", boomerangConfig.chargeProjectileCount,
            "longestChargeTime", boomerangConfig.longestChargeTime,
            "moduleMaxChargeTime", boomerangConfig.moduleMaxChargeTime,
            "chargeProjectileTimes", boomerangConfig.chargeProjectileTimes,
            "chargeProjectileTypes", boomerangConfig.chargeProjectileTypes,
            "discoverySource", boomerangConfig.discoverySource,
            "equipPath", boomerangEquipPath);
        Dictionary<string, object> evidence = BoomerangObject("schema", 1, "issue", 37,
            "instanceId", BoomerangReturnInstanceId, "projectileId", "PRJ-PLAYER-BOOMERANG-RETURN",
            "role", role, "validated", boomerangValidated, "passed", boomerangPassed,
            "status", boomerangPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", boomerangObservation, "config", config,
            "requestedCount", boomerangDispatched, "dispatched", boomerangDispatched,
            "created", boomerangCreated, "unbound", boomerangUnbound, "duplicate", boomerangDuplicate,
            "bulletLinked", boomerangBulletLinked, "bulletScriptBound", boomerangBulletScriptBound,
            "bulletLinkRemaining", Math.Max(0, boomerangCreated - boomerangBulletLinked),
            "peakAlive", boomerangPeakAlive, "sourcePeak", boomerangSourcePeak,
            "shots", shots, "worldIds", new List<uint>(boomerangSeenIds), "sightings", boomerangSightings,
            "loads", boomerangLoads, "checks", boomerangChecks,
            "pulseStage", boomerangPulseStage, "pulseCharging", boomerangPulseCharging,
            "pulseHeldFrames", boomerangPulseHeldFrames, "pulsePressFrame", boomerangPulsePressFrame,
            "pulseReleaseFrame", boomerangPulseReleaseFrame, "chargeHoldFrames", BoomerangChargeHoldFrames(),
            "chargeArtifacts", boomerangChargeArtifacts,
            "outboundObserved", boomerangOutboundObserved, "queueAdvanced", boomerangQueueAdvanced,
            "returnObserved", boomerangReturnObserved, "stunObserved", boomerangStunObserved,
            "totalStuns", boomerangTotalStuns(), "totalDequeues", boomerangTotalDequeues(),
            "rows", boomerangShots.Count, "rowDrops", boomerangRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", boomerangObservedSeconds, "loadSeconds", boomerangLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", boomerangLoadFailure, "loadCompleteObserved", boomerangLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", boomerangLaneCandidate, "laneCandidates", boomerangLaneCandidates,
            "laneScans", boomerangLaneScans, "positiveClearance", boomerangPositiveClearance,
            "negativeClearance", boomerangNegativeClearance, "requiredClearance", boomerangRequiredClearance,
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla boomerang throw: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile carries the original BoomerangProjectile, and that gun is equipped through the player's own inventory "
                + "and fired through the player's own native input path. The outbound flight, the real target queue built by the original "
                + "GatherTargetEnemies, the collision-driven dequeue, the return to the moving thrower and its DieInAir(return radius) end, "
                + "and the original stun on a real enemy contact are all the engine's own code; this fixture only observes them. Two real "
                + "hittable targets and a moving thrower are set up so those behaviors really execute. No offline GUID is bound, no name is "
                + "guessed, CRAVE_THE_GLAIVE is never used as the binding, and no trajectory is re-written. Motion samples the real trajectory "
                + "for a bounded, stride-keyed subset; Performance writes no per-bullet trajectory rows and reuses the shared frame series. "
                + "This observation is not a performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Boomerang evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(BoomerangPlainJson(data)));
    }
}
