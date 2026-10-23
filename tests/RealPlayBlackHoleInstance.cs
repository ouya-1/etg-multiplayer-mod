// #47 (parent #23): the original vanilla BlackHoleDoer field. The gun, its charged ProjectileModule,
// the real projectile prefab and the BlackHoleDoer component on it are the originals; nothing here
// re-implements the pull, the bullet swallow, the enemy damage, the distortion pass or the retire.
//
// What the original component really does (Assembly-CSharp.dll, `BlackHoleDoer`, sha256
// B8B3CBBBEAF091004CF0CD1D7D65F040DB4591D14DDD0315ED5AC98137BC4149):
//   * Start (BlackHoleDoer.cs:97) -> builds its own `Brave/Internal/DistortionRadius` Material from
//     the three live distortion fields, seeds `_WaveCenter` with the sprite's own screen UV and
//     registers the material as an additional `Pixelator` render pass.
//   * Intro   -> Gradual (a real `introDuration` countdown) or Instant flips `m_currentPhase` to 1.
//   * Core    -> `LateUpdateCore` walks `PhysicsEngine.Instance.AllRigidbodies` (only entries whose
//     gameObject is active and whose `enabled` is true) and `StaticReferenceManager.AllDebris`, and
//     for anything whose sqr distance is inside `m_radiusSquared` it applies
//     `GetFrameAccelerationForRigidbody` as a velocity delta with a quadratic falloff. A projectile
//     inside `num < 4f` (sqrt < 2) centre is swallowed by its own `DieInAir()` when `destroysBullets`;
//     a projectile is taken off BulletScript control and re-aimed (`Direction`/`Speed`, and the
//     rigidbody's own `Velocity` rewritten from them). An engaged, non-boss `AIActor` inside
//     `damageRadius` takes `damageToEnemiesPerSecond * BraveTime.DeltaTime` through
//     `HealthHaver.ApplyDamage(..., DamageCategory.DamageOverTime)`, and a boss `return`s before the
//     pull.
//   * Outro   -> FadeAway (plays `black_hole_out_item_vfx` via `PlayAndDestroyObject` and lerps
//     `_Strength` to zero) or Nova (destroys its own GameObject on the next frame).
//   * OnDestroy -> `Pixelator.Instance.DeregisterAdditionalRenderPass(m_distortMaterial)`.
//   * A component on a `Projectile` additionally `DieInAir()`s itself once `m_elapsed > 9f`.
// So the pull, the swallow, the damage, the distortion lifecycle and the retire are all the engine's
// own code. This entry drives it through the real charged weapon release and observes it; it never
// writes a velocity, never re-aims a projectile and never damages anything itself.
//
// Boundaries (what this file does not claim)
//   * No offline prefab/GUID binding: the gun, module, charge variant, prefab, sprite, material, the
//     real component list and every runtime field are discovered from the *running*
//     `PickupObjectDatabase.Instance.Objects` by walking every Gun's normal and charged module
//     projectiles and keeping the ones whose `GetComponent<BlackHoleDoer>()` is the original
//     component. The published gunId is the one the database lookup really returned; the offline
//     discovery card's id 169 / PathID 2019954161538826389 / encounterGuid is never read here, and a
//     source field default is never published as the prefab's own value.
//   * The weapon is fired through the player's own native input path. The Black Hole Gun's module is
//     `ShootStyle.Charged` and only its last charge entry carries a projectile, so the drive is a
//     press / real-charge hold / release stage machine spread across whole frames, and the hold
//     length is derived from the module's own charge data. A single-frame pulse can never create it.
//   * Two peers compare the same authority moments by the projectiles' real world IDs, their visual
//     state, the real damage/collision path and the real end events. The client never re-drives the
//     field: it only observes the replicated objects.
//   * One real hittable non-boss enemy is spawned beside the field with normal damage and collision;
//     only the fixture's own health floor is raised so a run is not cut short. The player is placed
//     beside the field so the pull has a real in-range actor, and the fixture never writes a velocity.
//   * Performance never writes per-projectile trajectory rows; it keeps the real counts, the real
//     resource identity and the lifecycle, and reuses the shared low-overhead frame series.
//
// The measurement modes and the request parameters are the existing ones
// (`-etgm-projectile-observation Motion|Performance`) and the load is the existing
// `-etgm-projectile-count` schedule. Both are consumed by the drive below.
//
// NOT COVERED by this entry, stated honestly:
//   * `affectsPlayer` / `damageToPlayerPerSecond` - the field damages the *player* only through
//     `PlayerController`'s own damage path, and neither declared field is read anywhere in
//     `BlackHoleDoer` in this build (`affectsPlayer` is declared at BlackHoleDoer.cs:48 and never
//     referenced, `damageToPlayerPerSecond` likewise), so there is no native player-damage call to
//     observe. The player is only pulled, exactly as `AdjustRigidbodyVelocity` really does, and that
//     is what the pull check records.
//   * debris swallow (`AdjustDebrisVelocity` destroying debris inside `damageRadius`) - the H-tier
//     load spawns real shell-casing debris, which the component's own core loop really walks; whether
//     each one is destroyed depends on the field's own real damageRadius/pull and is published, not
//     asserted.
//   * enemy AI firing - the fixed incoming bullets are spawned through the target's own real
//     AIBulletBank entry at fixed positions/directions/times with the enemy AI disabled, so the
//     enemy's own attack decision code is not exercised.
//   * the Outer Limits / Hell synergy branches (`m_planetsEaten > 2`, `OuterLimitsVFX`,
//     `LateUpdateOutro_Nova`) - the discovery prefers and the checks require the plain, non-synergy
//     configuration, so those branches are deliberately not exercised.
//   * `IntroStyle.Instant` and the Nova outro - the discovered prefab's own style values are
//     published and the driver never changes them.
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
    private const string BlackHoleInstanceId = "black-hole-base-field";
    // The fixture's own margin on top of the measured original geometry. The required lane is
    // `radius` (the component's own real pull radius) + standoff + this margin; the margin is a
    // fixture choice and never a pass threshold for the component's behaviour.
    private const float BlackHoleFieldMargin = 4f;
    // Bounded per-object trajectory series (Motion only). The load may create many objects; the
    // series is capped and overflow is published as drops, never hidden.
    private const int BlackHoleMaximumSamples = 32;
    // A2: the fixed incoming projectile source. Each spawned bullet is a real original projectile
    // from the discovered enemy's own AIBulletBank (or the runtime-discovered real prefab fallback),
    // placed at this fixed distance around the live field centre and aimed at it; the enemy's own AI
    // never fires it. The distance/direction/timing are the same on every run of a tier.
    private const float BlackHoleIncomingDistance = 6f;
    // A1: a wall-clock margin on top of the discovered charge entry's own ChargeTime. The live module
    // accumulates BraveTime.DeltaTime per frame, so a wall-clock hold is frame-rate independent; this
    // is a fixture margin, never a pass threshold for the component.
    private const float BlackHoleChargeMarginSeconds = 0.35f;
    // B: the per-frame load series is bounded like the other evidence series; overflow is counted,
    // not silently dropped.
    private const int BlackHoleLoadSamplesMaximum = 20000;

    private bool BlackHoleMode { get { return projectileInstanceId == BlackHoleInstanceId; } }

    // The real runtime discovery result: the identity of the original black hole configuration.
    private sealed class BlackHoleConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public bool chargedModule;
        // The discovered module's own charge data, read from the live module rather than from any
        // decompiled default. A charged module creates nothing on the press (Gun.cs:4122-4127 only
        // accumulates while held) and the projectile is created only by the release path
        // (Gun.cs:4281+ -> ShootSingleProjectile), which returns a projectile only once `chargeTime`
        // reaches an entry's own ChargeTime (ProjectileModule.GetChargeProjectile:434). All three
        // stages therefore need real frames.
        public int chargeProjectileCount;
        public float longestChargeTime, moduleMaxChargeTime;
        // A1: the ChargeTime of the discovered charge entry that really carries the projectile. The
        // engine's release selects the entry by the live accumulated charge, and the earlier entries
        // of the live module carry no projectile at all, so this is the release threshold.
        public float chosenChargeTime;
        public string chargeProjectileTimes, chargeProjectileTypes;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce;
        public bool collidesWithPlayer, collideWithTileMap, isBulletScript;
        // Every field the original component's own behaviour reads, taken from the live prefab.
        public float prefabRadius, prefabDamageRadius, prefabGravitationalForce;
        public float prefabGravitationalForceActors, prefabDamageToEnemiesPerSecond;
        public float prefabIntroDuration, prefabCoreDuration, prefabOutroDuration;
        public float prefabDistortStrength, prefabDistortTimeScale, prefabDistortRadiusFactor;
        public int prefabIntroStyle, prefabOutroStyle;
        public bool prefabAffectsBullets, prefabDestroysBullets, prefabAffectsDebris, prefabDestroysDebris;
        public bool prefabAffectsEnemies, prefabAffectsPlayer;
        public float prefabDamageToPlayerPerSecond, prefabNovaForce;
        public bool prefabHasHellSynergy;
        public bool synergy;
        public string discoverySource;
        // The live component itself, so the checks compare the observed behaviour against the very
        // values the running component uses instead of against a second copy.
        public BlackHoleDoer component;
    }

    private sealed class BlackHoleField
    {
        public Projectile projectile;
        public BlackHoleDoer doer;
        public uint worldId;
        // Which real product table bound `worldId`: the player's own shot channel (`localPlayerShots`)
        // or, for the same read the sibling drivers make, the world projectile table. Published so the
        // receipt states the transport the identity really came from instead of leaving it assumed.
        public string identityChannel;
        public int ordinal, firstFrame, lastFrame;
        public int samples;
        public float radius, damageRadius, gravitationalForce, gravitationalForceActors;
        public float damageToEnemiesPerSecond, introDuration, coreDuration, outroDuration;
        public float distortStrength;
        public int introStyle, outroStyle;
        public bool destroysBullets, affectsEnemies, affectsDebris, affectsPlayer;
        public bool distortionRegistered, distortionWaveCenterUpdated;
        public bool coreStarted, outroStarted;
        public float firstWaveCenterX, firstWaveCenterY, lastWaveCenterX, lastWaveCenterY;
        public int waveCenterUpdates;
        public bool ended, visible;
        public string end, terminations;
        public Vector2 origin;
        public long spawnedAt, endedAt, registeredAt, deregisteredAt;
        public int swallowEvents, damageEvents, pullEvents;
        public float maximumDamageToEnemy;
        // B: the real seconds (from the observation window start) at which this field was created, so
        // the achieved cadence of the drive is published instead of assumed.
        public float spawnSeconds;
        public readonly List<Vector2> samplePoints = new List<Vector2>();
    }

    // B: one fixed pressure tier. The tier table in BlackHoleTierFor is the only place a load is
    // chosen; the driver never derives a tier from the measured result.
    private sealed class BlackHoleLoadTier
    {
        public string name;
        public int requestedFields, incomingTotal, incomingPerField, debris;
        // The fixed observation window of this tier.
        public int seconds;
    }

    private BlackHoleConfig blackHoleConfig;
    private readonly List<BlackHoleField> blackHoleFields = new List<BlackHoleField>();
    private readonly Dictionary<Projectile, BlackHoleField> blackHoleByProjectile =
        new Dictionary<Projectile, BlackHoleField>();
    private readonly Dictionary<Bullet, BlackHoleField> blackHoleByBullet =
        new Dictionary<Bullet, BlackHoleField>();
    private readonly List<GameObject> blackHoleSources = new List<GameObject>();
    private readonly List<AIActor> blackHoleTargets = new List<AIActor>();
    private AIActor blackHoleTargetPrefab;
    private string blackHoleTargetGuid, blackHoleTargetName;
    private readonly HashSet<uint> blackHoleSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> blackHoleFirstSeen = new Dictionary<uint, long>();
    private readonly List<Dictionary<string, object>> blackHoleSightings = new List<Dictionary<string, object>>();
    // The published sighting record of each observed id, so its own replica resource can be re-checked on
    // later frames instead of being judged by the single frame its table entry first appeared on.
    private readonly Dictionary<uint, Dictionary<string, object>> blackHoleSightingsById =
        new Dictionary<uint, Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> blackHoleChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> blackHoleLoads = new List<Dictionary<string, object>>();
    // The real distortion-pass lifecycle this entry's own material went through, keyed by material so
    // a pass another system registered can never be counted as this field's.
    private readonly HashSet<Material> blackHolePasses = new HashSet<Material>();
    // A distortion pass is registered in the component's own Start, which can run before
    // Projectile.Start hands this entry the field object. The material instance is unique to that
    // component, so a registration seen before its field exists is kept here and attributed as soon
    // as the field appears; a pass from another system can never satisfy the check.
    private readonly Dictionary<Material, long> blackHolePassRegistrations =
        new Dictionary<Material, long>();
    private bool blackHoleRunning, blackHoleMotion, blackHoleValidated, blackHolePassed;
    private bool blackHolePullObserved, blackHoleSwallowObserved, blackHoleDamageObserved;
    private bool blackHoleDistortionObserved, blackHoleRetireObserved, blackHoleCoreObserved;
    // The real end-of-load settlement: this peer's own read-back that the objects it created really
    // drained. It is a published boolean, not a fabricated exit.
    private bool blackHoleLoadCompleteObserved;
    private int blackHoleDispatched, blackHoleCreated, blackHoleUnbound, blackHoleDuplicate;
    // Distinct entries of the observed peer's own player-shot table whose replicated description does not
    // resolve to the black hole prefab. Counted so the sighting scan being narrowed to this ticket's own
    // object is visible in the receipt instead of being an unstated filter.
    private readonly HashSet<ulong> blackHoleForeignKeys = new HashSet<ulong>();
    private int blackHoleForeignShots;
    private int blackHolePeakAlive, blackHoleSourcePeak, blackHoleRowsDropped, blackHoleSampled;
    private int blackHoleMotionStride, blackHolePullEvents, blackHoleSwallowEvents, blackHoleDamageEvents;
    private int blackHolePassRegistered, blackHolePassDeregistered;
    private float blackHoleMaximumDamageToEnemy;
    // The real input drive this entry uses on the discovered weapon. The engine reads
    // `forceFire`/`forceFireDown`/`forceFireUp` exactly once per PlayerController Update
    // (decompiled/PlayerController.cs:8434/8456/8481), so the drive is a stage machine spread across
    // frames and never a press+release inside one synchronous call. The stage, the frames each stage
    // was really held, the frame each stage was written and whether the engine's own `Gun.IsCharging`
    // was ever true are all published, so a run where the press never reached the weapon can be told
    // apart from a real release.
    private int blackHolePulseStage, blackHolePulseFrames, blackHolePulseHeldFrames;
    private int blackHolePulsePressFrame, blackHolePulseReleaseFrame;
    private bool blackHolePulseCharging, blackHolePulseReleased;
    private int blackHoleChargeArtifacts;

    // A1: the engine's own accumulated charge (read from the live gun's module data) and the release
    // identity. A release that has not passed the discovered charge entry's own ChargeTime selects an
    // earlier entry - the live module's earlier entries carry no projectile at all - and creates
    // nothing, so the drive waits on this value instead of on a frame guess.
    private float blackHoleChargeAtRelease, blackHoleChargePeak;
    private float blackHoleChargeStageStart;
    private bool blackHoleChargeReady;
    // A1: the run-level charge observations. The per-pulse values above are reset when the next press
    // starts, so the last pulse of a run could read false even though the engine really charged and
    // released before; these are never reset inside the run.
    private bool blackHoleChargingSeen, blackHoleChargeReadySeen;
    private int blackHoleReleases, blackHoleReleasesReady;
    private float blackHoleChargeAtReleaseMaximum;
    // B: the real drive cadence. The engine's own reload/cooldown are read live, and every created
    // field records the seconds it appeared at inside the window, so the achieved tier cadence is
    // published instead of assumed.
    private float blackHoleChargeMin, blackHoleCycleFirstSpawn, blackHoleCycleLastSpawn;
    private int blackHoleCycleSamples;

    // A2/B: the fixed incoming source, the fixed pressure tier and the real per-frame load series.
    private BlackHoleLoadTier blackHoleTier;
    private AIBulletBank blackHoleBank;
    private string blackHoleBankEntry, blackHoleBulletSource;
    private GameObject blackHoleBulletPrefab;
    private readonly List<GameObject> blackHoleIncoming = new List<GameObject>();
    private readonly HashSet<Projectile> blackHoleIncomingProjectiles = new HashSet<Projectile>();
    private readonly HashSet<int> blackHoleIncomingFields = new HashSet<int>();
    private readonly List<Dictionary<string, object>> blackHoleIncomingWaves =
        new List<Dictionary<string, object>>();
    private int blackHoleIncomingSpawned, blackHoleIncomingSwallowed;
    private GameObject blackHoleDebrisPrefab;
    private string blackHoleDebrisSource;
    private int blackHoleDebrisRequested, blackHoleDebrisSpawned, blackHoleDebrisDestroyed;
    private bool blackHoleDebrisUnavailable;
    private readonly List<GameObject> blackHoleDebris = new List<GameObject>();
    private readonly List<Dictionary<string, object>> blackHoleLoadSamples =
        new List<Dictionary<string, object>>();
    private int blackHolePeakRigidbodies, blackHolePeakDebris, blackHolePeakFields, blackHolePeakIncoming;
    private float blackHoleCoreWindowStart = -1f, blackHoleCoreWindowEnd = -1f;
    private int blackHoleSampledRows;
    private int blackHoleRequestedFields, blackHoleTargetFps;
    private float blackHoleRequestedSeconds;
    private Vector2 blackHolePulseAim;
    private float blackHoleObservedSeconds, blackHoleLoadSeconds;
    private string blackHoleLoadFailure, blackHoleObservation;
    private Vector2 blackHoleAxis, blackHoleFirePoint;
    private float blackHolePositiveClearance, blackHoleNegativeClearance, blackHoleRequiredClearance;
    private int blackHoleLaneCandidate, blackHoleLaneCandidates, blackHoleLaneScans;
    private PlayerController blackHolePlayer;
    private Gun blackHoleEquipped, blackHolePreviousGun;
    private bool blackHoleWeaponGranted;
    private string blackHoleEquipPath;
    private float blackHoleStartedAt, blackHoleFireAt;
    private static readonly FieldInfo BlackHolePhaseField =
        AccessTools.Field(typeof(BlackHoleDoer), "m_currentPhase");
    private static readonly FieldInfo BlackHoleMaterialField =
        AccessTools.Field(typeof(BlackHoleDoer), "m_distortMaterial");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry the
    // original BlackHoleDoer component. Nothing about the answer is restated offline: the id, the
    // module/variant slots, the prefab component list and the sprite/material names are read from the
    // running objects and published verbatim.
    private static bool DiscoverBlackHoleConfig(out BlackHoleConfig config, out string failure)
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
        BlackHoleConfig found = null;
        int matches = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex;
            int variantIndex;
            Projectile prefab;
            bool charged;
            if (!FindBlackHoleModule(gun, out moduleIndex, out variantIndex, out prefab, out charged)) continue;
            matches++;
            BlackHoleConfig candidate = DescribeBlackHoleConfig(gun, moduleIndex, variantIndex, prefab, charged);
            if (candidate == null)
            {
                failure = "the discovered black hole gun " + gun.name + " could not be described";
                return false;
            }
            // Prefer the plain configuration: a gun that only carries the component because of a
            // synergy path is not this entry's source, so a gun whose own Start would scale its field
            // is recorded but never chosen while a plain one exists.
            candidate.synergy = BlackHoleUsesSynergy(gun, candidate);
            if (found == null || (found.synergy && !candidate.synergy)) found = candidate;
        }
        if (found == null)
        {
            failure = "no running Gun carries the original BlackHoleDoer in any module";
            return false;
        }
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) carry it, " + (found.synergy
                ? "only a synergy-scaled configuration exists" : "plain configuration chosen");
        config = found;
        return true;
    }

    private static BlackHoleConfig DescribeBlackHoleConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, bool charged)
    {
        BlackHoleDoer native = prefab.GetComponent<BlackHoleDoer>();
        if (native == null) return null;
        BlackHoleConfig config = new BlackHoleConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.prefab = prefab;
        config.component = native;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.isBulletScript = prefab.IsBulletScript;
        ProjectileModule module = FindBlackHoleModuleObject(gun, moduleIndex);
        config.chargeProjectileCount = module == null || module.chargeProjectiles == null
            ? 0 : module.chargeProjectiles.Count;
        config.longestChargeTime = module == null ? 0f : module.LongestChargeTime;
        config.moduleMaxChargeTime = module == null ? 0f : module.maxChargeTime;
        if (module != null && module.chargeProjectiles != null)
        {
            StringBuilder times = new StringBuilder();
            StringBuilder types = new StringBuilder();
            for (int c = 0; c < module.chargeProjectiles.Count; c++)
            {
                ProjectileModule.ChargeProjectile entry = module.chargeProjectiles[c];
                if (c > 0) { times.Append(','); types.Append(','); }
                times.Append(entry == null ? "null"
                    : entry.ChargeTime.ToString("R", CultureInfo.InvariantCulture));
                types.Append(entry == null || entry.Projectile == null ? "null" : entry.Projectile.name);
            }
            config.chargeProjectileTimes = times.ToString();
            config.chargeProjectileTypes = types.ToString();
        }
        // A1: the ChargeTime of the entry the engine's own release will select once the charge has
        // really passed it. The live module's earlier entries carry no projectile at all; only the
        // discovered last entry does, so this value is the release threshold the drive must reach.
        if (charged && module != null && module.chargeProjectiles != null
            && variantIndex >= 0 && variantIndex < module.chargeProjectiles.Count
            && module.chargeProjectiles[variantIndex] != null)
            config.chosenChargeTime = module.chargeProjectiles[variantIndex].ChargeTime;
        // Every field the original behaviour reads is published as the live prefab carries it. None of
        // these is a source default: they are read off the running component.
        config.prefabRadius = native.radius;
        config.prefabDamageRadius = native.damageRadius;
        config.prefabGravitationalForce = native.gravitationalForce;
        config.prefabGravitationalForceActors = native.gravitationalForceActors;
        config.prefabDamageToEnemiesPerSecond = native.damageToEnemiesPerSecond;
        config.prefabIntroDuration = native.introDuration;
        config.prefabCoreDuration = native.coreDuration;
        config.prefabOutroDuration = native.outroDuration;
        config.prefabDistortStrength = native.distortStrength;
        config.prefabDistortTimeScale = native.distortTimeScale;
        config.prefabDistortRadiusFactor = native.distortRadiusFactor;
        config.prefabIntroStyle = (int)native.introStyle;
        config.prefabOutroStyle = (int)native.outroStyle;
        config.prefabAffectsBullets = native.affectsBullets;
        config.prefabDestroysBullets = native.destroysBullets;
        config.prefabAffectsDebris = native.affectsDebris;
        config.prefabDestroysDebris = native.destroysDebris;
        config.prefabAffectsEnemies = native.affectsEnemies;
        config.prefabAffectsPlayer = native.affectsPlayer;
        config.prefabDamageToPlayerPerSecond = native.damageToPlayerPerSecond;
        config.prefabNovaForce = native.novaForce;
        config.prefabHasHellSynergy = native.HasHellSynergy;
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

    // The gun's own module search: the original projectile can sit in any normal or charged module, so
    // every module is walked in order and every projectile in it is matched by its real component
    // rather than by a name.
    private static bool FindBlackHoleModule(Gun gun, out int moduleIndex, out int variantIndex,
        out Projectile prefab, out bool charged)
    {
        moduleIndex = -1;
        variantIndex = -1;
        prefab = null;
        charged = false;
        if (gun == null) return false;
        List<ProjectileModule> modules = BlackHoleModules(gun);
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule module = modules[m];
            // ORDER MATTERS: the charged list is searched FIRST. This entry measures the charged
            // path (its own check is `blackHoleConfig.chargedModule`, see ValidateBlackHole), and the
            // engine only ever fires a charged module's chargeProjectiles. Searching the plain list
            // first made the entry select a variant the gun never fires, so `created` stayed 0
            // (measured: gunId=169 Black_Hole_Gun, module=0 variant=0 charged=false, created=0).
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null
                        ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null && candidate.GetComponent<BlackHoleDoer>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = true; return true; }
                }
            if (module.projectiles != null)
                for (int v = 0; v < module.projectiles.Count; v++)
                {
                    Projectile candidate = module.projectiles[v];
                    if (candidate != null && candidate.GetComponent<BlackHoleDoer>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = false; return true; }
                }
        }
        return false;
    }

    // The same module walk as FindBlackHoleModule, returning the live module object itself so its own
    // charge data can be read instead of being guessed from the shoot style.
    private static ProjectileModule FindBlackHoleModuleObject(Gun gun, int moduleIndex)
    {
        if (gun == null || moduleIndex < 0) return null;
        List<ProjectileModule> modules = BlackHoleModules(gun);
        return moduleIndex < modules.Count ? modules[moduleIndex] : null;
    }

    private static List<ProjectileModule> BlackHoleModules(Gun gun)
    {
        List<ProjectileModule> modules = new List<ProjectileModule>();
        if (gun == null) return modules;
        if (gun.Volley != null && gun.Volley.projectiles != null)
            foreach (ProjectileModule module in gun.Volley.projectiles)
                if (module != null) modules.Add(module);
        if (gun.DefaultModule != null && !modules.Contains(gun.DefaultModule)) modules.Add(gun.DefaultModule);
        return modules;
    }

    // The original Start scales radius / damageRadius / gravitationalForceActors /
    // damageToEnemiesPerSecond and instantiates a synergy VFX when the holder has the component's own
    // HellSynergy. That scaling is a real part of the component, so a configuration that would take it
    // is recorded but a plain one is preferred as the binding.
    private static bool BlackHoleUsesSynergy(Gun gun, BlackHoleConfig config)
    {
        if (config == null || !config.prefabHasHellSynergy) return false;
        try { return gun.OwnerHasSynergy(config.component.HellSynergy); }
        catch (Exception) { return false; }
    }

    // The hittable target comes from the running EnemyDatabase, never an offline GUID. An ordinary,
    // non-companion enemy that carries a real health haver (so the original DamageOverTime branch has
    // somewhere to land) is the only kind accepted; a boss is refused because the original
    // AdjustRigidbodyVelocity returns before pulling a boss. The chosen GUID and name are published
    // verbatim.
    private static bool FindBlackHoleTarget(out AIActor prefab, out string guid, out string name, out string failure)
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
        AIActor fallbackPrefab = null;
        string fallbackGuid = null, fallbackName = null;
        for (int i = 0; i < entries.Count; i++)
        {
            EnemyDatabaseEntry entry = entries[i];
            if (entry == null || entry.myGuid == null || entry.myGuid.Length == 0) continue;
            AIActor candidate;
            try { candidate = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (candidate == null) continue;
            if (candidate.healthHaver == null || candidate.specRigidbody == null) continue;
            if (candidate.GetComponent<CompanionController>() != null) continue;
            // A boss is not this entry's target: the original component refuses to pull one, so a boss
            // could never exercise the real enemy branch.
            if (candidate.healthHaver.IsBoss) continue;
            if (fallbackPrefab == null)
            {
                fallbackPrefab = candidate;
                fallbackGuid = entry.myGuid;
                fallbackName = entry.name;
            }
            // A2: the fixed incoming projectiles come from this enemy's own real AIBulletBank, so a
            // target whose own bank carries a real original projectile entry is preferred; the AI
            // itself stays disabled and never decides to fire.
            if (BlackHoleUsableBankEntry(candidate.bulletBank) != null)
            {
                prefab = candidate;
                guid = entry.myGuid;
                name = entry.name;
                return true;
            }
        }
        if (fallbackPrefab != null)
        {
            prefab = fallbackPrefab;
            guid = fallbackGuid;
            name = fallbackName;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver and a spec rigidbody";
        return false;
    }

    // A2: the bank entry this fixture can really spawn as a fixed incoming projectile. It has to be
    // a real original projectile from the live enemy bank (no BulletScript, so its own end path is the
    // plain Projectile path and its own object carries a spec rigidbody) and it must not need the
    // enemy's AI to fire it.
    private static AIBulletBank.Entry BlackHoleUsableBankEntry(AIBulletBank bank)
    {
        if (bank == null || bank.Bullets == null) return null;
        for (int i = 0; i < bank.Bullets.Count; i++)
        {
            AIBulletBank.Entry entry = bank.Bullets[i];
            if (entry == null || entry.BulletObject == null) continue;
            if (String.IsNullOrEmpty(entry.Name)) continue;
            if (entry.rampBullets) continue;
            Projectile projectile = entry.BulletObject.GetComponent<Projectile>();
            if (projectile == null || projectile.specRigidbody == null) continue;
            if (entry.BulletObject.GetComponent<BulletScriptBehavior>() != null) continue;
            // The spawned bullet has to really move: the component only adjusts a projectile whose own
            // velocity is non-zero, so a pooled override with speed 0 could never enter its pull. The
            // effective speed is the entry's own override when it has one.
            if (entry.OverrideProjectile && entry.ProjectileData == null) continue;
            float effectiveSpeed = entry.OverrideProjectile
                ? entry.ProjectileData.speed : projectile.baseData.speed;
            if (effectiveSpeed <= 0f) continue;
            return entry;
        }
        return null;
    }

    // B: the fixed pressure tiers. Only the two ticket commands are tier-mapped:
    //   L: -Fields 6,  fixed incoming 12 (2 per field), debris 0
    //   H: -Fields 12, fixed incoming 48 (4 per field), debris 32
    // Any other -Fields value keeps its own field count but adds no incoming/debris load and is
    // published as "unmapped", so a tier can never be guessed from a different request.
    private static BlackHoleLoadTier BlackHoleTierFor(int requestedFields)
    {
        BlackHoleLoadTier tier = new BlackHoleLoadTier();
        tier.requestedFields = requestedFields;
        if (requestedFields == 6)
        {
            tier.name = "L"; tier.incomingTotal = 12; tier.incomingPerField = 2; tier.debris = 0;
            tier.seconds = 20;
        }
        else if (requestedFields == 12)
        {
            // Lead ruling 2026-10-20: the approved H tier keeps 12 fields / 48 incoming / 32 debris;
            // only its observation window is 40s (the window parameter was corrected from 30s) so the
            // real charged module's reload+cooldown+charge chain can fit all 12 shots.
            tier.name = "H"; tier.incomingTotal = 48; tier.incomingPerField = 4; tier.debris = 32;
            tier.seconds = 40;
        }
        else
        {
            tier.name = "unmapped"; tier.incomingTotal = 0; tier.incomingPerField = 0; tier.debris = 0;
        }
        return tier;
    }

    // A1: the engine's own accumulated charge of the equipped gun's discovered module, read from the
    // live RuntimeModuleData rather than assumed from the frame count. A module whose data cannot be
    // read returns -1 and the drive falls back to its bounded frame/wall-clock release guard.
    private float BlackHoleLiveChargeTime()
    {
        try
        {
            if (blackHoleEquipped == null || blackHoleConfig == null) return -1f;
            Dictionary<ProjectileModule, ModuleShootData> data = blackHoleEquipped.RuntimeModuleData;
            if (data == null) return -1f;
            ProjectileModule module = FindBlackHoleModuleObject(blackHoleEquipped, blackHoleConfig.moduleIndex);
            if (module == null) return -1f;
            ModuleShootData shootData;
            if (!data.TryGetValue(module, out shootData) || shootData == null) return -1f;
            return shootData.chargeTime;
        }
        catch (Exception) { return -1f; }
    }

    // B: the engine's own reload time and the discovered module's own cooldown, read live. They are
    // only used to bound the pulse's hang guard and are published, so the achieved cadence can be read
    // against the engine's real numbers instead of being assumed.
    private float BlackHoleReloadSeconds()
    {
        try { return blackHoleEquipped == null ? 0f : Mathf.Max(0f, blackHoleEquipped.reloadTime); }
        catch (Exception) { return 0f; }
    }

    private float BlackHoleModuleCooldownSeconds()
    {
        try
        {
            if (blackHoleEquipped == null || blackHoleConfig == null) return 0f;
            ProjectileModule module = FindBlackHoleModuleObject(blackHoleEquipped, blackHoleConfig.moduleIndex);
            return module == null ? 0f : Mathf.Max(0f, module.cooldownTime);
        }
        catch (Exception) { return 0f; }
    }

    private float BlackHoleChargeGuardSeconds()
    {
        float chosen = blackHoleConfig == null ? 0.4f : blackHoleConfig.chosenChargeTime;
        float chain = Mathf.Max(BlackHoleReloadSeconds(), BlackHoleModuleCooldownSeconds());
        return Mathf.Clamp(chosen + chain + 1f, chosen + BlackHoleChargeMarginSeconds, 8f);
    }

    // A2: bind the fixed incoming projectile source. Preferred is the spawned target's own real
    // AIBulletBank entry, so the bullet has the enemy as its origin. The fallback is a real original
    // projectile prefab discovered from the running EnemyDatabase, spawned directly; the identity of
    // the source is published either way and never fabricated.
    private void BindBlackHoleIncoming(AIActor target)
    {
        blackHoleBank = target == null ? null : target.bulletBank;
        AIBulletBank.Entry entry = BlackHoleUsableBankEntry(blackHoleBank);
        if (entry != null)
        {
            blackHoleBankEntry = entry.Name;
            blackHoleBulletPrefab = entry.BulletObject;
            Projectile projectile = entry.BulletObject.GetComponent<Projectile>();
            blackHoleBulletSource = "target AIBulletBank(" + target.name + ") entry " + entry.Name
                + " prefab " + entry.BulletObject.name
                + " speed " + (entry.OverrideProjectile ? entry.ProjectileData.speed
                    : projectile.baseData.speed).ToString("R", CultureInfo.InvariantCulture)
                + " damage " + projectile.baseData.damage.ToString("R", CultureInfo.InvariantCulture);
            Log("BLACKHOLE incoming-source " + blackHoleBulletSource);
            return;
        }
        // The target's own bank cannot provide one: fall back to a real original projectile prefab
        // discovered from another running EnemyDatabase entry's bank. The prefab is the original; the
        // owner is the spawned target so the bullet belongs to this scene.
        if (!EnemyDatabase.HasInstance || EnemyDatabase.Instance.Entries == null)
        {
            blackHoleBulletSource = null;
            Log("BLACKHOLE incoming-source unavailable: no running enemy bank carries a spawnable original projectile");
            return;
        }
        List<EnemyDatabaseEntry> entries = EnemyDatabase.Instance.Entries;
        for (int i = 0; i < entries.Count; i++)
        {
            EnemyDatabaseEntry databaseEntry = entries[i];
            if (databaseEntry == null || databaseEntry.myGuid == null || databaseEntry.myGuid.Length == 0) continue;
            AIActor actor;
            try { actor = databaseEntry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (actor == null || actor == target) continue;
            AIBulletBank.Entry fallback = BlackHoleUsableBankEntry(actor.bulletBank);
            if (fallback == null) continue;
            blackHoleBank = null;
            blackHoleBankEntry = fallback.Name;
            blackHoleBulletPrefab = fallback.BulletObject;
            Projectile projectile = fallback.BulletObject.GetComponent<Projectile>();
            blackHoleBulletSource = "EnemyDatabase entry " + databaseEntry.name + " guid "
                + databaseEntry.myGuid + " bank entry " + fallback.Name + " prefab "
                + fallback.BulletObject.name
                + " speed " + projectile.baseData.speed.ToString("R", CultureInfo.InvariantCulture)
                + " damage " + projectile.baseData.damage.ToString("R", CultureInfo.InvariantCulture);
            Log("BLACKHOLE incoming-source " + blackHoleBulletSource);
            return;
        }
        blackHoleBulletSource = null;
        Log("BLACKHOLE incoming-source unavailable: no running enemy bank carries a spawnable original projectile");
    }

    private GameObject SpawnBlackHoleBullet(Vector2 position, float direction)
    {
        if (blackHoleBulletPrefab == null) return null;
        if (blackHoleBank != null)
            return blackHoleBank.CreateProjectileFromBank(position, direction, blackHoleBankEntry);
        GameObject bullet = SpawnManager.SpawnProjectile(blackHoleBulletPrefab,
            new Vector3(position.x, position.y, 0f), Quaternion.Euler(0f, 0f, direction));
        if (bullet == null) return null;
        Projectile projectile = bullet.GetComponent<Projectile>();
        if (projectile != null)
        {
            if (blackHoleTargets.Count > 0)
                projectile.SetOwnerSafe(blackHoleTargets[0], blackHoleTargets[0].name);
            projectile.SendInDirection(BraveMathCollege.DegreesToVector(direction), false);
        }
        return bullet;
    }

    // A2: the tier's fixed incoming projectiles for one real field, placed at fixed angles around the
    // field's own live centre and aimed at it. The field's own pull then really drags them into its
    // centre, where the component's own DieInAir swallows them. Nothing here invents a swallow.
    private void SpawnBlackHoleIncoming(BlackHoleField field)
    {
        if (field == null || field.projectile == null) return;
        if (blackHoleTier == null || blackHoleTier.incomingPerField <= 0) return;
        if (blackHoleBulletPrefab == null) return;
        if (!blackHoleIncomingFields.Add(field.ordinal)) return;
        Vector2 center = field.projectile.specRigidbody == null
            ? field.projectile.transform.position.XY() : field.projectile.specRigidbody.UnitCenter;
        int spawned = 0;
        for (int i = 0; i < blackHoleTier.incomingPerField; i++)
        {
            float angle = 45f + i * 90f;
            Vector2 direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            Vector2 position = center + direction * BlackHoleIncomingDistance;
            Vector2 toCenter = center - position;
            float facing = Mathf.Atan2(toCenter.y, toCenter.x) * Mathf.Rad2Deg;
            GameObject bullet = null;
            try { bullet = SpawnBlackHoleBullet(position, facing); }
            catch (Exception error)
            {
                Log("BLACKHOLE incoming spawn failed field=" + field.ordinal + " error="
                    + error.GetType().Name + ": " + error.Message);
            }
            if (bullet == null) continue;
            blackHoleIncoming.Add(bullet);
            Projectile projectile = bullet.GetComponent<Projectile>();
            if (projectile != null) blackHoleIncomingProjectiles.Add(projectile);
            blackHoleIncomingSpawned++;
            spawned++;
        }
        blackHoleIncomingWaves.Add(BlackHoleObject("ordinal", field.ordinal,
            "frame", Time.frameCount, "at", Time.realtimeSinceStartup,
            "requested", blackHoleTier.incomingPerField, "spawned", spawned,
            "centerX", center.x, "centerY", center.y));
        Log("BLACKHOLE incoming field=" + field.ordinal + " spawned=" + spawned + "/"
            + blackHoleTier.incomingPerField + " center=" + Vec(center));
    }

    // B: the real debris load. The prefab is a real shell casing from the running database (equipped
    // gun first, then any gun, then an enemy bank shell prefab); every spawned object is original
    // debris and is registered in StaticReferenceManager.AllDebris by DebrisObject's own Awake.
    private void BindBlackHoleDebris()
    {
        if (blackHoleTier == null || blackHoleTier.debris <= 0) return;
        if (blackHolePlayer != null && blackHolePlayer.CurrentGun != null
            && blackHolePlayer.CurrentGun.shellCasing != null)
        {
            blackHoleDebrisPrefab = blackHolePlayer.CurrentGun.shellCasing;
            blackHoleDebrisSource = "equipped gun shellCasing " + blackHoleDebrisPrefab.name;
            return;
        }
        if (PickupObjectDatabase.HasInstance && PickupObjectDatabase.Instance.Objects != null)
        {
            List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
            for (int i = 0; i < objects.Count; i++)
            {
                Gun gun = objects[i] as Gun;
                if (gun == null || gun.shellCasing == null) continue;
                blackHoleDebrisPrefab = gun.shellCasing;
                blackHoleDebrisSource = "PickupObjectDatabase gun " + gun.PickupObjectId + " "
                    + gun.name + " shellCasing " + blackHoleDebrisPrefab.name;
                return;
            }
        }
        if (blackHoleTargets.Count > 0 && blackHoleTargets[0].bulletBank != null
            && blackHoleTargets[0].bulletBank.Bullets != null)
        {
            List<AIBulletBank.Entry> bullets = blackHoleTargets[0].bulletBank.Bullets;
            for (int i = 0; i < bullets.Count; i++)
            {
                AIBulletBank.Entry entry = bullets[i];
                if (entry == null || entry.ShellPrefab == null) continue;
                blackHoleDebrisPrefab = entry.ShellPrefab;
                blackHoleDebrisSource = "target AIBulletBank entry " + entry.Name + " ShellPrefab "
                    + entry.ShellPrefab.name;
                return;
            }
        }
        blackHoleDebrisUnavailable = true;
        Log("BLACKHOLE debris unavailable: no running gun or enemy bank carries a real shell prefab");
    }

    private void SpawnBlackHoleDebris(Vector2 center)
    {
        if (blackHoleDebrisPrefab == null || blackHoleTier == null || blackHoleTier.debris <= 0) return;
        for (int i = 0; i < blackHoleTier.debris; i++)
        {
            float angle = i * (360f / Mathf.Max(1f, blackHoleTier.debris));
            float radius = 3f + (i % 4) * 1.25f;
            Vector2 direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            Vector2 position = center + direction * radius;
            GameObject debris = null;
            try
            {
                debris = SpawnManager.SpawnDebris(blackHoleDebrisPrefab,
                    new Vector3(position.x, position.y, -0.05f), Quaternion.identity);
            }
            catch (Exception error)
            {
                Log("BLACKHOLE debris spawn failed index=" + i + " error="
                    + error.GetType().Name + ": " + error.Message);
            }
            if (debris == null) continue;
            blackHoleDebris.Add(debris);
            blackHoleDebrisSpawned++;
        }
        Log("BLACKHOLE debris spawned=" + blackHoleDebrisSpawned + "/" + blackHoleTier.debris
            + " source=" + (blackHoleDebrisSource ?? "unavailable"));
    }

    private int CountBlackHoleDebrisDestroyed()
    {
        int destroyed = 0;
        for (int i = 0; i < blackHoleDebris.Count; i++)
            if (blackHoleDebris[i] == null) destroyed++;
        return destroyed;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallBlackHoleDiagnostics(Harmony observation)
    {
        if (!BlackHoleMode) return;
        blackHoleMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        blackHoleObservation = blackHoleMotion ? "Motion" : "Performance";
        // Real projectiles are created by the engine's own fire path, so the capture hook is the real
        // Projectile pool's own creation entry point, exactly like the other instance entries.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleAfterStart"));
        // The original component's own end path: Bullet.Vanish -> BulletManager.DestroyBullet and the
        // native termination path are the real ends.
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet",
                new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleBeforeTermination"));
        // The original distortion lifecycle and the original enemy damage call. Both are read-only
        // postfixes: they never replace a return value and never change an argument.
        observation.Patch(AccessTools.Method(typeof(Pixelator), "RegisterAdditionalRenderPass",
                new Type[] { typeof(Material) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleAfterRegisterPass"));
        observation.Patch(AccessTools.Method(typeof(Pixelator), "DeregisterAdditionalRenderPass",
                new Type[] { typeof(Material) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleAfterDeregisterPass"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleAfterApplyDamage"));
        // The original swallow path: the component's own `projectile.DieInAir()` inside its centre.
        observation.Patch(AccessTools.Method(typeof(Projectile), "DieInAir"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "BlackHoleBeforeDieInAir"));
    }

    public static void BlackHoleAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blackHoleRunning || __instance == null) return;
        if (__instance.GetComponent<BlackHoleDoer>() == null) return;
        p.OnBlackHoleProjectile(__instance);
    }

    private void OnBlackHoleProjectile(Projectile projectile)
    {
        if (blackHoleByProjectile.ContainsKey(projectile)) { blackHoleDuplicate++; return; }
        BlackHoleDoer native = projectile.GetComponent<BlackHoleDoer>();
        BlackHoleField field = new BlackHoleField();
        field.projectile = projectile;
        field.doer = native;
        field.ordinal = blackHoleFields.Count;
        field.origin = projectile.transform.position.XY();
        field.firstFrame = Time.frameCount;
        field.spawnedAt = Stopwatch.GetTimestamp();
        field.spawnSeconds = blackHoleStartedAt <= 0f ? 0f
            : Mathf.Max(0f, Time.realtimeSinceStartup - blackHoleStartedAt);
        if (blackHoleCycleSamples == 0) blackHoleCycleFirstSpawn = field.spawnSeconds;
        blackHoleCycleLastSpawn = field.spawnSeconds;
        blackHoleCycleSamples++;
        field.visible = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy;
        // Every published value is read off the live component on the projectile the engine just
        // created, so the checks compare the observed behaviour with the object that drove it.
        field.radius = native.radius;
        field.damageRadius = native.damageRadius;
        field.gravitationalForce = native.gravitationalForce;
        field.gravitationalForceActors = native.gravitationalForceActors;
        field.damageToEnemiesPerSecond = native.damageToEnemiesPerSecond;
        field.introDuration = native.introDuration;
        field.coreDuration = native.coreDuration;
        field.outroDuration = native.outroDuration;
        field.distortStrength = native.distortStrength;
        field.introStyle = (int)native.introStyle;
        field.outroStyle = (int)native.outroStyle;
        field.destroysBullets = native.destroysBullets;
        field.affectsEnemies = native.affectsEnemies;
        field.affectsDebris = native.affectsDebris;
        field.affectsPlayer = native.affectsPlayer;
        blackHoleFields.Add(field);
        blackHoleByProjectile.Add(projectile, field);
        // The component may have registered its pass before this field was visible (Start order inside
        // one GameObject is not guaranteed), so a pending registration is claimed here.
        AttributeBlackHoleDistortion();
        // The native `Bullet` a real projectile is driven by only becomes reachable after
        // `BulletScriptBehavior.Initialize` runs, so the link is attempted here and again at every
        // observation and end event. If it can never be made the field stays out of the map: no
        // `Bullet` is invented, nothing throws, and no check's counter moves - it is only published as
        // a gap.
        RegisterBlackHoleBullet(field);
        blackHoleSources.Add(projectile.gameObject);
        blackHoleCreated++;
        // Attribution, not a second way to fire: every real creation the entry sees is counted, and
        // one that appears before this drive ever released the trigger is counted separately, so a
        // creation the drive did not cause can never be read as a success of the drive.
        if (!blackHolePulseReleased) blackHoleChargeArtifacts++;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (blackHoleRunning && field.endedAt == 0)
            {
                field.endedAt = Stopwatch.GetTimestamp();
                field.lastFrame = Time.frameCount;
            }
            // Fallback only: the field's own DieInAir is the primary end event; this catches a field
            // destroyed by any other real path so its end is never left unobserved.
            if (blackHoleRunning && !field.ended)
                RecordBlackHoleTermination(null, ending == null ? projectile : ending,
                    "projectile_destroyed", null);
        };
        Log("BLACKHOLE spawn ordinal=" + field.ordinal + " prefab=" + projectile.name
            + " gun=" + blackHoleConfig.gunId + " module=" + blackHoleConfig.moduleIndex
            + " variant=" + blackHoleConfig.variantIndex
            + " radius=" + native.radius.ToString("R", CultureInfo.InvariantCulture)
            + " damageRadius=" + native.damageRadius.ToString("R", CultureInfo.InvariantCulture)
            + " gravity=" + native.gravitationalForce.ToString("R", CultureInfo.InvariantCulture)
            + " gravityActors=" + native.gravitationalForceActors.ToString("R", CultureInfo.InvariantCulture)
            + " dps=" + native.damageToEnemiesPerSecond.ToString("R", CultureInfo.InvariantCulture)
            + " core=" + native.coreDuration.ToString("R", CultureInfo.InvariantCulture)
            + " introStyle=" + native.introStyle + " outroStyle=" + native.outroStyle
            + " destroysBullets=" + native.destroysBullets + " affectsEnemies=" + native.affectsEnemies
            + " bulletScript=" + projectile.IsBulletScript + " player=" + projectile.collidesWithPlayer
            + " tiles=" + (projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap));
    }

    private bool RegisterBlackHoleBullet(BlackHoleField field)
    {
        if (field == null || field.projectile == null) return false;
        BulletScriptBehavior behaviour = field.projectile.GetComponent<BulletScriptBehavior>();
        if (behaviour == null || behaviour.bullet == null) return false;
        blackHoleByBullet[behaviour.bullet] = field;
        return true;
    }

    public static void BlackHoleBeforeVanish(Bullet deadBullet)
    {
        // `AIBulletBank.DestroyBullet(deadBullet, suppressInAirEffects)`: the bullet is the authority,
        // and the field is attributed through the bullet's own identity or its own projectile.
        if (instance != null) instance.RecordBlackHoleTermination(deadBullet, null, "script_vanish", null);
    }

    public static void BlackHoleBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        // `BulletScriptBehavior.HandleBulletDestruction`: the behaviour is a per-projectile component,
        // so its own `projectile` still identifies the field even after `bullet` was detached.
        if (instance == null || __instance == null) return;
        instance.RecordBlackHoleTermination(__instance.bullet, __instance.projectile,
            "native_termination", destroyType.ToString());
    }

    // The original component's own distortion pass registration. The component registers in its own
    // Start, which can run before Projectile.Start hands this entry the field object, so the pass is
    // remembered by the material instance the component itself created and attributed as soon as the
    // field exists. Only a material that really belongs to one of this entry's own fields is counted,
    // so a pass from another system can never satisfy the check.
    public static void BlackHoleAfterRegisterPass(Material pass)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blackHoleRunning || pass == null) return;
        if (!p.blackHolePassRegistrations.ContainsKey(pass))
            p.blackHolePassRegistrations[pass] = Stopwatch.GetTimestamp();
        p.AttributeBlackHoleDistortion();
    }

    private void AttributeBlackHoleDistortion()
    {
        if (BlackHoleMaterialField == null) return;
        foreach (BlackHoleField field in blackHoleFields)
        {
            if (field.distortionRegistered || field.doer == null) continue;
            Material material = BlackHoleMaterialField.GetValue(field.doer) as Material;
            if (material == null) continue;
            long registeredAt;
            if (!blackHolePassRegistrations.TryGetValue(material, out registeredAt)) continue;
            field.distortionRegistered = true;
            field.registeredAt = registeredAt;
            blackHolePasses.Add(material);
            blackHolePassRegistered++;
            blackHoleDistortionObserved = true;
        }
    }

    public static void BlackHoleAfterDeregisterPass(Material pass)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blackHoleRunning || pass == null) return;
        p.blackHolePassRegistrations.Remove(pass);
        if (!p.blackHolePasses.Remove(pass)) return;
        foreach (BlackHoleField field in p.blackHoleFields)
        {
            if (field.doer == null) continue;
            Material material = BlackHoleMaterialField == null ? null
                : BlackHoleMaterialField.GetValue(field.doer) as Material;
            if (material == null || !object.ReferenceEquals(material, pass)) continue;
            field.deregisteredAt = Stopwatch.GetTimestamp();
            p.blackHolePassDeregistered++;
            p.blackHoleRetireObserved = true;
            return;
        }
    }

    // The original enemy damage path. A real damage event is an ApplyDamage call whose target is one of
    // this entry's own real spawned targets and which arrives while one of this entry's own fields is
    // in its core phase. The fixture never calls ApplyDamage on the target itself.
    public static void BlackHoleAfterApplyDamage(HealthHaver __instance, float damage, Vector2 direction,
        DamageCategory damageCategory)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blackHoleRunning || __instance == null) return;
        // The original component's own damage call is exactly the DamageOverTime one it passes at
        // BlackHoleDoer.cs:254, so anything else is not this field's damage.
        if (damageCategory != DamageCategory.DamageOverTime) return;
        AIActor actor = __instance.aiActor;
        if (actor == null) return;
        bool own = false;
        foreach (AIActor target in p.blackHoleTargets)
            if (target == actor) { own = true; break; }
        if (!own) return;
        foreach (BlackHoleField field in p.blackHoleFields)
        {
            if (field.endedAt != 0 || field.projectile == null) continue;
            if (!field.coreStarted) continue;
            field.damageEvents++;
            field.maximumDamageToEnemy = Mathf.Max(field.maximumDamageToEnemy, damage);
            p.blackHoleDamageEvents++;
            p.blackHoleMaximumDamageToEnemy = Mathf.Max(p.blackHoleMaximumDamageToEnemy, damage);
            p.blackHoleDamageObserved = true;
            float distance = Vector2.Distance(actor.CenterPosition, field.projectile.transform.position.XY());
            p.Log("BLACKHOLE damage ordinal=" + field.ordinal + " actor=" + actor.name
                + " guid=" + actor.EnemyGuid + " damage=" + damage.ToString("R", CultureInfo.InvariantCulture)
                + " distance=" + distance.ToString("R", CultureInfo.InvariantCulture)
                + " dps=" + field.damageToEnemiesPerSecond.ToString("R", CultureInfo.InvariantCulture)
                + " damageRadius=" + field.damageRadius.ToString("R", CultureInfo.InvariantCulture));
            return;
        }
    }

    // A real swallow is the original component calling DieInAir on a projectile inside its own
    // `sqrt(sqr) < 2` centre. Only a projectile that is really inside one of this entry's own fields
    // counts, and a field is never one of them (the component refuses a projectile that carries
    // another BlackHoleDoer).
    public static void BlackHoleBeforeDieInAir(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.blackHoleRunning || __instance == null) return;
        // The field's own projectile really ends through its own DieInAir (BlackHoleDoer.cs:24-27 calls
        // it once m_elapsed > 9 or on hit); the AI bullet-bank and BulletScriptBehaviour end hooks only
        // fire for enemy Bullets. Recording the field's own DieInAir is the honest authority end event.
        if (__instance.GetComponent<BlackHoleDoer>() != null)
        {
            p.RecordBlackHoleTermination(null, __instance, "die_in_air", null);
            return;
        }
        foreach (BlackHoleField field in p.blackHoleFields)
        {
            if (field.endedAt != 0 || field.projectile == null) continue;
            if (!field.destroysBullets) continue;
            Vector2 a = __instance.specRigidbody == null ? __instance.transform.position.XY()
                : __instance.specRigidbody.UnitCenter;
            Vector2 b = field.projectile.specRigidbody == null ? field.projectile.transform.position.XY()
                : field.projectile.specRigidbody.UnitCenter;
            float sqr = Vector2.SqrMagnitude(a - b);
            if (sqr >= 4f) continue;
            field.swallowEvents++;
            p.blackHoleSwallowEvents++;
            p.blackHoleSwallowObserved = true;
            if (p.blackHoleIncomingProjectiles.Contains(__instance)) p.blackHoleIncomingSwallowed++;
            p.Log("BLACKHOLE swallow ordinal=" + field.ordinal + " victim=" + __instance.name
                + " incoming=" + p.blackHoleIncomingProjectiles.Contains(__instance)
                + " sqrDistance=" + sqr.ToString("R", CultureInfo.InvariantCulture));
            return;
        }
    }

    private void RecordBlackHoleTermination(Bullet bullet, Projectile projectile, string kind, string detail)
    {
        BlackHoleField field = null;
        if (bullet != null) blackHoleByBullet.TryGetValue(bullet, out field);
        if (field == null && projectile != null) blackHoleByProjectile.TryGetValue(projectile, out field);
        if (field == null && bullet != null && bullet.Projectile != null)
            blackHoleByProjectile.TryGetValue(bullet.Projectile, out field);
        if (field == null) return;
        string text = detail == null ? kind : kind + ":" + detail;
        if (field.terminations == null) field.terminations = text;
        else if (field.terminations.IndexOf(text, StringComparison.Ordinal) < 0)
            field.terminations += "," + text;
        if (!field.ended)
        {
            field.ended = true;
            field.end = text;
            field.endedAt = field.endedAt == 0 ? Stopwatch.GetTimestamp() : field.endedAt;
            field.lastFrame = Time.frameCount;
        }
    }

    // ---- observation -----------------------------------------------------------
    private void ObserveBlackHoleFrame()
    {
        if (!blackHoleRunning) return;
        // The black hole field is the player's own gun projectile, so the product replicates it on its
        // own player-shot channel and on no other: `localPlayerShots` on the sender, `teammateShots`
        // on the receiver (EtgMultiplayerPlayerShots.cs:14-15). The world/enemy projectile tables
        // (`hostProjectileIds` / `remoteProjectileIds`) only ever claim `Owner as AIActor` bullets
        // (EtgMultiplayerProjectiles.cs:556-558, 1137) and can never hold one of these shots. The real
        // table is read read-only: nothing is re-driven, re-aimed or given a parallel identity here.
        IDictionary shots = Field<IDictionary>(role == "A" ? "localPlayerShots" : "teammateShots");
        if (shots != null)
        {
            int live = 0;
            foreach (DictionaryEntry entry in shots)
            {
                object shot = entry.Value;
                if (shot == null) continue;
                object frame;
                try { frame = Member<object>(shot, "frame"); }
                catch (Exception) { continue; }
                // Membership, not the channel: only an entry whose replicated description resolves to a
                // prefab carrying the original BlackHoleDoer is this entry's object, so an unrelated
                // teammate shot can never be published as a black hole.
                if (!BlackHoleDescriptionIsField(ResolveBlackHoleShotDescription(frame))) continue;
                live++;
            }
            blackHolePeakAlive = Math.Max(blackHolePeakAlive, live);
        }
        if (role == "A")
        {
            AttributeBlackHoleDistortion();
            int sourceLive = 0;
            foreach (BlackHoleField field in blackHoleFields)
            {
                if (field.projectile == null) continue;
                RefreshBlackHoleId(field);
                if (field.endedAt == 0 && field.projectile.gameObject.activeInHierarchy)
                {
                    sourceLive++;
                    // A live object the product never gave a real world ID is a real identity gap on
                    // the authority side; it is counted, never silently dropped from the run.
                    if (field.worldId == 0) blackHoleUnbound++;
                }
                RegisterBlackHoleBullet(field);
                // The component's own three-phase state machine and its own distortion lifecycle,
                // read from the live component rather than assumed.
                int phase = BlackHolePhase(field.doer);
                if (phase >= 1) { field.coreStarted = true; blackHoleCoreObserved = true; }
                if (phase >= 2) field.outroStarted = true;
                if (field.doer != null && BlackHoleMaterialField != null)
                {
                    Material material = BlackHoleMaterialField.GetValue(field.doer) as Material;
                    if (material != null)
                    {
                        Vector4 waveCenter = material.GetVector("_WaveCenter");
                        if (field.waveCenterUpdates == 0)
                        {
                            field.firstWaveCenterX = waveCenter.x;
                            field.firstWaveCenterY = waveCenter.y;
                        }
                        else if (Math.Abs(waveCenter.x - field.lastWaveCenterX) > 0.00001f
                            || Math.Abs(waveCenter.y - field.lastWaveCenterY) > 0.00001f)
                        {
                            field.distortionWaveCenterUpdated = true;
                        }
                        field.lastWaveCenterX = waveCenter.x;
                        field.lastWaveCenterY = waveCenter.y;
                        field.waveCenterUpdates++;
                    }
                }
                // A real pull is a real in-range rigidbody whose own Velocity really leans toward the
                // field centre. The fixture never writes a velocity; it reads the engine's own result,
                // exactly the direction `GetFrameAccelerationForRigidbody` really produces.
                if (!blackHolePullObserved && field.projectile.specRigidbody != null
                    && PhysicsEngine.HasInstance && PhysicsEngine.Instance.AllRigidbodies != null)
                {
                    Vector2 center = field.projectile.specRigidbody.UnitCenter;
                    float radiusSquared = field.radius * field.radius;
                    foreach (SpeculativeRigidbody body in PhysicsEngine.Instance.AllRigidbodies)
                    {
                        if (body == null || body == field.projectile.specRigidbody) continue;
                        if (body.gameObject == null || !body.gameObject.activeSelf || !body.enabled) continue;
                        Vector2 other = body.UnitCenter;
                        float sqr = Vector2.SqrMagnitude(other - center);
                        if (sqr >= radiusSquared) continue;
                        if (body.Velocity == Vector2.zero) continue;
                        Vector2 toCenter = (center - other).normalized;
                        if (Vector2.Dot(body.Velocity.normalized, toCenter) <= 0.5f) continue;
                        field.pullEvents++;
                        blackHolePullEvents++;
                        blackHolePullObserved = true;
                        Log("BLACKHOLE pull ordinal=" + field.ordinal + " body=" + body.name
                            + " distance=" + Mathf.Sqrt(sqr).ToString("R", CultureInfo.InvariantCulture)
                            + " velocity=" + Vec(body.Velocity)
                            + " projectile=" + (body.projectile != null)
                            + " actor=" + (body.aiActor == null ? "none" : body.aiActor.name));
                        break;
                    }
                }
                if (blackHoleMotion && field.endedAt == 0)
                {
                    int stride = blackHoleMotionStride <= 0 ? 1 : blackHoleMotionStride;
                    if (field.ordinal % stride == 0 && field.samples < BlackHoleMaximumSamples)
                    {
                        field.samplePoints.Add(field.projectile.transform.position.XY());
                        field.samples++;
                        blackHoleSampled = 1;
                    }
                    else if (field.ordinal % stride == 0) blackHoleRowsDropped++;
                }
            }
            if (sourceLive > blackHoleSourcePeak) blackHoleSourcePeak = sourceLive;
        }
        else
        {
            if (shots == null) return;
            foreach (DictionaryEntry entry in shots)
            {
                ulong key;
                try { key = Convert.ToUInt64(entry.Key, CultureInfo.InvariantCulture); }
                catch (Exception) { continue; }
                // The peer's table is keyed by the product's own (slot, id) pair, and the id put on the
                // wire is its low half (EtgMultiplayerPlayerShots.cs:187-190, 583-584).
                uint id = (uint)(key & 0xFFFFFFFFUL);
                if (id == 0) continue;
                object shot = entry.Value;
                if (shot == null) continue;
                object frame;
                try { frame = Member<object>(shot, "frame"); }
                catch (Exception) { continue; }
                Projectile prefab = ResolveBlackHoleShotDescription(frame);
                if (!BlackHoleDescriptionIsField(prefab))
                {
                    // Another weapon's replica: counted once per shot, never published as a sighting.
                    if (blackHoleForeignKeys.Add(key)) blackHoleForeignShots++;
                    continue;
                }
                tk2dBaseSprite visual;
                try { visual = Member<tk2dBaseSprite>(shot, "visual"); }
                catch (Exception) { visual = null; }
                RecordBlackHoleSighting(id, visual, prefab.name);
            }
        }
        // A6/B: the real per-frame load inside the observed window. These are engine counts read from
        // the live world (all rigidbodies the component's own core loop walks, all debris it walks, the
        // fields alive and the fixture's own incoming bullets alive), recorded for both peers; they are
        // aggregate rows, never per-bullet rows.
        if (projectileCasePhase == 2)
        {
            int rigidbodies = PhysicsEngine.HasInstance && PhysicsEngine.Instance.AllRigidbodies != null
                ? PhysicsEngine.Instance.AllRigidbodies.Count : 0;
            int debris = StaticReferenceManager.AllDebris == null ? 0 : StaticReferenceManager.AllDebris.Count;
            int fieldsAlive = 0;
            for (int i = 0; i < blackHoleFields.Count; i++)
                if (blackHoleFields[i].endedAt == 0) fieldsAlive++;
            int incomingAlive = 0;
            for (int i = 0; i < blackHoleIncoming.Count; i++)
                if (blackHoleIncoming[i] != null) incomingAlive++;
            blackHolePeakRigidbodies = Math.Max(blackHolePeakRigidbodies, rigidbodies);
            blackHolePeakDebris = Math.Max(blackHolePeakDebris, debris);
            blackHolePeakFields = Math.Max(blackHolePeakFields, fieldsAlive);
            blackHolePeakIncoming = Math.Max(blackHolePeakIncoming, incomingAlive);
            if (blackHoleLoadSamples.Count < BlackHoleLoadSamplesMaximum)
                blackHoleLoadSamples.Add(BlackHoleObject(
                    "seconds", Time.realtimeSinceStartup - blackHoleStartedAt,
                    "rigidbodies", rigidbodies, "debris", debris, "fields", fieldsAlive,
                    "incoming", incomingAlive,
                    "worldProjectiles", projectileCaseMap == null ? 0 : projectileCaseMap.Count));
        }
    }

    // The component's own `m_currentPhase` (BlackHoleDoer.cs:67, written by LateUpdateIntro/Core/
    // Outro) is the authority on the lifecycle stage. It is private, so it is read through a real
    // FieldInfo; if it cannot be read the phase is -1 and no phase check can pass on an assumption.
    private static int BlackHolePhase(BlackHoleDoer doer)
    {
        if (doer == null || BlackHolePhaseField == null) return -1;
        try { return (int)BlackHolePhaseField.GetValue(doer); }
        catch (Exception) { return -1; }
    }

    // The identity this run really bound the field to. The field is the player's own gun projectile, so
    // the product's own player-shot table is the table that carries it: `localPlayerShots` holds the
    // per-projectile entry whose `frame.id` is the id the product puts on the 0x77 channel
    // (EtgMultiplayerPlayerShots.cs:357-369). The world projectile table is tried afterwards as the same
    // read the sibling drivers make; a player-owned projectile can never appear in it
    // (EtgMultiplayerPlayerShots.cs:181-184 keeps the two tables disjoint), so no identity is invented.
    private void RefreshBlackHoleId(BlackHoleField field)
    {
        if (field.worldId != 0 || field.projectile == null) return;
        IDictionary shots = Field<IDictionary>("localPlayerShots");
        if (shots != null)
        {
            foreach (DictionaryEntry entry in shots)
            {
                if (!ReferenceEquals(entry.Key, field.projectile)) continue;
                object local = entry.Value;
                if (local == null) return;
                object frame;
                try { frame = Member<object>(local, "frame"); }
                catch (Exception) { return; }
                if (frame == null) return;
                uint id;
                try { id = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture); }
                catch (Exception) { return; }
                if (id != 0)
                {
                    field.worldId = id;
                    field.identityChannel = "localPlayerShots";
                }
                return;
            }
        }
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        uint bound;
        if (ids != null && ids.TryGetValue(field.projectile, out bound) && bound != 0)
        {
            field.worldId = bound;
            field.identityChannel = "hostProjectileIds";
        }
    }

    // The replica's own description, resolved exactly the way the product's receiver resolves it
    // (EtgMultiplayerPlayerShots.cs:260-275): template -> live Gun -> module -> variant. Resolving it
    // against this peer's own running PickupObjectDatabase is what makes the object identifiable on the
    // receiving peer, which never holds a Projectile for a replica.
    private static Projectile ResolveBlackHoleShotDescription(object frame)
    {
        if (frame == null || !PickupObjectDatabase.HasInstance) return null;
        int kind, template, module, variant;
        try
        {
            kind = Convert.ToInt32(Member<object>(frame, "kind"), CultureInfo.InvariantCulture);
            template = Convert.ToInt32(Member<object>(frame, "template"), CultureInfo.InvariantCulture);
            module = Convert.ToInt32(Member<object>(frame, "module"), CultureInfo.InvariantCulture);
            variant = Convert.ToInt32(Member<object>(frame, "variant"), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return null; }
        Gun gun = PickupObjectDatabase.GetById(template) as Gun;
        if (gun == null) return null;
        ProjectileModule slot = gun.Volley != null
            ? (module >= 0 && module < gun.Volley.projectiles.Count ? gun.Volley.projectiles[module] : null)
            : gun.DefaultModule;
        if (slot == null || variant < 0) return null;
        if (kind == 1) return variant < slot.projectiles.Count ? slot.projectiles[variant] : null;
        if (kind == 2 && slot.chargeProjectiles != null && variant < slot.chargeProjectiles.Count)
            return slot.chargeProjectiles[variant].Projectile;
        return null;
    }

    // The member test that keeps this entry's population to its own object: the original component on
    // the resolved prefab is the ticket's identity, not the channel and not a name.
    private static bool BlackHoleDescriptionIsField(Projectile prefab)
    {
        return prefab != null && prefab.GetComponent<BlackHoleDoer>() != null;
    }

    // The observing peer holds the product's replica as a native sprite (0x77 carries a tk2d collection
    // plus frame id), so the resource is read off the sprite the client really renders; the prefab name is
    // the description's own resolution against this peer's live database.
    //
    // The record is opened on the frame the product's table first holds the id - that is the replication
    // fact - and its resource is re-checked on every later frame, because the product builds the replica's
    // sprite from the description on its own tick, which may be later in the same frame. `visible` is
    // therefore "this replica's own sprite was really enabled and active on some observed frame", with
    // `firstVisibleAt` saying when; a replica that never renders keeps it false.
    private void RecordBlackHoleSighting(uint id, tk2dBaseSprite sprite, string prefabName)
    {
        if (id == 0) return;
        blackHoleSeenIds.Add(id);
        Dictionary<string, object> sighting;
        if (!blackHoleSightingsById.TryGetValue(id, out sighting))
        {
            long now = Stopwatch.GetTimestamp();
            sighting = BlackHoleObject("worldId", id, "firstSeenAt", now, "prefab", prefabName,
                "sprite", (object)null, "material", (object)null, "visible", false,
                "visibleOnFirstFrame", sprite != null && sprite.renderer != null && sprite.renderer.enabled
                    && sprite.gameObject.activeInHierarchy,
                "firstVisibleAt", 0L, "position", (object)null);
            blackHoleSightingsById.Add(id, sighting);
            blackHoleSightings.Add(sighting);
            if (!blackHoleFirstSeen.ContainsKey(id)) blackHoleFirstSeen.Add(id, now);
        }
        if (sprite == null) return;
        if (sighting["sprite"] == null) sighting["sprite"] = sprite.name;
        if (sighting["material"] == null && sprite.renderer != null && sprite.renderer.sharedMaterial != null)
            sighting["material"] = sprite.renderer.sharedMaterial.name;
        if (sighting["position"] == null) sighting["position"] = Vec(sprite.transform.position.XY());
        if (!(bool)sighting["visible"] && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject.activeInHierarchy)
        {
            sighting["visible"] = true;
            sighting["firstVisibleAt"] = Stopwatch.GetTimestamp();
        }
    }

    // The native lane selector: reuse the shared instance clearance scan so the lane is a real measured
    // clearance, and only choose a lane whose reach covers the component's own pull radius plus the
    // shooter's own standoff. No obstacle is moved and no collision is changed.
    private bool SelectBlackHoleLane(RoomHandler room)
    {
        float required = Mathf.Max(blackHolePositiveClearance, blackHoleRequiredClearance);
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
                        blackHoleLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < required
                            || InstanceCellBlocked(origin)) continue;
                        blackHoleLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            blackHoleFirePoint = origin;
                            blackHoleAxis = axis;
                            blackHolePositiveClearance = positive;
                            blackHoleNegativeClearance = negative;
                            blackHoleLaneCandidate = blackHoleLaneCandidates;
                        }
                        if (positive >= required && negative >= required) return true;
                    }
                }
            }
        }
        return best >= required;
    }

    private void BlackHoleCheck(bool passed, string name)
    {
        blackHoleChecks.Add(BlackHoleObject("name", name, "passed", passed));
        InstanceCheck(passed, name, "FAIL_OBSERVED");
        Log("BLACKHOLE-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator BlackHoleBaseFieldChecks()
    {
        blackHolePlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(blackHolePlayer != null && blackHolePlayer.healthHaver != null
            && blackHolePlayer.CurrentRoom != null, "NOT_OBSERVED", "black hole field has a native current room");
        if (blackHolePlayer == null || blackHolePlayer.healthHaver == null
            || blackHolePlayer.CurrentRoom == null) yield break;
        RoomHandler room = blackHolePlayer.CurrentRoom;
        float oldMaximum = blackHolePlayer.healthHaver.GetMaxHealth();
        float oldHealth = blackHolePlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 47;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            blackHoleTargetFps = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = blackHoleTargetFps;
            QualitySettings.vSyncCount = 0;
            blackHoleRequestedFields = requested;
            blackHoleRequestedSeconds = seconds;
            blackHoleTier = BlackHoleTierFor(requested);
            blackHoleDebrisRequested = blackHoleTier.debris;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "black hole field runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            if (!instanceArenaIdentityOk) yield break;
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!blackHolePlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "black hole field keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverBlackHoleConfig(out blackHoleConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original BlackHoleDoer configuration: "
                + (discoveryFailure ?? "missing"));
            if (!discovered) yield break;
            Log("BLACKHOLE-CONFIG gunId=" + blackHoleConfig.gunId + " gun=" + blackHoleConfig.gunName
                + " module=" + blackHoleConfig.moduleIndex + " variant=" + blackHoleConfig.variantIndex
                + " charged=" + blackHoleConfig.chargedModule + " prefab=" + blackHoleConfig.prefabName
                + " speed=" + blackHoleConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                + " damage=" + blackHoleConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                + " range=" + blackHoleConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                + " radius=" + blackHoleConfig.prefabRadius.ToString("R", CultureInfo.InvariantCulture)
                + " damageRadius=" + blackHoleConfig.prefabDamageRadius.ToString("R", CultureInfo.InvariantCulture)
                + " gravity=" + blackHoleConfig.prefabGravitationalForce.ToString("R", CultureInfo.InvariantCulture)
                + " gravityActors=" + blackHoleConfig.prefabGravitationalForceActors.ToString("R", CultureInfo.InvariantCulture)
                + " dps=" + blackHoleConfig.prefabDamageToEnemiesPerSecond.ToString("R", CultureInfo.InvariantCulture)
                + " core=" + blackHoleConfig.prefabCoreDuration.ToString("R", CultureInfo.InvariantCulture)
                + " intro=" + blackHoleConfig.prefabIntroStyle + "/"
                + blackHoleConfig.prefabIntroDuration.ToString("R", CultureInfo.InvariantCulture)
                + " outro=" + blackHoleConfig.prefabOutroStyle + "/"
                + blackHoleConfig.prefabOutroDuration.ToString("R", CultureInfo.InvariantCulture)
                + " distort=" + blackHoleConfig.prefabDistortStrength.ToString("R", CultureInfo.InvariantCulture)
                + "/" + blackHoleConfig.prefabDistortTimeScale.ToString("R", CultureInfo.InvariantCulture)
                + "/" + blackHoleConfig.prefabDistortRadiusFactor.ToString("R", CultureInfo.InvariantCulture)
                + " destroysBullets=" + blackHoleConfig.prefabDestroysBullets
                + " affectsEnemies=" + blackHoleConfig.prefabAffectsEnemies
                + " affectsDebris=" + blackHoleConfig.prefabAffectsDebris
                + " affectsPlayer=" + blackHoleConfig.prefabAffectsPlayer
                + " hellSynergy=" + blackHoleConfig.prefabHasHellSynergy
                + " player=" + blackHoleConfig.collidesWithPlayer + " tiles=" + blackHoleConfig.collideWithTileMap
                + " bulletScript=" + blackHoleConfig.isBulletScript
                + " synergy=" + blackHoleConfig.synergy
                + " sprite=" + blackHoleConfig.spriteName + " material=" + blackHoleConfig.materialName
                + " components=" + blackHoleConfig.componentList + " source=" + blackHoleConfig.discoverySource
                + " chargeProjectiles=" + blackHoleConfig.chargeProjectileCount
                + " longestChargeTime=" + blackHoleConfig.longestChargeTime.ToString("R", CultureInfo.InvariantCulture)
                + " maxChargeTime=" + blackHoleConfig.moduleMaxChargeTime.ToString("R", CultureInfo.InvariantCulture)
                + " chargeTimes=" + blackHoleConfig.chargeProjectileTimes
                + " chargeTypes=" + blackHoleConfig.chargeProjectileTypes);
            // The real enemy prefab for the hittable target: chosen from the running EnemyDatabase,
            // never an offline GUID.
            string targetFailure;
            bool targets = FindBlackHoleTarget(out blackHoleTargetPrefab, out blackHoleTargetGuid,
                out blackHoleTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED", "the running database yields a hittable target enemy: "
                + (targetFailure ?? "missing"));
            if (!targets) yield break;
            // The lane: the component's own pull radius plus the shooter standoff plus the fixture's own
            // margin must fit, so the field really has room to pull and the shooter is never inside its
            // own field at spawn.
            blackHoleRequiredClearance = Mathf.Max(blackHoleConfig.prefabRadius, 8f)
                + BlackHoleFieldMargin + 6f;
            Vector2 center = room.area.UnitCenter;
            blackHoleAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            blackHoleFirePoint = center;
            blackHolePositiveClearance = 8f;
            bool lane = SelectBlackHoleLane(room);
            InstanceFatal(lane && blackHolePositiveClearance >= blackHoleRequiredClearance, "FAIL_ARENA",
                "black hole field fixed lane search has sufficient field clearance positive="
                + blackHolePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + blackHoleRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            if (!lane) yield break;
            Vector2 perpendicular = new Vector2(-blackHoleAxis.y, blackHoleAxis.x);
            // The shooter stands on the lane; the real projectile really flies along it and really comes
            // to rest inside the arena so its own field covers the target.
            Vector2 shooter = blackHoleFirePoint - blackHoleAxis * 2f;
            adjusted = true;
            RequestFixtureHealth();
            Log("BLACKHOLE arena room=" + room.GetRoomName()
                + " origin=" + Vec(blackHoleFirePoint) + " lane=" + blackHoleLaneCandidate
                + " candidates=" + blackHoleLaneCandidates + " scans=" + blackHoleLaneScans
                + " axis=" + Vec(blackHoleAxis)
                + " positive=" + blackHolePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + blackHoleNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + blackHoleRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + blackHoleConfig.gunId + " target=" + blackHoleTargetGuid);
            if (role == "A")
            {
                // One real target with normal damage/collision; only its health is raised so a run is
                // not cut short. It is spawned on the lane the field really flies down.
                Vector2 where = blackHoleFirePoint + blackHoleAxis * 6f + perpendicular * 1.5f;
                AIActor target = AIActor.Spawn(blackHoleTargetPrefab, where, room, false,
                    AIActor.AwakenAnimationType.Default, true);
                if (target == null)
                {
                    InstanceFatal(false, "NOT_OBSERVED", "black hole target spawned");
                    yield break;
                }
                // The original component skips an un-engaged actor (BlackHoleDoer.cs:248
                // `if (!other.aiActor.HasBeenEngaged) { return false; }`), so the target must really be
                // engaged. Its own behaviours stay off so it neither moves nor shoots during the
                // observation; that is a fixture choice, not a change to the damage path, and the
                // published state records that it was engaged.
                if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                if (target.aiShooter != null) target.aiShooter.enabled = false;
                target.State = AIActor.ActorState.Normal;
                target.IsGone = false;
                target.HasBeenEngaged = true;
                if (target.healthHaver != null)
                {
                    target.healthHaver.SetHealthMaximum(100000f);
                    target.healthHaver.ForceSetCurrentHealth(100000f);
                }
                blackHoleTargets.Add(target);
                Log("BLACKHOLE target actor=" + target.name + " guid=" + target.EnemyGuid
                    + " engaged=" + target.HasBeenEngaged + " boss="
                    + (target.healthHaver == null ? false : target.healthHaver.IsBoss)
                    + " health=" + (target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth())
                    + " position=" + Vec(where));
                InstanceFatal(blackHoleTargets.Count == 1, "NOT_OBSERVED",
                    "one real hittable engaged target present targets=" + blackHoleTargets.Count);
                if (blackHoleTargets.Count != 1) yield break;
                // The real gun is added to the player's own inventory and made current, exactly like the
                // product's own gun path; the previous gun is restored on teardown.
                blackHolePreviousGun = blackHolePlayer.CurrentGun;
                blackHoleEquipped = blackHolePlayer.inventory.AddGunToInventory(blackHoleConfig.gun, true);
                blackHoleWeaponGranted = blackHoleEquipped != null;
                InstanceFatal(blackHoleWeaponGranted, "NOT_OBSERVED",
                    "the discovered original gun entered the inventory");
                if (blackHoleEquipped == null) yield break;
                blackHoleEquipped.CurrentAmmo = blackHoleEquipped.AdjustedMaxAmmo;
                // AddGunToInventory(gun, makeActive: true) already switched the native current gun
                // through the inventory's own ChangeGun path; no field is written directly.
                if (blackHolePlayer.CurrentGun != blackHoleEquipped)
                {
                    int slot = blackHolePlayer.inventory.AllGuns.IndexOf(blackHoleEquipped);
                    if (slot >= 0) blackHolePlayer.ChangeToGunSlot(slot);
                    blackHoleEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)"
                        + " + ChangeToGunSlot(" + slot + ")";
                }
                else blackHoleEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                Log("BLACKHOLE equip gun=" + blackHoleEquipped.PickupObjectId + " ammo="
                    + blackHoleEquipped.CurrentAmmo + " path=" + blackHoleEquipPath);
                InstanceFatal(blackHolePlayer.CurrentGun == blackHoleEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                if (blackHolePlayer.CurrentGun != blackHoleEquipped) yield break;
                yield return Wait("black hole target registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        AIActor actor = Member<AIActor>(entry.Value, "actor");
                        if (actor == null) continue;
                        foreach (AIActor spawned in blackHoleTargets)
                            if (spawned == actor) return true;
                    }
                    return blackHoleTargets.Count == 0;
                }, 10f);
                // A2: bind the fixed incoming source from the target's own live bank (or the real
                // prefab fallback) once the target really exists in the scene.
                BindBlackHoleIncoming(target);
            }
            yield return Barrier("blackhole-ready");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            // B: the H-tier debris load is spawned while the frame series is still closed, so its own
            // spawn cost cannot be read as a core-traversal frame; the load it leaves is what the
            // component's own core loop then walks every frame.
            if (role == "A")
            {
                BindBlackHoleDebris();
                SpawnBlackHoleDebris(room.area.UnitCenter);
            }
            yield return Barrier("blackhole-idle");
            BeginProjectileCasePhase(2);
            // A6: the shared frame series publishes the product's own world-projectile table count,
            // the same read the sibling drivers make (authority: host table; client: remote table).
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            blackHoleCoreWindowStart = Time.realtimeSinceStartup;
            blackHoleRunning = true;
            blackHoleMotionStride = requested <= BlackHoleMaximumSamples ? 1
                : Mathf.CeilToInt((float)requested / BlackHoleMaximumSamples);
            blackHoleStartedAt = Time.realtimeSinceStartup;
            Log("BLACKHOLE begin requested=" + requested + " seconds=" + seconds + " measurement="
                + blackHoleObservation + " stride=" + blackHoleMotionStride + " health=1000 targets=1"
                + " fieldRadius=" + blackHoleConfig.prefabRadius.ToString("R", CultureInfo.InvariantCulture)
                + " chargeHoldFrames=" + BlackHoleChargeHoldFrames());
            Log("BLACKHOLE load tier=" + blackHoleTier.name
                + " requestedFields=" + blackHoleRequestedFields + " seconds=" + seconds
                + " tierSeconds=" + blackHoleTier.seconds
                + " incomingTotal=" + blackHoleTier.incomingTotal
                + " incomingPerField=" + blackHoleTier.incomingPerField
                + " debrisRequested=" + blackHoleDebrisRequested
                + " debrisSpawned=" + blackHoleDebrisSpawned
                + " debrisSource=" + (blackHoleDebrisSource ?? "unavailable")
                + " incomingSource=" + (blackHoleBulletSource ?? "unavailable"));
            if (role == "A") blackHolePlayer.WarpToPoint(shooter, false, true);
            yield return Barrier("blackhole-observers-ready");
            float fired = 0f;
            // One field at a time: a second field never begins while the previous pulse is still being
            // staged, because the observed behaviour is one field's own
            // pull/swallow/damage/distortion lifecycle. The pulses are packed as tightly as the
            // engine's own reload+cooldown+charge chain really allows: the next pulse starts the frame
            // the previous one retired, so the fixed tier's fields all appear inside its window. The
            // previous round's cooldown gate dead-locked here - a module that needs a reload is only
            // reloaded by a real press, so skipping the press kept the gate closed for the whole window
            // (dispatchDeferred=1010/1009/1643, created=1). The holding pulse performs that press and
            // waits the real engine chain out.
            float interval = 0.05f;
            while (Time.realtimeSinceStartup - blackHoleStartedAt < seconds)
            {
                if (role == "A" && blackHoleCreated < requested && blackHoleDispatched < requested * 4
                    && Time.realtimeSinceStartup >= blackHoleFireAt && blackHolePulseStage == 0)
                {
                    if (DispatchBlackHole(fired))
                    {
                        fired += 1f;
                        blackHoleFireAt = Time.realtimeSinceStartup + interval;
                        blackHoleDispatched++;
                    }
                }
                AdvanceBlackHolePulse();
                if (role == "A")
                {
                    // A2: each real field gets the tier's fixed incoming projectiles as soon as its
                    // own core phase is really running, so the field's own pull can really swallow
                    // them. One wave per field, never per bullet.
                    for (int i = 0; i < blackHoleFields.Count; i++)
                    {
                        BlackHoleField field = blackHoleFields[i];
                        if (field.endedAt != 0 || !field.coreStarted) continue;
                        SpawnBlackHoleIncoming(field);
                    }
                }
                blackHoleObservedSeconds = Time.realtimeSinceStartup - blackHoleStartedAt;
                yield return null;
            }
            // The field must really retire: wait a bounded grace for the world to drain this entry's own
            // objects, and report an honest non-drain instead of a silent pass.
            float drainUntil = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < drainUntil && BlackHoleSourceAlive()) yield return null;
            blackHoleLoadCompleteObserved = !BlackHoleSourceAlive();
            if (!blackHoleLoadCompleteObserved)
                blackHoleLoadFailure =
                    "the bounded drain grace expired with this entry's own black hole objects still alive";
            blackHoleLoadSeconds = Time.realtimeSinceStartup - blackHoleStartedAt;
            BeginProjectileCasePhase(3);
            blackHoleCoreWindowEnd = Time.realtimeSinceStartup;
            yield return new WaitForSeconds(3f);
            ObserveBlackHoleFrame();
            blackHoleDebrisDestroyed = CountBlackHoleDebrisDestroyed();
            ValidateBlackHole();
            WriteBlackHoleEvidence();
            yield return Barrier("blackhole-evidence");
            Check(blackHolePassed,
                "original black hole field pull/swallow/damage/distortion/retire observations recorded");
            yield return Barrier("blackhole-complete");
        }
        finally
        {
            blackHoleRunning = false;
            EndBlackHolePulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (blackHolePlayer != null)
            {
                blackHolePlayer.forceFire = blackHolePlayer.forceFireDown = blackHolePlayer.forceFireUp = false;
                blackHolePlayer.forceAimPoint = null;
                blackHolePlayer.usingForcedInput = false;
                blackHolePlayer.forcedInput = Vector2.zero;
            }
            if (blackHoleWeaponGranted && blackHoleEquipped != null && blackHolePlayer != null)
            {
                if (blackHolePreviousGun != null
                    && blackHolePlayer.inventory.AllGuns.Contains(blackHolePreviousGun))
                    blackHolePlayer.ChangeToGunSlot(
                        blackHolePlayer.inventory.AllGuns.IndexOf(blackHolePreviousGun), false);
                blackHolePlayer.inventory.RemoveGunFromInventory(blackHoleEquipped);
                UnityEngine.Object.Destroy(blackHoleEquipped.gameObject);
                Log("BLACKHOLE unequip gun=" + (blackHoleConfig == null ? "?" : blackHoleConfig.gunName));
            }
            foreach (GameObject obj in blackHoleSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            foreach (AIActor target in blackHoleTargets)
                if (target != null) UnityEngine.Object.Destroy(target.gameObject);
            // The fixed incoming bullets this fixture spawned and any debris still alive are this
            // run's own load; they are removed with the rest of the fixture's objects.
            foreach (GameObject bullet in blackHoleIncoming)
                if (bullet != null) UnityEngine.Object.Destroy(bullet);
            foreach (GameObject debris in blackHoleDebris)
                if (debris != null) UnityEngine.Object.Destroy(debris);
            if (adjusted && blackHolePlayer != null && blackHolePlayer.healthHaver != null
                && blackHolePlayer.healthHaver.IsAlive)
            {
                blackHolePlayer.healthHaver.SetHealthMaximum(oldMaximum);
                blackHolePlayer.healthHaver.ForceSetCurrentHealth(
                    Mathf.Min(oldHealth, blackHolePlayer.healthHaver.GetCurrentHealth()));
            }
            WriteBlackHoleEvidence();
        }
    }

    // The real fire drive: the player's own native input path (`forceAimPoint` + `forceFire*`), aimed
    // down the lane. Nothing about the field is authored; the engine's own fire path creates the
    // original projectile and the component's own Start and LateUpdate run the field.
    //
    // It is a stage machine spread across frames, not a single-frame pulse, for two reasons that a real
    // run showed directly:
    //   * PlayerController reads forceFire / forceFireDown / forceFireUp exactly once per Update
    //     (`HandleGunFiringInternal`, decompiled/PlayerController.cs:8434/8456/8481). A pulse that is
    //     set and cleared inside one synchronous call is therefore never seen at all.
    //   * The discovered weapon's module is a charged one. A charged module creates nothing on the
    //     press (`HandleSpecificContinueGunShoot`, Gun.cs:4122-4127 accumulates `chargeTime` and
    //     returns); the projectile is created only by the release (`HandleSpecificEndGunShoot`,
    //     Gun.cs:4281+, through `ShootSingleProjectile`), which returns a projectile only once
    //     `chargeTime` reaches an entry's own ChargeTime (`ProjectileModule.GetChargeProjectile`,
    //     ProjectileModule.cs:434). The Black Hole Gun's module has `maxChargeTime = 0`, so the gun
    //     never fires itself at max charge and only the release path can create the field. So the
    //     press, the hold and the release each need real frames.
    //
    // Each stage is written on one frame and left alone until the next frame, so the engine's own
    // Update consumes it. The hold length comes from the module's own charge data, so a module with no
    // charge entry cannot hang the run.
    private bool DispatchBlackHole(float ordinal)
    {
        if (blackHolePlayer == null || blackHoleEquipped == null) return false;
        // A1/B: no cooldown gate here. A press while the module is cooling down or needs a reload is
        // exactly what starts the engine's own reload; skipping that press is what kept the previous
        // round's gate closed for the whole window. The holding pulse below waits the chain out.
        // The field is aimed down the lane so it comes to rest inside the arena; the aim distance is
        // the shooter's own standoff plus half the component's own pull radius, so the field really
        // covers the target beside the lane and the shooter stays outside its own field.
        Vector2 aim = blackHolePlayer.CenterPosition + blackHoleAxis
            * Mathf.Max(6f, blackHoleConfig.prefabRadius * 0.5f + 4f);
        blackHolePulseAim = aim;
        blackHolePulseStage = 1;
        blackHolePulseFrames = 0;
        blackHolePulsePressFrame = Time.frameCount;
        blackHolePulseReleaseFrame = 0;
        blackHolePulseHeldFrames = 0;
        blackHolePulseCharging = false;
        blackHolePulseReleased = false;
        ApplyBlackHoleInputStage();
        blackHoleLoads.Add(BlackHoleObject("ordinal", (int)ordinal, "at", Time.realtimeSinceStartup,
            "aimX", aim.x, "aimY", aim.y, "liveProjectiles", blackHolePeakAlive,
            "pressFrame", blackHolePulsePressFrame, "chargeHoldFrames", BlackHoleChargeHoldFrames()));
        Log("BLACKHOLE fire ordinal=" + (int)ordinal + " aim=" + Vec(aim));
        return true;
    }

    // One frame of the drive. Called once per loop iteration, so each stage occupies at least one whole
    // frame: the coroutine resumes after that frame's Update, so the value written here is the one the
    // next frame's Update reads.
    private void AdvanceBlackHolePulse()
    {
        if (blackHolePulseStage == 0 || blackHolePlayer == null) return;
        blackHolePulseFrames++;
        if (blackHolePulseStage == 1 && blackHolePulseFrames >= 2)
        {
            blackHolePulseStage = 2;   // the press was consumed; start the real charge hold
            blackHoleChargeStageStart = Time.realtimeSinceStartup;
            blackHoleChargeReady = false;
            blackHoleChargeAtRelease = 0f;
            blackHoleChargePeak = 0f;
            blackHoleChargeMin = float.MaxValue;
        }
        if (blackHolePulseStage == 2)
        {
            // The engine's own Gun.IsCharging is the authority on whether the weapon is really
            // charging: it is true only while the gun is firing and its module is a charged one whose
            // charge has not fired (Gun.cs:883). A run where the press never reached the weapon reports
            // false here.
            if (BlackHoleGunCharging())
            {
                blackHolePulseCharging = true;
                blackHoleChargingSeen = true;
            }
            blackHolePulseHeldFrames = blackHolePulseFrames - 1;
            // A1: the engine's own accumulated charge decides the release. The live module's earlier
            // charge entries carry no projectile at all (the previous round really created nothing at
            // 1.35 s of charge while the entry that carries the field needs 1.5 s), so a release that
            // has not passed the discovered entry's own ChargeTime selects an empty entry and creates
            // nothing. The frame and wall-clock bounds below only keep a module whose live charge data
            // cannot be read from hanging the run; they are never a pass threshold.
            float liveCharge = BlackHoleLiveChargeTime();
            if (liveCharge >= 0f)
            {
                if (liveCharge > blackHoleChargePeak) blackHoleChargePeak = liveCharge;
                if (liveCharge < blackHoleChargeMin) blackHoleChargeMin = liveCharge;
                blackHoleChargeAtRelease = liveCharge;
                if (blackHoleConfig != null && liveCharge >= blackHoleConfig.chosenChargeTime)
                    blackHoleChargeReady = true;
            }
            float heldSeconds = Time.realtimeSinceStartup - blackHoleChargeStageStart;
            // B: the release only fires on a charge that really started from empty inside this pulse.
            // The live chargeTime still carries the previous shot's value until the engine's own
            // cooldown coroutine clears it (Gun.cs:4753-4757), so a stale reading can never be taken
            // for a fresh charge: this pulse must have seen a low reading first.
            bool freshCharge = blackHoleChargeReady && blackHoleConfig != null
                && blackHoleChargeMin <= blackHoleConfig.chosenChargeTime * 0.5f;
            bool release = freshCharge
                || heldSeconds >= BlackHoleChargeGuardSeconds()
                || (blackHolePulseFrames >= BlackHoleChargeHoldFrames()
                    && heldSeconds >= BlackHoleChargeMarginSeconds);
            if (release)
            {
                blackHoleReleases++;
                if (blackHoleChargeReady) blackHoleReleasesReady++;
                if (blackHoleChargeAtRelease > blackHoleChargeAtReleaseMaximum)
                    blackHoleChargeAtReleaseMaximum = blackHoleChargeAtRelease;
                Log("BLACKHOLE release ordinal=" + blackHoleDispatched + " ready=" + blackHoleChargeReady
                    + " charge=" + blackHoleChargeAtRelease.ToString("R", CultureInfo.InvariantCulture)
                    + " target=" + (blackHoleConfig == null ? 0f : blackHoleConfig.chosenChargeTime)
                        .ToString("R", CultureInfo.InvariantCulture)
                    + " frames=" + blackHolePulseFrames
                    + " held=" + heldSeconds.ToString("R", CultureInfo.InvariantCulture));
                blackHolePulseStage = 3;
            }
        }
        if (blackHolePulseStage == 3)
        {
            if (!blackHolePulseReleased)
            {
                blackHolePulseReleased = true;
                blackHolePulseReleaseFrame = Time.frameCount;
                blackHolePulseHeldFrames = blackHolePulseFrames;
            }
            else if (blackHolePulseFrames >= 2)
            {
                // The release was held for its whole frame and has now been consumed. The engine only
                // clears its own firing latch from a later frame than the release
                // (decompiled/PlayerController.cs:8481), so ending the pulse here is what lets the next
                // press reach a gun that is no longer firing.
                EndBlackHolePulse();
                return;
            }
        }
        ApplyBlackHoleInputStage();
    }

    // The aim, the press, the hold and the release, each expressed only as the player's own forced
    // input fields. Nothing here calls the weapon's fire methods and nothing spawns a projectile.
    private void ApplyBlackHoleInputStage()
    {
        if (blackHolePlayer == null) return;
        blackHolePlayer.forceAimPoint = blackHolePulseAim;
        blackHolePlayer.forceFire = blackHolePulseStage == 2;
        blackHolePlayer.forceFireDown = blackHolePulseStage == 1;
        blackHolePlayer.forceFireUp = blackHolePulseStage == 3;
    }

    private void EndBlackHolePulse()
    {
        blackHolePulseStage = 0;
        blackHolePulseFrames = 0;
        if (blackHolePlayer != null)
        {
            blackHolePlayer.forceFire = false;
            blackHolePlayer.forceFireDown = false;
            blackHolePlayer.forceFireUp = false;
        }
    }

    // Whether the engine itself considers the equipped weapon to be charging right now. Read from the
    // live gun, never from the shoot style, so a run where the press never reached the weapon reports
    // "never charging" instead of assuming it did.
    private bool BlackHoleGunCharging()
    {
        try { return blackHoleEquipped != null && blackHoleEquipped.IsCharging; }
        catch (Exception) { return false; }
    }

    // The hold length, derived from the module's real charge data: enough frames for the charge to pass
    // the module's own longest ChargeTime, plus a small margin, and bounded regardless.
    private int BlackHoleChargeHoldFrames()
    {
        int margin = 6;
        if (blackHoleConfig == null) return margin;
        // A1: the release must pass the discovered charge entry's own ChargeTime. The value is
        // converted to frames with the run's own target frame rate and a margin larger than the
        // wall-clock fallback, so this bound is a hang guard and never releases before the charge is
        // really there. A non-charged module (never the case for the discovered one) still gets a
        // bounded value.
        float target = blackHoleConfig.chosenChargeTime > 0f
            ? blackHoleConfig.chosenChargeTime : blackHoleConfig.longestChargeTime;
        if (target <= 0f) target = 0.4f;
        // B: the holding pulse now waits the engine's own reload/cooldown chain out before the charge
        // can start, so the frame guard covers that chain as well; it stays a hang guard and is never
        // a release threshold.
        float chain = Mathf.Max(BlackHoleReloadSeconds(), BlackHoleModuleCooldownSeconds());
        int fps = blackHoleTargetFps > 0 ? blackHoleTargetFps : 60;
        int frames = Mathf.CeilToInt((target + chain + BlackHoleChargeMarginSeconds + 0.4f) * fps) + margin;
        return Mathf.Clamp(frames, margin, 1200);
    }

    private bool BlackHoleSourceAlive()
    {
        foreach (BlackHoleField field in blackHoleFields)
            if (field.endedAt == 0 && field.projectile != null && field.projectile.gameObject.activeInHierarchy)
                return true;
        return false;
    }

    private void ValidateBlackHole()
    {
        // A4: the bounded per-object series is published as coverage, not as a pass threshold. A row
        // dropped because the 32-object sample cap was reached is a real coverage fact (the same
        // mechanism #37 already records without blocking); a frame-buffer overflow still blocks.
        blackHoleSampledRows = 0;
        int sampledFields = 0;
        foreach (BlackHoleField field in blackHoleFields)
        {
            blackHoleSampledRows += field.samples;
            if (field.samples > 0) sampledFields++;
        }
        blackHoleSampled = sampledFields;
        BlackHoleCheck(blackHoleConfig != null,
            "a running Gun carries the original BlackHoleDoer configuration");
        BlackHoleCheck(blackHoleConfig != null && !blackHoleConfig.synergy,
            "the chosen configuration is the plain one, not a synergy-scaled field");
        BlackHoleCheck(blackHoleConfig != null && blackHoleConfig.chargedModule,
            "the discovered module is the charged one the engine really fires from");
        BlackHoleCheck(blackHoleTargets.Count == 1 || role != "A",
            "one real engaged hittable target was present on the authority role targets=" + blackHoleTargets.Count);
        BlackHoleCheck(projectileCaseFrameDrops == 0,
            "bounded frame series has no dropped frames frameDrops=" + projectileCaseFrameDrops
            + " rowsDropped=" + blackHoleRowsDropped + " sampledRows=" + blackHoleSampledRows
            + " sampledFields=" + blackHoleSampled + " created=" + blackHoleCreated);
        if (role == "A")
        {
            BlackHoleCheck(blackHoleCreated > 0,
                "the engine really created original black hole projectiles created=" + blackHoleCreated);
            // B: the fixed tier's load must really have been generated. The requested values come from
            // the fixed tier table and the actual values from this run; a run that silently degrades
            // the load can no longer pass as a smaller test.
            BlackHoleCheck(blackHoleTier != null && blackHoleCreated == blackHoleTier.requestedFields,
                "the fixed " + (blackHoleTier == null ? "?" : blackHoleTier.name)
                + " tier really created every requested field created=" + blackHoleCreated
                + "/requested=" + (blackHoleTier == null ? 0 : blackHoleTier.requestedFields));
            BlackHoleCheck(blackHoleTier != null && blackHoleIncomingSpawned == blackHoleTier.incomingTotal,
                "the fixed " + (blackHoleTier == null ? "?" : blackHoleTier.name)
                + " tier really spawned its incoming load incoming=" + blackHoleIncomingSpawned
                + "/requested=" + (blackHoleTier == null ? 0 : blackHoleTier.incomingTotal));
            BlackHoleCheck(blackHoleTier != null && blackHoleDebrisSpawned == blackHoleTier.debris,
                "the fixed " + (blackHoleTier == null ? "?" : blackHoleTier.name)
                + " tier really spawned its debris load debris=" + blackHoleDebrisSpawned
                + "/requested=" + (blackHoleTier == null ? 0 : blackHoleTier.debris));
            BlackHoleCheck(blackHoleUnbound == 0 && blackHoleDuplicate == 0,
                "no unbound or duplicate native black hole unbound=" + blackHoleUnbound
                + " duplicate=" + blackHoleDuplicate);
            // The drive's own honesty: the engine really considered the weapon charging, so the press
            // reached it and a real release followed. A run where the press never reached the weapon
            // fails here instead of looking like a component failure.
            BlackHoleCheck(blackHoleChargingSeen,
                "the engine's own Gun.IsCharging was true during the drive (press, charge and release all real) chargingSeen="
                + blackHoleChargingSeen + " releases=" + blackHoleReleases
                + "/" + blackHoleReleasesReady + " maxCharge="
                + blackHoleChargeAtReleaseMaximum.ToString("R", CultureInfo.InvariantCulture));
            BlackHoleCheck(blackHoleChargeArtifacts == 0,
                "every created field followed a real release, not an unrelated creation chargeArtifacts="
                + blackHoleChargeArtifacts);
            BlackHoleCheck(blackHoleCoreObserved,
                "the original component really entered its core phase (m_currentPhase >= 1)");
            BlackHoleCheck(blackHolePullObserved,
                "the original component really changed a real in-range rigidbody's velocity pulls="
                + blackHolePullEvents);
            BlackHoleCheck(blackHoleSwallowObserved,
                "the original component really swallowed a real in-centre projectile swallows="
                + blackHoleSwallowEvents);
            BlackHoleCheck(blackHoleDamageObserved,
                "the original component really damaged the real engaged target over time events="
                + blackHoleDamageEvents + " max="
                + blackHoleMaximumDamageToEnemy.ToString("R", CultureInfo.InvariantCulture));
            BlackHoleCheck(blackHoleDistortionObserved && blackHolePassRegistered > 0,
                "the original component really registered its own distortion render pass registered="
                + blackHolePassRegistered);
            BlackHoleCheck(blackHoleRetireObserved && blackHolePassDeregistered > 0,
                "the original component really deregistered its own distortion pass on retire deregistered="
                + blackHolePassDeregistered);
            BlackHoleCheck(blackHoleLoadCompleteObserved,
                "this entry's own black hole objects really drained inside the bounded grace");
            int ended = 0;
            foreach (BlackHoleField field in blackHoleFields)
                if (field.ended) ended++;
            BlackHoleCheck(ended > 0, "the original projectile really ended ended=" + ended
                + " of " + blackHoleCreated);
            if (blackHoleMotion)
            {
                int sampled = 0;
                foreach (BlackHoleField field in blackHoleFields)
                    if (field.samples > 0) sampled++;
                blackHoleSampled = sampled;
                BlackHoleCheck(blackHoleFields.Count > 0 && sampled > 0,
                    "Motion sampled the original field for at least one object sampled=" + sampled);
            }
            else
            {
                bool wroteRows = false;
                foreach (BlackHoleField field in blackHoleFields)
                    if (field.samples != 0) wroteRows = true;
                BlackHoleCheck(!wroteRows,
                    "Performance kept real counts/resources/lifecycle without per-bullet trajectory rows");
            }
            // The published field values must be the ones the running component really used, not a copy
            // of a source default: every created field is compared with the discovered prefab.
            foreach (BlackHoleField field in blackHoleFields)
                BlackHoleCheck(field.radius == blackHoleConfig.prefabRadius
                    && field.damageRadius == blackHoleConfig.prefabDamageRadius
                    && field.gravitationalForce == blackHoleConfig.prefabGravitationalForce
                    && field.gravitationalForceActors == blackHoleConfig.prefabGravitationalForceActors
                    && field.damageToEnemiesPerSecond == blackHoleConfig.prefabDamageToEnemiesPerSecond
                    && field.coreDuration == blackHoleConfig.prefabCoreDuration
                    && field.destroysBullets == blackHoleConfig.prefabDestroysBullets
                    && field.affectsEnemies == blackHoleConfig.prefabAffectsEnemies,
                    "the created field carries the discovered prefab's own values ordinal=" + field.ordinal
                    + " radius=" + field.radius.ToString("R", CultureInfo.InvariantCulture)
                    + " gravity=" + field.gravitationalForce.ToString("R", CultureInfo.InvariantCulture));
        }
        else
        {
            BlackHoleCheck(blackHoleSeenIds.Count > 0,
                "the client really observed the replicated black hole IDs count=" + blackHoleSeenIds.Count);
            BlackHoleCheck(blackHoleByProjectile.Count == 0,
                "the client does not re-drive the original field");
        }
        blackHoleValidated = true;
        blackHolePassed = true;
        foreach (Dictionary<string, object> item in blackHoleChecks)
            if (!(bool)item["passed"]) blackHolePassed = false;
    }

    private static Dictionary<string, object> BlackHoleObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    // Published so the offline options harness can extract and execute it as real code.
    private static fsData BlackHolePlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type"))
                return BlackHolePlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = BlackHolePlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = BlackHolePlainJson(values[i]);
        }
        return data;
    }

    private void WriteBlackHoleEvidence()
    {
        List<Dictionary<string, object>> fields = new List<Dictionary<string, object>>();
        foreach (BlackHoleField field in blackHoleFields)
        {
            List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
            if (blackHoleMotion)
                foreach (Vector2 point in field.samplePoints)
                    samples.Add(BlackHoleObject("x", point.x, "y", point.y));
            fields.Add(BlackHoleObject("ordinal", field.ordinal, "worldId", field.worldId,
                "identityChannel", field.identityChannel,
                "firstFrame", field.firstFrame, "lastFrame", field.lastFrame,
                "radius", field.radius, "damageRadius", field.damageRadius,
                "gravitationalForce", field.gravitationalForce,
                "gravitationalForceActors", field.gravitationalForceActors,
                "damageToEnemiesPerSecond", field.damageToEnemiesPerSecond,
                "introDuration", field.introDuration, "coreDuration", field.coreDuration,
                "outroDuration", field.outroDuration, "introStyle", field.introStyle, "outroStyle", field.outroStyle,
                "distortStrength", field.distortStrength, "destroysBullets", field.destroysBullets,
                "affectsEnemies", field.affectsEnemies, "affectsDebris", field.affectsDebris,
                "affectsPlayer", field.affectsPlayer,
                "coreStarted", field.coreStarted, "outroStarted", field.outroStarted,
                "distortionRegistered", field.distortionRegistered,
                "distortionWaveCenterUpdated", field.distortionWaveCenterUpdated,
                "waveCenterUpdates", field.waveCenterUpdates,
                "firstWaveCenterX", field.firstWaveCenterX, "firstWaveCenterY", field.firstWaveCenterY,
                "lastWaveCenterX", field.lastWaveCenterX, "lastWaveCenterY", field.lastWaveCenterY,
                "registeredAt", field.registeredAt, "deregisteredAt", field.deregisteredAt,
                "pullEvents", field.pullEvents, "swallowEvents", field.swallowEvents,
                "damageEvents", field.damageEvents, "maximumDamageToEnemy", field.maximumDamageToEnemy,
                "ended", field.ended, "end", field.end, "terminations", field.terminations,
                "visible", field.visible,
                "originX", field.origin.x, "originY", field.origin.y,
                "spawnSeconds", field.spawnSeconds,
                "spawnedAt", field.spawnedAt, "endedAt", field.endedAt,
                "samples", field.samples, "samplePoints", samples));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "blackhole-frames.tsv")))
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
        // A6/B: the aggregate per-frame load series. It carries engine counts only (no per-bullet
        // rows), so Performance can publish it without violating the no-detailed-trajectory rule.
        using (StreamWriter loadWriter = new StreamWriter(Path.Combine(output, "blackhole-load.tsv")))
        {
            loadWriter.WriteLine("seconds\trigidbodies\tdebris\tfields\tincoming\tworldProjectiles");
            foreach (Dictionary<string, object> sample in blackHoleLoadSamples)
                loadWriter.WriteLine(
                    Convert.ToString(sample["seconds"], CultureInfo.InvariantCulture) + "\t"
                    + Convert.ToInt32(sample["rigidbodies"], CultureInfo.InvariantCulture) + "\t"
                    + Convert.ToInt32(sample["debris"], CultureInfo.InvariantCulture) + "\t"
                    + Convert.ToInt32(sample["fields"], CultureInfo.InvariantCulture) + "\t"
                    + Convert.ToInt32(sample["incoming"], CultureInfo.InvariantCulture) + "\t"
                    + Convert.ToInt32(sample["worldProjectiles"], CultureInfo.InvariantCulture));
        }
        times.Sort();
        Dictionary<string, object> config = blackHoleConfig == null ? null : BlackHoleObject(
            "gunId", blackHoleConfig.gunId, "gun", blackHoleConfig.gunName,
            "module", blackHoleConfig.moduleIndex, "variant", blackHoleConfig.variantIndex,
            "charged", blackHoleConfig.chargedModule, "prefab", blackHoleConfig.prefabName,
            "components", blackHoleConfig.componentList, "sprite", blackHoleConfig.spriteName,
            "material", blackHoleConfig.materialName, "speed", blackHoleConfig.prefabSpeed,
            "damage", blackHoleConfig.prefabDamage, "range", blackHoleConfig.prefabRange,
            "force", blackHoleConfig.prefabForce, "isBulletScript", blackHoleConfig.isBulletScript,
            "radius", blackHoleConfig.prefabRadius, "damageRadius", blackHoleConfig.prefabDamageRadius,
            "gravitationalForce", blackHoleConfig.prefabGravitationalForce,
            "gravitationalForceActors", blackHoleConfig.prefabGravitationalForceActors,
            "damageToEnemiesPerSecond", blackHoleConfig.prefabDamageToEnemiesPerSecond,
            "introStyle", blackHoleConfig.prefabIntroStyle, "introDuration", blackHoleConfig.prefabIntroDuration,
            "coreDuration", blackHoleConfig.prefabCoreDuration,
            "outroStyle", blackHoleConfig.prefabOutroStyle, "outroDuration", blackHoleConfig.prefabOutroDuration,
            "novaForce", blackHoleConfig.prefabNovaForce,
            "distortStrength", blackHoleConfig.prefabDistortStrength,
            "distortTimeScale", blackHoleConfig.prefabDistortTimeScale,
            "distortRadiusFactor", blackHoleConfig.prefabDistortRadiusFactor,
            "affectsBullets", blackHoleConfig.prefabAffectsBullets,
            "destroysBullets", blackHoleConfig.prefabDestroysBullets,
            "affectsDebris", blackHoleConfig.prefabAffectsDebris,
            "destroysDebris", blackHoleConfig.prefabDestroysDebris,
            "affectsEnemies", blackHoleConfig.prefabAffectsEnemies,
            "affectsPlayer", blackHoleConfig.prefabAffectsPlayer,
            "damageToPlayerPerSecond", blackHoleConfig.prefabDamageToPlayerPerSecond,
            "hellSynergy", blackHoleConfig.prefabHasHellSynergy,
            "collidesWithPlayer", blackHoleConfig.collidesWithPlayer,
            "collideWithTileMap", blackHoleConfig.collideWithTileMap,
            "synergyScaled", blackHoleConfig.synergy,
            "chargeProjectileCount", blackHoleConfig.chargeProjectileCount,
            "chosenChargeTime", blackHoleConfig.chosenChargeTime,
            "longestChargeTime", blackHoleConfig.longestChargeTime,
            "moduleMaxChargeTime", blackHoleConfig.moduleMaxChargeTime,
            "chargeProjectileTimes", blackHoleConfig.chargeProjectileTimes,
            "chargeProjectileTypes", blackHoleConfig.chargeProjectileTypes,
            "discoverySource", blackHoleConfig.discoverySource,
            "equipPath", blackHoleEquipPath);
        // A6/B: the scenario the run really requested and the load it really carried, kept next to
        // the frame numbers so the reviewer can read the tier instead of inferring it.
        Dictionary<string, object> scenario = BlackHoleObject(
            "tier", blackHoleTier == null ? "unmapped" : blackHoleTier.name,
            "measurement", blackHoleObservation,
            "requestedFields", blackHoleRequestedFields,
            "requestedSeconds", blackHoleRequestedSeconds,
            "targetFps", blackHoleTargetFps,
            "incomingTotal", blackHoleTier == null ? 0 : blackHoleTier.incomingTotal,
            "incomingPerField", blackHoleTier == null ? 0 : blackHoleTier.incomingPerField,
            "incomingSpawned", blackHoleIncomingSpawned,
            "incomingSwallowed", blackHoleIncomingSwallowed,
            "incomingSource", blackHoleBulletSource,
            "debrisRequested", blackHoleDebrisRequested,
            "debrisSpawned", blackHoleDebrisSpawned,
            "debrisDestroyed", blackHoleDebrisDestroyed,
            "debrisUnavailable", blackHoleDebrisUnavailable,
            "debrisSource", blackHoleDebrisSource);
        Dictionary<string, object> loadRecord = BlackHoleObject(
            "peakRigidbodies", blackHolePeakRigidbodies, "peakDebris", blackHolePeakDebris,
            "peakFieldsAlive", blackHolePeakFields, "peakIncomingAlive", blackHolePeakIncoming,
            "coreWindowStart", blackHoleCoreWindowStart, "coreWindowEnd", blackHoleCoreWindowEnd,
            "coreWindowSeconds", blackHoleCoreWindowStart < 0f || blackHoleCoreWindowEnd < 0f ? 0f
                : blackHoleCoreWindowEnd - blackHoleCoreWindowStart,
            "coreWindowSamples", blackHoleLoadSamples.Count);
        Dictionary<string, object> evidence = BlackHoleObject("schema", 1, "issue", 47,
            "instanceId", BlackHoleInstanceId, "projectileId", "AREA-PLAYER-BLACK-HOLE",
            "role", role, "validated", blackHoleValidated, "passed", blackHolePassed,
            "status", blackHolePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", blackHoleObservation, "config", config,
            "scenario", scenario, "load", loadRecord, "incomingWaves", blackHoleIncomingWaves,
            "requestedCount", blackHoleTier == null ? 0 : blackHoleTier.requestedFields,
            "requestedIncoming", blackHoleTier == null ? 0 : blackHoleTier.incomingTotal,
            "requestedDebris", blackHoleTier == null ? 0 : blackHoleTier.debris,
            "requestedSeconds", blackHoleTier == null ? 0 : blackHoleTier.seconds,
            "dispatched", blackHoleDispatched,
            "created", blackHoleCreated,
            // B: the tier's actual spawn counts are published top-level as well as inside the scenario
            // block, so the wrapper's requested-vs-actual load assertion reads the same published
            // counts the driver checks use (the r4 wrapper read them at top level and got null).
            "incomingSpawned", blackHoleIncomingSpawned, "debrisSpawned", blackHoleDebrisSpawned,
            "unbound", blackHoleUnbound, "duplicate", blackHoleDuplicate,
            "peakAlive", blackHolePeakAlive, "sourcePeak", blackHoleSourcePeak,
            "foreignShots", blackHoleForeignShots,
            "fields", fields, "worldIds", new List<uint>(blackHoleSeenIds), "sightings", blackHoleSightings,
            "loads", blackHoleLoads, "checks", blackHoleChecks,
            "pulseStage", blackHolePulseStage, "pulseCharging", blackHolePulseCharging,
            "chargingSeen", blackHoleChargingSeen, "chargeReadySeen", blackHoleChargeReadySeen,
            "releases", blackHoleReleases, "releasesReady", blackHoleReleasesReady,
            "chargeAtReleaseMax", blackHoleChargeAtReleaseMaximum,
            "reloadSeconds", BlackHoleReloadSeconds(),
            "cooldownSeconds", BlackHoleModuleCooldownSeconds(),
            "chargeGuardSeconds", BlackHoleChargeGuardSeconds(),
            "firstSpawnSeconds", blackHoleCycleFirstSpawn,
            "lastSpawnSeconds", blackHoleCycleLastSpawn,
            "spawnSamples", blackHoleCycleSamples,
            "cycleSeconds", blackHoleCycleSamples > 1
                ? (blackHoleCycleLastSpawn - blackHoleCycleFirstSpawn) / (blackHoleCycleSamples - 1) : 0f,
            "pulseHeldFrames", blackHolePulseHeldFrames, "pulsePressFrame", blackHolePulsePressFrame,
            "pulseReleaseFrame", blackHolePulseReleaseFrame, "chargeHoldFrames", BlackHoleChargeHoldFrames(),
            "chargeArtifacts", blackHoleChargeArtifacts,
            "chargeTarget", blackHoleConfig == null ? 0f : blackHoleConfig.chosenChargeTime,
            "chargeAtRelease", blackHoleChargeAtRelease, "chargePeak", blackHoleChargePeak,
            "chargeReady", blackHoleChargeReady,
            "coreObserved", blackHoleCoreObserved, "pullObserved", blackHolePullObserved,
            "pullEvents", blackHolePullEvents, "swallowObserved", blackHoleSwallowObserved,
            "swallowEvents", blackHoleSwallowEvents, "damageObserved", blackHoleDamageObserved,
            "damageEvents", blackHoleDamageEvents, "maximumDamageToEnemy", blackHoleMaximumDamageToEnemy,
            "distortionObserved", blackHoleDistortionObserved,
            "passRegistered", blackHolePassRegistered, "passDeregistered", blackHolePassDeregistered,
            "retireObserved", blackHoleRetireObserved,
            "rowDrops", blackHoleRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampledRows", blackHoleSampledRows, "sampledFields", blackHoleSampled,
            "rowCoverage", blackHoleCreated <= 0 ? 0f : (float)blackHoleSampled / blackHoleCreated,
            "sampleSeconds", blackHoleObservedSeconds, "loadSeconds", blackHoleLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", blackHoleLoadFailure, "loadCompleteObserved", blackHoleLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", blackHoleLaneCandidate, "laneCandidates", blackHoleLaneCandidates,
            "laneScans", blackHoleLaneScans, "positiveClearance", blackHolePositiveClearance,
            "negativeClearance", blackHoleNegativeClearance, "requiredClearance", blackHoleRequiredClearance,
            "targetGuid", blackHoleTargetGuid, "targetName", blackHoleTargetName,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "notCovered", new List<string> {
                "affectsPlayer / damageToPlayerPerSecond: declared on the component but never read in this build, so no native player-damage call exists to observe (the player is only pulled, as AdjustRigidbodyVelocity really does)",
                "debris swallow (AdjustDebrisVelocity destroying debris inside damageRadius): real shell-casing debris are spawned by the fixture as the H-tier load and are walked by the component's own core loop; whether each one is destroyed depends on the field's own real damageRadius/pull and is published as debrisDestroyed, not asserted",
                "enemy AI firing: the fixed incoming projectiles are spawned through the target's own real AIBulletBank entry at fixed positions/directions/times with the enemy AI disabled, so the enemy's own attack decision code is not exercised",
                "the prefab's own visual asset identity beyond the sprite/material names: the running prefab publishes no sprite/material name, so no asset-file identity is bound",
                "Outer Limits / Hell synergy branches: the plain non-synergy configuration is required by the checks",
                "a run where the charge never passes the discovered charge entry's own ChargeTime: the release selects an earlier entry that carries no projectile and created stays 0"
            },
            "boundary", "Original vanilla BlackHoleDoer field: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile carries the original BlackHoleDoer, and that gun is equipped through the player's own "
                + "inventory and fired through the player's own native input path (press, real charge hold, release - all across "
                + "whole frames, because the module is charged). The pull on a real in-range rigidbody, the swallow of a real "
                + "in-centre projectile, the DamageOverTime applied to a real engaged non-boss target inside damageRadius, the "
                + "distortion pass the component's own Start registers and its own OnDestroy deregisters, and the field's own "
                + "three-phase lifecycle are all the engine's own code; this fixture only observes them. One real engaged target "
                + "with normal damage and collision is spawned so the damage path really executes. No offline GUID is bound, no "
                + "name is guessed, no source default is published as the prefab's value, and no velocity, direction or damage is "
                + "written by the fixture. Motion samples the real field for a bounded, stride-keyed subset; Performance writes no "
                + "per-object trajectory rows and reuses the shared frame series. This observation is not a performance "
                + "qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Black hole evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(BlackHolePlainJson(data)));
    }
}
