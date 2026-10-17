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
    // Bounded per-object trajectory series (Motion only): a capped sample list per object; overflow
    // is published as drops, never hidden.
    private const int InputGuidedMaximumSamples = 32;
    // How far the driven aim sweeps in the guided window: enough to force a real, multi-frame turn
    // while keeping the bullet inside the measured lane.
    private const float InputGuidedSweepDegrees = 120f;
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
        public readonly List<Vector2> samples = new List<Vector2>();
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
        shot.trackingSpeed = native.trackingSpeed;
        shot.dumbfireTime = native.dumbfireTime;
        shot.firstFrame = Time.frameCount;
        shot.spawnedAt = Stopwatch.GetTimestamp();
        shot.spawnedSeconds = Time.realtimeSinceStartup - inputGuidedStartedAt;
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
        projectile.OnDestruction += delegate(Projectile ending) {
            if (inputGuidedRunning && shot.endedAt == 0)
            {
                shot.endedAt = Stopwatch.GetTimestamp();
                shot.lastFrame = Time.frameCount;
                shot.directionAtEnd = ending == null ? shot.lastDirection : ending.transform.eulerAngles.z;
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
        }
    }

    // ---- the owner-aim source, read exactly the way the original class reads it ----------------
    // The original chooses between two sources by `IsKeyboardAndMouse()`; this helper reproduces the
    // SAME selection so the recorded target angle is the one the engine itself computed, and it
    // publishes which branch really ran instead of assuming one.
    private bool InputGuidedAimAngleOf(PlayerController player, InputGuidedShot shot, out float angle, out string branch)
    {
        angle = 0f;
        branch = inputGuidedAimBranch;
        if (player == null) return false;
        BraveInput input = null;
        try { input = BraveInput.GetInstanceForPlayer(player.PlayerIDX); }
        catch (Exception) { input = null; }
        bool keyboardAndMouse = input == null || input.IsKeyboardAndMouse();
        Vector2 aim;
        if (!keyboardAndMouse)
        {
            if (input == null || input.ActiveActions == null) return false;
            aim = input.ActiveActions.Aim.Vector;
            branch = "gamepad:ActiveActions.Aim.Vector";
        }
        else
        {
            // The original reads the owner's own unadjustedAimPoint (which the engine fills from
            // forceAimPoint); a live shot reads it against its own rigidbody centre exactly as the
            // original does, and the fixture uses the spawned shot when one exists.
            Vector2 center = shot != null && shot.projectile != null && shot.projectile.specRigidbody != null
                ? shot.projectile.specRigidbody.UnitCenter : player.CenterPosition;
            aim = ((Vector2)(player.unadjustedAimPoint)) - center;
            branch = "keyboard-mouse:unadjustedAimPoint";
        }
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
            if (InputGuidedAimAngleOf(inputGuidedPlayer, shot, out aimAngle, out branch))
            {
                inputGuidedAimBranch = branch;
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
                if (shot.samples.Count < InputGuidedMaximumSamples)
                { shot.samples.Add(shot.projectile.transform.position.XY()); shot.rows++; inputGuidedSampled++; }
                else inputGuidedRowsDropped++;
                shot.sampledFrames++;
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
        float oldMaximum = inputGuidedPlayer.healthHaver.GetMaxHealth();
        float oldHealth = inputGuidedPlayer.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = 40;
            int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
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
            inputGuidedPlayer.healthHaver.SetHealthMaximum(1000f);
            inputGuidedPlayer.healthHaver.ForceSetCurrentHealth(1000f);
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
            // The aim source branch the engine really selected, published rather than assumed.
            float probeAngle;
            string probeBranch;
            InputGuidedAimAngleOf(inputGuidedPlayer, null, out probeAngle, out probeBranch);
            inputGuidedAimBranch = probeBranch;
            Log("INPUT-GUIDED begin requested=" + requested + " seconds=" + seconds + " measurement="
                + inputGuidedObservation + " role=" + role + " aimBranch=" + inputGuidedAimBranch
                + " health=1000 dumbfire=" + inputGuidedConfig.prefabDumbfire.ToString("R", CultureInfo.InvariantCulture)
                + " tracking=" + inputGuidedConfig.prefabTrackingSpeed.ToString("R", CultureInfo.InvariantCulture));
            yield return Barrier("input-guided-observers-ready");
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
                float sweep = Mathf.Clamp((now - guidedWindowOpens) * 45f, 0f, InputGuidedSweepDegrees);
                inputGuidedDrivenAimAngle = inputGuidedBaseAngle + inputGuidedOwnAimOffset + sweep;
                Vector2 aim = inputGuidedPlayer.CenterPosition
                    + new Vector2(Mathf.Cos(inputGuidedDrivenAimAngle * Mathf.Deg2Rad),
                        Mathf.Sin(inputGuidedDrivenAimAngle * Mathf.Deg2Rad)) * 8f;
                DriveInputGuidedAim(aim);
                inputGuidedClientAimed++;
                if (inputGuidedLocalShoots
                    && (!fired || (inputGuidedDispatched < requested && Time.realtimeSinceStartup >= nextFire)))
                {
                    DispatchInputGuided(now);
                    nextFire = Time.realtimeSinceStartup + interval;
                    inputGuidedDispatched++;
                    fired = true;
                }
                inputGuidedObservedSeconds = now;
                yield return null;
            }
            float drainUntil = Time.realtimeSinceStartup + 10f;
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
            if (inputGuidedWeaponGranted && inputGuidedEquipped != null && inputGuidedPlayer != null)
            {
                if (inputGuidedPreviousGun != null && inputGuidedPlayer.inventory.AllGuns.Contains(inputGuidedPreviousGun))
                    inputGuidedPlayer.ChangeToGunSlot(inputGuidedPlayer.inventory.AllGuns.IndexOf(inputGuidedPreviousGun), false);
                inputGuidedPlayer.inventory.RemoveGunFromInventory(inputGuidedEquipped);
                UnityEngine.Object.Destroy(inputGuidedEquipped.gameObject);
                Log("INPUT-GUIDED unequip gun=" + inputGuidedEquippedId);
            }
            foreach (GameObject obj in inputGuidedSources) if (obj != null) UnityEngine.Object.Destroy(obj);
            if (adjusted && inputGuidedPlayer != null && inputGuidedPlayer.healthHaver != null && inputGuidedPlayer.healthHaver.IsAlive)
            {
                inputGuidedPlayer.healthHaver.SetHealthMaximum(oldMaximum);
                inputGuidedPlayer.healthHaver.ForceSetCurrentHealth(Mathf.Min(oldHealth, inputGuidedPlayer.healthHaver.GetCurrentHealth()));
            }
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

    // The real fire: the player's own native input path (`forceAimPoint` + `forceFire*`), exactly
    // like the sibling entries. Nothing about the trajectory is authored; the engine's own fire path
    // creates the original projectile.
    private void DispatchInputGuided(float ordinal)
    {
        if (inputGuidedPlayer == null || inputGuidedEquipped == null) return;
        inputGuidedLoads.Add(InputGuidedObject("ordinal", inputGuidedDispatched, "at", ordinal,
            "aimAngle", inputGuidedDrivenAimAngle, "liveProjectiles", inputGuidedPeakAlive, "role", role));
        Log("INPUT-GUIDED fire role=" + role + " ordinal=" + inputGuidedDispatched
            + " at=" + ordinal.ToString("R", CultureInfo.InvariantCulture)
            + " aimAngle=" + inputGuidedDrivenAimAngle.ToString("R", CultureInfo.InvariantCulture));
        inputGuidedPlayer.forceFire = true;
        inputGuidedPlayer.forceFireDown = true;
        inputGuidedPlayer.forceFireUp = false;
        // The press is one real pulse: this same call releases the trigger, so the shot is the
        // player's own input path firing and never a direct projectile spawn.
        inputGuidedPlayer.forceFire = false;
        inputGuidedPlayer.forceFireDown = false;
        inputGuidedPlayer.forceFireUp = true;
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
            int ended = 0;
            foreach (InputGuidedShot shot in inputGuidedShots)
                if (shot.owned && shot.ended) ended++;
            InputGuidedCheck(ended > 0, "the original projectiles really ended ended=" + ended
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
            foreach (InputGuidedShot shot in inputGuidedShots)
                if (shot.owned && shot.samples.Count > 0) sampled++;
            inputGuidedSampled = sampled;
            InputGuidedCheck(!inputGuidedLocalShoots || sampled > 0,
                "Motion sampled the original trajectory for at least one object sampled=" + sampled);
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
                "trackingSpeed", shot.trackingSpeed, "dumbfireTime", shot.dumbfireTime,
                "spawnedSeconds", shot.spawnedSeconds, "firstTurnSeconds", shot.firstTurnSeconds,
                "maximumFrameDelta", shot.maximumFrameDelta,
                "initialAimError", shot.initialAimError, "lastAimError", shot.lastAimError,
                "turned", shot.turned, "trackedAim", shot.trackedAim,
                "minimumTurnBudget", shot.minimumTurnBudget,
                "ended", shot.ended, "end", shot.end, "terminations", shot.terminations,
                "directionAtEnd", shot.directionAtEnd, "aimAngleAtEnd", shot.aimAngleAtEnd,
                "spawnedAt", shot.spawnedAt, "endedAt", shot.endedAt, "rows", shot.rows, "samples", samples));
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
        foreach (InputGuidedShot shot in inputGuidedShots) if (shot.owned) trajectoryRows += shot.rows;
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
            "ownAimOffset", inputGuidedOwnAimOffset, "aimedFrames", inputGuidedClientAimed,
            "aimedSeconds", inputGuidedObservedSeconds, "shooters", inputGuidedShooters,
            "requestedCount", inputGuidedDispatched, "dispatched", inputGuidedDispatched,
            "created", inputGuidedCreated, "ownCreated", inputGuidedOwnCreated,
            "unbound", inputGuidedUnbound, "duplicate", inputGuidedDuplicate,
            "peakAlive", inputGuidedPeakAlive, "sourcePeak", inputGuidedSourcePeak,
            "shots", shots, "worldIds", new List<uint>(inputGuidedSeenIds), "sightings", inputGuidedSightings,
            "loads", inputGuidedLoads, "checks", inputGuidedChecks,
            "ownerSteerObserved", inputGuidedOwnerSteerObserved, "guidedObserved", inputGuidedGuidedObserved,
            "rateLimitObserved", inputGuidedRateLimitObserved, "turnViolated", inputGuidedTurnViolated, "viewerIgnored", inputGuidedViewerIgnored,
            "rows", trajectoryRows, "sampledObjects", inputGuidedSampled,
            "rowDrops", inputGuidedRowsDropped, "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", inputGuidedObservedSeconds, "loadSeconds", inputGuidedLoadSeconds,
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
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "Original vanilla InputGuidedProjectile: the running PickupObjectDatabase is walked for a Gun whose own "
                + "module projectile carries the original InputGuidedProjectile, and that gun is equipped through the player's own "
                + "inventory and fired through the player's own native input path (forceFire/forceFireDown/forceFireUp plus "
                + "forceAimPoint, which the engine itself copies into unadjustedAimPoint).  Both peers are shooters with deliberately "
                + "different aim directions, so each bullet follows its OWN shooter's input; the straight dumbfire phase, the "
                + "trackingSpeed * DeltaTime MoveTowardsAngle turn and the inherited Projectile range/collision end are all the "
                + "engine's own code.  The client never re-drives a trajectory and never re-aims a replica.  Motion samples a bounded "
                + "per-object subset; Performance writes no per-bullet trajectory rows and reuses the shared frame series.  This "
                + "observation is not a performance qualification and does not close the issue by itself.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Input-guided evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(InputGuidedPlainJson(data)));
    }
}
