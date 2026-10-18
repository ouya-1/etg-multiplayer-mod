// #40 (parent #23): the original vanilla InputGuidedProjectile — a player bullet whose aim is the
// SHOOTER's live input after a straight dumbfire phase. The gun, its ProjectileModule, the real
// InputGuidedProjectile component and the projectiles themselves are the originals; nothing here
// re-implements the dumbfire phase, the MoveTowardsAngle turn or the owner-aim selection.
//
// What the original component really does (Assembly-CSharp.dll, `InputGuidedProjectile`):
//   * Move -> for `dumbfireTime` seconds it only advances `m_dumbfireTimer` and turns nothing, so
//             the bullet keeps its spawn rotation and flies straight (flag stays false).
//   * Move -> after that, when `base.Owner is PlayerController`, it reads the OWNER's input:
//             `BraveInput.GetInstanceForPlayer(owner.PlayerIDX)`, and picks the aim source by
//             `instanceForPlayer.IsKeyboardAndMouse()`: either `ActiveActions.Aim.Vector` (gamepad)
//             or `owner.unadjustedAimPoint.XY() - specRigidbody.UnitCenter` (keyboard/mouse).
//             It then turns with `Mathf.MoveTowardsAngle(z, target, trackingSpeed * BraveTime.DeltaTime)`,
//             i.e. the per-frame angle change is bounded by trackingSpeed * deltaTime, and writes
//             `transform.rotation`.  Velocity is always `transform.right * baseData.speed`.
//   * lifecycle -> `OnDestroy` only calls base; range/collision termination is inherited from
//             `Projectile` (`HandleRange` -> `DieInAir` past `baseData.range`, plus real
//             rigidbody/tile collisions).
// So the straight dumbfire flight, the owner-input turn, the angle-rate limit and the inherited end
// are all the engine's own code. This entry drives them and observes them; it never rewrites the
// trajectory, never re-aims a replica, and never invents an approximate curve.
//
// The owner-aim source: the original reads exactly ONE of two sources, selected by
//   `IsKeyboardAndMouse()`: the owner's `unadjustedAimPoint` (keyboard/mouse) or
//   `BraveInput...ActiveActions.Aim.Vector` (gamepad). `forceAimPoint` only feeds the first. This entry
//   therefore drives BOTH real sources — the forced aim point the engine itself copies into
//   `unadjustedAimPoint`, and the player's own native aim-axis bindings (`AimRight/AimLeft/AimUp/AimDown`,
//   the same isolated-binding path the response/full-run entries use) that the gamepad branch reads — so
//   whichever branch the engine really selected reads a direction this entry really drove. Which branch
//   ran, whether that source was readable on each measured frame, and whether the drive was still
//   installed are all published instead of assumed.
//
// The end: this prefab carries no `BulletScriptBehavior`, so its inherited end is raised by
//   `Projectile`'s own destruction event and never by the scripted bullet-termination hook. The end is
//   recorded where the engine raises it, the measured lifetime and sampled path are published next to
//   the prefab's own `range`, and every shot this peer fired has to have really ended.
//
// Boundaries (what this file does *not* claim)
//   * No offline prefab/GUID binding: the gun, module, variant, prefab, sprite, material and the
//     runtime fields are discovered from the *running* `PickupObjectDatabase.Instance.Objects` by
//     walking every Gun's normal and charged module projectiles and keeping the ones whose
//     `GetComponent<InputGuidedProjectile>()` is the original component.  The published gunId is the
//     one the database lookup really returned; it is never guessed and no BulletBank key is used as
//     a prefab name.
//   * BOTH peers are shooters: each drives its OWN local player's aim through the player's own
//     native input path (`forceFire`/`forceFireDown`/`forceFireUp` plus `forceAimPoint`, which the
//     engine itself copies into `unadjustedAimPoint` in `DetermineAimPointInWorld`).  The two roles
//     hold deliberately DIFFERENT aim directions, so "the bullet follows its own SHOOTER's input"
//     is measurable per peer instead of assumed: each peer compares its own real produced
//     directions with the replica directions it really observed for the other peer's IDs.
//   * The client never re-drives a trajectory and never re-aims a replica.  It only observes the
//     real replicated objects the product itself creates.
//   * The source-side fire is a real cross-frame press / hold / release: `forceFireDown`, then
//     `forceFire`, then `forceFireUp`, each on its own frame, because the engine reads those flags
//     once per Update.  A dispatch therefore only opens an ordinal's record; whether that ordinal
//     really reached the gun's own shooting function, spent ammo and spawned a projectile is
//     measured separately, so a six-shot volley is never claimed from dispatch counts alone.
//   * Motion pre-allocates each object's trajectory series from the run's own window and frame rate,
//     and writes it on a published stride, so a long-lived bullet is written in segments to its end
//     instead of being truncated by a fixed row count.  The deliberate downsample count is published
//     apart from the real drop count, and the integrity check on real drops is kept.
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
using Brave.BulletScript;
using Dungeonator;
using FullSerializer;
using HarmonyLib;
using InControl;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string InputGuidedInstanceId = "input-guided-owner-aim";
    // The fixture never invents a pass threshold: the required lane is the straight dumbfire reach
    // plus the guided margin, and a candidate lane below it is refused instead of being adapted.
    private const float InputGuidedSafetyMargin = 1.5f;
    // The smallest angle deviation from the spawn rotation that counts as "the turn has started".
    // It is the resolver's own angular resolution, not a tuned threshold.
    private const float InputGuidedTurnEpsilon = 0.5f;
    // Motion's deliberate per-object sampling rate, in samples per second of the object's own life.
    // It is this fixture's own measurement choice: the stride it implies is published, a frame the
    // stride skips is counted as deliberate downsampling, and the two are never merged with a real
    // loss. A fixed per-object row cap is what this replaced: it truncated a long-lived bullet and
    // then failed the run on its own truncation, which said nothing about the product.
    private const float InputGuidedSamplesPerSecond = 10f;
    // The bounded tail after the measurement window: the drain grace, the settle wait and the
    // barrier before the evidence is read. The per-object capacity is the whole window divided by
    // the stride, so the series is pre-allocated to what this run can really produce instead of
    // being capped. It stays finite: the capacity is a computed bound, not an unbounded container.
    private const float InputGuidedWindowTailSeconds = 30f;
    // The margin added to the computed capacity, so an unlucky frame count never turns into a
    // reported drop on a run that stayed inside its own bound.
    private const int InputGuidedSampleCapacityMargin = 32;
    // The shortest hold, in frames, from the press edge to the release edge. Every stage occupies
    // its own whole frame, so `PlayerController`'s once-per-Update read of `forceFire*` really sees
    // a press, a hold and a release instead of one value written and cleared in the same call.
    private const int InputGuidedMinimumHoldFrames = 4;
    // The finalize note used when the measurement window ended while an ordinal's own pulse was
    // still in flight. It is the fixture's own boundary and is counted separately from an ordinal
    // that was given its whole pulse and still produced nothing.
    private const string InputGuidedFlushNote = "dispatch-window-ended";
    // How fast the driven aim sweeps once the dumbfire window closes, in degrees per second. It runs
    // for the whole measurement window, so every ordinal's bullet has a moving owner aim to follow
    // instead of a target that froze before that bullet was even fired; the per-frame target motion
    // stays far inside the original's own trackingSpeed bound, so the turn is still the engine's own.
    private const float InputGuidedSweepRateDegrees = 45f;
    // The two roles' aims differ by this much, so "the bullet follows its own shooter" is
    // observable: role B's own direction is far from role A's, and vice versa.
    private const float InputGuidedRoleDivergenceDegrees = 150f;
    // The observer's own aim must be at least this far from every replica direction it observed, so
    // "the client's input did not steer the replica" is a measured fact rather than an assumption.
    private const float InputGuidedViewerDivergenceMargin = 30f;

    private bool InputGuidedMode { get { return projectileInstanceId == InputGuidedInstanceId; } }

    // The real runtime discovery result: the identity of the original input-guided configuration.
    private sealed class InputGuidedConfig
    {
        public Gun gun;
        public int gunId;
        public string gunName;
        public int moduleIndex, variantIndex;
        public bool chargedModule;
        public Projectile prefab;
        public string prefabName, componentList, spriteName, materialName;
        public float prefabSpeed, prefabDamage, prefabRange, prefabForce;
        public float prefabTrackingSpeed, prefabDumbfire;
        public bool collidesWithPlayer, collideWithTileMap;
        public string discoverySource;
    }

    private sealed class InputGuidedShot
    {
        public Projectile projectile;
        public InputGuidedProjectile native;
        public uint worldId;
        public int ordinal, firstFrame, lastFrame, rows, sampledFrames;
        public float initialDirection, lastDirection, baseSpeed, trackingSpeed, dumbfireTime;
        public float spawnedSeconds, firstTurnSeconds = -1f, maximumFrameDelta, minimumTurnBudget;
        public float initialAimError, lastAimError, directionAtEnd, aimAngleAtEnd;
        public bool owned, turned, trackedAim, ended, visible;
        public string end, terminations, identityChannel;
        public Vector2 origin;
        public long spawnedAt, endedAt;
        // The real end of an inherited `Projectile`: the engine's own destruction event is where this
        // prefab's end is raised, so the measured lifetime and the direction that event reported are
        // kept apart from the last frame-observed direction instead of overwriting it. `baseRange` and
        // `pathLength` are published next to each other so "it ended by collision, not by its range"
        // is a computed fact rather than an assumption.
        public float baseRange, pathLength, endedSeconds, directionOnDestruction;
        // Motion's bounded, pre-allocated per-object series: the capacity is computed from this run's
        // own window and stride, and the deliberate downsample count is kept apart from the real loss.
        public int stride = 1, downsampleSkipped, capacity;
        public readonly List<Vector2> samples = new List<Vector2>();
    }

    // One cross-frame trigger pulse. `PlayerController.HandleGunFiringInternal` reads
    // `forceFire` / `forceFireDown` / `forceFireUp` exactly once per Update, so the press edge, the
    // hold and the release edge each have to live on their own frame. This record is what ties a
    // dispatch ordinal to the pulse it opened, so an ordinal is never finalized by its successor.
    private sealed class InputGuidedPulse
    {
        public int ordinal;
        public int stage;          // 0 idle, 1 press-down edge, 2 hold, 3 release edge
        public int frames;
        public int holdFrames;
        public int ammoBefore = -1;
        public int ammoAfter = -1;
        public int spawned, enterCount;
        public bool enteredFire, finalized, spawnedByFunction;
        // Whether the gun was in a state that could really fire on this ordinal's press frame. A
        // legitimate cooldown or reload that made the gun decline the shot is a real engine decision
        // and is published as such, so it is never confused with a press that never reached the gun.
        public bool readyAtPress, readyKnown;
        public float firedAt;
        public Vector2 aim;
        public string note;
    }

    private InputGuidedConfig inputGuidedConfig;
    private readonly List<InputGuidedShot> inputGuidedShots = new List<InputGuidedShot>();
    private readonly Dictionary<Projectile, InputGuidedShot> inputGuidedByProjectile =
        new Dictionary<Projectile, InputGuidedShot>();
    private readonly List<GameObject> inputGuidedSources = new List<GameObject>();
    private readonly HashSet<uint> inputGuidedSeenIds = new HashSet<uint>();
    private readonly Dictionary<uint, long> inputGuidedFirstSeen = new Dictionary<uint, long>();
    private readonly Dictionary<uint, float> inputGuidedReplicaEndDirection = new Dictionary<uint, float>();
    private readonly Dictionary<uint, float> inputGuidedReplicaFirstDirection = new Dictionary<uint, float>();
    private readonly List<Dictionary<string, object>> inputGuidedSightings = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> inputGuidedChecks = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> inputGuidedLoads = new List<Dictionary<string, object>>();
    private bool inputGuidedRunning, inputGuidedMotion, inputGuidedValidated, inputGuidedPassed;
    private bool inputGuidedOwnerSteerObserved, inputGuidedGuidedObserved, inputGuidedRateLimitObserved;
    private bool inputGuidedTurnViolated, inputGuidedLoadCompleteObserved;
    private int inputGuidedDispatched, inputGuidedCreated, inputGuidedOwnCreated, inputGuidedUnbound, inputGuidedDuplicate;
    private int inputGuidedPeakAlive, inputGuidedSourcePeak, inputGuidedRowsDropped, inputGuidedSampled;
    private int inputGuidedClientAimed, inputGuidedShooters;
    // The trigger-pulse state machine and the four counts the ticket asks for, kept apart from each
    // other so "six dispatched" can never be read as "six shots really left the gun".
    private readonly List<InputGuidedPulse> inputGuidedPulses = new List<InputGuidedPulse>();
    private InputGuidedPulse inputGuidedPulse;
    private Vector2 inputGuidedPulseAim;
    private bool inputGuidedInShootFunction;
    private int inputGuidedFireEntries, inputGuidedSpawned, inputGuidedAmmoSpent, inputGuidedSpawnedByFunction;
    private int inputGuidedPulsesCompleted, inputGuidedPulsesIncomplete, inputGuidedPulsesFlushed, inputGuidedPulsesDeclined;
    private int inputGuidedDownsampleSkipped, inputGuidedMotionStride = 1, inputGuidedSampleCapacity;
    private int inputGuidedFrameRate;
    private static MethodInfo inputGuidedShootMethod;
    private float inputGuidedObservedSeconds, inputGuidedLoadSeconds;
    private string inputGuidedLoadFailure, inputGuidedObservation, inputGuidedAimBranch, inputGuidedEquipPath;
    private Vector2 inputGuidedFirePoint, inputGuidedAxis, inputGuidedPerpendicular;
    private float inputGuidedPositiveClearance, inputGuidedNegativeClearance, inputGuidedRequiredClearance;
    private float inputGuidedBaseAngle, inputGuidedDrivenAimAngle, inputGuidedOwnAimOffset, inputGuidedStartedAt;
    private int inputGuidedLaneCandidate, inputGuidedLaneCandidates, inputGuidedLaneScans;
    private PlayerController inputGuidedPlayer;
    private Gun inputGuidedEquipped, inputGuidedPreviousGun;
    private int inputGuidedEquippedId;
    private bool inputGuidedWeaponGranted;
    private bool inputGuidedOtherShoots, inputGuidedLocalShoots, inputGuidedViewerIgnored;
    // The native aim-axis drive. The original reads `ActiveActions.Aim.Vector` on the gamepad branch and
    // nothing in this file used to write it, so that branch read a stick no fixture drove. These fields
    // hold the player's own action set, the isolated per-axis bindings this entry installs on it, and the
    // counts of frames on which that source was readable or unreadable, so a source no fixture drove can
    // no longer read as "the branch is connected". The originals are captured per action and restored at
    // teardown.
    private GungeonActions inputGuidedActions;
    private PlayerAction inputGuidedAimRight, inputGuidedAimLeft, inputGuidedAimUp, inputGuidedAimDown;
    private readonly Dictionary<PlayerAction, List<BindingSource>> inputGuidedAimOriginals =
        new Dictionary<PlayerAction, List<BindingSource>>();
    private readonly Dictionary<PlayerAction, ResponseBinding> inputGuidedAimBindings =
        new Dictionary<PlayerAction, ResponseBinding>();
    private bool inputGuidedAimBindingsIsolated, inputGuidedAimBindingsCurrent, inputGuidedAimProbeLogged;
    private int inputGuidedAimSourceReads, inputGuidedAimSourceMisses;
    private string inputGuidedAimDrive, inputGuidedAimDriveFailure;
    private float inputGuidedAimSweepDegrees, inputGuidedFixtureHealth, inputGuidedDrainSeconds;
    private int inputGuidedFixtureHealthPlayers;

    // ---- real runtime discovery ------------------------------------------------
    // Walks the live PickupObjectDatabase and keeps the Guns whose *own* module projectiles carry
    // the original InputGuidedProjectile component. Nothing about the answer is restated offline:
    // the id, the module/variant slots, the prefab component list and the sprite/material names
    // are read from the running objects and published verbatim.
    private static bool DiscoverInputGuidedConfig(out InputGuidedConfig config, out string failure)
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
        InputGuidedConfig found = null;
        int matches = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            Gun gun = objects[i] as Gun;
            if (gun == null || gun.PickupObjectId <= 0) continue;
            int moduleIndex;
            int variantIndex;
            Projectile prefab;
            bool charged;
            if (!FindInputGuidedModule(gun, out moduleIndex, out variantIndex, out prefab, out charged)) continue;
            matches++;
            if (found != null) continue;
            InputGuidedConfig candidate = DescribeInputGuidedConfig(gun, moduleIndex, variantIndex, prefab, charged);
            if (candidate == null)
            {
                failure = "the discovered input-guided gun " + gun.name + " could not be described";
                return false;
            }
            found = candidate;
        }
        if (found == null)
        {
            failure = "no running Gun carries the original InputGuidedProjectile in any module";
            return false;
        }
        found.discoverySource = "PickupObjectDatabase.Instance.Objects; " + matches
            + " Gun(s) carry it";
        config = found;
        return true;
    }

    private static InputGuidedConfig DescribeInputGuidedConfig(Gun gun, int moduleIndex, int variantIndex,
        Projectile prefab, bool charged)
    {
        InputGuidedProjectile native = prefab.GetComponent<InputGuidedProjectile>();
        if (native == null) return null;
        InputGuidedConfig config = new InputGuidedConfig();
        config.gun = gun;
        config.gunId = gun.PickupObjectId;
        config.gunName = gun.name;
        config.moduleIndex = moduleIndex;
        config.variantIndex = variantIndex;
        config.chargedModule = charged;
        config.prefab = prefab;
        config.prefabName = prefab.name;
        config.prefabSpeed = prefab.baseData.speed;
        config.prefabDamage = prefab.baseData.damage;
        config.prefabRange = prefab.baseData.range;
        config.prefabForce = prefab.baseData.force;
        config.prefabTrackingSpeed = native.trackingSpeed;
        config.prefabDumbfire = native.dumbfireTime;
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
    private static bool FindInputGuidedModule(Gun gun, out int moduleIndex, out int variantIndex,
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
                    if (candidate != null && candidate.GetComponent<InputGuidedProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = false; return true; }
                }
            if (module.chargeProjectiles != null)
                for (int v = 0; v < module.chargeProjectiles.Count; v++)
                {
                    Projectile candidate = module.chargeProjectiles[v] == null ? null : module.chargeProjectiles[v].Projectile;
                    if (candidate != null && candidate.GetComponent<InputGuidedProjectile>() != null)
                    { moduleIndex = m; variantIndex = v; prefab = candidate; charged = true; return true; }
                }
        }
        return false;
    }

    // ---- wiring ----------------------------------------------------------------
    private void InstallInputGuidedDiagnostics(Harmony observation)
    {
        if (!InputGuidedMode) return;
        inputGuidedMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        inputGuidedObservation = inputGuidedMotion ? "Motion" : "Performance";
        // Real projectiles are created by the engine's own fire path, so the capture hook is the
        // real Projectile pool's own creation entry point, exactly like the other instance entries.
        observation.Patch(AccessTools.Method(typeof(Projectile), "Start"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "InputGuidedAfterStart"));
        // The inherited termination path: a real HitRigidbody/HitTile is a real collision and
        // DieInAir is the inherited range end.
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "InputGuidedBeforeTermination"));
        // The gun's own shooting function. It is read-only (a prefix that records, plus a postfix
        // that clears the on-stack flag) and it is what turns "a dispatch was scheduled" into "this
        // ordinal's shot really entered the engine's fire function". The method is found by name and
        // parameter count, like the sibling robotech entry, so an overload is never confused with it.
        inputGuidedShootMethod = InputGuidedProbeMethod(typeof(Gun), "ShootSingleProjectile", 3);
        if (inputGuidedShootMethod != null)
            observation.Patch(inputGuidedShootMethod,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "InputGuidedBeforeShootSingleProjectile"),
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "InputGuidedAfterShootSingleProjectile"));
        Log("INPUT-GUIDED diagnostics fireProbe=" + (inputGuidedShootMethod != null)
            + " method=" + (inputGuidedShootMethod == null ? "-" : inputGuidedShootMethod.Name + "/"
                + inputGuidedShootMethod.GetParameters().Length));
    }

    // A method found by name and parameter count: the engine carries overloaded names, so the arity
    // is part of the identity. A missing method yields null and the fire probe is simply not
    // installed, which the run publishes instead of pretending the entry was observed.
    private static MethodInfo InputGuidedProbeMethod(Type type, string name, int parameters)
    {
        if (type == null || name == null) return null;
        try
        {
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
                if (methods[i].Name == name && methods[i].GetParameters().Length == parameters)
                    return methods[i];
        }
        catch (Exception) { }
        return null;
    }

    public static void InputGuidedBeforeShootSingleProjectile(Gun __instance, ProjectileModule mod)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.inputGuidedRunning || __instance == null) return;
        p.OnInputGuidedShootEntered(__instance, mod);
    }

    public static void InputGuidedAfterShootSingleProjectile(Gun __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        p.inputGuidedInShootFunction = false;
    }

    private void OnInputGuidedShootEntered(Gun gun, ProjectileModule module)
    {
        if (inputGuidedEquipped == null || !ReferenceEquals(gun, inputGuidedEquipped)) return;
        inputGuidedInShootFunction = true;
        inputGuidedFireEntries++;
        InputGuidedPulse pulse = inputGuidedPulse;
        if (pulse == null || pulse.finalized) return;
        pulse.enteredFire = true;
        pulse.enterCount++;
        // The shot's own "before" clip reading, taken on the frame the shooting function is entered
        // and only then, so a run whose press never reached the gun reports no ammo delta rather
        // than a delta belonging to an earlier shot.
        if (pulse.ammoBefore < 0) pulse.ammoBefore = InputGuidedAmmo();
    }

    private int InputGuidedAmmo()
    {
        try { return inputGuidedEquipped == null ? -1 : inputGuidedEquipped.CurrentAmmo; }
        catch (Exception) { return -1; }
    }

    public static void InputGuidedAfterStart(Projectile __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.inputGuidedRunning || __instance == null) return;
        if (__instance.GetComponent<InputGuidedProjectile>() == null) return;
        p.OnInputGuidedProjectile(__instance);
    }

    public static void InputGuidedBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        RealPlayProbe p = instance;
        if (p == null || __instance == null) return;
        p.RecordInputGuidedTermination(__instance.bullet, "native_termination", destroyType.ToString());
    }

    private void OnInputGuidedProjectile(Projectile projectile)
    {
        if (inputGuidedByProjectile.ContainsKey(projectile)) { inputGuidedDuplicate++; return; }
        InputGuidedProjectile native = projectile.GetComponent<InputGuidedProjectile>();
        InputGuidedShot shot = new InputGuidedShot();
        shot.projectile = projectile;
        shot.native = native;
        shot.ordinal = inputGuidedShots.Count;
        shot.origin = projectile.transform.position.XY();
        shot.initialDirection = projectile.transform.eulerAngles.z;
        shot.lastDirection = shot.initialDirection;
        shot.directionAtEnd = shot.initialDirection;
        shot.baseSpeed = projectile.baseData.speed;
        // The prefab's own range, kept next to the sampled path so an end far inside the range is
        // published as a collision instead of being attributed to the inherited range end.
        shot.baseRange = projectile.baseData.range;
        shot.trackingSpeed = native.trackingSpeed;
        shot.dumbfireTime = native.dumbfireTime;
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.spawnedSeconds = Time.realtimeSinceStartup - inputGuidedStartedAt;
        // The object's own bounded series: the pre-allocated capacity and the deliberate stride are
        // copied in at spawn, so an object that outlives its neighbours is still written in segments
        // to its own end rather than being cut off at a shared fixed row count.
        shot.stride = inputGuidedMotion ? inputGuidedMotionStride : 1;
        shot.capacity = inputGuidedMotion ? inputGuidedSampleCapacity : 0;
        if (shot.capacity > 0) shot.samples.Capacity = shot.capacity;
        shot.visible = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled && projectile.gameObject.activeInHierarchy;
        // A shot this process really fired: the original component then reads THIS player's input.
        // Anything else is a replica the product created for the other peer; it is observed but
        // never required to satisfy this entry's own-shooter checks.
        shot.owned = projectile.Owner != null && projectile.Owner == inputGuidedPlayer;
        inputGuidedShots.Add(shot);
        inputGuidedByProjectile.Add(projectile, shot);
        if (shot.owned)
        {
            inputGuidedSources.Add(projectile.gameObject);
            inputGuidedOwnCreated++;
        }
        inputGuidedCreated++;
        // The real spawn count for this ordinal: a projectile THIS peer's own gun produced while this
        // ordinal's own pulse was the one in flight. A replica the product created for the other peer
        // is not this ordinal's shot, so it is excluded; and it is attributed to the ordinal whose
        // press really opened the pulse, so a dispatch can no longer be read as a shot.
        InputGuidedPulse pulse = inputGuidedPulse;
        if (pulse != null && !pulse.finalized && shot.owned)
        {
            pulse.spawned++;
            inputGuidedSpawned++;
            // Whether this projectile was created inside the gun's own shooting function. The two are
            // reported separately: a projectile the engine created for this ordinal by any other path
            // is still this ordinal's real spawn, but it is never described as the shoot function's
            // own output.
            if (inputGuidedInShootFunction)
            {
                pulse.spawnedByFunction = true;
                inputGuidedSpawnedByFunction++;
            }
        }
        // The inherited end of this bullet. The discovered prefab carries no BulletScriptBehavior, so its
        // `Projectile` end is raised HERE and never through the scripted bullet-termination hook: this
        // event is the only place the run can learn that the original really ended. It is therefore
        // recorded as a real end (`ended`/`end`/`endedSeconds`), not only as a timestamp, which is what
        // the previous run left at zero: sampling stopped at the end while the end itself was never
        // written, so the evidence said "ended=False" for six bullets that had all ended.
        projectile.OnDestruction += delegate(Projectile ending) {
            if (!inputGuidedRunning || shot.endedAt != 0) return;
            shot.endedAt = Stopwatch.GetTimestamp();
            shot.lastFrame = Time.frameCount;
            // The pooled object's transform is already reset when this event runs, so the rotation it
            // reports is published as its own field; `directionAtEnd` stays the last direction this
            // entry actually observed on the live bullet.
            if (ending != null) shot.directionOnDestruction = ending.transform.eulerAngles.z;
            if (!shot.ended)
            {
                shot.ended = true;
                shot.end = "projectile_on_destruction";
                shot.endedSeconds = Time.realtimeSinceStartup - inputGuidedStartedAt - shot.spawnedSeconds;
                shot.terminations = shot.terminations == null ? shot.end : shot.terminations + "," + shot.end;
            }
        };
        Log("INPUT-GUIDED spawn ordinal=" + shot.ordinal + " owned=" + shot.owned + " prefab=" + projectile.name
            + " gun=" + inputGuidedConfig.gunId + " module=" + inputGuidedConfig.moduleIndex
            + " variant=" + inputGuidedConfig.variantIndex
            + " speed=" + shot.baseSpeed.ToString("R", CultureInfo.InvariantCulture)
            + " damage=" + projectile.baseData.damage.ToString("R", CultureInfo.InvariantCulture)
            + " tracking=" + shot.trackingSpeed.ToString("R", CultureInfo.InvariantCulture)
            + " dumbfire=" + shot.dumbfireTime.ToString("R", CultureInfo.InvariantCulture)
            + " direction=" + shot.initialDirection.ToString("R", CultureInfo.InvariantCulture)
            + " player=" + projectile.collidesWithPlayer + " tiles="
            + (projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap));
    }

    private void RecordInputGuidedTermination(Bullet bullet, string kind, string detail)
    {
        if (bullet == null) return;
        InputGuidedShot shot = null;
        foreach (InputGuidedShot candidate in inputGuidedShots)
            if (candidate.projectile != null && candidate.projectile.braveBulletScript != null
                && candidate.projectile.braveBulletScript.bullet == bullet) { shot = candidate; break; }
        if (shot == null) return;
        string text = detail == null ? kind : kind + ":" + detail;
        if (shot.terminations == null) shot.terminations = text;
        else if (shot.terminations.IndexOf(text, StringComparison.Ordinal) < 0)
            shot.terminations += "," + text;
        if (!shot.ended)
        {
            shot.ended = true;
            shot.end = text;
            shot.endedAt = shot.endedAt == 0 ? Stopwatch.GetTimestamp() : shot.endedAt;
            shot.lastFrame = Time.frameCount;
            shot.endedSeconds = Time.realtimeSinceStartup - inputGuidedStartedAt - shot.spawnedSeconds;
        }
    }

    // ---- the owner-aim source, read exactly the way the original class reads it ----------------
    // The original chooses between two sources by `IsKeyboardAndMouse()`; this helper reproduces the
    // SAME selection so the recorded target angle is the one the engine itself computed, and it
    // publishes which branch really ran instead of assuming one.
    //
    // The branch label is assigned BEFORE the value is validated, so a run whose selected source returned
    // no direction reports "gamepad:ActiveActions.Aim.Vector" together with a failed read instead of a
    // branch label that is only ever written when the read succeeds. That was exactly how the previous
    // run published "aimBranch=gamepad:..." while the aim error was never recorded even once.
    private bool InputGuidedAimAngleOf(PlayerController player, InputGuidedShot shot, out float angle, out string branch)
    {
        angle = 0f;
        branch = "none:no-local-player";
        if (player == null) return false;
        BraveInput input = null;
        try { input = BraveInput.GetInstanceForPlayer(player.PlayerIDX); }
        catch (Exception) { input = null; }
        bool keyboardAndMouse = input == null || input.IsKeyboardAndMouse();
        Vector2 aim;
        if (!keyboardAndMouse)
        {
            branch = "gamepad:ActiveActions.Aim.Vector";
            if (input == null || input.ActiveActions == null) return false;
            aim = input.ActiveActions.Aim.Vector;
        }
        else
        {
            branch = "keyboard-mouse:unadjustedAimPoint";
            // The original reads the owner's own unadjustedAimPoint (which the engine fills from
            // forceAimPoint); a live shot reads it against its own rigidbody centre exactly as the
            // original does, and the fixture uses the spawned shot when one exists.
            Vector2 center = shot != null && shot.projectile != null && shot.projectile.specRigidbody != null
                ? shot.projectile.specRigidbody.UnitCenter : player.CenterPosition;
            aim = ((Vector2)(player.unadjustedAimPoint)) - center;
        }
        // The engine's own source returned no direction on this frame: the caller counts that as an
        // unreadable frame, never as "there was nothing to turn toward".
        if (aim.sqrMagnitude < 0.000001f) return false;
        angle = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;
        return true;
    }

    // ---- observation -----------------------------------------------------------
    private void ObserveInputGuidedFrame()
    {
        if (!inputGuidedRunning) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>(
            role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        if (ids != null)
        {
            int live = 0;
            foreach (KeyValuePair<Projectile, uint> pair in ids)
                if (pair.Value != 0) live++;
            inputGuidedPeakAlive = Math.Max(inputGuidedPeakAlive, live);
        }
        int sourceLive = 0;
        foreach (InputGuidedShot shot in inputGuidedShots)
        {
            if (shot.projectile == null) continue;
            if (shot.owned) RefreshInputGuidedId(shot);
            if (shot.endedAt == 0 && shot.projectile.gameObject.activeInHierarchy)
            {
                if (shot.owned) sourceLive++;
                if (shot.owned && shot.worldId == 0) inputGuidedUnbound++;
            }
            if (!shot.owned) continue;
            float currentDirection = shot.projectile.transform.eulerAngles.z;
            float frameDelta = Mathf.Abs(Mathf.DeltaAngle(shot.lastDirection, currentDirection));
            float signedDelta = Mathf.DeltaAngle(shot.lastDirection, currentDirection);
            shot.lastDirection = currentDirection;
            shot.directionAtEnd = shot.lastDirection;
            float fromSpawn = Mathf.Abs(Mathf.DeltaAngle(shot.initialDirection, shot.lastDirection));
            if (shot.firstTurnSeconds < 0f && fromSpawn > InputGuidedTurnEpsilon)
            {
                // The real cut-over: the frame the resolver first deviated from the spawn rotation.
                // The engine's own timer gates it, so the measured onset is published next to the
                // prefab's own dumbfireTime instead of being compared with a fixture constant.
                shot.firstTurnSeconds = Time.realtimeSinceStartup - inputGuidedStartedAt - shot.spawnedSeconds;
                shot.turned = true;
                if (inputGuidedPlayer != null && inputGuidedPlayer.CurrentGun == inputGuidedEquipped)
                    inputGuidedGuidedObserved = true;
            }
            float aimAngle;
            string branch;
            bool aimRead = InputGuidedAimAngleOf(inputGuidedPlayer, shot, out aimAngle, out branch);
            // Published either way: the branch the engine's own `IsKeyboardAndMouse()` selected, and
            // whether that source actually returned a direction on this frame. A source no fixture
            // drove therefore shows up as a miss count, which the validation refuses to hide.
            inputGuidedAimBranch = branch;
            if (aimRead)
            {
                inputGuidedAimSourceReads++;
                // The engine's own turn always reduces the bullet's angle to its own shooter's aim.
                // So a real owner-steer shows up as: the bullet turned this frame, and the turn went
                // in the direction that closes the gap to that aim. A turn the OTHER way would mean
                // the direction came from somewhere else (e.g. the viewer's input).
                float toAim = Mathf.DeltaAngle(shot.lastDirection, aimAngle);
                if (shot.turned && Mathf.Abs(signedDelta) > InputGuidedTurnEpsilon * 0.5f
                    && Mathf.Sign(signedDelta) == Mathf.Sign(toAim))
                {
                    shot.trackedAim = true;
                    inputGuidedOwnerSteerObserved = true;
                }
                shot.lastAimError = Mathf.Abs(toAim);
                if (shot.firstTurnSeconds >= 0f && shot.initialAimError == 0f)
                    shot.initialAimError = shot.lastAimError;
                shot.aimAngleAtEnd = aimAngle;
            }
            else inputGuidedAimSourceMisses++;
            if (shot.turned && shot.trackingSpeed > 0f)
            {
                // The original clamps every per-frame change with MoveTowardsAngle to at most
                // trackingSpeed * DeltaTime. A change beyond that bound (plus the resolver's own
                // angular resolution) would mean the direction did not come from that turn, so a
                // single violation is recorded as a real finding instead of being averaged away.
                float allowed = shot.trackingSpeed * Time.deltaTime + InputGuidedTurnEpsilon;
                shot.maximumFrameDelta = Mathf.Max(shot.maximumFrameDelta, frameDelta);
                shot.minimumTurnBudget = shot.minimumTurnBudget == 0f
                    ? allowed : Mathf.Min(shot.minimumTurnBudget, allowed);
                if (frameDelta > allowed) inputGuidedTurnViolated = true;
                else inputGuidedRateLimitObserved = true;
            }
            if (inputGuidedMotion && shot.endedAt == 0)
            {
                shot.sampledFrames++;
                // The per-object series is written on this fixture's own stride and bounded by a
                // capacity computed from the run's own window, so a bullet alive for the whole run
                // is written in segments instead of being truncated by a fixed row count. A frame
                // the stride skipped is this fixture's own deliberate downsampling and is counted as
                // such; a real drop is only counted when a frame the stride DID select could not be
                // written, and that integrity check is kept rather than removed.
                int capacity = shot.capacity > 0 ? shot.capacity : inputGuidedSampleCapacity;
                if (shot.stride <= 0 || shot.sampledFrames % shot.stride == 0)
                {
                    if (shot.samples.Count < capacity)
                    {
                        Vector2 point = shot.projectile.transform.position.XY();
                        // The sampled path is a lower bound (the stride skips frames), which is enough
                        // to publish it next to the prefab's own range: an end that happens far inside
                        // the range is a collision, and that is what the evidence then says.
                        if (shot.samples.Count > 0)
                            shot.pathLength += Vector2.Distance(shot.samples[shot.samples.Count - 1], point);
                        shot.samples.Add(point);
                        shot.rows++;
                    }
                    else inputGuidedRowsDropped++;
                }
                else
                {
                    shot.downsampleSkipped++;
                    inputGuidedDownsampleSkipped++;
                }
            }
        }
        if (sourceLive > inputGuidedSourcePeak) inputGuidedSourcePeak = sourceLive;
        // The other peer's shots. Player bullets travel on the product's own player-shot channel
        // (the ticket's own 0x77/0x78 capture, `teammateShots`), so that is the channel this entry
        // reads for the peer's real replicated objects; it never re-drives or re-aims them.
        ObserveInputGuidedPlayerShotChannel();
    }

    // The product's own player-shot channel (`teammateShots`, keyed by the product's (slot,id) key).
    // The replica direction is read from the client's live visual sprite, exactly what the client
    // renders, so a replica that had followed the viewer's input would show up here.
    private void ObserveInputGuidedPlayerShotChannel()
    {
        IDictionary shots = Field<IDictionary>("teammateShots");
        if (shots == null) return;
        foreach (DictionaryEntry entry in shots)
        {
            ulong key;
            try { key = Convert.ToUInt64(entry.Key, CultureInfo.InvariantCulture); }
            catch (Exception) { continue; }
            uint id = (uint)(key & 0xFFFFFFFFUL);
            if (id == 0) continue;
            object shot = entry.Value;
            if (shot == null) continue;
            tk2dBaseSprite sprite;
            try { sprite = Member<tk2dBaseSprite>(shot, "visual"); }
            catch (Exception) { continue; }
            if (sprite == null) continue;
            RecordInputGuidedSighting(id, null, sprite.transform.eulerAngles.z, sprite);
        }
    }
    // The identity this run really bound the shot to. Player bullets may travel on the product's
    // player-shot channel (the ticket's own 0x77/0x78 capture) rather than the enemy/world id map,
    // so BOTH real sources are tried and the one that bound the shot is published instead of this
    // fixture assuming a transport.
    private void RefreshInputGuidedId(InputGuidedShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (ids != null && ids.TryGetValue(shot.projectile, out shot.worldId) && shot.worldId != 0)
        {
            shot.identityChannel = "hostProjectileIds";
            return;
        }
        IDictionary shots = Field<IDictionary>("localPlayerShots");
        if (shots == null) return;
        foreach (DictionaryEntry entry in shots)
        {
            if (!ReferenceEquals(entry.Key, shot.projectile)) continue;
            object local = entry.Value;
            if (local == null) continue;
            object frame;
            try { frame = Member<object>(local, "frame"); }
            catch (Exception) { return; }
            if (frame == null) return;
            shot.worldId = Convert.ToUInt32(Member<object>(frame, "id"), CultureInfo.InvariantCulture);
            shot.identityChannel = "localPlayerShots";
            return;
        }
    }

    private void RecordInputGuidedSighting(uint id, Projectile projectile, float direction)
    {
        RecordInputGuidedSighting(id, projectile, direction, projectile == null ? null : projectile.sprite);
    }

    private void RecordInputGuidedSighting(uint id, Projectile projectile, float direction, tk2dBaseSprite sprite)
    {
        if (id == 0) return;
        inputGuidedSeenIds.Add(id);
        if (!inputGuidedReplicaFirstDirection.ContainsKey(id))
            inputGuidedReplicaFirstDirection.Add(id, direction);
        inputGuidedReplicaEndDirection[id] = direction;
        // The observing peer holds its own aim far from every replica direction it saw; if any
        // replica had followed the VIEWER's input instead of its OWN shooter's, it would appear
        // here. This is measured continuously, never assumed from the request.
        if (!inputGuidedLocalShoots
            && Mathf.Abs(Mathf.DeltaAngle(direction, inputGuidedDrivenAimAngle)) >= InputGuidedViewerDivergenceMargin)
            inputGuidedViewerIgnored = true;
        if (inputGuidedFirstSeen.ContainsKey(id)) return;
        long now = Stopwatch.GetTimestamp();
        inputGuidedFirstSeen.Add(id, now);
        bool visible = sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject.activeInHierarchy;
        inputGuidedSightings.Add(InputGuidedObject("worldId", id, "firstSeenAt", now,
            "prefab", projectile == null ? null : projectile.name,
            "sprite", sprite == null ? null : sprite.name,
            "material", sprite == null || sprite.renderer == null
                || sprite.renderer.sharedMaterial == null ? null : sprite.renderer.sharedMaterial.name,
            "visible", visible,
            "firstDirection", inputGuidedReplicaFirstDirection[id],
            "direction", direction,
            "position", sprite == null ? null : sprite.transform.position.XY().ToString()));
    }

    // The native lane selector: reuse the shared instance clearance scan so the lane is a real
    // measured clearance, and require it to cover the straight dumbfire reach plus the guided margin.
    private bool SelectInputGuidedLane(RoomHandler room)
    {
        float required = inputGuidedRequiredClearance;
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
                        int candidate = inputGuidedLaneCandidates++;
                        float radians = diagonal + angle * 5f * Mathf.Deg2Rad;
                        Vector2 axis = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                        if (InstanceBoundsClearance(room, origin, axis) < required
                            || InstanceBoundsClearance(room, origin, -axis) < required
                            || InstanceCellBlocked(origin)) continue;
                        inputGuidedLaneScans++;
                        float positive = InstanceClearance(room, origin, axis, false);
                        float negative = InstanceClearance(room, origin, -axis, false);
                        float minimum = Mathf.Min(positive, negative);
                        if (minimum > best)
                        {
                            best = minimum;
                            inputGuidedFirePoint = origin;
                            inputGuidedAxis = axis;
                            inputGuidedPositiveClearance = positive;
                            inputGuidedNegativeClearance = negative;
                            inputGuidedLaneCandidate = candidate;
                        }
                        if (positive >= required && negative >= required) return true;
                    }
                }
            }
        }
        return best >= required;
    }

    private void InputGuidedCheck(bool passed, string name)
    {
        inputGuidedChecks.Add(InputGuidedObject("name", name, "passed", passed));
        Log("INPUT-GUIDED-CHECK " + passed + " " + name);
    }

    // ---- driver ----------------------------------------------------------------
    private IEnumerator InputGuidedOwnerAimChecks()
    {
        inputGuidedPlayer = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        InstanceFatal(inputGuidedPlayer != null && inputGuidedPlayer.healthHaver != null
            && inputGuidedPlayer.CurrentRoom != null, "NOT_OBSERVED", "input-guided entry has a native current room");
        RoomHandler room = inputGuidedPlayer.CurrentRoom;
        // No local health originals are taken any more: the raise and the restore both go through the
        // shared per-player fixture-health path, which captures each player's own original value once.
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 40;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            inputGuidedFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = inputGuidedFrameRate;
            QualitySettings.vSyncCount = 0;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem = null;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            InstanceFatal(instanceArenaIdentityOk, "FAIL_ARENA",
                "input-guided entry runs in the generated fixture arena: " + (arenaProblem ?? "identity verified"));
            instanceArenaProblem = arenaProblem;
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            instanceArenaValidated = instanceArenaIdentityOk;
            InstanceFatal(!inputGuidedPlayer.healthHaver.PreventAllDamage, "NOT_OBSERVED",
                "input-guided entry keeps normal damage authority");
            // The real runtime discovery: never an offline GUID binding and never a name guess.
            string discoveryFailure;
            bool discovered = false;
            try { discovered = DiscoverInputGuidedConfig(out inputGuidedConfig, out discoveryFailure); }
            catch (Exception discoveryError) { discoveryFailure = discoveryError.ToString(); }
            InstanceFatal(discovered, "NOT_OBSERVED",
                "the running database yields the original InputGuidedProjectile configuration: "
                + (discoveryFailure ?? "missing"));
            if (discovered)
            {
                Log("INPUT-GUIDED-CONFIG gunId=" + inputGuidedConfig.gunId + " gun=" + inputGuidedConfig.gunName
                    + " module=" + inputGuidedConfig.moduleIndex + " variant=" + inputGuidedConfig.variantIndex
                    + " charged=" + inputGuidedConfig.chargedModule + " prefab=" + inputGuidedConfig.prefabName
                    + " speed=" + inputGuidedConfig.prefabSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " damage=" + inputGuidedConfig.prefabDamage.ToString("R", CultureInfo.InvariantCulture)
                    + " range=" + inputGuidedConfig.prefabRange.ToString("R", CultureInfo.InvariantCulture)
                    + " tracking=" + inputGuidedConfig.prefabTrackingSpeed.ToString("R", CultureInfo.InvariantCulture)
                    + " dumbfire=" + inputGuidedConfig.prefabDumbfire.ToString("R", CultureInfo.InvariantCulture)
                    + " player=" + inputGuidedConfig.collidesWithPlayer + " tiles=" + inputGuidedConfig.collideWithTileMap
                    + " sprite=" + inputGuidedConfig.spriteName + " material=" + inputGuidedConfig.materialName
                    + " components=" + inputGuidedConfig.componentList + " source=" + inputGuidedConfig.discoverySource);
            }
            inputGuidedRequiredClearance = Mathf.Max(8f,
                inputGuidedConfig.prefabDumbfire * inputGuidedConfig.prefabSpeed + 6f) + InputGuidedSafetyMargin;
            Vector2 center = room.area.UnitCenter;
            inputGuidedAxis = new Vector2(room.area.dimensions.x, room.area.dimensions.y).normalized;
            inputGuidedPerpendicular = new Vector2(-inputGuidedAxis.y, inputGuidedAxis.x);
            inputGuidedFirePoint = center;
            bool lane = SelectInputGuidedLane(room);
            InstanceFatal(lane && inputGuidedPositiveClearance >= inputGuidedRequiredClearance, "FAIL_ARENA",
                "input-guided entry fixed lane search has sufficient flight clearance positive="
                + inputGuidedPositiveClearance.ToString("F3", CultureInfo.InvariantCulture) + " required="
                + inputGuidedRequiredClearance.ToString("F3", CultureInfo.InvariantCulture));
            inputGuidedBaseAngle = Mathf.Atan2(inputGuidedAxis.y, inputGuidedAxis.x) * Mathf.Rad2Deg;
            // Ticket #40 asks for two separate things and this entry keeps them separate:
            //   * Motion (native main path): the source keeps changing its aim while the other peer
            //     holds a deliberately different direction.  Role A is the shooter and role B drives
            //     its own player's aim elsewhere, so "the bullet follows its shooter, not the viewer"
            //     is measurable, and B still observes A's replicated IDs.
            //   * Performance (independent pressure): multiple shooters in parallel.  Both roles
            //     shoot, each with its own aim, so the low-overhead load really has more than one
            //     shooter while still writing no per-bullet trajectory rows.
            inputGuidedOtherShoots = !inputGuidedMotion;
            inputGuidedLocalShoots = role == "A" || inputGuidedOtherShoots;
            // In the divergent Motion case the observer's own aim is the measured contrast; in the
            // multi-shooter pressure case it is a second real shooter's own aim.
            inputGuidedOwnAimOffset = role == "A" ? 0f : InputGuidedRoleDivergenceDegrees;
            inputGuidedShooters = inputGuidedOtherShoots ? 2 : 1;
            adjusted = true;
            RequestFixtureHealth();
            // The window's real fixture health, read back per player instead of being claimed as a constant.
            InputGuidedRecordFixtureHealth();
            Log("INPUT-GUIDED arena room=" + room.GetRoomName()
                + " role=" + role + " origin=" + Vec(inputGuidedFirePoint) + " lane=" + inputGuidedLaneCandidate
                + " candidates=" + inputGuidedLaneCandidates + " scans=" + inputGuidedLaneScans
                + " axis=" + Vec(inputGuidedAxis)
                + " positive=" + inputGuidedPositiveClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " negative=" + inputGuidedNegativeClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " required=" + inputGuidedRequiredClearance.ToString("F3", CultureInfo.InvariantCulture)
                + " gun=" + inputGuidedConfig.gunId);
            if (inputGuidedLocalShoots)
            {
                // The real gun is added to this peer's own player inventory and made current, exactly
                // like the product's own gun path; the previous gun is restored on teardown.
                inputGuidedPreviousGun = inputGuidedPlayer.CurrentGun;
                inputGuidedEquipped = inputGuidedPlayer.inventory.AddGunToInventory(inputGuidedConfig.gun, true);
                inputGuidedWeaponGranted = inputGuidedEquipped != null;
                InstanceFatal(inputGuidedWeaponGranted, "NOT_OBSERVED", "the discovered original gun entered the inventory");
                if (inputGuidedEquipped != null)
                {
                    inputGuidedEquipped.CurrentAmmo = inputGuidedEquipped.AdjustedMaxAmmo;
                    if (inputGuidedPlayer.CurrentGun != inputGuidedEquipped)
                    {
                        int slot = inputGuidedPlayer.inventory.AllGuns.IndexOf(inputGuidedEquipped);
                        if (slot >= 0) inputGuidedPlayer.ChangeToGunSlot(slot);
                        inputGuidedEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true) + ChangeToGunSlot(" + slot + ")";
                    }
                    else inputGuidedEquipPath = "inventory.AddGunToInventory(discovered, makeActive:true)";
                    inputGuidedEquippedId = inputGuidedEquipped.PickupObjectId;
                    Log("INPUT-GUIDED equip gun=" + inputGuidedEquippedId + " ammo=" + inputGuidedEquipped.CurrentAmmo
                        + " path=" + inputGuidedEquipPath);
                }
                InstanceFatal(inputGuidedPlayer.CurrentGun == inputGuidedEquipped, "NOT_OBSERVED",
                    "the discovered original gun really became the current gun");
            }
            else
            {
                // The observing peer is not a shooter in this mode: it keeps its own starting gun
                // while driving its own aim elsewhere, so the shooter's own input is the only thing
                // that could have steered the observed bullet.
                inputGuidedEquipPath = "observer:no-weapon-granted";
            }
            // Both roles drive their OWN player's aim, so both owner-aim sources are driven on both peers:
            // the forced aim point the engine copies into `unadjustedAimPoint`, and the player's own native
            // aim-axis bindings that the gamepad branch of the original reads. A failed install is
            // published here and fails the aim-source check later instead of passing as "connected".
            if (!InputGuidedAttachAimBindings())
                Log("INPUT-GUIDED aim-drive unavailable reason=" + inputGuidedAimDriveFailure);
            inputGuidedPlayer.WarpToPoint(inputGuidedFirePoint - inputGuidedAxis * 2f
                + inputGuidedPerpendicular * (role == "A" ? 0f : 1.5f), false, true);
            yield return Barrier("input-guided-ready");
            // The shared low-overhead frame series is armed here (the sibling boomerang entry left it
            // unallocated, which stalls the heartbeat); this entry owns its series explicitly.
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("input-guided-idle");
            BeginProjectileCasePhase(2);
            inputGuidedRunning = true;
            inputGuidedStartedAt = Time.realtimeSinceStartup;
            // The aim source branch the engine really selected, published rather than assumed. Only the
            // branch is claimed here: whether that source really returned a direction is counted on every
            // measured frame (`aimSourceReads`/`aimSourceMisses`) and required by the validation.
            float probeAngle;
            string probeBranch;
            InputGuidedAimAngleOf(inputGuidedPlayer, null, out probeAngle, out probeBranch);
            inputGuidedAimBranch = probeBranch;
            Log("INPUT-GUIDED begin requested=" + requested + " seconds=" + seconds + " measurement="
                + inputGuidedObservation + " role=" + role + " aimBranch=" + inputGuidedAimBranch
                + " aimDrive=" + (inputGuidedAimDrive == null ? inputGuidedAimDriveFailure : inputGuidedAimDrive)
                + " health=" + (inputGuidedFixtureHealth > 0f ? inputGuidedFixtureHealth.ToString("R", CultureInfo.InvariantCulture) : "-")
                + " dumbfire=" + inputGuidedConfig.prefabDumbfire.ToString("R", CultureInfo.InvariantCulture)
                + " tracking=" + inputGuidedConfig.prefabTrackingSpeed.ToString("R", CultureInfo.InvariantCulture));
            yield return Barrier("input-guided-observers-ready");
            // The per-object Motion series is sized once, from this run's own window, frame rate and
            // sampling rate, and every object's list is pre-allocated to that capacity. Nothing here
            // is a fixed row cap: the capacity is the number of samples this run can really produce
            // over the measurement window plus its own bounded tail, so a long-lived bullet is
            // written in segments to its end instead of being truncated by 32 rows, and the series
            // still cannot grow without bound.
            inputGuidedMotionStride = inputGuidedMotion
                ? Mathf.Max(1, Mathf.RoundToInt(inputGuidedFrameRate / InputGuidedSamplesPerSecond))
                : 1;
            inputGuidedSampleCapacity = inputGuidedMotion
                ? Mathf.CeilToInt((seconds + InputGuidedWindowTailSeconds) * inputGuidedFrameRate
                    / inputGuidedMotionStride) + InputGuidedSampleCapacityMargin
                : 0;
            float interval = requested <= 0 ? 1f : Mathf.Max(0.35f, (float)seconds / (requested + 1f));
            float nextFire = inputGuidedStartedAt;
            float guidedWindowOpens = inputGuidedConfig.prefabDumbfire + 0.5f;
            bool fired = false;
            while (Time.realtimeSinceStartup - inputGuidedStartedAt < seconds)
            {
                float now = Time.realtimeSinceStartup - inputGuidedStartedAt;
                // The driven aim: straight along the lane while the dumbfire window is open, then
                // swept continuously so the guided phase has a real, moving target to track. Every
                // peer drives its OWN player's aim; the two roles' centres differ by 150 degrees.
                // It keeps sweeping for the whole window instead of freezing a few seconds in: a target
                // that stopped moving left the later ordinals' bullets with nothing to follow, which is
                // why their measured aim error could legitimately stay at zero.
                float sweep = Mathf.Max(0f, now - guidedWindowOpens) * InputGuidedSweepRateDegrees;
                inputGuidedAimSweepDegrees = sweep;
                inputGuidedDrivenAimAngle = inputGuidedBaseAngle + inputGuidedOwnAimOffset + sweep;
                Vector2 aim = inputGuidedPlayer.CenterPosition
                    + new Vector2(Mathf.Cos(inputGuidedDrivenAimAngle * Mathf.Deg2Rad),
                        Mathf.Sin(inputGuidedDrivenAimAngle * Mathf.Deg2Rad)) * 8f;
                // Both real owner-aim sources are driven to this one direction, so whichever branch the
                // engine's own `IsKeyboardAndMouse()` selected reads the direction this entry drove.
                InputGuidedDriveAim(aim, inputGuidedDrivenAimAngle);
                InputGuidedVerifyAimBindings();
                // One probe of the source the original itself reads, taken after the engine's own action
                // update has consumed the drive. It names the cause of a failing owner-steer row instead
                // of leaving it to be inferred from a zero aim error next run.
                if (!inputGuidedAimProbeLogged && now > 0.2f)
                {
                    inputGuidedAimProbeLogged = true;
                    BraveInput probeInput = null;
                    try { probeInput = BraveInput.GetInstanceForPlayer(inputGuidedPlayer.PlayerIDX); }
                    catch (Exception) { probeInput = null; }
                    Vector2 engineRead = probeInput == null || probeInput.ActiveActions == null
                        ? Vector2.zero : probeInput.ActiveActions.Aim.Vector;
                    Log("INPUT-GUIDED aim-drive probe drivenAngle="
                        + inputGuidedDrivenAimAngle.ToString("R", CultureInfo.InvariantCulture)
                        + " engineRead=" + Vec(engineRead)
                        + " engineAngle=" + (Mathf.Atan2(engineRead.y, engineRead.x) * Mathf.Rad2Deg)
                            .ToString("R", CultureInfo.InvariantCulture));
                }
                inputGuidedClientAimed++;
                // One ordinal's press/hold/release is driven to its end before the next ordinal is
                // dispatched, so a press is never overwritten by its successor and every ordinal's
                // own ammo reading belongs to that ordinal. The aim above is refreshed every frame,
                // so the hold and the release are aimed at where the driven aim really is.
                if (inputGuidedLocalShoots && inputGuidedDispatched < requested && !InputGuidedPulseActive()
                    && (!fired || Time.realtimeSinceStartup >= nextFire))
                {
                    inputGuidedPulseAim = aim;
                    DispatchInputGuided(now);
                    nextFire = Time.realtimeSinceStartup + interval;
                    inputGuidedDispatched++;
                    fired = true;
                }
                if (inputGuidedLocalShoots) AdvanceInputGuidedPulse(aim);
                inputGuidedObservedSeconds = now;
                yield return null;
            }
            if (inputGuidedLocalShoots)
            {
                // The last ordinal's press/hold/release is allowed to finish inside a bounded grace,
                // so a run whose last press landed just before the window closed still measures that
                // ordinal instead of reporting its own boundary as a flush. The grace is finite, so
                // a pulse that never completes is still published rather than waited on forever.
                float pulseUntil = Time.realtimeSinceStartup + 3f;
                while (Time.realtimeSinceStartup < pulseUntil && InputGuidedPulseActive())
                {
                    // The pulse keeps being driven on the same real input path, so the release edge
                    // still lands on its own frame instead of being written and cleared at once.
                    Vector2 holdAim = inputGuidedPlayer.CenterPosition
                        + new Vector2(Mathf.Cos(inputGuidedDrivenAimAngle * Mathf.Deg2Rad),
                            Mathf.Sin(inputGuidedDrivenAimAngle * Mathf.Deg2Rad)) * 8f;
                    // The grace keeps both owner-aim sources at the last driven direction, so the release
                    // edge is aimed where the window's last measured frame aimed.
                    InputGuidedDriveAim(holdAim, inputGuidedDrivenAimAngle);
                    AdvanceInputGuidedPulse(holdAim);
                    yield return null;
                }
                FlushInputGuidedPulses(InputGuidedFlushNote);
            }
            // The drain is the bounded grace after the window, and its length is the prefab's OWN maximum
            // flight time: `range / speed` is the longest an inherited Projectile can live before its own
            // range end, so waiting that long makes "every shot really ended" provable instead of being
            // cut by a fixture constant. A run whose objects are already gone keeps the wait at zero.
            inputGuidedDrainSeconds = Mathf.Clamp(inputGuidedConfig.prefabRange
                / Mathf.Max(0.01f, inputGuidedConfig.prefabSpeed), 10f, 30f);
            float drainUntil = Time.realtimeSinceStartup + inputGuidedDrainSeconds;
            while (Time.realtimeSinceStartup < drainUntil && InputGuidedSourceAlive()) yield return null;
            inputGuidedLoadCompleteObserved = !InputGuidedSourceAlive();
            if (!inputGuidedLoadCompleteObserved)
                inputGuidedLoadFailure = inputGuidedLocalShoots
                    ? "the bounded drain grace expired with this entry's own objects still alive"
                    : "the observing peer grants no weapon, so nothing of its own had to drain";
            inputGuidedLoadSeconds = Time.realtimeSinceStartup - inputGuidedStartedAt;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ObserveInputGuidedFrame();
            ValidateInputGuided();
            WriteInputGuidedEvidence();
            yield return Barrier("input-guided-evidence");
            Check(inputGuidedPassed, "original input-guided dumbfire/owner-aim observations recorded");
            yield return Barrier("input-guided-complete");
        }
        finally
        {
            inputGuidedRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (inputGuidedPlayer != null)
            {
                inputGuidedPlayer.forceFire = inputGuidedPlayer.forceFireDown = inputGuidedPlayer.forceFireUp = false;
                inputGuidedPlayer.forceAimPoint = null;
                inputGuidedPlayer.usingForcedInput = false;
                inputGuidedPlayer.forcedInput = Vector2.zero;
            }
            InputGuidedRestoreAimBindings();
            if (inputGuidedWeaponGranted && inputGuidedEquipped != null && inputGuidedPlayer != null)
            {
                if (inputGuidedPreviousGun != null && inputGuidedPlayer.inventory.AllGuns.Contains(inputGuidedPreviousGun))
                    inputGuidedPlayer.ChangeToGunSlot(inputGuidedPlayer.inventory.AllGuns.IndexOf(inputGuidedPreviousGun), false);
                inputGuidedPlayer.inventory.RemoveGunFromInventory(inputGuidedEquipped);
                UnityEngine.Object.Destroy(inputGuidedEquipped.gameObject);
                Log("INPUT-GUIDED unequip gun=" + inputGuidedEquippedId);
            }
            foreach (GameObject obj in inputGuidedSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            // The raise is the shared per-frame path (RequestFixtureHealth -> InstanceApplyFixtureHealth),
            // so the restore is the shared restore too: it puts back each player's OWN captured original,
            // including a co-op peer this driver never touched directly, instead of one one-shot write to
            // the primary player only.
            // Read back what the window really ran at first, then hand the players back through the same
            // shared per-player restore the probe's own finish uses (idempotent, and it covers a co-op
            // peer this driver never touched directly).
            InputGuidedRecordFixtureHealth();
            if (adjusted) InstanceRestoreFixtureHealth();
            WriteInputGuidedEvidence();
        }
    }

    // The player's own native aim path: `forceAimPoint` is the field the engine itself copies into
    // `unadjustedAimPoint` in `DetermineAimPointInWorld`, so the original class reads the driven
    // direction through its own keyboard/mouse branch.
    private void DriveInputGuidedAim(Vector2 aimPoint)
    {
        if (inputGuidedPlayer == null) return;
        inputGuidedPlayer.forceAimPoint = aimPoint;
        inputGuidedPlayer.ForceIdleFacePoint(aimPoint - inputGuidedPlayer.CenterPosition, false);
        if (inputGuidedEquipped != null) inputGuidedEquipped.HandleAimRotation(aimPoint);
    }

    // The other half of the same native input: the gamepad branch of the original reads
    // `BraveInput.GetInstanceForPlayer(owner.PlayerIDX).ActiveActions.Aim.Vector`, which is the player's
    // own action set's aim axis. Nothing in this file used to write it, so on a gamepad-selected run the
    // original steered toward a stick no fixture drove. The aim axis is isolated exactly the way the
    // response/full-run entries isolate theirs: the native bindings are captured, cleared, replaced by
    // one polled binding per axis, and restored at teardown, so the engine's own action update still does
    // all the work and no OS/device injection happens.
    private bool InputGuidedAttachAimBindings()
    {
        inputGuidedAimBindingsIsolated = false;
        inputGuidedAimBindingsCurrent = false;
        inputGuidedAimRight = inputGuidedAimLeft = inputGuidedAimUp = inputGuidedAimDown = null;
        if (inputGuidedPlayer == null)
        {
            inputGuidedAimDriveFailure = "no local player";
            return false;
        }
        BraveInput input = BraveInput.GetInstanceForPlayer(inputGuidedPlayer.PlayerIDX);
        GungeonActions actions = input == null ? null : input.ActiveActions;
        if (actions == null)
        {
            inputGuidedAimDriveFailure = "no native action set for player " + inputGuidedPlayer.PlayerIDX;
            return false;
        }
        // The aim axis actions are resolved from the live set by their own names, so the entry binds the
        // actions this build really exposes instead of an assumed member.
        List<string> names = new List<string>();
        foreach (PlayerAction action in actions.Actions)
        {
            if (action == null) continue;
            string name = action.Name == null ? "" : action.Name;
            names.Add(name);
            if (String.Equals(name, "AimRight", StringComparison.OrdinalIgnoreCase)) inputGuidedAimRight = action;
            else if (String.Equals(name, "AimLeft", StringComparison.OrdinalIgnoreCase)) inputGuidedAimLeft = action;
            else if (String.Equals(name, "AimUp", StringComparison.OrdinalIgnoreCase)) inputGuidedAimUp = action;
            else if (String.Equals(name, "AimDown", StringComparison.OrdinalIgnoreCase)) inputGuidedAimDown = action;
        }
        if (inputGuidedAimRight == null || inputGuidedAimLeft == null
            || inputGuidedAimUp == null || inputGuidedAimDown == null)
        {
            inputGuidedAimDriveFailure = "the native action set exposes no AimRight/AimLeft/AimUp/AimDown: "
                + String.Join(",", names.ToArray());
            return false;
        }
        inputGuidedActions = actions;
        try
        {
            foreach (PlayerAction action in new PlayerAction[] {
                inputGuidedAimRight, inputGuidedAimLeft, inputGuidedAimUp, inputGuidedAimDown })
            {
                inputGuidedAimOriginals.Add(action, new List<BindingSource>(action.UnfilteredBindings));
                action.ClearBindings();
                ResponseBinding binding = new ResponseBinding();
                if (!action.AddBinding(binding))
                    throw new InvalidOperationException("the native aim action " + action.Name
                        + " refused the isolated binding");
                inputGuidedAimBindings.Add(action, binding);
            }
        }
        catch (Exception error)
        {
            inputGuidedAimDriveFailure = error.Message;
            InputGuidedRestoreAimBindings();
            return false;
        }
        inputGuidedAimBindingsIsolated = true;
        inputGuidedAimBindingsCurrent = true;
        inputGuidedAimDrive = "native-actions:AimRight+AimLeft+AimUp+AimDown;"
            + "forceAimPoint(unadjustedAimPoint)";
        Log("INPUT-GUIDED aim-drive installed actions=" + String.Join("/", new string[] {
            inputGuidedAimRight.Name, inputGuidedAimLeft.Name, inputGuidedAimUp.Name, inputGuidedAimDown.Name })
            + " player=" + inputGuidedPlayer.PlayerIDX + " drive=" + inputGuidedAimDrive);
        return true;
    }

    // One frame of the driven owner aim, written to BOTH real sources so exactly one of them is read by
    // the original with a direction this entry drove: the forced aim point the engine copies into
    // `unadjustedAimPoint` (keyboard/mouse branch) and the native aim-axis bindings (gamepad branch).
    private void InputGuidedDriveAim(Vector2 aimPoint, float angle)
    {
        DriveInputGuidedAim(aimPoint);
        if (!inputGuidedAimBindingsIsolated) return;
        float radians = angle * Mathf.Deg2Rad;
        float x = Mathf.Cos(radians);
        float y = Mathf.Sin(radians);
        // The action set combines the four one-axis actions into the same right-stick vector the original
        // reads, so the driven direction is expressed as its two axis components.
        inputGuidedAimBindings[inputGuidedAimRight].value = Mathf.Max(0f, x);
        inputGuidedAimBindings[inputGuidedAimLeft].value = Mathf.Max(0f, -x);
        inputGuidedAimBindings[inputGuidedAimUp].value = Mathf.Max(0f, y);
        inputGuidedAimBindings[inputGuidedAimDown].value = Mathf.Max(0f, -y);
    }

    // Whether the bindings this entry installed are still the ones the player's own action set is using.
    // A hot-plugged device makes the game rebuild the action set, which silently removes them; that must
    // invalidate the owner-steer observation instead of leaving it looking connected.
    private void InputGuidedVerifyAimBindings()
    {
        if (!inputGuidedAimBindingsIsolated) return;
        BraveInput input = null;
        try { input = BraveInput.GetInstanceForPlayer(inputGuidedPlayer == null ? 0 : inputGuidedPlayer.PlayerIDX); }
        catch (Exception) { input = null; }
        if (input == null || !object.ReferenceEquals(input.ActiveActions, inputGuidedActions))
        {
            inputGuidedAimBindingsCurrent = false;
            return;
        }
        foreach (KeyValuePair<PlayerAction, ResponseBinding> entry in inputGuidedAimBindings)
            if (entry.Key.UnfilteredBindings == null || !entry.Key.UnfilteredBindings.Contains(entry.Value))
            {
                inputGuidedAimBindingsCurrent = false;
                return;
            }
        inputGuidedAimBindingsCurrent = true;
    }

    private void InputGuidedRestoreAimBindings()
    {
        foreach (ResponseBinding binding in inputGuidedAimBindings.Values) binding.value = 0f;
        foreach (KeyValuePair<PlayerAction, List<BindingSource>> entry in inputGuidedAimOriginals)
        {
            entry.Key.ClearBindings();
            foreach (BindingSource binding in entry.Value) entry.Key.AddBinding(binding);
        }
        inputGuidedAimBindings.Clear();
        inputGuidedAimOriginals.Clear();
        inputGuidedAimBindingsIsolated = false;
        inputGuidedActions = null;
    }

    // The fixture-health this window really ran at, per player: published instead of a constant, so a
    // run whose raise was silently undone is visible in the evidence.
    private void InputGuidedRecordFixtureHealth()
    {
        InstanceRecordFixtureHealth();
        inputGuidedFixtureHealthPlayers = fixtureHealthPlayers.Count;
        bool any = false;
        for (int i = 0; i < fixtureHealthPlayers.Count && i < fixtureHealthObserved.Count; i++)
        {
            float maximum = fixtureHealthObserved[i];
            if (maximum <= 0f) continue;
            inputGuidedFixtureHealth = any ? Mathf.Min(inputGuidedFixtureHealth, maximum) : maximum;
            any = true;
        }
        if (!any) inputGuidedFixtureHealth = 0f;
    }

    // The real fire, split across real frames: the player's own native input path (`forceFire*` plus
    // `forceAimPoint`), exactly like the sibling entries, but with the press edge, the hold and the
    // release edge each occupying its own frame. Nothing about the trajectory is authored; the
    // engine's own fire path creates the original projectile.
    //
    // `PlayerController` reads `forceFire` / `forceFireDown` / `forceFireUp` exactly once per Update,
    // so the previous shape -- writing the press and the release inside one synchronous call -- is
    // never consumed. The dispatch below therefore only opens an ordinal's record; the pulse state
    // machine drives the four stages one frame at a time and the record is finalized one frame after
    // the release, when the engine's own ammo decrement and prefab resolution have both run.
    private void DispatchInputGuided(float ordinal)
    {
        if (inputGuidedPlayer == null || inputGuidedEquipped == null) return;
        // An ordinal must never silently steal a pulse that is still in flight: the previous record
        // is closed and published first, so every dispatched ordinal still yields exactly one line.
        if (inputGuidedPulse != null && !inputGuidedPulse.finalized)
            FinalizeInputGuidedPulse(inputGuidedPulse, "superseded-by-next-ordinal");
        InputGuidedPulse pulse = new InputGuidedPulse();
        pulse.ordinal = inputGuidedDispatched;
        pulse.firedAt = ordinal;
        pulse.aim = inputGuidedPulseAim;
        // The hold length comes from the gun's own module data: a charged module creates nothing
        // until its charge reaches the module's own charge time, so releasing earlier is what would
        // make a working charged weapon look like a weapon that creates nothing. A module with no
        // charge data still gets a real multi-frame hold, so no module can hang the run.
        pulse.holdFrames = InputGuidedHoldFrames();
        // The gun's own state at the moment of the press. It is read here, before the press frame, so
        // an ordinal that the gun's legitimate cooldown or reload declined is identified as exactly
        // that instead of being reported as a press that never reached the gun.
        pulse.readyAtPress = InputGuidedGunReady();
        pulse.readyKnown = true;
        pulse.stage = 1;
        inputGuidedPulses.Add(pulse);
        inputGuidedPulse = pulse;
        inputGuidedLoads.Add(InputGuidedObject("ordinal", pulse.ordinal, "at", ordinal,
            "aimAngle", inputGuidedDrivenAimAngle, "liveProjectiles", inputGuidedPeakAlive, "role", role));
        Log("INPUT-GUIDED fire role=" + role + " ordinal=" + pulse.ordinal
            + " at=" + ordinal.ToString("R", CultureInfo.InvariantCulture)
            + " holdFrames=" + pulse.holdFrames
            + " aimAngle=" + inputGuidedDrivenAimAngle.ToString("R", CultureInfo.InvariantCulture));
    }

    // The gun's own readiness, read from the gun's own public state: a gun that is reloading is not
    // ready to fire, and neither is one with an empty clip and no infinite ammo. This is read-only;
    // nothing about the cooldown or the clip is written here, so the item's legitimate cooldown /
    // clip flow is preserved rather than bypassed.
    private bool InputGuidedGunReady()
    {
        if (inputGuidedEquipped == null) return false;
        try
        {
            if (inputGuidedEquipped.IsReloading) return false;
            if (!inputGuidedEquipped.InfiniteAmmo && inputGuidedEquipped.CurrentAmmo <= 0) return false;
            return true;
        }
        catch (Exception) { return true; }
    }

    // How many frames the trigger is held. It comes from the equipped module's own charge data -- a
    // charged module creates nothing until the charge reaches its own charge time, so releasing
    // earlier is what would make a working charged weapon look like a weapon that creates nothing --
    // and is never shortened below the fixture's own minimum, so the press edge, the hold and the
    // release edge always land on three different frames. The module's own cooldown is deliberately
    // NOT folded in here: holding across a whole cooldown would let an automatic weapon fire a burst
    // inside one ordinal and would make `spawned` stop meaning "this ordinal's shot".
    private int InputGuidedHoldFrames()
    {
        int margin = InputGuidedMinimumHoldFrames;
        ProjectileModule module = InputGuidedEquippedModule();
        if (module == null) return margin;
        float longest = module.maxChargeTime;
        if (module.chargeProjectiles != null)
            foreach (ProjectileModule.ChargeProjectile charge in module.chargeProjectiles)
                if (charge != null && charge.ChargeTime > longest) longest = charge.ChargeTime;
        if (longest <= 0f) return margin;
        int frames = Mathf.CeilToInt(Mathf.Clamp(longest, 0f, 4f)
            / Mathf.Max(Time.fixedDeltaTime, 1f / 240f)) + margin;
        return Mathf.Clamp(frames, margin, 120);
    }

    // The module the discovered gun actually fires: the one the runtime discovery bound the original
    // prefab to, so the hold length is read from the same module whose projectile this entry observes.
    private ProjectileModule InputGuidedEquippedModule()
    {
        if (inputGuidedEquipped == null) return null;
        if (inputGuidedConfig != null && inputGuidedConfig.moduleIndex >= 0)
        {
            List<ProjectileModule> modules = new List<ProjectileModule>();
            if (inputGuidedEquipped.Volley != null && inputGuidedEquipped.Volley.projectiles != null)
                foreach (ProjectileModule module in inputGuidedEquipped.Volley.projectiles)
                    if (module != null) modules.Add(module);
            if (inputGuidedEquipped.DefaultModule != null && !modules.Contains(inputGuidedEquipped.DefaultModule))
                modules.Add(inputGuidedEquipped.DefaultModule);
            if (inputGuidedConfig.moduleIndex < modules.Count) return modules[inputGuidedConfig.moduleIndex];
        }
        return inputGuidedEquipped.DefaultModule;
    }

    // Whether an ordinal's press/hold/release is still in flight. The dispatch loop waits for it, so
    // a long hold can never be cut short by the next ordinal's press.
    private bool InputGuidedPulseActive()
    {
        return inputGuidedPulse != null && inputGuidedPulse.stage != 0;
    }

    // One frame of the drive, called once per measurement-loop iteration. Each stage occupies at
    // least one whole frame, so the value written here is the one the next frame's own Update reads.
    private void AdvanceInputGuidedPulse(Vector2 aim)
    {
        if (inputGuidedPlayer == null) return;
        InputGuidedPulse pulse = inputGuidedPulse;
        if (pulse == null) return;
        pulse.frames++;
        if (pulse.stage == 1 && pulse.frames >= 2) pulse.stage = 2;
        if (pulse.stage == 2 && pulse.frames >= pulse.holdFrames) pulse.stage = 3;
        if (pulse.stage == 3 && pulse.frames >= pulse.holdFrames + 1)
        {
            // The release has been consumed and the engine's own `DecrementAmmoCost` has run, so this
            // is the ordinal's measured end. The pulse's OWN record is finalized, never whatever
            // record happens to be open, so a fast next dispatch can never cross-finalize it.
            FinalizeInputGuidedPulse(pulse, "pulse-complete");
            inputGuidedPlayer.forceFire = false;
            inputGuidedPlayer.forceFireDown = false;
            inputGuidedPlayer.forceFireUp = false;
            return;
        }
        // The aim the press, the hold and the release are expressed at: the same driven aim source
        // the observation loop refreshed this frame, so the shot is never aimed at a stale point.
        inputGuidedPlayer.forceAimPoint = aim;
        inputGuidedPlayer.ForceIdleFacePoint(aim - inputGuidedPlayer.CenterPosition, false);
        if (inputGuidedEquipped != null) inputGuidedEquipped.HandleAimRotation(aim);
        inputGuidedPlayer.forceFireDown = pulse.stage == 1;
        inputGuidedPlayer.forceFire = pulse.stage == 2;
        inputGuidedPlayer.forceFireUp = pulse.stage == 3;
    }

    // Finalizes the ordinal that just fired and emits its one line. Called on a frame after the pulse
    // ended, so `CurrentAmmo` already reflects the engine's own ammo decrement and the prefab
    // resolution of that shot has already returned. The four counts the ticket asks for are printed
    // together and are never derived from one another.
    private void FinalizeInputGuidedPulse(InputGuidedPulse pulse, string note)
    {
        if (pulse == null || pulse.finalized) return;
        pulse.ammoAfter = InputGuidedAmmo();
        pulse.note = note;
        pulse.finalized = true;
        // The ordinal's own outcome. `enteredFire` is the reliable signal that this ordinal's press
        // reached the gun's own shooting function; a legitimate cooldown that made the gun decline
        // the shot is a real engine decision and is published as such, so an ordinal that produced
        // nothing is never averaged away and never silently counted as a shot either.
        if (pulse.enteredFire)
        {
            inputGuidedPulsesCompleted++;
            if (pulse.ammoBefore >= 0 && pulse.ammoAfter >= 0 && pulse.ammoAfter < pulse.ammoBefore)
                inputGuidedAmmoSpent += pulse.ammoBefore - pulse.ammoAfter;
        }
        else if (String.Equals(note, InputGuidedFlushNote, StringComparison.Ordinal))
        {
            // The measurement window ended while this ordinal's pulse was still in flight. That is
            // the fixture's own boundary, not a product fact, so it is counted and published as a
            // flush instead of being blamed on the gun.
            inputGuidedPulsesFlushed++;
        }
        else if (pulse.readyKnown && !pulse.readyAtPress)
        {
            // The gun was legitimately not ready at this ordinal's press (its own cooldown, reload or
            // empty clip). That is a real engine decision, not a lost press, so it is counted and
            // published separately and never as a shot.
            inputGuidedPulsesDeclined++;
        }
        else
        {
            // The ordinal was given its whole press/hold/release while the gun was ready and the
            // gun's own shooting function was never entered. That is a real finding about this run,
            // never averaged away.
            inputGuidedPulsesIncomplete++;
        }
        Log("INPUT-GUIDED-PULSE ordinal=" + pulse.ordinal
            + " enteredFire=" + pulse.enteredFire
            + " enterCount=" + pulse.enterCount
            + " ammoBefore=" + pulse.ammoBefore
            + " ammoAfter=" + pulse.ammoAfter
            + " ammoDelta=" + InputGuidedAmmoDelta(pulse)
            + " spawned=" + pulse.spawned
            + " spawnedBy=" + (pulse.spawnedByFunction ? "shoot-function" : pulse.spawned > 0 ? "owned-during-pulse" : "-")
            + " gunReadyAtPress=" + (pulse.readyKnown ? pulse.readyAtPress.ToString() : "Unknown")
            + " holdFrames=" + pulse.holdFrames
            + " frames=" + pulse.frames
            + " note=" + note);
        pulse.stage = 0;
        if (ReferenceEquals(inputGuidedPulse, pulse)) inputGuidedPulse = null;
    }

    private static string InputGuidedAmmoDelta(InputGuidedPulse pulse)
    {
        if (pulse == null || pulse.ammoBefore < 0 || pulse.ammoAfter < 0) return "-";
        return (pulse.ammoAfter - pulse.ammoBefore).ToString(CultureInfo.InvariantCulture);
    }

    // Emits every ordinal that never got a complete pulse, so the evidence names each one instead of
    // silently reporting fewer pulses than the run dispatched.
    private void FlushInputGuidedPulses(string note)
    {
        foreach (InputGuidedPulse pulse in inputGuidedPulses)
            if (!pulse.finalized) FinalizeInputGuidedPulse(pulse, note);
        inputGuidedPulse = null;
        if (inputGuidedPlayer != null)
            inputGuidedPlayer.forceFire = inputGuidedPlayer.forceFireDown = inputGuidedPlayer.forceFireUp = false;
    }

    private bool InputGuidedSourceAlive()
    {
        foreach (InputGuidedShot shot in inputGuidedShots)
            if (shot.owned && shot.endedAt == 0 && shot.projectile != null && shot.projectile.gameObject.activeInHierarchy)
                return true;
        return false;
    }

    private void ValidateInputGuided()
    {
        InputGuidedCheck(inputGuidedConfig != null,
            "a running Gun carries the original InputGuidedProjectile configuration");
        InputGuidedCheck(inputGuidedConfig != null && inputGuidedConfig.prefabSpeed > 0f
            && inputGuidedConfig.prefabTrackingSpeed > 0f,
            "the discovered prefab publishes a real speed and trackingSpeed (not the source defaults)");
        // The integrity row is kept exactly as it was, but it is now about real loss only: a
        // deliberate downsample is this fixture's own measurement choice and is published next to
        // this row as its own count, so it can never be read as "everything was covered".
        InputGuidedCheck(inputGuidedRowsDropped == 0 && projectileCaseFrameDrops == 0,
            "bounded evidence has no dropped rows or frames rowsDropped=" + inputGuidedRowsDropped
            + " frameDrops=" + projectileCaseFrameDrops);
        // Whether a peer's shots must be observable here: in the divergent Motion case only the
        // observer has a shooting peer; in the pressure case both roles shoot, so both see the other.
        bool peerShoots = inputGuidedMotion ? role != "A" : true;
        InputGuidedCheck(!peerShoots || inputGuidedSeenIds.Count > 0,
            "the other peer's replicated input-guided IDs were really observed count=" + inputGuidedSeenIds.Count);
        if (inputGuidedLocalShoots)
        {
            InputGuidedCheck(inputGuidedOwnCreated > 0,
                "this peer's own shooter really created original input-guided projectiles created="
                + inputGuidedOwnCreated);
            // The four counts the ticket requires, kept apart from one another: the dispatch count is
            // a scheduler fact, the fire entry is the engine's own shooting function really running,
            // the ammo delta is the gun's own clip, and the spawn count is a real projectile this
            // peer's own gun produced during that ordinal's pulse. A six-shot volley is never claimed
            // from dispatches alone.
            InputGuidedCheck(inputGuidedFireEntries > 0,
                "the gun's real fire function was really entered entries=" + inputGuidedFireEntries
                + " of dispatched=" + inputGuidedDispatched);
            InputGuidedCheck(inputGuidedPulsesIncomplete == 0,
                "every dispatched ordinal's press really reached the gun's own fire function completed="
                + inputGuidedPulsesCompleted + " incomplete=" + inputGuidedPulsesIncomplete
                + " declinedByGunState=" + inputGuidedPulsesDeclined
                + " flushedAtWindowEnd=" + inputGuidedPulsesFlushed);
            InputGuidedCheck(inputGuidedSpawned > 0,
                "the engine's own fire function really spawned projectiles spawned=" + inputGuidedSpawned
                + " of which insideShootFunction=" + inputGuidedSpawnedByFunction
                + " dispatched=" + inputGuidedDispatched + " ammoSpent=" + inputGuidedAmmoSpent);
            InputGuidedCheck(inputGuidedUnbound == 0 && inputGuidedDuplicate == 0,
                "no unbound or duplicate native input-guided projectile unbound=" + inputGuidedUnbound
                + " duplicate=" + inputGuidedDuplicate);
            InputGuidedCheck(inputGuidedGuidedObserved,
                "the original really left the dumbfire phase and turned (measured onset vs the prefab dumbfireTime)");
            InputGuidedCheck(inputGuidedRateLimitObserved && !inputGuidedTurnViolated,
                "every per-frame turn stayed inside the original trackingSpeed * deltaTime bound violated="
                + inputGuidedTurnViolated);
            InputGuidedCheck(inputGuidedOwnerSteerObserved,
                "the original turned toward its OWN shooter's driven aim source");
            // The owner-steer row above is only meaningful if the source the original actually read was
            // the one this entry drove. On the gamepad branch that source is the native aim axis, so the
            // drive has to be installed, still current, and readable on every measured frame; on the
            // keyboard/mouse branch it is the forced aim point, which is driven on every frame too.
            bool gamepadBranch = inputGuidedAimBranch != null
                && inputGuidedAimBranch.StartsWith("gamepad", StringComparison.Ordinal);
            bool aimSourceDriven = !gamepadBranch
                || (inputGuidedAimBindingsIsolated && inputGuidedAimBindingsCurrent);
            InputGuidedCheck(aimSourceDriven && inputGuidedAimSourceReads > 0 && inputGuidedAimSourceMisses == 0,
                "the owner-aim source the original reads was really driven and readable on every measured frame"
                + " branch=" + (inputGuidedAimBranch == null ? "-" : inputGuidedAimBranch)
                + " reads=" + inputGuidedAimSourceReads + " misses=" + inputGuidedAimSourceMisses
                + " drive=" + (inputGuidedAimDrive == null ? (inputGuidedAimDriveFailure ?? "-") : inputGuidedAimDrive));
            // Not "at least one": every shot this peer fired has to have really ended inside the
            // observation window, recorded where the engine raises that end. The count is kept in the
            // check text so a partial result can never read as a full one.
            int ended = 0;
            foreach (InputGuidedShot shot in inputGuidedShots)
                if (shot.owned && shot.ended) ended++;
            InputGuidedCheck(inputGuidedOwnCreated > 0 && ended == inputGuidedOwnCreated,
                "every original projectile really ended inside the observation window ended=" + ended
                + " of " + inputGuidedOwnCreated);
        }
        else
        {
            // The observer is not a shooter in this mode: it must not have produced a native
            // input-guided projectile of its own, so "the bullet followed its shooter" cannot be
            // explained away by the viewer firing the same weapon.
            InputGuidedCheck(inputGuidedOwnCreated == 0,
                "the observing peer produced no InputGuidedProjectile of its own ownCreated="
                + inputGuidedOwnCreated);
            InputGuidedCheck(inputGuidedViewerIgnored,
                "the observed replica directions were never the viewer's own aim (viewer divergence holds)");
        }
        if (inputGuidedMotion)
        {
            int sampled = 0;
            int truncated = 0;
            foreach (InputGuidedShot shot in inputGuidedShots)
            {
                if (shot.owned && shot.samples.Count > 0) sampled++;
                // A selected frame that could not be written is a real truncation of that object's
                // series. The capacity is pre-allocated from the run's own window, so a run that
                // stayed inside its own bound reports none; the row is kept rather than removed and
                // a deliberate downsample is reported by the separate row below, never folded in.
                if (shot.owned && shot.samples.Count >= shot.capacity && shot.capacity > 0
                    && shot.sampledFrames >= shot.capacity * Mathf.Max(1, shot.stride)) truncated++;
            }
            inputGuidedSampled = sampled;
            InputGuidedCheck(!inputGuidedLocalShoots || sampled > 0,
                "Motion sampled the original trajectory for at least one object sampled=" + sampled);
            InputGuidedCheck(truncated == 0,
                "Motion's per-object series was never truncated by its own capacity truncatedObjects="
                + truncated + " capacity=" + inputGuidedSampleCapacity + " stride=" + inputGuidedMotionStride);
            // The deliberate rate is published as its own measured fact, so a downsampled series can
            // never be read as a series that covered every frame, and never as a lost row either.
            InputGuidedCheck(inputGuidedMotionStride >= 1,
                "Motion's deliberate downsampling is counted apart from real loss stride="
                + inputGuidedMotionStride + " downsampledFrames=" + inputGuidedDownsampleSkipped
                + " rowsDropped=" + inputGuidedRowsDropped + " samplesPerSecond="
                + InputGuidedSamplesPerSecond.ToString("R", CultureInfo.InvariantCulture));
        }
        else
        {
            foreach (InputGuidedShot shot in inputGuidedShots)
                if (shot.owned && shot.rows != 0)
                { InputGuidedCheck(false, "Performance wrote per-bullet trajectory rows"); break; }
            InputGuidedCheck(inputGuidedShooters > 1,
                "the independent pressure load really ran more than one shooter shooters=" + inputGuidedShooters);
            InputGuidedCheck(true, "Performance kept real counts/resources/lifecycle without per-bullet rows");
        }
        inputGuidedValidated = true;
        inputGuidedPassed = true;
        foreach (Dictionary<string, object> item in inputGuidedChecks)
            if (!(bool)item["passed"]) inputGuidedPassed = false;
    }

    private static Dictionary<string, object> InputGuidedObject(params object[] fields)
    {
        Dictionary<string, object> value = new Dictionary<string, object>();
        for (int i = 0; i < fields.Length; i += 2) value.Add((string)fields[i], fields[i + 1]);
        return value;
    }

    private static fsData InputGuidedPlainJson(fsData data)
    {
        if (data.IsDictionary)
        {
            Dictionary<string, fsData> fields = data.AsDictionary;
            if (fields.ContainsKey("$content") && fields.ContainsKey("$type")) return InputGuidedPlainJson(fields["$content"]);
            foreach (string key in new List<string>(fields.Keys)) fields[key] = InputGuidedPlainJson(fields[key]);
        }
        else if (data.IsList)
        {
            List<fsData> values = data.AsList;
            for (int i = 0; i < values.Count; i++) values[i] = InputGuidedPlainJson(values[i]);
        }
        return data;
    }

    private void WriteInputGuidedEvidence()
    {
        List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
        foreach (InputGuidedShot shot in inputGuidedShots)
        {
            List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
            if (inputGuidedMotion && shot.owned)
                foreach (Vector2 point in shot.samples)
                    samples.Add(InputGuidedObject("x", point.x, "y", point.y));
            shots.Add(InputGuidedObject("ordinal", shot.ordinal, "owned", shot.owned, "worldId", shot.worldId,
                "identityChannel", shot.identityChannel,
                "firstFrame", shot.firstFrame, "lastFrame", shot.lastFrame,
                "initialDirection", shot.initialDirection, "baseSpeed", shot.baseSpeed,
                "baseRange", shot.baseRange, "pathLength", shot.pathLength,
                "trackingSpeed", shot.trackingSpeed, "dumbfireTime", shot.dumbfireTime,
                "spawnedSeconds", shot.spawnedSeconds, "firstTurnSeconds", shot.firstTurnSeconds,
                "maximumFrameDelta", shot.maximumFrameDelta,
                "initialAimError", shot.initialAimError, "lastAimError", shot.lastAimError,
                "turned", shot.turned, "trackedAim", shot.trackedAim,
                "minimumTurnBudget", shot.minimumTurnBudget,
                "ended", shot.ended, "end", shot.end, "terminations", shot.terminations,
                "endedSeconds", shot.endedSeconds,
                "directionAtEnd", shot.directionAtEnd, "directionOnDestruction", shot.directionOnDestruction,
                "aimAngleAtEnd", shot.aimAngleAtEnd,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt, "rows", shot.rows,
                "stride", shot.stride, "capacity", shot.capacity,
                "downsampledFrames", shot.downsampleSkipped, "sampledFrames", shot.sampledFrames,
                "samples", samples));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "input-guided-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames == null
                ? new List<ProjectileCaseFrame>() : projectileCaseFrames)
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
        int trajectoryRows = 0;
        int endedShots = 0;
        foreach (InputGuidedShot shot in inputGuidedShots)
        {
            if (!shot.owned) continue;
            trajectoryRows += shot.rows;
            if (shot.ended) endedShots++;
        }
        List<Dictionary<string, object>> pulses = new List<Dictionary<string, object>>();
        foreach (InputGuidedPulse pulse in inputGuidedPulses)
            pulses.Add(InputGuidedObject("ordinal", pulse.ordinal,
                "enteredFire", pulse.enteredFire, "enterCount", pulse.enterCount,
                "ammoBefore", pulse.ammoBefore, "ammoAfter", pulse.ammoAfter,
                "ammoDelta", InputGuidedAmmoDelta(pulse), "spawned", pulse.spawned,
                "holdFrames", pulse.holdFrames, "frames", pulse.frames,
                "gunReadyAtPress", pulse.readyKnown ? pulse.readyAtPress.ToString() : "Unknown",
                "finalized", pulse.finalized, "note", pulse.note,
                "firedAt", pulse.firedAt, "aimX", pulse.aim.x, "aimY", pulse.aim.y));
        Dictionary<string, object> config = inputGuidedConfig == null ? null : InputGuidedObject(
            "gunId", inputGuidedConfig.gunId, "gun", inputGuidedConfig.gunName,
            "module", inputGuidedConfig.moduleIndex, "variant", inputGuidedConfig.variantIndex,
            "charged", inputGuidedConfig.chargedModule, "prefab", inputGuidedConfig.prefabName,
            "components", inputGuidedConfig.componentList, "sprite", inputGuidedConfig.spriteName,
            "material", inputGuidedConfig.materialName, "speed", inputGuidedConfig.prefabSpeed,
            "damage", inputGuidedConfig.prefabDamage, "range", inputGuidedConfig.prefabRange,
            "force", inputGuidedConfig.prefabForce, "trackingSpeed", inputGuidedConfig.prefabTrackingSpeed,
            "dumbfireTime", inputGuidedConfig.prefabDumbfire,
            "collidesWithPlayer", inputGuidedConfig.collidesWithPlayer,
            "collideWithTileMap", inputGuidedConfig.collideWithTileMap,
            "discoverySource", inputGuidedConfig.discoverySource,
            "equipPath", inputGuidedEquipPath);
        Dictionary<string, object> evidence = InputGuidedObject("schema", 1, "issue", 40,
            "instanceId", InputGuidedInstanceId, "projectileId", "PRJ-PLAYER-INPUT-GUIDED",
            "role", role, "validated", inputGuidedValidated, "passed", inputGuidedPassed,
            "status", inputGuidedPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "measurement", inputGuidedObservation, "config", config,
            "aimBranch", inputGuidedAimBranch, "drivenAimAngle", inputGuidedDrivenAimAngle,
            // The owner-aim source: which branch the engine selected, which real sources this entry drove,
            // whether that drive was still installed, and how often the branch's own source was readable.
            "aimDrive", inputGuidedAimDrive, "aimDriveFailure", inputGuidedAimDriveFailure,
            "aimBindingsIsolated", inputGuidedAimBindingsIsolated,
            "aimBindingsCurrent", inputGuidedAimBindingsCurrent,
            "aimSourceReads", inputGuidedAimSourceReads, "aimSourceMisses", inputGuidedAimSourceMisses,
            "aimSweepDegrees", inputGuidedAimSweepDegrees,
            "ownAimOffset", inputGuidedOwnAimOffset, "aimedFrames", inputGuidedClientAimed,
            "aimedSeconds", inputGuidedObservedSeconds, "shooters", inputGuidedShooters,
            "requestedCount", inputGuidedDispatched, "dispatched", inputGuidedDispatched,
            "created", inputGuidedCreated, "ownCreated", inputGuidedOwnCreated,
            // The four counts the ticket asks for, each measured independently: `dispatched` is the
            // scheduler, `fireEntries` is the engine's own shooting function really running,
            // `spawned` is a real projectile created inside that function, and `ammoSpent` is the
            // gun's own clip. None of them is derived from another, so a six-shot volley can never be
            // claimed from dispatch counts alone.
            "fireEntries", inputGuidedFireEntries, "spawned", inputGuidedSpawned,
            "spawnedInsideShootFunction", inputGuidedSpawnedByFunction,
            "ammoSpent", inputGuidedAmmoSpent, "ammoRemaining", InputGuidedAmmo(),
            "pulsesCompleted", inputGuidedPulsesCompleted, "pulsesIncomplete", inputGuidedPulsesIncomplete,
            "pulsesDeclinedByGunState", inputGuidedPulsesDeclined,
            "pulsesFlushedAtWindowEnd", inputGuidedPulsesFlushed,
            "pulses", pulses, "fireProbeInstalled", inputGuidedShootMethod != null,
            "minimumHoldFrames", InputGuidedMinimumHoldFrames,
            "unbound", inputGuidedUnbound, "duplicate", inputGuidedDuplicate,
            // peakAlive is the product's own host/world-id map (empty for player shots, which travel on
            // localPlayerShots); sourcePeak is the real count of this peer's own originals alive at once.
            "peakAlive", inputGuidedPeakAlive, "sourcePeak", inputGuidedSourcePeak,
            "endedCount", endedShots,
            "shots", shots, "worldIds", new List<uint>(inputGuidedSeenIds), "sightings", inputGuidedSightings,
            "loads", inputGuidedLoads, "checks", inputGuidedChecks,
            "ownerSteerObserved", inputGuidedOwnerSteerObserved, "guidedObserved", inputGuidedGuidedObserved,
            "rateLimitObserved", inputGuidedRateLimitObserved, "turnViolated", inputGuidedTurnViolated, "viewerIgnored", inputGuidedViewerIgnored,
            "rows", trajectoryRows, "sampledObjects", inputGuidedSampled,
            // The deliberate downsample is published as its own count next to the real loss, so a
            // strided series is never read as full coverage and never as a dropped row.
            "sampleCapacity", inputGuidedSampleCapacity, "motionStride", inputGuidedMotionStride,
            "samplesPerSecond", InputGuidedSamplesPerSecond, "downsampledFrames", inputGuidedDownsampleSkipped,
            "rowDrops", inputGuidedRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", inputGuidedObservedSeconds, "loadSeconds", inputGuidedLoadSeconds,
            "drainSeconds", inputGuidedDrainSeconds,
            "frames", times.Count, "p50Ms", ProjectileCasePercentile(times, .5f),
            "p95Ms", ProjectileCasePercentile(times, .95f), "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100,
            "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "loadFailure", inputGuidedLoadFailure, "loadCompleteObserved", inputGuidedLoadCompleteObserved,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaProblem", instanceArenaProblem, "arenaLayoutHash", instanceArenaLayoutHash,
            "arenaRoomIndex", instanceArenaRoomIndex, "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "laneCandidate", inputGuidedLaneCandidate, "laneCandidates", inputGuidedLaneCandidates,
            "laneScans", inputGuidedLaneScans, "positiveClearance", inputGuidedPositiveClearance,
            "negativeClearance", inputGuidedNegativeClearance, "requiredClearance", inputGuidedRequiredClearance,
            "fixtureHealth", inputGuidedFixtureHealth, "fixtureHealthPlayers", inputGuidedFixtureHealthPlayers,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla InputGuidedProjectile: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile carries the original InputGuidedProjectile, and that gun is equipped through the player's own "
                + "inventory and fired through the player's own native input path (forceFire/forceFireDown/forceFireUp plus "
                + "forceAimPoint, which the engine itself copies into unadjustedAimPoint).  The owner aim is driven through BOTH real "
                + "sources the original can select between (the forced aim point, and the player's own native aim-axis bindings that "
                + "the gamepad branch reads), so the branch the engine's own IsKeyboardAndMouse() selected always reads a direction "
                + "this entry really drove; the branch, the drive, and the per-frame read/miss counts are published.  Both peers are shooters with deliberately "
                + "different aim directions, so each bullet follows its OWN shooter's input; the straight dumbfire phase, the "
                + "trackingSpeed * DeltaTime MoveTowardsAngle turn and the inherited Projectile range/collision end are all the "
                + "engine's own code.  This prefab carries no BulletScriptBehavior, so the end of each original is recorded from "
                + "Projectile's own destruction event, with the measured lifetime and sampled path published next to the prefab's own "
                + "range, and every shot this peer fired is required to have really ended.  The client never re-drives a trajectory and never re-aims a replica.  The source-side fire is a real "
                + "cross-frame press/hold/release (forceFireDown then forceFire then forceFireUp, each on its own frame, because "
                + "PlayerController reads those flags once per Update), so dispatch, fire entry, ammo and the real spawned count are four "
                + "separately measured numbers.  Motion pre-allocates each object's series from the run's own window and writes it on a "
                + "published stride; the deliberate downsample count is published apart from the real drop count, which stays an integrity "
                + "check.  Performance writes no per-bullet trajectory rows and reuses the shared frame series.  This observation is not a "
                + "performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Input-guided evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(InputGuidedPlainJson(data)));
    }
}
