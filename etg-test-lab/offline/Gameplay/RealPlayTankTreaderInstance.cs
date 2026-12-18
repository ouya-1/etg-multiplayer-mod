// #60: the original TankTreaderAreaDenial1 "hugeBullet" -- one aimed huge bullet at speed 6, its
// 180-tick deceleration to a stop, its 300-tick hang with a small horizontal sine sway, the
// three-phase semicircle emitter that runs the whole time (12 of the 36 directions every 45 ticks,
// stopped 45 ticks before the end of the hang), and the final double ring of 72 shots.
//
// Shape copied from etg-test-lab/offline/Gameplay/RealPlayShotgrubManAttackInstance.cs (#50/#51) and
// etg-test-lab/offline/Gameplay/RealPlayPurpleWizardInstance.cs (#53/#54/#55/#56).
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real TankTreaderAreaDenial1 script running on a real AIBulletBank;
//     the probe never constructs a HugeBullet, never constructs a SpeedChangingBullet and never calls
//     Fire itself. The root fires exactly one HugeBullet; that bullet runs its own Top(), starts its own
//     FireSemicircles task, drives its own ChangeSpeed and finally fires its own 72-shot ring.
//   * the four kinds of bullet this ticket has to keep apart are told apart by what the ORIGINAL's own
//     Fire call really carried at the moment it ran -- the optional sub-Bullet argument instance and the
//     firing bullet's own live ManualControl / m_fireSemicircles state -- never by a class name in the
//     source text and never by proximity. The sub-Bullet of the root's fire is the original's own
//     TankTreaderAreaDenial1.HugeBullet and the sub-Bullet of the slow ring is the engine's own
//     SpeedChangingBullet, both read off the live argument the original passed.
//   * the bank is discovered from the live EnemyDatabase by the "hugeBullet" bullet key, never by a
//     guessed GUID: TankTreaderAreaDenial1 has no referencers in decompiled/. A scan with zero matches
//     is FAIL_HARNESS and is never recorded as a product failure.
//   * the two phases the ticket demands are two separate verdicts (emitterPhase, ringPhase). A run that
//     only reached one of them cannot pass the other: the phase that did not happen is published as a
//     false group check and as an uncovered item attributed to that same group.
//   * every expected value is a constant of the original's own source (6 / 180 / 300 / 45 / 60 / 12 / 9 /
//     10 degrees / the 4-run phase stride / 3 phases / 36 + 36 / 8 -> 12 over 30 ticks / the 0.12 sway
//     amplitude / sin(i / 5 * PI)). Everything else -- real world ids, resources, terminations, frame
//     percentiles, the measured peak, the observed emission and ring counts -- is measured and
//     published, never compared against a fabricated value.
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
    // Issue #60 / tests/projectile-instances/tanktreader-area-denial-emitter.json.
    private const string TankTreaderInstanceId = "tanktreader-area-denial-emitter";
    private const string TankTreaderProjectileId = "PRJ-BOSS-TANKTREADER-HUGE";
    private const int TankTreaderIssue = 60;
    // The bank key the original's own HugeBullet constructor really passes: base("hugeBullet").
    private const string TankTreaderParentBankKey = "hugeBullet";
    // The four kinds of bullet this ticket keeps apart. They are decided from the live Fire call, never
    // from a class name in the source text (the engine's plain Bullet is used for three of them).
    private const string TankTreaderKindParent = "parent";
    private const string TankTreaderKindSemicircle = "semicircle";
    private const string TankTreaderKindRingFast = "ring-fast";
    private const string TankTreaderKindRingSlow = "ring-slow";

    // ---- the original's own constants (decompiled/TankTreaderAreaDenial1.cs) ----
    private const float TankTreaderStartSpeed = 6f;
    private const int TankTreaderDecelerationTicks = 180;
    private const float TankTreaderHangTicks = 300f;
    private const int TankTreaderSemicircleDirections = 36;
    private const int TankTreaderSemicircleRunLength = 4;
    private const int TankTreaderSemicirclePhases = 3;
    private const int TankTreaderSemicircleGroupSize = TankTreaderSemicircleDirections / TankTreaderSemicirclePhases;
    // The emitter's own Wait(60) before its first group and its Wait(45) cadence.
    private const int TankTreaderEmitterStartWait = 60;
    private const int TankTreaderEmitterCadence = 45;
    private const float TankTreaderEmitterStopMargin = 45f;
    private const float TankTreaderSemicircleStep = 10f;
    private const float TankTreaderSemicircleSpeed = 9f;
    private const int TankTreaderRingCount = 36;
    private const float TankTreaderRingStep = 10f;
    private const float TankTreaderRingFastSpeed = 12f;
    private const float TankTreaderRingSlowOffset = 5f;
    private const float TankTreaderRingSlowSpeed = 8f;
    private const float TankTreaderRingSlowNewSpeed = 12f;
    private const int TankTreaderRingSlowTerm = 30;
    private const float TankTreaderSwayAmplitude = 0.12f;
    // Mathf.Sin(i / 5 * PI) -- the argument divides by the source's own literal 5, so the sway's own
    // period is 2 * 5 = 10 ticks.
    private const float TankTreaderSwayArgumentDivisor = 5f;

    private static int TankTreaderSwayPeriodTicks { get { return (int)Math.Round(2f * TankTreaderSwayArgumentDivisor); } }
    // i > HugeBulletHangTime - 45f is a STRICT comparison on the hang index i, and i is 0 on the hang's
    // first tick, so the emitter is stopped at the offset (HangTime - 45) + 1 measured from the hang's
    // first tick. Derived here instead of written as a literal so the arithmetic stays visible.
    private static int TankTreaderEmitterStopOffset
    {
        get { return (int)(TankTreaderHangTicks - TankTreaderEmitterStopMargin) + 1; }
    }
    // The hang loop runs i = 0 .. HangTime-1, one i per tick, and the ring is fired on the tick after the
    // last iteration's Wait(1) is released, which is exactly HangTime ticks after the hang's first tick.
    private static int TankTreaderRingOffset { get { return (int)TankTreaderHangTicks; } }
    // The emitter's own Wait(60) releases on the parent's tick after the 60 ticks it waited; the driver
    // states it as the arithmetic rather than as a bare 61.
    private static int TankTreaderFirstEmissionTick { get { return TankTreaderEmitterStartWait + 1; } }

    // One complete original script run. Motion keeps exactly one; Performance starts the requested number
    // of complete original scripts at a published spacing so they really overlap, never cropped and never
    // reduced to a subset of the original's own fire calls.
    private sealed class TankTreaderRun
    {
        public int round, seed;
        public TankTreaderBullet parent;
        public readonly List<TankTreaderBullet> bullets = new List<TankTreaderBullet>();
        public GameObject sourceObject;
    }

    private sealed class TankTreaderSample
    {
        public int tick;
        public float x, y, direction, speed;
        public bool manualControl, emitterLive;
        // The parent's own sway, measured as the departure from the position its ManualControl loop
        // anchored on and scored against the original's own formula. Children leave these at 0.
        public float swayOffsetX, swayOffsetY, predictedSwayX, predictedSwayY;
    }

    // One bullet of any of the four kinds. Every kind can carry per-tick samples, so a kind whose own
    // flight is the ticket's condition is never a lighter side-structure the sampler cannot see.
    private sealed class TankTreaderBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public TankTreaderRun run;
        public string kind;
        // Per-kind ordinal in real fire order (the original's own for-loop order).
        public int ordinal;
        // What the ORIGINAL's own Fire call really carried, read off the live argument objects.
        public int fireTick = -1;
        public float fireSpeedArgument = float.NaN;
        public float fireDirectionArgument = float.NaN;
        public string fireDirectionType;
        public string subBulletType;
        public bool fireManualControl, fireEmitterLive, fireEmitterReadable;
        public float fireAimAtCall = float.NaN;
        public float fireParentX, fireParentY;
        // The child's own tick clock starts at 0 at birth, so spawnTick is its own birth.
        public int spawnTick = -1, endTick = -1, sampledTicks, samples;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components, termination, nativeTermination;
        public int spriteId;
        public float direction, speed, damage, width, height;
        public Vector2 origin;
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public List<TankTreaderSample> motion = new List<TankTreaderSample>();
        // The semicircle bullet's own direction index and the phase the original's own i / 4 % 3 selects.
        public int semicircleIndex = -1, semicirclePhase = -1;
        // ring-slow only: the engine's own SpeedChangingBullet the original passed, read off the live
        // sub-bullet instance (m_newSpeed / m_term).
        public bool speedChangeReadable;
        public float speedChangeNewSpeed = float.NaN;
        public int speedChangeTerm = -1;
        // parent only: the observed clocks of the ticket's own two phases.
        public int hangStartTick = -1, emitterStopTick = -1, firstRingTick = -1, firstEmissionTick = -1;
        public float hangTrueX, hangTrueY;
        public int swaySamples, positiveSpeedTicks;
        public bool swayCovered;
        public float swayResidual = -1f;
        // parent only: the semicircle bullets in real fire order, and the parent tick each group left on.
        public readonly List<TankTreaderBullet> semicircles = new List<TankTreaderBullet>();
        public readonly List<int> emissionTicks = new List<int>();
        public int observedSemicircleCount, observedRingFastCount, observedRingSlowCount;
        // parent only: its own clock's deceleration facts.
        public int firstZeroSpeedTick = -1;
    }

    // One real hit: the game's own damage landing on a player, latched at Projectile.HandleDamage and only
    // counted once the player's HealthHaver really takes the call.
    private sealed class TankTreaderHit
    {
        public uint worldId;
        public string kind;
        public string peer;
        public float damage, requestedDamage, configuredDamage;
        public int tick, round, count;
    }

    private sealed class TankTreaderPendingHit
    {
        public Projectile projectile;
        public HealthHaver healthHaver;
        public float healthBefore;
        public PlayerController player;
    }

    // A HandleDamage that latched on a peer but whose ApplyDamage never produced a health drop. It is
    // published so the two peers' damage application can be compared by world id; no verdict is drawn.
    private sealed class TankTreaderUnapplied
    {
        public uint worldId;
        public string kind;
        public string peer;
        public float requestedDamage, landed;
        public bool healthDeltaReadable;
        public int tick;
    }

    // What the ORIGINAL's own Fire call carried. Set by the prefix, consumed by OnTankTreaderSpawned
    // (which the engine calls from inside that same Fire call) and cleared by the postfix.
    private sealed class TankTreaderFireInfo
    {
        public Bullet firing;
        public Direction direction;
        public Speed speed;
        public Bullet subBullet;
        public bool manualControl, emitterLive, emitterReadable;
        public int tick;
        public Vector2 position;
        public float aimAtCall = float.NaN;
    }

    private readonly Dictionary<Bullet, TankTreaderBullet> tankTreaderBullets = new Dictionary<Bullet, TankTreaderBullet>();
    private readonly Dictionary<Transform, TankTreaderRun> tankTreaderSources = new Dictionary<Transform, TankTreaderRun>();
    private readonly List<TankTreaderRun> tankTreaderRuns = new List<TankTreaderRun>();
    private readonly List<Dictionary<string, object>> tankTreaderChecks = new List<Dictionary<string, object>>();
    private readonly List<string> tankTreaderBankScan = new List<string>();
    private readonly List<TankTreaderHit> tankTreaderHits = new List<TankTreaderHit>();
    private readonly List<TankTreaderUnapplied> tankTreaderUnappliedHits = new List<TankTreaderUnapplied>();
    private readonly List<TankTreaderPendingHit> tankTreaderPendingHits = new List<TankTreaderPendingHit>();
    private BulletScriptSource tankTreaderInitializing;
    private TankTreaderRun tankTreaderPendingRun;
    private static TankTreaderFireInfo tankTreaderFire;
    private AIActor tankTreaderActor;
    private AIActor tankTreaderPrefabToSpawn;
    private AIBulletBank tankTreaderBank;
    private string tankTreaderMatchedEntry, tankTreaderHarnessReason;
    private int tankTreaderBankMatches, tankTreaderBankScanned, tankTreaderBankNoHealth;
    private bool tankTreaderRunning, tankTreaderMotion, tankTreaderValidated, tankTreaderPassed, tankTreaderHarnessFailed;
    private bool tankTreaderUncovered;
    private readonly List<string> tankTreaderUncoveredItems = new List<string>();
    private int tankTreaderUnbound, tankTreaderDuplicates, tankTreaderRunsRun, tankTreaderUnended;
    private float tankTreaderStarted, tankTreaderObservedSeconds;
    // The separately-answered conclusion groups. The two phases the ticket names each carry their own
    // verdict, so a run that reached only one of them cannot pass the other.
    private readonly Dictionary<string, List<Dictionary<string, object>>> tankTreaderGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> tankTreaderUnobserved = new List<string>();
    private readonly List<string> tankTreaderGroupOrder = new List<string>(new string[]
        { "objectExists", "emitterPhase", "ringPhase", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> tankTreaderRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> tankTreaderHostIds = new List<uint>();
    private int tankTreaderRemoteReceived, tankTreaderRemoteMissingProjectile, tankTreaderRemoteMissingSprite;
    private int tankTreaderRemoteRendererDisabled, tankTreaderRemoteOnScreen, tankTreaderRemoteSampled;
    private int tankTreaderRemoteRowsDropped;
    // The client's own arrival timeline: how many distinct frames a replica was FIRST seen on, and the
    // span between the first and the last of those frames. It is the only phase-relevant thing the client
    // itself can observe, because it keeps no shot records at all.
    private int tankTreaderClientArrivalFrames, tankTreaderClientFirstArrival = -1, tankTreaderClientLastArrival = -1;
    // The id cap must never truncate a legitimate run: one complete original script produces 1 parent +
    // 9 emission groups of 12 + 72 ring bullets = 181 ids at most, and the observed emission count is
    // published rather than assumed. The worst case the wrapper admits is 8 complete overlapping scripts,
    // i.e. 8 * 181 = 1448 ids, so the cap is 4096 and any truncation is counted and reported through the
    // peersSync group instead of being silent.
    private const int TankTreaderRemoteMaximumIds = 4096;
    private readonly List<uint> tankTreaderRemoteIdCapDroppedIds = new List<uint>();
    private const int TankTreaderRemoteMaximumSamples = 2400;
    private int tankTreaderNonFiniteMeasurements;
    private int tankTreaderWindowFrames, tankTreaderWindowBulletFrames, tankTreaderWindowPeakBullets;
    private bool tankTreaderVolleyCoveredWindow;
    private readonly List<Dictionary<string, object>> tankTreaderInFireCaptures = new List<Dictionary<string, object>>();
    private float tankTreaderNextCaptureAt;
    private const int TankTreaderInFireCaptureLimit = 4;
    private const float TankTreaderInFireCaptureSpacing = 8f;
    private bool tankTreaderSawRoomCameraCertificate;
    private int tankTreaderCameraFixtureFrames, tankTreaderCameraNativeFrames;
    private bool tankTreaderCaptureRequested;
    private int tankTreaderCaptureFailed;
    private int tankTreaderHitUnbound, tankTreaderHitNotApplied, tankTreaderApplyDepth, tankTreaderHitReentrantCalls, tankTreaderHitUnlatched;
    private string tankTreaderGroup = "objectExists";

    // The number of complete original scripts the wrapper may ask for. The original's own script draws no
    // randomness at all, so this is a load budget rather than a reseed budget.
    private const int TankTreaderMaximumScripts = 8;
    // The published spacing between the starts of complete original scripts in a Performance run. Each
    // script's own life is 180 + 300 parent ticks plus the ring's flight, so a 1.25 s spacing makes
    // consecutive scripts really overlap while staying well inside every script's own lifetime.
    private const float TankTreaderScriptSpacingSeconds = 1.25f;
    // After the measured window closes the world is given this long to drain, so a bullet still in flight
    // when the window ended is not read as a bullet that never ended. The bound is published; a bullet
    // that outlives it is counted and named, never silently dropped.
    private const float TankTreaderDrainSeconds = 8f;
    // How long a single complete original script is given to run to its own end. The parent lives
    // 180 + 300 ticks (8.0 s on the script's own 60 Hz clock) before its 72-shot ring, and the slow ring
    // needs its own 30-tick speed change plus a flight to a wall; 30 s is a bound on the harness, not a
    // property of the product.
    private const float TankTreaderScriptSeconds = 30f;

    private static readonly FieldInfo TankTreaderEmitterField =
        AccessTools.Field(typeof(TankTreaderAreaDenial1.HugeBullet), "m_fireSemicircles");
    private static readonly FieldInfo TankTreaderSpeedChangeNewSpeedField =
        AccessTools.Field(typeof(SpeedChangingBullet), "m_newSpeed");
    private static readonly FieldInfo TankTreaderSpeedChangeTermField =
        AccessTools.Field(typeof(SpeedChangingBullet), "m_term");

    private bool TankTreaderMode
    {
        get { return projectileInstanceId == TankTreaderInstanceId; }
    }

    private void InstallTankTreaderDiagnostics(Harmony observation)
    {
        if (!TankTreaderMode) return;
        tankTreaderMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // Bind each BulletScriptSource to the run it belongs to. BulletScriptSource.Initialize assigns
        // RootTransform before it calls Bullet.Initialize, and Bullet.Fire copies RootTransform onto the
        // root's own child, so the parent is bound through the same map the sibling entries use.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderBeforeInitialize"));
        // Every bullet of this ticket is produced by a real Fire call. The prefix records what the
        // original's own call really carried; OnTankTreaderSpawned (invoked from inside that same Fire
        // call) turns it into a record, so a bullet is attributed to its kind and to the bullet that fired
        // it by the engine's own call path rather than by proximity or by a name read out of the source.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderBeforeTermination"));
        // Installed in both measurements: the product removes a destroyed projectile from its id map, so a
        // Performance run that only read the id at termination could find nothing and publish 0. Resolving
        // it every tick keeps the authority's read-back alive while the bullet still exists. The parent's
        // own live emitter flag and its two phase clocks are read here as well, BEFORE the Motion guard,
        // because they are part of the ticket's native condition under load too.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderAfterTick"));
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderBeforeHandleDamage"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "TankTreaderAfterApplyDamage"));
    }

    // ---- damage boundary (the same two boundaries the sibling entries use) ----

    public static void TankTreaderBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody, PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tankTreaderRunning || __instance == null || player == null || rigidbody == null) return;
        p.tankTreaderPendingHits.Add(new TankTreaderPendingHit
        {
            projectile = __instance,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth(),
            player = player
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage. The match is CALL-SCOPED, not "newest latch on this HealthHaver": ApplyDamageDirectional
    // runs OnLostArmor/OnDamaged/OnHealthChanged/death callbacks in the middle of its own subtraction, and
    // any of them can re-enter ApplyDamage on the same HealthHaver.
    public static void TankTreaderAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tankTreaderRunning || __instance == null) return;
        if (p.tankTreaderApplyDepth > 0) { p.tankTreaderHitReentrantCalls++; return; }
        p.tankTreaderApplyDepth++;
        int match = -1;
        for (int i = p.tankTreaderPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.tankTreaderPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0)
        {
            p.tankTreaderApplyDepth--;
            p.tankTreaderHitUnlatched++;
            return;
        }
        TankTreaderPendingHit pending = p.tankTreaderPendingHits[match];
        p.tankTreaderPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.tankTreaderApplyDepth--;
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f) p.RecordTankTreaderHit(pending.projectile, landed, damage);
        else
        {
            p.tankTreaderHitNotApplied++;
            p.RecordTankTreaderUnappliedHit(pending.projectile, damage, landed, finite);
        }
    }

    private void RecordTankTreaderUnappliedHit(Projectile projectile, float requestedDamage, float landed, bool finite)
    {
        uint id = projectile == null ? 0 : TankTreaderProjectileIdOf(projectile);
        TankTreaderUnapplied unapplied = new TankTreaderUnapplied
        {
            worldId = id,
            kind = TankTreaderKindOfProjectile(projectile),
            peer = role,
            requestedDamage = requestedDamage,
            landed = finite ? landed : float.NaN,
            healthDeltaReadable = finite,
            tick = projectile != null && projectile.braveBulletScript != null
                && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
                : Time.frameCount
        };
        tankTreaderUnappliedHits.Add(unapplied);
        Log("TANKTREADER-UNAPPLIED-HIT peer=" + role + " worldId=" + id + " kind=" + unapplied.kind
            + " tick=" + unapplied.tick + " requested=" + requestedDamage
            + " landed=" + (finite ? landed.ToString(CultureInfo.InvariantCulture) : "unreadable"));
    }

    private void RecordTankTreaderHit(Projectile projectile, float appliedDamage, float requestedDamage)
    {
        uint id = TankTreaderProjectileIdOf(projectile);
        if (id == 0) { tankTreaderHitUnbound++; return; }
        string kind = TankTreaderKindOfProjectile(projectile);
        int round = tankTreaderRuns.Count == 0 ? -1 : tankTreaderRuns[tankTreaderRuns.Count - 1].round;
        TankTreaderHit hit = null;
        foreach (TankTreaderHit candidate in tankTreaderHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new TankTreaderHit
            {
                worldId = id,
                kind = kind,
                peer = role,
                damage = appliedDamage,
                requestedDamage = requestedDamage,
                configuredDamage = projectile == null || projectile.baseData == null ? 0f : projectile.baseData.damage,
                round = round
            };
            tankTreaderHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        if (hit.tick <= 0) hit.tick = role == "A" && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
            : Time.frameCount;
    }

    // The kind of a projectile this peer really holds, answered from this peer's own records. A projectile
    // that is none of this ticket's recorded bullets is reported as unattributed rather than guessed at:
    // the client keeps no shot records at all, so returning a kind here would fabricate one.
    private string TankTreaderKindOfProjectile(Projectile projectile)
    {
        if (projectile != null && projectile.braveBulletScript != null && projectile.braveBulletScript.bullet != null)
        {
            TankTreaderBullet record;
            if (tankTreaderBullets.TryGetValue(projectile.braveBulletScript.bullet, out record) && record != null)
                return record.kind;
        }
        return "unattributed";
    }

    // ---- Harmony callbacks ----

    public static void TankTreaderBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.tankTreaderRunning || p.tankTreaderInitializing == null
            || p.tankTreaderPendingRun == null) return;
        if (__instance.GetType() != typeof(TankTreaderAreaDenial1)) return;
        p.tankTreaderSources[p.tankTreaderInitializing.transform] = p.tankTreaderPendingRun;
        p.tankTreaderPendingRun = null;
    }

    public static void TankTreaderBeforeFire(Bullet __instance, Direction direction, Speed speed, Bullet bullet)
    {
        if (__instance == null) return;
        TankTreaderFireInfo info = new TankTreaderFireInfo();
        info.firing = __instance;
        info.direction = direction;
        info.speed = speed;
        info.subBullet = bullet;
        info.tick = __instance.Tick;
        info.position = __instance.Position;
        info.manualControl = __instance.ManualControl;
        // The original's own m_fireSemicircles lives only on its own HugeBullet; the flag that separated
        // the emitter's group from the final fast ring is read off the live object right here.
        if (__instance is TankTreaderAreaDenial1.HugeBullet && TankTreaderEmitterField != null)
        {
            try
            {
                info.emitterLive = (bool)TankTreaderEmitterField.GetValue(__instance);
                info.emitterReadable = true;
            }
            catch (Exception) { info.emitterReadable = false; }
        }
        // The aim direction the original's own Direction(DirectionType.Aim) resolves to. Fire evaluates it
        // against the firing bullet's own position, which is still the parent's at this point, so the
        // read-only re-derivation below is exactly the quantity the original used.
        if (__instance.BulletManager != null)
            info.aimAtCall = (__instance.BulletManager.PlayerPosition() - __instance.Position).ToAngle();
        tankTreaderFire = info;
    }

    public static void TankTreaderAfterFire()
    {
        tankTreaderFire = null;
    }

    public static void TankTreaderBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordTankTreaderTermination(deadBullet, "script_vanish");
    }

    public static void TankTreaderBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordTankTreaderTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordTankTreaderTermination(Bullet bullet, string reason)
    {
        TankTreaderBullet record;
        if (!tankTreaderRunning || bullet == null || !tankTreaderBullets.TryGetValue(bullet, out record)) return;
        RefreshTankTreaderId(record);
        // A script Vanish and a genuine air expiry both report DieInAir through HandleBulletDestruction, so
        // only the native DestroyType can tell them apart and it always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            record.nativeTermination = reason.Substring("native_termination:".Length);
            record.termination = reason;
        }
        if (record.endTick < 0)
        {
            record.endTick = bullet.Tick;
            if (record.termination == null) record.termination = reason;
        }
    }

    // The kind of a bullet, decided from what the ORIGINAL's own Fire call really carried: the sub-Bullet
    // instance it passed and the firing bullet's own live state. A class name is never read out of the
    // source text.
    private static string TankTreaderKindOf(Bullet bullet, TankTreaderFireInfo info)
    {
        if (bullet == null || info == null) return null;
        if (info.subBullet is TankTreaderAreaDenial1.HugeBullet) return TankTreaderKindParent;
        if (info.subBullet is SpeedChangingBullet) return TankTreaderKindRingSlow;
        if (info.subBullet != null) return null;
        // No sub-Bullet: the emitter's own groups and the fast ring both fire a plain Bullet. They are told
        // apart by the firing parent's own live emitter state, which is true for the whole emitter and
        // false by the time the ring is fired. A firing HugeBullet whose flag could not be read yields no
        // kind at all, so a missing field fails loudly as a harness gap instead of silently reclassifying a
        // whole emission group as ring bullets.
        if (info.firing is TankTreaderAreaDenial1.HugeBullet && !info.emitterReadable) return null;
        if (info.emitterReadable && info.emitterLive) return TankTreaderKindSemicircle;
        if (info.manualControl && !info.emitterLive) return TankTreaderKindRingFast;
        return null;
    }

    private void OnTankTreaderSpawned(Bullet bullet, Projectile projectile)
    {
        if (!tankTreaderRunning || bullet == null || projectile == null) return;
        if (tankTreaderBullets.ContainsKey(bullet)) { tankTreaderDuplicates++; return; }
        TankTreaderFireInfo info = tankTreaderFire;
        string kind = TankTreaderKindOf(bullet, info);
        if (kind == null) { tankTreaderUnbound++; return; }
        TankTreaderRun run = null;
        TankTreaderBullet parent = null;
        if (kind == TankTreaderKindParent)
        {
            if (bullet.RootTransform != null) tankTreaderSources.TryGetValue(bullet.RootTransform, out run);
        }
        else
        {
            Bullet firing = info == null ? null : info.firing;
            if (firing != null)
            {
                TankTreaderBullet firingRecord;
                if (tankTreaderBullets.TryGetValue(firing, out firingRecord) && firingRecord != null)
                {
                    parent = firingRecord;
                    run = firingRecord.run;
                }
            }
        }
        if (run == null) { tankTreaderUnbound++; return; }
        AIBulletBank.Entry bankEntry = tankTreaderBank == null ? null : tankTreaderBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        TankTreaderBullet record = new TankTreaderBullet
        {
            bullet = bullet,
            projectile = projectile,
            run = run,
            kind = kind,
            ordinal = TankTreaderKindOrdinal(run, kind),
            // `Bullet.BankName` is left null on the emitter and ring paths, and AIBulletBank.GetBullet falls
            // back to the literal "default" entry in that case, so the key the game really resolved this
            // bullet through is that fallback -- not the null field, and not the prefab name.
            bankKey = string.IsNullOrEmpty(bullet.BankName) ? "default" : bullet.BankName,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            spawnTick = bullet.Tick,
            prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = String.Join(";", components.ToArray()),
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled
        };
        if (info != null)
        {
            record.fireTick = info.tick;
            record.fireSpeedArgument = info.speed == null ? float.NaN : info.speed.speed;
            record.fireDirectionArgument = info.direction == null ? float.NaN : info.direction.direction;
            record.fireDirectionType = info.direction == null ? null : info.direction.type.ToString();
            record.subBulletType = info.subBullet == null ? null : info.subBullet.GetType().FullName;
            record.fireManualControl = info.manualControl;
            record.fireEmitterLive = info.emitterLive;
            record.fireEmitterReadable = info.emitterReadable;
            record.fireAimAtCall = info.aimAtCall;
            record.fireParentX = info.position.x;
            record.fireParentY = info.position.y;
            if (info.subBullet != null && info.subBullet is SpeedChangingBullet)
                ReadTankTreaderSpeedChange(record, info.subBullet);
        }
        if (kind == TankTreaderKindSemicircle)
        {
            record.semicircleIndex = Mathf.RoundToInt(record.direction / TankTreaderSemicircleStep);
            record.semicirclePhase = TankTreaderSemicirclePhase(record.semicircleIndex);
        }
        run.bullets.Add(record);
        tankTreaderBullets.Add(bullet, record);
        if (kind == TankTreaderKindParent) run.parent = record;
        else if (parent != null && kind == TankTreaderKindSemicircle) parent.semicircles.Add(record);
        // #60 F1: the original fires its own final double ring from the very Top() segment that Vanishes the
        // parent (decompiled/TankTreaderAreaDenial1.cs:40-48), so after that Fire call the parent never gets
        // another DoTick postfix and ObserveTankTreaderParent -- which reads these clocks off the parent's own
        // next tick -- could never see the ring at all. The ring is therefore counted and stamped here, at the
        // spawn the original's own Fire call really produced, on the same +1 clock the semicircle's own
        // firstEmissionTick uses: a shot whose Fire call ran on the parent's tick N is observed on the
        // parent's own tick N + 1. The tick path in ObserveTankTreaderParent stays as the fallback for a run
        // whose parent really does take another DoTick; it never overwrites a clock stamped here.
        if ((kind == TankTreaderKindRingFast || kind == TankTreaderKindRingSlow) && run.parent != null)
        {
            if (kind == TankTreaderKindRingFast) run.parent.observedRingFastCount++;
            else run.parent.observedRingSlowCount++;
            if (run.parent.firstRingTick < 0)
            {
                int ringFireTick = info == null ? bullet.Tick : info.tick;
                run.parent.firstRingTick = ringFireTick + 1;
                Log("TANKTREADER ring tick=" + run.parent.firstRingTick + " fireTick=" + ringFireTick
                    + " fast=" + run.parent.observedRingFastCount + " slow=" + run.parent.observedRingSlowCount
                    + " hangStart=" + run.parent.hangStartTick + " emitterStop=" + run.parent.emitterStopTick);
            }
        }
        projectile.OnDestruction += delegate(Projectile ending) {
            if (tankTreaderRunning && record.endTick < 0) record.endTick = bullet.Tick;
        };
        Log("TANKTREADER spawn round=" + run.round + " kind=" + kind + " ordinal=" + record.ordinal
            + " bank=" + record.bankKey + " type=" + bullet.GetType().Name + " prefab=" + record.prefab
            + " size=" + record.width + "x" + record.height + " damage=" + record.damage
            + " direction=" + record.direction + " speed=" + record.speed
            + " fireTick=" + record.fireTick + " fireSpeedArg=" + record.fireSpeedArgument
            + " sub=" + record.subBulletType + " manual=" + record.fireManualControl
            + " emitterReadable=" + record.fireEmitterReadable + " emitter=" + record.fireEmitterLive
            + " player=" + record.hitsPlayer + " tiles=" + record.hitsTiles);
    }

    // The engine's own SpeedChangingBullet the original passed for the slow ring. Its two private fields
    // are read off the live instance, so the assertion that the ring really accelerates 8 -> 12 over 30
    // ticks rests on the object the original constructed rather than on a re-statement of the source.
    private static void ReadTankTreaderSpeedChange(TankTreaderBullet record, Bullet sub)
    {
        if (record == null || sub == null) return;
        try
        {
            if (TankTreaderSpeedChangeNewSpeedField == null || TankTreaderSpeedChangeTermField == null) return;
            record.speedChangeNewSpeed = (float)TankTreaderSpeedChangeNewSpeedField.GetValue(sub);
            record.speedChangeTerm = (int)TankTreaderSpeedChangeTermField.GetValue(sub);
            record.speedChangeReadable = true;
        }
        catch (Exception) { record.speedChangeReadable = false; }
    }

    private static int TankTreaderKindOrdinal(TankTreaderRun run, string kind)
    {
        int count = 0;
        foreach (TankTreaderBullet record in run.bullets) if (record.kind == kind) count++;
        return count;
    }

    // The original's own group membership: i / 4 % 3, with i the bullet's own direction index.
    private static int TankTreaderSemicirclePhase(int index)
    {
        if (index < 0) return -1;
        return (index / TankTreaderSemicircleRunLength) % TankTreaderSemicirclePhases;
    }

    private static List<int> TankTreaderPhaseIndices(int phase)
    {
        List<int> indices = new List<int>();
        for (int i = 0; i < TankTreaderSemicircleDirections; i++)
            if (TankTreaderSemicirclePhase(i) == phase) indices.Add(i);
        return indices;
    }

    // The distinct fire ticks of one kind inside a run, ascending. All the bullets of one original Fire
    // sequence share the firing bullet's own tick, so this is the run's own emission (or ring) timeline
    // read straight off the records instead of being inferred from a time window.
    private static List<int> TankTreaderFireTicks(TankTreaderRun run, string kind)
    {
        List<int> ticks = new List<int>();
        foreach (TankTreaderBullet record in run.bullets)
        {
            if (record.kind != kind || record.fireTick < 0) continue;
            if (!ticks.Contains(record.fireTick)) ticks.Add(record.fireTick);
        }
        ticks.Sort();
        return ticks;
    }

    private static List<TankTreaderBullet> TankTreaderAtFireTick(TankTreaderRun run, string kind, int fireTick)
    {
        List<TankTreaderBullet> shots = new List<TankTreaderBullet>();
        foreach (TankTreaderBullet record in run.bullets)
            if (record.kind == kind && record.fireTick == fireTick) shots.Add(record);
        return shots;
    }

    public static void TankTreaderAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        TankTreaderBullet record;
        if (p == null || !p.tankTreaderRunning
            || !p.tankTreaderBullets.TryGetValue(__instance, out record) || __instance.Destroyed) return;
        p.RefreshTankTreaderId(record);
        // The parent's own phase clocks are read in BOTH measurements, before the Motion guard: the
        // emitter's own stop tick and the ring tick are part of this ticket's native condition under load
        // too, not only of the per-tick picture.
        if (record.kind == TankTreaderKindParent) p.ObserveTankTreaderParent(record, __instance);
        if (!p.tankTreaderMotion) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= record.sampledTicks) return;
        TankTreaderSample sample = new TankTreaderSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            manualControl = __instance.ManualControl
        };
        if (record.kind == TankTreaderKindParent)
        {
            sample.emitterLive = p.ReadTankTreaderEmitter(record);
            p.ScoreTankTreaderSway(record, sample);
        }
        record.motion.Add(sample);
        record.samples++;
        record.sampledTicks = tick;
    }

    // The original's own m_fireSemicircles, read off the live parent.
    private bool ReadTankTreaderEmitter(TankTreaderBullet record)
    {
        if (record == null || record.bullet == null || TankTreaderEmitterField == null) return false;
        try { return (bool)TankTreaderEmitterField.GetValue(record.bullet); }
        catch (Exception) { return false; }
    }

    // The parent's own two phase clocks, all read off the live object:
    //   * hangStartTick is the first tick at which the original's own ManualControl was observed set, which
    //     is the tick its own hang index i ran 0 on. At i = 0 the original's own offset is
    //     0.12 * (0 / 300) * sin(0) = 0, so the position observed on that very tick IS the truePosition the
    //     whole sway is anchored on -- no separate anchor has to be invented.
    //   * emitterStopTick is the first tick after that at which its own m_fireSemicircles was observed
    //     false, which is the original's own strict i > HugeBulletHangTime - 45f write.
    //   * firstRingTick is the first tick at which its own final ring was already in the world.
    private void ObserveTankTreaderParent(TankTreaderBullet record, Bullet bullet)
    {
        int tick = bullet.Tick;
        if (bullet.ManualControl && record.hangStartTick < 0)
        {
            record.hangStartTick = tick;
            record.hangTrueX = bullet.Position.x;
            record.hangTrueY = bullet.Position.y;
        }
        if (record.hangStartTick >= 0 && record.emitterStopTick < 0 && !ReadTankTreaderEmitter(record))
            record.emitterStopTick = tick;
        if (record.semicircles.Count > record.observedSemicircleCount)
        {
            int added = record.semicircles.Count - record.observedSemicircleCount;
            record.observedSemicircleCount = record.semicircles.Count;
            record.emissionTicks.Add(tick);
            if (record.firstEmissionTick < 0) record.firstEmissionTick = tick;
            Log("TANKTREADER emission tick=" + tick + " added=" + added + " total=" + record.semicircles.Count);
        }
        int fast = 0, slow = 0;
        foreach (TankTreaderBullet child in record.run.bullets)
        {
            if (child.kind == TankTreaderKindRingFast) fast++;
            else if (child.kind == TankTreaderKindRingSlow) slow++;
        }
        record.observedRingFastCount = fast;
        record.observedRingSlowCount = slow;
        if ((fast + slow) > 0 && record.firstRingTick < 0)
        {
            record.firstRingTick = tick;
            Log("TANKTREADER ring tick=" + tick + " fast=" + fast + " slow=" + slow
                + " hangStart=" + record.hangStartTick + " emitterStop=" + record.emitterStopTick);
        }
        // The deceleration's own landing tick, on the parent's own clock. The ChangeSpeed task runs one
        // increment per DoTick starting from the tick the script was started on, so this is the original's
        // own 180-step ramp arriving at 0, not a threshold fitted to the samples.
        if (record.firstZeroSpeedTick < 0 && tick >= 1 && bullet.Speed <= .0001f)
            record.firstZeroSpeedTick = tick;
    }

    // The original's own sway, evaluated from the OBSERVED hang anchor and hang index and compared with
    // the position the live bullet really reported. Nothing here is fitted to the samples it scores.
    private void ScoreTankTreaderSway(TankTreaderBullet record, TankTreaderSample sample)
    {
        if (record.hangStartTick < 0 || !sample.manualControl) return;
        int i = sample.tick - record.hangStartTick;
        float predictedX = record.hangTrueX + TankTreaderSwayAmplitude * ((float)i / TankTreaderHangTicks)
            * Mathf.Sin((float)i / TankTreaderSwayArgumentDivisor * Mathf.PI);
        sample.swayOffsetX = sample.x - record.hangTrueX;
        sample.swayOffsetY = sample.y - record.hangTrueY;
        sample.predictedSwayX = predictedX - record.hangTrueX;
        sample.predictedSwayY = 0f;
        record.swaySamples++;
    }

    private void RefreshTankTreaderId(TankTreaderBullet record)
    {
        if (record.worldId != 0 || record.projectile == null) return;
        record.worldId = TankTreaderProjectileIdOf(record.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns hostProjectileIds and
    // the client owns remoteProjectileIds. Reading the authority map on the client resolves nothing, so the
    // correct map is selected by role instead of hardcoding the authority's.
    private uint TankTreaderProjectileIdOf(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void TankTreaderCheck(bool passed, string name)
    {
        tankTreaderChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!tankTreaderGroups.TryGetValue(tankTreaderGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            tankTreaderGroups.Add(tankTreaderGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("TANKTREADER-CHECK " + passed + " " + name);
    }

    private void TankTreaderGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!tankTreaderGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            tankTreaderGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        tankTreaderChecks.Add(new Dictionary<string, object> { { "name", group + ": " + name }, { "passed", passed } });
        Log("TANKTREADER-GROUP-" + group + " " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and never
    // folded into the pass/fail checks.
    private void TankTreaderHarnessFailure(string reason)
    {
        tankTreaderHarnessFailed = true;
        if (tankTreaderHarnessReason == null) tankTreaderHarnessReason = reason;
        Log("TANKTREADER-HARNESS-FAILURE " + reason);
    }

    private readonly List<string> tankTreaderUncoveredGroups = new List<string>();

    // An uncovered boundary is recorded by name and, unlike a mere absent observation, it is tied to the
    // group whose required condition it was: the ticket demands this behaviour, the run did not produce it,
    // so that group's verdict is false and the run cannot read as a pass.
    private void TankTreaderUncovered(string name, string why)
    {
        tankTreaderUncovered = true;
        tankTreaderUncoveredItems.Add(name + " -- " + why);
        tankTreaderUncoveredGroups.Add(tankTreaderGroup + ": " + name);
        Log("TANKTREADER-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger than an uncovered one: an observation this harness was REQUIRED to
    // take was not taken. It is named with the group that needed it and it makes the verdict false.
    private void TankTreaderUnobserved(string group, string name, string why)
    {
        tankTreaderUnobserved.Add(group + ": " + name + " -- " + why);
        Log("TANKTREADER-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private bool TankTreaderFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        tankTreaderNonFiniteMeasurements++;
        return false;
    }

    // ---- per-frame sampler ----

    private void ObserveTankTreaderFrame()
    {
        if (!tankTreaderRunning) return;
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            tankTreaderWindowFrames++;
            tankTreaderWindowPeakBullets = Math.Max(tankTreaderWindowPeakBullets, alive);
            if (alive > 0) tankTreaderWindowBulletFrames++;
        }
        // The whole-room camera fixture's own ownership state, read from the fixture rather than assumed
        // from the launch argument.
        if (roomCameraEnabled)
        {
            tankTreaderSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) tankTreaderCameraFixtureFrames++;
            else tankTreaderCameraNativeFrames++;
        }
        Camera camera = ShotgrubCamera();
        float size, aspect;
        Vector3 position;
        ShotgrubCameraGeometry(camera, out size, out aspect, out position);
        foreach (TankTreaderBullet record in tankTreaderBullets.Values)
        {
            if (record.projectile == null || record.endTick >= 0) continue;
            record.screenSamples++;
            if (!record.cameraSampled)
            {
                record.cameraSampled = true;
                record.cameraAvailable = camera != null;
                record.cameraOrthographicSize = size;
                record.cameraAspect = aspect;
                record.cameraPosition = position;
            }
            bool onScreen = ShotgrubOnScreen(camera, record.projectile.transform.position);
            if (onScreen)
            {
                record.onScreenSamples++;
                if (record.firstOnScreenTick < 0) record.firstOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
                record.lastOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
            }
        }
        if (role == "B") ObserveTankTreaderReplicas(camera);
    }

    // Role B's real, by-id validation of the replicas it actually received. A replica whose Projectile is
    // not created yet (or already destroyed) is a genuine "not observed" state and is recorded as such,
    // never counted as a pass.
    private void ObserveTankTreaderReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in tankTreaderRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    // The id cap is a driver budget, not a property of the product, so hitting it is
                    // recorded as a distinct truncation and answered by the peersSync verdict below. It must
                    // never be a silent skip.
                    if (tankTreaderRemoteRows.Count >= TankTreaderRemoteMaximumIds)
                    {
                        tankTreaderRemoteRowsDropped++;
                        if (!tankTreaderRemoteIdCapDroppedIds.Contains(id)) tankTreaderRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    tankTreaderRemoteRows.Add(row);
                    tankTreaderRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    tankTreaderRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    tankTreaderRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) tankTreaderRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                tankTreaderRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // The per-replica position series is bounded and the bound is published, so a truncated
                // series is visible instead of pretending the sampling window was the whole flight.
                if (positions.Count < TankTreaderRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", ShotgrubOnScreen(camera, world)));
                else tankTreaderRemoteRowsDropped++;
                if (ShotgrubOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    tankTreaderRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("TANKTREADER replica observation error=" + error); }
    }

    // The in-fire capture is gated on the world really holding a projectile at the request frame, so a
    // burst can never photograph an empty arena.
    private bool TankTreaderCaptureDue()
    {
        if (!tankTreaderRunning || tankTreaderInFireCaptures.Count >= TankTreaderInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < tankTreaderNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureTankTreaderInFire(string volleyTag)
    {
        if (!tankTreaderRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = TankTreaderAliveIds();
        string name = "tanktreader-fire-" + role + "-" + volleyTag + "-"
            + (tankTreaderInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        // The spacing is re-armed at the request, so a slow capture cannot tighten the burst.
        tankTreaderNextCaptureAt = Time.realtimeSinceStartup + TankTreaderInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { tankTreaderCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            // The sidecar metadata belongs to the request, not to the asynchronous PNG: the picture may be
            // taken on a later frame, and this row never claims otherwise.
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        tankTreaderInFireCaptures.Add(row);
        tankTreaderCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("TANKTREADER capture error=" + error); tankTreaderCaptureFailed++; yield break; }
        Log("TANKTREADER-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = ShotgrubFileHash(path); }
            catch (Exception) { }
        }
        else tankTreaderCaptureFailed++;
        Log("TANKTREADER-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private List<uint> TankTreaderAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (TankTreaderBullet record in tankTreaderBullets.Values)
                if (record.worldId != 0 && record.endTick < 0 && !ids.Contains(record.worldId)) ids.Add(record.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in tankTreaderRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // ---- bank discovery ----

    // TankTreaderAreaDenial1 has zero referencers in decompiled/, so the only honest way to find the actor
    // that carries its bank is to ask the live database for a prefab whose real bank exposes the
    // "hugeBullet" key with a non-null BulletObject and a health haver. No GUID is guessed.
    private bool DiscoverTankTreaderBank(out string problem)
    {
        problem = null;
        tankTreaderBankScan.Clear();
        tankTreaderPrefabToSpawn = null;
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
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original Top() dereferences the bank without a null check before it fires anything, so a
            // prefab without a health haver would only produce an NRE far from its cause.
            if (prefab.healthHaver == null) { tankTreaderBankNoHealth++; continue; }
            if (!TankTreaderHasBankKey(prefab.bulletBank, TankTreaderParentBankKey)) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        tankTreaderBankScanned = scanned;
        tankTreaderBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes the bank key hugeBullet with a non-null BulletObject.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            tankTreaderBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        tankTreaderMatchedEntry = candidates[0].Key;
        tankTreaderPrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool TankTreaderHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // ---- the script run ----

    // One complete original script, started but not waited on: the engine drives it from here, exactly as
    // it drives every other native BulletScriptSource. The script's own Top() is never re-implemented and
    // the probe never calls Fire.
    private TankTreaderRun StartTankTreaderScript(int round, int seed)
    {
        TankTreaderRun run = new TankTreaderRun { round = round, seed = seed };
        tankTreaderRuns.Add(run);
        GameObject obj = new GameObject("etgm-tanktreader-source-" + round);
        run.sourceObject = obj;
        obj.transform.position = tankTreaderActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = tankTreaderBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(TankTreaderAreaDenial1).AssemblyQualifiedName
        };
        tankTreaderInitializing = source;
        tankTreaderPendingRun = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { tankTreaderInitializing = null; tankTreaderPendingRun = null; }
        tankTreaderRunsRun = round + 1;
        Log("TANKTREADER script round=" + round + " seed=" + seed + " bulletsAtStart=" + run.bullets.Count);
        return run;
    }

    private static bool TankTreaderRunEnded(TankTreaderRun run)
    {
        if (run == null) return false;
        foreach (TankTreaderBullet record in run.bullets) if (record.endTick < 0) return false;
        return true;
    }

    private static bool TankTreaderRunReachedRing(TankTreaderRun run)
    {
        return run != null && run.parent != null && run.parent.firstRingTick >= 0;
    }

    private IEnumerator TankTreaderChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the tanktreader entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requested = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = TankTreaderIssue;
            tankTreaderMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "tanktreader fixture arena is not established");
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
            RequestFixtureHealth();
            // The hit observation measures a real health DECREMENT, so the player must actually sit at its
            // maximum: ApplyDamageDirectional repairs an over-maximum health before any rejection guard, and
            // that repair would otherwise be read as a landed hit.
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so a health "
                    + "repair could be mistaken for damage; the hit observation is not usable");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // The shooter sits in one corner-quarter of the arena and the player in the opposite one, so the
            // parent's own 180-tick deceleration (about 9 units at the original's own speeds) stays inside
            // the room and the final ring is fired well away from the player: the ring is the ticket's own
            // 360-degree pattern, not a point-blank volley.
            Vector2 shooterPoint = center + new Vector2(6f, 8f);
            Vector2 playerPoint = center + new Vector2(-8f, -8f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverTankTreaderBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + tankTreaderBankScanned);
                yield break;
            }
            if (role == "A")
            {
                tankTreaderActor = AIActor.Spawn(tankTreaderPrefabToSpawn, shooterPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (tankTreaderActor == null || tankTreaderActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched tanktreader actor/bank could not be spawned");
                    yield break;
                }
                if (tankTreaderActor.behaviorSpeculator != null) tankTreaderActor.behaviorSpeculator.enabled = false;
                if (tankTreaderActor.aiShooter != null) tankTreaderActor.aiShooter.enabled = false;
                tankTreaderActor.State = AIActor.ActorState.Normal;
                tankTreaderActor.IsGone = false;
                // The original's own Direction(0f, DirectionType.Aim) asks the bank for the player position,
                // so the actor must really have the live player as its target -- otherwise the aim direction
                // is meaningless.
                tankTreaderActor.PlayerTarget = player;
                if (tankTreaderActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    yield break;
                }
                tankTreaderBank = tankTreaderActor.bulletBank;
                tankTreaderBank.OnBulletSpawned += OnTankTreaderSpawned;
                yield return Wait("TankTreader native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == tankTreaderActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("tanktreader-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("tanktreader-idle");
            BeginProjectileCasePhase(2);
            tankTreaderRunning = true;
            tankTreaderStarted = Time.realtimeSinceStartup;
            // The measured window opens BEFORE the first script starts and stays open while scripts keep
            // coming: the window is what must contain the bullets, not the other way round.
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("tanktreader-observers-ready");
            if (role == "A")
            {
                if (tankTreaderMotion)
                {
                    // Motion keeps exactly one complete original script and waits for it to reach its own
                    // ring and for every bullet it fired to end, so BOTH phases are really inside the
                    // window. Nothing is cropped to buy a shorter run.
                    TankTreaderRun single = StartTankTreaderScript(0, 1000003);
                    float bound = Time.realtimeSinceStartup + TankTreaderScriptSeconds;
                    while (Time.realtimeSinceStartup < bound)
                    {
                        if (TankTreaderRunReachedRing(single) && TankTreaderRunEnded(single)) break;
                        if (TankTreaderCaptureDue())
                        {
                            yield return StartCoroutine(CaptureTankTreaderInFire("motion"));
                            continue;
                        }
                        yield return null;
                    }
                    if (!TankTreaderRunReachedRing(single))
                        TankTreaderHarnessFailure("the single original script never reached its own final ring "
                            + "within " + TankTreaderScriptSeconds + " s, so the ring phase was never observed");
                }
                else
                {
                    // Performance starts the requested number of COMPLETE original scripts at a published
                    // spacing so they genuinely overlap. No script is cropped, no fire call is dropped and no
                    // effect is hidden; the spacing and the resulting peak are both published.
                    int wanted = Math.Max(1, Math.Min(requested, TankTreaderMaximumScripts));
                    if (requested > TankTreaderMaximumScripts)
                        TankTreaderHarnessFailure("requested " + requested + " complete scripts but this driver "
                            + "admits at most " + TankTreaderMaximumScripts
                            + "; the admitted count and the spacing are published");
                    float nextStart = Time.realtimeSinceStartup;
                    int started = 0;
                    while (started < wanted && Time.realtimeSinceStartup < until)
                    {
                        if (Time.realtimeSinceStartup >= nextStart)
                        {
                            StartTankTreaderScript(started, 1000003 + started * 7919);
                            started++;
                            nextStart = Time.realtimeSinceStartup + TankTreaderScriptSpacingSeconds;
                        }
                        if (TankTreaderCaptureDue())
                        {
                            yield return StartCoroutine(CaptureTankTreaderInFire("load"));
                            continue;
                        }
                        yield return null;
                    }
                    Log("TANKTREADER performance scripts started=" + started + " wanted=" + wanted
                        + " spacing=" + TankTreaderScriptSpacingSeconds);
                }
            }
            // The rest of the window is spent with bullets in the world.
            while (Time.realtimeSinceStartup < until)
            {
                if (TankTreaderCaptureDue())
                {
                    yield return StartCoroutine(CaptureTankTreaderInFire("tail"));
                    continue;
                }
                yield return null;
            }
            tankTreaderObservedSeconds = Time.realtimeSinceStartup - tankTreaderStarted;
            tankTreaderVolleyCoveredWindow = tankTreaderWindowBulletFrames > 0;
            // The drain: every bullet the original fired is given a published bound to reach its own end, so
            // a bullet still in flight when the window closed is never read as one that never terminates.
            float drainUntil = Time.realtimeSinceStartup + TankTreaderDrainSeconds;
            while (Time.realtimeSinceStartup < drainUntil)
            {
                bool alive = false;
                foreach (TankTreaderBullet record in tankTreaderBullets.Values) if (record.endTick < 0) alive = true;
                if (!alive) break;
                yield return null;
            }
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateTankTreader();
            WriteTankTreaderEvidence();
            yield return Barrier("tanktreader-evidence");
            if (tankTreaderHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", tankTreaderHarnessReason ?? "tanktreader harness did not produce a usable run");
            else
                Check(tankTreaderPassed, "original TankTreaderAreaDenial1 hugeBullet observations recorded");
            yield return Barrier("tanktreader-complete");
        }
        finally
        {
            tankTreaderRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (tankTreaderBank != null) tankTreaderBank.OnBulletSpawned -= OnTankTreaderSpawned;
            foreach (TankTreaderBullet record in tankTreaderBullets.Values)
                if (record.projectile != null) record.projectile.DieInAir();
            foreach (TankTreaderRun run in tankTreaderRuns)
                if (run.sourceObject != null) UnityEngine.Object.Destroy(run.sourceObject);
            if (tankTreaderActor != null) UnityEngine.Object.Destroy(tankTreaderActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteTankTreaderEvidence();
        }
    }

    // ---- validation ----

    private void ValidateTankTreader()
    {
        // The authority's own world ids, published top-level so the wrapper can join without reconstructing
        // which run counted.
        tankTreaderHostIds.Clear();
        foreach (TankTreaderRun run in tankTreaderRuns)
            foreach (TankTreaderBullet record in run.bullets)
                if (record.worldId != 0 && !tankTreaderHostIds.Contains(record.worldId)) tankTreaderHostIds.Add(record.worldId);
        tankTreaderGroup = "objectExists";
        TankTreaderCheck(tankTreaderUnbound == 0, "every native spawn belonged to a recorded run or parent");
        TankTreaderCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        TankTreaderCheck(tankTreaderDuplicates == 0, "no bullet was recorded twice");
        tankTreaderUnended = 0;
        foreach (TankTreaderBullet record in tankTreaderBullets.Values) if (record.endTick < 0) tankTreaderUnended++;
        // A bullet that outlived the published drain is a missing observation, not a product verdict: the
        // harness did not see it end, so it cannot claim the bullet terminated.
        if (tankTreaderUnended > 0)
            TankTreaderUnobserved("objectExists", "every recorded bullet reached a native termination",
                tankTreaderUnended + " of " + tankTreaderBullets.Count + " recorded bullets were still alive after "
                + "the published " + TankTreaderDrainSeconds + " s drain, so their own end was never observed");
        if (role == "B")
        {
            // The client must not execute its own copy of the root script.
            TankTreaderCheck(tankTreaderSources.Count == 0 && tankTreaderBullets.Count == 0,
                "client does not execute another original root");
            // The client keeps no shot records, so it cannot and must not re-state the authority's two
            // phase verdicts. What it does answer is its own replica arrival timeline, and each of those
            // checks carries its own measured number. With no replicated projectile at all there is no
            // arrival to judge, so the check below fails on its own measurement rather than being skipped.
            // #60 F2: the two client arrival checks below read the timeline TankTreaderObserveClientArrivals
            // publishes. PublishGroups recomputes that timeline as part of its own group pass, but that pass
            // ran AFTER these checks, so they read the untouched -1/0 fields (and the log printed 0) while the
            // very next line printed the real frames. Recompute it here from the rows already collected: the
            // call is a pure function of those rows, so no other group's publish order or value changes.
            TankTreaderObserveClientArrivals();
            TankTreaderValidateEmitterClients(" run " + (tankTreaderRuns.Count == 0 ? 0 : tankTreaderRuns.Count));
            TankTreaderValidateRingClients(" run " + (tankTreaderRuns.Count == 0 ? 0 : tankTreaderRuns.Count));
            TankTreaderPublishGroups();
            tankTreaderValidated = true;
            tankTreaderPassed = TankTreaderAllChecks();
            return;
        }
        TankTreaderCheck(tankTreaderRuns.Count > 0, "at least one complete original script was started");
        List<TankTreaderRun> kept = new List<TankTreaderRun>();
        foreach (TankTreaderRun run in tankTreaderRuns) if (run.parent != null) kept.Add(run);
        if (kept.Count == 0)
        {
            TankTreaderHarnessFailure("no recorded script produced the original's own HugeBullet parent, so "
                + "neither phase of this ticket was reached (bullets recorded: " + tankTreaderBullets.Count + ")");
            tankTreaderValidated = true;
            return;
        }
        foreach (TankTreaderRun run in kept)
        {
            tankTreaderGroup = "objectExists";
            foreach (TankTreaderBullet record in run.bullets)
            {
                string tag = " (" + record.kind + " " + record.ordinal + " of run " + run.round + ")";
                TankTreaderCheck(record.prefab != null && record.sprite != null && record.width > 0f
                    && record.height > 0f && record.rendererEnabled,
                    "original resource with dimensions and an enabled renderer" + tag);
                TankTreaderCheck(record.damage > 0f && record.hitsPlayer,
                    "normal damage and player collision" + tag);
                TankTreaderCheck(record.worldId != 0, "native world id assigned" + tag);
                TankTreaderCheck(record.endTick >= 0, "native termination observed" + tag);
            }
            TankTreaderValidateParent(run);
            TankTreaderValidateEmitterPhase(run);
            TankTreaderValidateRingPhase(run);
        }
        TankTreaderPublishGroups();
        tankTreaderValidated = true;
        tankTreaderPassed = TankTreaderAllChecks();
    }

    // The parent's own existence and its aimed speed-6 spawn. What the original itself decides (the aim
    // direction) is compared against the quantity the original's own Direction(Aim) really resolves to.
    private void TankTreaderValidateParent(TankTreaderRun run)
    {
        TankTreaderBullet parent = run.parent;
        string tag = " run " + run.round;
        tankTreaderGroup = "objectExists";
        // The only Fire call the root ever makes goes out with the original's own HugeBullet sub-bullet, so
        // the parent is identified by the live argument instance, not by a class name in the source.
        TankTreaderCheck(parent.subBulletType == typeof(TankTreaderAreaDenial1.HugeBullet).FullName,
            "the root's own single fire carried the original's own HugeBullet sub-bullet (observed "
            + (parent.subBulletType ?? "none") + ")" + tag);
        TankTreaderCheck(parent.bankKey == TankTreaderParentBankKey,
            "the parent's own bank key is the original's hugeBullet (observed " + parent.bankKey + ")" + tag);
        TankTreaderCheck(parent.fireDirectionType == "Aim",
            "the root fired the parent along DirectionType.Aim (observed " + (parent.fireDirectionType ?? "none") + ")" + tag);
        TankTreaderCheck(TankTreaderFinite(parent.fireSpeedArgument)
            && Math.Abs(parent.fireSpeedArgument - TankTreaderStartSpeed) < .001f,
            "the root fired the parent at the original's own speed 6 (observed " + parent.fireSpeedArgument + ")" + tag);
        if (!TankTreaderFinite(parent.fireAimAtCall))
            TankTreaderUnobserved("objectExists", "the bank's own player position at the parent's fire call" + tag,
                "the firing bullet had no BulletManager, so the aim direction the original used could not be recomputed");
        else
            TankTreaderCheck(Math.Abs(Mathf.DeltaAngle(parent.direction, parent.fireAimAtCall)) < .01f,
                "the parent's own direction is the aim the original's Direction(Aim) resolved to (observed "
                + parent.direction + " vs " + parent.fireAimAtCall + ")" + tag);
        TankTreaderCheck(parent.spawnTick == 0,
            "the parent's own tick clock started at its birth (observed " + parent.spawnTick + ")" + tag);
    }

    // #60's emitter phase: the 3-phase semicircle emitter plus the parent's own deceleration and hang, which
    // is the very clock the emitter runs on. This group is answered without any per-tick sample, so it is a
    // real verdict in BOTH measurements; the per-tick sway and speed ramp are added below where those
    // samples exist.
    private void TankTreaderValidateEmitterPhase(TankTreaderRun run)
    {
        TankTreaderBullet parent = run.parent;
        string tag = " run " + run.round;
        tankTreaderGroup = "emitterPhase";
        if (parent.firstEmissionTick < 0 || parent.semicircles.Count == 0)
        {
            TankTreaderGroupCheck("emitterPhase", false, "the original's own FireSemicircles task really fired a group" + tag);
            TankTreaderUncovered("the original's own three-phase semicircle emitter" + tag,
                "no semicircle bullet was recorded in this run, so the emitter phase never happened");
            TankTreaderValidateEmitterClients(tag);
            return;
        }
        // The emitter's own Wait(60): the first group goes out on the tick after the 60 ticks it waited.
        TankTreaderGroupCheck("emitterPhase", parent.firstEmissionTick == TankTreaderFirstEmissionTick,
            "the emitter's own 60-tick wait released its first group on the parent's own tick "
            + TankTreaderFirstEmissionTick + " (observed " + parent.firstEmissionTick + ")" + tag);
        List<int> fireTicks = TankTreaderFireTicks(run, TankTreaderKindSemicircle);
        TankTreaderGroupCheck("emitterPhase", fireTicks.Count >= 1,
            "the emitter fired at least one group of the original's own 36 directions (observed "
            + fireTicks.Count + ")" + tag);
        // The emitter's own observed group timeline and the parent's own DoTick timeline are the same clock:
        // a group recorded by the parent on tick N was fired by the parent on tick N - 1.
        bool clocksAgree = parent.emissionTicks.Count == fireTicks.Count;
        for (int g = 0; g < parent.emissionTicks.Count && g < fireTicks.Count; g++)
            if (parent.emissionTicks[g] != fireTicks[g] + 1) clocksAgree = false;
        TankTreaderGroupCheck("emitterPhase", clocksAgree,
            "every observed group sits on the parent's own tick after its fire tick ("
            + parent.emissionTicks.Count + " observed / " + fireTicks.Count + " fired)" + tag);
        // The 45-tick cadence between consecutive groups, exactly.
        int pairs = 0;
        bool cadence = true;
        for (int g = 1; g < fireTicks.Count; g++)
        {
            pairs++;
            if (fireTicks[g] - fireTicks[g - 1] != TankTreaderEmitterCadence) cadence = false;
        }
        if (pairs == 0)
            TankTreaderUncovered("the emitter's own 45-tick cadence" + tag,
                "only one group was emitted, so no two consecutive groups existed to compare");
        else
            TankTreaderGroupCheck("emitterPhase", cadence,
                "every pair of consecutive groups is exactly the original's own 45 ticks apart ("
                + pairs + " pair(s))" + tag);
        // Every group is exactly the 12 directions its own phase selects, at the original's 10-degree step and
        // speed 9, and the phases rotate 0 -> 1 -> 2 -> 0.
        List<int> phases = new List<int>();
        bool structure = true, rotation = true;
        int groupIndex = 0;
        foreach (int fireTick in fireTicks)
        {
            List<TankTreaderBullet> group = TankTreaderAtFireTick(run, TankTreaderKindSemicircle, fireTick);
            if (group.Count != TankTreaderSemicircleGroupSize)
            {
                structure = false;
                TankTreaderGroupCheck("emitterPhase", false,
                    "emission group " + groupIndex + " carried " + group.Count + " bullets instead of the "
                    + "original's own " + TankTreaderSemicircleGroupSize + tag);
                groupIndex++;
                continue;
            }
            int phase = group[0].semicirclePhase;
            phases.Add(phase);
            List<int> observed = new List<int>();
            bool speeds = true, indices = true;
            foreach (TankTreaderBullet shot in group)
            {
                observed.Add(shot.semicircleIndex);
                if (!TankTreaderFinite(shot.fireSpeedArgument)
                    || Math.Abs(shot.fireSpeedArgument - TankTreaderSemicircleSpeed) > .001f) speeds = false;
                if (Math.Abs(Mathf.DeltaAngle(shot.direction, shot.semicircleIndex * TankTreaderSemicircleStep)) > .001f)
                    indices = false;
                if (shot.semicircleIndex < 0 || shot.semicircleIndex >= TankTreaderSemicircleDirections) indices = false;
            }
            observed.Sort();
            bool same = TankTreaderSameSet(observed, TankTreaderPhaseIndices(phase));
            if (!same) structure = false;
            if (!speeds || !indices) structure = false;
            TankTreaderGroupCheck("emitterPhase", same && speeds && indices,
                "emission group " + groupIndex + " is exactly the original's own 12 direction(s) of phase "
                + phase + " at the 10-degree step and speed 9" + tag);
            groupIndex++;
        }
        for (int g = 1; g < phases.Count; g++)
            if (phases[g] != (phases[g - 1] + 1) % TankTreaderSemicirclePhases) rotation = false;
        if (phases.Count < 2)
            TankTreaderUncovered("the emitter's own phase rotation" + tag,
                "fewer than two structural groups were observed, so the phase rotation could not be compared");
        else
            TankTreaderGroupCheck("emitterPhase", rotation,
                "the emitter's own phase rotated (phase + 1) % 3 across " + phases.Count + " group(s)" + tag);
        TankTreaderGroupCheck("emitterPhase", structure,
            "every emitter group is the original's own 12-of-36 partition at the 10-degree step and speed 9" + tag);
        // The parent's own clock: the deceleration reached zero, the hang began, and the emitter was stopped
        // 45 ticks before the end of the hang by the parent's own m_fireSemicircles write.
        if (parent.firstZeroSpeedTick < 0 || parent.hangStartTick < 0)
        {
            TankTreaderUnobserved("emitterPhase", "the parent's own deceleration and hang clocks" + tag,
                "the parent never reported a zero speed (firstZeroSpeedTick=" + parent.firstZeroSpeedTick
                + ") or never reported ManualControl (hangStartTick=" + parent.hangStartTick + ")");
            TankTreaderValidateEmitterClients(tag);
            return;
        }
        TankTreaderGroupCheck("emitterPhase", parent.firstZeroSpeedTick == TankTreaderDecelerationTicks,
            "the parent's own ChangeSpeed reached zero after exactly the original's " + TankTreaderDecelerationTicks
            + " deceleration ticks (observed tick " + parent.firstZeroSpeedTick + ")" + tag);
        TankTreaderGroupCheck("emitterPhase", parent.hangStartTick == parent.firstZeroSpeedTick + 1,
            "the parent's own ManualControl hang began on the tick right after its deceleration completed "
            + "(zero=" + parent.firstZeroSpeedTick + " hang=" + parent.hangStartTick + ")" + tag);
        if (parent.emitterStopTick < 0)
            TankTreaderUnobserved("emitterPhase", "the parent's own m_fireSemicircles write while it hung" + tag,
                "the parent's own emitter flag was never observed false after the hang began, so the emitter's "
                + "own stop could not be placed");
        else
            TankTreaderGroupCheck("emitterPhase",
                parent.emitterStopTick - parent.hangStartTick == TankTreaderEmitterStopOffset,
                "the parent's own strict i > HugeBulletHangTime - 45f stopped the emitter at hang offset "
                + TankTreaderEmitterStopOffset + " (observed " + (parent.emitterStopTick - parent.hangStartTick) + ")" + tag);
        // The two phases must be distinct: the emitter really stopped before the ring was fired.
        if (parent.firstRingTick < 0)
            TankTreaderUnobserved("emitterPhase", "the ring that follows the emitter's own stop" + tag,
                "the parent never reached its own final ring, so the emitter's stop could not be placed "
                + "relative to it");
        else
            TankTreaderGroupCheck("emitterPhase",
                parent.emitterStopTick >= 0 && parent.emitterStopTick < parent.firstRingTick,
                "the emitter stopped before the ring began (stop=" + parent.emitterStopTick
                + " ring=" + parent.firstRingTick + ")" + tag);
        // Per-tick facts: the parent really moved while decelerating and then really stopped, and its sway
        // matches the original's own formula. These need the per-tick samples, so they are asserted only
        // where those samples exist.
        if (tankTreaderMotion) TankTreaderValidateEmitterMotion(parent, tag);
        TankTreaderValidateEmitterClients(tag);
    }

    private void TankTreaderValidateEmitterMotion(TankTreaderBullet parent, string tag)
    {
        TankTreaderSample atDecelerationEnd = TankTreaderAt(parent, TankTreaderDecelerationTicks);
        TankTreaderSample first = TankTreaderAt(parent, 1);
        if (atDecelerationEnd == null)
            TankTreaderUncovered("the parent's own speed 0 at the end of its 180-tick deceleration" + tag,
                "no per-tick sample at tick " + TankTreaderDecelerationTicks + " was recorded");
        else
            TankTreaderGroupCheck("emitterPhase", Math.Abs(atDecelerationEnd.speed) < .0001f,
                "the parent's own speed is 0 at tick " + TankTreaderDecelerationTicks
                + " (observed " + atDecelerationEnd.speed + ")" + tag);
        if (first == null)
            TankTreaderUncovered("the parent's own first deceleration step" + tag,
                "no per-tick sample at tick 1 was recorded");
        else
        {
            // The ChangeSpeed task runs one increment per DoTick from the tick the script was started on, so
            // the very first sample carries the original's own first ramp step.
            float step = TankTreaderStartSpeed / TankTreaderDecelerationTicks;
            TankTreaderGroupCheck("emitterPhase",
                TankTreaderFinite(first.speed) && Math.Abs(first.speed - (TankTreaderStartSpeed - step)) < .001f,
                "the parent's own first deceleration step is (6 - 6/180) (observed " + first.speed + ")" + tag);
        }
        int decelerating = 0;
        bool decreasing = true;
        float previous = float.NaN;
        TankTreaderSample lastMoving = null;
        foreach (TankTreaderSample sample in parent.motion)
        {
            if (sample.tick > TankTreaderDecelerationTicks) break;
            if (sample.speed > .0001f) { decelerating++; lastMoving = sample; }
            if (!float.IsNaN(previous) && sample.speed > previous + .0001f) decreasing = false;
            previous = sample.speed;
        }
        parent.positiveSpeedTicks = decelerating;
        TankTreaderGroupCheck("emitterPhase", decelerating == TankTreaderDecelerationTicks - 1,
            "the parent carried a positive speed for exactly " + (TankTreaderDecelerationTicks - 1)
            + " of the original's own 180 deceleration ticks (observed " + decelerating + ")" + tag);
        TankTreaderGroupCheck("emitterPhase", decreasing,
            "the parent's own speed was monotonically non-increasing through the deceleration" + tag);
        // It really moved while decelerating, and it really stopped moving afterwards.
        if (lastMoving == null)
            TankTreaderUncovered("the parent's own decelerating travel" + tag,
                "no per-tick sample covered the deceleration window");
        else
        {
            float travelled = (new Vector2(lastMoving.x, lastMoving.y) - parent.origin).magnitude;
            TankTreaderGroupCheck("emitterPhase", travelled > 5f,
                "the parent really travelled while it decelerated (observed " + travelled + " units)" + tag);
        }
        // The hang: the parent must really stop moving along its own track while the sway runs.
        TankTreaderSample afterDeceleration = null;
        foreach (TankTreaderSample sample in parent.motion)
            if (sample.tick == TankTreaderDecelerationTicks + 10) afterDeceleration = sample;
        if (afterDeceleration != null && lastMoving != null)
            TankTreaderGroupCheck("emitterPhase",
                Math.Abs(afterDeceleration.y - lastMoving.y) < .0001f && Math.Abs(afterDeceleration.x - lastMoving.x) <= .2f,
                "the parent really stopped advancing while it hung (moved "
                + (new Vector2(afterDeceleration.x, afterDeceleration.y) - new Vector2(lastMoving.x, lastMoving.y)).magnitude
                + " units in 10 hang ticks)" + tag);
        // The sway: the original's own formula, evaluated from the observed anchor and observed hang index,
        // and compared against the live script position on every sample the hang produced.
        if (parent.swaySamples < TankTreaderSwayPeriodTicks * 2)
            TankTreaderUncovered("the parent's own 0.12-amplitude sine sway" + tag,
                "only " + parent.swaySamples + " per-tick sample(s) inside the hang, fewer than the "
                + (TankTreaderSwayPeriodTicks * 2) + " that two of the original's own 10-tick periods need");
        else
        {
            float worst = 0f;
            int signChanges = 0, counted = 0;
            float previousOffset = float.NaN;
            foreach (TankTreaderSample sample in parent.motion)
            {
                if (sample.tick <= parent.hangStartTick) continue;
                if (!TankTreaderFinite(sample.swayOffsetX) || !TankTreaderFinite(sample.predictedSwayX)) continue;
                worst = Mathf.Max(worst, Math.Abs(sample.swayOffsetX - sample.predictedSwayX));
                worst = Mathf.Max(worst, Math.Abs(sample.swayOffsetY - sample.predictedSwayY));
                if (!float.IsNaN(previousOffset) && Math.Abs(sample.swayOffsetX) > .0005f
                    && Math.Sign(sample.swayOffsetX) != Math.Sign(previousOffset)) signChanges++;
                previousOffset = sample.swayOffsetX;
                counted++;
            }
            parent.swayCovered = true;
            parent.swayResidual = worst;
            TankTreaderGroupCheck("emitterPhase", counted > 0 && worst <= .005f,
                "the parent's own position follows the original's own 0.12 * (i / 300) * sin(i / 5 * PI) sway "
                + "at every sample (worst residual " + worst + " over " + counted + " samples)" + tag);
            TankTreaderGroupCheck("emitterPhase", signChanges >= 4,
                "the parent's own horizontal sway really reversed (observed " + signChanges + " reversal(s))" + tag);
        }
    }

    // #60's final-ring phase: the 72-shot double ring the parent fires after its hang, exactly 36 at
    // Direction(j * 10) speed 12 and 36 at Direction(5 + k * 10) starting at speed 8 with the engine's own
    // SpeedChangingBullet(12f, 30) behind it. Answered from the observed fire arguments and directions, so it
    // is a real verdict in both measurements; the per-tick acceleration is added where samples exist.
    private void TankTreaderValidateRingPhase(TankTreaderRun run)
    {
        TankTreaderBullet parent = run.parent;
        string tag = " run " + run.round;
        tankTreaderGroup = "ringPhase";
        List<TankTreaderBullet> fast = new List<TankTreaderBullet>();
        List<TankTreaderBullet> slow = new List<TankTreaderBullet>();
        foreach (TankTreaderBullet record in run.bullets)
        {
            if (record.kind == TankTreaderKindRingFast) fast.Add(record);
            else if (record.kind == TankTreaderKindRingSlow) slow.Add(record);
        }
        if (parent.firstRingTick < 0 || fast.Count == 0 || slow.Count == 0)
        {
            TankTreaderGroupCheck("ringPhase", false, "the parent's own final double ring was really fired" + tag);
            TankTreaderUncovered("the original's own final 72-shot double ring" + tag,
                "the parent fired " + fast.Count + " fast and " + slow.Count + " slow ring bullets and never "
                + "reached its own ring tick, so this phase never happened in this run");
            TankTreaderValidateRingClients(tag);
            return;
        }
        TankTreaderGroupCheck("ringPhase", parent.firstRingTick - parent.hangStartTick == TankTreaderRingOffset,
            "the ring was fired exactly HugeBulletHangTime ticks after the hang began (offset "
            + TankTreaderRingOffset + ", observed " + (parent.firstRingTick - parent.hangStartTick) + ")" + tag);
        TankTreaderGroupCheck("ringPhase", fast.Count == TankTreaderRingCount,
            "the fast ring is the original's own 36 bullets (observed " + fast.Count + ")" + tag);
        TankTreaderGroupCheck("ringPhase", slow.Count == TankTreaderRingCount,
            "the slow ring is the original's own 36 bullets (observed " + slow.Count + ")" + tag);
        // Every ring bullet left the parent on its own single fire tick, and the whole double ring came out of
        // one Fire sequence on that one tick.
        List<int> fastTicks = TankTreaderFireTicks(run, TankTreaderKindRingFast);
        List<int> slowTicks = TankTreaderFireTicks(run, TankTreaderKindRingSlow);
        TankTreaderGroupCheck("ringPhase", fastTicks.Count == 1 && slowTicks.Count == 1
            && fastTicks[0] == slowTicks[0],
            "the whole double ring left the parent on one single fire tick (fast ticks=" + fastTicks.Count
            + " slow ticks=" + slowTicks.Count + ")" + tag);
        TankTreaderGroupCheck("ringPhase", fastTicks.Count == 1 && fastTicks[0] == parent.firstRingTick - 1,
            "the ring's own fire tick is the parent's own observed ring tick minus one (fire="
            + (fastTicks.Count == 1 ? fastTicks[0].ToString(CultureInfo.InvariantCulture) : "?")
            + " observed=" + parent.firstRingTick + ")" + tag);
        // Directions: j * 10 for j = 0..35 on the fast ring, 5 + k * 10 for k = 0..35 on the slow ring.
        bool fastDirections = true, slowDirections = true, fastSpeeds = true, slowSpeeds = true;
        foreach (TankTreaderBullet shot in fast)
        {
            if (Math.Abs(Mathf.DeltaAngle(shot.direction, shot.ordinal * TankTreaderRingStep)) > .001f) fastDirections = false;
            if (!TankTreaderFinite(shot.fireSpeedArgument)
                || Math.Abs(shot.fireSpeedArgument - TankTreaderRingFastSpeed) > .001f) fastSpeeds = false;
        }
        foreach (TankTreaderBullet shot in slow)
        {
            if (Math.Abs(Mathf.DeltaAngle(shot.direction, TankTreaderRingSlowOffset + shot.ordinal * TankTreaderRingStep)) > .001f)
                slowDirections = false;
            if (!TankTreaderFinite(shot.fireSpeedArgument)
                || Math.Abs(shot.fireSpeedArgument - TankTreaderRingSlowSpeed) > .001f) slowSpeeds = false;
        }
        TankTreaderGroupCheck("ringPhase", fastDirections, "the fast ring sits on Direction(j * 10) for j = 0..35" + tag);
        TankTreaderGroupCheck("ringPhase", slowDirections, "the slow ring sits on Direction(5 + k * 10) for k = 0..35" + tag);
        TankTreaderGroupCheck("ringPhase", fastSpeeds, "the fast ring was fired at the original's own speed 12" + tag);
        TankTreaderGroupCheck("ringPhase", slowSpeeds, "the slow ring was fired at the original's own speed 8" + tag);
        // The two rings interleave: they never share a direction, so the double ring is really 72 bullets.
        bool distinct = true;
        foreach (TankTreaderBullet a in fast)
            foreach (TankTreaderBullet b in slow)
                if (Math.Abs(Mathf.DeltaAngle(a.direction, b.direction)) < .001f) distinct = false;
        TankTreaderGroupCheck("ringPhase", distinct,
            "the two rings never share a direction, so the double ring is really 72 distinct bullets" + tag);
        // The engine's own SpeedChangingBullet the original passed: read off the live sub-bullet instance. Its
        // class is what separated this ring from the fast one, so it is also asserted as a class fact.
        TankTreaderBullet sample = slow[0];
        TankTreaderGroupCheck("ringPhase", sample.subBulletType == typeof(SpeedChangingBullet).FullName,
            "the slow ring's own sub-bullet is the engine's own SpeedChangingBullet (observed "
            + (sample.subBulletType ?? "none") + ")" + tag);
        if (!sample.speedChangeReadable)
            TankTreaderUnobserved("ringPhase", "the original's own SpeedChangingBullet(12f, 30)" + tag,
                "the live sub-bullet's own m_newSpeed / m_term were not readable, so the acceleration the "
                + "original asked for was never observed");
        else
        {
            TankTreaderGroupCheck("ringPhase",
                Math.Abs(sample.speedChangeNewSpeed - TankTreaderRingSlowNewSpeed) < .001f
                && sample.speedChangeTerm == TankTreaderRingSlowTerm,
                "the slow ring's own sub-bullet is SpeedChangingBullet(" + sample.speedChangeNewSpeed + ", "
                + sample.speedChangeTerm + ")" + tag);
            bool everyReadable = true;
            foreach (TankTreaderBullet shot in slow)
                if (!shot.speedChangeReadable || shot.speedChangeTerm != TankTreaderRingSlowTerm
                    || Math.Abs(shot.speedChangeNewSpeed - TankTreaderRingSlowNewSpeed) > .001f) everyReadable = false;
            TankTreaderGroupCheck("ringPhase", everyReadable,
                "every slow-ring bullet carries the original's own 30-tick speed change to 12" + tag);
        }
        // Per-tick acceleration: 8 -> 12 over exactly 30 of the bullet's own ticks.
        if (tankTreaderMotion)
        {
            int measured = 0, accelerated = 0;
            float step = (TankTreaderRingSlowNewSpeed - TankTreaderRingSlowSpeed) / TankTreaderRingSlowTerm;
            foreach (TankTreaderBullet shot in slow)
            {
                TankTreaderSample at30 = TankTreaderAt(shot, TankTreaderRingSlowTerm);
                TankTreaderSample at1 = TankTreaderAt(shot, 1);
                if (at30 == null || at1 == null) continue;
                measured++;
                bool reached = Math.Abs(at30.speed - TankTreaderRingSlowNewSpeed) < .01f;
                bool firstStep = Math.Abs(at1.speed - (TankTreaderRingSlowSpeed + step)) < .01f;
                bool monotone = true;
                float previous = float.NaN;
                foreach (TankTreaderSample s in shot.motion)
                {
                    if (s.tick > TankTreaderRingSlowTerm) break;
                    if (!float.IsNaN(previous) && s.speed < previous - .0001f) monotone = false;
                    previous = s.speed;
                }
                if (reached && firstStep && monotone) accelerated++;
            }
            if (measured == 0)
                TankTreaderUncovered("the slow ring's own 8 -> 12 acceleration over 30 ticks" + tag,
                    "no slow-ring bullet produced per-tick samples covering its own 30-tick speed change");
            else
                TankTreaderGroupCheck("ringPhase", accelerated == measured,
                    "every sampled slow-ring bullet really accelerated from the original's 8 to 12 over its own "
                    + "30 ticks (" + accelerated + " of " + measured + ")" + tag);
        }
        TankTreaderValidateRingClients(tag);
    }

    // The client's own contribution to the two phase groups. The client keeps no shot records at all, so it
    // cannot and must not re-state the authority's phase verdict: what it CAN observe is its own replica
    // arrival timeline, and that is exactly what these checks assert, each with its measured number.
    private void TankTreaderValidateEmitterClients(string tag)
    {
        if (role != "B") return;
        TankTreaderGroupCheck("emitterPhase", tankTreaderClientArrivalFrames >= 2,
            "the client observed its own replicas arriving on more than one frame (" + tankTreaderClientArrivalFrames
            + " distinct arrival frame(s)), which is the shape the original's own 45-tick emitter produces; the "
            + "phase verdict itself is the authority's own record" + tag);
    }

    private void TankTreaderValidateRingClients(string tag)
    {
        if (role != "B") return;
        TankTreaderGroupCheck("ringPhase",
            tankTreaderClientFirstArrival >= 0 && tankTreaderClientLastArrival - tankTreaderClientFirstArrival >= 60,
            "the client's own replica arrivals span at least a second ("
            + (tankTreaderClientFirstArrival < 0 ? 0 : tankTreaderClientLastArrival - tankTreaderClientFirstArrival)
            + " frame(s)), which is the shape the emitter's own window followed by the later ring produces; the "
            + "phase verdict itself is the authority's own record" + tag);
    }

    private static bool TankTreaderSameSet(List<int> observed, List<int> expected)
    {
        if (observed.Count != expected.Count) return false;
        for (int i = 0; i < observed.Count; i++) if (observed[i] != expected[i]) return false;
        return true;
    }

    private static TankTreaderSample TankTreaderAt(TankTreaderBullet record, int tick)
    {
        foreach (TankTreaderSample sample in record.motion) if (sample.tick == tick) return sample;
        return null;
    }

    private bool TankTreaderAllChecks()
    {
        if (tankTreaderHarnessFailed) return false;
        // An unobserved required observation is not a pass, and neither is an uncovered boundary.
        if (tankTreaderUnobserved.Count > 0) return false;
        if (tankTreaderUncovered) return false;
        if (!tankTreaderValidated) return false;
        foreach (Dictionary<string, object> item in tankTreaderChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in tankTreaderGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!tankTreaderGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> TankTreaderGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!tankTreaderGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        // A group whose required condition was merely absent is not true either. An unobserved item names its
        // group directly; an uncovered item records the group it was raised inside, because the ticket
        // demanded that behaviour and this run did not produce it.
        foreach (string item in tankTreaderUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in tankTreaderUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    private void TankTreaderPublishGroups()
    {
        foreach (string group in tankTreaderGroupOrder)
            if (!tankTreaderGroups.ContainsKey(group)) tankTreaderGroups.Add(group, new List<Dictionary<string, object>>());
        TankTreaderObserveClientArrivals();
        TankTreaderGroupWindow();
        TankTreaderGroupSync();
        TankTreaderGroupScreen();
    }

    // The client's own arrival timeline, measured from the replicas it really received. A row's firstFrame is
    // the frame its replica was first seen on, so the distinct values are the client's own arrival waves.
    private void TankTreaderObserveClientArrivals()
    {
        List<int> frames = new List<int>();
        foreach (Dictionary<string, object> row in tankTreaderRemoteRows)
        {
            int frame = row["firstFrame"] == null ? -1 : Convert.ToInt32(row["firstFrame"], CultureInfo.InvariantCulture);
            if (frame < 0 || frames.Contains(frame)) continue;
            frames.Add(frame);
        }
        frames.Sort();
        tankTreaderClientArrivalFrames = frames.Count;
        tankTreaderClientFirstArrival = frames.Count == 0 ? -1 : frames[0];
        tankTreaderClientLastArrival = frames.Count == 0 ? -1 : frames[frames.Count - 1];
        Log("TANKTREADER client arrivals frames=" + tankTreaderClientArrivalFrames
            + " first=" + tankTreaderClientFirstArrival + " last=" + tankTreaderClientLastArrival);
    }

    private void TankTreaderGroupWindow()
    {
        string group = "performance";
        tankTreaderGroup = group;
        TankTreaderGroupCheck(group, tankTreaderWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + tankTreaderWindowBulletFrames
            + " of " + tankTreaderWindowFrames + " frames, peak " + tankTreaderWindowPeakBullets);
        if (tankTreaderWindowBulletFrames == 0)
        {
            TankTreaderUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + tankTreaderWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            TankTreaderHarnessFailure("the measured window contained no frame with live bullets ("
                + tankTreaderWindowFrames + " frames sampled)");
        }
    }

    private void TankTreaderGroupSync()
    {
        tankTreaderGroup = "peersSync";
        if (role == "A")
        {
            TankTreaderGroupCheck("peersSync", tankTreaderHostIds.Count > 0,
                "authority published its hugeBullet world ids: " + tankTreaderHostIds.Count);
            if (tankTreaderHostIds.Count == 0)
                TankTreaderUnobserved("peersSync", "the hugeBullet world id on the authority",
                    "no recorded bullet carried a non-zero world id");
            return;
        }
        TankTreaderGroupCheck("peersSync", tankTreaderRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + tankTreaderRemoteReceived);
        TankTreaderGroupCheck("peersSync", tankTreaderRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + tankTreaderRemoteSampled);
        TankTreaderGroupCheck("peersSync", tankTreaderRemoteReceived > 0 && tankTreaderRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + tankTreaderRemoteMissingSprite);
        TankTreaderGroupCheck("peersSync", tankTreaderRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + tankTreaderRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in tankTreaderRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        TankTreaderGroupCheck("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        TankTreaderGroupCheck("peersSync", tankTreaderRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + tankTreaderRemoteOnScreen);
        if (tankTreaderRemoteReceived == 0)
            TankTreaderUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (tankTreaderRemoteSampled == 0)
            TankTreaderUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (tankTreaderRemoteOnScreen == 0)
            TankTreaderUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        // The driver's own id cap is a budget, and a run that hit it did not observe every replica the
        // authority published. That is an unobserved required observation, so it is named here and it makes
        // this group's verdict false instead of silently truncating remoteProjectiles.
        if (tankTreaderRemoteIdCapDroppedIds.Count > 0)
            TankTreaderUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                tankTreaderRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused by "
                + "TankTreaderRemoteMaximumIds (" + TankTreaderRemoteMaximumIds + "), so remoteProjectiles is a "
                + "truncated list and cannot answer whether the client received every host id");
    }

    private void TankTreaderGroupScreen()
    {
        tankTreaderGroup = "screenVisible";
        bool targetOnScreen = false, cameraRead = false;
        foreach (TankTreaderBullet record in tankTreaderBullets.Values)
        {
            if (record.cameraSampled) cameraRead = true;
            if (record.onScreenSamples > 0) targetOnScreen = true;
        }
        if (role == "A")
        {
            TankTreaderGroupCheck("screenVisible", targetOnScreen,
                "a hugeBullet bullet projected inside the camera rectangle on at least one sampled frame");
            if (!targetOnScreen)
                TankTreaderUnobserved("screenVisible", "a hugeBullet bullet inside the camera viewport",
                    "no sampled frame put a bullet's centre inside the viewport rectangle, so the run cannot "
                    + "claim any of them was ever on screen");
            TankTreaderGroupCheck("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                TankTreaderUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in tankTreaderInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        TankTreaderGroupCheck("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            TankTreaderUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                tankTreaderCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (tankTreaderCaptureFailed > 0)
            TankTreaderUnobserved("screenVisible", "every requested capture landed",
                tankTreaderCaptureFailed + " capture request(s) never produced a non-empty file");
        if (tankTreaderSawRoomCameraCertificate)
            TankTreaderGroupCheck("screenVisible", tankTreaderCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the run was measured: fixtureFrames="
                + tankTreaderCameraFixtureFrames + " nativeFrames=" + tankTreaderCameraNativeFrames);
        if (tankTreaderSawRoomCameraCertificate && tankTreaderCameraFixtureFrames == 0)
            TankTreaderUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + tankTreaderCameraNativeFrames + " frames stayed native), so the picture is a native-zoom view");
    }

    // ---- evidence ----

    private const int TankTreaderMotionRowsPerBullet = 400;

    // The per-tick rows belong to the Motion axis and only to it: the perf axis runs the original scripts
    // back to back for cost and publishes its percentiles in the performance group instead, so a perf run
    // never emits a motion block and the wrapper gates the per-tick assertions on the Motion measurement.
    private static List<Dictionary<string, object>> TankTreaderMotionRows(TankTreaderBullet record, bool motion)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        if (!motion) return rows;
        for (int i = 0; i < record.motion.Count && i < TankTreaderMotionRowsPerBullet; i++)
        {
            TankTreaderSample sample = record.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed,
                "manualControl", sample.manualControl, "emitterLive", sample.emitterLive,
                "swayOffsetX", sample.swayOffsetX, "swayOffsetY", sample.swayOffsetY,
                "predictedSwayX", sample.predictedSwayX, "predictedSwayY", sample.predictedSwayY));
        }
        return rows;
    }

    private Dictionary<string, object> TankTreaderShotRow(TankTreaderBullet record)
    {
        return ChancebulonObject("kind", record.kind, "ordinal", record.ordinal,
            "worldId", record.worldId, "bankKey", record.bankKey,
            "direction", record.direction, "speed", record.speed,
            "fireTick", record.fireTick, "fireSpeedArgument", record.fireSpeedArgument,
            "fireDirectionArgument", record.fireDirectionArgument, "fireDirectionType", record.fireDirectionType,
            "subBulletType", record.subBulletType, "fireManualControl", record.fireManualControl,
            "fireEmitterReadable", record.fireEmitterReadable, "fireEmitterLive", record.fireEmitterLive,
            "fireAimAtCall", record.fireAimAtCall,
            "semicircleIndex", record.semicircleIndex, "semicirclePhase", record.semicirclePhase,
            "speedChangeReadable", record.speedChangeReadable,
            "speedChangeNewSpeed", record.speedChangeNewSpeed, "speedChangeTerm", record.speedChangeTerm,
            "prefab", record.prefab, "sprite", record.sprite, "spriteId", record.spriteId,
            "material", record.material, "components", record.components,
            "width", record.width, "height", record.height,
            "rendererEnabled", record.rendererEnabled, "damage", record.damage,
            "originX", record.origin.x, "originY", record.origin.y,
            "collidesWithPlayer", record.hitsPlayer, "collidesWithTileMap", record.hitsTiles,
            "spawnTick", record.spawnTick, "endTick", record.endTick,
            "termination", record.termination, "nativeTermination", record.nativeTermination,
            "onScreenSamples", record.onScreenSamples, "screenSamples", record.screenSamples,
            "firstOnScreenTick", record.firstOnScreenTick, "lastOnScreenTick", record.lastOnScreenTick,
            "cameraSampled", record.cameraSampled, "cameraAvailable", record.cameraAvailable,
            "cameraOrthographicSize", record.cameraOrthographicSize, "cameraAspect", record.cameraAspect,
            "samples", record.samples, "motionRows", TankTreaderMotionRows(record, tankTreaderMotion),
            "motionRowsCovered", tankTreaderMotion, "motionRowsBounded", record.motion.Count > TankTreaderMotionRowsPerBullet,
            "motionRowsTotal", record.motion.Count, "motionRowLimit", TankTreaderMotionRowsPerBullet);
    }

    private Dictionary<string, object> TankTreaderParentRow(TankTreaderBullet parent, int latched)
    {
        if (parent == null)
            return ChancebulonObject("present", false, "latchedHitsAtValidation", latched);
        List<int> emissionIndices = new List<int>();
        foreach (TankTreaderBullet shot in parent.semicircles) emissionIndices.Add(shot.semicircleIndex);
        return ChancebulonObject("present", true, "latchedHitsAtValidation", latched,
            "spawnTick", parent.spawnTick, "endTick", parent.endTick,
            "termination", parent.termination, "nativeTermination", parent.nativeTermination,
            "firstZeroSpeedTick", parent.firstZeroSpeedTick, "positiveSpeedTicks", parent.positiveSpeedTicks,
            "hangStartTick", parent.hangStartTick, "firstRingTick", parent.firstRingTick,
            "emitterStopTick", parent.emitterStopTick, "firstEmissionTick", parent.firstEmissionTick,
            "emitterStopOffset", parent.emitterStopTick >= 0 && parent.hangStartTick >= 0
                ? parent.emitterStopTick - parent.hangStartTick : -1,
            "ringOffset", parent.firstRingTick >= 0 && parent.hangStartTick >= 0
                ? parent.firstRingTick - parent.hangStartTick : -1,
            "hangTrueX", parent.hangTrueX, "hangTrueY", parent.hangTrueY,
            "swaySamples", parent.swaySamples, "swayCovered", parent.swayCovered,
            "swayResidual", parent.swayResidual,
            "emissionTicks", parent.emissionTicks,
            "semicircleCount", parent.semicircles.Count, "semicircleIndices", emissionIndices,
            "ringFastCount", parent.observedRingFastCount, "ringSlowCount", parent.observedRingSlowCount);
    }

    private void WriteTankTreaderEvidence()
    {
        List<Dictionary<string, object>> runs = new List<Dictionary<string, object>>();
        foreach (TankTreaderRun run in tankTreaderRuns)
        {
            List<Dictionary<string, object>> bullets = new List<Dictionary<string, object>>();
            foreach (TankTreaderBullet record in run.bullets) bullets.Add(TankTreaderShotRow(record));
            runs.Add(ChancebulonObject("round", run.round, "seed", run.seed,
                "parent", TankTreaderParentRow(run.parent, tankTreaderPendingHits.Count),
                "bulletCount", run.bullets.Count, "bullets", bullets));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "tanktreader-frames.tsv")))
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
        foreach (uint id in tankTreaderHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        // The per-kind ids are published separately so the wrapper can bind a hit to the exact part of the
        // pattern it belongs to.
        List<uint> parentIds = new List<uint>(), semicircleIds = new List<uint>();
        List<uint> ringFastIds = new List<uint>(), ringSlowIds = new List<uint>();
        foreach (TankTreaderRun published in tankTreaderRuns)
            foreach (TankTreaderBullet record in published.bullets)
            {
                if (record.worldId == 0) continue;
                List<uint> into = record.kind == TankTreaderKindParent ? parentIds
                    : record.kind == TankTreaderKindSemicircle ? semicircleIds
                    : record.kind == TankTreaderKindRingFast ? ringFastIds : ringSlowIds;
                if (!into.Contains(record.worldId)) into.Add(record.worldId);
            }
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in tankTreaderGroupOrder) groups.Add(group, TankTreaderGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", TankTreaderIssue,
            "instanceId", projectileInstanceId, "projectileId", TankTreaderProjectileId, "role", role,
            "validated", tankTreaderValidated, "passed", tankTreaderPassed,
            "harnessFailed", tankTreaderHarnessFailed, "harnessReason", tankTreaderHarnessReason,
            "status", tankTreaderHarnessFailed ? "FAIL_HARNESS" : tankTreaderPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(TankTreaderAreaDenial1).FullName,
            "measurement", tankTreaderMotion ? "Motion" : "Performance",
            "actorEntry", tankTreaderMatchedEntry, "bankMatches", tankTreaderBankMatches,
            "bankScanned", tankTreaderBankScanned, "bankSkippedNoHealthHaver", tankTreaderBankNoHealth,
            "bankScan", tankTreaderBankScan, "runsRun", tankTreaderRunsRun, "runs", runs,
            "conclusions", groups,
            "unobserved", tankTreaderUnobserved.Count > 0, "unobservedCount", tankTreaderUnobserved.Count,
            "unobservedItems", tankTreaderUnobserved,
            "hostIds", hostIds,
            "hostParentIds", TankTreaderIdRows(parentIds), "hostSemicircleIds", TankTreaderIdRows(semicircleIds),
            "hostRingFastIds", TankTreaderIdRows(ringFastIds), "hostRingSlowIds", TankTreaderIdRows(ringSlowIds),
            "remoteProjectiles", tankTreaderRemoteRows,
            "remoteReceived", tankTreaderRemoteReceived, "remoteSampled", tankTreaderRemoteSampled,
            "remoteOnScreenSamples", tankTreaderRemoteOnScreen,
            "remoteMissingProjectileSamples", tankTreaderRemoteMissingProjectile,
            "remoteMissingSpriteSamples", tankTreaderRemoteMissingSprite,
            "remoteRendererDisabledSamples", tankTreaderRemoteRendererDisabled,
            "remoteRowsDropped", tankTreaderRemoteRowsDropped,
            "remoteIdCapDropped", tankTreaderRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", TankTreaderRemoteMaximumIds, "remoteSampleLimit", TankTreaderRemoteMaximumSamples,
            "clientArrivalFrames", tankTreaderClientArrivalFrames,
            "clientFirstArrivalFrame", tankTreaderClientFirstArrival,
            "clientLastArrivalFrame", tankTreaderClientLastArrival,
            "windowFrames", tankTreaderWindowFrames, "windowBulletFrames", tankTreaderWindowBulletFrames,
            "windowPeakBullets", tankTreaderWindowPeakBullets, "windowCoveredVolley", tankTreaderVolleyCoveredWindow,
            "roomCameraCertificateRead", tankTreaderSawRoomCameraCertificate,
            "cameraFixtureFrames", tankTreaderCameraFixtureFrames, "cameraNativeFrames", tankTreaderCameraNativeFrames,
            "nonFiniteMeasurements", tankTreaderNonFiniteMeasurements,
            "inFireCaptures", tankTreaderInFireCaptures, "inFireCaptureLandings", TankTreaderCaptureLandings(),
            "unbound", tankTreaderUnbound, "duplicates", tankTreaderDuplicates,
            "unendedAtValidation", tankTreaderUnended,
            "hitUnbound", tankTreaderHitUnbound, "hits", TankTreaderHitRows(),
            "unappliedHits", TankTreaderUnappliedRows(),
            "hitLatched", tankTreaderPendingHits.Count, "hitNotApplied", tankTreaderHitNotApplied,
            "hitReentrantCalls", tankTreaderHitReentrantCalls, "hitUnlatched", tankTreaderHitUnlatched,
            "checks", tankTreaderChecks,
            "uncovered", tankTreaderUncovered, "uncoveredCount", tankTreaderUncoveredItems.Count,
            "uncoveredItems", tankTreaderUncoveredItems,
            "frameDrops", projectileCaseFrameDrops, "sampleSeconds", tankTreaderObservedSeconds,
            "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "scriptSpacingSeconds", TankTreaderScriptSpacingSeconds, "scriptSeconds", TankTreaderScriptSeconds,
            "drainSeconds", TankTreaderDrainSeconds, "maximumScripts", TankTreaderMaximumScripts,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "constants", ChancebulonObject(
                "startSpeed", TankTreaderStartSpeed, "decelerationTicks", TankTreaderDecelerationTicks,
                "hangTicks", TankTreaderHangTicks, "emitterStopMargin", TankTreaderEmitterStopMargin,
                "emitterStartWait", TankTreaderEmitterStartWait, "emitterCadence", TankTreaderEmitterCadence,
                "firstEmissionTick", TankTreaderFirstEmissionTick,
                "directions", TankTreaderSemicircleDirections, "groupSize", TankTreaderSemicircleGroupSize,
                "runLength", TankTreaderSemicircleRunLength, "phases", TankTreaderSemicirclePhases,
                "semicircleStep", TankTreaderSemicircleStep, "semicircleSpeed", TankTreaderSemicircleSpeed,
                "ringCount", TankTreaderRingCount, "ringFastSpeed", TankTreaderRingFastSpeed,
                "ringSlowOffset", TankTreaderRingSlowOffset, "ringSlowSpeed", TankTreaderRingSlowSpeed,
                "ringSlowNewSpeed", TankTreaderRingSlowNewSpeed, "ringSlowTerm", TankTreaderRingSlowTerm,
                "swayAmplitude", TankTreaderSwayAmplitude, "swayPeriodTicks", TankTreaderSwayPeriodTicks,
                "emitterStopOffset", TankTreaderEmitterStopOffset, "ringOffset", TankTreaderRingOffset),
            "boundary", "One complete original TankTreaderAreaDenial1 script per recorded round: the root fires its own single HugeBullet, that bullet's own Top() starts the original's own FireSemicircles task, drives the original's own 180-tick ChangeSpeed and hangs for the original's own 300 ticks before firing its own 72-shot double ring; the probe never constructs a bullet, never constructs a SpeedChangingBullet and never calls Fire itself. The four kinds of bullet are told apart by what the original's own Fire call really carried at the moment it ran -- the sub-Bullet instance it passed and the firing bullet's own live ManualControl and m_fireSemicircles state -- never by a class name in the source text and never by proximity. The bank is discovered from the live EnemyDatabase by the hugeBullet key, never by a guessed GUID. The parent's own sway is scored against the original's own 0.12 * (i / 300) * sin(i / 5 * PI) evaluated from the OBSERVED hang anchor and hang index, so it can never be refitted to the samples it scores. The emitter phase and the ring phase are two separate verdicts and neither can be answered by the other; a phase that did not happen is published as a false check and as an uncovered item attributed to that same group. The per-tick rows belong to the Motion axis only and are gated on it. rendererEnabled is Unity's Renderer.enabled component flag and is never presented as evidence that a bullet reached the screen; onScreenSamples is the separate, real viewport evidence. The in-fire PNGs are the human-checkable artifact and their rows carry the request frame.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("TankTreader evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static List<Dictionary<string, object>> TankTreaderIdRows(List<uint> ids)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (uint id in ids) rows.Add(ChancebulonObject("worldId", id));
        return rows;
    }

    private int TankTreaderCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in tankTreaderInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private List<Dictionary<string, object>> TankTreaderHitRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (TankTreaderHit hit in tankTreaderHits)
            rows.Add(ChancebulonObject("worldId", hit.worldId, "kind", hit.kind, "peer", hit.peer,
                "round", hit.round, "damage", hit.damage, "requestedDamage", hit.requestedDamage,
                "configuredDamage", hit.configuredDamage, "tick", hit.tick, "count", hit.count));
        return rows;
    }

    private List<Dictionary<string, object>> TankTreaderUnappliedRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (TankTreaderUnapplied unapplied in tankTreaderUnappliedHits)
            rows.Add(ChancebulonObject("worldId", unapplied.worldId, "kind", unapplied.kind, "peer", unapplied.peer,
                "requestedDamage", unapplied.requestedDamage,
                "healthDeltaReadable", unapplied.healthDeltaReadable, "landed", unapplied.landed,
                "tick", unapplied.tick));
        return rows;
    }
}
