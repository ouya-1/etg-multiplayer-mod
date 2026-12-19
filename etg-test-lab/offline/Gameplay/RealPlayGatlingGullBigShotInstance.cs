// #57: the original GatlingGullBigShot1 (InspectorDropdownName "Bosses/GatlingGull/BigShot1") -- one
// aimed BigBullet whose OWN OnBulletDestruction fires a 32-bullet, 360-degree ring at 11.25-degree
// spacing and speed 10, and skips that ring entirely when preventSpawningProjectiles is true.
// Shape copied from etg-test-lab/offline/Gameplay/RealPlayShotgrubManAttackInstance.cs (#50/#51); decompiled source
// decompiled/GatlingGullBigShot1.cs, sha256
// 1AA727FE121BF9C641A2C63CC6C89AE9F540859345415DE708382CF68927F63B.
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real GatlingGullBigShot1 script running on a real AIBulletBank.
//     The probe never constructs a BigBullet and never calls Fire itself. The root's own Top() fires
//     exactly one aimed parent and returns null; the 32 children are fired from the parent's own
//     OnBulletDestruction, which the engine reaches through Bullet.HandleBulletDestruction.
//   * the bank is discovered from the live EnemyDatabase by the "bigBullet" key the original's own
//     BigBullet constructor passes to base(...), never by a guessed GUID: GatlingGullBigShot1 has zero
//     referencers in decompiled/. A scan with zero matches is FAIL_HARNESS and is never recorded as a
//     product failure.
//   * every count, angle and speed asserted here is a quantity the original's own source decides from a
//     constant (32 bullets, 11.25 degrees, speed 10 for parent and children, exactly one parent per
//     root). The RANDOM ring phase (RandomAngle() = UnityEngine.Random.Range(0f, 360f)) is MEASURED off
//     the ring's own fire-order-first child and published; it is never compared against a fabricated
//     value.
//   * the ticket's negative case is a property of the flag the original's own override reads, so it is
//     answered by a paired control on ONE real parent the original really produced: the engine's own
//     destruction of that parent ran the override with the flag false (32 real Fire calls), and the
//     driver then invokes the SAME original override on the SAME real bullet with the flag true (0
//     Fires, 0 children). Both halves are counted from the real Fire calls, and how each was produced is
//     published, so the pair can never be read as two engine events.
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
    // The ticket's own identity. One instance id, one verdict: the parent and the ring it fires are the
    // same named behaviour, so this ticket owns both classes and publishes them separately.
    private const string GatlingGullInstanceId = "gatlinggull-bigshot-death-ring";
    private const string GatlingGullProjectileIdName = "PRJ-BOSS-GATLINGGULL-BIGSHOT";
    // The bank key the original's own BigBullet constructor passes to base(...) -- the key the live
    // database is scanned for, and the key the parent's real resource identity must carry.
    private const string GatlingGullBigBulletKey = "bigBullet";
    // The key the game really resolves for the CHILDREN: the original fires them with `new Bullet()` and
    // no bank name, and AIBulletBank.BulletSpawnedHandler maps an empty bank name to "default"
    // (decompiled/AIBulletBank.cs:618). It is published as a separate fact from the prefab name.
    private const string GatlingGullChildBankKey = "default";
    // The original's own constants: 32 death bullets, an 11.25 degree step, speed 10 for the parent and
    // for every child, and exactly one parent per root.
    private const int GatlingGullRingLength = 32;
    private const float GatlingGullRingStep = 11.25f;
    private const float GatlingGullParentSpeed = 10f;
    private const float GatlingGullChildSpeed = 10f;
    private const int GatlingGullParentsPerRound = 1;
    // The wrapper admits -Groups 1..64, so the round budget is the same 64: a requested count inside the
    // admitted range can never be refused by this driver's own cap, which would turn a load the caller
    // was allowed to ask for into a harness failure.
    private const int GatlingGullMaxRounds = 64;
    // One round budget in real seconds: the root fires its single parent immediately, the parent flies
    // until its own range/tile end, and the 32 children then fly outward from wherever it died. In the
    // default 40x30 arena the longest of those legs is a few hundred ticks, so a whole round including
    // every child's own end fits well inside this.
    private const float GatlingGullRoundSeconds = 30f;
    // The driver's own id budget for the client's replica list. One round publishes 1 parent plus 32
    // children = 33 ids, and the admitted worst case is 64 rounds = 2112 ids, so the cap is 4096:
    // comfortably above that worst case and well above the 33 a single real round produces, so a larger
    // -Groups can never silently truncate the client's replica list. Truncation is counted separately and
    // is reported through the peersSync verdict, never as a silent drop.
    private const int GatlingGullRemoteMaximumIds = 4096;
    // A distinct cause of loss from the id cap: the per-replica position-series bound, which a healthy run
    // hits constantly (thousands of times) and which can never answer "was the client's id list complete".
    private const int GatlingGullRemoteMaximumSamples = 2400;
    // The per-tick motion series is published, bounded, and only on the Motion axis (#64's fix): a
    // per-tick block produced by one axis must be gated on that axis, so Performance publishes neither
    // the rows nor a verdict that needs them.
    private const int GatlingGullMotionRowsPerBullet = 400;
    private const int GatlingGullInFireCaptureLimit = 3;
    private const float GatlingGullInFireCaptureSpacing = 12f;
    // The lateral agreement a child's firing point is allowed with its parent's own live projectile
    // position at that moment. The original passes no Offset, so the child spawns exactly at the parent's
    // script position while the parent's projectile is rigidbody-driven; a bullet radius of agreement is
    // the whole claim, and it is stated rather than assumed.
    private const float GatlingGullOriginAgreement = 0.5f;

    private bool GatlingGullMode
    {
        get { return projectileInstanceId == GatlingGullInstanceId; }
    }

    // Whether THIS ticket makes "the volley really landed on a player" one of its acceptance points. #57
    // does not: it asks for the parent's spawn, the destruction-callback ring with its counts, spacing,
    // phase and speeds, the suppression control, and the cross-peer comparison. Whether any of those 33
    // bullets reaches the player is a fact of the real flight through the arena -- the parent is aimed at
    // the player and the children are fired radially from wherever it died -- so a volley that applies no
    // damage is an ordinary outcome and is never read as a gap in this ticket's evidence. Stating it once
    // here keeps the requirement from being applied by accident.
    private bool GatlingGullHitIsTicketRequirement
    {
        get { return false; }
    }

    private sealed class GatlingGullSample
    {
        public int tick;
        public float x, y, direction, speed;
        public float aimError;
        // The direction the original's own loop expression predicts for this ring ordinal, evaluated from
        // the phase MEASURED off this round's ring. It is a mirror of the original's formula, never a value
        // fitted to the samples it is compared against.
        public float predictedDirection;
        public bool mirrorMatched;
    }

    // One bullet of either class. The parent and each ring child are full records: the ticket needs the
    // children's own spawn geometry, ids and (on the Motion axis) their own per-tick rows, so a child
    // cannot be a lighter side-structure the sampler never sees.
    private sealed class GatlingGullBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public bool isParent;
        // The parent's ordinal inside its round (always 0: the root fires exactly one), or this child's
        // ordinal in the original's own Fire order.
        public int ordinal, ringOrdinal;
        public int spawnTick, endTick = -1, spawnFrame, endFrame = -1, sampledTicks, samples;
        // The parent's OWN tick/frame clock at the moment this child was fired. It is kept apart from the
        // child's own spawnTick/spawnFrame on purpose: a child's Tick starts at 0 for itself, so
        // subtracting its own tick from an ending would compare two unrelated clocks.
        public int parentTick = -1, parentFrame = -1;
        // Whether the parent's destruction event had ALREADY been recorded when this child was fired. A
        // child of a still-live parent would be a timer-derived ring, which is exactly what this ticket
        // says the ring is not.
        public bool parentEndedFirst;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components, termination, nativeTermination;
        public int spriteId;
        public float direction, speed, damage, width, height, aimError;
        public Vector2 origin;
        // The parent's own live projectile position at this child's fire moment, taken from the projectile
        // transform rather than from the script position the child was copied from, so the agreement
        // assertion below is a real cross-check and not a restatement of its own input.
        public Vector2 parentProjectilePosition;
        public bool parentProjectilePositionReadable;
        // rendererEnabled is exactly Unity's Renderer.enabled component flag; it is never published as
        // evidence that the bullet appeared on screen. onScreenSamples is the separate real viewport
        // evidence, sampled once per Unity frame from the live main camera.
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        // The original's own suppression flag, read where the original reads it: a prefix on the class's
        // own OnBulletDestruction override. -1 means the override never ran for this bullet.
        public int preventSpawnsSeen = -1;
        // How many real Fire calls this bullet itself made (the original's own loop). The parent's own
        // ring is 32; without a ring it is 0. It is never incremented while the driver is running the
        // paired control, so the engine's own count and the control's count stay separate facts.
        public int fireCalls;
        public bool controlUsed;
        public int controlFlagTrueFireCalls = -1, controlFlagTrueChildren = -1;
        public List<GatlingGullSample> motion = new List<GatlingGullSample>();
        // The children this parent's own OnBulletDestruction really fired, in Fire order.
        public readonly List<GatlingGullBullet> children = new List<GatlingGullBullet>();
    }

    private sealed class GatlingGullRound
    {
        public int round, seed;
        public bool parentsDeployed;
        public float ringPhase = -1f;
        public bool ringPhaseReadable;
        // Every parent the root's own Top() fired in this round. The ticket's root returns null after one
        // Fire, so this list is the observation of "exactly one parent".
        public List<GatlingGullBullet> parents = new List<GatlingGullBullet>();
    }

    // One real hit: the game's own damage landing on a player, latched at Projectile.HandleDamage and only
    // counted once the player's HealthHaver really takes the call. Keyed by the projectile's replicated
    // world id.
    private sealed class GatlingGullHit
    {
        public uint worldId;
        public string peer, kind;
        public float damage, requestedDamage, configuredDamage;
        public int tick, round, count;
    }

    private sealed class GatlingGullPendingHit
    {
        public Projectile projectile;
        // The record this projectile belongs to, resolved by the membership test at latch time. It is
        // carried so the hit can fall back to the id this ticket already tracked for the bullet when the
        // live product id map answers 0, which is the ordinary case for a projectile the product publishes
        // lazily.
        public GatlingGullBullet record;
        public HealthHaver healthHaver;
        public float healthBefore;
        public PlayerController player;
    }

    private sealed class GatlingGullUnapplied
    {
        public uint worldId;
        public string peer, kind;
        public float requestedDamage, landed;
        public bool healthDeltaReadable;
        public int tick;
    }

    private readonly Dictionary<Bullet, GatlingGullBullet> gatlingGullBullets =
        new Dictionary<Bullet, GatlingGullBullet>();
    // The same records keyed by their own projectile, built at spawn time. HandleDamage runs for EVERY
    // projectile the game resolves while this entry is live, so the latch below has to be limited to this
    // ticket's own bullets; without the membership test an unrelated projectile landing on a player during
    // the window becomes a pending hit with no replicated id and RecordGatlingGullHit counts it as
    // hitUnbound, which the wrapper rejects outright.
    private readonly Dictionary<Projectile, GatlingGullBullet> gatlingGullBulletsByProjectile =
        new Dictionary<Projectile, GatlingGullBullet>();
    private readonly Dictionary<Transform, GatlingGullRound> gatlingGullSources =
        new Dictionary<Transform, GatlingGullRound>();
    private readonly List<GatlingGullRound> gatlingGullRounds = new List<GatlingGullRound>();
    private readonly List<GameObject> gatlingGullSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> gatlingGullChecks = new List<Dictionary<string, object>>();
    private readonly List<string> gatlingGullBankScan = new List<string>();
    private readonly List<GatlingGullHit> gatlingGullHits = new List<GatlingGullHit>();
    private readonly List<GatlingGullUnapplied> gatlingGullUnappliedHits = new List<GatlingGullUnapplied>();
    private readonly List<GatlingGullPendingHit> gatlingGullPendingHits = new List<GatlingGullPendingHit>();
    private BulletScriptSource gatlingGullInitializing;
    private GatlingGullRound gatlingGullPendingRound;
    private Bullet gatlingGullFiringParent;
    private AIActor gatlingGullActor;
    private AIActor gatlingGullPrefabToSpawn;
    private AIBulletBank gatlingGullBank;
    private string gatlingGullMatchedEntry, gatlingGullHarnessReason;
    private string gatlingGullBoundBigBulletKey, gatlingGullBoundChildKey;
    private int gatlingGullBankMatches, gatlingGullBankScanned, gatlingGullBankNoHealth;
    private bool gatlingGullRunning, gatlingGullMotion, gatlingGullValidated, gatlingGullPassed;
    private bool gatlingGullHarnessFailed;
    // An uncovered boundary is not a failure and not a pass: the scenario that would have exercised the
    // assertion never happened in this arena, so it is reported as unobserved instead of being silently
    // skipped or answered by a weaker substitute.
    private bool gatlingGullUncovered;
    private readonly List<string> gatlingGullUncoveredItems = new List<string>();
    private readonly List<string> gatlingGullUncoveredGroups = new List<string>();
    private readonly List<string> gatlingGullUnobserved = new List<string>();
    private int gatlingGullUnbound, gatlingGullDuplicates, gatlingGullRoundsRun;
    private float gatlingGullStarted, gatlingGullObservedSeconds;
    // The four separately-answered conclusion groups of the accepted observation shape plus this ticket's
    // own suppression control: a claim about existence is never answered by the picture, a claim about the
    // picture is never answered by existence, and the negative case is never answered by the positive one.
    private readonly Dictionary<string, List<Dictionary<string, object>>> gatlingGullGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> gatlingGullGroupOrder = new List<string>(new string[]
        { "objectExists", "screenVisible", "peersSync", "performance", "suppressionControl" });
    private readonly List<Dictionary<string, object>> gatlingGullRemoteRows =
        new List<Dictionary<string, object>>();
    private readonly List<uint> gatlingGullHostIds = new List<uint>();
    private readonly List<uint> gatlingGullHostParentIds = new List<uint>();
    private readonly List<uint> gatlingGullHostChildIds = new List<uint>();
    // The COMPLETE authority-side enemy-id set for this session: every id the product itself published out
    // of its own hostProjectileIds table at any sampled frame, not only this ticket's parent and ring. The
    // product assigns replicated enemy ids on the authority alone (src/EtgMultiplayerProjectiles.cs:614-631
    // RegisterHostProjectile, reached from the AIBulletBank creation hook, the AIShooter hook and the
    // per-tick rescan), so an id the client publishes that is absent from this set is an id the authority
    // never recorded -- which is the only form in which that claim can be asked. Judging it against
    // hostIds, a set of exactly this ticket's 1+32 ids per round, asked a whole-arena question of one
    // volley.
    private readonly List<uint> gatlingGullHostCreatedIds = new List<uint>();
    // The sweep opens with this session's observation and closes in the run's own finally, so it spans the
    // same interval in which the client accumulates its replica rows (ObserveGatlingGullReplicas samples on
    // this same per-frame cadence).
    private bool gatlingGullHostSweep;
    private int gatlingGullHostCreatedSweeps;
    private int gatlingGullRemoteReceived, gatlingGullRemoteMissingProjectile, gatlingGullRemoteMissingSprite;
    private int gatlingGullRemoteRendererDisabled, gatlingGullRemoteOnScreen, gatlingGullRemoteSampled;
    private int gatlingGullRemoteRowsDropped;
    private readonly List<uint> gatlingGullRemoteIdCapDroppedIds = new List<uint>();
    private int gatlingGullNonFiniteMeasurements;
    private int gatlingGullWindowFrames, gatlingGullWindowBulletFrames, gatlingGullWindowPeakBullets;
    private bool gatlingGullWindowCoveredVolley;
    private readonly List<Dictionary<string, object>> gatlingGullInFireCaptures =
        new List<Dictionary<string, object>>();
    private float gatlingGullNextCaptureAt;
    private bool gatlingGullSawRoomCameraCertificate, gatlingGullCaptureRequested;
    private int gatlingGullCameraFixtureFrames, gatlingGullCameraNativeFrames, gatlingGullCaptureFailed;
    private int gatlingGullHitUnbound, gatlingGullHitNotApplied, gatlingGullApplyDepth;
    private int gatlingGullHitReentrantCalls, gatlingGullHitUnlatched;
    // The paired suppression control's own counters. gatlingGullControlDepth is non-zero only while the
    // driver is invoking the original's own override directly, so a Fire call counted inside it can never
    // be confused with the engine's own destruction of the same bullet.
    private int gatlingGullControlDepth, gatlingGullControlFireCalls, gatlingGullControlChildren;
    private bool gatlingGullControlPerformed, gatlingGullControlRefused;
    private string gatlingGullControlReason;
    private int gatlingGullControlRound = -1, gatlingGullControlOrdinal = -1;
    private int gatlingGullControlEngineFireCalls = -1, gatlingGullControlEngineChildren = -1;
    private bool gatlingGullSawEngineRing;
    private int gatlingGullRingPhaseRounds, gatlingGullRingPhaseInRange;
    // The group every check recorded from here on belongs to, so the flat checks list and the separated
    // conclusion groups are the SAME assertions reported two ways.
    private string gatlingGullGroup = "objectExists";

    // The original's own private nested bullet class. `private class BigBullet : Bullet` is not nameable
    // from here, so its OnBulletDestruction override is resolved by reflection: the patch handler takes
    // `object __instance` and the direct control invokes this exact MethodInfo, so both paths run the
    // ORIGINAL's own code and never a re-implementation of its guard.
    private static readonly Type GatlingGullBigBulletType = GatlingGullResolveBigBulletType();
    private static readonly MethodInfo GatlingGullBigBulletDestruction = GatlingGullResolveBigBulletDestruction();

    private static Type GatlingGullResolveBigBulletType()
    {
        return typeof(GatlingGullBigShot1).GetNestedType("BigBullet", BindingFlags.NonPublic);
    }

    private static MethodInfo GatlingGullResolveBigBulletDestruction()
    {
        if (GatlingGullBigBulletType == null) return null;
        return GatlingGullBigBulletType.GetMethod("OnBulletDestruction",
            BindingFlags.Public | BindingFlags.Instance, null,
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }, null);
    }

    private void InstallGatlingGullDiagnostics(Harmony observation)
    {
        if (!GatlingGullMode) return;
        gatlingGullMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion",
            StringComparison.OrdinalIgnoreCase);
        // Bind each BulletScriptSource to the round it belongs to. BulletScriptSource.Initialize assigns
        // RootTransform before it calls Bullet.Initialize, so this read-only prefix sees the source
        // transform; the script's own Top() then runs on its first tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullBeforeInitialize"));
        // The children are fired from the parent's own OnBulletDestruction (a Bullet, not a Script), so
        // Fire copies no RootTransform onto them. This pair records the firing bullet so each child is
        // attached to the parent that really produced it instead of being guessed by proximity, and counts
        // that parent's real Fire calls -- the count the suppression control is paired against.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet",
                new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullBeforeTermination"));
        // The original's own suppression gate, read on the class's own override. This prefix runs BEFORE
        // the body, so the flag is recorded whether or not the guard lets the 32 children through, which is
        // what makes "the flag was true and the ring was suppressed" a visible fact rather than a silent
        // absence. The bullet class is a private nested type, so the MethodInfo is resolved by reflection
        // and the handler takes `object __instance`.
        if (GatlingGullBigBulletDestruction != null)
            observation.Patch(GatlingGullBigBulletDestruction,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullBeforeBigBulletDestruction"));
        // Installed in both measurements: the product removes a destroyed projectile from its id map, so a
        // Performance run that only read the id at termination could find nothing and publish 0.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullAfterTick"));
        // The collision flags only say a projectile was configured to be able to hit a player. This is
        // where the game's own damage really lands on one. The latch MUST be a prefix: HandleDamage calls
        // rigidbody.healthHaver.ApplyDamage and only returns afterwards, so a postfix would create the
        // latch after the very application it is meant to catch.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullBeforeHandleDamage"));
        // The damage boundary itself: a latch counts only once the player's own HealthHaver takes the call
        // the original makes.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "GatlingGullAfterApplyDamage"));
    }

    // True when the patched methods this ticket needs really resolved. A missing nested type or override
    // means the connection was never made, which is a harness fact and never a product verdict; it is
    // checked at the start of the run so it is published instead of silently producing an empty ring.
    private bool GatlingGullHooksResolved(out string problem)
    {
        problem = null;
        if (GatlingGullBigBulletType == null)
        {
            problem = "the original's own nested BigBullet class was not found on GatlingGullBigShot1";
            return false;
        }
        if (GatlingGullBigBulletDestruction == null)
        {
            problem = "the original's own OnBulletDestruction override was not found on BigBullet";
            return false;
        }
        return true;
    }

    public static void GatlingGullBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody,
        PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.gatlingGullRunning || __instance == null || player == null || rigidbody == null) return;
        // HandleDamage runs for EVERY projectile the game resolves while this entry is live, so the latch
        // has to be limited to this ticket's own bullets. Without it an unrelated projectile landing on a
        // player during the window becomes a pending hit with no replicated id, and RecordGatlingGullHit
        // then counts it as hitUnbound, which the wrapper rejects outright.
        GatlingGullBullet own;
        if (!p.gatlingGullBulletsByProjectile.TryGetValue(__instance, out own)) return;
        p.gatlingGullPendingHits.Add(new GatlingGullPendingHit {
            projectile = __instance,
            record = own,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth(),
            player = player
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage. The match is CALL-SCOPED, not "newest latch on this HealthHaver": ApplyDamage callbacks
    // can re-enter ApplyDamage on the same HealthHaver.
    public static void GatlingGullAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.gatlingGullRunning || __instance == null) return;
        if (p.gatlingGullApplyDepth > 0) { p.gatlingGullHitReentrantCalls++; return; }
        p.gatlingGullApplyDepth++;
        int match = -1;
        for (int i = p.gatlingGullPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.gatlingGullPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0)
        {
            p.gatlingGullApplyDepth--;
            p.gatlingGullHitUnlatched++;
            return;
        }
        GatlingGullPendingHit pending = p.gatlingGullPendingHits[match];
        p.gatlingGullPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.gatlingGullApplyDepth--;
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f)
            p.RecordGatlingGullHit(pending.record, pending.projectile, landed, damage);
        else
        {
            p.gatlingGullHitNotApplied++;
            p.RecordGatlingGullUnappliedHit(pending.record, pending.projectile, damage, landed, finite);
        }
    }

    // The world id of one of this ticket's own bullets at hit time. The live product map is asked first
    // because it is the authority, but the product publishes a projectile's id lazily, so a hit resolved
    // before the next publish tick reads 0 there; the record's own already-tracked id is then used. It is
    // NEVER fabricated: when neither the map nor the record knows an id the answer stays 0 and the caller
    // reports the hit as unbound.
    private uint GatlingGullHitWorldId(GatlingGullBullet record, Projectile projectile)
    {
        if (record != null) RefreshGatlingGullId(record);
        uint id = GatlingGullProjectileId(projectile);
        if (id != 0) return id;
        return record == null ? 0 : record.worldId;
    }

    private void RecordGatlingGullUnappliedHit(GatlingGullBullet record, Projectile projectile,
        float requestedDamage, float landed, bool finite)
    {
        uint id = GatlingGullHitWorldId(record, projectile);
        GatlingGullUnapplied unapplied = new GatlingGullUnapplied
        {
            worldId = id,
            kind = GatlingGullKindOfProjectile(projectile),
            peer = role,
            requestedDamage = requestedDamage,
            landed = finite ? landed : float.NaN,
            healthDeltaReadable = finite,
            tick = projectile != null && projectile.braveBulletScript != null
                && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
                : Time.frameCount
        };
        gatlingGullUnappliedHits.Add(unapplied);
        Log("GATLINGGULL-UNAPPLIED-HIT peer=" + role + " worldId=" + id + " kind=" + unapplied.kind
            + " tick=" + unapplied.tick + " requested=" + requestedDamage
            + " landed=" + (finite ? landed.ToString(CultureInfo.InvariantCulture) : "unreadable"));
    }

    private void RecordGatlingGullHit(GatlingGullBullet owner, Projectile projectile, float appliedDamage,
        float requestedDamage)
    {
        uint id = GatlingGullHitWorldId(owner, projectile);
        if (id == 0) { gatlingGullHitUnbound++; return; }
        string kind = GatlingGullKindOfProjectile(projectile);
        int round = gatlingGullRounds.Count == 0 ? -1 : gatlingGullRounds[gatlingGullRounds.Count - 1].round;
        GatlingGullHit hit = null;
        foreach (GatlingGullHit candidate in gatlingGullHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new GatlingGullHit {
                worldId = id,
                kind = kind,
                peer = role,
                damage = appliedDamage,
                requestedDamage = requestedDamage,
                configuredDamage = GatlingGullProjectileDamage(projectile),
                round = round
            };
            gatlingGullHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        if (hit.tick <= 0) hit.tick = role == "A" && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
            : Time.frameCount;
    }

    // Which of this ticket's two classes a projectile belongs to, answered from this peer's own records
    // where it has them. A projectile that is neither a recorded parent nor a recorded child is reported
    // as unattributed rather than guessed at.
    private string GatlingGullKindOfProjectile(Projectile projectile)
    {
        if (projectile != null && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null)
        {
            GatlingGullBullet record;
            if (gatlingGullBullets.TryGetValue(projectile.braveBulletScript.bullet, out record) && record != null)
                return record.isParent ? "parent" : "child";
        }
        uint id = GatlingGullProjectileId(projectile);
        if (id != 0)
        {
            foreach (GatlingGullRound round in gatlingGullRounds)
            {
                foreach (GatlingGullBullet record in round.parents)
                {
                    if (record.worldId == id) return "parent";
                    foreach (GatlingGullBullet child in record.children)
                        if (child.worldId == id) return "child";
                }
            }
        }
        return "unattributed";
    }

    private static float GatlingGullProjectileDamage(Projectile projectile)
    {
        if (projectile == null || projectile.baseData == null) return 0f;
        return projectile.baseData.damage;
    }

    public static void GatlingGullBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.gatlingGullRunning || p.gatlingGullInitializing == null
            || p.gatlingGullPendingRound == null) return;
        if (__instance.GetType() != typeof(GatlingGullBigShot1)) return;
        p.gatlingGullSources[p.gatlingGullInitializing.transform] = p.gatlingGullPendingRound;
        p.gatlingGullPendingRound = null;
    }

    public static void GatlingGullBeforeFire(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null) return;
        p.gatlingGullFiringParent = __instance;
        // The parent's own ring is counted here, at the real Fire call the original makes inside its own
        // OnBulletDestruction -- never inferred from the number of children that happen to exist. The
        // counter is left alone while the paired control is running, so the engine's own 32 and the
        // control's own result stay separate facts.
        if (__instance == null || __instance.GetType() == typeof(GatlingGullBigShot1)) return;
        GatlingGullBullet record;
        if (p.gatlingGullBullets.TryGetValue(__instance, out record) && record != null)
        {
            if (p.gatlingGullControlDepth == 0) record.fireCalls++;
            else p.gatlingGullControlFireCalls++;
        }
    }

    public static void GatlingGullAfterFire()
    {
        if (instance != null) instance.gatlingGullFiringParent = null;
    }

    public static void GatlingGullBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordGatlingGullTermination(deadBullet, "script_vanish");
    }

    public static void GatlingGullBeforeTermination(BulletScriptBehavior __instance,
        Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordGatlingGullTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    // The original's own gate, read where the original reads it. The prefix runs BEFORE the body, so the
    // flag is recorded whether or not the guard lets the ring through. The parameter is injected BY NAME
    // from the original override, so the name must match the original's own spelling.
    public static void GatlingGullBeforeBigBulletDestruction(object __instance, bool preventSpawningProjectiles)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.gatlingGullRunning) return;
        // The paired suppression control invokes this SAME override directly with the flag true on a real
        // bullet the engine already destroyed with the flag false. That second call is this driver's own
        // probe, not an engine-supplied suppression, so it must not overwrite the flag the engine's own
        // destruction really carried: recording it made a successful control flip the control parent's
        // preventSpawnsSeen from 0 to 1 and then fail the very `== 0` assertion below that the parent had
        // already passed. The depth guard keeps the ENGINE-observed flag separate from the probe's, so the
        // `== 0` check still catches a real engine-supplied suppression.
        if (p.gatlingGullControlDepth != 0) return;
        Bullet bullet = __instance as Bullet;
        if (bullet == null) return;
        GatlingGullBullet record;
        if (!p.gatlingGullBullets.TryGetValue(bullet, out record) || record == null) return;
        record.preventSpawnsSeen = preventSpawningProjectiles ? 1 : 0;
    }

    private void RecordGatlingGullTermination(Bullet bullet, string reason)
    {
        GatlingGullBullet record;
        if (!gatlingGullRunning || bullet == null || !gatlingGullBullets.TryGetValue(bullet, out record)) return;
        RefreshGatlingGullId(record);
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the script_vanish marker
        // and a genuine range expiry both arrive here as DieInAir. Only the native DestroyType can tell a
        // collapse in the air apart from a collision, so it is recorded on its own and always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            record.nativeTermination = reason.Substring("native_termination:".Length);
            record.termination = reason;
        }
        if (record.endTick < 0)
        {
            record.endTick = bullet.Tick;
            record.endFrame = Time.frameCount;
            if (record.termination == null) record.termination = reason;
        }
    }

    // Which of the two classes a live bullet belongs to, read from the bullet's own runtime type -- the
    // class the original itself instantiates -- and never from a name in the source text.
    private static bool GatlingGullIsParent(Bullet bullet)
    {
        return bullet != null && GatlingGullBigBulletType != null && bullet.GetType() == GatlingGullBigBulletType;
    }

    private void OnGatlingGullSpawned(Bullet bullet, Projectile projectile)
    {
        if (!gatlingGullRunning || bullet == null || projectile == null) return;
        if (gatlingGullBullets.ContainsKey(bullet)) { gatlingGullDuplicates++; return; }
        if (GatlingGullIsParent(bullet)) RecordGatlingGullParent(bullet, projectile);
        else RecordGatlingGullChild(bullet, projectile);
    }

    private static string GatlingGullBankKeyOf(Bullet bullet)
    {
        if (bullet == null || string.IsNullOrEmpty(bullet.BankName)) return GatlingGullChildBankKey;
        return bullet.BankName;
    }

    private string GatlingGullResolvedPrefab(Bullet bullet)
    {
        if (gatlingGullBank == null || bullet == null) return null;
        AIBulletBank.Entry entry = gatlingGullBank.GetBullet(bullet.BankName);
        return entry == null || entry.BulletObject == null ? null : entry.BulletObject.name;
    }

    private static string GatlingGullComponents(Projectile projectile)
    {
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        return String.Join(";", components.ToArray());
    }

    // The single aimed parent the original's own Top() fires. Its aim is the original's own expression
    // ((bank.PlayerPosition() - bullet.Position).ToAngle() with a zero-degree offset), and it is scored
    // here, in the same call the Fire assigned it, so the player's position is the one the original read.
    private void RecordGatlingGullParent(Bullet bullet, Projectile projectile)
    {
        GatlingGullRound round = null;
        if (bullet.RootTransform != null) gatlingGullSources.TryGetValue(bullet.RootTransform, out round);
        if (round == null) { gatlingGullUnbound++; return; }
        GatlingGullBullet record = new GatlingGullBullet
        {
            bullet = bullet,
            projectile = projectile,
            isParent = true,
            ordinal = round.parents.Count,
            ringOrdinal = -1,
            bankKey = GatlingGullBankKeyOf(bullet),
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            spawnTick = bullet.Tick,
            spawnFrame = Time.frameCount,
            prefab = GatlingGullResolvedPrefab(bullet),
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null
                ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = GatlingGullComponents(projectile),
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled,
            aimError = GatlingGullAimError(bullet)
        };
        round.parents.Add(record);
        round.parentsDeployed = round.parents.Count >= GatlingGullParentsPerRound;
        gatlingGullBullets.Add(bullet, record);
        gatlingGullBulletsByProjectile[projectile] = record;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (gatlingGullRunning && record.endTick < 0)
            {
                record.endTick = bullet.Tick;
                record.endFrame = Time.frameCount;
            }
        };
        Log("GATLINGGULL parent round=" + round.round + " ordinal=" + record.ordinal
            + " bank=" + record.bankKey + " type=" + bullet.GetType().FullName + " prefab=" + record.prefab
            + " size=" + record.width + "x" + record.height + " damage=" + record.damage
            + " direction=" + record.direction + " aimError=" + record.aimError + " speed=" + record.speed
            + " player=" + record.hitsPlayer + " tiles=" + record.hitsTiles);
    }

    // A child of the parent's own ring. The original passes only a Direction and a Speed (no Offset), so
    // the child spawns exactly at its parent's script position while the parent's projectile is
    // rigidbody-driven; the two are recorded separately and their agreement is asserted rather than
    // assumed. The child gets its own full record, its own OnDestruction hook and its own per-tick samples,
    // because the ticket's condition is the ring's own geometry and centres.
    private void RecordGatlingGullChild(Bullet bullet, Projectile projectile)
    {
        GatlingGullBullet parent;
        if (gatlingGullFiringParent == null
            || !gatlingGullBullets.TryGetValue(gatlingGullFiringParent, out parent) || parent == null)
        { gatlingGullUnbound++; return; }
        if (!parent.isParent) { gatlingGullUnbound++; return; }
        GatlingGullBullet child = new GatlingGullBullet
        {
            bullet = bullet,
            projectile = projectile,
            isParent = false,
            ordinal = parent.children.Count,
            ringOrdinal = parent.children.Count,
            bankKey = GatlingGullBankKeyOf(bullet),
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            // The child's OWN tick clock starts at 0 for it; its parent's clock is published separately as
            // parentTick/parentFrame, which is the clock the ticket's continuity claim is made on.
            spawnTick = bullet.Tick,
            spawnFrame = Time.frameCount,
            parentTick = parent.bullet.Tick,
            parentFrame = Time.frameCount,
            // True only when the parent's own destruction event was already recorded: a child of a
            // still-live parent would be a timer-derived ring, which is what this ticket rules out.
            parentEndedFirst = parent.endTick >= 0,
            damage = projectile.baseData.damage,
            prefab = GatlingGullResolvedPrefab(bullet),
            sprite = projectile.sprite == null ? null : projectile.sprite.name,
            spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId,
            material = projectile.sprite == null || projectile.sprite.renderer == null
                || projectile.sprite.renderer.sharedMaterial == null
                ? null : projectile.sprite.renderer.sharedMaterial.name,
            width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x,
            height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y,
            components = GatlingGullComponents(projectile),
            hitsPlayer = projectile.collidesWithPlayer,
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
                && projectile.sprite.renderer.enabled,
            parentProjectilePositionReadable = parent.projectile != null,
            parentProjectilePosition = parent.projectile == null
                ? Vector2.zero : parent.projectile.transform.position.XY()
        };
        parent.children.Add(child);
        gatlingGullBullets.Add(bullet, child);
        gatlingGullBulletsByProjectile[projectile] = child;
        // The phase is read the moment the ring's own first child really exists, not at the end of the
        // round: the per-tick mirror is evaluated on every later tick and would have nothing to compare
        // against if the phase only became readable after the flight.
        if (child.ringOrdinal == 0) GatlingGullReadRingPhase(GatlingGullRoundOfParent(parent), child);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (gatlingGullRunning && child.endTick < 0)
            {
                child.endTick = bullet.Tick;
                child.endFrame = Time.frameCount;
            }
        };
        RefreshGatlingGullId(child);
        if (gatlingGullControlDepth > 0) gatlingGullControlChildren++;
        Log("GATLINGGULL child parent=" + parent.ordinal + " ring=" + child.ringOrdinal
            + " tick=" + child.spawnTick + " frame=" + child.spawnFrame
            + " parentTick=" + child.parentTick + " parentEndedFirst=" + child.parentEndedFirst
            + " direction=" + child.direction + " speed=" + child.speed + " bank=" + child.bankKey
            + " prefab=" + child.prefab + " origin=" + child.origin.x + "," + child.origin.y);
    }

    // Read-only reimplementation of the aim direction the original would have used, only for scoring.
    private float GatlingGullAimError(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        float want = (bullet.BulletManager.PlayerPosition() - bullet.Position).ToAngle();
        return Mathf.DeltaAngle(bullet.Direction, want);
    }

    public static void GatlingGullAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        GatlingGullBullet record;
        if (p == null || !p.gatlingGullRunning
            || !p.gatlingGullBullets.TryGetValue(__instance, out record) || record == null
            || __instance.Destroyed) return;
        p.RefreshGatlingGullId(record);
        // Motion rows are produced by the Motion axis alone, so the sampling below is gated on it; the id
        // read-back above is not, because the product removes a destroyed projectile from its map and a
        // Performance run still needs the authority's own id.
        if (!p.gatlingGullMotion) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= record.sampledTicks) return;
        GatlingGullSample sample = new GatlingGullSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed
        };
        sample.aimError = p.GatlingGullAimError(__instance);
        if (!record.isParent)
        {
            sample.predictedDirection = p.GatlingGullPredictedDirection(record);
            sample.mirrorMatched = !float.IsNaN(sample.predictedDirection)
                && Math.Abs(sample.direction - sample.predictedDirection) < .01f;
        }
        record.motion.Add(sample);
        record.samples++;
        record.sampledTicks = tick;
        p.RefreshGatlingGullId(record);
    }

    private GatlingGullBullet GatlingGullParentOf(GatlingGullBullet child)
    {
        foreach (GatlingGullRound round in gatlingGullRounds)
            foreach (GatlingGullBullet parent in round.parents)
                foreach (GatlingGullBullet candidate in parent.children)
                    if (ReferenceEquals(candidate, child)) return parent;
        return null;
    }

    private GatlingGullRound GatlingGullRoundOf(GatlingGullBullet parent)
    {
        foreach (GatlingGullRound round in gatlingGullRounds)
            foreach (GatlingGullBullet candidate in round.parents)
                if (ReferenceEquals(candidate, parent)) return round;
        return null;
    }

    // The original's own ring expression, mirrored: Fire(new Direction(phase + 11.25f * i)) for i = the
    // child's own Fire ordinal, with the phase MEASURED off that round's own ring. Nothing here is fitted
    // to the samples it is compared against.
    private float GatlingGullPredictedDirection(GatlingGullBullet child)
    {
        GatlingGullBullet parent = GatlingGullParentOf(child);
        if (parent == null) return float.NaN;
        GatlingGullRound round = GatlingGullRoundOf(parent);
        if (round == null || !round.ringPhaseReadable) return float.NaN;
        return round.ringPhase + GatlingGullRingStep * (float)child.ringOrdinal;
    }

    private void RefreshGatlingGullId(GatlingGullBullet record)
    {
        if (record.worldId != 0 || record.projectile == null) return;
        record.worldId = GatlingGullProjectileId(record.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns hostProjectileIds and
    // the client owns remoteProjectileIds. Reading the authority map on the client resolves nothing, so the
    // correct map is selected by role instead of hardcoding the authority's.
    private uint GatlingGullProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    // One frame of the authority's complete enemy-id set. hostProjectileIds is the product's own published
    // table: RegisterHostProjectile writes the freshly assigned id there and broadcasts the record in the
    // same call, and the entry is removed when the projectile ends, so the union over the sampled frames is
    // every id this authority really published during the session. A single read at the end of the run
    // would answer only what was still alive and would drop every id the ring outlived, which is why the
    // sweep is per frame. Nothing is invented here: an id enters the set only because the product itself put
    // it in its table.
    private void SweepGatlingGullHostIds()
    {
        IDictionary<Projectile, uint> published = Field<IDictionary<Projectile, uint>>("hostProjectileIds");
        if (published == null) return;
        gatlingGullHostCreatedSweeps++;
        foreach (KeyValuePair<Projectile, uint> entry in published)
        {
            if (entry.Value == 0) continue;
            if (!gatlingGullHostCreatedIds.Contains(entry.Value)) gatlingGullHostCreatedIds.Add(entry.Value);
        }
    }

    private void GatlingGullCheck(bool passed, string name)
    {
        gatlingGullChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!gatlingGullGroups.TryGetValue(gatlingGullGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            gatlingGullGroups.Add(gatlingGullGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("GATLINGGULL-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and never
    // folded into the pass/fail checks.
    private void GatlingGullHarnessFailure(string reason)
    {
        gatlingGullHarnessFailed = true;
        if (gatlingGullHarnessReason == null) gatlingGullHarnessReason = reason;
        Log("GATLINGGULL-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is recorded by name and tied to the group whose required condition it was: the
    // ticket demands this behaviour, the arena did not produce it, so that group's verdict is false and the
    // run cannot read as a pass. It is still not a HARNESS failure.
    private void GatlingGullUncovered(string name, string why)
    {
        gatlingGullUncovered = true;
        gatlingGullUncoveredItems.Add(name + " -- " + why);
        gatlingGullUncoveredGroups.Add(gatlingGullGroup + ": " + name);
        Log("GATLINGGULL-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger than an uncovered one: an observation this harness was REQUIRED to
    // take was not taken. It is named with the group that needed it, it is published, and it makes the
    // verdict false.
    private void GatlingGullUnobserved(string group, string name, string why)
    {
        gatlingGullUnobserved.Add(group + ": " + name + " -- " + why);
        Log("GATLINGGULL-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void GatlingGullGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!gatlingGullGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            gatlingGullGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        gatlingGullChecks.Add(new Dictionary<string, object>
            { { "name", group + ": " + name }, { "passed", passed } });
        Log("GATLINGGULL-GROUP-" + group + " " + passed + " " + name);
    }

    // A measurement that is not finite cannot answer a comparison one way or the other. It is counted and
    // named rather than being coerced into a failed product check by float arithmetic.
    private bool GatlingGullFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        gatlingGullNonFiniteMeasurements++;
        return false;
    }

    private Camera GatlingGullCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool GatlingGullOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private static void GatlingGullCameraGeometry(Camera camera, out float size, out float aspect,
        out Vector3 position)
    {
        size = camera == null ? 0f : camera.orthographicSize;
        aspect = camera == null ? 0f : camera.aspect;
        position = camera == null ? Vector3.zero : camera.transform.position;
    }

    // The per-frame sampler, called from the probe's own LateUpdate dispatch while this driver runs. It
    // takes the real on-screen evidence for every live local bullet and every replica the client really
    // received, and it counts how much of the measured window had bullets.
    private void ObserveGatlingGullFrame()
    {
        // The authority's complete id set is swept before the running guard: it is the set the client's own
        // id list is judged against, so it has to open with the session rather than with the measured
        // window -- a bullet still in flight out of the idle baseline is a bullet the authority really
        // created, and leaving it out would report it as an id the authority never recorded.
        if (gatlingGullHostSweep) SweepGatlingGullHostIds();
        if (!gatlingGullRunning) return;
        // The idle baseline (phase 1) and the post-round tail (phase 3) are deliberately not part of the
        // measured window; only the live-volley phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            gatlingGullWindowFrames++;
            gatlingGullWindowPeakBullets = Math.Max(gatlingGullWindowPeakBullets, alive);
            if (alive > 0) gatlingGullWindowBulletFrames++;
        }
        // The whole-room camera fixture's own ownership state, read from the fixture rather than assumed
        // from the launch argument.
        if (roomCameraEnabled)
        {
            gatlingGullSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied)
                gatlingGullCameraFixtureFrames++;
            else gatlingGullCameraNativeFrames++;
        }
        Camera camera = GatlingGullCamera();
        float size, aspect;
        Vector3 position;
        GatlingGullCameraGeometry(camera, out size, out aspect, out position);
        foreach (GatlingGullBullet record in gatlingGullBullets.Values)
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
            bool onScreen = GatlingGullOnScreen(camera, record.projectile.transform.position);
            if (onScreen)
            {
                record.onScreenSamples++;
                if (record.firstOnScreenTick < 0)
                    record.firstOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
                record.lastOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
            }
        }
        if (role == "B") ObserveGatlingGullReplicas(camera);
    }

    // Role B's real, by-id validation of the replicas it actually received. A replica whose Projectile is
    // not created yet (or already destroyed) is a genuine "not observed" state and is recorded as such,
    // never counted as a pass.
    private void ObserveGatlingGullReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in gatlingGullRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    // The id cap is a driver budget, not a property of the product, so hitting it is
                    // recorded as a distinct truncation and answered by the peersSync verdict below. It must
                    // never be a silent skip: a truncated list read as complete is exactly how a fabricated
                    // "the client never received host id(s)" gap is manufactured.
                    if (gatlingGullRemoteRows.Count >= GatlingGullRemoteMaximumIds)
                    {
                        gatlingGullRemoteRowsDropped++;
                        if (!gatlingGullRemoteIdCapDroppedIds.Contains(id))
                            gatlingGullRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    gatlingGullRemoteRows.Add(row);
                    gatlingGullRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions =
                    (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    gatlingGullRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    gatlingGullRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) gatlingGullRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                gatlingGullRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                if (positions.Count < GatlingGullRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", GatlingGullOnScreen(camera, world)));
                else gatlingGullRemoteRowsDropped++;
                if (GatlingGullOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    gatlingGullRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("GATLINGGULL replica observation error=" + error); }
    }

    // The in-fire capture is gated on the world really holding a projectile at the request frame, so a
    // burst can never photograph an empty arena.
    private bool GatlingGullCaptureDue()
    {
        if (!gatlingGullRunning || gatlingGullInFireCaptures.Count >= GatlingGullInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < gatlingGullNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureGatlingGullInFire(string volleyTag)
    {
        if (!gatlingGullRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = GatlingGullAliveIds();
        string name = "gatlinggull-fire-" + role + "-" + volleyTag + "-"
            + (gatlingGullInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        // The spacing is re-armed at the request, so a slow capture cannot tighten the burst.
        gatlingGullNextCaptureAt = Time.realtimeSinceStartup + GatlingGullInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { gatlingGullCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            // The sidecar metadata belongs to the request, not to the asynchronous PNG: the picture may be
            // taken on a later frame, and this row never claims otherwise.
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        gatlingGullInFireCaptures.Add(row);
        gatlingGullCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error)
        {
            Log("GATLINGGULL capture error=" + error);
            gatlingGullCaptureFailed++;
            yield break;
        }
        Log("GATLINGGULL-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = GatlingGullFileHash(path); }
            catch (Exception) { }
        }
        else gatlingGullCaptureFailed++;
        Log("GATLINGGULL-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string GatlingGullFileHash(string path)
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

    private List<uint> GatlingGullAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (GatlingGullBullet record in gatlingGullBullets.Values)
                if (record.worldId != 0 && record.endTick < 0 && !ids.Contains(record.worldId))
                    ids.Add(record.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in gatlingGullRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // Bank discovery: GatlingGullBigShot1 has zero referencers in decompiled/, so the only honest way to
    // find the actor that carries it is to ask the live database for a prefab whose real bank exposes the
    // "bigBullet" key the original's own constructor passes to base(...) with a non-null BulletObject. No
    // GUID is guessed. The children are fired with an empty bank name, which the engine resolves to
    // "default" (decompiled/AIBulletBank.cs:618), so the same prefab must also resolve that key --
    // otherwise the ring would be created through a bank the ticket never named.
    private bool DiscoverGatlingGullBank(out string problem)
    {
        problem = null;
        gatlingGullBankScan.Clear();
        gatlingGullPrefabToSpawn = null;
        gatlingGullBoundBigBulletKey = null;
        gatlingGullBoundChildKey = null;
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
            // The original's own Top() dereferences the bank without a null check before it fires
            // anything, so a prefab without a health haver would only produce an NRE far from its cause.
            if (prefab.healthHaver == null) { gatlingGullBankNoHealth++; continue; }
            if (!GatlingGullHasBankKey(prefab.bulletBank, GatlingGullBigBulletKey)) continue;
            AIBulletBank.Entry child = prefab.bulletBank.GetBullet(null);
            if (child == null || child.BulletObject == null) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        gatlingGullBankScanned = scanned;
        gatlingGullBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes the bank key " + GatlingGullBigBulletKey
                + " with a health haver and a resolvable child entry.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor. Several vanilla
        // scripts do use the same "bigBullet" key, so more than one hit is the expected shape here.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            gatlingGullBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        gatlingGullMatchedEntry = candidates[0].Key;
        gatlingGullPrefabToSpawn = candidates[0].Value;
        gatlingGullBoundBigBulletKey =
            GatlingGullBoundKeyName(candidates[0].Value.bulletBank, GatlingGullBigBulletKey);
        gatlingGullBoundChildKey = GatlingGullBoundChildKeyName(candidates[0].Value.bulletBank);
        return true;
    }

    private static bool GatlingGullHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // The entry's own spelling, published so the key the game really bound is a recorded fact rather than
    // the string this driver searched for.
    private static string GatlingGullBoundKeyName(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return null;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && String.Equals(entry.Name, key, StringComparison.OrdinalIgnoreCase)
                && entry.BulletObject != null) return entry.Name;
        return null;
    }

    private static string GatlingGullBoundChildKeyName(AIBulletBank bank)
    {
        AIBulletBank.Entry entry = bank == null ? null : bank.GetBullet(null);
        return entry == null ? null : entry.Name;
    }

    // One round = one complete root execution plus the ring its own parent really produces. The seed is
    // fixed before BulletScriptSource.Initialize; the root is never cropped or re-weighted, and the ring is
    // never reduced to buy a cheaper run.
    private IEnumerator GatlingGullFireRound(int round, int seed)
    {
        GatlingGullRound run = new GatlingGullRound { round = round, seed = seed };
        gatlingGullRounds.Add(run);
        GameObject obj = new GameObject("etgm-gatlinggull-source-" + round);
        gatlingGullSourceObjects.Add(obj);
        obj.transform.position = gatlingGullActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = gatlingGullBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(GatlingGullBigShot1).AssemblyQualifiedName
        };
        gatlingGullInitializing = source;
        gatlingGullPendingRound = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { gatlingGullInitializing = null; gatlingGullPendingRound = null; }
        float until = Time.realtimeSinceStartup + GatlingGullRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool complete = run.parents.Count >= GatlingGullParentsPerRound;
            bool ended = true;
            foreach (GatlingGullBullet parent in run.parents)
            {
                if (parent.endTick < 0) ended = false;
                foreach (GatlingGullBullet child in parent.children) if (child.endTick < 0) ended = false;
            }
            if (complete && ended) break;
            // The in-fire capture burst is taken from inside the round, while the bullets are really alive:
            // a burst taken after the round would land on an empty arena.
            if (GatlingGullCaptureDue())
            {
                yield return StartCoroutine(CaptureGatlingGullInFire("round"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            yield return null;
        }
        // Latches still open at the end of a round entered HandleDamage but never reached ApplyDamage at
        // all (an early return before the call). Counted with the other rejections, never dropped.
        gatlingGullHitNotApplied += gatlingGullPendingHits.Count;
        gatlingGullPendingHits.Clear();
        gatlingGullRoundsRun = round + 1;
        Log("GATLINGGULL round=" + round + " seed=" + seed + " parents=" + run.parents.Count
            + " children=" + GatlingGullChildCount(run)
            + " ringPhase=" + (run.ringPhaseReadable
                ? run.ringPhase.ToString("F5", CultureInfo.InvariantCulture) : "unreadable"));
    }

    private static int GatlingGullChildCount(GatlingGullRound run)
    {
        int count = 0;
        foreach (GatlingGullBullet parent in run.parents) count += parent.children.Count;
        return count;
    }

    private GatlingGullRound GatlingGullRoundOfParent(GatlingGullBullet parent)
    {
        if (parent == null) return null;
        GatlingGullRound round = GatlingGullRoundOf(parent);
        if (round != null) return round;
        // The parent's own record is added to its round's list when it spawns, so this only fails for a
        // parent that never belonged to a round at all; that is a harness fact rather than a silent skip.
        gatlingGullUnbound++;
        return null;
    }

    // The ring's phase is the original's own RandomAngle() draw, read off the ring's own fire-order-first
    // child: the original's loop is Fire(new Direction(num + 11.25f * i)) for i = 0..31 and the bank's
    // spawn callback is synchronous inside that Fire, so child 0's own Direction IS num. It is measured
    // and published, never asserted against a fabricated value; only its own range ([0, 360), the range
    // Random.Range(0, 360) promises) is a property the original guarantees.
    private void GatlingGullReadRingPhase(GatlingGullRound run, GatlingGullBullet first)
    {
        if (run == null || first == null || run.ringPhaseReadable) return;
        run.ringPhase = first.direction;
        run.ringPhaseReadable = true;
        gatlingGullRingPhaseRounds++;
        if (run.ringPhase >= 0f && run.ringPhase < 360f) gatlingGullRingPhaseInRange++;
    }

    // The paired suppression control the ticket asks for, run on ONE real parent the original really
    // produced and which the engine really destroyed: the engine's own destruction of that parent ran the
    // original's override with preventSpawningProjectiles false (32 real Fire calls, recorded), and this
    // then invokes the SAME original override on the SAME real bullet with the flag true. The flag is the
    // only difference, and both halves are counted from the real Fire calls, so the negative observation
    // cannot be answered by the positive one. How the true half was produced is published, so the pair is
    // never read as two engine events.
    private void RunGatlingGullSuppressionControl()
    {
        gatlingGullControlPerformed = false;
        GatlingGullBullet target = null;
        int round = -1;
        foreach (GatlingGullRound run in gatlingGullRounds)
        {
            foreach (GatlingGullBullet parent in run.parents)
            {
                if (parent.children.Count > 0 && parent.preventSpawnsSeen == 0)
                {
                    target = parent;
                    round = run.round;
                    break;
                }
            }
            if (target != null) break;
        }
        if (target == null)
        {
            gatlingGullControlRefused = true;
            gatlingGullControlReason = "no parent both reached the engine's own destruction with the flag "
                + "false and produced a ring, so there is no real bullet to pair the negative case against";
            return;
        }
        int engineFires = target.fireCalls;
        int engineChildren = target.children.Count;
        gatlingGullControlDepth = 1;
        gatlingGullControlFireCalls = 0;
        gatlingGullControlChildren = 0;
        try
        {
            // The original's own override, invoked directly with the flag the ticket names. The method is
            // the class's own override resolved from the private nested type, never a reimplementation of
            // its guard, and the Fire prefix counts whatever it really does.
            GatlingGullBigBulletDestruction.Invoke(target.bullet,
                new object[] { Bullet.DestroyType.DieInAir, null, true });
        }
        catch (Exception error)
        {
            gatlingGullControlDepth = 0;
            gatlingGullControlRefused = true;
            gatlingGullControlReason = "the original's own override could not be invoked: " + error;
            return;
        }
        gatlingGullControlDepth = 0;
        target.controlUsed = true;
        target.controlFlagTrueFireCalls = gatlingGullControlFireCalls;
        target.controlFlagTrueChildren = gatlingGullControlChildren;
        gatlingGullControlEngineFireCalls = engineFires;
        gatlingGullControlEngineChildren = engineChildren;
        gatlingGullControlRound = round;
        gatlingGullControlOrdinal = target.ordinal;
        gatlingGullControlPerformed = true;
        Log("GATLINGGULL-CONTROL round=" + round + " ordinal=" + target.ordinal
            + " engineFlagFalseFires=" + engineFires + " engineFlagFalseChildren=" + engineChildren
            + " directFlagTrueFires=" + gatlingGullControlFireCalls
            + " directFlagTrueChildren=" + gatlingGullControlChildren);
    }

    private IEnumerator GatlingGullChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the gatling gull entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = 57;
            gatlingGullMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion",
                StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "gatling gull fixture arena is not established");
                yield break;
            }
            instanceArenaEntrance = ProjectileInstanceArena.IsGeneratedEntrance(room);
            instanceArenaIdentity = ProjectileInstanceArena.DescribePrototype(ProjectileInstanceArena.Prototype);
            instanceArenaLayoutHash = Convert.ToUInt32(Call("LocalLayoutHash"))
                .ToString("X8", CultureInfo.InvariantCulture);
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
            // The staging puts the shooter, the player and the parent's whole flight between them inside the
            // arena -- and therefore inside the whole-room camera fixture's view. The shooter is placed so
            // the parent's aim line crosses the room rather than leaving it immediately, and the ring is
            // fired from wherever that parent really dies.
            Vector2 shooterPoint = center + new Vector2(4f, 6f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? -6f : -5f, -6f);
            player.WarpToPoint(playerPoint, false, true);
            if (!GatlingGullHooksResolved(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem);
                WriteGatlingGullEvidence();
                yield break;
            }
            if (!DiscoverGatlingGullBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + gatlingGullBankScanned);
                WriteGatlingGullEvidence();
                yield break;
            }
            if (role == "A")
            {
                gatlingGullActor = AIActor.Spawn(gatlingGullPrefabToSpawn, shooterPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (gatlingGullActor == null || gatlingGullActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched gatling gull actor/bank could not be spawned");
                    WriteGatlingGullEvidence();
                    yield break;
                }
                if (gatlingGullActor.behaviorSpeculator != null) gatlingGullActor.behaviorSpeculator.enabled = false;
                if (gatlingGullActor.aiShooter != null) gatlingGullActor.aiShooter.enabled = false;
                gatlingGullActor.State = AIActor.ActorState.Normal;
                gatlingGullActor.IsGone = false;
                // The original script asks the bank for the player position, so the actor must really have
                // the live player as its target -- otherwise the aim direction is meaningless.
                gatlingGullActor.PlayerTarget = player;
                if (gatlingGullActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS",
                        "the spawned actor did not accept the live player as its target");
                    WriteGatlingGullEvidence();
                    yield break;
                }
                gatlingGullBank = gatlingGullActor.bulletBank;
                gatlingGullBank.OnBulletSpawned += OnGatlingGullSpawned;
                yield return Wait("GatlingGull native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == gatlingGullActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("gatlinggull-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            // The authority's complete id set and the client's replica rows are collected over the same
            // span: this line opens the session on both peers, so the sweep starts here and not at the
            // measured window.
            gatlingGullHostSweep = role == "A";
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("gatlinggull-idle");
            BeginProjectileCasePhase(2);
            gatlingGullRunning = true;
            gatlingGullStarted = Time.realtimeSinceStartup;
            // The measured window opens BEFORE the first round fires and stays open while rounds keep
            // coming: the window is what must contain the bullets, not the other way round.
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("gatlinggull-observers-ready");
            int roundsKept = 0, seedRound = 0;
            if (role == "A")
            {
                // Motion keeps one complete round; Performance runs the requested number of overlapping
                // rounds. Both are complete original root executions -- nothing is cropped to buy a stress
                // gain, and the ring is never reduced to make the run cheaper.
                int wanted = gatlingGullMotion ? 1 : Math.Max(1, requestedGroups);
                // The peer-identical window bounds the load on BOTH sides, so this loop is bounded by the
                // same `until` the client waits on. Fewer complete rounds than requested is then reported
                // as a harness shortfall below, never silently absorbed.
                while (roundsKept < wanted && seedRound < GatlingGullMaxRounds
                    && Time.realtimeSinceStartup < until)
                {
                    yield return StartCoroutine(GatlingGullFireRound(seedRound, 1000033 + seedRound * 7919));
                    GatlingGullRound run = gatlingGullRounds[gatlingGullRounds.Count - 1];
                    if (run.parents.Count >= GatlingGullParentsPerRound) roundsKept++;
                    seedRound++;
                    if (Time.realtimeSinceStartup < until && (roundsKept < wanted || gatlingGullMotion))
                        yield return new WaitForSeconds(1f);
                }
                // Fewer complete rounds than requested is a harness shortfall, not a weaker product result:
                // forcing the count later would let a run that asked for N pass on 1.
                if (roundsKept < wanted)
                    GatlingGullHarnessFailure("only " + roundsKept + " of " + wanted
                        + " requested complete rounds fired their own parent within the measured window and "
                        + seedRound + " seeds; the seeds and spawns are in the evidence");
            }
            while (Time.realtimeSinceStartup < until)
            {
                if (GatlingGullCaptureDue())
                {
                    yield return StartCoroutine(CaptureGatlingGullInFire("tail"));
                    continue;
                }
                // A round is a blocking coroutine: starting one near the deadline would push the volley past
                // the window both peers measure, so a re-fire only starts when a whole round still fits
                // before `until`.
                if (role == "A" && gatlingGullMotion
                    && (projectileCaseMap == null ? 0 : projectileCaseMap.Count) == 0
                    && seedRound < GatlingGullMaxRounds
                    && Time.realtimeSinceStartup + GatlingGullRoundSeconds < until)
                {
                    yield return StartCoroutine(GatlingGullFireRound(seedRound, 1000033 + seedRound * 7919));
                    GatlingGullRound more = gatlingGullRounds[gatlingGullRounds.Count - 1];
                    if (more.parents.Count >= GatlingGullParentsPerRound) roundsKept++;
                    seedRound++;
                }
                yield return null;
            }
            gatlingGullObservedSeconds = Time.realtimeSinceStartup - gatlingGullStarted;
            gatlingGullWindowCoveredVolley = gatlingGullWindowBulletFrames > 0;
            // The suppression control runs after the measured window, on a real parent the run already
            // produced, so it can never disturb the window's own numbers.
            if (role == "A") RunGatlingGullSuppressionControl();
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateGatlingGull();
            WriteGatlingGullEvidence();
            yield return Barrier("gatlinggull-evidence");
            if (gatlingGullHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    gatlingGullHarnessReason ?? "gatling gull harness did not produce a usable ring");
            else
                Check(gatlingGullPassed, "original GatlingGullBigShot1 parent and ring observations recorded");
            yield return Barrier("gatlinggull-complete");
        }
        finally
        {
            gatlingGullRunning = false;
            gatlingGullHostSweep = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (gatlingGullBank != null) gatlingGullBank.OnBulletSpawned -= OnGatlingGullSpawned;
            foreach (GatlingGullBullet record in gatlingGullBullets.Values)
                if (record.projectile != null) record.projectile.DieInAir();
            foreach (GameObject obj in gatlingGullSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (gatlingGullActor != null) UnityEngine.Object.Destroy(gatlingGullActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteGatlingGullEvidence();
        }
    }

    private void GatlingGullPublishGroups()
    {
        foreach (string group in gatlingGullGroupOrder)
            if (!gatlingGullGroups.ContainsKey(group))
                gatlingGullGroups.Add(group, new List<Dictionary<string, object>>());
        GatlingGullGroupWindow();
        GatlingGullGroupSync();
        GatlingGullGroupScreen();
        GatlingGullGroupControl();
    }

    // The window really had bullets in it, or the harness says it did not cover the ring. This is a harness
    // shortfall, not a product verdict, and it is never silently a pass.
    private void GatlingGullGroupWindow()
    {
        string group = "performance";
        gatlingGullGroup = group;
        GatlingGullGroupCheck(group, gatlingGullWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + gatlingGullWindowBulletFrames
            + " of " + gatlingGullWindowFrames + " frames, peak " + gatlingGullWindowPeakBullets);
        if (gatlingGullWindowBulletFrames == 0)
        {
            GatlingGullUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + gatlingGullWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            GatlingGullHarnessFailure("the measured window contained no frame with live bullets ("
                + gatlingGullWindowFrames + " frames sampled)");
        }
    }

    // What the client really received, by id. Nothing here is answered by the authority's own numbers.
    private void GatlingGullGroupSync()
    {
        gatlingGullGroup = "peersSync";
        if (role == "A")
        {
            GatlingGullGroupCheck("peersSync", gatlingGullHostIds.Count > 0,
                "authority published its own world ids: " + gatlingGullHostIds.Count);
            if (gatlingGullHostIds.Count == 0)
                GatlingGullUnobserved("peersSync", "the volley's world id on the authority",
                    "no recorded parent or ring child carried a non-zero world id");
            // The complete set is the object the client's id list is joined against, so its own coverage is
            // stated in this group: a session the authority never swept cannot answer "the client published
            // an id the authority never recorded", and that must make the verdict false here instead of
            // leaving the wrapper to compare a whole-arena list against an empty set.
            GatlingGullGroupCheck("peersSync", gatlingGullHostCreatedSweeps > 0,
                "authority swept its own complete enemy-id set: " + gatlingGullHostCreatedSweeps
                + " frames, " + gatlingGullHostCreatedIds.Count + " ids");
            if (gatlingGullHostCreatedSweeps == 0)
                GatlingGullUnobserved("peersSync", "the authority's complete enemy-id set for the window",
                    "hostProjectileIds was never readable while the session was open, so the client's id "
                    + "list has no authority set to be joined against");
            return;
        }
        GatlingGullGroupCheck("peersSync", gatlingGullRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + gatlingGullRemoteReceived);
        GatlingGullGroupCheck("peersSync", gatlingGullRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + gatlingGullRemoteSampled);
        GatlingGullGroupCheck("peersSync", gatlingGullRemoteReceived > 0 && gatlingGullRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples="
            + gatlingGullRemoteMissingSprite);
        GatlingGullGroupCheck("peersSync", gatlingGullRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + gatlingGullRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in gatlingGullRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        GatlingGullGroupCheck("peersSync", series,
            "at least one replica has a non-empty per-tick trajectory series");
        GatlingGullGroupCheck("peersSync", gatlingGullRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + gatlingGullRemoteOnScreen);
        if (gatlingGullRemoteReceived == 0)
            GatlingGullUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (gatlingGullRemoteSampled == 0)
            GatlingGullUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (gatlingGullRemoteOnScreen == 0)
            GatlingGullUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        // The driver's own id cap is a budget, and a run that hit it did not observe every replica the
        // authority published. That is an unobserved required observation, so it is named here and it makes
        // the peersSync group's verdict false. Without this, the cap silently truncates remoteProjectiles
        // and the truncated list is read as if it were complete -- which is how a driver budget was
        // previously reported as a client that never received those ids.
        if (gatlingGullRemoteIdCapDroppedIds.Count > 0)
            GatlingGullUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                gatlingGullRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused by "
                + "the driver's own cap (" + GatlingGullRemoteMaximumIds + "), so remoteProjectiles is a "
                + "truncated list and cannot answer whether the client received every host id");
    }

    // The real screen evidence and the real picture, per peer, both named and neither standing in for the
    // other.
    private void GatlingGullGroupScreen()
    {
        gatlingGullGroup = "screenVisible";
        bool parentOnScreen = false, childOnScreen = false, cameraRead = false;
        int childrenSeen = 0;
        foreach (GatlingGullBullet record in gatlingGullBullets.Values)
        {
            if (record.cameraSampled) cameraRead = true;
            if (record.onScreenSamples > 0)
            {
                if (record.isParent) parentOnScreen = true; else childOnScreen = true;
            }
            if (!record.isParent && record.screenSamples > 0) childrenSeen++;
        }
        if (role == "A")
        {
            GatlingGullGroupCheck("screenVisible", parentOnScreen,
                "the parent bullet projected inside the camera rectangle on at least one sampled frame");
            if (!parentOnScreen)
                GatlingGullUnobserved("screenVisible", "a parent bullet inside the camera viewport",
                    "no sampled frame put the parent's centre inside the viewport rectangle, so the run "
                    + "cannot claim the parent was ever on screen");
            GatlingGullGroupCheck("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                GatlingGullUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
            // The ring gets the same treatment as the parent, but only where children were really sampled, so
            // the parent's own claim is not judged on them.
            if (childrenSeen > 0)
                GatlingGullGroupCheck("screenVisible", childOnScreen,
                    "an original ring child projected inside the camera rectangle (" + childrenSeen
                    + " sampled children)");
            if (childrenSeen > 0 && !childOnScreen)
                GatlingGullUnobserved("screenVisible", "a ring child inside the camera viewport",
                    "no sampled frame put any of the " + childrenSeen
                    + " sampled children's centres inside the viewport rectangle");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in gatlingGullInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        GatlingGullGroupCheck("screenVisible", landed,
            "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            GatlingGullUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                gatlingGullCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (gatlingGullCaptureFailed > 0)
            GatlingGullUnobserved("screenVisible", "every requested capture landed",
                gatlingGullCaptureFailed + " capture request(s) never produced a non-empty file");
        if (gatlingGullSawRoomCameraCertificate)
            GatlingGullGroupCheck("screenVisible", gatlingGullCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the volley ran: fixtureFrames="
                + gatlingGullCameraFixtureFrames + " nativeFrames=" + gatlingGullCameraNativeFrames);
        if (gatlingGullSawRoomCameraCertificate && gatlingGullCameraFixtureFrames == 0)
            GatlingGullUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + gatlingGullCameraNativeFrames + " frames stayed native), so the picture is a native-zoom "
                + "view that cannot contain the whole ring");
    }

    // The ticket's negative case, in its own group with its own verdict. It is never answered by the
    // positive observation: the pair is one real bullet, the same original override, and the flag as the
    // only difference, and both halves are counted from real Fire calls.
    private void GatlingGullGroupControl()
    {
        string group = "suppressionControl";
        gatlingGullGroup = group;
        if (role != "A")
        {
            GatlingGullGroupCheck(group, true,
                "the client never drives the original script, so the control is the authority's");
            return;
        }
        GatlingGullGroupCheck(group, gatlingGullSawEngineRing,
            "a real parent was really destroyed by the engine and fired its ring");
        if (!gatlingGullSawEngineRing)
            GatlingGullUnobserved(group, "an engine-produced ring on a real parent",
                "no parent reached the engine's own destruction with preventSpawningProjectiles false, "
                + "so the control had no real bullet to pair against");
        if (gatlingGullControlRefused)
        {
            GatlingGullGroupCheck(group, false,
                "the paired suppression control was refused: " + gatlingGullControlReason);
            return;
        }
        if (!gatlingGullControlPerformed)
        {
            GatlingGullGroupCheck(group, false, "the paired suppression control did not run");
            return;
        }
        // The engine's own half: the flag was false and the original's own loop really ran 32 Fires.
        GatlingGullGroupCheck(group, gatlingGullControlEngineFireCalls == GatlingGullRingLength,
            "the engine's own destruction of the control parent ran the original's " + GatlingGullRingLength
            + " Fires with preventSpawningProjectiles false (observed "
            + gatlingGullControlEngineFireCalls + ")");
        GatlingGullGroupCheck(group, gatlingGullControlEngineChildren == GatlingGullRingLength,
            "the engine's own destruction of the control parent produced " + GatlingGullRingLength
            + " ring children (observed " + gatlingGullControlEngineChildren + ")");
        // The negative half: the same bullet, the same original override, the flag true.
        GatlingGullGroupCheck(group, gatlingGullControlFireCalls == 0,
            "the same original override invoked with preventSpawningProjectiles true made no Fire call "
            + "(observed " + gatlingGullControlFireCalls + ")");
        GatlingGullGroupCheck(group, gatlingGullControlChildren == 0,
            "the same original override invoked with preventSpawningProjectiles true produced no ring child "
            + "(observed " + gatlingGullControlChildren + ")");
    }

    // Every record of one class across the given rounds, each returned exactly once.
    private static List<GatlingGullBullet> GatlingGullRecords(List<GatlingGullRound> rounds, bool parents)
    {
        List<GatlingGullBullet> found = new List<GatlingGullBullet>();
        foreach (GatlingGullRound round in rounds)
        {
            foreach (GatlingGullBullet parent in round.parents)
            {
                if (parents)
                {
                    if (!found.Contains(parent)) found.Add(parent);
                }
                else
                {
                    foreach (GatlingGullBullet child in parent.children)
                        if (!found.Contains(child)) found.Add(child);
                }
            }
        }
        return found;
    }

    private void ValidateGatlingGull()
    {
        // The authority's own world ids for this ticket's two classes, published top-level so the wrapper
        // can join without reconstructing which rounds counted. They are kept apart because the ticket says
        // the ring children are separate replicated entities from the parent.
        gatlingGullHostIds.Clear();
        gatlingGullHostParentIds.Clear();
        gatlingGullHostChildIds.Clear();
        foreach (GatlingGullRound round in gatlingGullRounds)
        {
            foreach (GatlingGullBullet parent in round.parents)
            {
                if (parent.worldId != 0 && !gatlingGullHostParentIds.Contains(parent.worldId))
                    gatlingGullHostParentIds.Add(parent.worldId);
                if (parent.worldId != 0 && !gatlingGullHostIds.Contains(parent.worldId))
                    gatlingGullHostIds.Add(parent.worldId);
                foreach (GatlingGullBullet child in parent.children)
                {
                    if (child.worldId != 0 && !gatlingGullHostChildIds.Contains(child.worldId))
                        gatlingGullHostChildIds.Add(child.worldId);
                    if (child.worldId != 0 && !gatlingGullHostIds.Contains(child.worldId))
                        gatlingGullHostIds.Add(child.worldId);
                }
            }
        }
        // Every id of this ticket's own two classes was read out of hostProjectileIds as well, so the
        // complete set is closed over them by construction: a child that spawned and ended inside one frame
        // interval would otherwise be missing from the sweep although its id was really recorded.
        foreach (uint id in gatlingGullHostIds)
            if (!gatlingGullHostCreatedIds.Contains(id)) gatlingGullHostCreatedIds.Add(id);
        gatlingGullSawEngineRing = false;
        foreach (GatlingGullBullet parent in GatlingGullRecords(gatlingGullRounds, true))
            if (parent.children.Count > 0 && parent.preventSpawnsSeen == 0) gatlingGullSawEngineRing = true;
        gatlingGullGroup = "objectExists";
        // gatlingGullRounds is filled only by GatlingGullFireRound, which only the authority runs, so a
        // client has no local volley by construction.
        GatlingGullCheck(role != "A" || gatlingGullRounds.Count > 0,
            "at least one complete original root execution was recorded");
        GatlingGullCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        GatlingGullCheck(role != "A" || gatlingGullUnbound == 0,
            "every native spawn belonged to a recorded round or parent");
        GatlingGullCheck(gatlingGullDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            // The client must not execute its own copy of the root script.
            GatlingGullCheck(gatlingGullSources.Count == 0 && gatlingGullBullets.Count == 0,
                "client does not execute another original root");
            GatlingGullValidateHits(" end of run on peer B");
            GatlingGullPublishGroups();
            gatlingGullValidated = true;
            gatlingGullPassed = GatlingGullAllChecks();
            return;
        }
        List<GatlingGullRound> kept = new List<GatlingGullRound>();
        foreach (GatlingGullRound round in gatlingGullRounds)
            if (round.parents.Count >= GatlingGullParentsPerRound) kept.Add(round);
        if (kept.Count == 0)
        {
            GatlingGullHarnessFailure("all " + gatlingGullRoundsRun + " recorded seeds fired no parent; "
                + "the seeds and spawns are in the evidence");
            gatlingGullValidated = true;
            return;
        }
        foreach (GatlingGullRound round in kept) GatlingGullValidateParent(round);
        GatlingGullPublishGroups();
        gatlingGullValidated = true;
        gatlingGullPassed = GatlingGullAllChecks();
    }

    private bool GatlingGullAllChecks()
    {
        if (gatlingGullHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes the
        // verdict false, exactly like a failed check.
        if (gatlingGullUnobserved.Count > 0) return false;
        // An uncovered boundary is not a pass either. The ticket names the behaviour, the arena did not
        // produce it, so the verdict is false and the run is reported as incomplete instead of quietly
        // dropping the assertion. It remains distinct from a failed check and from a harness failure.
        if (gatlingGullUncovered) return false;
        // A run that never even obtained its own verdict is not a pass.
        if (!gatlingGullValidated) return false;
        foreach (Dictionary<string, object> item in gatlingGullChecks)
            if (!(bool)item["passed"]) return false;
        foreach (string group in gatlingGullGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!gatlingGullGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks)
                if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> GatlingGullGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!gatlingGullGroups.TryGetValue(group, out checks))
            checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        // A group whose required condition was merely absent is not true either.
        foreach (string item in gatlingGullUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in gatlingGullUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // The root's own single parent and the ring its destruction really produced.
    private void GatlingGullValidateParent(GatlingGullRound round)
    {
        string tag = " round " + round.round;
        gatlingGullGroup = "objectExists";
        GatlingGullCheck(round.parents.Count == GatlingGullParentsPerRound,
            "the original root fired exactly one parent (observed " + round.parents.Count + ")" + tag);
        if (round.parents.Count == 0) return;
        GatlingGullBullet parent = round.parents[0];
        GatlingGullCheck(parent.prefab != null && parent.sprite != null && parent.width > 0f
            && parent.height > 0f && parent.rendererEnabled,
            "original parent resource with dimensions and an enabled renderer" + tag);
        GatlingGullCheck(parent.damage > 0f && parent.hitsPlayer,
            "parent has normal damage and player collision" + tag);
        GatlingGullCheck(parent.endTick >= 0, "parent's native termination observed" + tag);
        // Both peers need a non-zero world id: the authority publishes it, but it is the client that reads
        // the id back out of the replicated map, so a client seeing zero is the louder defect.
        GatlingGullCheck(parent.worldId != 0, "parent carries a native world id" + tag);
        GatlingGullCheck(parent.bankKey == GatlingGullBigBulletKey,
            "parent bound the original's own bank key " + GatlingGullBigBulletKey
            + " (observed " + parent.bankKey + ")" + tag);
        GatlingGullCheck(Math.Abs(parent.speed - GatlingGullParentSpeed) < .01f,
            "parent was fired at the original's speed 10 (observed " + parent.speed + ")" + tag);
        // The original fires it at Direction(0f, DirectionType.Aim), i.e. the plain aim direction with a
        // zero-degree offset. The driver's own read-only re-evaluation of that expression is scored here, at
        // the spawn call, so a parent fired with a non-zero offset or a non-aim direction is a real defect
        // rather than a gap.
        if (!GatlingGullFinite(parent.aimError))
            GatlingGullUncovered("the parent was fired along the original's own aim direction" + tag,
                "the aim re-evaluation produced a non-finite measurement");
        else
            GatlingGullCheck(Math.Abs(parent.aimError) < .05f,
                "the parent was fired along the original's own aim direction (aim error "
                + parent.aimError + " degrees)" + tag);
        if (parent.children.Count == 0)
        {
            // The parent flew but the game never destroyed it (or the override ran with the flag true), so
            // the original's own ring never ran. That is an unobserved condition of the real encounter, not
            // a defect: it is named and it makes the verdict false, and it is never answered by a synthetic
            // destroy.
            GatlingGullUncovered("the destroyed parent fired the original's own 32-bullet ring" + tag,
                "no child was ever fired for this round's parent, so the destruction callback did not "
                + "produce the ring (termination " + (parent.nativeTermination ?? "unrecorded") + ")");
            GatlingGullValidateHits(tag);
            return;
        }
        if (parent.preventSpawnsSeen < 0)
            GatlingGullUnobserved("objectExists",
                "the original's own OnBulletDestruction ran for the destroyed parent" + tag,
                "the parent produced children but the original's own override was never entered, so the "
                + "flag its ring decision used was never observed");
        else
            GatlingGullCheck(parent.preventSpawnsSeen == 0,
                "the original's own ring ran with preventSpawningProjectiles false (observed flag true: "
                + (parent.preventSpawnsSeen == 1) + ")" + tag);
        // The ring is counted at the real Fire calls the parent itself made, not inferred from the number
        // of children that happen to exist.
        GatlingGullCheck(parent.fireCalls == parent.children.Count,
            "every ring child came from a real Fire call the parent itself made ("
            + parent.fireCalls + " Fires, " + parent.children.Count + " children)" + tag);
        GatlingGullCheck(parent.children.Count == GatlingGullRingLength,
            "the destroyed parent fired the original's own " + GatlingGullRingLength
            + " ring children (observed " + parent.children.Count + ")" + tag);
        GatlingGullValidateRing(parent, round, tag);
        GatlingGullValidateHits(tag);
    }

    // The ring itself: the original's own constants for its count, its 11.25-degree step and its speed, its
    // own random phase MEASURED and mirrored, the children's own replicated identities, and the
    // destruction-callback continuity the ticket names -- all of which are spawn-time facts, so they are
    // asserted in both measurements. The per-tick mirror is the Motion axis' own and is gated on it.
    private void GatlingGullValidateRing(GatlingGullBullet parent, GatlingGullRound round, string tag)
    {
        gatlingGullGroup = "objectExists";
        if (!round.ringPhaseReadable)
        {
            GatlingGullUncovered("the ring's own random phase is measured and published" + tag,
                "the round produced no ring child, so the phase the original drew with RandomAngle() could "
                + "not be read off it");
        }
        else
        {
            // The original's own RandomAngle() is Random.Range(0f, 360f), so [0, 360) is the only range the
            // original guarantees; the value itself is measured and never asserted against a fabricated
            // number.
            GatlingGullCheck(round.ringPhase >= 0f && round.ringPhase < 360f,
                "the ring's measured phase lies inside the original's own RandomAngle range [0,360) ("
                + round.ringPhase.ToString("F5", CultureInfo.InvariantCulture) + ")" + tag);
        }
        Vector2 firstOrigin = Vector2.zero;
        float originSpread = 0f;
        for (int i = 0; i < parent.children.Count; i++)
        {
            GatlingGullBullet child = parent.children[i];
            GatlingGullCheck(child.prefab != null && child.sprite != null && child.width > 0f
                && child.height > 0f && child.rendererEnabled,
                "ring child " + i + " real resource with dimensions and an enabled renderer" + tag);
            GatlingGullCheck(child.damage > 0f && child.hitsPlayer,
                "ring child " + i + " has normal damage and player collision" + tag);
            GatlingGullCheck(child.endTick >= 0, "ring child " + i + " native termination observed" + tag);
            GatlingGullCheck(child.worldId != 0,
                "ring child " + i + " carries its own replicated world id" + tag);
            GatlingGullCheck(Math.Abs(child.speed - GatlingGullChildSpeed) < .01f,
                "ring child " + i + " was fired at the original's speed 10 (observed " + child.speed + ")" + tag);
            // The child is fired with `new Bullet()`, no bank name, so the key the game really resolved is
            // the engine's own fallback. It is asserted as that resolved key, kept apart from the prefab
            // name, which is separately asserted non-null below.
            GatlingGullCheck(child.bankKey == GatlingGullChildBankKey,
                "ring child " + i + " bound the key the engine really resolved for it ("
                + child.bankKey + ")" + tag);
            // The destruction-callback continuity the ticket names. All three are same-clock statements: the
            // parent's own bullet tick, the parent's own frame, and the fact that the parent's destruction
            // event was already recorded when the child appeared -- a child of a live parent would be the
            // timer-derived ring the ticket says this is not.
            GatlingGullCheck(child.parentTick == parent.endTick,
                "ring child " + i + " was fired on the parent's own destruction tick (" + child.parentTick
                + " vs end " + parent.endTick + ")" + tag);
            GatlingGullCheck(child.parentFrame == parent.endFrame,
                "ring child " + i + " was fired on the parent's own destruction frame (" + child.parentFrame
                + " vs end " + parent.endFrame + ")" + tag);
            GatlingGullCheck(child.parentEndedFirst,
                "ring child " + i + " appeared only after the parent's destruction event was recorded, "
                + "never on an independent timer" + tag);
            // The original passes no Offset, so the whole ring is fired from one point. The point is
            // recorded from the child's own script position AND from the parent's live projectile transform,
            // and the two are compared: a re-derived single value could not disagree with itself.
            if (i == 0) firstOrigin = child.origin;
            originSpread = Math.Max(originSpread, Vector2.Distance(firstOrigin, child.origin));
            if (!child.parentProjectilePositionReadable)
                GatlingGullUnobserved("objectExists",
                    "the parent's own live projectile position at child " + i + "'s fire moment" + tag,
                    "the parent's projectile was already gone when the child was recorded");
            else
                GatlingGullCheck(Vector2.Distance(child.origin, child.parentProjectilePosition)
                    <= GatlingGullOriginAgreement,
                    "ring child " + i + " spawned at its parent's own live position ("
                    + Vector2.Distance(child.origin, child.parentProjectilePosition).ToString("F5",
                        CultureInfo.InvariantCulture) + " units)" + tag);
        }
        GatlingGullCheck(originSpread < .0001f,
            "the original passed no Offset, so the whole ring shares one firing point (spread "
            + originSpread.ToString("F5", CultureInfo.InvariantCulture) + ")" + tag);
        // The original's own step: Fire(new Direction(phase + 11.25f * i)) for i = 0..31. The spacing is
        // asserted pairwise against the predecessor the Fire order really produced, and the whole ring is
        // asserted to close the full 360 degrees back onto its own first child.
        float total = 0f;
        for (int i = 1; i < parent.children.Count; i++)
        {
            float gap = Mathf.DeltaAngle(parent.children[i - 1].direction, parent.children[i].direction);
            total += gap;
            GatlingGullCheck(Math.Abs(Math.Abs(gap) - GatlingGullRingStep) < .01f,
                "ring child " + i + " is exactly 11.25 degrees from child " + (i - 1)
                + " (" + gap + ")" + tag);
        }
        if (parent.children.Count == GatlingGullRingLength)
        {
            total += Mathf.DeltaAngle(parent.children[parent.children.Count - 1].direction,
                parent.children[0].direction);
            GatlingGullCheck(Math.Abs(Math.Abs(total) - 360f) < .5f,
                "the " + GatlingGullRingLength + " steps close a full 360-degree ring (observed "
                + total + ")" + tag);
        }
        // The formula mirror: the original's own expression, evaluated from the MEASURED phase, must
        // reproduce every child's own raw direction. A driver that re-derived the phase per child would
        // satisfy the spacing check without ever agreeing with the formula.
        int mirrored = 0, mirroredOk = 0;
        if (round.ringPhaseReadable)
        {
            for (int i = 0; i < parent.children.Count; i++)
            {
                float predicted = round.ringPhase + GatlingGullRingStep * (float)i;
                mirrored++;
                if (Math.Abs(parent.children[i].direction - predicted) < .01f) mirroredOk++;
            }
        }
        if (mirrored == 0)
            GatlingGullUncovered("every ring child follows the original's own phase + 11.25 * i expression" + tag,
                "the measured phase was not readable, so the original's own expression could not be evaluated");
        else
            GatlingGullCheck(mirroredOk == mirrored,
                "every one of the " + mirrored + " ring children follows the original's own "
                + "phase + 11.25 * i expression" + tag);
        // The children are separate replicated entities: pairwise distinct, and none reuses the parent's id.
        bool distinct = parent.children.Count > 0;
        for (int i = 0; i < parent.children.Count; i++)
        {
            if (parent.children[i].worldId == 0 || parent.children[i].worldId == parent.worldId) distinct = false;
            for (int j = i + 1; j < parent.children.Count; j++)
                if (parent.children[i].worldId == parent.children[j].worldId) distinct = false;
        }
        GatlingGullCheck(distinct,
            "ring child world ids are distinct from each other and from the parent" + tag);
        // Full 360: the ring's own wrapped directions must be as many distinct headings as children.
        List<float> wrapped = new List<float>();
        foreach (GatlingGullBullet child in parent.children)
        {
            float angle = BraveMathCollege.ClampAngle360(child.direction);
            bool seen = false;
            foreach (float other in wrapped)
                if (Mathf.Abs(Mathf.DeltaAngle(angle, other)) < .01f) seen = true;
            if (!seen) wrapped.Add(angle);
        }
        GatlingGullCheck(wrapped.Count == parent.children.Count,
            "no two ring children share a heading: " + wrapped.Count + " distinct headings" + tag);
        // The Motion axis owns the per-tick rows; the Performance axis deliberately publishes none, so a
        // check that needs them is only made where they were really taken (#64's fix).
        if (!gatlingGullMotion) return;
        int sampled = 0;
        foreach (GatlingGullBullet child in parent.children) if (child.motion.Count > 0) sampled++;
        GatlingGullCheck(sampled == parent.children.Count,
            "every ring child produced its own per-tick motion series (" + sampled + " of "
            + parent.children.Count + ")" + tag);
        int mirrorSamples = 0, mirrorOk = 0;
        foreach (GatlingGullBullet child in parent.children)
        {
            foreach (GatlingGullSample sample in child.motion)
            {
                mirrorSamples++;
                if (sample.mirrorMatched) mirrorOk++;
            }
        }
        if (mirrorSamples == 0)
            GatlingGullUncovered("every sampled ring tick holds the child's own fired heading" + tag,
                "no per-tick sample was recorded for any ring child");
        else
            GatlingGullCheck(mirrorOk == mirrorSamples,
                "every one of the " + mirrorSamples + " sampled ring ticks holds the child's own fired "
                + "heading (" + mirrorOk + " matched)" + tag);
        GatlingGullCheck(parent.motion.Count > 0,
            "the parent produced its own per-tick motion series before it was destroyed" + tag);
    }

    private bool GatlingGullHitIsReplica(GatlingGullHit hit)
    {
        if (hit == null || hit.worldId == 0) return false;
        foreach (Dictionary<string, object> row in gatlingGullRemoteRows)
            if ((uint)row["id"] == hit.worldId)
            {
                object value;
                int spriteId = row.TryGetValue("spriteId", out value) && value != null
                    ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : -1;
                bool enabled = row.TryGetValue("rendererEnabled", out value) && value is bool && (bool)value;
                int missingSprite = row.TryGetValue("missingSpriteSamples", out value) && value != null
                    ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : 1;
                return spriteId >= 0 && enabled && missingSprite == 0;
            }
        return false;
    }

    // The cross-peer damage/collision comparison the ticket really asks for, plus -- only where the ticket
    // asks for it -- the "this volley landed on a player" requirement. #57 has no hit in its native
    // acceptance, so the requirement below never fires for it; the comparison always does, and neither
    // peer's result is answered by the other's numbers.
    private void GatlingGullValidateHits(string tag)
    {
        bool hit = false;
        if (role == "A")
        {
            foreach (GatlingGullHit observed in gatlingGullHits)
                if (observed.count > 0 && observed.peer == role) hit = true;
        }
        else
        {
            foreach (GatlingGullHit observed in gatlingGullHits)
                if (observed.count > 0 && observed.peer == role && GatlingGullHitIsReplica(observed))
                    hit = true;
        }
        // Uncovered, not failed: whether any of these bullets reaches the player is a fact of the real
        // flight through the arena, and the harness must never fabricate a trajectory to force it. It is
        // raised ONLY for a ticket that makes a hit its own acceptance point; for #57 the absence of a hit
        // is an ordinary outcome of the real volley and is not a gap in this evidence.
        if (!hit && GatlingGullHitIsTicketRequirement)
            GatlingGullUncovered("a real hit by this volley on a player" + tag,
                "no parent or ring child applied damage to the player on peer " + role);
    }

    private List<Dictionary<string, object>> GatlingGullMotionRows(GatlingGullBullet record)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        // #64's fix: the per-tick block is produced by the Motion axis alone, so it is both published and
        // gated on that axis, and a Performance run states plainly that it published none.
        if (!gatlingGullMotion) return rows;
        for (int i = 0; i < record.motion.Count && i < GatlingGullMotionRowsPerBullet; i++)
        {
            GatlingGullSample sample = record.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed,
                "aimError", sample.aimError, "predictedDirection", sample.predictedDirection,
                "mirrorMatched", sample.mirrorMatched));
        }
        return rows;
    }

    private Dictionary<string, object> GatlingGullBulletRow(GatlingGullBullet record)
    {
        return ChancebulonObject("ordinal", record.ordinal, "isParent", record.isParent,
            "ringOrdinal", record.ringOrdinal, "bankKey", record.bankKey,
            "worldId", record.worldId, "direction", record.direction, "speed", record.speed,
            "aimError", record.aimError,
            "prefab", record.prefab, "sprite", record.sprite, "spriteId", record.spriteId,
            "material", record.material, "components", record.components,
            "width", record.width, "height", record.height,
            // rendererEnabled is the component flag, onScreenSamples is the real viewport evidence, and they
            // are published as two different facts.
            "rendererEnabled", record.rendererEnabled, "damage", record.damage,
            "onScreenSamples", record.onScreenSamples, "screenSamples", record.screenSamples,
            "firstOnScreenTick", record.firstOnScreenTick, "lastOnScreenTick", record.lastOnScreenTick,
            "cameraSampled", record.cameraSampled, "cameraAvailable", record.cameraAvailable,
            "cameraOrthographicSize", record.cameraOrthographicSize, "cameraAspect", record.cameraAspect,
            "cameraPositionX", record.cameraPosition.x, "cameraPositionY", record.cameraPosition.y,
            "cameraPositionZ", record.cameraPosition.z,
            "originX", record.origin.x, "originY", record.origin.y,
            "collidesWithPlayer", record.hitsPlayer, "collidesWithTileMap", record.hitsTiles,
            "spawnTick", record.spawnTick, "spawnFrame", record.spawnFrame,
            "endTick", record.endTick, "endFrame", record.endFrame,
            "parentTick", record.parentTick, "parentFrame", record.parentFrame,
            "parentEndedFirst", record.parentEndedFirst,
            "termination", record.termination, "nativeTermination", record.nativeTermination,
            "preventSpawnsSeen", record.preventSpawnsSeen, "fireCalls", record.fireCalls,
            "controlUsed", record.controlUsed,
            "controlFlagTrueFireCalls", record.controlFlagTrueFireCalls,
            "controlFlagTrueChildren", record.controlFlagTrueChildren,
            "samples", record.samples, "motionRows", GatlingGullMotionRows(record),
            "motionRowsPublished", gatlingGullMotion,
            "motionRowsBounded", record.motion.Count > GatlingGullMotionRowsPerBullet,
            "motionRowsTotal", record.motion.Count,
            "motionRowLimit", GatlingGullMotionRowsPerBullet,
            "children", GatlingGullChildRows(record));
    }

    // Children go through their own serializer -- a child's row is a subset of a bullet row, because its
    // identity fields are its parent's -- but the per-tick block is this ticket's own evidence for BOTH
    // classes and is read by the wrapper from each child, so it is published here with exactly the parent
    // row's semantics: Performance states plainly that it published none, Motion publishes the real
    // per-tick rows. Leaving them out made the wrapper's Motion leg read an absent field as zero sampled
    // children and its Performance leg throw on a field it could not find.
    private List<Dictionary<string, object>> GatlingGullChildRows(GatlingGullBullet record)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (GatlingGullBullet child in record.children)
            rows.Add(ChancebulonObject("ordinal", child.ordinal, "ringOrdinal", child.ringOrdinal,
                "tick", child.spawnTick, "frame", child.spawnFrame,
                "parentTick", child.parentTick, "parentFrame", child.parentFrame,
                "parentEndedFirst", child.parentEndedFirst,
                "direction", child.direction, "speed", child.speed, "damage", child.damage,
                "bankKey", child.bankKey, "prefab", child.prefab, "sprite", child.sprite,
                "spriteId", child.spriteId, "width", child.width, "height", child.height,
                "rendererEnabled", child.rendererEnabled,
                "originX", child.origin.x, "originY", child.origin.y,
                "endTick", child.endTick, "nativeTermination", child.nativeTermination,
                "onScreenSamples", child.onScreenSamples, "screenSamples", child.screenSamples,
                "firstOnScreenTick", child.firstOnScreenTick, "lastOnScreenTick", child.lastOnScreenTick,
                "collidesWithPlayer", child.hitsPlayer, "collidesWithTileMap", child.hitsTiles,
                "worldId", child.worldId,
                "samples", child.samples, "motionRows", GatlingGullMotionRows(child),
                "motionRowsPublished", gatlingGullMotion,
                "motionRowsBounded", child.motion.Count > GatlingGullMotionRowsPerBullet,
                "motionRowsTotal", child.motion.Count,
                "motionRowLimit", GatlingGullMotionRowsPerBullet));
        return rows;
    }

    // The published ring phases, one row per readable round. The distinct count is a plain set count over
    // the measured values, so a driver that reused one round's phase could not report a larger number.
    private List<Dictionary<string, object>> GatlingGullPhaseRows(out int distinct)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        List<float> seen = new List<float>();
        foreach (GatlingGullRound round in gatlingGullRounds)
        {
            if (!round.ringPhaseReadable) continue;
            rows.Add(ChancebulonObject("round", round.round, "phase", round.ringPhase,
                "inOriginalRange", round.ringPhase >= 0f && round.ringPhase < 360f,
                "childCount", GatlingGullChildCount(round)));
            bool already = false;
            foreach (float other in seen)
                if (Mathf.Abs(Mathf.DeltaAngle(other, round.ringPhase)) < .001f) already = true;
            if (!already) seen.Add(round.ringPhase);
        }
        distinct = seen.Count;
        return rows;
    }

    private void WriteGatlingGullEvidence()
    {
        List<Dictionary<string, object>> rounds = new List<Dictionary<string, object>>();
        foreach (GatlingGullRound round in gatlingGullRounds)
        {
            List<Dictionary<string, object>> parents = new List<Dictionary<string, object>>();
            foreach (GatlingGullBullet parent in round.parents) parents.Add(GatlingGullBulletRow(parent));
            rounds.Add(ChancebulonObject("round", round.round, "seed", round.seed,
                "parentsDeployed", round.parentsDeployed,
                "parentCount", round.parents.Count,
                "childCount", GatlingGullChildCount(round),
                "ringPhase", round.ringPhaseReadable ? round.ringPhase : -1f,
                "ringPhaseReadable", round.ringPhaseReadable,
                "parents", parents));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "gatlinggull-frames.tsv")))
        {
            writer.WriteLine("seconds\tphase\tframeMs\tworldProjectiles\tgc0\tframe\tstartTick\tendTick");
            foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
            {
                writer.WriteLine(frame.seconds.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.phase
                    + "\t" + frame.ms.ToString("R", CultureInfo.InvariantCulture) + "\t" + frame.count + "\t"
                    + frame.gc0 + "\t" + frame.frame + "\t" + frame.startTick + "\t" + frame.endTick);
                if (frame.phase != 2) continue;
                times.Add(frame.ms);
                if (frame.ms > 50f) over50++;
                if (frame.ms > 100f) over100++;
                if (firstGc < 0) firstGc = frame.gc0;
                lastGc = frame.gc0;
            }
        }
        times.Sort();
        int distinctPhases;
        List<Dictionary<string, object>> phases = GatlingGullPhaseRows(out distinctPhases);
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in gatlingGullGroupOrder)
            groups.Add(group, GatlingGullGroupRow(group));
        List<Dictionary<string, object>> hits = new List<Dictionary<string, object>>();
        foreach (GatlingGullHit hit in gatlingGullHits)
            hits.Add(ChancebulonObject("worldId", hit.worldId, "kind", hit.kind, "peer", hit.peer,
                "round", hit.round, "damage", hit.damage, "requestedDamage", hit.requestedDamage,
                "configuredDamage", hit.configuredDamage, "tick", hit.tick, "count", hit.count));
        List<Dictionary<string, object>> unapplied = new List<Dictionary<string, object>>();
        foreach (GatlingGullUnapplied row in gatlingGullUnappliedHits)
            unapplied.Add(ChancebulonObject("worldId", row.worldId, "kind", row.kind, "peer", row.peer,
                "requestedDamage", row.requestedDamage, "healthDeltaReadable", row.healthDeltaReadable,
                "landed", row.landed, "tick", row.tick));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", 57,
            "instanceId", projectileInstanceId,
            "projectileId", GatlingGullProjectileIdName,
            "testId", GatlingGullInstanceId,
            "role", role, "validated", gatlingGullValidated, "passed", gatlingGullPassed,
            "harnessFailed", gatlingGullHarnessFailed, "harnessReason", gatlingGullHarnessReason,
            "status", gatlingGullHarnessFailed ? "FAIL_HARNESS"
                : gatlingGullPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(GatlingGullBigShot1).FullName,
            "parentType", GatlingGullBigBulletType == null ? null : GatlingGullBigBulletType.FullName,
            "measurement", gatlingGullMotion ? "Motion" : "Performance",
            "actorEntry", gatlingGullMatchedEntry, "bankMatches", gatlingGullBankMatches,
            "bankScanned", gatlingGullBankScanned, "bankSkippedNoHealthHaver", gatlingGullBankNoHealth,
            "bankScan", gatlingGullBankScan,
            "bigBulletKey", gatlingGullBoundBigBulletKey, "childBankKey", gatlingGullBoundChildKey,
            "ringLength", GatlingGullRingLength, "ringStep", GatlingGullRingStep,
            "parentSpeed", GatlingGullParentSpeed, "childSpeed", GatlingGullChildSpeed,
            "roundsRun", gatlingGullRoundsRun, "rounds", rounds,
            "conclusions", groups,
            "unobserved", gatlingGullUnobserved.Count > 0, "unobservedCount", gatlingGullUnobserved.Count,
            "unobservedItems", gatlingGullUnobserved,
            "hostIds", GatlingGullIdRows(gatlingGullHostIds),
            "hostParentIds", GatlingGullIdRows(gatlingGullHostParentIds),
            "hostChildIds", GatlingGullIdRows(gatlingGullHostChildIds),
            // The complete authority-side set the client's id list is joined against, with its own coverage
            // counters so a reader can tell a swept window from an unread one.
            "hostCreatedIds", GatlingGullIdRows(gatlingGullHostCreatedIds),
            "hostCreatedCount", gatlingGullHostCreatedIds.Count,
            "hostCreatedSweeps", gatlingGullHostCreatedSweeps,
            "ringPhases", phases, "ringPhaseRounds", gatlingGullRingPhaseRounds,
            "ringPhasesInOriginalRange", gatlingGullRingPhaseInRange,
            "ringPhaseDistinct", distinctPhases,
            "controlPerformed", gatlingGullControlPerformed, "controlRefused", gatlingGullControlRefused,
            "controlReason", gatlingGullControlReason, "controlRound", gatlingGullControlRound,
            "controlOrdinal", gatlingGullControlOrdinal,
            "controlEngineFireCalls", gatlingGullControlEngineFireCalls,
            "controlEngineChildren", gatlingGullControlEngineChildren,
            "controlFlagTrueFireCalls", gatlingGullControlFireCalls,
            "controlFlagTrueChildren", gatlingGullControlChildren,
            "sawEngineRing", gatlingGullSawEngineRing,
            "remoteProjectiles", gatlingGullRemoteRows,
            "remoteReceived", gatlingGullRemoteReceived,
            "remoteSampled", gatlingGullRemoteSampled,
            "remoteOnScreenSamples", gatlingGullRemoteOnScreen,
            "remoteMissingProjectileSamples", gatlingGullRemoteMissingProjectile,
            "remoteMissingSpriteSamples", gatlingGullRemoteMissingSprite,
            "remoteRendererDisabledSamples", gatlingGullRemoteRendererDisabled,
            "remoteRowsDropped", gatlingGullRemoteRowsDropped,
            "remoteIdCapDropped", gatlingGullRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", GatlingGullRemoteMaximumIds,
            "remoteSampleLimit", GatlingGullRemoteMaximumSamples,
            "windowFrames", gatlingGullWindowFrames,
            "windowBulletFrames", gatlingGullWindowBulletFrames,
            "windowPeakBullets", gatlingGullWindowPeakBullets,
            "windowCoveredVolley", gatlingGullWindowCoveredVolley,
            "roomCameraCertificateRead", gatlingGullSawRoomCameraCertificate,
            "cameraFixtureFrames", gatlingGullCameraFixtureFrames,
            "cameraNativeFrames", gatlingGullCameraNativeFrames,
            "nonFiniteMeasurements", gatlingGullNonFiniteMeasurements,
            "inFireCaptures", gatlingGullInFireCaptures,
            "inFireCaptureLandings", GatlingGullCaptureLandings(),
            "unbound", gatlingGullUnbound, "duplicates", gatlingGullDuplicates,
            "hitUnbound", gatlingGullHitUnbound, "hits", hits, "unappliedHits", unapplied,
            "hitLatched", gatlingGullPendingHits.Count, "hitNotApplied", gatlingGullHitNotApplied,
            "hitReentrantCalls", gatlingGullHitReentrantCalls, "hitUnlatched", gatlingGullHitUnlatched,
            "checks", gatlingGullChecks,
            "uncovered", gatlingGullUncovered, "uncoveredCount", gatlingGullUncoveredItems.Count,
            "uncoveredItems", gatlingGullUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", gatlingGullObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original GatlingGullBigShot1 root execution per recorded seed: the "
                + "root's own Top() fires exactly one BigBullet at Direction(0f, Aim) and Speed(10f) and "
                + "returns null, and the parent's OWN OnBulletDestruction -- reached only through the "
                + "engine's Bullet.HandleBulletDestruction -- fires the original's 32 ring children at "
                + "phase + 11.25 * i and Speed(10f). The probe never constructs a bullet and never calls "
                + "Fire itself. The 32-child count, the 11.25-degree step and both speeds are the "
                + "original's own constants and are asserted exactly; the ring phase is the original's own "
                + "RandomAngle() draw, MEASURED off the ring's own fire-order-first child, mirrored against "
                + "the original's own phase + 11.25 * i expression, and never compared against a fabricated "
                + "value. The destruction-callback continuity is stated on the parent's own bullet tick and "
                + "frame, and every child also records that the parent's destruction event was already "
                + "recorded when it appeared -- a child of a live parent would be the timer-derived ring "
                + "the ticket says this is not. The ticket's negative case is answered by a paired control "
                + "on one real parent the engine really destroyed with the flag false (32 real Fires) and "
                + "the SAME original override then invoked on the SAME real bullet with the flag true (0 "
                + "Fires, 0 children); how each half was produced is published, so the pair is never read as "
                + "two engine events. rendererEnabled is Unity's Renderer.enabled component flag and is "
                + "never presented as evidence that a bullet reached the screen; onScreenSamples is the "
                + "separate, real viewport evidence computed with camera.WorldToViewportPoint against the "
                + "live main camera. The in-fire PNGs are the human-checkable artifact: their rows carry the "
                + "request frame and say so. Per-tick motion rows are published on the Motion axis alone. The "
                + "cross-peer id join is made against the authority's COMPLETE enemy-id set for the window "
                + "(hostCreatedIds: the union of the product's own published table over the sampled frames, "
                + "closed over this ticket's own parent/ring ids), never against this ticket's 1+32 ids "
                + "alone; the ticket's own ids keep their separate hostIds record, and the ids the client "
                + "never received are published as evidence rather than asserted, because the product "
                + "broadcasts at most 24 records per 0.05 s packet and a 33-bullet volley fired in one tick "
                + "cannot be held whole on the client.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("GatlingGull evidence serialization failed: "
                + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"),
            fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static List<Dictionary<string, object>> GatlingGullIdRows(List<uint> ids)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (uint id in ids) rows.Add(ChancebulonObject("worldId", id));
        return rows;
    }

    private int GatlingGullCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in gatlingGullInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }
}
