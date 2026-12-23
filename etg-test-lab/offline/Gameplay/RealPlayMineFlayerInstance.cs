// #59: the original MineFlayerMineSeeking1 seeking mines and the real enemy each one becomes
// when it lands.
// Shape copied from etg-test-lab/offline/Gameplay/RealPlayShotgrubManAttackInstance.cs (#50/#51) and
// etg-test-lab/offline/Gameplay/RealPlayDraGunRocketInstance.cs (#66/#67); the A/B split, the four separately-answered
// conclusion groups, the arena identity gate and the fixture-health bookkeeping are the shared
// per-instance contract, not this ticket's invention.
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real MineFlayerMineSeeking1 script running on a real
//     AIBulletBank; the probe never constructs a MineBullet and never calls Fire itself. The root
//     registers its own ungoopable circle, waits, fires its own mines over its own 21-tick spacing,
//     flies its own five-bullet arc on the iterations its own gate accepts, and finally kills the
//     actors its own mines spawned.
//   * the bank is discovered from the live EnemyDatabase by the bank key the original's own mine
//     bullet asks for ("mine"), never by a guessed GUID: MineFlayerMineSeeking1 has zero referencers
//     in decompiled/. A scan with zero matches is FAIL_HARNESS and is never recorded as a product
//     failure.
//   * the spawn guid 566ecca5f3b04945ac6ce1f26dedbf4f IS a literal in the original's own source, so
//     it is used to identify the enemy the original spawns -- and what is published is what
//     EnemyDatabase.GetOrLoadByGuid really returned (its own EnemGuid and name), never the string.
//   * every quantity this driver asserts is one the original's own code decides from a constant in
//     the source: the 9/12 mine count and the health fraction that chose it, the 14-unit circle, the
//     60-tick flight and its 3.5-unit sinusoidal arc, the per-index WaitThenChargeBehavior delay
//     formula, the five-bullet 50-degree arc at speed 12, the 2-unit ungoopable circle. The RANDOM
//     parts (Random.Range(-60,60), BraveUtility.RandomBool, the aim angle at each iteration) are
//     MEASURED and published, and are never compared against a fabricated value.
//   * the two health branches are independently selectable samples with their own verdicts: a run
//     may ask for either one (-etgm-mineflayer-branch high|low) or both, and one branch's pass can
//     never stand in for the other's.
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
    private const string MineFlayerInstanceId = "mineflayer-seeking-mine-convert";
    private const string MineFlayerBranchArgument = "-etgm-mineflayer-branch";
    private const string MineFlayerBranchHigh = "high";
    private const string MineFlayerBranchLow = "low";
    private const string MineFlayerBranchBoth = "both";
    // The original's own nested bullet class. It is declared `private class MineBullet`, so it cannot
    // be named from this assembly; it is identified by the type name the original itself declares.
    private const string MineFlayerMineBulletName = "MineFlayerMineSeeking1+MineBullet";
    private const string MineFlayerScriptType = "MineFlayerMineSeeking1";
    // The bank key the original's own MineBullet constructor asks for (base("mine")).
    private const string MineFlayerBankKey = "mine";
    // The bank key the original's own arc resolves through: Fire(new Direction(...), new Speed(12f))
    // passes no BankName, and AIBulletBank.BulletSpawnedHandler falls back to the literal "default".
    private const string MineFlayerDefaultBankKey = "default";
    // decompiled/MineFlayerMineSeeking1.cs:48-58 -- every constant below is read from that source.
    private const int MineFlayerFlightTicks = 60;
    private const string MineFlayerEnemyGuid = "566ecca5f3b04945ac6ce1f26dedbf4f";
    private const float MineFlayerCircleRadius = 14f;
    private const float MineFlayerArcHalfWidth = 3.5f;
    private const int MineFlayerMineIntervalTicks = 21;
    private const int MineFlayerLeadInTicks = 72;
    private const int MineFlayerArcWaitTicks = 63;
    private const int MineFlayerArcIterations = 19;
    private const int MineFlayerArcBullets = 5;
    private const float MineFlayerArcSweep = 50f;
    private const float MineFlayerArcHalfSweep = 25f;
    private const float MineFlayerArcSpeed = 12f;
    private const float MineFlayerGoopRadius = 2f;
    private const float MineFlayerMineCountHighHealth = 9f;
    private const float MineFlayerMineCountLowHealth = 12f;
    private const float MineFlayerHealthThreshold = .5f;
    private const string MineFlayerKillSourceName = "Claymore Death";
    // decompiled/MineFlayerMineSeeking1.cs:98 -- the loop's own kill is exactly this damage value with
    // this source name. It is the ONLY thing counted as the root's kill: the landed enemy's own
    // self-immolation (float.MaxValue, Unstoppable), a chain explosion and the game's BossKillCam
    // (10000f, "Boss Kill") are all published as non-loop events instead.
    private const float MineFlayerLoopKillDamage = 1E+10f;
    private const string MineFlayerBossKillSourceName = "Boss Kill";
    // The mine's own straight track is the original's own model (truePosition += DegreesToVector(
    // Direction, Speed/60f) per tick, offset by (0, sin(i/60*PI) * 3.5f)). The residual is measured
    // against it from the OBSERVED spawn state and the observed goal, never fitted to the samples.
    private const float MineFlayerArcTolerance = .01f;
    private const float MineFlayerGeometryTolerance = .01f;
    // The two samples' own health settings. The branch identity is asserted from the fraction the
    // original's own GetCurrentHealthPercentage() really reported, so these only have to land on the
    // intended side of .5; the count is explained by the observed fraction, never by these literals.
    private const float MineFlayerHighHealthFraction = 1f;
    private const float MineFlayerLowHealthFraction = .4f;
    // One sample is one complete original root execution: 72 + 21*numMines + 63 + 21*19 ticks, plus
    // the flight of the last mine and the kill loop's own 3-tick waits. 9 mines is 723 ticks and 12 is
    // 786, so a whole sample fits well inside this budget (measured at the probe's own 60 fps clock).
    private const float MineFlayerSampleSeconds = 30f;
    // A window is the span both peers measure at once, and it carries exactly ONE complete sample.
    // The ticket's Performance load is 8 groups x two health branches = 16 complete original root
    // executions, i.e. about 210 s of the original's own clock (750 ticks / 12.5 s at 9 mines and
    // 822 ticks / 13.7 s at 12, kill loop included, plus the run's own spacing), while the runner's
    // own -ProjectileSeconds cap is 90 s. The
    // launch therefore runs the requested samples as serial windows inside this one process: the load
    // (16 complete root executions of the original) is unchanged and the verdict is their sum; only
    // the measurement is split, because the old shape demanded a single window hold every sample and
    // could therefore never complete a Performance run under that cap. This is the wait one window's
    // own barrier is given, above the sample's own deadline, so a peer that never answers it is a
    // failure rather than a silent shorter run.
    private const float MineFlayerWindowBarrierSeconds = 90f;
    private const int MineFlayerMotionRowsPerMine = 400;
    private const int MineFlayerMaximumSamples = 16;
    private const int MineFlayerRemoteMaximumIds = 4096;
    private const int MineFlayerRemoteMaximumSamples = 2400;
    private const int MineFlayerRemoteMaximumEnemies = 1024;
    private const int MineFlayerInFireCaptureLimit = 3;
    private const float MineFlayerInFireCaptureSpacing = 12f;

    private bool MineFlayerMode { get { return projectileInstanceId == MineFlayerInstanceId; } }

    // The branches this launch will really run, in the order they are run. The argument is the only
    // thing that selects them, so a run may ask for one branch alone and each branch is still a
    // complete sample of its own with its own verdict.
    private string MineFlayerBranchArgumentValue
    {
        get
        {
            string value = Arg(MineFlayerBranchArgument);
            if (value == MineFlayerBranchHigh || value == MineFlayerBranchLow
                || value == MineFlayerBranchBoth) return value;
            return MineFlayerBranchBoth;
        }
    }

    private List<string> MineFlayerBranches()
    {
        List<string> branches = new List<string>();
        string value = MineFlayerBranchArgumentValue;
        if (value != MineFlayerBranchLow) branches.Add(MineFlayerBranchHigh);
        if (value != MineFlayerBranchHigh) branches.Add(MineFlayerBranchLow);
        return branches;
    }

    private sealed class MineFlayerSample
    {
        public int ordinal, seed, expectedMineCount = -1;
        public string branch;
        public float healthFraction = -1f;
        public bool healthFractionRead, healthBranchMatched;
        public int startTick = -1, endTick = -1, startFrame = -1;
        public bool started, completed, timedOut;
        public bool goopRegistered, goopDeregistered;
        public int goopId = -1;
        public Vector2 goopCenter;
        public float goopRadius = -1f;
        public int goopRegistrations, goopDeregistrations;
        public bool goopCenterInRoom;
        public int rootTickAtLastMine = -1, rootTickAtFirstKill = -1;
        public bool killWindowOpened;
        public List<MineFlayerMine> mines = new List<MineFlayerMine>();
        public List<MineFlayerActor> actors = new List<MineFlayerActor>();
        public List<MineFlayerVolley> volleys = new List<MineFlayerVolley>();
        public List<Dictionary<string, object>> checks = new List<Dictionary<string, object>>();
        public List<string> uncovered = new List<string>();
        public bool passed, insufficient;
        public string insufficientReason;
        // D1: the fixture source is isolated for the sampling window, and each sample publishes the
        // facts that let an empty or short sample be attributed instead of silently read as "no load".
        public GameObject sourceObject;
        public bool sourceAliveAtSampleStart;
        public float playerHealthBefore = -1f, playerHealthAfter = -1f;
        public int killStartTick = -1, killSnapshotTick = -1;
        public bool killSnapshotOnSchedule;
        public int loopKillCount, nonLoopDeathCount;
        public int cleanedMines, cleanedArcBullets, cleanedActors, cleanedSourceObjects;
    }

    // One observation window: a span both peers measured at the same time, carrying one complete
    // original root execution on the authority. Its frame counts are this peer's own, kept per window
    // so a window that carried no live projectile is visible on its own instead of being averaged into
    // a longer span that did.
    private sealed class MineFlayerWindow
    {
        public int ordinal = -1, sampleOrdinal = -1;
        public string branch;
        public bool open, closed, sampleCompleted;
        public int startFrame = -1, endFrame = -1;
        public int frames, bulletFrames, peakBullets, peakEnemies;
        public float startSeconds = -1f, endSeconds = -1f;
    }

    private sealed class MineFlayerMine
    {
        public Bullet bullet;
        public Projectile projectile;
        public int ordinal, index = -1;
        public bool indexReadable, goalReadable;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components;
        public int spriteId;
        public float damage, width, height;
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        public Vector2 origin, goal;
        public float goalRadius = -1f, goalAngle = -1f, expectedDirection = float.NaN, expectedSpeed = float.NaN;
        public float directionAtFirstTick = float.NaN, speedAtFirstTick = float.NaN;
        public int firstTick = -1, lastTick = -1, sampledTicks, samples, endTick = -1, landTick = -1;
        public string termination, nativeTermination;
        public List<Dictionary<string, object>> motion = new List<Dictionary<string, object>>();
        public float worstArcResidual = -1f;
        public int arcSamples;
        public bool arcCovered, landed, endedByScript;
        public int actorOrdinalBefore = -1, actorOrdinalAfter = -1;
        public bool actorAddedOnLanding;
        // The actor this mine's own landing appended to the original's shared list. Resolved once, at
        // the growth event, so the attribution is the list's own order and not a later re-scan.
        public MineFlayerActor landedActor;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
    }

    private sealed class MineFlayerVolley
    {
        public int ordinal, rootTick = -1;
        public float aimAtFire = float.NaN, facingAngle = float.NaN;
        public int derivedIteration = -1;
        public bool iterationDerived;
        public bool facingGateHolds;
        public int rootFrame = -1;
        public List<MineFlayerArcBullet> bullets = new List<MineFlayerArcBullet>();
    }

    private sealed class MineFlayerArcBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public float direction, speed, damage;
        public uint worldId;
        public string bankKey, prefab, sprite, material;
        public int spriteId;
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        public int spawnTick = -1, endTick = -1, samples;
        public string nativeTermination;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
    }

    private sealed class MineFlayerActor
    {
        public AIActor actor;
        public int ordinal, enemyId = -1;
        public string name, guid, movementBehaviorType;
        public bool aliveAtSpawn, aliveAtKillWindow, aliveAtEnd;
        public bool explodeOnDeathAtSpawn, explodeOnDeathRemoved, killObserved, isReplica;
        public float movementDelay = -1f, expectedDelay = -1f;
        public int firstFrame = -1, lastFrame = -1, killFrame = -1, deadFrame = -1;
        public int removalSequence = -1, damageSequence = -1;
        public Vector2 spawnPosition;
        public float healthAtSpawn = -1f, healthAfterKill = -1f;
        public int samples;
        // D2: which sample this actor belongs to, and what the original's own kill loop did to it.
        // A loop kill is only the loop's Claymore Death; anything else is a non-loop death whose own
        // source name is published. The gate is reconstructed from the pre-loop snapshot and the
        // observed turn order, not from a reading taken after the loop already ran.
        public int sampleOrdinal = -1;
        public int loopKillCount, nonLoopDamageCount;
        public int loopKillTick = -1;
        public int firstDeathRootTick = -1;
        public string firstDeathSource;
        public bool gateReconstructed;
        public int gateTurnTick = -1;
    }

    private sealed class MineFlayerRemoteRow
    {
        public uint id;
        public int spriteId = -1, samples, missingProjectileSamples, missingSpriteSamples;
        public string spriteName, collection;
        public bool rendererEnabled;
        public int onScreenSamples, firstFrame, lastFrame;
        public float firstX, firstY, lastX, lastY;
        public List<Dictionary<string, object>> positions = new List<Dictionary<string, object>>();
    }

    private sealed class MineFlayerRemoteEnemy
    {
        public int id;
        public string guid, name;
        public bool aliveSeen, removed;
        public int firstFrame, lastFrame, samples;
        public float firstX, firstY, lastX, lastY;
        public List<Dictionary<string, object>> positions = new List<Dictionary<string, object>>();
    }

    private readonly List<MineFlayerSample> mineFlayerSamples = new List<MineFlayerSample>();
    private readonly List<MineFlayerWindow> mineFlayerWindows = new List<MineFlayerWindow>();
    private readonly Dictionary<Bullet, MineFlayerMine> mineFlayerMines = new Dictionary<Bullet, MineFlayerMine>();
    private readonly Dictionary<Bullet, MineFlayerArcBullet> mineFlayerArcBullets = new Dictionary<Bullet, MineFlayerArcBullet>();
    private readonly List<MineFlayerActor> mineFlayerActors = new List<MineFlayerActor>();
    private readonly List<GameObject> mineFlayerSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> mineFlayerChecks = new List<Dictionary<string, object>>();
    private readonly List<string> mineFlayerBankScan = new List<string>();
    private readonly List<string> mineFlayerUnobserved = new List<string>();
    private readonly List<string> mineFlayerUncoveredItems = new List<string>();
    private readonly List<string> mineFlayerUncoveredGroups = new List<string>();
    private readonly Dictionary<string, List<Dictionary<string, object>>> mineFlayerGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> mineFlayerGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<uint> mineFlayerHostIds = new List<uint>();
    private readonly List<uint> mineFlayerHostArcIds = new List<uint>();
    private readonly List<MineFlayerRemoteRow> mineFlayerRemoteRows = new List<MineFlayerRemoteRow>();
    private readonly List<MineFlayerRemoteEnemy> mineFlayerRemoteEnemies = new List<MineFlayerRemoteEnemy>();
    private readonly List<uint> mineFlayerRemoteIdCapDroppedIds = new List<uint>();
    private readonly List<Dictionary<string, object>> mineFlayerInFireCaptures = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> mineFlayerDestroyEvents = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> mineFlayerKillEvents = new List<Dictionary<string, object>>();
    // D2: damage that is not the root's own Claymore Death (self-immolation, chain explosions, the game's
    // BossKillCam) is published here with its own source name instead of being counted as a loop kill.
    private readonly List<Dictionary<string, object>> mineFlayerNonLoopEvents = new List<Dictionary<string, object>>();
    private readonly List<Dictionary<string, object>> mineFlayerGoopEvents = new List<Dictionary<string, object>>();
    // The original's own spawned-actor list, read by reflection from the live MineBullet instance it
    // hands to every mine. It is the list the original itself appends to, so the actors attributed to
    // this ticket are the ones the original's own code registered and no others.
    private IList mineFlayerSpawnedActors;
    private MineFlayerSample mineFlayerActiveSample;
    private BulletScriptSource mineFlayerSource;
    private Bullet mineFlayerRoot;
    private AIActor mineFlayerActor;
    private AIActor mineFlayerPrefabToSpawn;
    private AIActor mineFlayerMinePrefab;
    private AIBulletBank mineFlayerBank;
    private RoomHandler mineFlayerRoom;
    private string mineFlayerMatchedEntry, mineFlayerHarnessReason, mineFlayerGroup = "objectExists";
    private string mineFlayerPublishedGuid, mineFlayerPublishedName, mineFlayerPublishedEntry;
    private int mineFlayerBankMatches, mineFlayerBankScanned, mineFlayerBankNoHealth, mineFlayerBankNoMine;
    private int mineFlayerDefaultKeyMissing;
    private bool mineFlayerRunning, mineFlayerMotion, mineFlayerValidated, mineFlayerPassed, mineFlayerHarnessFailed;
    private bool mineFlayerSawRoomCameraCertificate;
    private int mineFlayerCameraFixtureFrames, mineFlayerCameraNativeFrames;
    private int mineFlayerUnbound, mineFlayerDuplicates, mineFlayerNonFiniteMeasurements;
    private int mineFlayerRemoteReceived, mineFlayerRemoteSampled, mineFlayerRemoteMissingProjectile;
    private int mineFlayerRemoteMissingSprite, mineFlayerRemoteRendererDisabled, mineFlayerRemoteOnScreen;
    private int mineFlayerRemoteRowsDropped, mineFlayerRemoteEnemyReceived, mineFlayerRemoteEnemyAlive;
    private int mineFlayerEnemyCapDropped;
    private int mineFlayerWindowFrames, mineFlayerWindowBulletFrames, mineFlayerWindowPeakBullets;
    private int mineFlayerWindowPeakEnemies;
    private MineFlayerWindow mineFlayerWindow;
    // The sample load this launch scheduled, set identically on both peers from the launch's own
    // arguments, so the client can require the same window count the authority really ran instead of
    // waiting for whatever the authority happened to do.
    private int mineFlayerRequestedGroups = -1, mineFlayerRequiredWindows = -1;
    private float mineFlayerWindowSeconds = -1f, mineFlayerSampleDeadline = -1f;
    private bool mineFlayerCaptureRequested;
    private int mineFlayerCaptureFailed;
    private float mineFlayerNextCaptureAt, mineFlayerStarted, mineFlayerObservedSeconds;
    private int mineFlayerSequence, mineFlayerKillNotApplied, mineFlayerKillUnrelated;
    private bool mineFlayerKillWindowArmed;
    // D1: the fixture source is the real boss, and its own mines' explosions can kill it. Its damage
    // gate is saved before sampling, held closed for the sampling window, and restored in the same
    // finally; the before/after values are published so the isolation is a receipt, not a claim.
    private bool mineFlayerSourcePreventAllDamageBefore, mineFlayerSourcePreventAllDamageAfter;
    private bool mineFlayerSourceImmune, mineFlayerSourceRestored, mineFlayerSourceDestroyedByGame;
    private bool mineFlayerBossKillCamTriggered;
    private float mineFlayerSourceHealthAtStart = -1f, mineFlayerSourceHealthAtEnd = -1f;
    private Vector3 mineFlayerSourcePoint;
    // The original's own emission calls, counted at the Fire call the ORIGINAL's root makes and
    // published beside the bullets the bank really created. The probe never calls Fire itself.
    private int mineFlayerRootFireCalls, mineFlayerRootMineFires, mineFlayerRootArcFires, mineFlayerRootOtherFires;

    private void InstallMineFlayerDiagnostics(Harmony observation)
    {
        if (!MineFlayerMode) return;
        mineFlayerMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // Fire is the original's own emission path. The four-argument overload is the one every named
        // call in the script resolves through, so the probe observes the real bullets without ever
        // calling Fire itself: the counter below is the original's own call, not the probe's.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerBeforeFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerBeforeTermination"));
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerAfterTick"));
        // The original's own ungoopable circle, registered before its first wait and deregistered after
        // its kill loop. Both are read where the original calls them, never inferred from the count of
        // mines that happened to fly.
        observation.Patch(AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "RegisterUngoopableCircle",
                new Type[] { typeof(Vector2), typeof(float) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerAfterGoopRegister"));
        observation.Patch(AccessTools.Method(typeof(DeadlyDeadlyGoopManager), "DeregisterUngoopableCircle",
                new Type[] { typeof(int) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerBeforeGoopDeregister"));
        // The kill loop's own damage: the original removes each spawned actor's ExplodeOnDeath and then
        // applies this exact call. Both sides are latched so the order is observed rather than assumed.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerBeforeApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerAfterApplyDamage"));
        // Object.Destroy is the CALL SITE the original uses for the ExplodeOnDeath removal. Unity
        // defers the real destruction to the end of the frame, so the call site is the only place the
        // "removed first, then damaged" order can be read as the original wrote it.
        // Harmony binds a patch argument BY NAME, so the handler's parameter must carry the patched
        // method's own parameter name: UnityEngine.Object.Destroy(UnityEngine.Object obj). A name the
        // original does not declare (the #59 Motion run used "target") is refused by HarmonyX at
        // Patch() time with: Parameter "target" not found in method static void
        // UnityEngine.Object::Destroy(UnityEngine.Object obj). The install is deliberately not wrapped
        // in try/catch, so that refusal aborted Awake before the first frame -- the
        // STARTUP_NO_FRAME_HEARTBEAT A the runner recorded.
        observation.Patch(AccessTools.Method(typeof(UnityEngine.Object), "Destroy",
                new Type[] { typeof(UnityEngine.Object) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MineFlayerBeforeDestroy"));
    }

    public static void MineFlayerBeforeFire(Bullet __instance, Bullet bullet)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning || bullet == null || __instance == null) return;
        // Bullet.Fire is patched on the TYPE, so this prefix runs for every bullet script in the world
        // while a sample is running. These counters are meant to be the ORIGINAL's own root emissions,
        // so the firing instance is checked against the root this driver registered for the active
        // sample. decompiled/Brave.BulletScript/Bullet.cs:352-382 shows Fire is an INSTANCE method of
        // Bullet (every overload converges on Fire(Offset, Direction, Speed, Bullet)), and
        // decompiled/Brave.BulletScript/Script.cs:3 shows Script : Bullet -- so __instance is the bullet
        // that called Fire, and for the original's own Top that is exactly
        // BulletScriptSource.RootBullet, the object this driver stores as mineFlayerRoot. Without the
        // identity test any other actor firing during the window was published as one of this ticket's
        // fires, which is a wrong number rather than a missing one.
        if (!ReferenceEquals(__instance, p.mineFlayerRoot)) return;
        // The probe never calls Fire itself; this counts the Fire calls the ORIGINAL's own root made,
        // published beside the bullets the bank really created so a gap between the two is visible.
        p.mineFlayerRootFireCalls++;
        string name = bullet.GetType().FullName;
        if (name == MineFlayerMineBulletName) p.mineFlayerRootMineFires++;
        else if (bullet.GetType() == typeof(Bullet)) p.mineFlayerRootArcFires++;
        else p.mineFlayerRootOtherFires++;
    }

    public static void MineFlayerBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordMineFlayerTermination(deadBullet, "script_vanish");
    }

    public static void MineFlayerBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordMineFlayerTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordMineFlayerTermination(Bullet bullet, string reason)
    {
        if (!mineFlayerRunning || bullet == null) return;
        MineFlayerMine mine;
        if (mineFlayerMines.TryGetValue(bullet, out mine))
        {
            RefreshMineFlayerMineId(mine);
            // Vanish() reaches BulletManager.DestroyBullet -> DieInAir -> HandleBulletDestruction, so a
            // script Vanish and a plain air expiry both arrive here as DieInAir. The script_vanish hook
            // is what separates the original's own Vanish from a plain air expiry, and the native
            // DestroyType is what separates either of them from a real collision; both are recorded, on
            // their own fields, so neither can be read as the other.
            if (reason == "script_vanish") mine.endedByScript = true;
            if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
            {
                mine.nativeTermination = reason.Substring("native_termination:".Length);
                mine.termination = reason;
            }
            if (mine.endTick < 0)
            {
                mine.endTick = bullet.Tick;
                if (mine.termination == null) mine.termination = reason;
            }
            return;
        }
        MineFlayerArcBullet arc;
        if (mineFlayerArcBullets.TryGetValue(bullet, out arc))
        {
            RefreshMineFlayerArcId(arc);
            if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
                arc.nativeTermination = reason.Substring("native_termination:".Length);
            if (arc.endTick < 0) arc.endTick = bullet.Tick;
        }
    }

    public static void MineFlayerAfterGoopRegister(Vector2 center, float radius, int __result)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning) return;
        p.RecordMineFlayerGoop("register", __result, center, radius);
    }

    public static void MineFlayerBeforeGoopDeregister(int id)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning) return;
        p.RecordMineFlayerGoop("deregister", id, Vector2.zero, -1f);
    }

    private void RecordMineFlayerGoop(string kind, int id, Vector2 center, float radius)
    {
        mineFlayerGoopEvents.Add(ChancebulonObject("kind", kind, "id", id,
            "centerX", center.x, "centerY", center.y, "radius", radius,
            "frame", Time.frameCount, "rootTick", mineFlayerRoot == null ? -1 : mineFlayerRoot.Tick,
            "sample", mineFlayerActiveSample == null ? -1 : mineFlayerActiveSample.ordinal));
        MineFlayerSample sample = mineFlayerActiveSample;
        if (sample == null) return;
        if (kind == "register")
        {
            sample.goopRegistrations++;
            if (sample.goopId < 0 && Mathf.Abs(radius - MineFlayerGoopRadius) < .0001f)
            {
                sample.goopId = id;
                sample.goopCenter = center;
                sample.goopRadius = radius;
                sample.goopRegistered = true;
                if (mineFlayerRoom != null && mineFlayerRoom.area != null)
                {
                    // The registered circle's own centre lies inside the room's unit rectangle. This is
                    // the same rectangle the fixture's own clearance scan uses, read here as a bounds
                    // test on the real centre rather than a restatement of where the source stood.
                    Vector2 bottomLeft = mineFlayerRoom.area.UnitBottomLeft;
                    Vector2 topRight = mineFlayerRoom.area.UnitTopRight;
                    sample.goopCenterInRoom = center.x >= bottomLeft.x && center.x <= topRight.x
                        && center.y >= bottomLeft.y && center.y <= topRight.y;
                }
            }
            return;
        }
        sample.goopDeregistrations++;
        if (!sample.goopDeregistered && sample.goopId >= 0 && id == sample.goopId)
            sample.goopDeregistered = true;
    }

    public static void MineFlayerBeforeDestroy(UnityEngine.Object obj)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning) return;
        // decompiled/MineFlayerMineSeeking1.cs:93-96 destroys the ExplodeOnDeath component it removed
        // from the actor it just spawned, so the argument really is that component; anything else the
        // game destroys while a sample runs is not one of this ticket's actors and is dropped.
        p.RecordMineFlayerDestroy(obj as Component);
    }

    private void RecordMineFlayerDestroy(Component target)
    {
        ExplodeOnDeath explode = target as ExplodeOnDeath;
        if (explode == null) return;
        int sequence = ++mineFlayerSequence;
        AIActor owner = explode.aiActor;
        MineFlayerActor record = FindMineFlayerActor(owner);
        if (record == null) return;
        record.explodeOnDeathRemoved = true;
        record.removalSequence = sequence;
        mineFlayerDestroyEvents.Add(ChancebulonObject("sample", record.sampleOrdinal,
            "actor", record.ordinal, "sequence", sequence,
            "frame", Time.frameCount, "rootTick", mineFlayerRoot == null ? -1 : mineFlayerRoot.Tick));
    }

    public static void MineFlayerBeforeApplyDamage(HealthHaver __instance, float damage, string sourceName)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning || __instance == null) return;
        MineFlayerActor record = p.FindMineFlayerActorByHealth(__instance);
        if (record == null) return;
        int sequence = ++p.mineFlayerSequence;
        int rootTick = p.mineFlayerRoot == null ? -1 : p.mineFlayerRoot.Tick;
        // decompiled/MineFlayerMineSeeking1.cs:98 -- only this exact damage/source pair is the root's
        // own kill. Anything else that hits a landed actor is a non-loop event (the enemy's own
        // self-immolation, a chain explosion, or the game's BossKillCam) and is published as such.
        bool loopKill = damage == MineFlayerLoopKillDamage
            && String.Equals(sourceName, MineFlayerKillSourceName, StringComparison.Ordinal);
        if (loopKill)
        {
            record.killObserved = true;
            record.loopKillCount++;
            record.loopKillTick = rootTick;
            record.damageSequence = sequence;
            record.killFrame = Time.frameCount;
            p.mineFlayerKillEvents.Add(ChancebulonObject("sample", record.sampleOrdinal,
                "actor", record.ordinal, "guid", record.guid, "damage", damage, "sourceName", sourceName,
                "sequence", sequence, "frame", Time.frameCount, "rootTick", rootTick,
                "hadExplodeOnDeath", record.explodeOnDeathAtSpawn,
                "explodeOnDeathRemovedFirst", record.explodeOnDeathRemoved
                    && record.removalSequence > 0 && record.removalSequence < sequence));
            return;
        }
        record.nonLoopDamageCount++;
        p.mineFlayerKillUnrelated++;
        if (String.Equals(sourceName, MineFlayerBossKillSourceName, StringComparison.Ordinal))
            p.mineFlayerBossKillCamTriggered = true;
        p.mineFlayerNonLoopEvents.Add(ChancebulonObject("sample", record.sampleOrdinal,
            "actor", record.ordinal, "guid", record.guid, "damage", damage, "sourceName", sourceName,
            "sequence", sequence, "frame", Time.frameCount, "rootTick", rootTick,
            "hadExplodeOnDeath", record.explodeOnDeathAtSpawn));
    }

    public static void MineFlayerAfterApplyDamage(HealthHaver __instance, float damage, string sourceName)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning || __instance == null) return;
        MineFlayerActor record = p.FindMineFlayerActorByHealth(__instance);
        if (record == null) return;
        record.healthAfterKill = __instance.GetCurrentHealth();
        bool loopKill = damage == MineFlayerLoopKillDamage
            && String.Equals(sourceName, MineFlayerKillSourceName, StringComparison.Ordinal);
        if (loopKill && record.healthAfterKill > 0f) p.mineFlayerKillNotApplied++;
        if (record.healthAfterKill <= 0f && record.firstDeathRootTick < 0)
        {
            record.firstDeathRootTick = p.mineFlayerRoot == null ? -1 : p.mineFlayerRoot.Tick;
            record.firstDeathSource = sourceName;
        }
    }

    private MineFlayerActor FindMineFlayerActor(AIActor actor)
    {
        if (actor == null) return null;
        foreach (MineFlayerActor record in mineFlayerActors)
            if (ReferenceEquals(record.actor, actor)) return record;
        return null;
    }

    private MineFlayerActor FindMineFlayerActorByHealth(HealthHaver haver)
    {
        foreach (MineFlayerActor record in mineFlayerActors)
            if (record.actor != null && ReferenceEquals(record.actor.healthHaver, haver)) return record;
        return null;
    }

    // The real native spawn callback. The original's own nested MineBullet and its own plain arc
    // Bullet are told apart by the class the original itself instantiates, never by a launch argument
    // and never by proximity.
    private void OnMineFlayerSpawned(Bullet bullet, Projectile projectile)
    {
        if (!mineFlayerRunning || bullet == null || projectile == null) return;
        if (mineFlayerMines.ContainsKey(bullet) || mineFlayerArcBullets.ContainsKey(bullet))
        { mineFlayerDuplicates++; return; }
        if (bullet.GetType().FullName == MineFlayerMineBulletName) { RecordMineFlayerMine(bullet, projectile); return; }
        if (bullet.GetType() == typeof(Bullet)) { RecordMineFlayerArcBullet(bullet, projectile); return; }
        mineFlayerUnbound++;
    }

    private void RecordMineFlayerMine(Bullet bullet, Projectile projectile)
    {
        MineFlayerSample sample = mineFlayerActiveSample;
        if (sample == null) { mineFlayerUnbound++; return; }
        MineFlayerMine mine = new MineFlayerMine
        {
            bullet = bullet,
            projectile = projectile,
            ordinal = sample.mines.Count,
            bankKey = String.IsNullOrEmpty(bullet.BankName) ? MineFlayerDefaultBankKey : bullet.BankName,
            origin = bullet.Position,
            firstTick = bullet.Tick,
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled,
            prefab = projectile.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name
        };
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        mine.components = String.Join(";", components.ToArray());
        if (projectile.sprite != null)
        {
            mine.width = projectile.sprite.GetBounds().size.x;
            mine.height = projectile.sprite.GetBounds().size.y;
        }
        // The original's own private state on the live instance: the goal it computed, the per-index
        // value it will turn into the spawned actor's charge delay, and the shared list it appends the
        // real spawned actors to. Read from the object the original itself built.
        try
        {
            FieldInfo indexField = AccessTools.Field(bullet.GetType(), "m_index");
            if (indexField != null) { mine.index = (int)indexField.GetValue(bullet); mine.indexReadable = true; }
            FieldInfo goalField = AccessTools.Field(bullet.GetType(), "m_goalPos");
            if (goalField != null) { mine.goal = (Vector2)goalField.GetValue(bullet); mine.goalReadable = true; }
            FieldInfo actorsField = AccessTools.Field(bullet.GetType(), "m_spawnedActors");
            if (actorsField != null && mineFlayerSpawnedActors == null)
                mineFlayerSpawnedActors = actorsField.GetValue(bullet) as IList;
        }
        catch (Exception error) { Log("MINEFLAYER reflection-error " + error.Message); }
        // The straight Direction/Speed the original's own Top computes from the goal it stored. They are
        // derived HERE, at spawn, and not in the validator: the per-tick arc residual is evaluated
        // against them while the flight runs, so a value computed after the fact would leave every
        // sample uncovered instead of measuring the arc.
        if (mine.goalReadable)
        {
            mine.expectedDirection = (mine.goal - mine.origin).ToAngle();
            mine.expectedSpeed = Vector2.Distance(mine.goal, mine.origin);
        }
        mine.worldId = MineFlayerProjectileId(projectile);
        sample.mines.Add(mine);
        mineFlayerMines.Add(bullet, mine);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (mineFlayerRunning && mine.endTick < 0) mine.endTick = bullet.Tick;
        };
        Log("MINEFLAYER mine sample=" + sample.ordinal + " ordinal=" + mine.ordinal + " index=" + mine.index
            + " bank=" + mine.bankKey + " prefab=" + mine.prefab + " size=" + mine.width + "x" + mine.height
            + " damage=" + mine.damage + " direction=" + bullet.Direction + " speed=" + bullet.Speed
            + " origin=" + Vec(mine.origin) + " goal=" + Vec(mine.goal) + " player=" + mine.hitsPlayer);
    }

    private void RecordMineFlayerArcBullet(Bullet bullet, Projectile projectile)
    {
        MineFlayerSample sample = mineFlayerActiveSample;
        if (sample == null) { mineFlayerUnbound++; return; }
        int rootTick = mineFlayerRoot == null ? -1 : mineFlayerRoot.Tick;
        MineFlayerVolley volley = null;
        if (sample.volleys.Count > 0)
        {
            MineFlayerVolley last = sample.volleys[sample.volleys.Count - 1];
            if (last.rootTick == rootTick && last.bullets.Count < MineFlayerArcBullets) volley = last;
        }
        if (volley == null)
        {
            volley = new MineFlayerVolley { ordinal = sample.volleys.Count, rootTick = rootTick, rootFrame = Time.frameCount };
            // The arc is centred on the aim the original itself took at that iteration:
            // SubdivideArc(targetAngle - 25f, 50f, 5, l) with
            // targetAngle = (PlayerManager.PlayerPosition() - Position).ToAngle().
            if (mineFlayerBank != null && mineFlayerRoot != null)
                volley.aimAtFire = (mineFlayerBank.PlayerPosition() - mineFlayerRoot.Position).ToAngle();
            MineFlayerDeriveIteration(sample, volley);
            sample.volleys.Add(volley);
        }
        MineFlayerArcBullet arc = new MineFlayerArcBullet
        {
            bullet = bullet,
            projectile = projectile,
            bankKey = String.IsNullOrEmpty(bullet.BankName) ? MineFlayerDefaultBankKey : bullet.BankName,
            direction = bullet.Direction,
            speed = bullet.Speed,
            spawnTick = bullet.Tick,
            damage = projectile.baseData == null ? 0f : projectile.baseData.damage,
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled,
            prefab = projectile.name,
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name
        };
        arc.worldId = MineFlayerProjectileId(projectile);
        volley.bullets.Add(arc);
        mineFlayerArcBullets.Add(bullet, arc);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (mineFlayerRunning && arc.endTick < 0) arc.endTick = bullet.Tick;
        };
    }

    // The iteration index of the root's own 19-iteration arc loop, derived from the tenability of the
    // original's own schedule and then CHECKED against the loop's own bounds. It is a derived
    // observation, published with its own coverage flag: an unclean derivation never becomes a failed
    // assertion, because the schedule arithmetic is the probe's, not the ticket's.
    private void MineFlayerDeriveIteration(MineFlayerSample sample, MineFlayerVolley volley)
    {
        if (!sample.healthFractionRead || volley.rootTick < 0) return;
        // decompiled/MineFlayerMineSeeking1.cs:62-74 -- the arc loop is NOT entered right after the last
        // mine's own Wait(21): the original runs `yield return Wait(63)` in between, so iteration j
        // executes at 72 + 21*numMines + 63 + 21j. Leaving the 63 out shifted every derived iteration by
        // exactly 3 (63 / 21), which is what made the published derivedIteration, facingAngle and
        // facingGateHolds disagree with the iteration the arc was really fired on. The same sum is
        // already used by MineFlayerArmKillWindow, so the two schedules now agree.
        int loopStart = MineFlayerLeadInTicks + MineFlayerMineIntervalTicks * sample.expectedMineCount
            + MineFlayerArcWaitTicks;
        int delta = volley.rootTick - loopStart;
        if (delta < 0 || delta % MineFlayerMineIntervalTicks != 0) return;
        int iteration = delta / MineFlayerMineIntervalTicks;
        if (iteration < 0 || iteration >= MineFlayerArcIterations) return;
        volley.derivedIteration = iteration;
        volley.iterationDerived = true;
        volley.facingAngle = (iteration % 2 != 0) ? 180f : 0f;
        if (!float.IsNaN(volley.aimAtFire))
            volley.facingGateHolds = BraveMathCollege.AbsAngleBetween(volley.facingAngle, volley.aimAtFire) < 90f;
    }

    public static void MineFlayerAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.mineFlayerRunning || __instance == null) return;
        MineFlayerMine mine;
        if (p.mineFlayerMines.TryGetValue(__instance, out mine))
        {
            if (__instance.Destroyed) return;
            p.RefreshMineFlayerMineId(mine);
            int tick = __instance.Tick;
            if (tick < 1) return;
            // The one first-tick read the original's own Top decides: it sets ManualControl, then
            // Direction = (m_goalPos - Position).ToAngle() and Speed = Distance(m_goalPos, Position).
            // It is taken in BOTH measurements, because it is a single value the script assigns once,
            // not a per-tick trajectory row.
            if (float.IsNaN(mine.directionAtFirstTick))
            {
                mine.directionAtFirstTick = __instance.Direction;
                mine.speedAtFirstTick = __instance.Speed;
            }
            if (!p.mineFlayerMotion) return;
            if (tick <= mine.sampledTicks) return;
            if (mine.firstTick < 0) mine.firstTick = tick;
            mine.lastTick = tick;
            mine.sampledTicks = tick;
            mine.samples++;
            float residual = p.MineFlayerArcResidual(mine, tick, __instance.Position);
            bool finite = !float.IsNaN(residual) && !float.IsInfinity(residual);
            if (finite)
            {
                mine.arcSamples++;
                mine.arcCovered = true;
                if (mine.worstArcResidual < 0f || residual > mine.worstArcResidual) mine.worstArcResidual = residual;
            }
            if (mine.motion.Count < MineFlayerMotionRowsPerMine)
                mine.motion.Add(ChancebulonObject("tick", tick,
                    "x", __instance.Position.x, "y", __instance.Position.y,
                    "direction", __instance.Direction, "speed", __instance.Speed,
                    "manualControl", __instance.ManualControl,
                    "arcResidual", finite ? residual : float.NaN));
            return;
        }
        MineFlayerArcBullet arc;
        if (p.mineFlayerArcBullets.TryGetValue(__instance, out arc))
        {
            if (__instance.Destroyed) return;
            p.RefreshMineFlayerArcId(arc);
            arc.samples++;
        }
    }

    // The original's own flight model, evaluated read-only from the OBSERVED spawn state and the
    // goal the original itself stored on the bullet:
    //   truePosition += DegreesToVector(Direction, Speed / 60f)   (60 times, from the spawn position)
    //   Position = truePosition + (0, sin(i / 60f * PI) * 3.5f)
    // Nothing here is fitted to the samples it is compared against.
    private float MineFlayerArcResidual(MineFlayerMine mine, int tick, Vector2 observed)
    {
        if (!mine.goalReadable || float.IsNaN(mine.expectedDirection) || float.IsNaN(mine.expectedSpeed))
            return float.NaN;
        Vector2 step = BraveMathCollege.DegreesToVector(mine.expectedDirection, mine.expectedSpeed / (float)MineFlayerFlightTicks);
        Vector2 centre = mine.origin + step * (float)tick;
        float arc = Mathf.Sin((float)(tick - 1) / (float)MineFlayerFlightTicks * (float)Math.PI) * MineFlayerArcHalfWidth;
        Vector2 expected = centre + new Vector2(0f, arc);
        return Vector2.Distance(observed, expected);
    }

    private void RefreshMineFlayerMineId(MineFlayerMine mine)
    {
        if (mine.worldId != 0 || mine.projectile == null) return;
        mine.worldId = MineFlayerProjectileId(mine.projectile);
    }

    private void RefreshMineFlayerArcId(MineFlayerArcBullet arc)
    {
        if (arc.worldId != 0 || arc.projectile == null) return;
        arc.worldId = MineFlayerProjectileId(arc.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns
    // hostProjectileIds and the client owns remoteProjectileIds.
    private uint MineFlayerProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void MineFlayerCheck(bool passed, string name)
    {
        mineFlayerChecks.Add(ChancebulonObject("name", name, "passed", passed));
        List<Dictionary<string, object>> group;
        if (!mineFlayerGroups.TryGetValue(mineFlayerGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            mineFlayerGroups.Add(mineFlayerGroup, group);
        }
        group.Add(ChancebulonObject("name", name, "passed", passed));
        Log("MINEFLAYER-CHECK " + passed + " " + name);
    }

    private void MineFlayerSampleCheck(MineFlayerSample sample, string group, bool passed, string name)
    {
        MineFlayerGroupCheck(group, passed, name);
        if (sample != null) sample.checks.Add(ChancebulonObject("name", group + ": " + name, "passed", passed));
    }

    private void MineFlayerGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!mineFlayerGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            mineFlayerGroups.Add(group, checks);
        }
        checks.Add(ChancebulonObject("name", name, "passed", passed));
        mineFlayerChecks.Add(ChancebulonObject("name", group + ": " + name, "passed", passed));
        Log("MINEFLAYER-GROUP-" + group + " " + passed + " " + name);
    }

    private void MineFlayerHarnessFailure(string reason)
    {
        mineFlayerHarnessFailed = true;
        if (mineFlayerHarnessReason == null) mineFlayerHarnessReason = reason;
        Log("MINEFLAYER-HARNESS-FAILURE " + reason);
    }

    private void MineFlayerSampleUncovered(MineFlayerSample sample, string name, string why)
    {
        string item = name + " -- " + why;
        if (sample != null)
        {
            sample.uncovered.Add(item);
            sample.insufficient = true;
            if (sample.insufficientReason == null) sample.insufficientReason = name;
        }
        mineFlayerUncoveredItems.Add((sample == null ? "" : "sample " + sample.ordinal + " (" + sample.branch + "): ") + item);
        mineFlayerUncoveredGroups.Add(mineFlayerGroup + ": " + name);
        Log("MINEFLAYER-UNCOVERED " + name + " (" + why + ")");
    }

    private void MineFlayerUnobserved(string group, string name, string why)
    {
        mineFlayerUnobserved.Add(group + ": " + name + " -- " + why);
        Log("MINEFLAYER-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private bool MineFlayerFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        mineFlayerNonFiniteMeasurements++;
        return false;
    }

    // Bank discovery: MineFlayerMineSeeking1 has zero referencers in decompiled/, so the only honest
    // way to find the actor that carries it is to ask the live database for a prefab whose real bank
    // exposes the key the original's own MineBullet constructor asks for. No GUID is guessed.
    private bool DiscoverMineFlayerBank(out string problem)
    {
        problem = null;
        mineFlayerBankScan.Clear();
        mineFlayerPrefabToSpawn = null;
        mineFlayerDefaultKeyMissing = 0;
        if (EnemyDatabase.Instance == null)
        {
            problem = "EnemyDatabase is not available.";
            return false;
        }
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        int scanned = 0;
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null) continue;
            scanned++;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original's root reads the bank's health haver on its very first tick, before it
            // fires anything, so a prefab without one would only produce an NRE far from its cause.
            if (prefab.healthHaver == null) { mineFlayerBankNoHealth++; continue; }
            if (!MineFlayerHasBankKey(prefab.bulletBank, MineFlayerBankKey)) { mineFlayerBankNoMine++; continue; }
            if (!MineFlayerHasBankKey(prefab.bulletBank, MineFlayerDefaultBankKey)) mineFlayerDefaultKeyMissing++;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        mineFlayerBankScanned = scanned;
        mineFlayerBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes the bank key " + MineFlayerBankKey + " with a health haver.";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            mineFlayerBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        mineFlayerMatchedEntry = candidates[0].Key;
        mineFlayerPrefabToSpawn = candidates[0].Value;
        // The spawned enemy the original names by literal GUID inside its own MineBullet.Top. What is
        // published is what the database really returned, never the string the source carries.
        try
        {
            mineFlayerMinePrefab = EnemyDatabase.GetOrLoadByGuid(MineFlayerEnemyGuid);
            if (mineFlayerMinePrefab != null)
            {
                mineFlayerPublishedGuid = mineFlayerMinePrefab.EnemyGuid;
                mineFlayerPublishedName = mineFlayerMinePrefab.name;
                mineFlayerPublishedEntry = mineFlayerMinePrefab.name;
            }
        }
        catch (Exception error) { Log("MINEFLAYER mine-prefab-error " + error); }
        return true;
    }

    private static bool MineFlayerHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && String.Equals(entry.Name, key, StringComparison.OrdinalIgnoreCase)
                && entry.BulletObject != null) return true;
        return false;
    }

    // The original's own spawned-actor list, polled once per frame while a sample runs. The list is the
    // one the original's own code appends to, so an actor is attributed to this ticket because the
    // original registered it and for no other reason. Its ORDER is the mines' own order: the root fires
    // mine k at tick 72 + 21k and every mine flies exactly the same 60 ticks, so the actor appended for
    // mine k sits at list position k. That is asserted from the index the original itself set on the
    // bullet, never assumed -- an out-of-order landing is a failed check, not a re-sort.
    private void MineFlayerPollActors()
    {
        if (mineFlayerSpawnedActors == null || mineFlayerActiveSample == null) return;
        MineFlayerSample sample = mineFlayerActiveSample;
        for (int i = 0; i < mineFlayerSpawnedActors.Count; i++)
        {
            AIActor actor = mineFlayerSpawnedActors[i] as AIActor;
            if (actor == null) continue;
            MineFlayerActor record = FindMineFlayerActor(actor);
            if (record == null)
            {
                record = new MineFlayerActor
                {
                    actor = actor,
                    ordinal = i,
                    sampleOrdinal = sample.ordinal,
                    name = actor.name,
                    guid = actor.EnemyGuid,
                    aliveAtSpawn = actor.healthHaver != null && actor.healthHaver.IsAlive,
                    healthAtSpawn = actor.healthHaver == null ? -1f : actor.healthHaver.GetCurrentHealth(),
                    explodeOnDeathAtSpawn = actor.GetComponent<ExplodeOnDeath>() != null,
                    isReplica = MineFlayerIsReplica(actor),
                    firstFrame = Time.frameCount,
                    spawnPosition = actor.specRigidbody == null ? Vector2.zero : actor.specRigidbody.UnitCenter
                };
                if (actor.behaviorSpeculator != null && actor.behaviorSpeculator.MovementBehaviors != null
                    && actor.behaviorSpeculator.MovementBehaviors.Count > 0)
                {
                    MovementBehaviorBase movement = actor.behaviorSpeculator.MovementBehaviors[0];
                    if (movement != null) record.movementBehaviorType = movement.GetType().FullName;
                }
                mineFlayerActors.Add(record);
                sample.actors.Add(record);
                // The original appends inside the mine's own Top right after its own AIActor.Spawn, so the
                // actor at list position i is the landing of the i-th mine this sample's root fired. The
                // attribution is that ORDER, and the ticket's per-index claim is then checked separately:
                // the index the original itself stored on that mine must equal this list position.
                if (i < sample.mines.Count)
                {
                    MineFlayerMine mine = sample.mines[i];
                    if (mine.landedActor == null)
                    {
                        mine.landedActor = record;
                        mine.actorOrdinalAfter = i;
                        mine.actorOrdinalBefore = i - 1;
                        mine.actorAddedOnLanding = true;
                        mine.landed = true;
                        mine.landTick = mineFlayerRoot == null ? -1 : mineFlayerRoot.Tick;
                        if (sample.rootTickAtLastMine < 0 || i + 1 == sample.expectedMineCount)
                            sample.rootTickAtLastMine = mine.landTick;
                    }
                }
                Log("MINEFLAYER actor ordinal=" + record.ordinal + " name=" + record.name + " guid=" + record.guid
                    + " alive=" + record.aliveAtSpawn + " behavior=" + record.movementBehaviorType
                    + " explode=" + record.explodeOnDeathAtSpawn + " replica=" + record.isReplica);
            }
            record.lastFrame = Time.frameCount;
            record.samples++;
            record.aliveAtEnd = actor.healthHaver != null && actor.healthHaver.IsAlive;
            // The state the original's own kill loop would have found. It is the LAST observation taken
            // before the loop's own tick, not the state at the moment the probe happens to notice the
            // window opened: the loop's first damage happens inside the same script tick as its gate, so
            // a reading taken after that tick would report the killed state as the pre-kill state.
            if (!mineFlayerKillWindowArmed)
                record.aliveAtKillWindow = actor.healthHaver != null && actor.healthHaver.IsAlive;
            if (actor.healthHaver != null && !actor.healthHaver.IsAlive && record.deadFrame < 0)
                record.deadFrame = Time.frameCount;
            if (record.enemyId < 0) record.enemyId = MineFlayerEnemyIdOf(actor);
            // The original assigns Delay AFTER its AIActor.Spawn call, so the first read can land before
            // the assignment. The formula's own minimum over 0..11 is 4.9, so a non-positive reading is
            // "not assigned yet" and the field is re-read until the original's own value is visible.
            if (record.movementDelay <= 0f)
            {
                if (actor.behaviorSpeculator != null && actor.behaviorSpeculator.MovementBehaviors != null
                    && actor.behaviorSpeculator.MovementBehaviors.Count > 0)
                {
                    WaitThenChargeBehavior charge = actor.behaviorSpeculator.MovementBehaviors[0] as WaitThenChargeBehavior;
                    if (charge != null)
                    {
                        record.movementBehaviorType = charge.GetType().FullName;
                        record.movementDelay = charge.Delay;
                    }
                }
            }
            if (record.expectedDelay < 0f)
            {
                // Delay = (9 - m_index) * 0.35f + 0.7f * m_index, with the index the original itself
                // handed to this landing's mine.
                foreach (MineFlayerMine mine in sample.mines)
                    if (mine.landedActor == record && mine.indexReadable)
                        record.expectedDelay = (float)(9 - mine.index) * .35f + .7f * (float)mine.index;
            }
        }
    }

    // The product's own enemy id for this actor, read from the authority's live enemy table. -1 means
    // the actor is not registered yet, which is a not-observed state and never a zero.
    private int MineFlayerEnemyIdOf(AIActor actor)
    {
        if (actor == null) return -1;
        try
        {
            foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                if (Member<AIActor>(entry.Value, "actor") == actor)
                    return Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
        }
        catch (Exception) { }
        return -1;
    }

    private static bool MineFlayerIsReplica(AIActor actor)
    {
        if (actor == null) return false;
        Component[] components = actor.GetComponentsInParent<Component>();
        for (int i = 0; i < components.Length; i++)
        {
            if (components[i] == null) continue;
            if (components[i].GetType().FullName == "EtgMultiplayer.NetworkEnemyReplica") return true;
        }
        return false;
    }

    private Camera MineFlayerCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool MineFlayerOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    // The per-frame sampler, dispatched from the probe's own LateUpdate while this driver runs.
    private void ObserveMineFlayerFrame()
    {
        if (!mineFlayerRunning) return;
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            mineFlayerWindowFrames++;
            if (alive > mineFlayerWindowPeakBullets) mineFlayerWindowPeakBullets = alive;
            if (alive > 0) mineFlayerWindowBulletFrames++;
            int enemies = mineFlayerActors.Count;
            if (enemies > mineFlayerWindowPeakEnemies) mineFlayerWindowPeakEnemies = enemies;
            // The same frame is counted into the window that is currently open, so each window's own
            // coverage is published and judged instead of only the sum of all of them.
            MineFlayerWindow window = mineFlayerWindow;
            if (window != null && window.open)
            {
                window.frames++;
                if (alive > window.peakBullets) window.peakBullets = alive;
                if (alive > 0) window.bulletFrames++;
                if (enemies > window.peakEnemies) window.peakEnemies = enemies;
            }
        }
        if (roomCameraEnabled)
        {
            mineFlayerSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) mineFlayerCameraFixtureFrames++;
            else mineFlayerCameraNativeFrames++;
        }
        Camera camera = MineFlayerCamera();
        float size = camera == null ? 0f : camera.orthographicSize;
        float aspect = camera == null ? 0f : camera.aspect;
        Vector3 position = camera == null ? Vector3.zero : camera.transform.position;
        foreach (MineFlayerMine mine in mineFlayerMines.Values)
        {
            if (mine.projectile == null || mine.endTick >= 0) continue;
            mine.screenSamples++;
            if (!mine.cameraSampled)
            {
                mine.cameraSampled = true;
                mine.cameraAvailable = camera != null;
                mine.cameraOrthographicSize = size;
                mine.cameraAspect = aspect;
                mine.cameraPosition = position;
            }
            if (MineFlayerOnScreen(camera, mine.projectile.transform.position))
            {
                mine.onScreenSamples++;
                int tick = mine.bullet == null ? 0 : mine.bullet.Tick;
                if (mine.firstOnScreenTick < 0) mine.firstOnScreenTick = tick;
                mine.lastOnScreenTick = tick;
            }
        }
        foreach (MineFlayerArcBullet arc in mineFlayerArcBullets.Values)
        {
            if (arc.projectile == null || arc.endTick >= 0) continue;
            arc.screenSamples++;
            if (MineFlayerOnScreen(camera, arc.projectile.transform.position))
            {
                arc.onScreenSamples++;
                int tick = arc.bullet == null ? 0 : arc.bullet.Tick;
                if (arc.firstOnScreenTick < 0) arc.firstOnScreenTick = tick;
                arc.lastOnScreenTick = tick;
            }
        }
        MineFlayerPollActors();
        MineFlayerArmKillWindow();
        if (role == "B")
        {
            ObserveMineFlayerReplicas(camera);
            ObserveMineFlayerReplicatedEnemies(camera);
        }
    }

    // The kill loop begins at a deterministic script tick of the original's own schedule. The
    // arithmetic is the Task's own: a `yield return Wait(n)` resumed at tick R resumes again at R + n,
    // so the lead-in lands at 72, mine k fires at 72 + 21k, the arc wait closes at 72 + 21*numMines + 63
    // and iteration j of the arc runs at that tick + 21j, leaving the kill loop's first body at
    // 72 + 21*numMines + 63 + 21*19.
    //
    // The gate has to be read BEFORE that first body runs: the loop's first check and its first
    // Claymore death happen inside the same script tick, so a snapshot taken once the probe notices
    // root.Tick >= killStart already sees the first actor killed (that is exactly what the old
    // aliveAtKillWindow=False readings were). The snapshot is therefore taken on the last tick before
    // the loop (root.Tick == killStart - 1), which is the state the original's own
    // `actor && actor.healthHaver.IsAlive` guard reads when it reaches each actor.
    private static int MineFlayerKillStartTick(MineFlayerSample sample)
    {
        if (sample == null || sample.expectedMineCount <= 0) return -1;
        return MineFlayerLeadInTicks + MineFlayerMineIntervalTicks * sample.expectedMineCount
            + MineFlayerArcWaitTicks + MineFlayerMineIntervalTicks * MineFlayerArcIterations;
    }

    private void MineFlayerArmKillWindow()
    {
        if (mineFlayerKillWindowArmed || mineFlayerRoot == null || mineFlayerActiveSample == null) return;
        MineFlayerSample sample = mineFlayerActiveSample;
        if (!sample.healthFractionRead) return;
        int killStart = MineFlayerKillStartTick(sample);
        if (killStart <= 0) return;
        int tick = mineFlayerRoot.Tick;
        if (tick < killStart - 1) return;
        mineFlayerKillWindowArmed = true;
        sample.killWindowOpened = true;
        sample.killStartTick = killStart;
        sample.killSnapshotTick = tick;
        sample.killSnapshotOnSchedule = tick == killStart - 1;
        sample.rootTickAtFirstKill = tick;
        foreach (MineFlayerActor record in sample.actors)
            record.aliveAtKillWindow = record.actor != null && record.actor.healthHaver != null
                && record.actor.healthHaver.IsAlive;
        Log("MINEFLAYER-GATE sample=" + sample.ordinal + " killStart=" + killStart + " snapshotTick=" + tick
            + " onSchedule=" + sample.killSnapshotOnSchedule);
        if (!sample.killSnapshotOnSchedule)
            MineFlayerHarnessFailure("the kill loop's gate snapshot for sample " + sample.ordinal
                + " was taken at root tick " + tick + " instead of " + (killStart - 1)
                + ", so its pre-loop state cannot be attributed to the original's own gate");
    }

    // Role B's real, by-id validation of the replicas it actually received. A replica whose Projectile
    // is not created yet (or already destroyed) is a genuine not-observed state and is recorded as
    // such, never counted as a pass.
    private void ObserveMineFlayerReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                MineFlayerRemoteRow row = null;
                foreach (MineFlayerRemoteRow candidate in mineFlayerRemoteRows)
                    if (candidate.id == id) { row = candidate; break; }
                if (row == null)
                {
                    if (mineFlayerRemoteRows.Count >= MineFlayerRemoteMaximumIds)
                    {
                        mineFlayerRemoteRowsDropped++;
                        if (!mineFlayerRemoteIdCapDroppedIds.Contains(id)) mineFlayerRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = new MineFlayerRemoteRow { id = id, firstFrame = Time.frameCount, lastFrame = Time.frameCount };
                    mineFlayerRemoteRows.Add(row);
                    mineFlayerRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row.lastFrame = Time.frameCount;
                if (projectile == null)
                {
                    row.missingProjectileSamples++;
                    mineFlayerRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row.missingSpriteSamples++;
                    mineFlayerRemoteMissingSprite++;
                    continue;
                }
                row.spriteId = sprite.spriteId;
                row.spriteName = sprite.name;
                row.collection = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row.rendererEnabled = row.rendererEnabled || enabled;
                if (!enabled) mineFlayerRemoteRendererDisabled++;
                row.samples++;
                mineFlayerRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if (row.samples == 1) { row.firstX = world.x; row.firstY = world.y; row.firstFrame = Time.frameCount; }
                row.lastX = world.x; row.lastY = world.y;
                if (row.positions.Count < MineFlayerRemoteMaximumSamples)
                    row.positions.Add(ChancebulonObject("frame", Time.frameCount, "x", world.x, "y", world.y,
                        "onScreen", MineFlayerOnScreen(camera, world)));
                else mineFlayerRemoteRowsDropped++;
                if (MineFlayerOnScreen(camera, world))
                {
                    row.onScreenSamples++;
                    mineFlayerRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("MINEFLAYER replica observation error=" + error); }
    }

    // The ticket's own subject on the client: the enemies the mines became. They are replicated under
    // the product's own enemy table, so they are observed there by the id the authority published.
    private void ObserveMineFlayerReplicatedEnemies(Camera camera)
    {
        try
        {
            IDictionary enemies = Field<IDictionary>("enemyStates");
            if (enemies == null) return;
            foreach (DictionaryEntry entry in enemies)
            {
                int id = Convert.ToInt32(entry.Key, CultureInfo.InvariantCulture);
                object state = entry.Value;
                AIActor actor = state == null ? null : Member<AIActor>(state, "actor");
                string guid = state == null ? null : Member<string>(state, "guid");
                if (guid != null && mineFlayerPublishedGuid != null
                    && !String.Equals(guid, mineFlayerPublishedGuid, StringComparison.OrdinalIgnoreCase)) continue;
                MineFlayerRemoteEnemy record = null;
                foreach (MineFlayerRemoteEnemy candidate in mineFlayerRemoteEnemies)
                    if (candidate.id == id) { record = candidate; break; }
                if (record == null)
                {
                    if (mineFlayerRemoteEnemies.Count >= MineFlayerRemoteMaximumEnemies)
                    {
                        mineFlayerEnemyCapDropped++;
                        continue;
                    }
                    record = new MineFlayerRemoteEnemy { id = id, guid = guid, name = actor == null ? null : actor.name,
                        firstFrame = Time.frameCount, lastFrame = Time.frameCount };
                    mineFlayerRemoteEnemies.Add(record);
                    mineFlayerRemoteEnemyReceived++;
                }
                record.lastFrame = Time.frameCount;
                record.samples++;
                if (actor == null) { record.removed = true; continue; }
                record.name = actor.name;
                bool alive = actor.healthHaver != null && actor.healthHaver.IsAlive;
                record.aliveSeen = record.aliveSeen || alive;
                if (alive) mineFlayerRemoteEnemyAlive++;
                Vector3 world = actor.specRigidbody == null ? actor.transform.position : actor.transform.position;
                if (record.samples == 1) { record.firstX = world.x; record.firstY = world.y; }
                record.lastX = world.x; record.lastY = world.y;
                if (record.positions.Count < MineFlayerRemoteMaximumSamples)
                    record.positions.Add(ChancebulonObject("frame", Time.frameCount, "x", world.x, "y", world.y,
                        "alive", alive, "onScreen", MineFlayerOnScreen(camera, world)));
            }
        }
        catch (Exception error) { Log("MINEFLAYER enemy replica observation error=" + error); }
    }

    private bool MineFlayerCaptureDue()
    {
        if (!mineFlayerRunning || mineFlayerInFireCaptures.Count >= MineFlayerInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < mineFlayerNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureMineFlayerInFire(string tag)
    {
        if (!mineFlayerRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = MineFlayerAliveIds();
        string name = "mineflayer-fire-" + role + "-" + tag + "-"
            + (mineFlayerInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        mineFlayerNextCaptureAt = Time.realtimeSinceStartup + MineFlayerInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { mineFlayerCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "tag", tag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        mineFlayerInFireCaptures.Add(row);
        mineFlayerCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("MINEFLAYER capture error=" + error); mineFlayerCaptureFailed++; yield break; }
        Log("MINEFLAYER-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = MineFlayerFileHash(path); }
            catch (Exception) { }
        }
        else mineFlayerCaptureFailed++;
        Log("MINEFLAYER-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string MineFlayerFileHash(string path)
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

    private List<uint> MineFlayerAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (MineFlayerMine mine in mineFlayerMines.Values)
                if (mine.worldId != 0 && mine.endTick < 0 && !ids.Contains(mine.worldId)) ids.Add(mine.worldId);
            foreach (MineFlayerArcBullet arc in mineFlayerArcBullets.Values)
                if (arc.worldId != 0 && arc.endTick < 0 && !ids.Contains(arc.worldId)) ids.Add(arc.worldId);
            return ids;
        }
        foreach (MineFlayerRemoteRow row in mineFlayerRemoteRows) ids.Add(row.id);
        return ids;
    }

    // The window barrier is the shared Barrier, except that this peer keeps taking its own in-fire
    // pictures while it waits: the client's picture has to be of the authority's sample while that
    // sample really has live bullets, and a barrier that only yielded null would never fire one.
    private IEnumerator MineFlayerWindowBarrier(string label)
    {
        File.WriteAllText(Path.Combine(root, role + "-" + label + ".ok"), "ready");
        float until = Time.realtimeSinceStartup + MineFlayerWindowBarrierSeconds;
        while (true)
        {
            bool answered = true;
            foreach (string participant in roles)
                if (!File.Exists(Path.Combine(root, participant + "-" + label + ".ok"))) { answered = false; break; }
            if (answered) break;
            // The shared Wait aborts on a host-detected layout mismatch; a window wait has to carry the
            // same guard, or a run that lost its arena identity could still finish its windows.
            if (mod != null && Field<long>("layoutMismatches") != 0)
                throw new InvalidOperationException("Host detected a dungeon layout mismatch while the mine "
                    + "flayer window barrier '" + label + "' was open");
            if (MineFlayerCaptureDue())
            {
                yield return StartCoroutine(CaptureMineFlayerInFire(label));
                continue;
            }
            if (Time.realtimeSinceStartup >= until)
                throw new TimeoutException("mine flayer window barrier '" + label + "' was not answered by "
                    + string.Join(",", roles) + " within " + MineFlayerWindowBarrierSeconds + " s");
            yield return null;
        }
    }

    private void MineFlayerBeginWindow(int ordinal, int sampleOrdinal, string branch)
    {
        MineFlayerWindow window = new MineFlayerWindow();
        window.ordinal = ordinal;
        window.sampleOrdinal = sampleOrdinal;
        window.branch = branch;
        window.startFrame = Time.frameCount;
        window.startSeconds = Time.realtimeSinceStartup - mineFlayerStarted;
        window.open = true;
        mineFlayerWindows.Add(window);
        mineFlayerWindow = window;
        Log("MINEFLAYER-WINDOW open ordinal=" + ordinal + " branch=" + branch + " sample=" + sampleOrdinal
            + " startSeconds=" + window.startSeconds + " frames=" + window.frames);
    }

    private void MineFlayerWindowSample(int ordinal, MineFlayerSample sample)
    {
        MineFlayerWindow window = mineFlayerWindow;
        if (window == null || window.ordinal != ordinal)
        {
            MineFlayerHarnessFailure("window " + ordinal + " was not the open window when its sample finished");
            return;
        }
        window.sampleOrdinal = sample.ordinal;
        window.branch = sample.branch;
        window.sampleCompleted = sample.completed;
        Log("MINEFLAYER-WINDOW sample ordinal=" + ordinal + " sample=" + sample.ordinal + " branch=" + sample.branch
            + " completed=" + sample.completed + " mines=" + sample.mines.Count + " actors=" + sample.actors.Count);
    }

    private void MineFlayerEndWindow(int ordinal)
    {
        MineFlayerWindow window = mineFlayerWindow;
        if (window == null || window.ordinal != ordinal)
        {
            MineFlayerHarnessFailure("window " + ordinal + " was not the open window when it closed");
            return;
        }
        window.open = false;
        window.closed = true;
        window.endFrame = Time.frameCount;
        window.endSeconds = Time.realtimeSinceStartup - mineFlayerStarted;
        mineFlayerWindow = null;
        Log("MINEFLAYER-WINDOW close ordinal=" + ordinal + " branch=" + window.branch
            + " seconds=" + (window.endSeconds - window.startSeconds) + " frames=" + window.frames
            + " bulletFrames=" + window.bulletFrames + " peak=" + window.peakBullets
            + " peakEnemies=" + window.peakEnemies + " completed=" + window.sampleCompleted);
    }

    // One sample = one complete original root execution at one health fraction. Nothing is cropped and
    // no mine is removed: the branch only decides the health the original's own first tick reads.
    //
    // D1: the sample only starts when the fixture it is about to fire from still exists. A source the
    // game has destroyed (its own mines' explosions killed the real boss, whose death runs
    // BossKillCam.KillAllEnemies) is a named harness shortfall, never a NullReferenceException that
    // silently ends the coroutine and leaves the remaining windows empty.
    private IEnumerator MineFlayerRunSample(string branch, int ordinal, int seed, float deadline)
    {
        MineFlayerSample sample = new MineFlayerSample { ordinal = ordinal, branch = branch, seed = seed };
        mineFlayerSamples.Add(sample);
        string setupProblem = MineFlayerSampleSetupProblem();
        if (setupProblem != null)
        {
            sample.completed = false;
            sample.insufficient = true;
            sample.insufficientReason = setupProblem;
            MineFlayerHarnessFailure("sample " + ordinal + " (" + branch + ") could not start: " + setupProblem);
            Log("MINEFLAYER-SAMPLE not-started sample=" + ordinal + " branch=" + branch + " reason=" + setupProblem);
            yield break;
        }
        GameObject obj = new GameObject("etgm-mineflayer-source-" + ordinal);
        mineFlayerSourceObjects.Add(obj);
        sample.sourceObject = obj;
        obj.transform.position = mineFlayerSourcePoint;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = mineFlayerBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(MineFlayerMineSeeking1).AssemblyQualifiedName
        };
        // D1: the player is put back on the fixture's own ceiling before each sample and the values
        // before/after are published. Normal damage stays enabled; the player is never made immune.
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        float playerBefore = player == null || player.healthHaver == null ? -1f : player.healthHaver.GetCurrentHealth();
        RequestFixtureHealth();
        float playerAfter = player == null || player.healthHaver == null ? -1f : player.healthHaver.GetCurrentHealth();
        sample.playerHealthBefore = playerBefore;
        sample.playerHealthAfter = playerAfter;
        sample.sourceAliveAtSampleStart = mineFlayerActor != null && mineFlayerActor.healthHaver != null
            && mineFlayerActor.healthHaver.IsAlive;
        // The health the original's own first tick will read. The ceiling is raised first so a low
        // fraction is really reachable (ForceSetCurrentHealth clamps to GetMaxHealth, and the fixture
        // health raise would otherwise hold the current value at 1000), then the fraction is read back
        // immediately, so the value that decided the count is an observation of the same instant.
        float maximum = mineFlayerActor.healthHaver.GetMaxHealth();
        float priorHealth = mineFlayerActor.healthHaver.GetCurrentHealth();
        try
        {
            float target = branch == MineFlayerBranchLow ? MineFlayerLowHealthFraction : MineFlayerHighHealthFraction;
            mineFlayerActor.healthHaver.SetHealthMaximum(100f);
            mineFlayerActor.healthHaver.ForceSetCurrentHealth(Mathf.Max(1f, target * 100f));
            sample.healthFraction = mineFlayerActor.healthHaver.GetCurrentHealthPercentage();
            sample.healthFractionRead = MineFlayerFinite(sample.healthFraction);
            sample.expectedMineCount = sample.healthFraction > MineFlayerHealthThreshold
                ? (int)MineFlayerMineCountHighHealth : (int)MineFlayerMineCountLowHealth;
            sample.healthBranchMatched = (branch == MineFlayerBranchLow)
                == (sample.healthFraction <= MineFlayerHealthThreshold);
            mineFlayerSpawnedActors = null;
            mineFlayerActiveSample = sample;
            mineFlayerSource = source;
            mineFlayerRoot = null;
            mineFlayerKillWindowArmed = false;
            // The seed is fixed before BulletScriptSource.Initialize; the root execution itself is never
            // cropped or re-weighted, so the random parts of the flight are the original's own draws.
            UnityEngine.Random.InitState(seed);
            source.Initialize();
            mineFlayerRoot = source.RootBullet;
            sample.started = true;
            sample.startTick = mineFlayerRoot == null ? -1 : mineFlayerRoot.Tick;
            sample.startFrame = Time.frameCount;
            // The observation window bounds the sample: the launch caps one sample at its own window, so a
            // sample that cannot finish inside the span both peers were asked to measure is a shortfall
            // (the sample never reaches the deregistration) instead of silently overrunning that span.
            float until = Time.realtimeSinceStartup + deadline;
            while (Time.realtimeSinceStartup < until)
            {
                MineFlayerPollActors();
                bool done = sample.goopDeregistered && sample.goopRegistered;
                if (!done && sample.goopRegistrations == 0 && mineFlayerRoot != null && mineFlayerRoot.Tick > 240)
                    done = true;
                if (done) break;
                if (MineFlayerCaptureDue())
                {
                    yield return StartCoroutine(CaptureMineFlayerInFire("sample"
                        + ordinal.ToString("D2", CultureInfo.InvariantCulture)));
                    continue;
                }
                yield return null;
            }
        }
        finally
        {
            sample.timedOut = !sample.goopDeregistered;
            sample.endTick = mineFlayerRoot == null ? -1 : mineFlayerRoot.Tick;
            sample.completed = sample.goopDeregistered;
            // Restored in a finally so a sample cut short by an exception cannot leave the source boss
            // at a branch health or at the 100 ceiling for the next window.
            if (mineFlayerActor != null && mineFlayerActor.healthHaver != null)
            {
                mineFlayerActor.healthHaver.SetHealthMaximum(maximum);
                mineFlayerActor.healthHaver.ForceSetCurrentHealth(priorHealth);
            }
            mineFlayerActiveSample = null;
            mineFlayerSource = null;
            Log("MINEFLAYER sample=" + ordinal + " branch=" + branch + " seed=" + seed
                + " fraction=" + sample.healthFraction + " mines=" + sample.mines.Count
                + " actors=" + sample.actors.Count + " volleys=" + sample.volleys.Count
                + " goop=" + sample.goopRegistered + "/" + sample.goopDeregistered
                + " startTick=" + sample.startTick + " endTick=" + sample.endTick + " timedOut=" + sample.timedOut
                + " playerHealth=" + sample.playerHealthBefore + "->" + sample.playerHealthAfter
                + " sourceAlive=" + sample.sourceAliveAtSampleStart);
        }
    }

    // D1: gives the fixture source its own damage gate back, once, after the sampling window. The
    // before/after values are published so the isolation is a receipt rather than a claim.
    private void MineFlayerRestoreSourceGate()
    {
        if (!mineFlayerSourceImmune) return;
        if (mineFlayerActor != null && mineFlayerActor.healthHaver != null)
        {
            mineFlayerSourceHealthAtEnd = mineFlayerActor.healthHaver.GetCurrentHealth();
            mineFlayerActor.healthHaver.PreventAllDamage = mineFlayerSourcePreventAllDamageBefore;
            mineFlayerSourcePreventAllDamageAfter = mineFlayerActor.healthHaver.PreventAllDamage;
            mineFlayerSourceImmune = false;
            mineFlayerSourceRestored = true;
            Log("MINEFLAYER-SOURCE restore preventAllDamage=" + mineFlayerActor.healthHaver.PreventAllDamage
                + " prior=" + mineFlayerSourcePreventAllDamageBefore
                + " healthAtStart=" + mineFlayerSourceHealthAtStart
                + " healthAtEnd=" + mineFlayerSourceHealthAtEnd);
            return;
        }
        mineFlayerSourceImmune = false;
        mineFlayerSourceDestroyedByGame = true;
        Log("MINEFLAYER-SOURCE destroyed-by-game before its damage gate could be restored");
    }

    // D1: the fixture state each window depends on, re-read immediately before that window's sample.
    // Anything that changed (the source boss died, its bank is gone, the arena/room identity is lost,
    // the player is down) is a named harness shortfall, not an exception and not an empty window.
    private string MineFlayerSampleSetupProblem()
    {
        if (mineFlayerActor == null || mineFlayerActor.gameObject == null)
            return "the fixture source actor no longer exists";
        if (mineFlayerActor.healthHaver == null)
            return "the fixture source actor has no HealthHaver";
        if (!mineFlayerActor.healthHaver.IsAlive)
            return "the fixture source actor died during the run";
        if (mineFlayerBank == null || mineFlayerActor.bulletBank == null
            || !ReferenceEquals(mineFlayerActor.bulletBank, mineFlayerBank))
            return "the fixture source actor's AIBulletBank is no longer the bank the original fires through";
        if (mineFlayerRoom == null || mineFlayerRoom.area == null)
            return "the fixture room is no longer available";
        if (!instanceArenaRequested || !instanceArenaIdentityOk)
            return "the fixture arena identity is no longer established";
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null || player.healthHaver == null)
            return "the fixture player is not available";
        if (!player.healthHaver.IsAlive)
            return "the fixture player died during the run";
        return null;
    }

    // D1: after the window's close barrier, the window's own source object, any leftover bullets and the
    // actors its mines landed as stop existing before the next window starts. This runs strictly after
    // the window is closed and its sample recorded, so nothing already measured is removed or hidden;
    // the counts are published in the window's own sample row.
    private void MineFlayerCleanupWindow(MineFlayerSample sample)
    {
        if (sample == null) return;
        int mines = 0, arcs = 0, actors = 0, sources = 0;
        foreach (MineFlayerMine mine in sample.mines)
            if (mine.projectile != null)
            {
                try { mine.projectile.DieInAir(); mines++; }
                catch (Exception error) { Log("MINEFLAYER-WINDOW cleanup mine error=" + error.Message); }
            }
        foreach (MineFlayerVolley volley in sample.volleys)
            foreach (MineFlayerArcBullet arc in volley.bullets)
                if (arc.projectile != null)
                {
                    try { arc.projectile.DieInAir(); arcs++; }
                    catch (Exception error) { Log("MINEFLAYER-WINDOW cleanup arc error=" + error.Message); }
                }
        foreach (MineFlayerActor record in sample.actors)
            if (record.actor != null && record.actor.gameObject != null)
            {
                UnityEngine.Object.Destroy(record.actor.gameObject);
                actors++;
            }
        if (sample.sourceObject != null)
        {
            UnityEngine.Object.Destroy(sample.sourceObject);
            sources++;
        }
        sample.cleanedMines = mines;
        sample.cleanedArcBullets = arcs;
        sample.cleanedActors = actors;
        sample.cleanedSourceObjects = sources;
        Log("MINEFLAYER-WINDOW cleanup sample=" + sample.ordinal + " mines=" + mines + " arcBullets=" + arcs
            + " actors=" + actors + " sourceObjects=" + sources);
    }

    private int MineFlayerIssue() { return 59; }

    private IEnumerator MineFlayerChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the mine flayer entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = MineFlayerIssue();
            mineFlayerMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            mineFlayerRoom = room;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "mine flayer fixture arena is not established");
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
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so a health "
                    + "repair could be mistaken for damage");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // The source sits at the room centre, because that is the centre the original's own mines
            // are aimed around (roomCenter + DegreesToVector(angle, 14f)). The player stands in the arc
            // the original never aims at (its two windows are [-60,60] and [120,240]), so a mine can
            // never end its flight on the player and the landing measurement is never cut short.
            Vector2 playerPoint = center + new Vector2(role == "A" ? 0f : -2f, 9f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverMineFlayerBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + mineFlayerBankScanned);
                WriteMineFlayerEvidence();
                yield break;
            }
            if (role == "A")
            {
                mineFlayerActor = AIActor.Spawn(mineFlayerPrefabToSpawn, center, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (mineFlayerActor == null || mineFlayerActor.bulletBank == null || mineFlayerActor.healthHaver == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched mine flayer actor/bank could not be spawned");
                    WriteMineFlayerEvidence();
                    yield break;
                }
                if (mineFlayerActor.behaviorSpeculator != null) mineFlayerActor.behaviorSpeculator.enabled = false;
                if (mineFlayerActor.aiShooter != null) mineFlayerActor.aiShooter.enabled = false;
                mineFlayerActor.State = AIActor.ActorState.Normal;
                mineFlayerActor.IsGone = false;
                mineFlayerActor.PlayerTarget = player;
                if (mineFlayerActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WriteMineFlayerEvidence();
                    yield break;
                }
                mineFlayerBank = mineFlayerActor.bulletBank;
                // D1: the fixture source is the real boss this script fires from, so the landed enemies'
                // own explosions (a Normal-damage radial hit, decompiled/Exploder.cs) can kill it; that
                // death runs BossKillCam.KillAllEnemies and destroys the source mid-run (the boss died in
                // sample 2 of the 113806Z run). The source's own damage gate is therefore held closed for
                // the sampling window only: the original value is saved here and restored in the same
                // finally that tears the actor down, and both values are published.
                mineFlayerSourcePoint = mineFlayerActor.transform.position;
                mineFlayerSourceHealthAtStart = mineFlayerActor.healthHaver.GetCurrentHealth();
                mineFlayerSourcePreventAllDamageBefore = mineFlayerActor.healthHaver.PreventAllDamage;
                mineFlayerActor.healthHaver.PreventAllDamage = true;
                mineFlayerSourcePreventAllDamageAfter = mineFlayerActor.healthHaver.PreventAllDamage;
                mineFlayerSourceImmune = true;
                Log("MINEFLAYER-SOURCE immune=" + mineFlayerActor.healthHaver.PreventAllDamage
                    + " prior=" + mineFlayerSourcePreventAllDamageBefore
                    + " health=" + mineFlayerSourceHealthAtStart
                    + " x=" + mineFlayerSourcePoint.x + " y=" + mineFlayerSourcePoint.y);
                mineFlayerBank.OnBulletSpawned += OnMineFlayerSpawned;
                yield return Wait("MineFlayer native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == mineFlayerActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("mineflayer-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("mineflayer-idle");
            BeginProjectileCasePhase(2);
            mineFlayerRunning = true;
            mineFlayerStarted = Time.realtimeSinceStartup;
            // Motion keeps one complete sample per branch; Performance runs the requested number of
            // samples per branch. Both are complete original root executions -- nothing is cropped to
            // buy a stress gain. The schedule is derived from the launch's own arguments on BOTH peers,
            // so the client measures exactly the windows the authority really runs.
            List<string> branches = MineFlayerBranches();
            mineFlayerRequestedGroups = mineFlayerMotion ? 1 : Math.Max(1, requestedGroups);
            mineFlayerRequiredWindows = mineFlayerRequestedGroups * branches.Count;
            mineFlayerWindowSeconds = seconds;
            mineFlayerSampleDeadline = Mathf.Min((float)seconds, MineFlayerSampleSeconds);
            // One window carries one complete sample: 750 ticks at 9 mines and 822 at 12, counting the
            // original's own kill loop (12.5 s / 13.7 s at the probe's 60 fps), while the runner's own
            // -ProjectileSeconds cap is 90 s. The requested samples can therefore never share one
            // window, so this launch runs them as serial windows of the SAME process -- one complete
            // original root execution per window, measured by both peers and judged on its own, with
            // the verdict being their sum. Changing the window count instead of the load is the point:
            // asking for more samples than this entry admits is published and fails, never trimmed.
            bool scheduled = mineFlayerRequiredWindows >= 1
                && mineFlayerRequiredWindows <= MineFlayerMaximumSamples
                && mineFlayerSampleDeadline > 0f;
            if (mineFlayerRequiredWindows > MineFlayerMaximumSamples)
                MineFlayerHarnessFailure("the launch asks for " + mineFlayerRequiredWindows
                    + " complete samples (" + mineFlayerRequestedGroups + " per health branch) but this entry "
                    + "admits at most " + MineFlayerMaximumSamples
                    + "; no window was opened and no sample is counted as run");
            if (mineFlayerRequiredWindows < 1)
                MineFlayerHarnessFailure("the launch schedules no observation window at all, so it can produce no sample");
            if (mineFlayerSampleDeadline <= 0f)
                MineFlayerHarnessFailure("the requested " + seconds + " s observation window leaves no time for one sample");
            Log("MINEFLAYER-SCHEDULE role=" + role + " groups=" + mineFlayerRequestedGroups + " branches="
                + branches.Count + " windows=" + mineFlayerRequiredWindows + " windowSeconds="
                + mineFlayerWindowSeconds + " sampleDeadline=" + mineFlayerSampleDeadline);
            yield return Barrier("mineflayer-observers-ready");
            if (scheduled)
            {
                for (int w = 0; w < mineFlayerRequiredWindows; w++)
                {
                    // A window's branch is the branch its own sample runs at, in the same order on both
                    // peers, so the published window row and the sample it carries are the same thing.
                    string branch = branches[w / mineFlayerRequestedGroups];
                    string label = "mineflayer-window-" + (w + 1).ToString("D2", CultureInfo.InvariantCulture);
                    yield return MineFlayerWindowBarrier(label + "-open");
                    MineFlayerBeginWindow(w, role == "A" ? w : -1, role == "A" ? branch : null);
                    if (role == "A")
                    {
                        yield return StartCoroutine(MineFlayerRunSample(branch, w,
                            2000011 + w * 4099, mineFlayerSampleDeadline));
                        MineFlayerWindowSample(w, mineFlayerSamples[mineFlayerSamples.Count - 1]);
                        yield return new WaitForSeconds(.5f);
                    }
                    yield return MineFlayerWindowBarrier(label + "-close");
                    MineFlayerEndWindow(w);
                    // D1: this window's own source object, leftover bullets and landed actors stop
                    // existing before the next window opens. It runs after the close barrier, so
                    // nothing that was measured in this window is removed early.
                    if (role == "A" && mineFlayerSamples.Count > 0)
                        MineFlayerCleanupWindow(mineFlayerSamples[mineFlayerSamples.Count - 1]);
                }
            }
            if (role == "A")
            {
                for (int b = 0; b < branches.Count; b++)
                {
                    int kept = 0;
                    foreach (MineFlayerSample sample in mineFlayerSamples)
                        if (string.Equals(sample.branch, branches[b], StringComparison.Ordinal) && sample.completed) kept++;
                    // Fewer complete samples than requested is a harness shortfall, not a weaker product
                    // result: forcing the count later would let a run that asked for N pass on one.
                    if (kept < mineFlayerRequestedGroups)
                        MineFlayerHarnessFailure("only " + kept + " of " + mineFlayerRequestedGroups
                            + " requested complete " + branches[b] + "-health samples finished inside this launch's "
                            + mineFlayerRequiredWindows + " observation window(s) of " + mineFlayerWindowSeconds
                            + " s each; the samples, seeds and spawns are in the evidence");
                }
            }
            // D1: the source's own damage gate stays closed through the validation and is restored in
            // the finally (idempotent), so the receipt's final write carries the restored value.
            mineFlayerObservedSeconds = Time.realtimeSinceStartup - mineFlayerStarted;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateMineFlayer();
            WriteMineFlayerEvidence();
            yield return Barrier("mineflayer-evidence");
            if (mineFlayerHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", mineFlayerHarnessReason
                    ?? "mine flayer harness did not produce a usable sample");
            else
                Check(mineFlayerPassed, "original MineFlayerMineSeeking1 observations recorded");
            yield return Barrier("mineflayer-complete");
        }
        finally
        {
            mineFlayerRunning = false;
            mineFlayerActiveSample = null;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (mineFlayerBank != null) mineFlayerBank.OnBulletSpawned -= OnMineFlayerSpawned;
            foreach (MineFlayerMine mine in mineFlayerMines.Values)
                if (mine.projectile != null) mine.projectile.DieInAir();
            foreach (MineFlayerArcBullet arc in mineFlayerArcBullets.Values)
                if (arc.projectile != null) arc.projectile.DieInAir();
            foreach (GameObject obj in mineFlayerSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            foreach (MineFlayerActor record in mineFlayerActors)
                if (record.actor != null) UnityEngine.Object.Destroy(record.actor.gameObject);
            // D1: the source's own damage gate is restored (idempotent: the normal path already did it
            // after the last window) and the values are in the evidence before the actor is torn down.
            MineFlayerRestoreSourceGate();
            if (mineFlayerSourceDestroyedByGame && !mineFlayerHarnessFailed)
                MineFlayerHarnessFailure("the fixture source actor was destroyed by the game during sampling, "
                    + "so the sampled windows are not attributable to the ticket");
            if (mineFlayerActor != null) UnityEngine.Object.Destroy(mineFlayerActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteMineFlayerEvidence();
        }
    }

    private void MineFlayerPublishGroups()
    {
        foreach (string group in mineFlayerGroupOrder)
            if (!mineFlayerGroups.ContainsKey(group)) mineFlayerGroups.Add(group, new List<Dictionary<string, object>>());
        MineFlayerGroupWindow();
        MineFlayerWindowVerdicts();
        MineFlayerGroupSync();
        MineFlayerGroupScreen();
    }

    // Every window is judged on its own before the windows are summed: a window that carried no live
    // projectile, or on the authority no complete original sample, is published as its own failure /
    // unobserved item instead of being absorbed by a window that did carry one. The window count is
    // asserted too, so a launch that opened fewer windows than its own arguments schedule cannot be
    // read as having asked for a smaller load.
    private void MineFlayerWindowVerdicts()
    {
        mineFlayerGroup = "performance";
        int required = mineFlayerRequiredWindows;
        MineFlayerGroupCheck("performance", required >= 1 && mineFlayerWindows.Count == required,
            "this peer opened the " + required + " observation window(s) the launch schedules ("
            + mineFlayerRequestedGroups + " sample(s) per health branch, " + mineFlayerWindowSeconds
            + " s each; opened " + mineFlayerWindows.Count + ")");
        if (required >= 1 && mineFlayerWindows.Count != required)
            MineFlayerHarnessFailure("only " + mineFlayerWindows.Count + " of " + required
                + " scheduled observation windows were opened");
        int covered = 0;
        foreach (MineFlayerWindow window in mineFlayerWindows)
        {
            string at = " window " + window.ordinal + " (" + (window.branch ?? "client") + ")";
            float span = window.endSeconds < 0f ? -1f : window.endSeconds - window.startSeconds;
            MineFlayerGroupCheck("performance", window.closed,
                "the window was opened and closed by both peers" + at);
            MineFlayerGroupCheck("performance", window.frames > 0,
                "the window sampled " + window.frames + " frames" + at);
            MineFlayerGroupCheck("performance", window.bulletFrames > 0,
                "the window contained " + window.bulletFrames + " frame(s) with live projectiles, peak "
                + window.peakBullets + " bullets and " + window.peakEnemies + " enemies" + at);
            MineFlayerGroupCheck("performance", span > 0f,
                "the window really had a measured span (" + span + " s, requested bound "
                + mineFlayerWindowSeconds + " s per window)" + at);
            // The sample's own deadline is what bounds a window: it is the launch's requested window
            // (capped at one sample's own 30 s). The authority additionally has to have finished its
            // sample inside that deadline plus the run's own 0.5 s spacing; a client window may also
            // contain its own screenshot round-trip, which is measured and published rather than
            // silently folded into the sample's budget.
            if (role == "A")
                MineFlayerGroupCheck("performance", span <= mineFlayerSampleDeadline + 1f,
                    "the window's own sample finished inside the " + mineFlayerSampleDeadline
                    + " s it was given (" + span + " s)" + at);
            if (window.bulletFrames > 0) covered++;
            else
                MineFlayerUnobserved("performance", "a frame with live bullets inside window " + window.ordinal,
                    "the window sampled " + window.frames
                    + " frames and none of them had a projectile in the world");
            if (role == "A")
            {
                MineFlayerGroupCheck("performance", window.sampleCompleted,
                    "the window carried one complete original root execution" + at);
                if (!window.sampleCompleted)
                    MineFlayerHarnessFailure("window " + window.ordinal
                        + " did not carry a complete original sample");
            }
        }
        MineFlayerGroupCheck("performance",
            mineFlayerWindows.Count == 0 || covered == mineFlayerWindows.Count,
            "every observation window contained frames with live projectiles (" + covered + " of "
            + mineFlayerWindows.Count + ")");
    }

    private void MineFlayerGroupWindow()
    {
        string group = "performance";
        mineFlayerGroup = group;
        MineFlayerGroupCheck(group, mineFlayerWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + mineFlayerWindowBulletFrames
            + " of " + mineFlayerWindowFrames + " frames, peak " + mineFlayerWindowPeakBullets);
        if (mineFlayerWindowBulletFrames == 0)
        {
            MineFlayerUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + mineFlayerWindowFrames
                + " frames and none of them had a projectile in the world");
            MineFlayerHarnessFailure("the measured window contained no frame with live bullets ("
                + mineFlayerWindowFrames + " frames sampled)");
        }
    }

    private void MineFlayerGroupSync()
    {
        mineFlayerGroup = "peersSync";
        if (role == "A")
        {
            MineFlayerGroupCheck("peersSync", mineFlayerHostIds.Count > 0,
                "authority published its mine world ids: " + mineFlayerHostIds.Count);
            if (mineFlayerHostIds.Count == 0)
                MineFlayerUnobserved("peersSync", "the mine world id on the authority",
                    "no recorded mine carried a non-zero world id");
            MineFlayerGroupCheck("peersSync", mineFlayerActors.Count > 0,
                "the original's own spawned actor list held the actors its mines landed as");
            return;
        }
        MineFlayerGroupCheck("peersSync", mineFlayerRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + mineFlayerRemoteReceived);
        MineFlayerGroupCheck("peersSync", mineFlayerRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + mineFlayerRemoteSampled);
        MineFlayerGroupCheck("peersSync", mineFlayerRemoteReceived > 0 && mineFlayerRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + mineFlayerRemoteMissingSprite);
        MineFlayerGroupCheck("peersSync", mineFlayerRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + mineFlayerRemoteRendererDisabled);
        bool series = false;
        foreach (MineFlayerRemoteRow row in mineFlayerRemoteRows)
            if (row.positions.Count > 1) series = true;
        MineFlayerGroupCheck("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        MineFlayerGroupCheck("peersSync", mineFlayerRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + mineFlayerRemoteOnScreen);
        // The ticket's own subject on the client: the enemies the mines became.
        MineFlayerGroupCheck("peersSync", mineFlayerRemoteEnemyReceived > 0,
            "client received the replicated enemies the mines landed as: " + mineFlayerRemoteEnemyReceived);
        if (mineFlayerRemoteEnemyReceived == 0)
            MineFlayerUnobserved("peersSync", "a replicated spawned enemy on the client",
                "enemyStates held no entry carrying the guid EnemyDatabase.GetOrLoadByGuid returned for the "
                + "literal the original spawns, so the enemy this ticket is about was never observed on the client");
        if (mineFlayerRemoteReceived == 0)
            MineFlayerUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window");
        if (mineFlayerRemoteSampled == 0)
            MineFlayerUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile");
        if (mineFlayerRemoteOnScreen == 0)
            MineFlayerUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        if (mineFlayerRemoteIdCapDroppedIds.Count > 0)
            MineFlayerUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                mineFlayerRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused by "
                + "MineFlayerRemoteMaximumIds (" + MineFlayerRemoteMaximumIds + ")");
        if (mineFlayerEnemyCapDropped > 0)
            MineFlayerUnobserved("peersSync", "every replicated enemy observed within the driver's enemy cap",
                mineFlayerEnemyCapDropped + " distributed enemy id(s) were refused by MineFlayerRemoteMaximumEnemies");
    }

    private void MineFlayerGroupScreen()
    {
        mineFlayerGroup = "screenVisible";
        bool mineOnScreen = false, cameraRead = false;
        foreach (MineFlayerMine mine in mineFlayerMines.Values)
        {
            if (mine.cameraSampled) cameraRead = true;
            if (mine.onScreenSamples > 0) mineOnScreen = true;
        }
        if (role == "A")
        {
            MineFlayerGroupCheck("screenVisible", mineOnScreen,
                "a mine bullet projected inside the camera rectangle on at least one sampled frame");
            if (!mineOnScreen)
                MineFlayerUnobserved("screenVisible", "a mine bullet inside the camera viewport",
                    "no sampled frame put a mine's centre inside the viewport rectangle");
            MineFlayerGroupCheck("screenVisible", cameraRead, "the main camera was readable while sampling");
            if (!cameraRead)
                MineFlayerUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in mineFlayerInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        MineFlayerGroupCheck("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            MineFlayerUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                mineFlayerCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (mineFlayerCaptureFailed > 0)
            MineFlayerUnobserved("screenVisible", "every requested capture landed",
                mineFlayerCaptureFailed + " capture request(s) never produced a non-empty file");
        if (mineFlayerSawRoomCameraCertificate)
            MineFlayerGroupCheck("screenVisible", mineFlayerCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the mines flew: fixtureFrames="
                + mineFlayerCameraFixtureFrames + " nativeFrames=" + mineFlayerCameraNativeFrames);
        if (mineFlayerSawRoomCameraCertificate && mineFlayerCameraFixtureFrames == 0)
            MineFlayerUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + mineFlayerCameraNativeFrames + " frames stayed native)");
    }

    private void ValidateMineFlayer()
    {
        MineFlayerPublishHostIds();
        mineFlayerGroup = "objectExists";
        MineFlayerCheck(role != "A" || mineFlayerSamples.Count > 0,
            "at least one complete original root execution was recorded");
        MineFlayerCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        MineFlayerCheck(role != "A" || mineFlayerUnbound == 0,
            "every native spawn belonged to the original's own mine or arc bullet class");
        MineFlayerCheck(mineFlayerDuplicates == 0, "no bullet was recorded twice");
        if (role == "A")
        {
            // D1: the fixture source must have survived with its own damage gate restored. A source the
            // game destroyed (its own mines' explosions killed the real boss, whose death runs
            // BossKillCam.KillAllEnemies) or a BossKillCam kill of a landed actor is a fixture failure,
            // never a product verdict on this ticket.
            if (mineFlayerSourceDestroyedByGame)
                MineFlayerHarnessFailure("the fixture source actor was destroyed by the game during sampling, "
                    + "so the sampled windows are not attributable to the ticket");
            if (mineFlayerBossKillCamTriggered)
                MineFlayerHarnessFailure("the game's BossKillCam killed landed actors during sampling, so the "
                    + "fixture source isolation did not hold");
            MineFlayerCheck(mineFlayerSourceImmune || mineFlayerSourceDestroyedByGame,
                "the fixture source's own damage gate stayed closed for the whole sampling window "
                + "(before=" + mineFlayerSourcePreventAllDamageBefore + ", sourceImmune="
                + mineFlayerSourceImmune + ", sourceDestroyed=" + mineFlayerSourceDestroyedByGame + ")");
        }
        if (role == "B")
        {
            MineFlayerCheck(mineFlayerSamples.Count == 0 && mineFlayerMines.Count == 0 && mineFlayerArcBullets.Count == 0,
                "client does not execute another original root");
            MineFlayerPublishGroups();
            mineFlayerValidated = true;
            mineFlayerPassed = MineFlayerAllChecks();
            return;
        }
        if (mineFlayerSamples.Count == 0)
        {
            MineFlayerHarnessFailure("no original sample was recorded at all; the bank scan and spawns are in the evidence");
            mineFlayerValidated = true;
            return;
        }
        foreach (MineFlayerSample sample in mineFlayerSamples)
            MineFlayerValidateSample(sample);
        foreach (MineFlayerSample sample in mineFlayerSamples)
            MineFlayerValidateSampleVerdict(sample);
        MineFlayerPublishGroups();
        mineFlayerValidated = true;
        mineFlayerPassed = MineFlayerAllChecks();
    }

    // D2: the gate the original's own kill loop must have seen, reconstructed from the pre-loop
    // snapshot (root tick killStart-1) and the loop's own turn order. decompiled/MineFlayerMineSeeking1.cs:99
    // waits Wait(3) only after it found an actor alive, so actor ordinal k is checked at
    // killStart + 3 * (number of actors the loop really killed before it). A loop-killed actor was
    // necessarily alive at the gate; a skipped actor must be explained by a non-loop death at or before
    // its own turn, which is exactly the state the loop's IsAlive guard reads.
    private void MineFlayerReconstructGates(MineFlayerSample sample)
    {
        int killStart = MineFlayerKillStartTick(sample);
        int passed = 0;
        foreach (MineFlayerActor record in sample.actors)
        {
            int turn = killStart < 0 ? -1 : killStart + 3 * passed;
            record.gateTurnTick = turn;
            record.gateReconstructed = record.killObserved
                || (record.aliveAtKillWindow && (record.firstDeathRootTick < 0 || record.firstDeathRootTick > turn));
            if (record.killObserved) passed++;
        }
    }

    // Everything a single health branch's sample asserts. A required condition the arena did not
    // produce is recorded as uncovered and makes THIS sample's verdict false; the other branch's
    // verdict is untouched by it.
    private void MineFlayerValidateSample(MineFlayerSample sample)
    {
        string at = " sample " + sample.ordinal + " (" + sample.branch + ")";
        mineFlayerGroup = "objectExists";
        if (!sample.healthFractionRead)
        {
            MineFlayerSampleUncovered(sample, "the health fraction the original's own first tick read" + at,
                "GetCurrentHealthPercentage() did not return a finite value, so the 9/12 decision cannot "
                + "be attributed to a measured health fraction");
            return;
        }
        MineFlayerSampleCheck(sample, "objectExists", sample.healthBranchMatched,
            "the sample really ran on the " + sample.branch + " side of the original's own 0.5 threshold "
            + "(fraction " + sample.healthFraction + ")" + at);
        MineFlayerSampleCheck(sample, "objectExists",
            sample.mines.Count == sample.expectedMineCount,
            "the original's own formula explains the mine count it chose: fraction " + sample.healthFraction
            + " -> " + sample.expectedMineCount + ", observed " + sample.mines.Count + at);
        MineFlayerSampleCheck(sample, "objectExists", sample.completed,
            "the sample ran to the original's own ungoopable-circle deregistration" + at);
        if (sample.completed && !sample.killWindowOpened)
            MineFlayerHarnessFailure("sample " + sample.ordinal + " completed without the pre-loop gate "
                + "snapshot, so the original's own kill loop cannot be judged");
        MineFlayerReconstructGates(sample);
        MineFlayerSampleCheck(sample, "objectExists", sample.goopRegistered,
            "the original registered its own ungoopable circle of radius " + MineFlayerGoopRadius + at);
        MineFlayerSampleCheck(sample, "objectExists", sample.goopDeregistered,
            "the original deregistered the same ungoopable circle id (" + sample.goopId + ")" + at);
        MineFlayerSampleCheck(sample, "objectExists", sample.goopCenterInRoom,
            "the registered circle centre lies inside the arena room" + at);
        if (!sample.goopCenterInRoom && sample.goopRegistered)
            MineFlayerSampleUncovered(sample, "a circle centre inside the room" + at,
                "the registered centre " + Vec(sample.goopCenter) + " lies outside the room rectangle");
        // The indices the original itself put on its mines must cover 0..numMines-1 exactly once, so a
        // formula assertion cannot be satisfied by a repeated or missing index.
        bool indices = true;
        for (int i = 0; i < sample.mines.Count; i++)
        {
            MineFlayerMine mine = sample.mines[i];
            if (!mine.indexReadable || mine.index < 0 || mine.index >= sample.expectedMineCount) indices = false;
            for (int j = i + 1; j < sample.mines.Count; j++)
                if (sample.mines[j].indexReadable && mine.indexReadable && sample.mines[j].index == mine.index)
                    indices = false;
        }
        MineFlayerSampleCheck(sample, "objectExists", indices,
            "every mine carries a distinct index in 0.." + (sample.expectedMineCount - 1) + at);
        foreach (MineFlayerMine mine in sample.mines)
        {
            MineFlayerValidateMine(sample, mine, at);
            MineFlayerValidateLanding(sample, mine, at);
        }
        MineFlayerValidateActors(sample, at);
        MineFlayerValidateVolleys(sample, at);
    }

    private void MineFlayerValidateMine(MineFlayerSample sample, MineFlayerMine mine, string at)
    {
        string tag = at + " mine " + mine.ordinal + " (index " + mine.index + ")";
        mineFlayerGroup = "objectExists";
        MineFlayerSampleCheck(sample, "objectExists",
            mine.prefab != null && mine.sprite != null && mine.width > 0f && mine.height > 0f && mine.rendererEnabled,
            "original mine resource with dimensions and an enabled renderer" + tag);
        MineFlayerSampleCheck(sample, "objectExists", mine.worldId != 0,
            "the mine carries its own replicated world id" + tag);
        MineFlayerSampleCheck(sample, "objectExists", mine.bankKey == MineFlayerBankKey,
            "the mine was created through the bank key the original's own constructor asks for ("
            + MineFlayerBankKey + ")" + tag);
        if (!mine.goalReadable)
        {
            MineFlayerSampleUncovered(sample, "the goal the original itself stored on its mine" + tag,
                "the live MineBullet's own m_goalPos was not readable, so the 14-unit circle cannot be "
                + "attributed to the original's own computation");
            return;
        }
        // The original's own CircleRadius: roomCenter + DegreesToVector(angle, 14f).
        mine.goalRadius = (mine.goal - mineFlayerRoom.area.UnitCenter).magnitude;
        mine.goalAngle = Mathf.Repeat((mine.goal - mineFlayerRoom.area.UnitCenter).ToAngle(), 360f);
        MineFlayerSampleCheck(sample, "objectExists",
            Mathf.Abs(mine.goalRadius - MineFlayerCircleRadius) <= MineFlayerGeometryTolerance,
            "the mine's goal lies on the original's own " + MineFlayerCircleRadius + "-unit circle (measured "
            + mine.goalRadius + ")" + tag);
        // Random.Range(-60f, 60f) + (k % 2 != 0 ? 180f : 0f): the window the angle really came from is a
        // property of the original's own expression, and the parity is the index the original itself set.
        bool inWindow = mine.indexReadable
            && (mine.index % 2 == 0
                ? (mine.goalAngle <= 60.001f || mine.goalAngle >= 299.999f)
                : (mine.goalAngle >= 119.999f && mine.goalAngle <= 240.001f));
        MineFlayerSampleCheck(sample, "objectExists", inWindow,
            "the mine's angle lies in the window the original draws for its own parity (angle "
            + mine.goalAngle + ", index " + mine.index + ")" + tag);
        // The straight Direction/Speed were derived at spawn from the goal the original stored, so they
        // are checked here rather than recomputed: a value produced now would be measured against itself.
        if (!MineFlayerFinite(mine.expectedDirection) || !MineFlayerFinite(mine.expectedSpeed))
        {
            MineFlayerSampleUncovered(sample, "the straight Direction/Speed the original's own Top computed" + tag,
                "the derived direction or speed was not a finite measurement");
            return;
        }
        if (float.IsNaN(mine.directionAtFirstTick))
        {
            MineFlayerSampleUncovered(sample, "the mine's own first-tick Direction/Speed" + tag,
                "no per-tick sample was recorded (the Motion axis is the only one that samples ticks), so the "
                + "straight track the original computed at its first tick was not observed");
            return;
        }
        MineFlayerSampleCheck(sample, "objectExists",
            Mathf.Abs(Mathf.DeltaAngle(mine.directionAtFirstTick, mine.expectedDirection)) <= MineFlayerGeometryTolerance,
            "the mine's own Direction is the original's own (m_goalPos - Position).ToAngle() (expected "
            + mine.expectedDirection + ", observed " + mine.directionAtFirstTick + ")" + tag);
        MineFlayerSampleCheck(sample, "objectExists",
            Mathf.Abs(mine.speedAtFirstTick - mine.expectedSpeed) <= MineFlayerGeometryTolerance,
            "the mine's own Speed is the original's own Vector2.Distance(m_goalPos, Position) (expected "
            + mine.expectedSpeed + ", observed " + mine.speedAtFirstTick + ")" + tag);
        // The flight: 60 ticks of the original's own straight step, offset by its own sinusoidal arc.
        // The per-tick collection that produces these two fields is gated on the Motion axis
        // (MineFlayerAfterTick returns before it increments arcSamples, so the reference run keeps the
        // frame budget the Performance axis is for). Requiring them under Performance would make the
        // verdict false for a condition the chosen axis deliberately never measured, and the wrapper
        // gates its own arc assertions on Motion for exactly that reason. So the requirement is gated
        // here too -- never satisfied by a fabricated sample.
        if (!mineFlayerMotion) return;
        if (!mine.arcCovered || mine.arcSamples == 0)
        {
            MineFlayerSampleUncovered(sample, "the mine's own 60-tick flight and its 3.5-unit arc" + tag,
                "no per-tick arc sample was recorded while the run was on the Motion axis, which is the "
                + "only axis that samples ticks");
            return;
        }
        MineFlayerSampleCheck(sample, "objectExists",
            mine.arcSamples >= MineFlayerFlightTicks,
            "the mine flew the original's own " + MineFlayerFlightTicks + " ticks (sampled "
            + mine.arcSamples + ")" + tag);
        MineFlayerSampleCheck(sample, "objectExists",
            mine.worstArcResidual <= MineFlayerArcTolerance,
            "every sampled position matches the original's own straight track plus its 3.5-unit sinusoidal "
            + "arc (worst residual " + mine.worstArcResidual + " over " + mine.arcSamples + " ticks)" + tag);
    }

    // The landing is the ticket's signature behaviour: a real enemy spawned by the original's own
    // AIActor.Spawn, with the per-index charge delay its own formula assigns.
    private void MineFlayerValidateLanding(MineFlayerSample sample, MineFlayerMine mine, string at)
    {
        string tag = at + " mine " + mine.ordinal + " (index " + mine.index + ")";
        mineFlayerGroup = "objectExists";
        MineFlayerSampleCheck(sample, "objectExists", mine.endedByScript,
            "the mine ended through the original's own Vanish rather than a collision" + tag);
        if (mine.endedByScript)
        {
            // A mine's OWN tick clock starts at 0 when it is created, so the lifetime is anchored there
            // rather than on the first sample the Motion axis happened to take. The original's own loop
            // is 60 iterations of Wait(1), so the band is the same +-2 the sibling entries use around a
            // script wait, and a collision end is never counted as this lifetime.
            int lifetime = mine.endTick;
            MineFlayerSampleCheck(sample, "objectExists",
                lifetime >= MineFlayerFlightTicks - 2 && lifetime <= MineFlayerFlightTicks + 2,
                "the mine's own Vanish happened on the original's own " + MineFlayerFlightTicks
                + "-tick flight (lifetime " + lifetime + ")" + tag);
        }
        MineFlayerSampleCheck(sample, "objectExists", mine.landed,
            "the mine reached the original's own landing" + tag);
        if (!mine.landed)
        {
            MineFlayerSampleUncovered(sample, "the real enemy this mine landed as" + tag,
                "the mine never reached the tick the original's own Top spawns at, so no landing could be "
                + "attributed to it");
            return;
        }
        MineFlayerActor actor = mine.landedActor;
        if (actor == null)
        {
            MineFlayerSampleUncovered(sample, "the real enemy this mine landed as" + tag,
                "the original's own shared spawned-actor list grew by an entry the probe could not resolve "
                + "to an AIActor");
            return;
        }
        MineFlayerSampleCheck(sample, "objectExists", actor.guid != null && mineFlayerPublishedGuid != null
            && String.Equals(actor.guid, mineFlayerPublishedGuid, StringComparison.OrdinalIgnoreCase),
            "the landed enemy is the actor EnemyDatabase.GetOrLoadByGuid(" + MineFlayerEnemyGuid
            + ") really returned (" + (mineFlayerPublishedName ?? "null") + " / " + (mineFlayerPublishedGuid ?? "null")
            + ", observed " + actor.guid + ")" + tag);
        MineFlayerSampleCheck(sample, "objectExists", actor.actor is AIActor && !actor.isReplica,
            "the landed enemy is a genuine AIActor and not a replicated display clone" + tag);
        MineFlayerSampleCheck(sample, "objectExists", actor.aliveAtSpawn,
            "the landed enemy was alive when the original spawned it" + tag);
        // Whether the original's own kill loop found this actor alive is an OBSERVATION, not a
        // requirement: the loop is guarded by that very state, so an actor that died of something else
        // first is legitimately skipped. The reconstructed gate (pre-loop snapshot at killStart-1 plus
        // the loop's own turn order) is published per actor and checked against what was observed; the
        // consolidated assertions live in MineFlayerValidateActors.
        MineFlayerSampleCheck(sample, "objectExists", !sample.killWindowOpened
            || actor.gateReconstructed == actor.killObserved,
            "the landed enemy's state at the kill loop's own start matches what the loop would have seen "
            + "(aliveAtKillWindow " + actor.aliveAtKillWindow + ", gate " + actor.gateReconstructed
            + ", loop kill " + actor.killObserved + ", gate tick " + actor.gateTurnTick + ")" + tag);
        MineFlayerSampleCheck(sample, "objectExists",
            mine.actorAddedOnLanding && actor.ordinal == (mine.index >= 0 ? mine.index : actor.ordinal),
            "the original's own shared actor list gained this mine's landing at the index the original "
            + "itself set (mine index " + mine.index + ", list ordinal " + actor.ordinal + ")" + tag);
        MineFlayerSampleCheck(sample, "objectExists",
            actor.movementBehaviorType == typeof(WaitThenChargeBehavior).FullName,
            "the original's own WaitThenChargeBehavior is the landed enemy's first movement behaviour ("
            + actor.movementBehaviorType + ")" + tag);
        if (actor.movementBehaviorType != typeof(WaitThenChargeBehavior).FullName)
        {
            MineFlayerSampleUncovered(sample, "the per-index WaitThenChargeBehavior.Delay formula" + tag,
                "the first movement behaviour of the landed enemy is " + actor.movementBehaviorType
                + ", so the original's own Delay assignment could not be read from it");
            return;
        }
        MineFlayerSampleCheck(sample, "objectExists",
            actor.expectedDelay >= 0f && Mathf.Abs(actor.movementDelay - actor.expectedDelay) <= .0001f,
            "the landed enemy's Delay is the original's own (9 - m_index) * 0.35f + 0.7f * m_index "
            + "(expected " + actor.expectedDelay + ", observed " + actor.movementDelay + ")" + tag);
    }

    // The root's later kill of the actors its own mines spawned, with each actor's ExplodeOnDeath
    // removed first. decompiled/MineFlayerMineSeeking1.cs:88-101 guards each actor with
    // `actor && actor.healthHaver.IsAlive`, so an actor that died of something else first (its own
    // self-immolation, a chain explosion) is legitimately skipped by the original's own loop; only the
    // loop's own Claymore Death at the actor's own turn counts as the loop's kill. What is asserted:
    //   * a gate-passing actor got exactly one Claymore Death at its reconstructed turn tick, had its
    //     ExplodeOnDeath removed before that damage, and ended dead;
    //   * a skipped actor is accounted for by a published non-loop death at or before its turn, with
    //     its own source name;
    //   * the loop left none of its spawned actors alive and killed at least one.
    private void MineFlayerValidateActors(MineFlayerSample sample, string at)
    {
        mineFlayerGroup = "objectExists";
        MineFlayerSampleCheck(sample, "objectExists", sample.actors.Count == sample.expectedMineCount,
            "the original's own shared actor list held one actor per mine it fired (" + sample.actors.Count
            + " of " + sample.expectedMineCount + ")" + at);
        if (!sample.completed)
        {
            MineFlayerSampleUncovered(sample, "the root's own kill loop" + at,
                "the sample did not run to the original's own ungoopable-circle deregistration, which is "
                + "after the kill loop, so the loop's outcome was not observed");
            return;
        }
        int killed = 0, stillAlive = 0, loopRemovedFirst = 0, loopExplode = 0, loopAliveAfter = 0;
        int nonLoopDeaths = 0, nonLoopPublished = 0;
        foreach (MineFlayerActor record in sample.actors)
        {
            if (record.killObserved) killed++;
            if (record.aliveAtEnd) stillAlive++;
            if (record.killObserved && record.healthAfterKill > 0f) loopAliveAfter++;
            if (record.explodeOnDeathAtSpawn && record.killObserved)
            {
                loopExplode++;
                if (record.removalSequence > 0 && record.removalSequence < record.damageSequence) loopRemovedFirst++;
            }
            if (!record.killObserved)
            {
                nonLoopDeaths++;
                if (record.nonLoopDamageCount > 0 && !String.IsNullOrEmpty(record.firstDeathSource))
                    nonLoopPublished++;
            }
        }
        MineFlayerSampleCheck(sample, "objectExists", killed > 0,
            "the original's own kill loop really found and killed at least one of the actors its mines "
            + "landed as (" + killed + " of " + sample.actors.Count + ")" + at);
        MineFlayerSampleCheck(sample, "objectExists", stillAlive == 0,
            "the original's own kill loop left none of its spawned actors alive (" + stillAlive
            + " still alive of " + sample.actors.Count + ")" + at);
        MineFlayerSampleCheck(sample, "objectExists", loopAliveAfter == 0,
            "no Claymore damage left its actor still alive (" + loopAliveAfter + " of " + killed + ")" + at);
        MineFlayerSampleCheck(sample, "objectExists", loopRemovedFirst == loopExplode,
            "every actor whose ExplodeOnDeath was present and that the loop itself killed had it removed "
            + "before the Claymore damage (" + loopRemovedFirst + " of " + loopExplode + ")" + at);
        MineFlayerSampleCheck(sample, "objectExists", nonLoopPublished == nonLoopDeaths,
            "every actor the loop skipped was already dead and its non-loop death published with its own "
            + "source name (" + nonLoopPublished + " of " + nonLoopDeaths + ")" + at);
        int loopEvents = 0, loopEventsWrongName = 0;
        foreach (Dictionary<string, object> row in mineFlayerKillEvents)
        {
            if (Convert.ToInt32(row["sample"], CultureInfo.InvariantCulture) != sample.ordinal) continue;
            loopEvents++;
            if (!String.Equals((string)row["sourceName"], MineFlayerKillSourceName, StringComparison.Ordinal))
                loopEventsWrongName++;
        }
        MineFlayerSampleCheck(sample, "objectExists", loopEventsWrongName == 0,
            "every loop kill was applied under the original's own source name '" + MineFlayerKillSourceName
            + "' (" + loopEvents + " event(s))" + at);
        MineFlayerSampleCheck(sample, "objectExists", loopEvents == killed,
            "the loop's own Claymore Death appears exactly once for each actor it killed (" + loopEvents
            + " event(s) for " + killed + " actor(s))" + at);
        int destroyed = 0;
        foreach (Dictionary<string, object> row in mineFlayerDestroyEvents)
            if (Convert.ToInt32(row["sample"], CultureInfo.InvariantCulture) == sample.ordinal) destroyed++;
        MineFlayerSampleCheck(sample, "objectExists", destroyed == loopExplode,
            "the loop's own ExplodeOnDeath removal ran once for each actor it killed (" + destroyed
            + " removal(s) for " + loopExplode + " actor(s) with one at spawn)" + at);
        foreach (MineFlayerActor record in sample.actors)
            MineFlayerValidateActorGate(sample, record, at);
        sample.loopKillCount = killed;
        sample.nonLoopDeathCount = nonLoopDeaths;
    }

    // D2: the per-actor gate assertions. The original's own loop reads `actor && healthHaver.IsAlive`
    // when it reaches an actor, and only an actor it found alive consumes its Wait(3); so a loop kill
    // must be the loop's own Claymore Death at exactly that actor's reconstructed turn, and an actor the
    // loop skipped must already be dead by its turn. Neither statement can be satisfied by a reading
    // taken after the loop already ran.
    private void MineFlayerValidateActorGate(MineFlayerSample sample, MineFlayerActor record, string at)
    {
        string tag = at + " actor " + record.ordinal;
        if (record.killObserved)
        {
            MineFlayerSampleCheck(sample, "objectExists", record.aliveAtKillWindow,
                "the actor the loop killed was alive at the pre-loop gate snapshot (snapshot tick "
                + sample.killSnapshotTick + ", gate turn " + record.gateTurnTick + ")" + tag);
            MineFlayerSampleCheck(sample, "objectExists",
                record.loopKillCount == 1 && record.loopKillTick == record.gateTurnTick,
                "the loop applied its Claymore Death exactly once at this actor's own turn (turn "
                + record.gateTurnTick + ", observed " + record.loopKillCount + " kill(s) at tick "
                + record.loopKillTick + ")" + tag);
            MineFlayerSampleCheck(sample, "objectExists",
                record.firstDeathRootTick == record.loopKillTick,
                "the actor's recorded first death is that same Claymore Death (first death tick "
                + record.firstDeathRootTick + ")" + tag);
            return;
        }
        MineFlayerSampleCheck(sample, "objectExists",
            record.firstDeathRootTick >= 0 && record.firstDeathRootTick <= record.gateTurnTick,
            "the actor the loop skipped was already dead at its own turn, as the original's own IsAlive "
            + "guard decides (first death tick " + record.firstDeathRootTick + ", turn "
            + record.gateTurnTick + ")" + tag);
        MineFlayerSampleCheck(sample, "objectExists",
            record.nonLoopDamageCount > 0 && !String.IsNullOrEmpty(record.firstDeathSource),
            "the skipped actor's non-loop death is published with its own source name (source "
            + (record.firstDeathSource ?? "null") + ", damage events " + record.nonLoopDamageCount + ")" + tag);
    }

    // The original's own 5-bullet arc: `SubdivideArc(targetAngle - 25f, 50f, 5, l)` at Speed 12, fired
    // only on the iterations its own facing gate and its own RandomBool accept. The GEOMETRY is
    // asserted from those constants; the aim and the iteration are measured and published.
    private void MineFlayerValidateVolleys(MineFlayerSample sample, string at)
    {
        mineFlayerGroup = "objectExists";
        MineFlayerSampleCheck(sample, "objectExists", sample.volleys.Count <= MineFlayerArcIterations,
            "the root fired no more arcs than its own " + MineFlayerArcIterations + " iterations allow ("
            + sample.volleys.Count + ")" + at);
        if (sample.volleys.Count == 0)
        {
            MineFlayerSampleUncovered(sample, "the original's own five-bullet arc" + at,
                "the root's own facing gate or its own BraveUtility.RandomBool rejected every one of the "
                + MineFlayerArcIterations + " iterations, so no arc was fired to measure");
            return;
        }
        foreach (MineFlayerVolley volley in sample.volleys)
        {
            string vtag = at + " arc " + volley.ordinal;
            MineFlayerSampleCheck(sample, "objectExists", volley.bullets.Count == MineFlayerArcBullets,
                "the arc fired the original's own " + MineFlayerArcBullets + " bullets (" + volley.bullets.Count
                + ")" + vtag);
            if (volley.bullets.Count != MineFlayerArcBullets) continue;
            bool speeds = true, spacing = true;
            for (int i = 0; i < volley.bullets.Count; i++)
            {
                if (Mathf.Abs(volley.bullets[i].speed - MineFlayerArcSpeed) > MineFlayerGeometryTolerance) speeds = false;
                if (i > 0)
                {
                    float gap = Mathf.DeltaAngle(volley.bullets[i - 1].direction, volley.bullets[i].direction);
                    if (Mathf.Abs(gap - MineFlayerArcSweep / (float)(MineFlayerArcBullets - 1)) > MineFlayerGeometryTolerance)
                        spacing = false;
                }
            }
            float span = Mathf.Abs(Mathf.DeltaAngle(volley.bullets[0].direction,
                volley.bullets[volley.bullets.Count - 1].direction));
            MineFlayerSampleCheck(sample, "objectExists", speeds,
                "every arc bullet was fired at the original's own speed " + MineFlayerArcSpeed + vtag);
            MineFlayerSampleCheck(sample, "objectExists",
                spacing && Mathf.Abs(span - MineFlayerArcSweep) <= MineFlayerGeometryTolerance,
                "the arc's own SubdivideArc(start, " + MineFlayerArcSweep + ", " + MineFlayerArcBullets
                + ") geometry holds (span " + span + ")" + vtag);
            bool bankKey = true;
            for (int i = 0; i < volley.bullets.Count; i++)
                if (volley.bullets[i].bankKey != MineFlayerDefaultBankKey) bankKey = false;
            MineFlayerSampleCheck(sample, "objectExists", bankKey,
                "every arc bullet resolved through the bank's own default entry" + vtag);
            if (float.IsNaN(volley.aimAtFire))
            {
                MineFlayerSampleUncovered(sample, "the arc centred on the aim the original itself took" + vtag,
                    "the aim PlayerPosition() was not a finite measurement at the fire");
                continue;
            }
            // SubdivideArc(targetAngle - 25f, 50f, 5, l) is centred on targetAngle, so the volley's own
            // middle direction IS the aim the original read at that iteration.
            float centre = Mathf.DeltaAngle(0f, volley.bullets[2].direction);
            MineFlayerSampleCheck(sample, "objectExists",
                Mathf.Abs(Mathf.DeltaAngle(centre, volley.aimAtFire)) <= .5f,
                "the arc is centred on the aim the original itself took (" + volley.aimAtFire + ", centre "
                + centre + ")" + vtag);
        }
    }

    private void MineFlayerValidateSampleVerdict(MineFlayerSample sample)
    {
        // A sample that never produced a single mine is a harness shortfall and is named as such; it is
        // never answered by the other branch's sample. It is raised BEFORE the verdict is computed, so
        // the sample's own published verdict cannot read as a pass while a required condition was
        // uncovered.
        if (sample.mines.Count == 0 && !sample.insufficient)
            MineFlayerSampleUncovered(sample, "one mine fired by the original's own root",
                "the root produced no MineBullet at all in this sample");
        bool passed = !sample.insufficient;
        foreach (Dictionary<string, object> item in sample.checks) if (!(bool)item["passed"]) passed = false;
        sample.passed = passed;
        Log("MINEFLAYER-SAMPLE-VERDICT branch=" + sample.branch + " passed=" + sample.passed
            + " mines=" + sample.mines.Count + " uncovered=" + sample.uncovered.Count);
    }

    private bool MineFlayerAllChecks()
    {
        if (mineFlayerHarnessFailed) return false;
        if (mineFlayerUnobserved.Count > 0) return false;
        if (mineFlayerUncoveredItems.Count > 0) return false;
        if (!mineFlayerValidated) return false;
        foreach (Dictionary<string, object> item in mineFlayerChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in mineFlayerGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!mineFlayerGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> MineFlayerGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!mineFlayerGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in mineFlayerUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in mineFlayerUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    private List<Dictionary<string, object>> MineFlayerWindowRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (MineFlayerWindow window in mineFlayerWindows)
            rows.Add(ChancebulonObject("ordinal", window.ordinal, "branch", window.branch,
                "sampleOrdinal", window.sampleOrdinal, "closed", window.closed,
                "sampleCompleted", window.sampleCompleted,
                "startFrame", window.startFrame, "endFrame", window.endFrame,
                "startSeconds", window.startSeconds, "endSeconds", window.endSeconds,
                "seconds", window.endSeconds < 0f ? -1f : window.endSeconds - window.startSeconds,
                "frames", window.frames, "bulletFrames", window.bulletFrames,
                "peakBullets", window.peakBullets, "peakEnemies", window.peakEnemies));
        return rows;
    }

    private List<Dictionary<string, object>> MineFlayerMotionRows(MineFlayerMine mine)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < mine.motion.Count && i < MineFlayerMotionRowsPerMine; i++) rows.Add(mine.motion[i]);
        return rows;
    }

    private static List<Dictionary<string, object>> MineFlayerIdRows(List<uint> ids)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (uint id in ids) rows.Add(ChancebulonObject("worldId", id));
        return rows;
    }

    // The authority's own world ids for THIS ticket's bullets, built from the live id map once the run
    // is over, the way every sibling driver builds its host id list: from the records whose world ids
    // really resolved out of hostProjectileIds, de-duplicated, with the "not published yet" zero
    // excluded rather than published as an id. Without this pass the two collections were declared,
    // read and serialized but never filled, so the authority's own peersSync check could only ever see
    // an empty set -- and the wrapper's independent empty-id refusal could only ever fire.
    private void MineFlayerPublishHostIds()
    {
        mineFlayerHostIds.Clear();
        mineFlayerHostArcIds.Clear();
        foreach (MineFlayerMine mine in mineFlayerMines.Values)
        {
            // The id can still be zero here if the last per-tick sample predates the product's own id
            // assignment; re-read it from the live map before deciding, so a resolved id is never
            // dropped as unresolved.
            RefreshMineFlayerMineId(mine);
            if (mine.worldId != 0 && !mineFlayerHostIds.Contains(mine.worldId))
                mineFlayerHostIds.Add(mine.worldId);
        }
        foreach (MineFlayerArcBullet arc in mineFlayerArcBullets.Values)
        {
            RefreshMineFlayerArcId(arc);
            if (arc.worldId != 0 && !mineFlayerHostArcIds.Contains(arc.worldId))
                mineFlayerHostArcIds.Add(arc.worldId);
        }
    }

    private int MineFlayerCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in mineFlayerInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private void WriteMineFlayerEvidence()
    {
        List<Dictionary<string, object>> samples = new List<Dictionary<string, object>>();
        foreach (MineFlayerSample sample in mineFlayerSamples)
        {
            List<Dictionary<string, object>> mines = new List<Dictionary<string, object>>();
            foreach (MineFlayerMine mine in sample.mines)
                mines.Add(ChancebulonObject("ordinal", mine.ordinal, "index", mine.index,
                    "indexReadable", mine.indexReadable, "goalReadable", mine.goalReadable,
                    "bankKey", mine.bankKey, "worldId", mine.worldId,
                    "directionAtFirstTick", mine.directionAtFirstTick, "speedAtFirstTick", mine.speedAtFirstTick,
                    "expectedDirection", mine.expectedDirection, "expectedSpeed", mine.expectedSpeed,
                    "goalX", mine.goal.x, "goalY", mine.goal.y, "goalRadius", mine.goalRadius,
                    "goalAngle", mine.goalAngle, "originX", mine.origin.x, "originY", mine.origin.y,
                    "prefab", mine.prefab, "sprite", mine.sprite, "spriteId", mine.spriteId,
                    "material", mine.material, "components", mine.components,
                    "width", mine.width, "height", mine.height, "damage", mine.damage,
                    "rendererEnabled", mine.rendererEnabled, "collidesWithPlayer", mine.hitsPlayer,
                    "collidesWithTileMap", mine.hitsTiles,
                    "firstTick", mine.firstTick, "lastTick", mine.lastTick, "endTick", mine.endTick,
                    "landTick", mine.landTick, "samples", mine.samples,
                    "endedByScript", mine.endedByScript, "termination", mine.termination,
                    "nativeTermination", mine.nativeTermination,
                    "worstArcResidual", mine.worstArcResidual,
                    "arcCovered", mine.arcCovered, "arcSamples", mine.arcSamples,
                    "landed", mine.landed, "actorAddedOnLanding", mine.actorAddedOnLanding,
                    "landedActorOrdinal", mine.landedActor == null ? -1 : mine.landedActor.ordinal,
                    "actorOrdinalBefore", mine.actorOrdinalBefore, "actorOrdinalAfter", mine.actorOrdinalAfter,
                    "onScreenSamples", mine.onScreenSamples, "screenSamples", mine.screenSamples,
                    "firstOnScreenTick", mine.firstOnScreenTick, "lastOnScreenTick", mine.lastOnScreenTick,
                    "cameraSampled", mine.cameraSampled, "cameraAvailable", mine.cameraAvailable,
                    "motionRows", MineFlayerMotionRows(mine),
                    "motionRowsTotal", mine.motion.Count, "motionRowLimit", MineFlayerMotionRowsPerMine));
            List<Dictionary<string, object>> actors = new List<Dictionary<string, object>>();
            foreach (MineFlayerActor record in sample.actors)
                actors.Add(ChancebulonObject("ordinal", record.ordinal, "name", record.name, "guid", record.guid,
                    "enemyId", record.enemyId, "aliveAtSpawn", record.aliveAtSpawn,
                    "aliveAtKillWindow", record.aliveAtKillWindow, "aliveAtEnd", record.aliveAtEnd,
                    "healthAtSpawn", record.healthAtSpawn, "healthAfterKill", record.healthAfterKill,
                    "movementBehaviorType", record.movementBehaviorType,
                    "movementDelay", record.movementDelay, "expectedDelay", record.expectedDelay,
                    "explodeOnDeathAtSpawn", record.explodeOnDeathAtSpawn,
                    "explodeOnDeathRemoved", record.explodeOnDeathRemoved,
                    "killObserved", record.killObserved, "isReplica", record.isReplica,
                    "removalSequence", record.removalSequence, "damageSequence", record.damageSequence,
                    "sampleOrdinal", record.sampleOrdinal, "loopKillCount", record.loopKillCount,
                    "loopKillTick", record.loopKillTick, "firstDeathRootTick", record.firstDeathRootTick,
                    "firstDeathSource", record.firstDeathSource, "nonLoopDamageCount", record.nonLoopDamageCount,
                    "gateReconstructed", record.gateReconstructed, "gateTurnTick", record.gateTurnTick,
                    "firstFrame", record.firstFrame, "lastFrame", record.lastFrame, "samples", record.samples,
                    "spawnX", record.spawnPosition.x, "spawnY", record.spawnPosition.y));
            List<Dictionary<string, object>> volleys = new List<Dictionary<string, object>>();
            foreach (MineFlayerVolley volley in sample.volleys)
            {
                List<Dictionary<string, object>> bullets = new List<Dictionary<string, object>>();
                foreach (MineFlayerArcBullet arc in volley.bullets)
                    bullets.Add(ChancebulonObject("bankKey", arc.bankKey, "worldId", arc.worldId,
                        "direction", arc.direction, "speed", arc.speed, "damage", arc.damage,
                        "prefab", arc.prefab, "sprite", arc.sprite, "spriteId", arc.spriteId,
                        "rendererEnabled", arc.rendererEnabled, "collidesWithPlayer", arc.hitsPlayer,
                        "spawnTick", arc.spawnTick, "endTick", arc.endTick,
                        "onScreenSamples", arc.onScreenSamples, "screenSamples", arc.screenSamples));
                volleys.Add(ChancebulonObject("ordinal", volley.ordinal, "rootTick", volley.rootTick,
                    "rootFrame", volley.rootFrame, "aimAtFire", volley.aimAtFire,
                    "derivedIteration", volley.derivedIteration, "iterationDerived", volley.iterationDerived,
                    "facingAngle", volley.facingAngle, "facingGateHolds", volley.facingGateHolds,
                    "bullets", bullets));
            }
            samples.Add(ChancebulonObject("ordinal", sample.ordinal, "branch", sample.branch, "seed", sample.seed,
                "healthFraction", sample.healthFraction, "healthFractionRead", sample.healthFractionRead,
                "healthBranchMatched", sample.healthBranchMatched, "expectedMineCount", sample.expectedMineCount,
                "startTick", sample.startTick, "endTick", sample.endTick, "startFrame", sample.startFrame,
                "goopRegistered", sample.goopRegistered, "goopDeregistered", sample.goopDeregistered,
                "goopId", sample.goopId, "goopRadius", sample.goopRadius,
                "goopCenterX", sample.goopCenter.x, "goopCenterY", sample.goopCenter.y,
                "goopCenterInRoom", sample.goopCenterInRoom,
                "goopRegistrations", sample.goopRegistrations, "goopDeregistrations", sample.goopDeregistrations,
                "killWindowOpened", sample.killWindowOpened,
                "killStartTick", sample.killStartTick, "killSnapshotTick", sample.killSnapshotTick,
                "killSnapshotOnSchedule", sample.killSnapshotOnSchedule,
                "sourceAliveAtSampleStart", sample.sourceAliveAtSampleStart,
                "playerHealthBefore", sample.playerHealthBefore, "playerHealthAfter", sample.playerHealthAfter,
                "loopKillCount", sample.loopKillCount, "nonLoopDeathCount", sample.nonLoopDeathCount,
                "cleanedMines", sample.cleanedMines, "cleanedArcBullets", sample.cleanedArcBullets,
                "cleanedActors", sample.cleanedActors, "cleanedSourceObjects", sample.cleanedSourceObjects,
                "rootTickAtLastMine", sample.rootTickAtLastMine,
                "rootTickAtFirstKill", sample.rootTickAtFirstKill,
                "completed", sample.completed, "timedOut", sample.timedOut,
                "mineCount", sample.mines.Count, "actorCount", sample.actors.Count,
                "volleyCount", sample.volleys.Count,
                "passed", sample.passed, "insufficient", sample.insufficient,
                "insufficientReason", sample.insufficientReason,
                "uncovered", sample.uncovered, "checks", sample.checks,
                "mines", mines, "actors", actors, "volleys", volleys));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "mineflayer-frames.tsv")))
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
        List<Dictionary<string, object>> hostIds = MineFlayerIdRows(mineFlayerHostIds);
        List<Dictionary<string, object>> hostArcIds = MineFlayerIdRows(mineFlayerHostArcIds);
        List<Dictionary<string, object>> remoteProjectiles = new List<Dictionary<string, object>>();
        foreach (MineFlayerRemoteRow row in mineFlayerRemoteRows)
            remoteProjectiles.Add(ChancebulonObject("id", row.id, "spriteId", row.spriteId,
                "spriteName", row.spriteName, "collection", row.collection,
                "rendererEnabled", row.rendererEnabled, "samples", row.samples,
                "onScreenSamples", row.onScreenSamples,
                "missingProjectileSamples", row.missingProjectileSamples,
                "missingSpriteSamples", row.missingSpriteSamples,
                "firstX", row.firstX, "firstY", row.firstY, "lastX", row.lastX, "lastY", row.lastY,
                "firstFrame", row.firstFrame, "lastFrame", row.lastFrame, "positions", row.positions));
        List<Dictionary<string, object>> remoteEnemies = new List<Dictionary<string, object>>();
        foreach (MineFlayerRemoteEnemy record in mineFlayerRemoteEnemies)
            remoteEnemies.Add(ChancebulonObject("id", record.id, "guid", record.guid, "name", record.name,
                "aliveSeen", record.aliveSeen, "removed", record.removed, "samples", record.samples,
                "firstX", record.firstX, "firstY", record.firstY, "lastX", record.lastX, "lastY", record.lastY,
                "firstFrame", record.firstFrame, "lastFrame", record.lastFrame, "positions", record.positions));
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in mineFlayerGroupOrder) groups.Add(group, MineFlayerGroupRow(group));
        List<Dictionary<string, object>> sampleVerdicts = new List<Dictionary<string, object>>();
        foreach (MineFlayerSample sample in mineFlayerSamples)
            sampleVerdicts.Add(ChancebulonObject("branch", sample.branch, "ordinal", sample.ordinal,
                "passed", sample.passed, "insufficient", sample.insufficient,
                "expectedMineCount", sample.expectedMineCount, "mineCount", sample.mines.Count,
                "healthFraction", sample.healthFraction,
                "uncovered", sample.uncovered, "failedChecks", MineFlayerFailedChecks(sample)));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", MineFlayerIssue(),
            "instanceId", projectileInstanceId, "projectileId", "PRJ-BOSS-MINEFLAYER-SEEKING-MINE",
            "role", role, "validated", mineFlayerValidated, "passed", mineFlayerPassed,
            "harnessFailed", mineFlayerHarnessFailed, "harnessReason", mineFlayerHarnessReason,
            "status", mineFlayerHarnessFailed ? "FAIL_HARNESS" : mineFlayerPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(MineFlayerMineSeeking1).FullName,
            "targetType", MineFlayerMineBulletName,
            "branches", MineFlayerBranches(),
            "measurement", mineFlayerMotion ? "Motion" : "Performance",
            "actorEntry", mineFlayerMatchedEntry, "bankMatches", mineFlayerBankMatches,
            "bankScanned", mineFlayerBankScanned, "bankSkippedNoHealthHaver", mineFlayerBankNoHealth,
            "bankSkippedNoMineKey", mineFlayerBankNoMine,
            "bankMissingDefaultKey", mineFlayerDefaultKeyMissing,
            "bankScan", mineFlayerBankScan,
            "spawnGuidLiteral", MineFlayerEnemyGuid,
            "spawnedEnemyGuid", mineFlayerPublishedGuid, "spawnedEnemyName", mineFlayerPublishedName,
            "spawnedEnemyEntry", mineFlayerPublishedEntry,
            "samplesRun", mineFlayerSamples.Count, "samples", samples,
            // The original's own emission calls, counted at the Fire call ITSELF rather than inferred
            // from the bullets the bank created. The two numbers are published side by side so a gap
            // between "the root asked for it" and "the world got it" is visible instead of averaged away.
            "rootFireCalls", mineFlayerRootFireCalls, "rootMineFires", mineFlayerRootMineFires,
            "rootArcFires", mineFlayerRootArcFires, "rootOtherFires", mineFlayerRootOtherFires,
            "sampleVerdicts", sampleVerdicts,
            "conclusions", groups,
            "unobserved", mineFlayerUnobserved.Count > 0, "unobservedCount", mineFlayerUnobserved.Count,
            "unobservedItems", mineFlayerUnobserved,
            "hostIds", hostIds, "hostArcIds", hostArcIds,
            "remoteProjectiles", remoteProjectiles,
            "remoteEnemies", remoteEnemies,
            "remoteReceived", mineFlayerRemoteReceived, "remoteSampled", mineFlayerRemoteSampled,
            "remoteOnScreenSamples", mineFlayerRemoteOnScreen,
            "remoteMissingProjectileSamples", mineFlayerRemoteMissingProjectile,
            "remoteMissingSpriteSamples", mineFlayerRemoteMissingSprite,
            "remoteRendererDisabledSamples", mineFlayerRemoteRendererDisabled,
            "remoteRowsDropped", mineFlayerRemoteRowsDropped,
            "remoteIdCapDropped", mineFlayerRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", MineFlayerRemoteMaximumIds,
            "remoteSampleLimit", MineFlayerRemoteMaximumSamples,
            "remoteEnemyReceived", mineFlayerRemoteEnemyReceived,
            "remoteEnemyAliveSamples", mineFlayerRemoteEnemyAlive,
            "remoteEnemyCapDropped", mineFlayerEnemyCapDropped,
            "remoteEnemyLimit", MineFlayerRemoteMaximumEnemies,
            "windowFrames", mineFlayerWindowFrames,
            "windowBulletFrames", mineFlayerWindowBulletFrames,
            "windowPeakBullets", mineFlayerWindowPeakBullets,
            "windowPeakEnemies", mineFlayerWindowPeakEnemies,
            // The launch's own schedule and the windows it really ran: one complete original root
            // execution per window, so the requested load and the measured load are comparable
            // without reading a frame series. The per-window rows are the sum's own parts.
            "requestedGroups", mineFlayerRequestedGroups,
            "requiredSamples", mineFlayerRequiredWindows,
            "windowSeconds", mineFlayerWindowSeconds, "sampleDeadlineSeconds", mineFlayerSampleDeadline,
            "windowCount", mineFlayerWindows.Count, "windows", MineFlayerWindowRows(),
            "roomCameraCertificateRead", mineFlayerSawRoomCameraCertificate,
            "cameraFixtureFrames", mineFlayerCameraFixtureFrames,
            "cameraNativeFrames", mineFlayerCameraNativeFrames,
            "nonFiniteMeasurements", mineFlayerNonFiniteMeasurements,
            "inFireCaptures", mineFlayerInFireCaptures,
            "inFireCaptureLandings", MineFlayerCaptureLandings(),
            "goopEvents", mineFlayerGoopEvents,
            "destroyEvents", mineFlayerDestroyEvents,
            "killEvents", mineFlayerKillEvents,
            "nonLoopDamageEvents", mineFlayerNonLoopEvents,
            "killNotApplied", mineFlayerKillNotApplied,
            "killUnrelatedSource", mineFlayerKillUnrelated,
            "unbound", mineFlayerUnbound, "duplicates", mineFlayerDuplicates,
            "checks", mineFlayerChecks,
            "uncovered", mineFlayerUncoveredItems.Count > 0, "uncoveredCount", mineFlayerUncoveredItems.Count,
            "uncoveredItems", mineFlayerUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", mineFlayerObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            // D1: the fixture source isolation receipt. The source is the real boss; its own mines'
            // explosions were killing it, and its death destroyed the source mid-run. The damage gate is
            // saved, held closed for the sampling window and restored, and both values are published.
            "sourceImmune", mineFlayerSourceImmune,
            "sourcePreventAllDamageBefore", mineFlayerSourcePreventAllDamageBefore,
            "sourcePreventAllDamageAfter", mineFlayerSourcePreventAllDamageAfter,
            "sourceRestored", mineFlayerSourceRestored,
            "sourceDestroyedByGame", mineFlayerSourceDestroyedByGame,
            "sourceHealthAtStart", mineFlayerSourceHealthAtStart,
            "sourceHealthAtEnd", mineFlayerSourceHealthAtEnd,
            "bossKillCamTriggered", mineFlayerBossKillCamTriggered,
            "boundary", MineFlayerBoundary());
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("MineFlayer evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static List<Dictionary<string, object>> MineFlayerFailedChecks(MineFlayerSample sample)
    {
        List<Dictionary<string, object>> failed = new List<Dictionary<string, object>>();
        foreach (Dictionary<string, object> item in sample.checks)
            if (!(bool)item["passed"]) failed.Add(item);
        return failed;
    }

    private static string MineFlayerBoundary()
    {
        return "One complete original MineFlayerMineSeeking1 root execution per sample, at one health "
            + "fraction: role A runs the real script over the source actor's own AIBulletBank and observes the "
            + "native mine bullets, the real enemies they land as and the root's later kill of those enemies "
            + "with normal damage, collision and rendering; role B runs the stop-mod product path and only "
            + "observes the replicated bullets and enemies by their real world ids. The probe never "
            + "constructs a MineBullet and never calls Fire itself, and it never removes, reorders or "
            + "re-weights a mine, an arc bullet or a spawned actor. The 9-vs-12 decision is attributed to the "
            + "health fraction the original's own GetCurrentHealthPercentage() really returned, not to the "
            + "request; the 14-unit circle, the 60-tick flight, its 3.5-unit sinusoidal arc offset, the "
            + "five-bullet 50-degree arc at speed 12, the 2-unit ungoopable circle and the per-index "
            + "(9 - m_index) * 0.35f + 0.7f * m_index delay are asserted from the original's own constants. "
            + "The RANDOM parts -- Random.Range(-60f, 60f) and its parity offset, BraveUtility.RandomBool and "
            + "the aim angle at each of the 19 arc iterations -- are measured and published, never compared "
            + "against a fabricated value. During the sampling window the fixture source (the real boss the "
            + "script fires from) has its own HealthHaver.PreventAllDamage held closed and restored afterwards "
            + "with the before/after values published, so a landed enemy's normal-damage explosion can no "
            + "longer kill the source and trigger the game's BossKillCam; the root's own kill is identified by "
            + "its exact Claymore Death damage/source pair and every other damage or death on a landed actor "
            + "(self-immolation, chain explosion, BossKillCam) is published as a non-loop event with its own "
            + "source name instead of being counted as the loop's kill. Two health branches are independently "
            + "selectable samples with their own verdicts, and one branch's pass never stands in for the "
            + "other's. This observation is not a performance qualification and does not close the issue by "
            + "itself.";
    }
}
