// #43 (parent #23): the original vanilla GrenadeProjectile height/gravity/landing bounce. The gun,
// its ProjectileModule, the real GrenadeProjectile component and the projectiles themselves are the
// originals; nothing here re-implements the height model, the gravity, the landing reversal or the
// rigidbody/LastVelocity split.
//
// What the original component really does (Assembly-CSharp.dll, `GrenadeProjectile`, verified
// against decompiled/GrenadeProjectile.cs:11 and the shipped IL):
//   * Start   -> `m_currentHeight = startingHeight` and
//                `m_current3DVelocity = (m_currentDirection * m_currentSpeed).ToVector3ZUp()`, i.e.
//                the plane part is the unit muzzle direction and z starts at 0.
//   * Move    -> `m_current3DVelocity.x = m_currentDirection.x` and `.y = m_currentDirection.y`
//                (the plane part stays the unit direction),
//                `m_current3DVelocity.z += LocalDeltaTime * -10f`,
//                `num = m_currentHeight + m_current3DVelocity.z * LocalDeltaTime`; when `num < 0`
//                the original reverses `z` and flips `num` positive, then stores `m_currentHeight`.
//                That reversal is the landing bounce: it comes from the height number, not from a
//                wall contact and not from BounceProjModifier.
//                The rigidbody then gets `m_current3DVelocity.XY().normalized * m_currentSpeed` with
//                the current `z` added to its Y, and `LastVelocity = m_current3DVelocity.XY()`.
//   * DoModifyVelocity -> rewrites the rigidbody only when a ModifyVelocity delegate is installed.
// So the invariants this entry measures are the engine's own, and all three are frame-local (no dt
// reconstruction, no authored arc):
//   (a) height model:  with `z(n-1)` the velocity the *previous* Move stored, the engine first does
//                      `z = z(n-1) + -10*dt`, then `h(n) == h(n-1) + z*dt`; only when that number is
//                      negative does it flip `z` and store `h(n) == -(h(n-1) + z*dt)`. The z the
//                      prediction belongs to is therefore the pre-reversal one reconstructed from
//                      `z(n-1)`: on a landing frame the stored z is already the flipped value, so the
//                      stored z must not stand in for it (that substitution is what made every real
//                      landing read as a model violation in native43-motion-…101155Z);
//   (b) interface:     `rigid.XY == LastVelocity * m_currentSpeed + (0, z)` and `|LastVelocity| == 1`
//                      while `m_currentDirection` is the unit direction -- i.e. the rigidbody Y
//                      carries the height term that LastVelocity omits;
//   (c) gravity:       `z(n) - z(n-1) == -10 * dt` on a frame that did not bounce.
// The observation hook is the component's own `Move`, so every recorded value is one real engine
// frame of the real projectile. This entry drives the originals and observes them; it never rewrites
// the trajectory or invents an approximate arc.
//
// The end of the object is recorded where the engine really ends it. `Projectile.DieInAir` is not
// the only exit and is not this prefab's exit when it hits a wall: the tile-collision branch
// explodes the grenade and calls `Projectile.HandleDestruction` directly
// (decompiled/Projectile.cs:2295-2300, 2367), whose `OnDestruction` event the product itself uses
// for its own shot table (src/EtgMultiplayerProjectiles.cs:636). Recording only the DieInAir
// overload left a projectile that really ended (and really was despawned) reported as
// `ended=0 of 6`.
//
// Boundaries (what this file does *not* claim)
//   * No offline prefab/GUID binding: the gun, module, variant, prefab, sprite, material and the
//     runtime fields are discovered from the *running* `PickupObjectDatabase.Instance.Objects` by
//     walking every Gun's normal and charged module projectiles and keeping the ones whose
//     `GetComponent<GrenadeProjectile>()` is the original component. The published gunId is the one
//     the database lookup really returned; it is never guessed. The read-only resource cards that
//     mention this component are not consulted and never stand in for the live walk, and no source
//     field default is reported as a prefab value -- every published number is read from the live
//     prefab component instance.
//   * Two peers compare the same authority moments by the projectiles' real world IDs, their visual
//     state, the normal damage/collision path and the real end events. The client never re-drives the
//     trajectory.
//   * The id transport is the product's own player-shot channel, because the object under test is a
//     projectile the *player's* gun fired: the authority reads `localPlayerShots` (0x77) and the
//     peer reads `teammateShots`, the live tables `src/EtgMultiplayerPlayerShots.cs:14-15` declares.
//     The enemy/world channel (`hostProjectileIds`/`remoteProjectileIds`) refuses an object the
//     player channel owns (`src/EtgMultiplayerProjectiles.cs:552-555`), so it is never the transport
//     here; it is still tried first on the authority, and the table that really bound the id is
//     published as `identityChannel`.
//   * The original BounceProjModifier and ExplosiveModifier stay installed and enabled: a wall
//     bounce and a real explosion are left alone and counted separately from the height bounce, so a
//     landing reversal can never be read as a wall bounce.
//   * Performance never writes per-bullet trajectory rows; it keeps the real counts, the real
//     resource identity, the lifecycle and the aggregate bounce/phase numbers, and reuses the shared
//     low-overhead frame series.
//   * The fire drive is the player's own forced input spread across real frames (press, hold, release).
//     `PlayerController.HandleGunFiringInternal` reads `forceFire` / `forceFireDown` /
//     `forceFireUp` exactly once per Update (decompiled/PlayerController.cs:8434/8456/8481/8491), so a
//     pulse that is set and cleared inside one synchronous call is never seen: `Gun.Attack()` is never
//     reached and the engine creates nothing. The driver publishes the engine-side raw count
//     (`Projectile.Start` before this entry's own component filter), the gun's own `Attack` results and
//     the per-pulse ammo delta beside its own recognized count (`created`), so a run can attribute an
//     empty window to the engine side or to the recognition path instead of guessing.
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
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string GrenadeHeightBounceInstanceId = "grenade-height-bounce";
    // The original component's own gravity constant (`m_current3DVelocity.z += LocalDeltaTime * -10f`).
    // It is restated here only as the oracle the measured series is checked against.
    private const float GrenadeGravity = -10f;
    // The ticket requires at least two real landing bounces on the native main path. It is a floor,
    // never a target: further bounces are published as they really happen.
    private const int GrenadeMinimumBounces = 2;
    // Float slack for the frame-local invariants. The comparison is between values the same Move
    // call produced, so the real residual is float rounding, not drift.
    private const float GrenadeModelTolerance = 1e-3f;
    // The fixture never invents a pass threshold; the required lane is the real plane reach over the
    // real airtime the discovered prefab's own startingHeight gives, plus this margin. A candidate
    // lane below it is refused, not adapted.
    private const float GrenadeSafetyMargin = 2f;
    // Bounded per-bullet trajectory series (Motion only) and bounded bounce rows. The load may
    // create many objects; the series is capped and overflow is published as drops, never hidden.
    // The bound is sized for this object's real flight instead of a short bullet's: a grenade is
    // observed by the component's own Move on every frame it lives, and a landing bounce costs one
    // row per reversal, so a 32-frame/8-bounce bound would have dropped rows for a real grenade and
    // failed the "no dropped rows" check for a reason that is not the ticket's. 600 frames is ten
    // seconds at 60 fps, well beyond the bounded drain; anything longer is still published as a drop.
    private const int GrenadeMaximumSamples = 600;
    private const int GrenadeMaximumBounceRows = 24;

    private bool GrenadeMode { get { return projectileInstanceId == GrenadeHeightBounceInstanceId; } }

    // The real runtime discovery result: the identity of the original grenade configuration.
    private sealed class GrenadeConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public bool chargedModule;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce, prefabDamping;
        public float startingHeight;
        public bool bounceModifier, explosiveModifier, modifyVelocityInstalled;
        public bool collidesWithPlayer, collideWithTileMap;
        public int matchCount;
        public string discoverySource;
    }

    private sealed class GrenadeBounce
    {
        public int ordinal, frame;
        public float seconds, dt;
        public float heightBefore, heightAfter, prediction, residual;
        public float zBefore, zAfter, zHeight;
        public float lastVelocityX, lastVelocityY;
        public float rigidX, rigidY;
        public float positionX, positionY;
    }

    private sealed class GrenadeFrame
    {
        public int frame;
        public float seconds, dt, height, z, speed, directionDegrees;
        public float lastVelocityX, lastVelocityY, lastVelocityMagnitude;
        public float rigidX, rigidY;
        public float positionX, positionY;
    }

    private sealed class GrenadeShot
    {
        public Projectile projectile;
        public GrenadeProjectile native;
        public uint worldId;
        // Which of the product's own live tables really bound `worldId`: `hostProjectileIds` for a
        // world-tracked (enemy) projectile, `localPlayerShots` for the player's own 0x77 shot.
        public string identityChannel;
        public int ordinal, firstFrame, lastFrame, frames, planRows, planRowDrops;
        public float initialDirection, initialSpeed, baseSpeed;
        public bool ended, visible, rigidModelObserved;
        public string end, terminations;
        public Vector2 origin, extreme;
        public float maximumExcursion;
        public long spawnedAt, endedAt;
        public int wallBounces, bounces;
        public float minimumHeight, maximumHeight;
        public bool hasHeight;
        public float heightResidualMaximum, gravityResidualMaximum, interfaceResidualMaximum;
        public bool hasPrevious;
        public float previousHeight, previousZ;
        public bool previousBounced;
        public float firstPlaneDirection = float.NaN;
        public readonly List<GrenadeBounce> bounceRows = new List<GrenadeBounce>();
        public readonly List<GrenadeFrame> motionRows = new List<GrenadeFrame>();
    }

    private GrenadeConfig grenadeConfig;
    private readonly List<GrenadeShot> grenadeShots = new List<GrenadeShot>();
    private readonly Dictionary<Projectile, GrenadeShot> grenadeByProjectile = new Dictionary<Projectile, GrenadeShot>();
    private readonly List<GameObject> grenadeShotObjects = new List<GameObject>();
    private readonly HashSet<uint> grenadeSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> grenadeFirstSeen = new Dictionary<uint, long>();
    private readonly List<Dictionary<string, object>> grenadeSightings = new List<Dictionary<string, object>>();
    // One row per real replicated id, kept by id so the frame the product actually draws the ghost
    // can be folded into the same row the first 0x77 frame opened.
    private readonly Dictionary<uint, Dictionary<string, object>> grenadeSightingRows =
        new Dictionary<uint, Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> grenadeChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> grenadeLoads = new List<Dictionary<string, object>>();
    // Per-sample count of live height phases (ascending / descending), so "several rounds coexist in
    // different bounce phases" is a measured fact of the load instead of a restated request.
    private readonly Dictionary<Projectile, int> grenadeHeightPhase = new Dictionary<Projectile, int>();
    private bool grenadeRunning, grenadeMotion, grenadeValidated, grenadePassed;
    private bool grenadeHeightObserved, grenadeGravityObserved, grenadeInterfaceObserved;
    private bool grenadeLoadCompleteObserved;
    private int grenadeHeightBounces, grenadeWallBounces, grenadePhaseSpreadObserved;
    private int grenadeDispatched, grenadeCreated, grenadeUnbound, grenadeDuplicate;
    private int grenadePeakAlive, grenadeSourcePeak, grenadeSampled;
    private int grenadeMotionStride, grenadeMotionRows, grenadeMotionRowDrops, grenadeBounceRowDrops;
    private int grenadeObservationFrames, grenadeObservedShots;
    private float grenadeObservedSeconds, grenadeLoadSeconds;
    private float grenadeHeightResidualMaximum, grenadeGravityResidualMaximum, grenadeInterfaceResidualMaximum;
    private string grenadeLoadFailure, grenadeObservation;
    private Vector2 grenadeAxis, grenadeFirePoint;
    private float grenadePositiveClearance, grenadeNegativeClearance, grenadeRequiredClearance, grenadeAirtime;
    private int grenadeLaneCandidate, grenadeLaneCandidates, grenadeLaneScans;
    private PlayerController grenadePlayer;
    private Gun grenadeEquipped, grenadePreviousGun;
    private int grenadeEquippedSlot, grenadeAmmoTopped;
    private float grenadeFireAt, grenadeStartedAt;
    private bool grenadeWeaponGranted;
    private string grenadeEquipPath;
    // The fire drive is a stage machine spread across real frames: the engine reads `forceFire` /
    // `forceFireDown` / `forceFireUp` exactly once per Update, so each stage needs its own frame.
    private Vector2 grenadePulseAim;
    private int grenadePulseStage, grenadePulseFrames, grenadePulsePressFrame, grenadePulseReleaseFrame;
    private int grenadePulseHeldFrames, grenadePulseCompleted, grenadePulseAbandoned, grenadePulseDeferredFrames;
    private int grenadeAmmoBeforePulse, grenadeAttackCallsBeforePulse;
    private Dictionary<string, object> grenadePulseRow;
    // Engine-side counters, published beside the driver's own recognized count: `engineStarts` is
    // every `Projectile.Start` the engine ran in the window, `engineGrenadeStarts` the subset whose
    // object really carries the original component, and `created` what this entry kept. The fire-path
    // counters come from `Gun.Attack`, the method the engine itself calls on a press.
    private int grenadeEngineStarts, grenadeEngineGrenadeStarts;
    private int grenadeStartsOutsideWindow, grenadeGrenadeStartsOutsideWindow;
    private int grenadeAttackCalls, grenadeGunAttackCalls;
    private int grenadeAttackSuccess, grenadeAttackCooldown, grenadeAttackFail, grenadeAttackEmpty, grenadeAttackReload;
    private int grenadeInputBlockedFrames;
    private bool grenadeStartHookInstalled, grenadeMoveHookInstalled, grenadeAttackHookInstalled, grenadeDieHookInstalled;
    private bool grenadeDestructionHookInstalled;
    private static readonly FieldInfo GrenadeHeightField =
        AccessTools.Field(typeof(GrenadeProjectile), "m_currentHeight");
    private static readonly FieldInfo Grenade3DVelocityField =
        AccessTools.Field(typeof(GrenadeProjectile), "m_current3DVelocity");
    private static readonly FieldInfo GrenadeModifyVelocityField =
        AccessTools.Field(typeof(Projectile), "ModifyVelocity");

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry
    // the original GrenadeProjectile component. Nothing about the answer is restated offline: the
    // id, the module/variant slots, the prefab component list and the sprite/material names are
    // read from the running objects and published verbatim.
    private static bool DiscoverGrenadeConfig(out GrenadeConfig config, out string failure)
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
        GrenadeConfig found = null;
        int matches = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex;
            int variantIndex;
            Projectile prefab;
            bool charged;
            if (!FindGrenadeModule(gun, out moduleIndex, out variantIndex, out prefab, out charged)) continue;
            matches++;
            GrenadeConfig candidate = DescribeGrenadeConfig(gun, moduleIndex, variantIndex, prefab, charged);
            if (candidate == null) continue;
            // Deterministic, name-free choice: the lowest registered PickupObjectId wins, so a
            // synergy variant with a higher id can never quietly become the binding. Nothing about
            // the choice comes from a name or a resource card.
            if (found == null || candidate.gunId < found.gunId) found = candidate;
        }
        if (found == null)
        {
            failure = "no registered Gun carries the original GrenadeProjectile in its own modules";
            return false;
        }
        found.matchCount = matches;
        found.discoverySource = "living-object-component; " + matches
            + " Gun(s) carry it, lowest registered PickupObjectId chosen";
        config = found;
        return true;
    }

    private static GrenadeConfig DescribeGrenadeConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, bool charged)
    {
        GrenadeProjectile native = prefab.GetComponent<GrenadeProjectile>();
        if (native == null) return null;
        GrenadeConfig config = new GrenadeConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.prefab = prefab;
        config.prefabName = prefab.name;
        // Every published number is read from the live prefab component instance, never from a
        // source-field default: `startingHeight` below is the component's real field value.
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.prefabDamping = prefab.baseData.damping;
        config.startingHeight = native.startingHeight;
        config.bounceModifier = prefab.GetComponent<BounceProjModifier>() != null;
        config.explosiveModifier = prefab.GetComponent<ExplosiveModifier>() != null;
        config.modifyVelocityInstalled = GrenadeModifyVelocityField != null
            && GrenadeModifyVelocityField.GetValue(prefab) != null;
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
    // so every module is walked in order and every projectile in it is matched by its real component
    // rather than by a name.
    private static bool FindGrenadeModule(Gun gun, out int moduleIndex, out int variantIndex,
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
        if (gun.singleModule != null && !modules.Contains(gun.singleModule)) modules.Add(gun.singleModule);
        for (int m = 0; m < modules.Count; m++)
        {
            ProjectileModule module = modules[m];
            if (module.projectiles != null)
                for (int v = 0; v < module.projectiles.Count; v++)
                {
                    Projectile candidate = module.projectiles[v];
                    if (candidate != null && candidate.GetComponent<GrenadeProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = false; return true; }
                }
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null && candidate.GetComponent<GrenadeProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = true; return true; }
                }
        }
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallGrenadeDiagnostics(Harmony observation)
    {
        if (!GrenadeMode) return;
        grenadeMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        grenadeObservation = grenadeMotion ? "Motion" : "Performance";
        // Real projectiles are created by the engine's own fire path, so the capture hook is the
        // real Projectile pool's own creation entry point, exactly like the other instance entries.
        // The same hook carries the *raw* engine-side count: it is incremented before this entry's
        // own component filter, so a run publishes what the engine really created next to what the
        // driver really recognized instead of reporting one number for both questions.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "GrenadeAfterStart"));
        grenadeStartHookInstalled = true;
        // The observation hook is the original component's own Move: one postfix call is exactly one
        // real engine frame of the real projectile, so the recorded series is the engine's own arc
        // and every frame-local invariant is compared against values that same call produced.
        observation.Patch(AccessTools.Method(typeof(GrenadeProjectile), "Move"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "GrenadeAfterMove"));
        grenadeMoveHookInstalled = true;
        // The original end path of this projectile: DieInAir is what retires a grenade that ran out
        // of range or exploded; observing it is read only.
        observation.Patch(AccessTools.Method(typeof(Projectile), "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GrenadeBeforeDieInAir"));
        grenadeDieHookInstalled = true;
        // The *other* real end path, and the one this prefab actually takes: a projectile that hits a
        // tile with no bounce left explodes and calls `HandleDestruction` directly
        // (decompiled/Projectile.cs:2295-2300 explodes, 2367 calls it), never DieInAir. The base
        // method is `protected virtual` and `GrenadeProjectile` does not override it, so one prefix
        // here sees every real end of the object under test together with its own collisionType.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDestruction",
                new Type[] { typeof(CollisionData), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GrenadeBeforeHandleDestruction"));
        grenadeDestructionHookInstalled = true;
        // The engine's own fire entry: `PlayerController.HandleGunFiringInternal` calls `Gun.Attack()`
        // only when its once-per-Update read of `forceFireDown` saw a press
        // (decompiled/PlayerController.cs:8434/8456). Counting the call and its own result separates
        // "the press never reached the engine" from "the press reached the gun and the gun refused".
        observation.Patch(AccessTools.Method(typeof(Gun), "Attack"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "GrenadeAfterGunAttack"));
        grenadeAttackHookInstalled = true;
    }

    // Every `Projectile.Start` the engine runs lands here. The raw counters are deliberately taken
    // before this entry's own component filter and before its own window gate, so
    // `engineStarts` / `engineGrenadeStarts` answer "did the engine create it?" while `created`
    // answers "did this driver recognize it?".
    public static void GrenadeAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        bool carriesGrenade = __instance.GetComponent<GrenadeProjectile>() != null;
        if (!p.grenadeRunning)
        {
            p.grenadeStartsOutsideWindow++;
            if (carriesGrenade) p.grenadeGrenadeStartsOutsideWindow++;
            return;
        }
        p.grenadeEngineStarts++;
        if (!carriesGrenade) return;
        p.grenadeEngineGrenadeStarts++;
        p.OnGrenadeProjectile(__instance);
    }

    // The engine-side fire path, counted with the gun's own result. A run where the pulse never
    // reached the engine reports zero calls; a run where the gun refused reports the refusal itself.
    public static void GrenadeAfterGunAttack(Gun __instance, ref Gun.AttackResult __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.grenadeRunning || __instance == null) return;
        p.grenadeAttackCalls++;
        if (ReferenceEquals(__instance, p.grenadeEquipped)) p.grenadeGunAttackCalls++;
        switch (__result)
        {
            case Gun.AttackResult.Success: p.grenadeAttackSuccess++; break;
            case Gun.AttackResult.OnCooldown: p.grenadeAttackCooldown++; break;
            case Gun.AttackResult.Fail: p.grenadeAttackFail++; break;
            case Gun.AttackResult.Empty: p.grenadeAttackEmpty++; break;
            case Gun.AttackResult.Reload: p.grenadeAttackReload++; break;
        }
    }

    private void OnGrenadeProjectile(Projectile projectile)
    {
        if (grenadeByProjectile.ContainsKey(projectile)) { grenadeDuplicate++; return; }
        GrenadeProjectile native = projectile.GetComponent<GrenadeProjectile>();
        GrenadeShot shot = new GrenadeShot();
        shot.projectile = projectile;
        shot.native = native;
        shot.ordinal = grenadeShots.Count;
        shot.origin = projectile.transform.position.XY();
        shot.extreme = shot.origin;
        shot.initialDirection = projectile.transform.eulerAngles.z;
        shot.initialSpeed = projectile.baseData.speed;
        shot.baseSpeed = projectile.baseData.speed;
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.visible = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy;
        GrenadeShot probe = shot;
        grenadeShots.Add(shot);
        grenadeByProjectile.Add(projectile, shot);
        grenadeShotObjects.Add(projectile.gameObject);
        grenadeCreated++;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (grenadeRunning && probe.endedAt == 0)
            {
                probe.endedAt = Stopwatch.GetTimestamp();
                probe.lastFrame = Time.frameCount;
            }
        };
        // The original wall-bounce path is left installed and observed separately, so a landing
        // reversal can never be confused with a wall bounce.
        BounceProjModifier bounce = projectile.GetComponent<BounceProjModifier>();
        if (bounce != null)
            bounce.OnBounce += delegate {
                if (!grenadeRunning) return;
                probe.wallBounces++;
                grenadeWallBounces++;
            };
        Log("GRENADE spawn ordinal=" + shot.ordinal + " prefab=" + projectile.name
            + " gun=" + grenadeConfig.gunId + " module=" + grenadeConfig.moduleIndex
            + " variant=" + grenadeConfig.variantIndex
            + " speed=" + projectile.baseData.speed.ToString("R", CultureInfo.InvariantCulture)
            + " damage=" + projectile.baseData.damage.ToString("R", CultureInfo.InvariantCulture)
            + " range=" + projectile.baseData.range.ToString("R", CultureInfo.InvariantCulture)
            + " startingHeight=" + grenadeConfig.startingHeight.ToString("R", CultureInfo.InvariantCulture)
            + " bounce=" + grenadeConfig.bounceModifier + " explosive=" + grenadeConfig.explosiveModifier
            + " renderer=" + shot.visible);
    }

    // One postfix call == one real frame of the original component's own Move. The invariants below
    // are the original's own arithmetic, checked against the values this very call produced.
    public static void GrenadeAfterMove(GrenadeProjectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.grenadeRunning || __instance == null) return;
        GrenadeShot shot = null;
        // The component *is* a Projectile, so the object this frame belongs to is the instance
        // itself; the shot table is keyed by that same reference from the Start hook.
        Projectile owner = __instance;
        if (owner != null) p.grenadeByProjectile.TryGetValue(owner, out shot);
        if (shot == null) return;
        float height;
        Vector3 velocity;
        if (!GrenadeHeight(__instance, out height, out velocity)) return;
        float z = velocity.z;
        float dt = __instance.LocalDeltaTime;
        float speed = __instance.Speed;
        Vector2 last = __instance.LastVelocity;
        Vector2 rigid = __instance.specRigidbody == null ? Vector2.zero : __instance.specRigidbody.Velocity;
        Vector2 at = owner == null ? Vector2.zero : owner.transform.position.XY();
        shot.hasHeight = true;
        shot.frames++;
        if (height < shot.minimumHeight) shot.minimumHeight = height;
        if (height > shot.maximumHeight) shot.maximumHeight = height;
        float lastMagnitude = last.magnitude;
        if (float.IsNaN(shot.firstPlaneDirection)) shot.firstPlaneDirection = Mathf.Atan2(last.y, last.x);
        p.grenadeHeightObserved = true;
        // (b) the interface the original writes: rigid.XY == LastVelocity * m_currentSpeed + (0, z),
        // and LastVelocity itself is the unit direction, so the rigidbody Y carries the height term
        // LastVelocity omits. Frame-local, so no dt enters it. It is measured on every frame without
        // a carve-out: a launch whose prefab installs a velocity modifier cannot satisfy it, and the
        // entry is refused at discovery instead of reporting a pass without the evidence.
        shot.rigidModelObserved = true;
        p.grenadeInterfaceObserved = true;
        float interfaceResidual = Mathf.Max(
            Mathf.Abs(rigid.x - last.x * speed),
            Mathf.Max(Mathf.Abs(rigid.y - (last.y * speed + z)), Mathf.Abs(lastMagnitude - 1f)));
        if (interfaceResidual > shot.interfaceResidualMaximum) shot.interfaceResidualMaximum = interfaceResidual;
        if (interfaceResidual > p.grenadeInterfaceResidualMaximum) p.grenadeInterfaceResidualMaximum = interfaceResidual;
        bool bounced = false;
        if (shot.hasPrevious)
        {
            // (a) the original's own height prediction, exactly as Move computed it this frame.
            // Move applies gravity to z first and keeps that same z for the prediction
            // (`m_current3DVelocity.z += base.LocalDeltaTime * -10f;` then
            // `num = m_currentHeight + m_current3DVelocity.z * base.LocalDeltaTime;`,
            // decompiled/GrenadeProjectile.cs:9-18); only when `num < 0` does it flip z and num. So
            // the velocity the prediction belongs to is `previousZ + gravity*dt`, reconstructed from
            // the previous Move -- NOT the z this Move left behind, which on a landing frame is
            // already the flipped one. Reading the stored z here made the component's own landing
            // look like a violation in native43-motion-…101155Z: height residual 0.142 (= 2*|num|),
            // gravity residual 8.997 (= the flip counted as a gravity step) and bounces=0, while that
            // same run's rows recorded z going -4.333 -> +4.498 and the height rising again.
            // The oracle itself is unchanged: h == h_prev + z*dt, with the z the engine multiplied.
            float heightZ = shot.previousZ + GrenadeGravity * dt;
            float prediction = shot.previousHeight + heightZ * dt;
            bounced = prediction < 0f;
            float expected = bounced ? -prediction : prediction;
            float residual = Mathf.Abs(height - expected);
            if (residual > shot.heightResidualMaximum) shot.heightResidualMaximum = residual;
            if (residual > p.grenadeHeightResidualMaximum) p.grenadeHeightResidualMaximum = residual;
            // (c) gravity between two frames that did not bounce: z(n) - z(n-1) == -10 * dt.
            if (!bounced && !shot.previousBounced)
            {
                float gravityResidual = Mathf.Abs((z - shot.previousZ) - GrenadeGravity * dt);
                if (gravityResidual > shot.gravityResidualMaximum) shot.gravityResidualMaximum = gravityResidual;
                if (gravityResidual > p.grenadeGravityResidualMaximum)
                    p.grenadeGravityResidualMaximum = gravityResidual;
                p.grenadeGravityObserved = true;
            }
            if (bounced && shot.previousZ < 0f && z > 0f)
            {
                // A real landing bounce: the original's prediction went below the ground, so it
                // reversed z and the height really came back up. Recorded with the height, the
                // rigidbody position and LastVelocity, all from this same frame.
                p.grenadeHeightBounces++;
                shot.bounces++;
                if (shot.bounceRows.Count < GrenadeMaximumBounceRows)
                {
                    GrenadeBounce row = new GrenadeBounce();
                    row.ordinal = shot.bounceRows.Count;
                    row.frame = Time.frameCount;
                    row.seconds = Time.realtimeSinceStartup - p.grenadeStartedAt;
                    row.dt = dt;
                    row.heightBefore = shot.previousHeight;
                    row.heightAfter = height;
                    row.prediction = prediction;
                    row.residual = residual;
                    row.zBefore = shot.previousZ;
                    row.zAfter = z;
                    // The velocity the prediction really used (previousZ + gravity*dt), so the
                    // published row carries the engine's arithmetic instead of only its result.
                    row.zHeight = heightZ;
                    row.lastVelocityX = last.x;
                    row.lastVelocityY = last.y;
                    row.rigidX = rigid.x;
                    row.rigidY = rigid.y;
                    row.positionX = at.x;
                    row.positionY = at.y;
                    shot.bounceRows.Add(row);
                }
                else p.grenadeBounceRowDrops++;
            }
        }
        shot.previousHeight = height;
        shot.previousZ = z;
        shot.previousBounced = bounced;
        shot.hasPrevious = true;
        shot.lastFrame = Time.frameCount;
        // The live vertical phase of this object, so the pressure path can show that several rounds
        // really coexisted on opposite sides of a bounce.
        p.grenadeHeightPhase[owner] = z >= 0f ? 1 : -1;
        // Motion samples the real per-frame series for a bounded, stride-keyed subset; Performance
        // writes no per-bullet trajectory rows at all and only keeps the aggregate numbers above.
        if (p.grenadeMotion)
        {
            int stride = p.grenadeMotionStride <= 0 ? 1 : p.grenadeMotionStride;
            int rowIndex = shot.frames - 1;
            if (rowIndex % stride == 0)
            {
                if (shot.motionRows.Count < GrenadeMaximumSamples)
                {
                    GrenadeFrame frame = new GrenadeFrame();
                    frame.frame = Time.frameCount;
                    frame.seconds = Time.realtimeSinceStartup - p.grenadeStartedAt;
                    frame.dt = dt;
                    frame.height = height;
                    frame.z = z;
                    frame.speed = speed;
                    frame.directionDegrees = Mathf.Atan2(last.y, last.x) * Mathf.Rad2Deg;
                    frame.lastVelocityX = last.x;
                    frame.lastVelocityY = last.y;
                    frame.lastVelocityMagnitude = lastMagnitude;
                    frame.rigidX = rigid.x;
                    frame.rigidY = rigid.y;
                    frame.positionX = at.x;
                    frame.positionY = at.y;
                    shot.motionRows.Add(frame);
                    shot.planRows++;
                    p.grenadeMotionRows++;
                }
                else
                {
                    shot.planRowDrops++;
                    p.grenadeMotionRowDrops++;
                }
            }
        }
    }

    public static void GrenadeBeforeDieInAir(Projectile __instance, bool suppressInAirEffects)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.grenadeRunning || __instance == null) return;
        GrenadeShot shot;
        if (!p.grenadeByProjectile.TryGetValue(__instance, out shot)) return;
        string text = "DieInAir:suppress=" + (suppressInAirEffects ? "true" : "false");
        RecordGrenadeEnd(shot, text);
    }

    // Every real end of the object under test passes through the original `HandleDestruction`, because
    // that is where `OnDestruction` is raised and where the object is handed back to the spawn pool
    // (decompiled/Projectile.cs:1485-1496). A grenade that hits a wall with its single tile bounce spent
    // takes exactly this path and never DieInAir, so the earlier end accounting (DieInAir only) reported
    // ended=0 for six objects that had really ended: native43-motion-…101155Z recorded endedAt on all six
    // at 2.82-3.35 s of life while `ended` stayed false. The collision type is the engine's own.
    public static void GrenadeBeforeHandleDestruction(Projectile __instance, CollisionData __0)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.grenadeRunning || __instance == null) return;
        GrenadeShot shot;
        if (!p.grenadeByProjectile.TryGetValue(__instance, out shot)) return;
        string text = __0 == null
            ? "HandleDestruction:noCollision"
            : "HandleDestruction:" + __0.collisionType;
        RecordGrenadeEnd(shot, text);
    }

    private static void RecordGrenadeEnd(GrenadeShot shot, string text)
    {
        if (shot.terminations == null) shot.terminations = text;
        else if (shot.terminations.IndexOf(text, StringComparison.Ordinal) < 0) shot.terminations += "," + text;
        if (shot.ended) return;
        shot.ended = true;
        shot.end = text;
        shot.endedAt = shot.endedAt == 0 ? Stopwatch.GetTimestamp() : shot.endedAt;
        shot.lastFrame = Time.frameCount;
    }

    private static bool GrenadeHeight(GrenadeProjectile native, out float height, out Vector3 velocity)
    {
        height = 0f;
        velocity = Vector3.zero;
        if (native == null || GrenadeHeightField == null || Grenade3DVelocityField == null) return false;
        try
        {
            height = (float)GrenadeHeightField.GetValue(native);
            velocity = (Vector3)Grenade3DVelocityField.GetValue(native);
            return true;
        }
        catch (Exception) { return false; }
    }

    // ---- observation -----------------------------------------------------------
    // The coarse probe sample: the shared low-overhead frame series, the product's own live identity
    // maps and the client-side replica sightings. The per-frame motion itself is captured by the
    // Move hook above, so nothing here has to guess a frame boundary.
    private void ObserveGrenadeFrame()
    {
        if (!grenadeRunning) return;
        // The object under test is the *player's* projectile, so the live count comes from the
        // product's own player-shot table (0x77: `localPlayerShots` on the sender, `teammateShots`
        // on the receiver). The enemy/world-id map refuses any object the player channel already
        // owns (`src/EtgMultiplayerProjectiles.cs:552-555`), so a player grenade is never counted
        // there; both tables below are read only and no parallel identity is invented.
        IDictionary live = Field<IDictionary>(role == "A" ? "localPlayerShots" : "teammateShots");
        if (live != null) grenadePeakAlive = Math.Max(grenadePeakAlive, live.Count);
        grenadeObservationFrames++;
        if (role != "A")
        {
            ObserveGrenadeTeammateShots();
            return;
        }
        // Whether the engine's own fire path was reachable this frame: `HandleGunFiringInternal`
        // (and therefore every read of `forceFire*`) runs only while `AcceptingNonMotionInput` is
        // true. A window where this stays non-zero means the pulse could not have reached the gun at
        // all, which is a different failure from a gun that refused the press.
        if (grenadePlayer != null)
        {
            try { if (!grenadePlayer.AcceptingNonMotionInput) grenadeInputBlockedFrames++; }
            catch (Exception) { grenadeInputBlockedFrames++; }
        }
        int sourceLive = 0;
        foreach (GrenadeShot shot in grenadeShots)
        {
            if (shot.projectile == null) continue;
            RefreshGrenadeId(shot);
            if (shot.endedAt != 0 || !shot.projectile.gameObject.activeInHierarchy) continue;
            sourceLive++;
            // A live object the product never gave a real world ID is a real identity gap on the
            // authority side; it is counted, never silently dropped from the run.
            if (shot.worldId == 0) grenadeUnbound++;
            Vector2 here = shot.projectile.transform.position.XY();
            float distance = Vector2.Distance(here, shot.origin);
            if (distance > shot.maximumExcursion) { shot.maximumExcursion = distance; shot.extreme = here; }
        }
        if (sourceLive > grenadeSourcePeak) grenadeSourcePeak = sourceLive;
        int ascending = 0, descending = 0;
        foreach (KeyValuePair<Projectile, int> pair in grenadeHeightPhase)
        {
            GrenadeShot shot;
            if (!grenadeByProjectile.TryGetValue(pair.Key, out shot)) continue;
            if (shot.endedAt != 0 || shot.projectile == null
                || !shot.projectile.gameObject.activeInHierarchy) continue;
            if (pair.Value > 0) ascending++; else descending++;
        }
        int phases = (ascending > 0 ? 1 : 0) + (descending > 0 ? 1 : 0);
        if (phases > grenadePhaseSpreadObserved) grenadePhaseSpreadObserved = phases;
    }

    // The peer's own shots, read from the product's own live player-shot table (`teammateShots`,
    // keyed by the product's (slot,id) key). It only publishes the ids the product really created
    // here and the live sprite the product itself built for each of them; a replica is never
    // re-driven, re-aimed or re-spawned by this entry.
    private void ObserveGrenadeTeammateShots()
    {
        IDictionary shots = Field<IDictionary>("teammateShots");
        if (shots == null) return;
        foreach (DictionaryEntry entry in shots)
        {
            if (entry.Value == null) continue;
            uint id = 0;
            tk2dSprite visual = null;
            try
            {
                object frame = Member<object>(entry.Value, "frame");
                if (frame == null) continue;
                id = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture);
                visual = Member<tk2dSprite>(entry.Value, "visual");
            }
            catch (Exception) { continue; }
            RecordGrenadeSighting(id, visual);
        }
    }

    // The identity this run really bound the shot to. A player projectile travels on the product's
    // player-shot channel (0x77) rather than the enemy/world-id map, so BOTH real sources are tried
    // and whichever one bound the shot is published instead of this entry assuming a transport.
    private void RefreshGrenadeId(GrenadeShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        uint id = 0;
        if (ids != null && ids.TryGetValue(shot.projectile, out id) && id != 0)
        {
            shot.worldId = id;
            shot.identityChannel = "hostProjectileIds";
            return;
        }
        IDictionary shots = Field<IDictionary>("localPlayerShots");
        if (shots == null) return;
        foreach (DictionaryEntry entry in shots)
        {
            if (!ReferenceEquals(entry.Key, shot.projectile) || entry.Value == null) continue;
            object frame;
            try { frame = Member<object>(entry.Value, "frame"); }
            catch (Exception) { return; }
            if (frame == null) return;
            shot.worldId = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture);
            shot.identityChannel = "localPlayerShots";
            return;
        }
    }

    // One real replicated id plus the live visual the product draws for it. The replica is the
    // product's own 0x77 ghost, so there is no Projectile to name on this side and none is
    // invented: the sprite, its material, whether its renderer is on and where it really is are all
    // read from that ghost object. Its sprite is built on the render pass following its first 0x77
    // frame, so `visible` is kept once the replica really was drawn (with that moment); an id that
    // never became visible keeps visible=false and stays in the run instead of being dropped.
    private void RecordGrenadeSighting(uint id, tk2dBaseSprite visual)
    {
        if (id == 0) return;
        grenadeSeenIds.Add(id);
        long now = Stopwatch.GetTimestamp();
        bool visible = GrenadeVisible(visual);
        Dictionary<string, object> row;
        if (!grenadeSightingRows.TryGetValue(id, out row))
        {
            row = GrenadeObject("worldId", id, "channel", "teammateShots", "firstSeenAt", now,
                "visible", false,
                "visibleAtFirstSeen", visible,
                "visualAtFirstSeen", visual == null ? null : visual.name,
                "positionAtFirstSeen", visual == null ? null : visual.transform.position.XY().ToString());
            grenadeSightingRows.Add(id, row);
            grenadeSightings.Add(row);
            grenadeFirstSeen[id] = now;
        }
        if (visible && !(bool)row["visible"])
        {
            row["visible"] = true;
            row["firstVisibleAt"] = now;
            row["visual"] = visual.name;
            row["material"] = visual.renderer.sharedMaterial == null ? null : visual.renderer.sharedMaterial.name;
            row["position"] = visual.transform.position.XY().ToString();
        }
    }

    private static bool GrenadeVisible(tk2dBaseSprite visual)
    {
        return visual != null && visual.renderer != null && visual.renderer.enabled
            && visual.gameObject.activeInHierarchy;
    }

    // The native lane selector: reuse the shared instance clearance scan so the lane is a real
    // measured clearance, and only choose a lane whose plane reach covers the real airtime the
    // discovered prefab's own startingHeight gives. No obstacle is moved, no collision is changed.
    private bool SelectGrenadeLane(RoomHandler room)
    {
        float required = grenadeRequiredClearance;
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
                        int candidate = grenadeLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < 2f
                            || InstanceCellBlocked(origin)) continue;
                        grenadeLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            grenadeFirePoint = origin;
                            grenadeAxis = axis;
                            grenadePositiveClearance = positive;
                            grenadeNegativeClearance = negative;
                            grenadeLaneCandidate = candidate;
                        }
                        if (positive >= required && negative >= 2f) return true;
                    }
                }
            }
        }
        return best >= required;
    }

    private void GrenadeCheck(bool passed, string name)
    {
        grenadeChecks.Add(GrenadeObject("name", name, "passed", passed));
        Log("GRENADE-CHECK " + passed + " " + name);
    }

    private IEnumerator GrenadeHeightBounceChecks()
    {
        grenadePlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(grenadePlayer != null && grenadePlayer.healthHaver != null
            && grenadePlayer.CurrentRoom != null, "NOT_OBSERVED", "grenade height bounce has a native current room");
        RoomHandler room = grenadePlayer.CurrentRoom;
        float oldMaximum = grenadePlayer.healthHaver.GetMaxHealth();
        float oldHealth = grenadePlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 43;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "grenade height bounce runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!grenadePlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "grenade height bounce keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverGrenadeConfig(out grenadeConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original GrenadeProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            // The ticket's own claim is the original's rigidbody/LastVelocity split, so a prefab that
            // installs a velocity modifier (which rewrites the rigidbody after Move) is refused: the
            // entry would otherwise observe that modifier instead of the original's own interface.
            InstanceFatal(discovered && !grenadeConfig.modifyVelocityInstalled, "NOT_OBSERVED",
                "the discovered prefab leaves the original rigidbody/LastVelocity interface its own; it does not "
                + "install a velocity modifier");
            if (discovered)
            {
                Log("GRENADE-CONFIG gunId=" + grenadeConfig.gunId + " gun=" + grenadeConfig.gunName
                    + " module=" + grenadeConfig.moduleIndex + " variant=" + grenadeConfig.variantIndex
                    + " charged=" + grenadeConfig.chargedModule + " prefab=" + grenadeConfig.prefabName
                    + " speed=" + grenadeConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + grenadeConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + grenadeConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " force=" + grenadeConfig.prefabForce.ToString("R", CultureInfo.InvariantCulture)
                    + " damping=" + grenadeConfig.prefabDamping.ToString("R", CultureInfo.InvariantCulture)
                    + " startingHeight=" + grenadeConfig.startingHeight.ToString("R", CultureInfo.InvariantCulture)
                    + " bounce=" + grenadeConfig.bounceModifier + " explosive=" + grenadeConfig.explosiveModifier
                    + " modifyVelocity=" + grenadeConfig.modifyVelocityInstalled
                    + " player=" + grenadeConfig.collidesWithPlayer + " tiles=" + grenadeConfig.collideWithTileMap
                    + " matches=" + grenadeConfig.matchCount
                    + " sprite=" + grenadeConfig.spriteName + " material=" + grenadeConfig.materialName
                    + " components=" + grenadeConfig.componentList + " source=" + grenadeConfig.discoverySource);
            }
            // The lane is derived from the discovered prefab's own numbers: the plane reach over the
            // real airtime the prefab's own startingHeight gives. A prefab with no height cannot
            // bounce, and is refused instead of being given an authored arc.
            InstanceFatal(grenadeConfig.startingHeight > 0f, "NOT_OBSERVED",
                "the discovered prefab has a real starting height startingHeight="
                + grenadeConfig.startingHeight.ToString("R", CultureInfo.InvariantCulture));
            grenadeAirtime = Mathf.Sqrt(2f * Mathf.Max(grenadeConfig.startingHeight, 0f) / -GrenadeGravity);
            grenadeRequiredClearance = grenadeConfig.prefabSpeed * grenadeAirtime * (2f * GrenadeMinimumBounces - 1f)
                + GrenadeSafetyMargin;
            Vector2 center = room.area.UnitCenter;
            grenadeAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            grenadeFirePoint = center;
            grenadePositiveClearance = 4f;
            bool lane = SelectGrenadeLane(room);
            InstanceFatal(lane && grenadePositiveClearance >= grenadeRequiredClearance, "FAIL_ARENA",
                "grenade height bounce fixed lane search has sufficient flight clearance positive="
                + grenadePositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + grenadeRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " speed=" + grenadeConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                + " airtime=" + grenadeAirtime.ToString("R", CultureInfo.InvariantCulture));
            adjusted = true;
            RequestFixtureHealth();
            Log("GRENADE arena room=" + room.GetRoomName()
                + " origin=" + Vec(grenadeFirePoint) + " lane=" + grenadeLaneCandidate
                + " candidates=" + grenadeLaneCandidates + " scans=" + grenadeLaneScans
                + " axis=" + Vec(grenadeAxis)
                + " positive=" + grenadePositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + grenadeNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + grenadeRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " startingHeight=" + grenadeConfig.startingHeight.ToString("R", CultureInfo.InvariantCulture)
                + " gun=" + grenadeConfig.gunId);
            if (role == "A")
            {
                // The real gun is added to the player's own inventory and made current, exactly like
                // the product's own gun path; the previous gun is restored on teardown.
                grenadePreviousGun = grenadePlayer.CurrentGun;
                grenadeEquipped = grenadePlayer.inventory.AddGunToInventory(grenadeConfig.gun, true);
                grenadeWeaponGranted = grenadeEquipped != null;
                InstanceFatal(grenadeWeaponGranted, "NOT_OBSERVED", "the discovered original gun entered the inventory");
                grenadeEquippedSlot = grenadeEquipped == null ? -1 : grenadeEquipped.PickupObjectId;
                if (grenadeEquipped != null)
                {
                    grenadeEquipped.CurrentAmmo = grenadeEquipped.AdjustedMaxAmmo;
                    if (grenadePlayer.CurrentGun != grenadeEquipped)
                    {
                        int slot = grenadePlayer.inventory.AllGuns.IndexOf(grenadeEquipped);
                        if (slot >= 0) grenadePlayer.ChangeToGunSlot(slot);
                        grenadeEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else grenadeEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    Log("GRENADE equip gun=" + grenadeEquipped.PickupObjectId + " ammo="
                        + grenadeEquipped.CurrentAmmo + " path=" + grenadeEquipPath);
                }
                InstanceFatal(grenadePlayer.CurrentGun == grenadeEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
            }
            yield return Barrier("grenade-ready");
            // The shared low-overhead frame series is the same one every instance entry uses; its
            // phase 2 window is the only part published as load cost.
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("grenade-idle");
            BeginProjectileCasePhase(2);
            grenadeRunning = true;
            grenadeMotionStride = requested <= GrenadeMaximumSamples ? 1
                : Mathf.CeilToInt((float)requested / GrenadeMaximumSamples);
            grenadeStartedAt = Time.realtimeSinceStartup;
            Log("GRENADE begin requested=" + requested + " seconds=" + seconds + " measurement="
                + grenadeObservation + " stride=" + grenadeMotionStride + " health=1000");
            if (role == "A")
                grenadePlayer.WarpToPoint(grenadeFirePoint - grenadeAxis * 2f, false, true);
            yield return Barrier("grenade-observers-ready");
            float fired = 0f;
            float interval = requested <= 0 ? 1f : Mathf.Max(0.35f, (float)seconds / (requested + 1f));
            while (Time.realtimeSinceStartup - grenadeStartedAt < seconds)
            {
                // One pulse at a time: the previous pulse's release must have been consumed before
                // the next press begins, so the stages never overlap. Each call below writes at most
                // one stage, and the loop yields a whole frame after it, which is what makes the
                // engine's own once-per-Update read of `forceFire*` see every stage.
                if (role == "A" && grenadePulseStage == 0 && grenadeDispatched < requested
                    && Time.realtimeSinceStartup >= grenadeFireAt)
                {
                    // The press is only spent on a gun the engine itself reports as loaded. The
                    // discovered weapon carries one round per clip (`numberOfShotsInClip=1`) and
                    // reloads after each shot (`reloadTime=0.78`), so a press delivered while the
                    // engine is still reloading is consumed as "attempted fire while empty" and
                    // would silently cost a shot. The wait never compresses the schedule; it only
                    // delays a press that the engine would have refused.
                    if (GrenadeReadyToFire())
                    {
                        DispatchGrenade(room, fired);
                        fired += 1f;
                        grenadeFireAt = Time.realtimeSinceStartup + interval;
                    }
                    else grenadePulseDeferredFrames++;
                }
                AdvanceGrenadePulse();
                grenadeObservedSeconds = Time.realtimeSinceStartup - grenadeStartedAt;
                yield return null;
            }
            // A pulse still in flight at the end of the window must finish its own release, so the
            // last press is not left half-driven. The wait is bounded; an unfinished pulse is
            // published instead of hanging the run.
            int pulseGuard = 0;
            while (grenadePulseStage != 0 && pulseGuard++ < 240)
            {
                AdvanceGrenadePulse();
                yield return null;
            }
            if (grenadePulseStage != 0)
            {
                grenadePulseAbandoned++;
                EndGrenadePulse();
            }
            // The load must really finish: wait a bounded grace for the world to retire this entry's
            // own objects, and report an honest non-drain instead of a silent pass.
            float drainUntil = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < drainUntil && GrenadeSourceAlive()) yield return null;
            grenadeLoadCompleteObserved = !GrenadeSourceAlive();
            if (!grenadeLoadCompleteObserved)
                grenadeLoadFailure = "the bounded drain grace expired with this entry's own objects still alive";
            grenadeLoadSeconds = Time.realtimeSinceStartup - grenadeStartedAt;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            grenadeObservedShots = grenadeShots.Count;
            ValidateGrenade();
            WriteGrenadeEvidence();
            yield return Barrier("grenade-evidence");
            Check(grenadePassed, "original grenade height/gravity/landing-bounce observations recorded");
            yield return Barrier("grenade-complete");
        }
        finally
        {
            grenadeRunning = false;
            if (grenadePulseStage != 0) EndGrenadePulse();
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (grenadePlayer != null)
            {
                grenadePlayer.forceFire = grenadePlayer.forceFireDown = grenadePlayer.forceFireUp = false;
                grenadePlayer.forceAimPoint = null;
                grenadePlayer.usingForcedInput = false;
                grenadePlayer.forcedInput = Vector2.zero;
            }
            if (grenadeWeaponGranted && grenadeEquipped != null && grenadePlayer != null)
            {
                if (grenadePreviousGun != null && grenadePlayer.inventory.AllGuns.Contains(grenadePreviousGun))
                    grenadePlayer.ChangeToGunSlot(grenadePlayer.inventory.AllGuns.IndexOf(grenadePreviousGun), false);
                grenadePlayer.inventory.RemoveGunFromInventory(grenadeEquipped);
                UnityEngine.Object.Destroy(grenadeEquipped.gameObject);
                Log("GRENADE unequip gun=" + grenadeEquippedSlot);
            }
            foreach (GameObject obj in grenadeShotObjects) if (obj != null) UnityEngine.Object.Destroy(obj);
            if (adjusted && grenadePlayer != null && grenadePlayer.healthHaver != null && grenadePlayer.healthHaver.IsAlive)
            {
                grenadePlayer.healthHaver.SetHealthMaximum(oldMaximum);
                grenadePlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, grenadePlayer.healthHaver.GetCurrentHealth()));
            }
            WriteGrenadeEvidence();
        }
    }

    // The real fire: the player's own native input path (`forceAimPoint` + `forceFire*`), aimed
    // straight down the measured lane so the original component flies its own arc. Nothing about the
    // trajectory is authored; the engine's own fire path creates the original projectile.
    //
    // It is a stage machine spread across frames, not a single-frame pulse: `PlayerController`
    // reads `forceFire` / `forceFireDown` / `forceFireUp` exactly once per Update
    // (decompiled/PlayerController.cs:8434/8456/8481/8491), so a pulse that is set and cleared inside
    // one synchronous call is never seen -- `Gun.Attack()` is never reached and the engine creates
    // nothing. This entry's own first native run measured exactly that (`dispatched=6 created=0`
    // with no ammo ever consumed), so each stage now owns a whole frame.
    private void DispatchGrenade(RoomHandler room, float ordinal)
    {
        if (grenadePlayer == null || grenadeEquipped == null) return;
        Vector2 origin = grenadePlayer.CenterPosition;
        Vector2 aim = origin + grenadeAxis * 8f;
        // The discovered gun's own clip is kept loaded by the fixture so the real fire path can run
        // for the whole measurement window; the projectile's own count, spread and life are untouched.
        if (grenadeEquipped.CurrentAmmo < grenadeEquipped.AdjustedMaxAmmo)
        {
            grenadeEquipped.CurrentAmmo = grenadeEquipped.AdjustedMaxAmmo;
            grenadeAmmoTopped++;
        }
        grenadePulseAim = aim;
        grenadePulseStage = 1;
        grenadePulseFrames = 0;
        grenadePulsePressFrame = Time.frameCount;
        grenadePulseReleaseFrame = 0;
        grenadePulseHeldFrames = 0;
        grenadeAmmoBeforePulse = grenadeEquipped.CurrentAmmo;
        grenadeAttackCallsBeforePulse = grenadeAttackCalls;
        grenadePlayer.forceAimPoint = aim;
        grenadePlayer.ForceIdleFacePoint(aim - origin, false);
        grenadeEquipped.HandleAimRotation(aim);
        grenadeDispatched++;
        grenadePulseRow = GrenadeObject("ordinal", (int)ordinal, "at", Time.realtimeSinceStartup,
            "aimX", aim.x, "aimY", aim.y, "ammo", grenadeAmmoBeforePulse,
            "liveProjectiles", grenadePeakAlive,
            "pressFrame", grenadePulsePressFrame, "attackCallsAtPress", grenadeAttackCalls);
        grenadeLoads.Add(grenadePulseRow);
        ApplyGrenadeInputStage();
        Log("GRENADE press ordinal=" + (int)ordinal + " aim=" + Vec(aim)
            + " ammo=" + grenadeAmmoBeforePulse + " frame=" + grenadePulsePressFrame);
    }

    // The engine's own readiness: the weapon is loaded and not in its own reload. Read from the live
    // gun, never assumed, so a run where the reload outlasts the fire interval reports the deferral
    // instead of silently losing a shot.
    private bool GrenadeReadyToFire()
    {
        if (grenadeEquipped == null) return false;
        try { return !grenadeEquipped.IsReloading && !grenadeEquipped.IsEmpty; }
        catch (Exception) { return true; }
    }

    // One frame of the drive. Called once per loop iteration, so each stage occupies at least one
    // whole frame: the coroutine resumes after that frame's Update, so the value written here is the
    // one the next frame's Update reads.
    private void AdvanceGrenadePulse()
    {
        if (grenadePulseStage == 0) return;
        if (grenadePlayer == null)
        {
            grenadePulseAbandoned++;
            EndGrenadePulse();
            return;
        }
        grenadePulseFrames++;
        if (grenadePulseStage == 1 && grenadePulseFrames >= 2)
            grenadePulseStage = 2;   // the press was consumed by one whole engine frame
        if (grenadePulseStage == 2)
        {
            grenadePulseHeldFrames = grenadePulseFrames - 1;
            // One whole hold frame is enough for this weapon: the discovered module is not a charged
            // one (`charged=False` in the config the live walk returned), so the projectile is
            // created by the press itself and the release only ends the trigger.
            if (grenadePulseFrames >= 3) grenadePulseStage = 3;
        }
        if (grenadePulseStage == 3)
        {
            if (grenadePulseReleaseFrame == 0)
            {
                grenadePulseReleaseFrame = Time.frameCount;
                grenadePulseHeldFrames = grenadePulseFrames;
            }
            else
            {
                // The release was written on its own frame and the engine has consumed it; ending
                // the pulse here is what lets the next press reach a gun that is no longer firing.
                EndGrenadePulse();
                return;
            }
        }
        ApplyGrenadeInputStage();
    }

    // The aim, the press, the hold and the release, each expressed only as the player's own forced
    // input fields. Nothing here calls the weapon's fire methods and nothing spawns a projectile.
    private void ApplyGrenadeInputStage()
    {
        if (grenadePlayer == null) return;
        grenadePlayer.forceAimPoint = grenadePulseAim;
        grenadePlayer.forceFire = grenadePulseStage == 2;
        grenadePlayer.forceFireDown = grenadePulseStage == 1;
        grenadePlayer.forceFireUp = grenadePulseStage == 3;
    }

    // The pulse's own receipt: the ammo the engine really consumed and the `Gun.Attack` calls the
    // engine really made while this pulse was in flight, both read before the next press tops the
    // clip up again. They are what tells "the engine fired" apart from "the press was never seen".
    private void EndGrenadePulse()
    {
        grenadePulseStage = 0;
        grenadePulseFrames = 0;
        grenadePulseCompleted++;
        if (grenadePlayer != null)
        {
            grenadePlayer.forceFire = false;
            grenadePlayer.forceFireDown = false;
            grenadePlayer.forceFireUp = false;
        }
        if (grenadePulseRow != null)
        {
            int ammoAfter = grenadeEquipped == null ? grenadeAmmoBeforePulse : grenadeEquipped.CurrentAmmo;
            grenadePulseRow["ammoAfterRelease"] = ammoAfter;
            grenadePulseRow["ammoConsumed"] = grenadeAmmoBeforePulse - ammoAfter;
            grenadePulseRow["attackCalls"] = grenadeAttackCalls - grenadeAttackCallsBeforePulse;
            grenadePulseRow["heldFrames"] = grenadePulseHeldFrames;
            grenadePulseRow["releaseFrame"] = grenadePulseReleaseFrame;
            grenadePulseRow = null;
        }
    }

    private bool GrenadeSourceAlive()
    {
        foreach (GrenadeShot shot in grenadeShots)
            if (shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy)
                return true;
        return false;
    }

    private void ValidateGrenade()
    {
        GrenadeCheck(grenadeConfig != null, "a running Gun carries the original GrenadeProjectile configuration");
        GrenadeCheck(grenadeConfig != null && grenadeConfig.startingHeight > 0f,
            "the published starting height is the live prefab's own value startingHeight="
            + (grenadeConfig == null ? "n/a" : grenadeConfig.startingHeight.ToString("R", CultureInfo.InvariantCulture)));
        GrenadeCheck(grenadeMotionRowDrops == 0 && grenadeBounceRowDrops == 0 && projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped rows or frames motionRowsDropped=" + grenadeMotionRowDrops
            + " bounceRowsDropped=" + grenadeBounceRowDrops + " frameDrops=" + projectileCaseFrameDrops);
        if (role == "A")
        {
            // The three model checks are the original component's own arithmetic, so only the side
            // that really runs that component can answer them. The peer never carries a native
            // GrenadeProjectile: it draws the product's 0x77 ghost, so it has no height, no gravity
            // step and no LastVelocity of its own. native43-motion-…101155Z published the same three
            // names on B with residual=0 and heightObserved=false, which can never be true; the peer's
            // own honesty is the identity and no-re-drive checks below. Nothing here is relaxed for A.
            GrenadeCheck(grenadeHeightObserved && grenadeHeightResidualMaximum <= GrenadeModelTolerance,
                "every observed height followed the original h=h_prev+z*dt prediction, residual="
                + grenadeHeightResidualMaximum.ToString("R", CultureInfo.InvariantCulture));
            GrenadeCheck(grenadeGravityObserved && grenadeGravityResidualMaximum <= GrenadeModelTolerance,
                "every airborne step followed the original -10 gravity on z, residual="
                + grenadeGravityResidualMaximum.ToString("R", CultureInfo.InvariantCulture));
            GrenadeCheck(grenadeInterfaceObserved && grenadeInterfaceResidualMaximum <= GrenadeModelTolerance,
                "the rigidbody Y really carried the height term LastVelocity omits, residual="
                + grenadeInterfaceResidualMaximum.ToString("R", CultureInfo.InvariantCulture));
            // The engine-side and driver-side readings are published together in this name, so a
            // failing run states which side produced the empty window instead of leaving it open.
            GrenadeCheck(grenadeCreated > 0, "the engine really created original grenade projectiles created="
                + grenadeCreated + " engineStarts=" + grenadeEngineStarts
                + " engineGrenadeStarts=" + grenadeEngineGrenadeStarts
                + " gunAttackCalls=" + grenadeGunAttackCalls
                + " attackSuccess=" + grenadeAttackSuccess
                + " pulsesCompleted=" + grenadePulseCompleted
                + " inputBlockedFrames=" + grenadeInputBlockedFrames);
            // Recognition integrity: every object the engine really started with the original
            // component must have been kept by this driver (or counted as a duplicate). A mismatch is
            // a recognition-path defect, never an excuse for an empty window.
            GrenadeCheck(grenadeEngineGrenadeStarts == grenadeCreated + grenadeDuplicate,
                "every grenade the engine started was either recognized or counted as a duplicate engineGrenadeStarts="
                + grenadeEngineGrenadeStarts + " created=" + grenadeCreated
                + " duplicate=" + grenadeDuplicate);
            GrenadeCheck(grenadeEngineStarts >= grenadeEngineGrenadeStarts,
                "the component-carrying count never exceeded the engine's own start count engineStarts="
                + grenadeEngineStarts + " engineGrenadeStarts=" + grenadeEngineGrenadeStarts);
            GrenadeCheck(grenadeUnbound == 0 && grenadeDuplicate == 0,
                "no unbound or duplicate native grenade unbound=" + grenadeUnbound
                + " duplicate=" + grenadeDuplicate);
            if (grenadeMotion)
            {
                int sampled = 0;
                foreach (GrenadeShot shot in grenadeShots)
                    if (shot.motionRows.Count > 0) sampled++;
                grenadeSampled = sampled;
                GrenadeCheck(grenadeShots.Count > 0 && sampled > 0,
                    "Motion sampled the original trajectory for at least one object sampled=" + sampled);
            }
            else
            {
                bool wroteRows = false;
                foreach (GrenadeShot shot in grenadeShots)
                    if (shot.motionRows.Count != 0 || shot.planRows != 0) { wroteRows = true; break; }
                GrenadeCheck(!wroteRows, "Performance wrote per-bullet trajectory rows");
            }
            // The ticket's minimum: at least two real landing bounces on the native main path, each
            // one carried by the original's own height reversal and recorded with its height, its
            // rigidbody position and its LastVelocity.
            GrenadeCheck(grenadeHeightBounces >= GrenadeMinimumBounces,
                "at least " + GrenadeMinimumBounces + " original landing bounces really happened bounces="
                + grenadeHeightBounces + " wallBounces=" + grenadeWallBounces);
            bool recorded = false;
            foreach (GrenadeShot shot in grenadeShots)
                if (shot.bounceRows.Count > 0) recorded = true;
            GrenadeCheck(recorded, "the landing bounces carry height, rigidbody position and LastVelocity");
            GrenadeCheck(GrenadeBounceReversed(),
                "each landing bounce really reversed the height velocity while the height really came back up");
            int ended = 0;
            foreach (GrenadeShot shot in grenadeShots)
                if (shot.ended) ended++;
            GrenadeCheck(ended > 0, "the original projectile really ended ended=" + ended + " of " + grenadeCreated);
            GrenadeCheck(grenadePhaseSpreadObserved >= 2,
                "the load really kept several rounds in different bounce phases phases="
                + grenadePhaseSpreadObserved);
        }
        else
        {
            GrenadeCheck(grenadeSeenIds.Count > 0,
                "the client really observed the replicated grenade IDs count=" + grenadeSeenIds.Count);
            GrenadeCheck(grenadeByProjectile.Count == 0,
                "the client does not re-drive the original trajectory");
        }
        grenadeValidated = true;
        grenadePassed = true;
        foreach (Dictionary<string, object> item in grenadeChecks)
            if (!(bool)item["passed"]) grenadePassed = false;
    }

    // A real landing bounce is the original's own reversal: the prediction went below the ground, z
    // changed sign from negative to positive, and the stored height came back up.
    private bool GrenadeBounceReversed()
    {
        foreach (GrenadeShot shot in grenadeShots)
            foreach (GrenadeBounce row in shot.bounceRows)
                if (row.prediction < 0f && row.zBefore < 0f && row.zAfter > 0f && row.heightAfter > 0f) return true;
        return false;
    }

    private static Dictionary<string, object> GrenadeObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData GrenadePlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return GrenadePlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = GrenadePlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = GrenadePlainJson(values[i]);
        }
        return data;
    }

    private void WriteGrenadeEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        foreach (GrenadeShot shot in grenadeShots)
        {
            List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
            foreach (GrenadeBounce bounce in shot.bounceRows)
                rows.Add(GrenadeObject("ordinal", bounce.ordinal, "frame", bounce.frame, "seconds", bounce.seconds,
                    "dt", bounce.dt, "heightBefore", bounce.heightBefore, "heightAfter", bounce.heightAfter,
                    "prediction", bounce.prediction, "residual", bounce.residual,
                    "zBefore", bounce.zBefore, "zAfter", bounce.zAfter, "zHeight", bounce.zHeight,
                    "positions", new float[] { bounce.positionX, bounce.positionY },
                    "lastVelocity", new float[] { bounce.lastVelocityX, bounce.lastVelocityY },
                    "rigidVelocity", new float[] { bounce.rigidX, bounce.rigidY }));
            shots.Add(GrenadeObject("ordinal", shot.ordinal, "worldId", shot.worldId,
                "identityChannel", shot.identityChannel,
                "firstFrame", shot.firstFrame, "lastFrame", shot.lastFrame, "frames", shot.frames,
                "initialDirection", shot.initialDirection, "baseSpeed", shot.baseSpeed,
                "bounces", shot.bounces, "bounceRows", shot.bounceRows.Count, "wallBounces", shot.wallBounces,
                "minimumHeight", shot.minimumHeight, "maximumHeight", shot.maximumHeight,
                "planeDirectionDegrees", shot.firstPlaneDirection,
                "heightResidualMaximum", shot.heightResidualMaximum,
                "gravityResidualMaximum", shot.gravityResidualMaximum,
                "interfaceResidualMaximum", shot.interfaceResidualMaximum,
                "rigidModelObserved", shot.rigidModelObserved,
                "ended", shot.ended, "end", shot.end, "terminations", shot.terminations,
                "maximumExcursion", shot.maximumExcursion, "spawnedAt", shot.spawnedAt,
                "endedAt", shot.endedAt, "rows", shot.planRows, "rowDrops", shot.planRowDrops,
                "bouncesDetail", rows, "motion", GrenadeMotion(shot, grenadeMotion)));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "grenade-frames.tsv")))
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
        Dictionary<string, object> config = grenadeConfig == null ? null : GrenadeObject(
            "gunId", grenadeConfig.gunId, "gun", grenadeConfig.gunName,
            "module", grenadeConfig.moduleIndex, "variant", grenadeConfig.variantIndex,
            "charged", grenadeConfig.chargedModule, "prefab", grenadeConfig.prefabName,
            "components", grenadeConfig.componentList, "sprite", grenadeConfig.spriteName,
            "material", grenadeConfig.materialName, "speed", grenadeConfig.prefabSpeed,
            "damage", grenadeConfig.prefabDamage, "range", grenadeConfig.prefabRange,
            "force", grenadeConfig.prefabForce, "damping", grenadeConfig.prefabDamping,
            "startingHeight", grenadeConfig.startingHeight,
            "bounceModifierPresent", grenadeConfig.bounceModifier,
            "explosiveModifierPresent", grenadeConfig.explosiveModifier,
            "modifyVelocityInstalled", grenadeConfig.modifyVelocityInstalled,
            "collidesWithPlayer", grenadeConfig.collidesWithPlayer,
            "collideWithTileMap", grenadeConfig.collideWithTileMap,
            "matchCount", grenadeConfig.matchCount,
            "discoverySource", grenadeConfig.discoverySource,
            "equipPath", grenadeEquipPath);
        Dictionary<string, object> evidence = GrenadeObject("schema", 1, "issue", 43,
            "instanceId", GrenadeHeightBounceInstanceId, "projectileId", "PRJ-PLAYER-GRENADE-HEIGHT",
            "role", role, "validated", grenadeValidated, "passed", grenadePassed,
            "status", grenadePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", grenadeObservation, "config", config,
            "requestedCount", grenadeDispatched, "dispatched", grenadeDispatched,
            "created", grenadeCreated, "unbound", grenadeUnbound, "duplicate", grenadeDuplicate,
            "peakAlive", grenadePeakAlive, "sourcePeak", grenadeSourcePeak,
            "observationFrames", grenadeObservationFrames, "observedShots", grenadeObservedShots,
            // Engine side versus driver side, read from the same run: `engineStarts` is every
            // Projectile.Start the engine ran inside the window, `engineGrenadeStarts` the subset
            // whose object really carries the original component, and `created` what this entry
            // kept. `gunAttackCalls`/`attackSuccess` are the engine's own fire entry and its result.
            "engineStarts", grenadeEngineStarts, "engineGrenadeStarts", grenadeEngineGrenadeStarts,
            "startsOutsideWindow", grenadeStartsOutsideWindow,
            "grenadeStartsOutsideWindow", grenadeGrenadeStartsOutsideWindow,
            "gunAttackCalls", grenadeGunAttackCalls, "gunAttackCallsAnyGun", grenadeAttackCalls,
            "attackSuccess", grenadeAttackSuccess, "attackOnCooldown", grenadeAttackCooldown,
            "attackFail", grenadeAttackFail, "attackEmpty", grenadeAttackEmpty,
            "attackReload", grenadeAttackReload,
            "pulsesCompleted", grenadePulseCompleted, "pulsesAbandoned", grenadePulseAbandoned,
            "pressDeferredFrames", grenadePulseDeferredFrames,
            "inputBlockedFrames", grenadeInputBlockedFrames,
            "startHookInstalled", grenadeStartHookInstalled, "moveHookInstalled", grenadeMoveHookInstalled,
            "attackHookInstalled", grenadeAttackHookInstalled, "dieHookInstalled", grenadeDieHookInstalled,
            "destructionHookInstalled", grenadeDestructionHookInstalled,
            "shots", shots, "worldIds", new List<uint>(grenadeSeenIds), "sightings", grenadeSightings,
            "loads", grenadeLoads, "checks", grenadeChecks,
            "heightObserved", grenadeHeightObserved, "gravityObserved", grenadeGravityObserved,
            "interfaceObserved", grenadeInterfaceObserved,
            "totalBounces", grenadeHeightBounces, "minimumBounces", GrenadeMinimumBounces,
            "wallBounces", grenadeWallBounces, "phaseSpread", grenadePhaseSpreadObserved,
            "heightResidualMaximum", grenadeHeightResidualMaximum,
            "gravityResidualMaximum", grenadeGravityResidualMaximum,
            "interfaceResidualMaximum", grenadeInterfaceResidualMaximum,
            "gravity", GrenadeGravity, "airtime", grenadeAirtime, "ammoTopped", grenadeAmmoTopped,
            "rows", grenadeMotionRows, "rowDrops", grenadeMotionRowDrops,
            "bounceRowDrops", grenadeBounceRowDrops, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", grenadeObservedSeconds, "loadSeconds", grenadeLoadSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", grenadeLoadFailure, "loadCompleteObserved", grenadeLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", grenadeLaneCandidate, "laneCandidates", grenadeLaneCandidates,
            "laneScans", grenadeLaneScans, "positiveClearance", grenadePositiveClearance,
            "negativeClearance", grenadeNegativeClearance, "requiredClearance", grenadeRequiredClearance,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla grenade: the running PickupObjectDatabase is walked for a Gun whose own module "
                + "projectile carries the original GrenadeProjectile, and that gun is equipped through the player's own inventory "
                + "and fired through the player's own native input path, one stage per real frame (press, hold, release), because the "
                + "engine reads forceFire/forceFireDown/forceFireUp once per Update. The starting height, the -10 gravity on z, the landing "
                + "reversal of z when the predicted height goes below zero, the rigidbody's Y carrying the height term and the "
                + "height-bearing 3D velocity's plane-only LastVelocity are all the engine's own code; this fixture observes one "
                + "real frame per original Move call and checks every frame against the original's own arithmetic (height, gravity "
                + "and the rigidbody/LastVelocity interface). The original BounceProjModifier and ExplosiveModifier stay installed "
                + "and enabled, and wall bounces are counted separately from landing bounces. The object's end is read where the "
                + "engine really ends it: it is recorded at Projectile.HandleDestruction together with the engine's own "
                + "CollisionData.collisionType (a wall that spends the prefab's single tile bounce ends it there, not in DieInAir), "
                + "and OnDestruction stays the timestamp. No offline GUID is bound, no name is "
                + "guessed, no source-field default is reported as a prefab value and no trajectory is re-written. The published ids "
                + "are the product's own 0x77 player-shot ids (localPlayerShots on the authority, teammateShots on the peer), because the "
                + "object under test is player-fired and the enemy/world channel never claims such an object; the peer's sighting row is "
                + "read from the ghost sprite the product really drew, never from a re-driven replica. Motion samples the "
                + "real per-frame series for a bounded, stride-keyed subset; Performance writes no per-bullet trajectory rows and "
                + "reuses the shared frame series. This observation is not a performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Grenade evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(GrenadePlainJson(data)));
    }

    private static List<Dictionary<string, object>> GrenadeMotion(GrenadeShot shot, bool motion)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (shot == null || !motion) return rows;
        foreach (GrenadeFrame frame in shot.motionRows)
            rows.Add(GrenadeObject("frame", frame.frame, "seconds", frame.seconds, "dt", frame.dt,
                "height", frame.height, "z", frame.z, "speed", frame.speed,
                "directionDegrees", frame.directionDegrees,
                "lastVelocity", new float[] { frame.lastVelocityX, frame.lastVelocityY },
                "lastVelocityMagnitude", frame.lastVelocityMagnitude,
                "rigidVelocity", new float[] { frame.rigidX, frame.rigidY },
                "positions", new float[] { frame.positionX, frame.positionY }));
        return rows;
    }
}
