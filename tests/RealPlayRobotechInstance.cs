// #41 (parent #23): the original vanilla RobotechProjectile lock state machine and its
// counter-curve. The gun, its ProjectileModule, the real RobotechProjectile component, the real
// prefab and the real projectiles are the originals; nothing here re-implements the lock search,
// the angular tracking or the reverse bend.
//
// What the original component really does (decompiled/RobotechProjectile.cs:6,72,133,253,262,340):
//   * Start  -> `m_mode` starts `InitialTarget` and the aim point comes from the owner: a player's
//               own `unadjustedAimPoint`, an AI actor's nearest player, a `DumbGunShooter`'s
//               forward point, or a spawn modifier's `initialOverrideTargetPoint`. When
//               `initialDumfireTime > 0` the mode is forced to `InitialDumbfire`. `m_targetSearchTimer`
//               is seeded with `searchTime`, so the search window is already open at t=0.
//   * Update -> `InitialDumbfire` counts `initialDumfireTime` and then hands over to
//               `InitialTarget`/`TargetLocked`; `InitialTarget` walks the room's real
//               `GetActiveEnemies(All)` list, keeps the closest live actor to the aim point (or a
//               random one when `targetAcquisitionRandom`) and switches to `TargetLocked`; a
//               `TargetLocked` whose target became invalid re-acquires only when
//               `reacquiresTargets`, otherwise it becomes `Dumbfire`; a lost lock
//               (`canLoseTarget` and a bearing error past 90 degrees) also becomes `Dumbfire`.
//   * Move   -> turns the heading toward the target point at `angularAcceleration` degrees/second
//               (clamped to the remaining error). While the counter-curve state is `Ready`, the
//               moment the heading is within 1 degree of the bearing AND the target is farther away
//               than `counterCurveMaxDistance`, the original's own draw either ends the curve
//               (`Done`) or starts a real reverse bend (`Active`) that rotates the heading AWAY
//               from the target for `counterCurveDuration` seconds by `counterCurveDeltaAngle`.
//               `ForceCurveDirection` is the `Mandated` variant of the same state machine.
// So the lock search, the lock-loss transition, the `Dumbfire` state and the reverse bend are the
// engine's own code. This entry drives them through the player's own native fire path and observes
// them; it never rewrites the trajectory, the aim point or any state field.
//
// Boundaries (what this file does not claim)
//   * No offline prefab/GUID binding: the gun, its module/variant slot, the prefab, the component
//     list, the sprite, the material and every configuration value are discovered from the
//     *running* `PickupObjectDatabase.Instance.Objects` by keeping every Gun whose own normal or
//     charged module projectile carries the original `RobotechProjectile`. The published gunId is
//     the one the database lookup really returned. The published configuration values are the ones
//     the prefab *component* really holds - the decompiled field initialisers are never presented
//     as Prefab values - and the AI BulletBank key `mechRocket`
//     (decompiled/SackKnightAttackBehavior.cs:314) is never used as a Prefab name.
//   * The client never re-drives the original trajectory and never re-selects a target: it only
//     observes the product's own player-shot replication (0x77/0x78 plus the visual replay). The
//     vanilla teleport, curve, reversal and state switching are the engine's own behaviour and are
//     never reported as a sync defect.
//   * Motion writes a bounded per-shot native state + same-time trajectory series; Performance
//     writes no per-bullet rows at all and reuses the shared low-overhead frame series, so the
//     motion measurement and the pressure measurement stay separate paths.
//
// The request parameters are the existing ones (`-etgm-projectile-count`,
// `-etgm-projectile-observation Motion|Performance`, `-etgm-projectile-seconds`) and the fixture
// arena gate (`-etgm-projectile-arena true`).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string RobotechInstanceId = "robotech-lock-countercurve";
    private const int RobotechMaximumRows = 60000;
    private const int RobotechMaximumSamples = 48;
    private const int RobotechMaximumStateRows = 24;
    // The reverse bend is measured, not counted: the heading really has to swing this many degrees
    // away from the target bearing while the native state is `Active`. It is a measurement floor,
    // not a request threshold - the demanded behaviour either happened or it did not.
    private const float RobotechCurveBendFloorDegrees = 0.5f;
    private const float RobotechSafetyMargin = 1.5f;
    private const float RobotechLookaheadSeconds = 1f;
    private static readonly string[] RobotechModeNames =
        new string[] { "InitialDumbfire", "InitialTarget", "TargetLocked", "Dumbfire" };
    private static readonly string[] RobotechCurveNames =
        new string[] { "Ready", "Active", "Done", "Mandated" };

    private bool RobotechMode { get { return projectileInstanceId == RobotechInstanceId; } }

    // The real runtime discovery result: the identity and the configuration of the original
    // RobotechProjectile prefab this run actually fired.
    private sealed class RobotechConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int gunQuality;
        public int moduleIndex, variantIndex;
        public bool chargedModule;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce;
        // The values the prefab component itself really holds (not the decompiled initialisers).
        public float angularAcceleration, searchRadius, searchTime, counterCurveChance,
            counterCurveDuration, counterCurveMaxDistance, initialDumfireTime;
        public bool canLoseTarget, reacquiresTargets, targetAcquisitionRandom, selectRandomAutoAimTarget;
        public bool collidesWithPlayer, collideWithTileMap, usesCustomAccelerationCurve;
        public string discoverySource;
    }

    // One real original missile, observed. The native state series is a bounded, per-shot row set:
    // the mode and the counter-curve state the engine's own fields really held at each sample.
    private sealed class RobotechShot
    {
        public RobotechProjectile native;
        public Projectile projectile;
        public uint shotId;
        public int ordinal, firstFrame, lastFrame, rows;
        public string initialState, finalState;
        public bool sawInitialDumbfire, sawInitialTarget, sawTargetLocked, sawDumbfire;
        public bool sawCurveReady, sawCurveActive, sawCurveDone, sawCurveMandated;
        public bool curveBendMeasured, curveSignConsistent;
        public float curveDeltaAngle, curveBendDegrees, curveStartError, curveEndError;
        public int curveActiveFrames, curveWindows;
        public bool goodLockSeen, lockLossSeen;
        public float minimumAngleError, maximumAngleError;
        public string lockLossTransition;
        public bool visible, ended;
        public string end, trailAsset;
        public Vector2 origin, extreme;
        public float maximumExcursion;
        public long spawnedAt, endedAt;
        public readonly List<Vector2> samples = new List<Vector2>();
        public readonly List<string> stateRows = new List<string>();
    }

    private RobotechConfig robotechConfig;
    private readonly List<RobotechShot> robotechShots = new List<RobotechShot>();
    private readonly Dictionary<RobotechProjectile, RobotechShot> robotechByProjectile =
        new Dictionary<RobotechProjectile, RobotechShot>();
    private readonly List<AIActor> robotechTargets = new List<AIActor>();
    private readonly Dictionary<AIActor, float> robotechTargetDirection = new Dictionary<AIActor, float>();
    private readonly List<string> robotechLoads = new List<string>();
    private readonly List<Dictionary<string, object>> robotechCheckRows = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> robotechSightings = new List<Dictionary<string, object>>();
    private readonly HashSet<uint> robotechClientIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> robotechClientFirstSeen = new Dictionary<uint, long>();
    private readonly List<float> robotechLiveCounts = new List<float>();
    private readonly List<float> robotechTrailCounts = new List<float>();
    private readonly List<float> robotechSearchCounts = new List<float>();
    private bool robotechRunning, robotechMotion, robotechValidated, robotechPassed;
    private bool robotechTargetLockedSeen, robotechCounterCurveSeen, robotechCounterCurveBent;
    private bool robotechLockLossSeen, robotechInitialFlightSeen, robotechGoodLockSeen;
    private bool robotechLoadCompleteObserved;
    private int robotechCreated, robotechUnbound, robotechDuplicate, robotechDispatched;
    private int robotechPeakAlive, robotechSourcePeak, robotechRowsDropped, robotechStateRowsDropped;
    private int robotechPeakSearchCandidates, robotechPeakSearchBuffer, robotechPeakTrailBones;
    private int robotechCurveWindows, robotechCurveBendShots;
    private int robotechMotionStride;
    private float robotechObservedSeconds, robotechLoadSeconds;
    private string robotechLoadFailure, robotechObservation;
    private Vector2 robotechAxisAlignment, robotechFirePoint;
    private float robotechPositiveClearance, robotechNegativeClearance, robotechRequiredClearance;
    private int robotechLaneCandidate, robotechLaneCandidates, robotechLaneScans;
    private AIActor robotechTargetPrefab;
    private string robotechTargetGuid, robotechTargetName;
    private PlayerController robotechPlayer;
    private Gun robotechEquipped, robotechPreviousGun;
    private float robotechFireAt;
    private bool robotechWeaponGranted;
    private string robotechEquipPath;
    private float robotechStartedAt;

    // The original component's own private state, read read-only. `m_mode` and `m_counterCurveState`
    // are private nested enums, so their values are published through the same field the engine
    // writes and named by the original declaration order (RobotechProjectile.cs:8/:16).
    private static readonly FieldInfo RobotechModeField = AccessTools.Field(typeof(RobotechProjectile), "m_mode");
    private static readonly FieldInfo RobotechCurveField = AccessTools.Field(typeof(RobotechProjectile), "m_counterCurveState");
    private static readonly FieldInfo RobotechCurveDeltaField = AccessTools.Field(typeof(RobotechProjectile), "m_counterCurveDeltaAngle");
    private static readonly FieldInfo RobotechCurveTimerField = AccessTools.Field(typeof(RobotechProjectile), "m_counterCurveTimer");
    private static readonly FieldInfo RobotechTargetPointField = AccessTools.Field(typeof(RobotechProjectile), "m_targetPoint");
    private static readonly FieldInfo RobotechGoodLockField = AccessTools.Field(typeof(RobotechProjectile), "m_hasGoodLock");
    private static readonly FieldInfo RobotechCurrentTargetField = AccessTools.Field(typeof(RobotechProjectile), "m_currentTarget");
    private static readonly FieldInfo RobotechSearchBufferField = AccessTools.Field(typeof(RobotechProjectile), "s_activeEnemies");
    private static readonly FieldInfo RobotechDirectionField = AccessTools.Field(typeof(Projectile), "m_currentDirection");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry
    // the original RobotechProjectile component. Nothing about the answer is restated offline.
    private static bool DiscoverRobotechConfig(out RobotechConfig config, out string failure)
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
        RobotechConfig chosen = null;
        int matches = 0;
        List<string> candidates = new List<string>();
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex;
            int variantIndex;
            Projectile prefab;
            bool charged;
            if (!FindRobotechModule(gun, out moduleIndex, out variantIndex, out prefab, out charged)) continue;
            matches++;
            RobotechConfig candidate = DescribeRobotechConfig(gun, moduleIndex, variantIndex, prefab, charged);
            if (candidate == null) continue;
            candidates.Add("id=" + candidate.gunId + " gun=" + candidate.gunName + " quality="
                + candidate.gunQuality + " module=" + candidate.moduleIndex + " variant=" + candidate.variantIndex
                + " prefab=" + candidate.prefabName);
            // An EXCLUDED-quality gun is the synergy-only re-registration of the same original
            // prefab; it is recorded but never chosen while a normally registered gun exists.
            if (gun.quality == PickupObject.ItemQuality.EXCLUDED) continue;
            if (chosen == null || candidate.gunId < chosen.gunId) chosen = candidate;
        }
        if (chosen == null)
        {
            failure = "no running Gun carries the original RobotechProjectile in any module";
            return false;
        }
        chosen.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) carry it; candidates: " + String.Join(" | ", candidates.ToArray());
        config = chosen;
        return true;
    }

    // Every published configuration value below is read from the prefab component that the running
    // database really holds. The decompiled field initialisers are not used anywhere in this file.
    private static RobotechConfig DescribeRobotechConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, bool charged)
    {
        RobotechProjectile native = prefab.GetComponent<RobotechProjectile>();
        if (native == null) return null;
        RobotechConfig config = new RobotechConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.gunName;
        config.gunQuality = (int)gun.quality;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.usesCustomAccelerationCurve = prefab.baseData.UsesCustomAccelerationCurve;
        config.angularAcceleration = native.angularAcceleration;
        config.searchRadius = native.searchRadius;
        config.searchTime = native.searchTime;
        config.canLoseTarget = native.canLoseTarget;
        config.reacquiresTargets = native.reacquiresTargets;
        config.targetAcquisitionRandom = native.targetAcquisitionRandom;
        config.counterCurveChance = native.counterCurveChance;
        config.counterCurveDuration = native.counterCurveDuration;
        config.counterCurveMaxDistance = native.counterCurveMaxDistance;
        config.initialDumfireTime = native.initialDumfireTime;
        config.selectRandomAutoAimTarget = native.selectRandomAutoAimTarget;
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

    private static bool FindRobotechModule(Gun gun, out int moduleIndex, out int variantIndex,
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
                    if (candidate != null && candidate.GetComponent<RobotechProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = false; return true; }
                }
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null
                        ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null && candidate.GetComponent<RobotechProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = true; return true; }
                }
        }
        return false;
    }

    // The lockable moving target comes from the running EnemyDatabase, never an offline GUID. The
    // original search gathers ordinary room actors that carry a real health haver and a real
    // specRigidbody, so a boss or a boss-only prefab is refused here exactly like the boomerang
    // entry refuses it.
    private static bool FindRobotechTarget(out AIActor prefab, out string guid, out string name, out string failure)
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
            if (candidate.healthHaver == null || candidate.specRigidbody == null) continue;
            if (candidate.GetComponent<CompanionController>() != null) continue;
            if (candidate.healthHaver.IsBoss) continue;
            prefab = candidate;
            guid = entry.myGuid;
            name = entry.name;
            return true;
        }
        failure = "no ordinary EnemyDatabase entry has a health haver and a rigidbody";
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallRobotechDiagnostics(Harmony observation)
    {
        if (!RobotechMode) return;
        robotechMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        robotechObservation = robotechMotion ? "Motion" : "Performance";
        // Real missiles are created by the engine's own fire path, so the capture hook is the real
        // Projectile creation entry point, exactly like the other instance entries.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "RobotechAfterStart"));
        // The original component's own state machine: a read-only postfix on its own Update sees the
        // mode and the counter-curve state the engine just settled on, after base.Update ran Move.
        observation.Patch(AccessTools.Method(typeof(RobotechProjectile), "Update"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "RobotechAfterUpdate"));
    }

    public static void RobotechAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.robotechRunning || __instance == null) return;
        RobotechProjectile native = __instance.GetComponent<RobotechProjectile>();
        if (native == null) return;
        p.OnRobotechProjectile(__instance, native);
    }

    public static void RobotechAfterUpdate(RobotechProjectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.robotechRunning || __instance == null) return;
        RobotechShot shot;
        if (!p.robotechByProjectile.TryGetValue(__instance, out shot)) return;
        p.ObserveRobotechState(shot);
    }

    private void OnRobotechProjectile(Projectile projectile, RobotechProjectile native)
    {
        if (robotechByProjectile.ContainsKey(native)) { robotechDuplicate++; return; }
        RobotechShot shot = new RobotechShot();
        shot.projectile = projectile;
        shot.native = native;
        shot.ordinal = robotechShots.Count;
        shot.origin = projectile.specRigidbody == null
            ? projectile.transform.position.XY() : projectile.specRigidbody.UnitCenter;
        shot.extreme = shot.origin;
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.minimumAngleError = float.MaxValue;
        shot.maximumAngleError = float.MinValue;
        shot.initialState = RobotechEnumName(RobotechModeField, native, RobotechModeNames);
        shot.visible = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy;
        Transform trail = projectile.transform.Find("Trail");
        TrailController controller = projectile.GetComponentInChildren<TrailController>();
        shot.trailAsset = controller == null ? null : "TrailController:" + controller.name
            + ":flipUvsY=" + controller.FlipUvsY.ToString();
        if (trail != null) shot.trailAsset = (shot.trailAsset == null ? "Trail:" + trail.name : shot.trailAsset);
        robotechShots.Add(shot);
        robotechByProjectile.Add(native, shot);
        robotechCreated++;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (robotechRunning && shot.endedAt == 0)
            {
                shot.endedAt = Stopwatch.GetTimestamp();
                shot.lastFrame = Time.frameCount;
                // The engine's own end of the object: `Projectile.HandleDestruction` raises
                // `OnDestruction` on the real end path (decompiled/Projectile.cs:1485), and the
                // destroy mode the projectile really carried names which path ended it.
                shot.ended = true;
                shot.end = "OnDestruction:" + ending.DestroyMode.ToString();
            }
        };
        Log("ROBOTECH spawn ordinal=" + shot.ordinal + " prefab=" + projectile.name
            + " gun=" + robotechConfig.gunId + " module=" + robotechConfig.moduleIndex
            + " variant=" + robotechConfig.variantIndex + " mode=" + shot.initialState
            + " speed=" + projectile.baseData.speed.ToString("R", CultureInfo.InvariantCulture)
            + " damage=" + projectile.baseData.damage.ToString("R", CultureInfo.InvariantCulture)
            + " player=" + projectile.collidesWithPlayer + " tiles="
            + (projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap)
            + " trail=" + shot.trailAsset);
    }

    // The real native state of this missile, read from the component's own fields. The measured
    // counter-curve is the heading really swinging AWAY from the target bearing while the engine's
    // own state is `Active`; the number of direction-sign changes is never used as the criterion.
    private void ObserveRobotechState(RobotechShot shot)
    {
        if (shot == null || shot.native == null) return;
        string mode = RobotechEnumName(RobotechModeField, shot.native, RobotechModeNames);
        string curve = RobotechEnumName(RobotechCurveField, shot.native, RobotechCurveNames);
        bool goodLock = RobotechBool(RobotechGoodLockField, shot.native);
        float deltaAngle = RobotechFloat(RobotechCurveDeltaField, shot.native);
        float curveTimer = RobotechFloat(RobotechCurveTimerField, shot.native);
        Vector2 direction = RobotechDirection(shot.projectile);
        Vector2 targetPoint = RobotechVector(RobotechTargetPointField, shot.native);
        Vector2 center = shot.projectile.specRigidbody == null
            ? shot.projectile.transform.position.XY() : shot.projectile.specRigidbody.UnitCenter;
        Vector2 bearing = targetPoint - center;
        float heading = BraveMathCollege.Atan2Degrees(direction);
        float error = BraveMathCollege.ClampAngle180(BraveMathCollege.Atan2Degrees(bearing) - heading);
        float absError = Mathf.Abs(error);
        bool hasTarget = RobotechCurrentTargetField != null
            && RobotechCurrentTargetField.GetValue(shot.native) != null;
        shot.finalState = mode;
        shot.sawInitialDumbfire = shot.sawInitialDumbfire || mode == "InitialDumbfire";
        shot.sawInitialTarget = shot.sawInitialTarget || mode == "InitialTarget";
        shot.sawTargetLocked = shot.sawTargetLocked || mode == "TargetLocked";
        shot.sawDumbfire = shot.sawDumbfire || mode == "Dumbfire";
        shot.sawCurveReady = shot.sawCurveReady || curve == "Ready";
        shot.sawCurveActive = shot.sawCurveActive || curve == "Active";
        shot.sawCurveDone = shot.sawCurveDone || curve == "Done";
        shot.sawCurveMandated = shot.sawCurveMandated || curve == "Mandated";
        shot.goodLockSeen = shot.goodLockSeen || goodLock;
        if (absError < shot.minimumAngleError) shot.minimumAngleError = absError;
        if (absError > shot.maximumAngleError) shot.maximumAngleError = absError;
        // The loss-of-lock transition the original really performs: a locked missile whose bearing
        // error passed 90 degrees becomes `Dumbfire` (RobotechProjectile.cs:238).
        if (mode == "Dumbfire" && shot.sawTargetLocked && !shot.lockLossSeen)
        {
            shot.lockLossSeen = true;
            shot.lockLossTransition = "TargetLocked->Dumbfire at frame " + Time.frameCount
                + " bearingError=" + absError.ToString("F3", CultureInfo.InvariantCulture);
            robotechLockLossSeen = true;
        }
        if (mode == "TargetLocked") robotechTargetLockedSeen = true;
        if (goodLock) robotechGoodLockSeen = true;
        if (mode == "InitialTarget" || mode == "InitialDumbfire" || mode == "Dumbfire") robotechInitialFlightSeen = true;
        // The reverse bend, measured across the whole `Active` window.
        if (curve == "Active")
        {
            if (shot.curveActiveFrames == 0)
            {
                shot.curveStartError = error;
                shot.curveDeltaAngle = deltaAngle;
                // A new window starts from its own measured bearing error, so a second window can
                // never inherit a previous window's bend.
                shot.curveBendDegrees = 0f;
                shot.curveWindows++;
                robotechCurveWindows++;
            }
            shot.curveActiveFrames++;
            robotechCounterCurveSeen = true;
            float bend = absError - Mathf.Abs(shot.curveStartError);
            if (bend > shot.curveBendDegrees) shot.curveBendDegrees = bend;
            shot.curveEndError = error;
        }
        else if (shot.curveActiveFrames > 0)
        {
            // The window really closed: what the original's own delta angle produced is a bend away
            // from the target when the error kept its sign and grew.
            if (shot.curveBendDegrees > RobotechCurveBendFloorDegrees
                && Mathf.Sign(shot.curveStartError) == Mathf.Sign(shot.curveEndError))
            {
                shot.curveBendMeasured = true;
                shot.curveSignConsistent = true;
                robotechCounterCurveBent = true;
                robotechCurveBendShots++;
            }
            shot.curveActiveFrames = 0;
        }
        if (curve == "Mandated")
        {
            robotechCounterCurveSeen = true;
            shot.sawCurveMandated = true;
        }
        if (robotechMotion)
        {
            if (shot.stateRows.Count < RobotechMaximumStateRows)
                shot.stateRows.Add("frame=" + Time.frameCount + " t="
                    + (Time.realtimeSinceStartup - robotechStartedAt).ToString("F4", CultureInfo.InvariantCulture)
                    + " mode=" + mode + " curve=" + curve + " goodLock=" + goodLock
                    + " hasTarget=" + hasTarget + " curveDelta=" + deltaAngle.ToString("F3", CultureInfo.InvariantCulture)
                    + " curveTimer=" + curveTimer.ToString("F3", CultureInfo.InvariantCulture)
                    + " bearingError=" + error.ToString("F3", CultureInfo.InvariantCulture)
                    + " distance=" + bearing.magnitude.ToString("F3", CultureInfo.InvariantCulture)
                    + " headingError=" + absError.ToString("F3", CultureInfo.InvariantCulture));
            else robotechStateRowsDropped++;
        }
    }

    // ---- observation -----------------------------------------------------------
    private void ObserveRobotechFrame()
    {
        if (!robotechRunning) return;
        // These are the player's own shots, and the product replicates player shots on its own
        // 0x77/0x78 channel with its own live table (localPlayerShots on the sender, teammateShots
        // on the receiver), not on the enemy-projectile channel. The live count therefore comes from
        // the product's own player-shot table, read only; no parallel identity is invented here.
        IDictionary shots = Field<IDictionary>(role == "A" ? "localPlayerShots" : "teammateShots");
        int live = shots == null ? 0 : shots.Count;
        if (live > robotechPeakAlive) robotechPeakAlive = live;
        // The real target-search load the original's own search walks, and the trail load its own
        // visual resource carries. Both are read-only and neither is a per-bullet trajectory row.
        RoomHandler room = robotechPlayer == null ? null : robotechPlayer.CurrentRoom;
        if (room != null)
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            int count = enemies == null ? 0 : enemies.Count;
            if (count > robotechPeakSearchCandidates) robotechPeakSearchCandidates = count;
            robotechSearchCounts.Add(count);
        }
        int buffer = RobotechSearchBufferLength();
        if (buffer > robotechPeakSearchBuffer) robotechPeakSearchBuffer = buffer;
        if (role == "A")
        {
            int sourceLive = 0;
            int trail = 0;
            foreach (RobotechShot shot in robotechShots)
            {
                if (shot.projectile == null) continue;
                if (shot.shotId == 0) RecordRobotechShotId(shot);
                if (shot.endedAt == 0 && shot.projectile.gameObject.activeInHierarchy)
                {
                    sourceLive++;
                    if (shot.shotId == 0) robotechUnbound++;
                }
                Vector2 here = shot.projectile.specRigidbody == null
                    ? shot.projectile.transform.position.XY() : shot.projectile.specRigidbody.UnitCenter;
                float distance = Vector2.Distance(here, shot.origin);
                if (distance > shot.maximumExcursion) { shot.maximumExcursion = distance; shot.extreme = here; }
                int bones = RobotechTrailBones(shot.projectile);
                if (bones > 0) trail += bones;
                if (robotechMotion && shot.endedAt == 0)
                {
                    int stride = robotechMotionStride <= 0 ? 1 : robotechMotionStride;
                    if (shot.ordinal % stride == 0 && shot.samples.Count < RobotechMaximumSamples)
                    { shot.samples.Add(here); shot.rows++; }
                    else if (shot.ordinal % stride == 0) robotechRowsDropped++;
                }
            }
            if (sourceLive > robotechSourcePeak) robotechSourcePeak = sourceLive;
            if (trail > robotechPeakTrailBones) robotechPeakTrailBones = trail;
            robotechTrailCounts.Add(trail);
            robotechLiveCounts.Add(sourceLive);
            MoveRobotechTargets();
        }
        else if (shots != null)
        {
            // The client only observes the replicated objects the product really created. It never
            // re-drives the original lock search and never re-selects a target.
            foreach (DictionaryEntry entry in shots)
            {
                object frame = Member<object>(entry.Value, "frame");
                if (frame == null) continue;
                uint id = Member<uint>(frame, "id");
                if (id == 0) continue;
                RecordRobotechSighting(id, entry.Value);
            }
        }
    }

    // The product's own player-shot identity for a real missile: the 0x77 id the sender really
    // assigned to this projectile. It is read from the product's own table, never invented here.
    private void RecordRobotechShotId(RobotechShot shot)
    {
        if (shot.shotId != 0 || shot.projectile == null) return;
        IDictionary shots = Field<IDictionary>("localPlayerShots");
        if (shots == null) return;
        foreach (DictionaryEntry entry in shots)
        {
            object frame = Member<object>(entry.Value, "frame");
            if (frame == null) continue;
            Projectile owner = Member<Projectile>(frame, "projectile");
            if (!ReferenceEquals(owner, shot.projectile)) continue;
            shot.shotId = Member<uint>(frame, "id");
            robotechLoads.Add("ordinal=" + shot.ordinal + " shotId=" + shot.shotId.ToString(CultureInfo.InvariantCulture)
                + " at=" + Time.realtimeSinceStartup.ToString("F4", CultureInfo.InvariantCulture));
            return;
        }
    }

    private void RecordRobotechSighting(uint id, object playerShot)
    {
        if (id == 0) return;
        robotechClientIds.Add(id);
        if (robotechClientFirstSeen.ContainsKey(id)) return;
        long now = Stopwatch.GetTimestamp();
        robotechClientFirstSeen.Add(id, now);
        bool visible = false;
        string spriteName = null;
        try
        {
            tk2dSprite visual = Member<tk2dSprite>(playerShot, "visual");
            if (visual != null)
            {
                spriteName = visual.name;
                visible = visual.renderer != null && visual.renderer.enabled && visual.gameObject.activeInHierarchy;
            }
        }
        catch (Exception) { }
        robotechSightings.Add(RobotechObject("worldId", id, "firstSeenAt", now, "visible", visible,
            "visual", spriteName));
    }

    private static int RobotechSearchBufferLength()
    {
        if (RobotechSearchBufferField == null) return 0;
        try
        {
            object value = RobotechSearchBufferField.GetValue(null);
            IList list = value as IList;
            return list == null ? 0 : list.Count;
        }
        catch (Exception) { return 0; }
    }

    // The real trail resource load: the bones the original missile's own TrailController holds.
    private static int RobotechTrailBones(Projectile projectile)
    {
        if (projectile == null) return 0;
        TrailController controller = projectile.GetComponentInChildren<TrailController>();
        if (controller == null) return 0;
        try
        {
            FieldInfo bones = AccessTools.Field(typeof(TrailController), "m_bones");
            if (bones == null) return 0;
            object value = bones.GetValue(controller);
            if (value == null) return 0;
            PropertyInfo count = value.GetType().GetProperty("Count");
            return count == null ? 0 : Convert.ToInt32(count.GetValue(value, null), CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0; }
    }

    private static string RobotechEnumName(FieldInfo field, object target, string[] names)
    {
        if (field == null || target == null) return null;
        try
        {
            object value = field.GetValue(target);
            if (value == null) return null;
            int index = Convert.ToInt32(value, CultureInfo.InvariantCulture);
            return index >= 0 && index < names.Length ? names[index] : "Unknown:" + index;
        }
        catch (Exception) { return null; }
    }

    private static bool RobotechBool(FieldInfo field, object target)
    {
        if (field == null || target == null) return false;
        try
        {
            object value = field.GetValue(target);
            return value is bool && (bool)value;
        }
        catch (Exception) { return false; }
    }

    private static float RobotechFloat(FieldInfo field, object target)
    {
        if (field == null || target == null) return 0f;
        try
        {
            object value = field.GetValue(target);
            return value == null ? 0f : Convert.ToSingle(value, CultureInfo.InvariantCulture);
        }
        catch (Exception) { return 0f; }
    }

    private static Vector2 RobotechVector(FieldInfo field, object target)
    {
        if (field == null || target == null) return Vector2.zero;
        try
        {
            object value = field.GetValue(target);
            return value is Vector2 ? (Vector2)value : Vector2.zero;
        }
        catch (Exception) { return Vector2.zero; }
    }

    private static Vector2 RobotechDirection(Projectile projectile)
    {
        if (projectile == null || RobotechDirectionField == null) return Vector2.zero;
        try
        {
            object value = RobotechDirectionField.GetValue(projectile);
            return value is Vector2 ? (Vector2)value : Vector2.zero;
        }
        catch (Exception) { return Vector2.zero; }
    }

    // The lockable target really moves, and it really reverses: its own `BehaviorOverridesVelocity`
    // / `BehaviorVelocity` path (decompiled/AIActor.cs:430 `VoluntaryMovementVelocity`, consumed by
    // the actor's own Update at :1264) is what carries the velocity into the rigidbody, so the
    // actor walks its lane through the engine's own movement code and no transform is written
    // directly. Its damage, collision, health and rendering stay untouched; only its own health
    // floor is raised so a run is not cut short.
    private void MoveRobotechTargets()
    {
        if (role != "A") return;
        float span = Mathf.Max(2f, robotechPositiveClearance - 4f);
        float speed = 2f;
        for (int i = 0; i < robotechTargets.Count; i++)
        {
            AIActor target = robotechTargets[i];
            if (target == null || target.specRigidbody == null || target.healthHaver == null
                || !target.healthHaver.IsAlive) continue;
            float direction;
            robotechTargetDirection.TryGetValue(target, out direction);
            if (direction == 0f) { direction = 1f; robotechTargetDirection[target] = 1f; }
            Vector2 center = target.specRigidbody.UnitCenter;
            float travelled = Vector2.Dot(center - robotechFirePoint, robotechAxisAlignment);
            if (direction > 0f && travelled >= span) { direction = -1f; robotechTargetReversals++; }
            else if (direction < 0f && travelled <= Mathf.Max(1f, span * 0.35f)) { direction = 1f; robotechTargetReversals++; }
            robotechTargetDirection[target] = direction;
            // The engine's own consumer of this pair is `VoluntaryMovementVelocity`
            // (decompiled/AIActor.cs:430) and the actor's own Update at :1264 writes it into the
            // rigidbody, so the walk to the far end of the lane and back is native movement and
            // never a transform write.
            target.BehaviorOverridesVelocity = true;
            target.BehaviorVelocity = robotechAxisAlignment * (speed * direction);
        }
    }

    private int robotechTargetReversals;

    // ---- driver ----------------------------------------------------------------
    private IEnumerator RobotechLockCounterCurveChecks()
    {
        robotechPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(robotechPlayer != null && robotechPlayer.healthHaver != null
            && robotechPlayer.CurrentRoom != null, "NOT_OBSERVED", "robotech has a native current room");
        RoomHandler room = robotechPlayer.CurrentRoom;
        float oldMaximum = robotechPlayer.healthHaver.GetMaxHealth();
        float oldHealth = robotechPlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate;
        int oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 41;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room,
                out arenaProblem, out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "robotech runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!robotechPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "robotech keeps normal damage authority");
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverRobotechConfig(out robotechConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original RobotechProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
                Log("ROBOTECH-CONFIG gunId=" + robotechConfig.gunId + " gun=" + robotechConfig.gunName
                    + " quality=" + robotechConfig.gunQuality + " module=" + robotechConfig.moduleIndex
                    + " variant=" + robotechConfig.variantIndex + " charged=" + robotechConfig.chargedModule
                    + " prefab=" + robotechConfig.prefabName
                    + " speed=" + robotechConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + robotechConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + robotechConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " angularAcceleration=" + robotechConfig.angularAcceleration.ToString("R", CultureInfo.InvariantCulture)
                    + " searchTime=" + robotechConfig.searchTime.ToString("R", CultureInfo.InvariantCulture)
                    + " searchRadius=" + robotechConfig.searchRadius.ToString("R", CultureInfo.InvariantCulture)
                    + " counterCurveChance=" + robotechConfig.counterCurveChance.ToString("R", CultureInfo.InvariantCulture)
                    + " counterCurveDuration=" + robotechConfig.counterCurveDuration.ToString("R", CultureInfo.InvariantCulture)
                    + " counterCurveMaxDistance=" + robotechConfig.counterCurveMaxDistance.ToString("R", CultureInfo.InvariantCulture)
                    + " initialDumfireTime=" + robotechConfig.initialDumfireTime.ToString("R", CultureInfo.InvariantCulture)
                    + " canLoseTarget=" + robotechConfig.canLoseTarget
                    + " reacquiresTargets=" + robotechConfig.reacquiresTargets
                    + " targetAcquisitionRandom=" + robotechConfig.targetAcquisitionRandom
                    + " selectRandomAutoAimTarget=" + robotechConfig.selectRandomAutoAimTarget
                    + " customAccelCurve=" + robotechConfig.usesCustomAccelerationCurve
                    + " player=" + robotechConfig.collidesWithPlayer + " tiles=" + robotechConfig.collideWithTileMap
                    + " sprite=" + robotechConfig.spriteName + " material=" + robotechConfig.materialName
                    + " components=" + robotechConfig.componentList + " source=" + robotechConfig.discoverySource);
            string targetFailure;
            bool targets = FindRobotechTarget(out robotechTargetPrefab, out robotechTargetGuid,
                out robotechTargetName, out targetFailure);
            InstanceFatal(targets, "NOT_OBSERVED",
                "the running database yields a lockable moving target: " + (targetFailure ?? "missing"));
            // The lane: the original needs the target to be beyond `counterCurveMaxDistance` when the
            // heading settles, so the required clearance is measured, never invented.
            robotechRequiredClearance = robotechConfig.counterCurveMaxDistance
                + Mathf.Max(4f, RobotechLookaheadSeconds * robotechConfig.prefabSpeed) + RobotechSafetyMargin;
            Vector2 center = room.area.UnitCenter;
            robotechAxisAlignment = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            robotechFirePoint = center;
            robotechPositiveClearance = 0f;
            bool lane = SelectRobotechLane(room);
            InstanceFatal(lane && robotechPositiveClearance >= robotechRequiredClearance, "FAIL_ARENA",
                "robotech fixed lane search has sufficient flight clearance positive="
                + robotechPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + robotechRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            adjusted = true;
            robotechPlayer.healthHaver.SetHealthMaximum(1000f);
            robotechPlayer.healthHaver.ForceSetCurrentHealth(1000f);
            Log("ROBOTECH arena room=" + room.GetRoomName() + " origin=" + Vec(robotechFirePoint)
                + " lane=" + robotechLaneCandidate + " candidates=" + robotechLaneCandidates
                + " scans=" + robotechLaneScans + " axis=" + Vec(robotechAxisAlignment)
                + " positive=" + robotechPositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + robotechNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + robotechRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + robotechConfig.gunId + " target=" + robotechTargetGuid);
            if (role == "A")
            {
                Vector2 where = robotechFirePoint + robotechAxisAlignment
                    * Mathf.Max(robotechConfig.counterCurveMaxDistance + 2.5f, 8f);
                AIActor target = AIActor.Spawn(robotechTargetPrefab, where, room, false,
                    AIActor.AwakenAnimationType.Default, false);
                if (target != null)
                {
                    if (target.behaviorSpeculator != null) target.behaviorSpeculator.enabled = false;
                    if (target.aiShooter != null) target.aiShooter.enabled = false;
                    target.State = AIActor.ActorState.Normal;
                    target.IsGone = false;
                    if (target.healthHaver != null)
                    {
                        target.healthHaver.SetHealthMaximum(100000f);
                        target.healthHaver.ForceSetCurrentHealth(100000f);
                    }
                    robotechTargets.Add(target);
                    Log("ROBOTECH target actor=" + target.name + " guid=" + target.EnemyGuid
                        + " health=" + (target.healthHaver == null ? 0f : target.healthHaver.GetCurrentHealth())
                        + " position=" + Vec(where) + " distance="
                        + Vector2.Distance(where, robotechFirePoint).ToString("F3", CultureInfo.InvariantCulture));
                }
                InstanceFatal(robotechTargets.Count == 1, "NOT_OBSERVED",
                    "one real lockable moving target is present targets=" + robotechTargets.Count);
                robotechPreviousGun = robotechPlayer.CurrentGun;
                robotechEquipped = robotechPlayer.inventory.AddGunToInventory(robotechConfig.gun, true);
                robotechWeaponGranted = robotechEquipped != null;
                InstanceFatal(robotechWeaponGranted, "NOT_OBSERVED",
                    "the discovered original gun entered the inventory");
                if (robotechEquipped != null)
                {
                    robotechEquipped.CurrentAmmo = robotechEquipped.AdjustedMaxAmmo;
                    if (robotechPlayer.CurrentGun != robotechEquipped)
                    {
                        int slot = robotechPlayer.inventory.AllGuns.IndexOf(robotechEquipped);
                        if (slot >= 0) robotechPlayer.ChangeToGunSlot(slot);
                        robotechEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else robotechEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    Log("ROBOTECH equip gun=" + robotechEquipped.PickupObjectId + " ammo="
                        + robotechEquipped.CurrentAmmo + " path=" + robotechEquipPath);
                }
                InstanceFatal(robotechPlayer.CurrentGun == robotechEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
                yield return Wait("robotech target registered by product", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                    {
                        AIActor actor = Member<AIActor>(entry.Value, "actor");
                        if (actor == null) continue;
                        foreach (AIActor wanted in robotechTargets)
                            if (wanted == actor) return true;
                    }
                    return robotechTargets.Count == 0;
                }, 10f);
            }
            yield return Barrier("robotech-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("robotech-idle");
            BeginProjectileCasePhase(2);
            robotechRunning = true;
            robotechMotionStride = requested <= RobotechMaximumSamples ? 1
                : Mathf.CeilToInt((float)requested / RobotechMaximumSamples);
            robotechStartedAt = Time.realtimeSinceStartup;
            Log("ROBOTECH begin requested=" + requested + " seconds=" + seconds + " measurement="
                + robotechObservation + " stride=" + robotechMotionStride + " health=1000 targets=1");
            if (role == "A")
                robotechPlayer.WarpToPoint(robotechFirePoint - robotechAxisAlignment * 2.5f, false, true);
            yield return Barrier("robotech-observers-ready");
            float interval = robotechMotion
                ? Mathf.Max(0.4f, (float)seconds / (requested + 1f))
                // The pressure path fires the same real missiles in an overlapping schedule: many
                // are in the air at once, which is the load the ticket asks the performance path to
                // measure. Nothing is reduced and no effect is hidden.
                : Mathf.Max(0.08f, (float)seconds / Mathf.Max(1f, requested * 4f));
            while (Time.realtimeSinceStartup - robotechStartedAt < seconds)
            {
                if (role == "A" && robotechDispatched < requested && Time.realtimeSinceStartup >= robotechFireAt)
                {
                    DispatchRobotech(room, robotechDispatched);
                    robotechFireAt = Time.realtimeSinceStartup + interval;
                    robotechDispatched++;
                }
                robotechObservedSeconds = Time.realtimeSinceStartup - robotechStartedAt;
                yield return null;
            }
            float drainUntil = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < drainUntil && RobotechSourceAlive()) yield return null;
            robotechLoadCompleteObserved = !RobotechSourceAlive();
            if (!robotechLoadCompleteObserved)
                robotechLoadFailure = "the bounded drain grace expired with this entry's own objects still alive";
            robotechLoadSeconds = Time.realtimeSinceStartup - robotechStartedAt;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveRobotechFrame();
            ValidateRobotech();
            WriteRobotechEvidence();
            yield return Barrier("robotech-evidence");
            Check(robotechPassed, "original robotech lock/counter-curve observations recorded");
            yield return Barrier("robotech-complete");
        }
        finally
        {
            robotechRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (robotechPlayer != null)
            {
                robotechPlayer.forceFire = robotechPlayer.forceFireDown = robotechPlayer.forceFireUp = false;
                robotechPlayer.forceAimPoint = null;
                robotechPlayer.usingForcedInput = false;
                robotechPlayer.forcedInput = Vector2.zero;
            }
            if (robotechWeaponGranted && robotechEquipped != null && robotechPlayer != null)
            {
                if (robotechPreviousGun != null && robotechPlayer.inventory.AllGuns.Contains(robotechPreviousGun))
                    robotechPlayer.ChangeToGunSlot(robotechPlayer.inventory.AllGuns.IndexOf(robotechPreviousGun), false);
                robotechPlayer.inventory.RemoveGunFromInventory(robotechEquipped);
                UnityEngine.Object.Destroy(robotechEquipped.gameObject);
                Log("ROBOTECH unequip gun=" + robotechConfig.gunId);
            }
            foreach (AIActor target in robotechTargets)
                if (target != null) UnityEngine.Object.Destroy(target.gameObject);
            if (adjusted && robotechPlayer != null && robotechPlayer.healthHaver != null
                && robotechPlayer.healthHaver.IsAlive)
            {
                robotechPlayer.healthHaver.SetHealthMaximum(oldMaximum);
                robotechPlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth,
                    robotechPlayer.healthHaver.GetCurrentHealth()));
            }
            WriteRobotechEvidence();
        }
    }

    // The real fire: the player's own native input path, aimed at the moving target so the original
    // component's own Start reads the player's aim and its own Update search locks the real actor.
    private void DispatchRobotech(RoomHandler room, int ordinal)
    {
        if (robotechPlayer == null || robotechEquipped == null) return;
        Vector2 origin = robotechPlayer.CenterPosition;
        AIActor target = robotechTargets.Count > 0 ? robotechTargets[0] : null;
        Vector2 aim = target != null && target.specRigidbody != null
            ? target.specRigidbody.UnitCenter : origin + robotechAxisAlignment * 9f;
        robotechPlayer.forceAimPoint = aim;
        robotechPlayer.ForceIdleFacePoint(aim - origin, false);
        if (robotechEquipped != null) robotechEquipped.HandleAimRotation(aim);
        robotechPlayer.forceFire = true;
        robotechPlayer.forceFireDown = true;
        robotechPlayer.forceFireUp = false;
        robotechLoads.Add("ordinal=" + ordinal + " at="
            + Time.realtimeSinceStartup.ToString("F4", CultureInfo.InvariantCulture) + " aimX="
            + aim.x.ToString("R", CultureInfo.InvariantCulture) + " aimY="
            + aim.y.ToString("R", CultureInfo.InvariantCulture) + " live=" + robotechPeakAlive
            + " target=" + (target == null ? "lane" : target.name));
        Log("ROBOTECH fire ordinal=" + ordinal + " aim=" + Vec(aim) + " target="
            + (target == null ? "lane" : target.name));
        robotechPlayer.forceFire = false;
        robotechPlayer.forceFireDown = false;
        robotechPlayer.forceFireUp = true;
    }

    private bool RobotechSourceAlive()
    {
        foreach (RobotechShot shot in robotechShots)
            if (shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy)
                return true;
        return false;
    }

    // The lane selector reuses the shared instance clearance scan so the lane is a real measured
    // clearance, and only chooses a lane whose outbound reach covers the measured original
    // requirement. No obstacle is moved and no collision is changed.
    private bool SelectRobotechLane(RoomHandler room)
    {
        float required = robotechRequiredClearance;
        Vector2 center = room.area.UnitCenter;
        float diagonal = Mathf.Atan2(room.area.dimensions.y, room.area.dimensions.x);
        float best = -1f;
        for (int ring = 0; ring <= 4; ring++)
            for (int x = -ring; x <= ring; x++)
                for (int y = -ring; y <= ring; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != ring) continue;
                    Vector2 origin = center + new Vector2(x * 0.25f, y * 0.25f);
                    for (int angle = 0; angle < 36; angle++)
                    {
                        int candidate = robotechLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < required
                            || InstanceCellBlocked(origin)) continue;
                        robotechLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            robotechFirePoint = origin;
                            robotechAxisAlignment = axis;
                            robotechPositiveClearance = positive;
                            robotechNegativeClearance = negative;
                            robotechLaneCandidate = candidate;
                        }
                        if (positive >= required && negative >= required) return true;
                    }
                }
        return best >= required;
    }

    // ---- validation ------------------------------------------------------------
    private void RobotechCheckRow(bool passed, string name)
    {
        robotechCheckRows.Add(RobotechObject("name", name, "passed", passed));
        Log("ROBOTECH-CHECK " + passed + " " + name);
    }

    private void ValidateRobotech()
    {
        RobotechCheckRow(robotechConfig != null,
            "a running Gun carries the original RobotechProjectile configuration");
        RobotechCheckRow(robotechConfig != null && robotechConfig.discoverySource != null
            && robotechConfig.gunId > 0 && robotechConfig.prefabName != null && robotechConfig.prefabName.Length > 0
            && robotechConfig.componentList != null
            && robotechConfig.componentList.IndexOf("RobotechProjectile", StringComparison.Ordinal) >= 0
            && robotechConfig.spriteName != null,
            "the bound Prefab, its component list, its visual resource and its configuration were read from "
            + "the running prefab (never from the decompiled field initialisers)");
        RobotechCheckRow(robotechConfig != null && robotechConfig.counterCurveMaxDistance > 0f
            && robotechConfig.angularAcceleration > 0f,
            "the prefab's own counter-curve configuration is bound and usable");
        RobotechCheckRow(robotechRowsDropped == 0 && robotechStateRowsDropped == 0 && projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped rows or frames rowsDropped=" + robotechRowsDropped
            + " stateDropped=" + robotechStateRowsDropped + " frameDrops=" + projectileCaseFrameDrops);
        if (role == "A")
        {
            RobotechCheckRow(robotechTargets.Count == 1,
                "one real lockable moving target was present on the authority role targets="
                + robotechTargets.Count);
            RobotechCheckRow(robotechCreated > 0,
                "the engine really created original RobotechProjectile objects created=" + robotechCreated);
            RobotechCheckRow(robotechUnbound == 0 && robotechDuplicate == 0,
                "no unbound or duplicate original missile unbound=" + robotechUnbound
                + " duplicate=" + robotechDuplicate);
            RobotechCheckRow(robotechInitialFlightSeen,
                "the original straight/initial-target flight really ran");
            RobotechCheckRow(robotechTargetLockedSeen || robotechGoodLockSeen,
                "the original lock search really ran and locked a real room actor");
            // The ticket's own criterion: the reverse bend is the original state, and a zero
            // direction-sign-change count is explicitly not acceptable as evidence. What is required
            // is the native `Active`/`Mandated` state together with a measured bend of the heading
            // away from the target bearing.
            RobotechCheckRow(robotechCounterCurveSeen,
                "the original counter-curve state really became Active/Mandated windows=" + robotechCurveWindows);
            RobotechCheckRow(robotechCounterCurveBent,
                "the original counter-curve really bent the heading away from the target by more than "
                + RobotechCurveBendFloorDegrees.ToString("F2", CultureInfo.InvariantCulture) + " degrees shots="
                + robotechCurveBendShots);
            int stateRows = 0;
            int sampled = 0;
            foreach (RobotechShot shot in robotechShots)
            {
                if (shot.stateRows.Count > 0) stateRows++;
                if (shot.samples.Count > 0) sampled++;
            }
            RobotechCheckRow(robotechMotion ? robotechShots.Count > 0 && stateRows > 0 && sampled > 0 : true,
                "Motion recorded the native state series and the same-time trajectory sampled=" + sampled);
            if (robotechMotion)
            {
                // Nothing to add for Motion beyond the two rows above; the pressure path is checked
                // separately below so the two measurements cannot be mixed.
            }
            else
            {
                bool wroteRows = false;
                foreach (RobotechShot shot in robotechShots)
                    if (shot.rows != 0 || shot.samples.Count != 0) { wroteRows = true; break; }
                RobotechCheckRow(!wroteRows, "Performance wrote no per-bullet trajectory rows");
                bool wroteState = false;
                foreach (RobotechShot shot in robotechShots)
                    if (shot.stateRows.Count != 0) { wroteState = true; break; }
                RobotechCheckRow(!wroteState, "Performance wrote no per-shot native state rows");
                RobotechCheckRow(robotechPeakAlive > 0 || robotechSourcePeak > 0,
                    "Performance kept the real live counts peakAlive=" + robotechPeakAlive
                    + " sourcePeak=" + robotechSourcePeak);
            }
            RobotechCheckRow(!robotechLockLossSeen || RobotechLockLossRecorded(),
                "any recorded loss of lock is a real native TargetLocked->Dumbfire transition");
        }
        else
        {
            RobotechCheckRow(robotechClientIds.Count > 0,
                "the client really observed the replicated player-shot IDs count=" + robotechClientIds.Count);
            RobotechCheckRow(robotechByProjectile.Count == 0,
                "the client never re-drives the original lock trajectory");
            bool allVisible = robotechSightings.Count > 0;
            foreach (Dictionary<string, object> sighting in robotechSightings)
                if (!(bool)sighting["visible"]) allVisible = false;
            RobotechCheckRow(allVisible,
                "every replicated ID was observed with a visible resource sightings=" + robotechSightings.Count);
        }
        robotechValidated = true;
        robotechPassed = true;
        foreach (Dictionary<string, object> row in robotechCheckRows)
            if (!(bool)row["passed"]) robotechPassed = false;
    }

    private bool RobotechLockLossRecorded()
    {
        bool loss = false;
        foreach (RobotechShot shot in robotechShots)
            if (shot.lockLossSeen && shot.lockLossTransition != null) loss = true;
        return !robotechLockLossSeen || loss;
    }

    private static Dictionary<string, object> RobotechObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData RobotechPlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return RobotechPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = RobotechPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = RobotechPlainJson(values[i]);
        }
        return data;
    }

    private void WriteRobotechEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        foreach (RobotechShot shot in robotechShots)
        {
            List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
            if (robotechMotion)
                foreach (Vector2 point in shot.samples)
                    samples.Add(RobotechObject("x", point.x, "y", point.y));
            List<string> states = robotechMotion ? new List<string>(shot.stateRows) : new List<string>();
            shots.Add(RobotechObject("ordinal", shot.ordinal, "shotId", shot.shotId,
                "firstFrame", shot.firstFrame, "lastFrame", shot.lastFrame, "rows", shot.rows,
                "initialState", shot.initialState, "finalState", shot.finalState,
                "sawInitialDumbfire", shot.sawInitialDumbfire, "sawInitialTarget", shot.sawInitialTarget,
                "sawTargetLocked", shot.sawTargetLocked, "sawDumbfire", shot.sawDumbfire,
                "sawCurveReady", shot.sawCurveReady, "sawCurveActive", shot.sawCurveActive,
                "sawCurveDone", shot.sawCurveDone, "sawCurveMandated", shot.sawCurveMandated,
                "goodLockSeen", shot.goodLockSeen, "lockLossSeen", shot.lockLossSeen,
                "lockLossTransition", shot.lockLossTransition,
                "curveWindows", shot.curveWindows, "curveDeltaAngle", shot.curveDeltaAngle,
                "curveBendDegrees", shot.curveBendDegrees, "curveBendMeasured", shot.curveBendMeasured,
                "curveSignConsistent", shot.curveSignConsistent,
                "minimumAngleError", shot.minimumAngleError == float.MaxValue ? 0f : shot.minimumAngleError,
                "maximumAngleError", shot.maximumAngleError == float.MinValue ? 0f : shot.maximumAngleError,
                "maximumExcursion", shot.maximumExcursion, "visible", shot.visible,
                "trailAsset", shot.trailAsset, "ended", shot.ended, "end", shot.end,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt,
                "stateRows", states, "samples", samples));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "robotech-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0
                    + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0;
                lastGc = frame.gc0;
            }
        }
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "robotech-load.tsv")))
        {
            writer.WriteLine("sample\tliveMissiles\ttrailBones\tsearchCandidates");
            int rows = Math.Max(robotechLiveCounts.Count, Math.Max(robotechTrailCounts.Count, robotechSearchCounts.Count));
            for (int i = 0; i < rows; i++)
                writer.WriteLine(i.ToString(CultureInfo.InvariantCulture) + "\t"
                    + (i < robotechLiveCounts.Count ? robotechLiveCounts[i].ToString("F0", CultureInfo.InvariantCulture) : "-")
                    + "\t" + (i < robotechTrailCounts.Count ? robotechTrailCounts[i].ToString("F0", CultureInfo.InvariantCulture) : "-")
                    + "\t" + (i < robotechSearchCounts.Count ? robotechSearchCounts[i].ToString("F0", CultureInfo.InvariantCulture) : "-"));
        }
        if (robotechMotion)
        {
            using (StreamWriter writer = new StreamWriter(Path.Combine(output, "robotech-motion.tsv")))
            {
                writer.WriteLine("stopwatchTick\tframe\tordinal\tshotId\tx\ty");
                foreach (RobotechShot shot in robotechShots)
                    foreach (Vector2 point in shot.samples)
                        writer.WriteLine(shot.spawnedAt.ToString(CultureInfo.InvariantCulture) + "\t"
                            + shot.firstFrame.ToString(CultureInfo.InvariantCulture) + "\t"
                            + shot.ordinal.ToString(CultureInfo.InvariantCulture) + "\t"
                            + shot.shotId.ToString(CultureInfo.InvariantCulture) + "\t"
                            + point.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                            + point.y.ToString("R", CultureInfo.InvariantCulture));
            }
        }
        times.Sort();
        Dictionary<string, object> config = robotechConfig == null ? null : RobotechObject(
            "gunId", robotechConfig.gunId, "gun", robotechConfig.gunName, "quality", robotechConfig.gunQuality,
            "module", robotechConfig.moduleIndex, "variant", robotechConfig.variantIndex,
            "charged", robotechConfig.chargedModule, "prefab", robotechConfig.prefabName,
            "components", robotechConfig.componentList, "sprite", robotechConfig.spriteName,
            "material", robotechConfig.materialName, "speed", robotechConfig.prefabSpeed,
            "damage", robotechConfig.prefabDamage, "range", robotechConfig.prefabRange,
            "force", robotechConfig.prefabForce,
            "angularAcceleration", robotechConfig.angularAcceleration, "searchRadius", robotechConfig.searchRadius,
            "searchTime", robotechConfig.searchTime, "canLoseTarget", robotechConfig.canLoseTarget,
            "reacquiresTargets", robotechConfig.reacquiresTargets,
            "targetAcquisitionRandom", robotechConfig.targetAcquisitionRandom,
            "counterCurveChance", robotechConfig.counterCurveChance,
            "counterCurveDuration", robotechConfig.counterCurveDuration,
            "counterCurveMaxDistance", robotechConfig.counterCurveMaxDistance,
            "initialDumfireTime", robotechConfig.initialDumfireTime,
            "selectRandomAutoAimTarget", robotechConfig.selectRandomAutoAimTarget,
            "usesCustomAccelerationCurve", robotechConfig.usesCustomAccelerationCurve,
            "collidesWithPlayer", robotechConfig.collidesWithPlayer,
            "collideWithTileMap", robotechConfig.collideWithTileMap,
            "configSource", "running-prefab-component",
            "discoverySource", robotechConfig.discoverySource, "equipPath", robotechEquipPath);
        List<string> uncovered = new List<string>();
        uncovered.Add("this run proves no native pass on its own: it is only the runnable entry plus its own observations");
        uncovered.Add("the prefab's asset GUID/path is not restated offline; the identity published is the one the running database returned");
        uncovered.Add("network impairment, packet loss and reconnect behaviour are outside this entry");
        uncovered.Add("a performance label is only earned by a completed default-threading pressure run");
        Dictionary<string, object> evidence = RobotechObject("schema", 1, "issue", 41,
            "instanceId", RobotechInstanceId, "projectileId", "PRJ-PLAYER-ROBOTECH",
            "role", role, "validated", robotechValidated, "passed", robotechPassed,
            "status", robotechPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", robotechObservation, "config", config,
            "requestedCount", robotechDispatched, "dispatched", robotechDispatched,
            "created", robotechCreated, "unbound", robotechUnbound, "duplicate", robotechDuplicate,
            "peakAlive", robotechPeakAlive, "sourcePeak", robotechSourcePeak,
            "peakTrailBones", robotechPeakTrailBones, "peakSearchCandidates", robotechPeakSearchCandidates,
            "peakSearchBuffer", robotechPeakSearchBuffer, "targetReversals", robotechTargetReversals,
            "shots", shots, "worldIds", new List<uint>(robotechClientIds), "sightings", robotechSightings,
            "loads", robotechLoads, "checks", robotechCheckRows,
            "lockLossObservations", RobotechLockLosses(),
            "initialFlightObserved", robotechInitialFlightSeen, "targetLockedObserved", robotechTargetLockedSeen,
            "goodLockObserved", robotechGoodLockSeen, "counterCurveObserved", robotechCounterCurveSeen,
            "counterCurveBendObserved", robotechCounterCurveBent, "lockLossObserved", robotechLockLossSeen,
            "curveWindows", robotechCurveWindows, "curveBendShots", robotechCurveBendShots,
            "rows", robotechMotion ? robotechShots.Count : 0, "rowDrops", robotechRowsDropped,
            "observedShots", robotechShots.Count,
            "stateRowDrops", robotechStateRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", robotechObservedSeconds, "loadSeconds", robotechLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", robotechLoadFailure, "loadCompleteObserved", robotechLoadCompleteObserved,
            "uncovered", uncovered,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", robotechLaneCandidate, "laneCandidates", robotechLaneCandidates,
            "laneScans", robotechLaneScans, "positiveClearance", robotechPositiveClearance,
            "negativeClearance", robotechNegativeClearance, "requiredClearance", robotechRequiredClearance,
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla RobotechProjectile: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile carries the original RobotechProjectile, that gun is equipped through the player's own inventory and "
                + "fired through the player's own native input path, and the original component's own lock state machine and counter-curve are "
                + "observed read-only on the real objects. The InitialTarget search over the room's real active enemies, the TargetLocked "
                + "tracking, the TargetLocked->Dumbfire loss of lock and the reverse bend (a real measured swing away from the target bearing "
                + "while the original state is Active) are all the engine's own code. No offline GUID is bound, no name is guessed, the AI "
                + "BulletBank key mechRocket is never used as a Prefab name, and no trajectory is rewritten. Motion samples a bounded per-shot "
                + "native state series and trajectory; Performance writes no per-bullet rows and reuses the shared frame series. This observation "
                + "is not a performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Robotech evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(RobotechPlainJson(data)));
    }

    private List<Dictionary<string, object>> RobotechLockLosses()
    {
        List<Dictionary<string, object>> losses = new List<Dictionary<string, object>>();
        foreach (RobotechShot shot in robotechShots)
            if (shot.lockLossSeen)
                losses.Add(RobotechObject("ordinal", shot.ordinal, "shotId", shot.shotId,
                    "transition", shot.lockLossTransition));
        return losses;
    }
}
