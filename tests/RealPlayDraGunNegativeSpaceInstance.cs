// #64/#65: the original DraGunNegativeSpace1 script (a ScriptLite) — the safe-circle bullet wall.
// Contract: docs/current/purple-wizard-driver-contract-20261017.md sections 2..9, with the source
// script, the per-ticket acceptance points and the bank key substituted.
//
// What this driver may do, and what it may not:
//   * every bullet is produced by the real DraGunNegativeSpace1 running on a real AIBulletBank. The
//     probe never constructs a WiggleBullet, never calls Fire and never writes a bullet's position.
//   * the original's platform draw is random. The probe fixes the global RNG before the source's
//     first Update so the draw is a known one, but it never edits, reorders or re-weights the
//     sequence, and it publishes the draw it really got.
//   * every expected value used for scoring is a read-only re-implementation of a formula in
//     decompiled/DraGunNegativeSpace1.cs, scored against the live object's own private fields. A
//     mismatch is a product finding; the mirror is never allowed to place or move anything.
//   * where a ticket claim cannot occur inside the frozen arena, it is published as an uncovered
//     item with the arithmetic that shows why, and is never answered by a cropped wall or a proxy.
using System;
using System.Collections;
using System.Collections.Generic;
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
    private const string NegativeSpaceWiggleInstanceId = "dragun-negative-wiggle";
    private const string NegativeSpacePatternInstanceId = "dragun-negative-space-pattern";

    // The original's own constants, read from decompiled/DraGunNegativeSpace1.cs
    // (SHA256 2C3E6B6122B480540285B4794BDBAE4A8C7FA02D8C295D049B9FB62B8FE278F9).
    private const int NegativeSpaceNumPlatforms = 10;
    private const int NegativeSpaceNumBullets = 19;
    private const int NegativeSpaceRowDelay = 16;
    private const float NegativeSpaceHalfRoomWidth = 17f;
    private const float NegativeSpaceVerticalGap = 1.6f;
    private const float NegativeSpaceSpawnHeight = 18f;
    private const float NegativeSpacePlatformRadius = 4f;
    private const int NegativeSpaceLifetimeTicks = 360;
    // Wait(120) after the Wait(16) the last row already returned: the root's own end lands 136 ticks
    // after the last row began firing.
    private const int NegativeSpaceRootTailTicks = 136;
    private const string NegativeSpaceBankKey = "default_novfx";
    // Every row is fired at Offset(x, 18): the row's own height only chooses platform circles and
    // never moves a bullet. Rows fire while rowHeight < lastCenterHeight, so the wall's row count is
    // the draw's own outcome and is never a hard-coded total.
    private const float NegativeSpaceRoundSeconds = 34f;
    private const int NegativeSpaceMaximumSeeds = 4;
    // A wall is ~800 bullets, so per-tick phase rows are published for a bounded, named subset of
    // real ids of each class; every other bullet keeps its identity, geometry and termination. The
    // bound is published so the wrapper can see exactly how much of the wall carries per-tick evidence.
    private const int NegativeSpaceMotionShotBudget = 24;
    private const int NegativeSpaceMotionRowLimit = 400;
    private const int NegativeSpaceRemoteMaximumIds = 256;
    private const int NegativeSpaceRemoteMaximumSamples = 2400;
    private const int NegativeSpaceInFireCaptureLimit = 3;
    private const float NegativeSpaceInFireCaptureSpacing = 12f;

    private bool NegativeSpaceMode
    {
        get
        {
            return projectileInstanceId == NegativeSpaceWiggleInstanceId
                || projectileInstanceId == NegativeSpacePatternInstanceId;
        }
    }

    // The per-ticket split. Each ticket selects its own verdict from its own instance id and never
    // reads the other's result.
    private string NegativeSpaceBranch
    {
        get
        {
            if (projectileInstanceId == NegativeSpaceWiggleInstanceId) return "wiggle";
            if (projectileInstanceId == NegativeSpacePatternInstanceId) return "pattern";
            return null;
        }
    }

    private string NegativeSpaceRoleName
    {
        get { return NegativeSpaceBranch ?? "requested-observation"; }
    }

    private sealed class NegativeSpaceShot
    {
        public Bullet bullet;
        public Projectile projectile;
        public NegativeSpaceRun run;
        public int ordinal, row, sampledTicks, samples, endTick = -1;
        public uint worldId;
        // Kind is the script's own decision: m_suppressOffset true means the original moved this
        // bullet onto a safe-circle/row intersection and never wiggles it again.
        public string kind;
        public bool suppressOffset, sampled, scriptVanish;
        public string bankKey, prefab, sprite, material, components, termination, nativeTermination;
        public int spriteId;
        public float direction, speed, damage, width, height;
        public bool rendererEnabled, hitsPlayer, collidesWithTiles;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public Vector2 origin;
        public float rowX, rowHeight;
        public int spawnTick = -1;
        // Private per-bullet random draws, read from the live bullet after its Start() has run.
        public float xMagnitude = float.NaN, xPeriod = float.NaN, yMagnitude = float.NaN, yPeriod = float.NaN;
        public List<NegativeSpaceSample> motion = new List<NegativeSpaceSample>();
    }

    private sealed class NegativeSpaceSample
    {
        public int tick;
        public float x, y, direction, speed;
        // The original's ManualControl centre at this tick, the offset the script itself added, the
        // same offset recomputed from the original's own smoothstep formula using this bullet's own
        // private draws, and the distance to the nearest drawn safe-circle centre.
        public float trueX, trueY, offsetX, offsetY, predictedOffsetX, predictedOffsetY, centreError;
        public float platformDistance;
        public bool insidePlatform;
    }

    private sealed class NegativeSpaceRun
    {
        public int seed, round;
        public float sourceX, sourceY;
        public int rowsFired, rowStartTick = int.MinValue, lastRowTick = -1, rootEndTick = -1;
        public bool rootEnded;
        public float lastCenterHeight, lastScriptRowHeight;
        public string scriptRowMismatch;
        public List<Dictionary<string, object>> platforms = new List<Dictionary<string, object>>();
        public List<NegativeSpaceShot> shots = new List<NegativeSpaceShot>();
    }

    private readonly Dictionary<Bullet, NegativeSpaceShot> negativeSpaceShots = new Dictionary<Bullet, NegativeSpaceShot>();
    private readonly Dictionary<Transform, NegativeSpaceRun> negativeSpaceSources = new Dictionary<Transform, NegativeSpaceRun>();
    private readonly List<NegativeSpaceRun> negativeSpaceRuns = new List<NegativeSpaceRun>();
    private readonly List<GameObject> negativeSpaceSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> negativeSpaceChecks = new List<Dictionary<string, object>>();
    private readonly List<string> negativeSpaceBankScan = new List<string>();
    // Set while the root script's own DoTick is on the stack, so the Fires it performs inside its
    // Update are attributed to that root. Bullet.Fire only copies RootTransform when the firer is a
    // Script, and ScriptLite is a BulletLite, so a child bullet carries no RootTransform at all and
    // cannot be bound to its round any other way.
    private Bullet negativeSpaceTickRoot;
    private NegativeSpaceRun negativeSpaceTickRun;
    private AIActor negativeSpaceActor;
    private AIActor negativeSpacePrefabToSpawn;
    private AIBulletBank negativeSpaceBank;
    private string negativeSpaceMatchedEntry, negativeSpaceHarnessReason;
    private int negativeSpaceBankMatches, negativeSpaceBankScanned, negativeSpaceBankNoHealth;
    private int negativeSpaceBankNoDraGun, negativeSpaceBudgetSkipped;
    private bool negativeSpaceRunning, negativeSpaceMotion, negativeSpaceValidated, negativeSpacePassed, negativeSpaceHarnessFailed;
    private bool negativeSpaceUncovered;
    private readonly List<string> negativeSpaceUncoveredItems = new List<string>();
    private int negativeSpaceUnbound, negativeSpaceDuplicates, negativeSpaceSeedsTried;
    private float negativeSpaceStarted, negativeSpaceObservedSeconds;
    private int negativeSpaceRowHeightMismatch;
    private float negativeSpaceLongestLifetime;
    private int negativeSpaceFullLifetimeShots;

    private readonly Dictionary<string, List<Dictionary<string, object>>> negativeSpaceGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> negativeSpaceUnobserved = new List<string>();
    private readonly List<string> negativeSpaceGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> negativeSpaceRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> negativeSpaceHostIds = new List<uint>();
    private int negativeSpaceRemoteReceived, negativeSpaceRemoteMissingProjectile, negativeSpaceRemoteMissingSprite;
    private int negativeSpaceRemoteRendererDisabled, negativeSpaceRemoteOnScreen, negativeSpaceRemoteSampled;
    private int negativeSpaceRemoteRowsDropped;
    private int negativeSpaceNonFiniteMeasurements;
    private int negativeSpaceWindowFrames, negativeSpaceWindowBulletFrames, negativeSpaceWindowPeakBullets;
    private bool negativeSpaceVolleyCoveredWindow;
    private readonly List<Dictionary<string, object>> negativeSpaceInFireCaptures = new List<Dictionary<string, object>>();
    private float negativeSpaceNextCaptureAt;
    private bool negativeSpaceSawRoomCameraCertificate, negativeSpaceCaptureRequested;
    private int negativeSpaceCameraFixtureFrames, negativeSpaceCameraNativeFrames, negativeSpaceCaptureFailed;

    private string negativeSpaceGroup = "objectExists";

    private static readonly FieldInfo NegativeSpaceSuppressField =
        AccessTools.Field(typeof(DraGunNegativeSpace1.WiggleBullet), "m_suppressOffset");
    private static readonly FieldInfo NegativeSpaceXMagnitudeField =
        AccessTools.Field(typeof(DraGunNegativeSpace1.WiggleBullet), "m_xMagnitude");
    private static readonly FieldInfo NegativeSpaceXPeriodField =
        AccessTools.Field(typeof(DraGunNegativeSpace1.WiggleBullet), "m_xPeriod");
    private static readonly FieldInfo NegativeSpaceYMagnitudeField =
        AccessTools.Field(typeof(DraGunNegativeSpace1.WiggleBullet), "m_yMagnitude");
    private static readonly FieldInfo NegativeSpaceYPeriodField =
        AccessTools.Field(typeof(DraGunNegativeSpace1.WiggleBullet), "m_yPeriod");
    private static readonly FieldInfo NegativeSpacePlatformCenterField =
        AccessTools.Field(typeof(DraGunNegativeSpace1), "m_platformCenters");
    private static readonly FieldInfo NegativeSpaceLastCenterHeightField =
        AccessTools.Field(typeof(DraGunNegativeSpace1), "m_lastCenterHeight");
    private static readonly FieldInfo NegativeSpaceRowHeightField =
        AccessTools.Field(typeof(DraGunNegativeSpace1), "m_rowHeight");

    private void InstallNegativeSpaceDiagnostics(Harmony observation)
    {
        if (!NegativeSpaceMode) return;
        // The root's own DoTick is the only place that knows which round a Fire belongs to, so the
        // attribution window is opened here and closed in the postfix.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "NegativeSpaceBeforeTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "NegativeSpaceAfterTick"));
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so a scripted end and a
        // range/collision end both arrive here. Both are recorded, with the native DestroyType.
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "NegativeSpaceBeforeTermination"));
    }

    public static void NegativeSpaceBeforeTick(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.negativeSpaceRunning || __instance == null) return;
        if (__instance.GetType() != typeof(DraGunNegativeSpace1)) return;
        NegativeSpaceRun run = null;
        if (__instance.RootTransform != null)
            probe.negativeSpaceSources.TryGetValue(__instance.RootTransform, out run);
        if (run == null) return;
        probe.negativeSpaceTickRoot = __instance;
        probe.negativeSpaceTickRun = run;
    }

    public static void NegativeSpaceAfterTick(Bullet __instance)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.negativeSpaceRunning || __instance == null) return;
        NegativeSpaceShot shot;
        if (probe.negativeSpaceShots.TryGetValue(__instance, out shot))
        {
            if (!__instance.Destroyed)
            {
                probe.RefreshNegativeSpaceId(shot);
                probe.SampleNegativeSpaceShot(shot, __instance);
            }
            return;
        }
        if (!ReferenceEquals(probe.negativeSpaceTickRoot, __instance)) return;
        NegativeSpaceRun run = probe.negativeSpaceTickRun;
        probe.negativeSpaceTickRoot = null;
        probe.negativeSpaceTickRun = null;
        if (run == null) return;
        // DoTick executes the tasks first and increments Tick afterwards, so the logical tick this
        // update belonged to is Tick - 1. The row ticks, the script's own row counter and the root's
        // end are all recorded on that one clock so nothing is compared across two of them.
        int logical = __instance.Tick - 1;
        if (NegativeSpaceRowHeightField != null)
        {
            float rowHeight = (float)NegativeSpaceRowHeightField.GetValue(__instance);
            run.lastScriptRowHeight = rowHeight;
            int fromScript = Mathf.RoundToInt(rowHeight / NegativeSpaceVerticalGap);
            // The script's own counter must equal what the Fires actually produced. A mismatch means
            // a fired row carried no attributable bullet, so the wall was not fully observed.
            if (fromScript != run.rowsFired)
            {
                probe.negativeSpaceRowHeightMismatch++;
                if (run.scriptRowMismatch == null)
                    run.scriptRowMismatch = fromScript + " rows by the script's own m_rowHeight vs "
                        + run.rowsFired + " observed, at logical tick " + logical;
            }
        }
        if (__instance.IsEnded && !run.rootEnded)
        {
            run.rootEnded = true;
            run.rootEndTick = logical;
        }
    }

    public static void NegativeSpaceBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance == null || __instance == null || __instance.bullet == null) return;
        instance.RecordNegativeSpaceTermination(__instance.bullet, destroyType);
    }

    private void RecordNegativeSpaceTermination(Bullet bullet, Bullet.DestroyType destroyType)
    {
        if (!negativeSpaceRunning || bullet == null) return;
        NegativeSpaceShot shot;
        if (!negativeSpaceShots.TryGetValue(bullet, out shot)) return;
        RefreshNegativeSpaceId(shot);
        shot.nativeTermination = destroyType.ToString();
        if (shot.termination == null) shot.termination = "native:" + destroyType;
        if (shot.endTick < 0)
        {
            shot.endTick = bullet.Tick;
            // WiggleBullet.Update returns Wait(1) for every tick below 360, so a bullet that reached
            // tick 360 can only have ended through the script's own Vanish().
            if (bullet.Tick >= NegativeSpaceLifetimeTicks) shot.scriptVanish = true;
        }
    }

    // The original fires a whole row inside one Update, so every bullet of a row is created during
    // that root's DoTick. A new root tick is a new row; the shot's own Tick is still 0 here because
    // BulletSpawnedHandler runs before Bullet.Initialize.
    private void OnNegativeSpaceSpawned(Bullet bullet, Projectile projectile)
    {
        if (!negativeSpaceRunning || bullet == null || projectile == null) return;
        if (negativeSpaceShots.ContainsKey(bullet)) { negativeSpaceDuplicates++; return; }
        if (bullet.GetType() != typeof(DraGunNegativeSpace1.WiggleBullet)) { negativeSpaceUnbound++; return; }
        NegativeSpaceRun run = negativeSpaceTickRun;
        if (run == null || negativeSpaceTickRoot == null) { negativeSpaceUnbound++; return; }
        int rootTick = negativeSpaceTickRoot.Tick;
        if (rootTick != run.rowStartTick)
        {
            run.rowStartTick = rootTick;
            run.rowsFired++;
            run.lastRowTick = rootTick;
        }
        bool suppress = false;
        if (NegativeSpaceSuppressField != null) suppress = (bool)NegativeSpaceSuppressField.GetValue(bullet);
        float rowHeight = 0f;
        if (NegativeSpaceRowHeightField != null)
            rowHeight = (float)NegativeSpaceRowHeightField.GetValue(negativeSpaceTickRoot);
        AIBulletBank.Entry bankEntry = negativeSpaceBank == null ? null : negativeSpaceBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        NegativeSpaceShot shot = new NegativeSpaceShot
        {
            bullet = bullet,
            projectile = projectile,
            run = run,
            kind = suppress ? "boundary" : "wiggle",
            suppressOffset = suppress,
            ordinal = run.shots.Count,
            row = run.rowsFired - 1,
            spawnTick = rootTick,
            rowHeight = rowHeight,
            bankKey = bullet.BankName,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            hitsPlayer = projectile.collidesWithPlayer,
            collidesWithTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            // The original passes SubdivideRange(-17, 17, 19, i) as the i-th row slot, and its loop is
            // ordered with Fire synchronous, so the i-th bullet of a row is the i-th we see here.
            rowX = SubdivideRangeMirror(-NegativeSpaceHalfRoomWidth, NegativeSpaceHalfRoomWidth,
                NegativeSpaceNumBullets, run.shots.Count % NegativeSpaceNumBullets)
        };
        // Per-tick phase rows are published for the first N bullets of each class, and the bound is
        // published with them. Every other bullet keeps its identity, geometry and termination.
        if (negativeSpaceMotion)
        {
            int already = 0;
            foreach (NegativeSpaceShot other in run.shots)
                if (other.sampled && other.suppressOffset == suppress) already++;
            if (already < NegativeSpaceMotionShotBudget) shot.sampled = true;
            else negativeSpaceBudgetSkipped++;
        }
        run.shots.Add(shot);
        negativeSpaceShots.Add(bullet, shot);
        Log("NEGATIVE-SPACE spawn row=" + shot.row + " ordinal=" + shot.ordinal + " kind=" + shot.kind
            + " bank=" + shot.bankKey + " type=" + bullet.GetType().FullName + " prefab=" + shot.prefab
            + " size=" + shot.width + "x" + shot.height + " damage=" + shot.damage
            + " player=" + shot.hitsPlayer + " tiles=" + shot.collidesWithTiles
            + " origin=" + shot.origin.x + "," + shot.origin.y + " rowHeight=" + shot.rowHeight);
    }

    private void RefreshNegativeSpaceId(NegativeSpaceShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        if (ids != null && ids.TryGetValue(shot.projectile, out id)) shot.worldId = id;
    }

    // The original's SubdivideRange, re-implemented read-only for the row-slot coordinate
    // (Bullet.cs:498: Mathf.Lerp(start, end, i / (numDivisions - 1))). It is compared against a real
    // spawn position and never used to place anything.
    private static float SubdivideRangeMirror(float startValue, float endValue, int numDivisions, int i)
    {
        return Mathf.Lerp(startValue, endValue, (float)i / (float)(numDivisions - 1));
    }

    // The original's own smoothstep offset for one axis, re-implemented read-only from
    // WiggleBullet.Update. `tick` is the tick the script itself used when it computed the offset.
    private static float NegativeSpacePredictedOffset(float tick, float period, float magnitude)
    {
        float t = 0.5f + tick / 60f * period;
        t = Mathf.Repeat(t, 2f);
        float value = 1f - Mathf.Abs(t - 1f);
        value = Mathf.Clamp01(value);
        value = -2f * value * value * value + 3f * value * value;
        return magnitude * value + (0f - magnitude) * (1f - value);
    }

    private void SampleNegativeSpaceShot(NegativeSpaceShot shot, Bullet bullet)
    {
        if (!negativeSpaceMotion || !shot.sampled) return;
        int tick = bullet.Tick;
        if (tick < 1 || tick <= shot.sampledTicks) return;
        if (shot.motion.Count >= NegativeSpaceMotionRowLimit) { negativeSpaceBudgetSkipped++; return; }
        // The private draws are read from the live bullet after its Start() has run, so the mirror
        // scores against the values this bullet really drew rather than a nominal range.
        if (float.IsNaN(shot.xMagnitude) && NegativeSpaceXMagnitudeField != null)
        {
            shot.xMagnitude = (float)NegativeSpaceXMagnitudeField.GetValue(bullet);
            shot.xPeriod = (float)NegativeSpaceXPeriodField.GetValue(bullet);
            shot.yMagnitude = (float)NegativeSpaceYMagnitudeField.GetValue(bullet);
            shot.yPeriod = (float)NegativeSpaceYPeriodField.GetValue(bullet);
        }
        NegativeSpaceSample sample = new NegativeSpaceSample();
        sample.tick = tick;
        sample.x = bullet.Position.x;
        sample.y = bullet.Position.y;
        sample.direction = bullet.Direction;
        sample.speed = bullet.Speed;
        // Start() sets m_truePosition = Position and m_delta = DegreesToVector(Direction, Speed/60),
        // and every Update adds m_delta once. Tick increments after the tasks, so after the update
        // that ran at Tick N the centre is spawn + delta * (N+1) while the offset was computed with
        // the script's own Tick == N. Both are read from that same clock, which is what makes this
        // pair straddle the event the ticket names instead of the one before it.
        float deltaX = Mathf.Cos(shot.direction * Mathf.PI / 180f) * (shot.speed / 60f);
        float deltaY = Mathf.Sin(shot.direction * Mathf.PI / 180f) * (shot.speed / 60f);
        sample.trueX = shot.origin.x + deltaX * tick;
        sample.trueY = shot.origin.y + deltaY * tick;
        sample.offsetX = sample.x - sample.trueX;
        sample.offsetY = sample.y - sample.trueY;
        sample.centreError = Vector2.Distance(new Vector2(sample.trueX, sample.trueY), new Vector2(sample.x, sample.y));
        if (!float.IsNaN(shot.xMagnitude))
        {
            sample.predictedOffsetX = shot.suppressOffset ? 0f
                : NegativeSpacePredictedOffset(tick - 1, shot.xPeriod, shot.xMagnitude);
            sample.predictedOffsetY = shot.suppressOffset ? 0f
                : NegativeSpacePredictedOffset(tick - 1, shot.yPeriod, shot.yMagnitude);
        }
        if (shot.run != null)
        {
            float best = float.NaN;
            for (int i = 0; i < shot.run.platforms.Count; i++)
            {
                float px = (float)shot.run.platforms[i]["x"], py = (float)shot.run.platforms[i]["y"];
                float distance = Vector2.Distance(new Vector2(px, py), new Vector2(sample.trueX, sample.trueY));
                if (float.IsNaN(best) || distance < best) best = distance;
            }
            sample.platformDistance = best;
            sample.insidePlatform = !float.IsNaN(best) && best < NegativeSpacePlatformRadius;
        }
        shot.motion.Add(sample);
        shot.samples++;
        shot.sampledTicks = tick;
    }

    private void NegativeSpaceCheck(bool passed, string name)
    {
        negativeSpaceChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!negativeSpaceGroups.TryGetValue(negativeSpaceGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            negativeSpaceGroups.Add(negativeSpaceGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("NEGATIVE-SPACE-CHECK " + passed + " " + name);
    }

    private void NegativeSpaceHarnessFailure(string reason)
    {
        negativeSpaceHarnessFailed = true;
        if (negativeSpaceHarnessReason == null) negativeSpaceHarnessReason = reason;
        Log("NEGATIVE-SPACE-HARNESS-FAILURE " + reason);
    }

    private void NegativeSpaceUncovered(string name, string why)
    {
        negativeSpaceUncovered = true;
        negativeSpaceUncoveredItems.Add(name + " -- " + why);
        Log("NEGATIVE-SPACE-UNCOVERED " + name + " (" + why + ")");
    }

    private void NegativeSpaceUnobserved(string group, string name, string why)
    {
        negativeSpaceUnobserved.Add(group + ": " + name + " -- " + why);
        Log("NEGATIVE-SPACE-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void NegativeSpaceGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!negativeSpaceGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            negativeSpaceGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        negativeSpaceChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("NEGATIVE-SPACE-GROUP-" + group + " " + passed + " " + name);
    }

    private bool NegativeSpaceFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        negativeSpaceNonFiniteMeasurements++;
        return false;
    }

    private Camera NegativeSpaceCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool NegativeSpaceOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private static void NegativeSpaceCameraGeometry(Camera camera, out float size, out float aspect, out Vector3 position)
    {
        size = camera == null ? 0f : camera.orthographicSize;
        aspect = camera == null ? 0f : camera.aspect;
        position = camera == null ? Vector3.zero : camera.transform.position;
    }

    private void ObserveNegativeSpaceFrame()
    {
        if (!negativeSpaceRunning) return;
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            negativeSpaceWindowFrames++;
            negativeSpaceWindowPeakBullets = Math.Max(negativeSpaceWindowPeakBullets, alive);
            if (alive > 0) negativeSpaceWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            negativeSpaceSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) negativeSpaceCameraFixtureFrames++;
            else negativeSpaceCameraNativeFrames++;
        }
        Camera camera = NegativeSpaceCamera();
        float size, aspect;
        Vector3 position;
        NegativeSpaceCameraGeometry(camera, out size, out aspect, out position);
        foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
        {
            if (shot.projectile == null || shot.endTick >= 0) continue;
            shot.screenSamples++;
            if (!shot.cameraSampled)
            {
                shot.cameraSampled = true;
                shot.cameraAvailable = camera != null;
                shot.cameraOrthographicSize = size;
                shot.cameraAspect = aspect;
                shot.cameraPosition = position;
            }
            if (NegativeSpaceOnScreen(camera, shot.projectile.transform.position))
            {
                shot.onScreenSamples++;
                if (shot.firstOnScreenTick < 0) shot.firstOnScreenTick = shot.bullet == null ? 0 : shot.bullet.Tick;
                shot.lastOnScreenTick = shot.bullet == null ? 0 : shot.bullet.Tick;
            }
        }
        if (role == "B") ObserveNegativeSpaceReplicas(camera);
    }

    private void ObserveNegativeSpaceReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in negativeSpaceRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    if (negativeSpaceRemoteRows.Count >= NegativeSpaceRemoteMaximumIds) { negativeSpaceRemoteRowsDropped++; continue; }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    negativeSpaceRemoteRows.Add(row);
                    negativeSpaceRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    negativeSpaceRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    negativeSpaceRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) negativeSpaceRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                negativeSpaceRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                if (positions.Count < NegativeSpaceRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", NegativeSpaceOnScreen(camera, world)));
                else negativeSpaceRemoteRowsDropped++;
                if (NegativeSpaceOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    negativeSpaceRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("NEGATIVE-SPACE replica observation error=" + error); }
    }

    private bool NegativeSpaceCaptureDue()
    {
        if (!negativeSpaceRunning || negativeSpaceInFireCaptures.Count >= NegativeSpaceInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < negativeSpaceNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureNegativeSpaceInFire(string volleyTag)
    {
        if (!negativeSpaceRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = NegativeSpaceAliveIds();
        string name = "dragun-negative-space-fire-" + role + "-" + volleyTag + "-"
            + (negativeSpaceInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        negativeSpaceNextCaptureAt = Time.realtimeSinceStartup + NegativeSpaceInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { negativeSpaceCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        negativeSpaceInFireCaptures.Add(row);
        negativeSpaceCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("NEGATIVE-SPACE capture error=" + error); negativeSpaceCaptureFailed++; yield break; }
        Log("NEGATIVE-SPACE-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
        float until = Time.realtimeSinceStartup + 10f;
        long last = -1;
        while (Time.realtimeSinceStartup < until)
        {
            long bytes = -1;
            try { if (File.Exists(path)) bytes = new FileInfo(path).Length; }
            catch (Exception) { }
            if (bytes > 0 && bytes == last) break;
            last = bytes;
            yield return null;
        }
        long landed = -1;
        try { if (File.Exists(path)) landed = new FileInfo(path).Length; }
        catch (Exception) { }
        row["bytes"] = landed;
        row["landed"] = landed > 0;
        if (landed > 0)
        {
            try { row["sha256"] = NegativeSpaceFileHash(path); }
            catch (Exception) { }
        }
        else negativeSpaceCaptureFailed++;
        Log("NEGATIVE-SPACE-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string NegativeSpaceFileHash(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            System.Text.StringBuilder text = new System.Text.StringBuilder(digest.Length * 2);
            foreach (byte value in digest) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }

    private List<uint> NegativeSpaceAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
                if (shot.worldId != 0 && shot.endTick < 0 && !ids.Contains(shot.worldId)) ids.Add(shot.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in negativeSpaceRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // Bank discovery. DraGunNegativeSpace1 has zero referencers in decompiled/ and its bank key
    // "default_novfx" is shared by many unrelated scripts, so the key alone cannot identify the actor
    // this ticket is about. The bearer is found by its own identity: an EnemyDatabase prefab carrying
    // the DraGun boss controllers whose real bank exposes default_novfx with a non-null BulletObject
    // and a health haver (the original dereferences BulletManager.healthHaver before it fires). No
    // GUID is guessed and the bank key is never used as the prefab's name.
    private bool DiscoverNegativeSpaceBank(out string problem)
    {
        problem = null;
        negativeSpaceBankScan.Clear();
        negativeSpacePrefabToSpawn = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            scanned++;
            if (prefab == null || prefab.bulletBank == null) continue;
            if (prefab.healthHaver == null) { negativeSpaceBankNoHealth++; continue; }
            if (prefab.GetComponent<DraGunController>() == null && prefab.GetComponent<DraGunHeadController>() == null)
            { negativeSpaceBankNoDraGun++; continue; }
            if (!NegativeSpaceHasBankKey(prefab.bulletBank, NegativeSpaceBankKey)) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        negativeSpaceBankScanned = scanned;
        negativeSpaceBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carrying the DraGun controllers exposes a "
                + NegativeSpaceBankKey + " bullet with a health haver.";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            negativeSpaceBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        negativeSpaceMatchedEntry = candidates[0].Key;
        negativeSpacePrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool NegativeSpaceHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // One round = one complete original wall. The seed is fixed before the source's first Update, so
    // the script's own platform draw consumes a known stream; the sequence itself is never edited,
    // cropped or re-weighted, and the wall is never shortened.
    private IEnumerator NegativeSpaceRound(int round, int seed)
    {
        NegativeSpaceRun run = new NegativeSpaceRun { round = round, seed = seed };
        negativeSpaceRuns.Add(run);
        GameObject obj = new GameObject("etgm-negative-space-source-" + round);
        negativeSpaceSourceObjects.Add(obj);
        // The original always fires at Offset(x, 18) relative to its own source, and that is where the
        // wall's height comes from. The source is staged so that line lands inside the frozen arena:
        // placement only, with the script's constants, wall, collision and VFX left intact.
        RoomHandler room = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        Vector2 centre = room.area.UnitCenter;
        obj.transform.position = new Vector3(centre.x, centre.y + 9f - NegativeSpaceSpawnHeight, 0f);
        run.sourceX = obj.transform.position.x;
        run.sourceY = obj.transform.position.y;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = negativeSpaceBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(DraGunNegativeSpace1).AssemblyQualifiedName
        };
        negativeSpaceSources[obj.transform] = run;
        UnityEngine.Random.InitState(seed);
        source.Initialize();
        yield return Wait("NegativeSpace platforms drawn", delegate {
            return NegativeSpaceCapturePlatforms(source, run);
        }, 4f);
        float until = Time.realtimeSinceStartup + NegativeSpaceRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            if (run.rootEnded) break;
            if (NegativeSpaceCaptureDue())
            {
                yield return StartCoroutine(CaptureNegativeSpaceInFire("round"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            yield return null;
        }
        negativeSpaceSeedsTried = round + 1;
        Log("NEGATIVE-SPACE round=" + round + " seed=" + seed + " platforms=" + run.platforms.Count
            + " rows=" + run.rowsFired + " lastCenterHeight=" + run.lastCenterHeight
            + " rootEndTick=" + run.rootEndTick + " shots=" + run.shots.Count
            + " branch=" + NegativeSpaceBranch);
    }

    // Reads the ten centres the original really drew, plus the height its own loop terminates against.
    // m_platformCenters and m_lastCenterHeight are that script's own fields, so the wall's row count
    // is the draw's decision and never a hard-coded total.
    private bool NegativeSpaceCapturePlatforms(BulletScriptSource source, NegativeSpaceRun run)
    {
        if (run.platforms.Count > 0) return true;
        if (source == null || source.RootBullet == null) return false;
        Bullet root = source.RootBullet;
        if (root.GetType() != typeof(DraGunNegativeSpace1)) return false;
        List<Vector2> centers = NegativeSpacePlatformCenterField == null ? null
            : NegativeSpacePlatformCenterField.GetValue(root) as List<Vector2>;
        if (centers == null || centers.Count == 0) return false;
        for (int i = 0; i < centers.Count; i++)
            run.platforms.Add(ChancebulonObject("ordinal", i, "x", centers[i].x, "y", centers[i].y));
        object last = NegativeSpaceLastCenterHeightField == null ? null
            : NegativeSpaceLastCenterHeightField.GetValue(root);
        run.lastCenterHeight = last == null ? 0f : (float)last;
        return true;
    }

    // The original's own suppression decision and moved X, re-implemented read-only from Update():
    // `a` is the row slot at the row's own height and stays fixed while the loop walks the ten
    // centres in order, so the LAST centre within the radius wins and supplies the intersection.
    private static void NegativeSpacePredictRow(float sourceX, List<Dictionary<string, object>> platforms,
        float rowHeight, float slotX, out bool suppressed, out float movedWorldX)
    {
        Vector2 a = new Vector2(slotX, rowHeight);
        float x = slotX;
        suppressed = false;
        for (int j = 0; j < platforms.Count; j++)
        {
            Vector2 center = new Vector2((float)platforms[j]["x"], (float)platforms[j]["y"]);
            if (Vector2.Distance(a, center) >= NegativeSpacePlatformRadius) continue;
            Vector2 i1, i2;
            int hits = BraveMathCollege.LineCircleIntersections(center, NegativeSpacePlatformRadius,
                new Vector2(-NegativeSpaceHalfRoomWidth, rowHeight),
                new Vector2(NegativeSpaceHalfRoomWidth, rowHeight), out i1, out i2);
            if (hits == 0) continue;
            x = hits != 1
                ? (Mathf.Abs(slotX - i1.x) < Mathf.Abs(slotX - i2.x) ? i1.x : i2.x)
                : i1.x;
            suppressed = true;
        }
        movedWorldX = sourceX + x;
    }

    private IEnumerator NegativeSpaceChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the DraGun negative-space entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        try
        {
            projectileInstanceIssue = int.Parse(Arg("-etgm-projectile-issue"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
            int requestedWalls = Math.Max(1, int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture));
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            // Motion is the per-tick phase measurement; Performance repeats complete walls for the
            // frame-cost series. The two are distinct entries and this driver answers each honestly.
            negativeSpaceMotion = !String.Equals(Arg("-etgm-projectile-observation"), "Performance",
                StringComparison.OrdinalIgnoreCase);
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "DraGun negative-space fixture arena is not established");
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash")).ToString("X8", CultureInfo.InvariantCulture);
            if (player.healthHaver.PreventAllDamage)
            {
                InstanceFatal(false, "NOT_OBSERVED", "normal damage must remain enabled");
                yield break;
            }
            // #65 is the NON-challenge wall (ActivePlatformRadius 4, not 3.75). ChallengeManager is a
            // process-wide static, so the state the run really had is recorded rather than assumed
            // from the launch arguments.
            bool challenge = ChallengeManager.CHALLENGE_MODE_ACTIVE;
            player.healthHaver.SetHealthMaximum(1000f);
            player.healthHaver.ForceSetCurrentHealth(1000f);
            adjusted = true;
            Vector2 centre = room.area.UnitCenter;
            player.WarpToPoint(centre + new Vector2(role == "A" ? -3f : 3f, -11f), false, true);
            if (!DiscoverNegativeSpaceBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + negativeSpaceBankScanned);
                WriteNegativeSpaceEvidence();
                yield break;
            }
            if (role == "A")
            {
                AIActor actor = AIActor.Spawn(negativeSpacePrefabToSpawn, centre + new Vector2(0f, -9f), room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (actor == null || actor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched DraGun actor/bank could not be spawned");
                    WriteNegativeSpaceEvidence();
                    yield break;
                }
                negativeSpaceActor = actor;
                // Only this fixture's own AI decisions are stopped; the bank, the projectiles, their
                // damage, collision and rendering are untouched.
                if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
                if (actor.aiShooter != null) actor.aiShooter.enabled = false;
                actor.State = AIActor.ActorState.Normal;
                actor.IsGone = false;
                actor.PlayerTarget = player;
                negativeSpaceBank = actor.bulletBank;
                negativeSpaceBank.OnBulletSpawned += OnNegativeSpaceSpawned;
                yield return Wait("DraGun negative-space native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == actor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("negative-space-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(40000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("negative-space-idle");
            BeginProjectileCasePhase(2);
            negativeSpaceRunning = true;
            negativeSpaceStarted = Time.realtimeSinceStartup;
            negativeSpaceGroup = "objectExists";
            NegativeSpaceCheck(!challenge,
                "ChallengeManager.CHALLENGE_MODE_ACTIVE is off, so the original used the normal safe radius 4");
            if (challenge)
                NegativeSpaceUncovered("the normal-difficulty safe radius 4",
                    "ChallengeManager.CHALLENGE_MODE_ACTIVE was true, so the original used 3.75 and this "
                    + "ticket's normal-difficulty geometry was never exercised");
            yield return Barrier("negative-space-observers-ready");
            int walls = 0, seed = 0;
            if (role == "A")
            {
                int wanted = negativeSpaceMotion ? 1 : requestedWalls;
                float until = Time.realtimeSinceStartup + seconds;
                while (walls < wanted && seed < NegativeSpaceMaximumSeeds)
                {
                    if (walls > 0 && Time.realtimeSinceStartup + 12f >= until) break;
                    yield return StartCoroutine(NegativeSpaceRound(seed, 2000003 + seed * 7919));
                    NegativeSpaceRun run = negativeSpaceRuns[negativeSpaceRuns.Count - 1];
                    if (run.rowsFired > 0) walls++;
                    else Log("NEGATIVE-SPACE seed=" + seed + " fired no row; next seed");
                    seed++;
                }
                if (walls < wanted)
                    NegativeSpaceHarnessFailure("only " + walls + " of " + wanted
                        + " requested complete walls fired any row across " + seed + " seeds");
            }
            float window = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < window)
            {
                if (NegativeSpaceCaptureDue())
                {
                    yield return StartCoroutine(CaptureNegativeSpaceInFire("tail"));
                    continue;
                }
                yield return null;
            }
            negativeSpaceObservedSeconds = Time.realtimeSinceStartup - negativeSpaceStarted;
            negativeSpaceVolleyCoveredWindow = negativeSpaceWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateNegativeSpace();
            WriteNegativeSpaceEvidence();
            yield return Barrier("negative-space-evidence");
            if (negativeSpaceHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    negativeSpaceHarnessReason ?? "the DraGun negative-space harness produced no usable wall");
            else
                Check(negativeSpacePassed, "original DraGunNegativeSpace1 " + NegativeSpaceRoleName + " observations recorded");
            yield return Barrier("negative-space-complete");
        }
        finally
        {
            negativeSpaceRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (negativeSpaceBank != null) negativeSpaceBank.OnBulletSpawned -= OnNegativeSpaceSpawned;
            foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
                if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in negativeSpaceSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (negativeSpaceActor != null) UnityEngine.Object.Destroy(negativeSpaceActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteNegativeSpaceEvidence();
        }
    }

    private int NegativeSpaceIssue()
    {
        return projectileInstanceId == NegativeSpaceWiggleInstanceId ? 64 : 65;
    }

    private string NegativeSpaceProjectileId()
    {
        return NegativeSpaceBranch == "wiggle"
            ? "PRJ-BOSS-DRAGUN-NEGATIVE-WIGGLE" : "PATTERN-BOSS-DRAGUN-NEGATIVE-SPACE";
    }

    private void NegativeSpacePublishGroups()
    {
        foreach (string group in negativeSpaceGroupOrder)
            if (!negativeSpaceGroups.ContainsKey(group))
                negativeSpaceGroups.Add(group, new List<Dictionary<string, object>>());
        NegativeSpaceGroupWindow();
        NegativeSpaceGroupSync();
        NegativeSpaceGroupScreen();
    }

    private void NegativeSpaceGroupWindow()
    {
        string group = "performance";
        negativeSpaceGroup = group;
        NegativeSpaceGroup(group, negativeSpaceWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + negativeSpaceWindowBulletFrames
            + " of " + negativeSpaceWindowFrames + " frames, peak " + negativeSpaceWindowPeakBullets);
        if (negativeSpaceWindowBulletFrames == 0)
        {
            NegativeSpaceUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + negativeSpaceWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            NegativeSpaceHarnessFailure("the measured window contained no frame with live bullets ("
                + negativeSpaceWindowFrames + " frames sampled)");
        }
    }

    private void NegativeSpaceGroupSync()
    {
        negativeSpaceGroup = "peersSync";
        if (role == "A")
        {
            NegativeSpaceGroup("peersSync", negativeSpaceHostIds.Count > 0,
                "authority published its " + NegativeSpaceRoleName + " world ids: " + negativeSpaceHostIds.Count);
            if (negativeSpaceHostIds.Count == 0)
                NegativeSpaceUnobserved("peersSync", "the " + NegativeSpaceRoleName + " world id on the authority",
                    "no recorded " + NegativeSpaceRoleName + " shot carried a non-zero world id");
            return;
        }
        NegativeSpaceGroup("peersSync", negativeSpaceRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + negativeSpaceRemoteReceived);
        NegativeSpaceGroup("peersSync", negativeSpaceRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + negativeSpaceRemoteSampled);
        NegativeSpaceGroup("peersSync", negativeSpaceRemoteReceived > 0 && negativeSpaceRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + negativeSpaceRemoteMissingSprite);
        NegativeSpaceGroup("peersSync", negativeSpaceRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + negativeSpaceRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in negativeSpaceRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        NegativeSpaceGroup("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        NegativeSpaceGroup("peersSync", negativeSpaceRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + negativeSpaceRemoteOnScreen);
        if (negativeSpaceRemoteReceived == 0)
            NegativeSpaceUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (negativeSpaceRemoteSampled == 0)
            NegativeSpaceUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (negativeSpaceRemoteOnScreen == 0)
            NegativeSpaceUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
    }

    private void NegativeSpaceGroupScreen()
    {
        negativeSpaceGroup = "screenVisible";
        bool shotOnScreen = false, cameraRead = false;
        foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
        {
            if (shot.cameraSampled) cameraRead = true;
            if (shot.onScreenSamples > 0) shotOnScreen = true;
        }
        if (role == "A")
        {
            NegativeSpaceGroup("screenVisible", shotOnScreen,
                "the requested-branch bullet projected inside the camera rectangle on at least one sampled frame");
            if (!shotOnScreen)
                NegativeSpaceUnobserved("screenVisible", "a " + NegativeSpaceRoleName + " bullet inside the camera viewport",
                    "no sampled frame put the bullet's centre inside the viewport rectangle, so the run cannot "
                    + "claim the bullet was ever on screen");
            NegativeSpaceGroup("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                NegativeSpaceUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in negativeSpaceInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        NegativeSpaceGroup("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            NegativeSpaceUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                negativeSpaceCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (negativeSpaceCaptureFailed > 0)
            NegativeSpaceUnobserved("screenVisible", "every requested capture landed",
                negativeSpaceCaptureFailed + " capture request(s) never produced a non-empty file");
        if (negativeSpaceSawRoomCameraCertificate)
            NegativeSpaceGroup("screenVisible", negativeSpaceCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the wall ran: fixtureFrames="
                + negativeSpaceCameraFixtureFrames + " nativeFrames=" + negativeSpaceCameraNativeFrames);
        if (negativeSpaceSawRoomCameraCertificate && negativeSpaceCameraFixtureFrames == 0)
            NegativeSpaceUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + negativeSpaceCameraNativeFrames + " frames stayed native), so the picture is a native-zoom "
                + "view that cannot contain the whole wall");
    }

    private void ValidateNegativeSpace()
    {
        string branch = NegativeSpaceBranch;
        if (branch == null)
        {
            NegativeSpaceHarnessFailure("requested observation is not dragun-negative-wiggle or dragun-negative-space-pattern");
            negativeSpaceValidated = true;
            return;
        }
        List<NegativeSpaceRun> kept = new List<NegativeSpaceRun>();
        foreach (NegativeSpaceRun run in negativeSpaceRuns) if (run.rowsFired > 0) kept.Add(run);
        negativeSpaceHostIds.Clear();
        foreach (NegativeSpaceRun run in negativeSpaceRuns)
            foreach (NegativeSpaceShot shot in run.shots)
                if (shot.worldId != 0 && !negativeSpaceHostIds.Contains(shot.worldId))
                    negativeSpaceHostIds.Add(shot.worldId);
        foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
            if (shot.endTick >= 0)
            {
                negativeSpaceLongestLifetime = Mathf.Max(negativeSpaceLongestLifetime, shot.endTick);
                if (shot.scriptVanish) negativeSpaceFullLifetimeShots++;
            }
        negativeSpaceGroup = "objectExists";
        NegativeSpaceCheck(projectileInstanceIssue == NegativeSpaceIssue(),
            "the frozen instance record's issue id is this instance's own ticket");
        NegativeSpaceCheck(role != "A" || kept.Count > 0, "at least one complete original wall fired a row");
        NegativeSpaceCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        NegativeSpaceCheck(role != "A" || negativeSpaceUnbound == 0, "every native spawn belonged to a recorded round");
        NegativeSpaceCheck(negativeSpaceDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            NegativeSpaceCheck(negativeSpaceSources.Count == 0 && negativeSpaceShots.Count == 0,
                "client does not execute another randomized original root");
            NegativeSpacePublishGroups();
            negativeSpaceValidated = true;
            negativeSpacePassed = NegativeSpaceAllChecks();
            return;
        }
        if (kept.Count == 0)
        {
            NegativeSpaceHarnessFailure("all " + negativeSpaceSeedsTried + " recorded seeds fired no row");
            negativeSpaceValidated = true;
            return;
        }
        foreach (NegativeSpaceRun run in kept) NegativeSpaceValidateRun(run, branch);
        NegativeSpacePublishGroups();
        negativeSpaceValidated = true;
        negativeSpacePassed = NegativeSpaceAllChecks();
    }

    private bool NegativeSpaceAllChecks()
    {
        if (negativeSpaceHarnessFailed) return false;
        // An unobserved required observation is not a pass: it is named in the evidence and it makes
        // the verdict false, exactly like a failed check, so a run that never looked cannot pass.
        if (negativeSpaceUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in negativeSpaceChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in negativeSpaceGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!negativeSpaceGroups.TryGetValue(group, out checks)) return false;
            if (checks.Count == 0) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> NegativeSpaceGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!negativeSpaceGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        // A group whose every required observation was merely absent is not true either.
        foreach (string item in negativeSpaceUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // Per-ticket acceptance. The two tickets share this file's scaffolding, not their verdicts.
    private void NegativeSpaceValidateRun(NegativeSpaceRun run, string branch)
    {
        string tag = " round " + run.round;
        NegativeSpaceCheck(run.platforms.Count == NegativeSpaceNumPlatforms,
            "the original drew all ten safe-circle centres" + tag);
        NegativeSpaceCheck(run.rowsFired >= 1, "the original fired at least one row" + tag);
        NegativeSpaceCheck(run.shots.Count == run.rowsFired * NegativeSpaceNumBullets,
            "every fired row carried the original's 19 bullets: rows=" + run.rowsFired
            + " shots=" + run.shots.Count + tag);
        NegativeSpaceCheck(run.scriptRowMismatch == null,
            "the script's own row counter equals the rows its Fires produced" + tag);
        NegativeSpaceCheck(run.rootEnded, "the original root script reached its own end" + tag);
        // The wall's row count is the draw's own outcome: rows fire while rowHeight < lastCenterHeight
        // with rowHeight stepping by 1.6, so the count is ceil(lastCenterHeight / 1.6) and is never a
        // hard-coded total.
        int expectedRows = run.lastCenterHeight <= 0f ? 0
            : Mathf.CeilToInt(run.lastCenterHeight / NegativeSpaceVerticalGap);
        NegativeSpaceCheck(run.rowsFired == expectedRows,
            "the wall's row count is the drawn height's own outcome: rows=" + run.rowsFired
            + " expected=ceil(" + run.lastCenterHeight + "/" + NegativeSpaceVerticalGap + ")=" + expectedRows + tag);
        if (run.lastRowTick >= 0 && run.rootEnded)
            NegativeSpaceCheck(run.rootEndTick - run.lastRowTick == NegativeSpaceRootTailTicks,
                "the root ends " + NegativeSpaceRootTailTicks + " ticks after the last row (observed "
                + (run.rootEndTick - run.lastRowTick) + ")" + tag);
        else
            NegativeSpaceUncovered("the root's own Wait(120) tail after the last row" + tag,
                "the wall did not both fire a row and reach the root's own end inside the round budget");
        NegativeSpaceValidateRows(run, tag, branch);
        if (branch == "wiggle") NegativeSpaceValidateClasses(run, tag);
        NegativeSpaceValidateLifetime();
    }

    // #64: the original's own two classes must both appear. A wall with zero boundary bullets did not
    // exercise the safe-circle edge, and a wall with zero wigglers did not exercise the sway: either
    // one is an uncovered scenario, not a pass.
    private void NegativeSpaceValidateClasses(NegativeSpaceRun run, string tag)
    {
        int boundary = 0, wiggle = 0;
        foreach (NegativeSpaceShot shot in run.shots)
            if (shot.suppressOffset) boundary++; else wiggle++;
        if (boundary == 0)
            NegativeSpaceUncovered("a boundary (suppressOffset) bullet" + tag,
                "the wall's drawn centres produced no platform/row intersection, so the original's "
                + "suppressOffset class was never exercised");
        else NegativeSpaceCheck(true, "the wall really produced boundary bullets: " + boundary + tag);
        if (wiggle == 0)
            NegativeSpaceUncovered("a plain wiggling bullet" + tag,
                "every bullet of this wall was a boundary bullet, so no free wiggler was observed");
        else NegativeSpaceCheck(true, "the wall really produced plain wiggling bullets: " + wiggle + tag);
    }

    private void NegativeSpaceValidateRows(NegativeSpaceRun run, string tag, string branch)
    {
        for (int row = 0; row < run.rowsFired; row++)
        {
            List<NegativeSpaceShot> rowShots = new List<NegativeSpaceShot>();
            foreach (NegativeSpaceShot shot in run.shots) if (shot.row == row) rowShots.Add(shot);
            string at = tag + " row " + row;
            if (rowShots.Count != NegativeSpaceNumBullets)
            {
                NegativeSpaceCheck(false, "row carries the original's 19 bullets, not " + rowShots.Count + at);
                continue;
            }
            // The row's own height is the script's m_rowHeight at the moment of its Fires, and it
            // steps by the original's 1.6 per row.
            float expectedHeight = row * NegativeSpaceVerticalGap;
            float worstHeight = 0f;
            foreach (NegativeSpaceShot shot in rowShots)
                worstHeight = Mathf.Max(worstHeight, Mathf.Abs(shot.rowHeight - expectedHeight));
            NegativeSpaceCheck(worstHeight < .001f,
                "row sits at the original's own row height " + expectedHeight + " (worst " + worstHeight + ")" + at);
            // Every row is fired at Offset(x, 18): one common spawn height for the whole row, measured
            // rather than assumed.
            float minY = float.MaxValue, maxY = float.MinValue;
            foreach (NegativeSpaceShot shot in rowShots)
            {
                minY = Mathf.Min(minY, shot.origin.y);
                maxY = Mathf.Max(maxY, shot.origin.y);
            }
            NegativeSpaceCheck(maxY - minY < .01f, "row shares one spawn height (spread " + (maxY - minY) + ")" + at);
            NegativeSpaceCheck(Mathf.Abs(maxY - (run.sourceY + NegativeSpaceSpawnHeight)) < .01f,
                "row spawns at the original's 18 units above its source (y=" + maxY + ")" + at);
            // Per-bullet identity: real resource, real damage, the original's bank key and heading, a
            // non-zero world id and an observed native termination. Aggregated per row so the evidence
            // stays readable while every bullet is still covered.
            int resources = 0, damage = 0, bank = 0, heading = 0, ids = 0, ended = 0, predicted = 0, placed = 0;
            foreach (NegativeSpaceShot shot in rowShots)
            {
                if (shot.prefab != null && shot.sprite != null && shot.width > 0f && shot.height > 0f
                    && shot.rendererEnabled) resources++;
                if (shot.damage > 0f && shot.hitsPlayer) damage++;
                if (shot.bankKey == NegativeSpaceBankKey) bank++;
                if (shot.speed == 6f && shot.direction == -90f) heading++;
                if (shot.worldId != 0) ids++;
                if (shot.endTick >= 0 && shot.nativeTermination != null) ended++;
                // The geometry mirror, read-only: what the original's own radius test and intersection
                // formula say about this bullet's slot, against what the script really did.
                bool expectSuppress;
                float expectX;
                NegativeSpacePredictRow(run.sourceX, run.platforms, shot.rowHeight, shot.rowX,
                    out expectSuppress, out expectX);
                if (expectSuppress == shot.suppressOffset) predicted++;
                if (!shot.suppressOffset)
                {
                    if (Mathf.Abs(shot.origin.x - (run.sourceX + shot.rowX)) < .01f) placed++;
                }
                else if (Mathf.Abs(shot.origin.x - expectX) < .01f) placed++;
            }
            NegativeSpaceCheck(resources == NegativeSpaceNumBullets,
                "every bullet has a real resource with dimensions and an enabled renderer (" + resources + "/19)" + at);
            NegativeSpaceCheck(damage == NegativeSpaceNumBullets,
                "every bullet keeps normal damage and player collision (" + damage + "/19)" + at);
            NegativeSpaceCheck(bank == NegativeSpaceNumBullets,
                "every bullet carries the original's " + NegativeSpaceBankKey + " bank key (" + bank + "/19)" + at);
            NegativeSpaceCheck(heading == NegativeSpaceNumBullets,
                "every bullet keeps the original's -90 heading and speed 6 (" + heading + "/19)" + at);
            NegativeSpaceCheck(ids == NegativeSpaceNumBullets,
                "every bullet received a native world id (" + ids + "/19)" + at);
            NegativeSpaceCheck(ended == NegativeSpaceNumBullets,
                "every bullet's native termination was observed (" + ended + "/19)" + at);
            NegativeSpaceCheck(predicted == NegativeSpaceNumBullets,
                "the original's own radius test predicts every bullet's suppressOffset (" + predicted + "/19)" + at);
            NegativeSpaceCheck(placed == NegativeSpaceNumBullets,
                "every bullet sits where the original's own slot/safe-circle geometry puts it (" + placed + "/19)" + at);
            if (branch == "wiggle") NegativeSpaceValidateRowMotion(rowShots, at);
        }
        // Row cadence: the original returns Wait(16) after each row, so consecutive rows start exactly
        // 16 script ticks apart. Read from the rows' own spawn ticks on the root's single clock.
        int pairs = 0;
        for (int row = 1; row < run.rowsFired; row++)
        {
            int previous = NegativeSpaceFirstTickOfRow(run, row - 1), current = NegativeSpaceFirstTickOfRow(run, row);
            if (previous < 0 || current < 0) continue;
            pairs++;
            NegativeSpaceCheck(current - previous == NegativeSpaceRowDelay,
                "row " + row + " started exactly " + NegativeSpaceRowDelay + " ticks after row " + (row - 1)
                + " (observed " + (current - previous) + ")" + tag);
        }
        if (pairs == 0)
            NegativeSpaceUncovered("the original's 16-tick row cadence" + tag,
                "fewer than two rows were observed, so no consecutive row pair existed to compare");
    }

    // #64's per-tick two-axis phase and boundary hold, on the bullets that carry per-tick rows. The
    // measured offset is compared with the original's own smoothstep formula evaluated at the tick the
    // script itself used, with the bullet's own private magnitude and period draws.
    private void NegativeSpaceValidateRowMotion(List<NegativeSpaceShot> rowShots, string at)
    {
        int wiggle = 0, boundary = 0, phaseOk = 0, heldOk = 0;
        float worstPhase = 0f, worstHold = 0f;
        foreach (NegativeSpaceShot shot in rowShots)
        {
            if (!shot.sampled || shot.motion.Count < 2) continue;
            if (shot.suppressOffset)
            {
                boundary++;
                bool held = true;
                foreach (NegativeSpaceSample sample in shot.motion)
                {
                    if (!NegativeSpaceFinite(sample.offsetX) || !NegativeSpaceFinite(sample.offsetY)) { held = false; continue; }
                    // The script skips the whole offset block for a suppressed bullet, so its position
                    // is exactly the ManualControl centre it walked down at -90.
                    float offset = new Vector2(sample.offsetX, sample.offsetY).magnitude;
                    worstHold = Mathf.Max(worstHold, offset);
                    if (offset > .01f) held = false;
                    if (Mathf.Abs(Mathf.DeltaAngle(sample.direction, -90f)) > .01f) held = false;
                }
                if (held) heldOk++;
            }
            else
            {
                wiggle++;
                bool ok = true;
                foreach (NegativeSpaceSample sample in shot.motion)
                {
                    if (!NegativeSpaceFinite(sample.predictedOffsetX)
                        || !NegativeSpaceFinite(sample.predictedOffsetY)) { ok = false; continue; }
                    float x = Mathf.Abs(sample.offsetX - sample.predictedOffsetX);
                    float y = Mathf.Abs(sample.offsetY - sample.predictedOffsetY);
                    worstPhase = Mathf.Max(worstPhase, Mathf.Max(x, y));
                    if (x > .02f || y > .02f) ok = false;
                }
                if (ok) phaseOk++;
            }
        }
        if (wiggle == 0)
            NegativeSpaceUncovered("the original's two-axis wiggle phase on a per-tick pair" + at,
                "no wiggling bullet in this row carried a per-tick sample series (the sampling bound is published)");
        else
            NegativeSpaceCheck(phaseOk == wiggle,
                "every sampled wiggler's measured offset matches the original's own two-axis formula "
                + "(worst " + worstPhase + ")" + at);
        if (boundary == 0)
            NegativeSpaceUncovered("a boundary bullet's held line on a per-tick pair" + at,
                "no boundary bullet in this row carried a per-tick sample series (the sampling bound is published)");
        else
            NegativeSpaceCheck(heldOk == boundary,
                "every sampled boundary bullet holds the original's zero offset and -90 heading (worst "
                + worstHold + ")" + at);
    }

    private static int NegativeSpaceFirstTickOfRow(NegativeSpaceRun run, int row)
    {
        foreach (NegativeSpaceShot shot in run.shots) if (shot.row == row) return shot.spawnTick;
        return -1;
    }

    // #64's 360-tick lifetime. WiggleBullet.Update returns Wait(1) for every tick below 360, so
    // reaching tick 360 is only possible through the script's own Vanish(); when no bullet reaches it,
    // the claim is reported uncovered with the arithmetic that shows why it could not happen here.
    private void NegativeSpaceValidateLifetime()
    {
        if (negativeSpaceFullLifetimeShots > 0)
        {
            int checkedShots = 0;
            foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
            {
                if (!shot.scriptVanish) continue;
                checkedShots++;
                NegativeSpaceCheck(shot.endTick == NegativeSpaceLifetimeTicks,
                    "the script's own Vanish fires on exactly tick " + NegativeSpaceLifetimeTicks
                    + " (observed " + shot.endTick + ") ordinal " + shot.ordinal);
                NegativeSpaceCheck(shot.nativeTermination == "DieInAir",
                    "the scripted Vanish really terminates the bullet in the air ordinal " + shot.ordinal);
            }
            NegativeSpaceCheck(checkedShots == negativeSpaceFullLifetimeShots,
                "every bullet that reached the scripted lifetime was checked: " + checkedShots);
            return;
        }
        NegativeSpaceUncovered("the bullet's own 360-tick Vanish",
            "no bullet reached tick " + NegativeSpaceLifetimeTicks + ": it flies at Speed 6, i.e. "
            + (6f / 60f) + " units per tick, so 360 ticks is " + (NegativeSpaceLifetimeTicks * 6f / 60f)
            + " units of travel, while the frozen arena's own wall stops it well before that. The longest "
            + "native lifetime observed was " + negativeSpaceLongestLifetime + " ticks, ended by a real "
            + "collision, which is the script's own documented early exit and is not measured on a cropped wall");
    }

    private void WriteNegativeSpaceEvidence()
    {
        List<Dictionary<string, object>> runs = new List<Dictionary<string, object>>();
        foreach (NegativeSpaceRun run in negativeSpaceRuns)
        {
            List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
            foreach (NegativeSpaceShot shot in run.shots)
            {
                // The mirror's own verdict for this row slot, published so the wrapper gate compares
                // against the original's own radius test and intersection formula instead of assuming
                // a suppressed bullet must have moved far from its evenly spaced slot.
                bool rowPredictedSuppress;
                float rowPredictedWorldX;
                NegativeSpacePredictRow(run.sourceX, run.platforms, shot.rowHeight, shot.rowX,
                    out rowPredictedSuppress, out rowPredictedWorldX);
                shots.Add(ChancebulonObject("ordinal", shot.ordinal, "row", shot.row, "kind", shot.kind,
                    "suppressOffset", shot.suppressOffset, "bankKey", shot.bankKey,
                    "worldId", shot.worldId, "direction", shot.direction, "speed", shot.speed,
                    "prefab", shot.prefab, "sprite", shot.sprite, "spriteId", shot.spriteId,
                    "material", shot.material, "components", shot.components,
                    "width", shot.width, "height", shot.height, "rendererEnabled", shot.rendererEnabled,
                    "damage", shot.damage, "collidesWithPlayer", shot.hitsPlayer,
                    "collidesWithTileMap", shot.collidesWithTiles,
                    "onScreenSamples", shot.onScreenSamples, "screenSamples", shot.screenSamples,
                    "firstOnScreenTick", shot.firstOnScreenTick, "lastOnScreenTick", shot.lastOnScreenTick,
                    "cameraSampled", shot.cameraSampled, "cameraAvailable", shot.cameraAvailable,
                    "cameraOrthographicSize", shot.cameraOrthographicSize, "cameraAspect", shot.cameraAspect,
                    "cameraPositionX", shot.cameraPosition.x, "cameraPositionY", shot.cameraPosition.y,
                    "cameraPositionZ", shot.cameraPosition.z,
                    "originX", shot.origin.x, "originY", shot.origin.y,
                    "rowX", shot.rowX, "rowHeight", shot.rowHeight,
                    "rowPredictedWorldX", rowPredictedWorldX, "rowPredictedSuppress", rowPredictedSuppress,
                    "spawnTick", shot.spawnTick, "endTick", shot.endTick,
                    "termination", shot.termination, "nativeTermination", shot.nativeTermination,
                    "scriptVanish", shot.scriptVanish,
                    "xMagnitude", shot.xMagnitude, "xPeriod", shot.xPeriod,
                    "yMagnitude", shot.yMagnitude, "yPeriod", shot.yPeriod,
                    "sampled", shot.sampled, "samples", shot.samples,
                    "motionRows", NegativeSpaceMotionRows(shot)));
            }
            runs.Add(ChancebulonObject("round", run.round, "seed", run.seed,
                "sourceX", run.sourceX, "sourceY", run.sourceY,
                "spawnLineY", run.sourceY + NegativeSpaceSpawnHeight,
                "platforms", run.platforms, "lastCenterHeight", run.lastCenterHeight,
                "rowsFired", run.rowsFired, "lastRowTick", run.lastRowTick,
                "rootEnded", run.rootEnded, "rootEndTick", run.rootEndTick,
                "rootTailTicks", run.rootEndTick >= 0 && run.lastRowTick >= 0 ? run.rootEndTick - run.lastRowTick : -1,
                "lastScriptRowHeight", run.lastScriptRowHeight,
                "scriptRowMismatch", run.scriptRowMismatch,
                "shots", shots));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "dragun-negative-space-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase + "\t"
                    + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t" + frame.gc0 + "\t"
                    + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms); if (frame.ms > 50f) over50++; if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0; lastGc = frame.gc0;
            }
        }
        times.Sort();
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        foreach (uint id in negativeSpaceHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        if (!negativeSpaceGroups.ContainsKey("objectExists"))
            negativeSpaceGroups.Add("objectExists", new List<Dictionary<string, object>>());
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in negativeSpaceGroupOrder) groups.Add(group, NegativeSpaceGroupRow(group));
        int sampledShots = 0, boundarySampled = 0;
        foreach (NegativeSpaceShot shot in negativeSpaceShots.Values)
        {
            if (!shot.sampled) continue;
            sampledShots++;
            if (shot.suppressOffset) boundarySampled++;
        }
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", NegativeSpaceIssue(),
            "instanceId", projectileInstanceId, "projectileId", NegativeSpaceProjectileId(),
            "role", role, "validated", negativeSpaceValidated, "passed", negativeSpacePassed,
            "harnessFailed", negativeSpaceHarnessFailed, "harnessReason", negativeSpaceHarnessReason,
            "status", negativeSpaceHarnessFailed ? "FAIL_HARNESS"
                : negativeSpacePassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(DraGunNegativeSpace1).FullName, "requestedBranch", NegativeSpaceBranch,
            "measurement", negativeSpaceMotion ? "Motion" : "Performance",
            "actorEntry", negativeSpaceMatchedEntry, "bankMatches", negativeSpaceBankMatches,
            "bankScanned", negativeSpaceBankScanned, "bankSkippedNoHealthHaver", negativeSpaceBankNoHealth,
            "bankSkippedNoDraGun", negativeSpaceBankNoDraGun, "bankScan", negativeSpaceBankScan,
            "seedsTried", negativeSpaceSeedsTried, "runs", runs,
            "conclusions", groups,
            "unobserved", negativeSpaceUnobserved.Count > 0, "unobservedCount", negativeSpaceUnobserved.Count,
            "unobservedItems", negativeSpaceUnobserved,
            "hostIds", hostIds,
            "remoteProjectiles", negativeSpaceRemoteRows,
            "remoteReceived", negativeSpaceRemoteReceived, "remoteSampled", negativeSpaceRemoteSampled,
            "remoteOnScreenSamples", negativeSpaceRemoteOnScreen,
            "remoteMissingProjectileSamples", negativeSpaceRemoteMissingProjectile,
            "remoteMissingSpriteSamples", negativeSpaceRemoteMissingSprite,
            "remoteRendererDisabledSamples", negativeSpaceRemoteRendererDisabled,
            "remoteRowsDropped", negativeSpaceRemoteRowsDropped,
            "remoteSampleLimit", NegativeSpaceRemoteMaximumSamples,
            "windowFrames", negativeSpaceWindowFrames,
            "windowBulletFrames", negativeSpaceWindowBulletFrames,
            "windowPeakBullets", negativeSpaceWindowPeakBullets,
            "windowCoveredVolley", negativeSpaceVolleyCoveredWindow,
            "roomCameraCertificateRead", negativeSpaceSawRoomCameraCertificate,
            "cameraFixtureFrames", negativeSpaceCameraFixtureFrames,
            "cameraNativeFrames", negativeSpaceCameraNativeFrames,
            "inFireCaptures", negativeSpaceInFireCaptures,
            "inFireCaptureLandings", NegativeSpaceCaptureLandings(),
            "motionSampledShots", sampledShots, "motionSampledBoundaryShots", boundarySampled,
            "motionShotBudget", NegativeSpaceMotionShotBudget,
            "motionRowLimit", NegativeSpaceMotionRowLimit,
            "motionBudgetSkipped", negativeSpaceBudgetSkipped,
            "longestNativeLifetimeTicks", negativeSpaceLongestLifetime,
            "fullLifetimeShots", negativeSpaceFullLifetimeShots,
            "scriptedLifetimeTicks", NegativeSpaceLifetimeTicks,
            "rowHeightMismatches", negativeSpaceRowHeightMismatch,
            "nonFiniteMeasurements", negativeSpaceNonFiniteMeasurements,
            "unbound", negativeSpaceUnbound, "duplicates", negativeSpaceDuplicates,
            "checks", negativeSpaceChecks,
            "uncovered", negativeSpaceUncovered, "uncoveredCount", negativeSpaceUncoveredItems.Count,
            "uncoveredItems", negativeSpaceUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", negativeSpaceObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", 1000f, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original DraGunNegativeSpace1 wall per recorded seed, driven by the original ScriptLite through the real AIBulletBank. The platform sequence is the script's own random draw and is never edited, cropped, re-weighted or shortened; the wall's row count is that draw's outcome, never a hard-coded total. A bullet is classified boundary/wiggle by the script's own m_suppressOffset field, not by a distance heuristic. Every expected value used to score a bullet is a read-only re-implementation of a formula in decompiled/DraGunNegativeSpace1.cs and is only ever compared, never written back. Per-tick phase rows are published for a bounded and published number of real ids of each class; every other bullet keeps its identity, geometry and termination. rendererEnabled is Unity's Renderer.enabled flag and is never presented as evidence that a bullet reached the screen; onScreenSamples is the separate real viewport evidence computed with camera.WorldToViewportPoint against the live main camera. The in-fire PNGs are the human-checkable artifact and their rows carry the request frame. This evidence answers the " + (NegativeSpaceBranch ?? "?") + " ticket only.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("DraGun negative-space evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private int NegativeSpaceCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in negativeSpaceInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private List<Dictionary<string, object>> NegativeSpaceMotionRows(NegativeSpaceShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < shot.motion.Count; i++)
        {
            NegativeSpaceSample sample = shot.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed,
                "trueX", sample.trueX, "trueY", sample.trueY,
                "offsetX", sample.offsetX, "offsetY", sample.offsetY,
                "predictedOffsetX", sample.predictedOffsetX, "predictedOffsetY", sample.predictedOffsetY,
                "centreError", sample.centreError,
                "platformDistance", sample.platformDistance, "insidePlatform", sample.insidePlatform));
        }
        return rows;
    }
}
