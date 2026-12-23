// #49: the original LeadMaidenSustain1 volley and the SpikeBullet wall-stop / re-aim it flies.
// Contract: docs/current/issue23-source-discovery-20261016.json (PRJ-ENEMY-LEADMAIDEN-SPIKE), shape
// copied from etg-test-lab/offline/Gameplay/RealPlayShotgrubManAttackInstance.cs (#50/#51).
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real LeadMaidenSustain1 script running on a real AIBulletBank;
//     the probe never constructs a SpikeBullet and never calls Fire itself. The root fires three waves
//     of twelve SpikeBullets, and each of those bullets is the SAME bullet that stops on the wall and
//     re-launches -- the original does not destroy one and create a second.
//   * the bank is discovered from the LIVE EnemyDatabase by the ENEMY's own entry name (`LeadMaiden`),
//     together with the bank key the original's own Bullet constructor leaves (null, which the
//     game's own BulletSpawnedHandler resolves to "default"). No GUID is guessed and no source default
//     is published as the prefab's value: the entry name, the resolved key and the prefab name are all
//     read off the live objects and published verbatim.
//   * the wall stop is the behaviour this ticket names, so a round in which no bullet really reached a
//     tile collision is recorded as a harness failure and is never read as a pass.
//   * every angle, count and tick asserted below is a quantity the original's own code decides from a
//     constant in decompiled/LeadMaidenSustain1.cs; the RANDOM parts (the root's RandomAngle start
//     phase, the insideUnitCircle target jitter and the Random.Range(6f, 9f) re-launch speed) are
//     MEASURED and published and are never compared against a fabricated value.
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
    private const string LeadMaidenInstanceId = "leadmaiden-wall-reaim";
    // The original's own constants (decompiled/LeadMaidenSustain1.cs: 78-97 and 19-53):
    //   NumWaves 3, NumBullets 12, delta 30f, Speed(10f), a 30-tick Wait between waves and a +10f
    //   phase step per wave; the SpikeBullet turns over 30 ticks, waits to m_fireTick, lerps over 30
    //   ticks with (float)i / 29f, re-launches at Random.Range(6f, 9f) and waits 180 ticks before it
    //   Vanishes. The target it re-aims at is PlayerPosition() + insideUnitCircle * 3f.
    private const int LeadMaidenIssue = 49;
    private const int LeadMaidenWaveCount = 3;
    private const int LeadMaidenWaveBullets = 12;
    private const int LeadMaidenVolleyLength = LeadMaidenWaveCount * LeadMaidenWaveBullets;
    private const float LeadMaidenDelta = 30f;
    private const float LeadMaidenWavePhaseStep = 10f;
    private const float LeadMaidenLaunchSpeed = 10f;
    private const int LeadMaidenTurnTicks = 30;
    private const int LeadMaidenReaimTicks = 30;
    private const int LeadMaidenPostRelaunchWait = 180;
    private const float LeadMaidenRelaunchMinimumSpeed = 6f;
    private const float LeadMaidenRelaunchMaximumSpeed = 9f;
    private const float LeadMaidenTargetJitter = 3f;
    // The two parameters of the original's own `new SpikeBullet(90 + (3 - i) * 30)`. The value each
    // bullet really carries is read off the live bullet's own m_fireTick and compared against this
    // formula in terms of the wave index this run MEASURED, never the other way round.
    private const int LeadMaidenFireTickBase = 90;
    private const int LeadMaidenFireTickStep = 30;
    // One round budget in real seconds. The root fires three waves 30 ticks apart and ends after its
    // own 90-tick tail; the bullets it fired live on afterwards, so a round must outlast the longest
    // bullet (a wall stop, a 30-tick turn, a wait to its own fire tick, a 30-tick re-aim, a re-launch
    // and the original's own 180-tick tail).
    private const float LeadMaidenRoundSeconds = 24f;
    private const int LeadMaidenMaxRounds = 4;
    // A round is 36 bullets, so per-tick rows are published for a bounded, named subset; the budget and
    // the per-bullet bound are both published so exactly how much of the volley carries per-tick
    // evidence is visible instead of implied.
    private const int LeadMaidenMotionShotBudget = 36;
    private const int LeadMaidenMotionRowLimit = 400;
    // 36 bullets per round is the worst case for one admitted round, and the wrapper admits -Groups
    // 1..64, so the id cap below is 64 * 36 = 2304 rounded up: a larger -Groups can never silently
    // truncate the client's replica list. Truncation is counted separately and reported through the
    // peersSync verdict, never as a silent drop.
    private const int LeadMaidenRemoteMaximumIds = 4096;
    private const int LeadMaidenRemoteMaximumSamples = 2400;
    private const int LeadMaidenInFireCaptureLimit = 3;
    private const float LeadMaidenInFireCaptureSpacing = 12f;
    // The angle tolerance the mirrored formulas are scored with. Both sides of every mirror below are
    // evaluated in the same tick from the same live bullet, so this only absorbs float rounding.
    private const float LeadMaidenAngleTolerance = .05f;

    private bool LeadMaidenMode
    {
        get { return projectileInstanceId == LeadMaidenInstanceId; }
    }

    // One per-tick row of a real SpikeBullet. Every field is read off the live bullet in the same tick,
    // including aimDirection (the original's own Bullet.AimDirection) and the live animator state the
    // ticket names.
    private sealed class LeadMaidenSample
    {
        public int tick;
        public float x, y, direction, speed;
        public float aimDirection;
        public bool surviveTiles;
        public bool spritePlaying;
        public string spriteClip;
    }

    // One real SpikeBullet, from the Fire the root script made to the end the game gave it.
    private sealed class LeadMaidenBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public int wave, ordinal;
        // The root script's own Tick when this bullet was fired. The twelve bullets of one wave are all
        // fired inside a single Fire loop, so they share it; the round checks that they do.
        public int waveRootTick = -1;
        public int spawnTick = -1, endTick = -1, sampledTicks, samples;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components, termination, nativeTermination;
        public int spriteId;
        public float direction, speed, damage, width, height;
        public Vector2 origin;
        public bool rendererEnabled, hitsPlayer, hitsTiles, sampled;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public List<LeadMaidenSample> motion = new List<LeadMaidenSample>();
        // The original's own `new SpikeBullet(90 + (3 - i) * 30)` argument, read off the live bullet's
        // private field rather than assumed from the wave loop.
        public bool fireTickReadable;
        public int fireTick = -1;
        // The SpikeBullet's own OnCollision, observed where the original really runs it.
        public bool collisionSeen, collisionIsTile, collisionOnRigidbody;
        public int collisionTick = -1;
        public float collisionNormal;
        public int collisionType = -1;
        public string collisionOther;
        public float speedAtCollision;
        // The script's own stored m_hitNormal, read from the live bullet after the collision.
        public bool hitNormalReadable;
        public float hitNormal;
        // The wall stop: the first tick the bullet's Speed really read 0.
        public int stopTick = -1;
        public float speedBeforeStop;
        // The 30-tick turn to the wall normal, as the contiguous run of real direction changes.
        public int turnStartTick = -1, turnEndTick = -1, turnTicks;
        public float turnStartDirection, turnEndDirection, turnWorstResidual;
        // The 30-tick re-aim lerp to the live AimDirection. The original evaluates
        // LerpAngle(startDirection, AimDirection, (float)i / 29f) with i = 0..29, so the run is anchored
        // on the re-launch tick it must precede by exactly thirty ticks.
        public int reaimStartTick = -1, reaimEndTick = -1, reaimTicks;
        public float reaimStartDirection, reaimEndDirection, reaimWorstResidual, reaimFinalAimError;
        public int relaunchTick = -1;
        public float relaunchSpeed, relaunchDirection, relaunchAimDirection;
        // The position and the player position the same live tick carried, latched with the re-launch so
        // the bound below is a function of that tick's real geometry in both measurements.
        public float relaunchX, relaunchY, relaunchPlayerX, relaunchPlayerY;
        public float relaunchAimError, relaunchAimBound;
        public bool surviveTilesBeforeRelaunch, surviveTilesAfterRelaunch;
        // The original plays its sprite animator for the re-aim and resets it afterwards; both ends are
        // read from the live animator, never inferred from the source text.
        public bool animatorPlayingSeen, animatorResetSeen;
        public int animatorPlayTick = -1;
        public string animatorClip;
        // Whether this bullet really completed the whole path the ticket names.
        public bool wallStopped, relaunched, vanished, pathComplete;
        // The script's own Vanish() really ran. This is NOT the same evidence as DestroyType.DieInAir:
        // Bullet.Vanish goes DestroyBullet -> Projectile.DieInAir, but so does Projectile.HandleRange's
        // range-exhaustion end, which the original script never asked for. Only the
        // AIBulletBank.DestroyBullet hook separates them, so the terminal 180-tick wait is scored against
        // this flag and never against DieInAir alone.
        public bool scriptVanishSeen;
    }

    private sealed class LeadMaidenRound
    {
        public int round, seed;
        public bool volleyDeployed;
        public List<LeadMaidenBullet> bullets = new List<LeadMaidenBullet>();
    }

    // One real hit: the game's own damage landing on a player, latched at Projectile.HandleDamage and
    // only counted once the player's own HealthHaver really takes the call.
    private sealed class LeadMaidenHit
    {
        public uint worldId;
        public string peer;
        public float damage, requestedDamage, configuredDamage;
        public int tick, round, count;
    }

    private sealed class LeadMaidenPendingHit
    {
        public Projectile projectile;
        public HealthHaver healthHaver;
        public float healthBefore;
        public PlayerController player;
        // The driver's own record for this bullet. The product publishes hostProjectileIds lazily, so a
        // hit can land in the window between the spawn and the id being resolvable; carrying the record
        // lets RecordLeadMaidenHit fall back to the id the driver has already tracked instead of counting
        // a real hit on this ticket's own bullet as "belonging to no replicated id".
        public LeadMaidenBullet record;
    }

    // One HandleDamage that latched on a peer but whose ApplyDamage never produced a health drop. It is
    // published so the two peers' damage application can be compared by world id; no verdict is drawn
    // from it, because whether the client re-applies damage is the product's question.
    private sealed class LeadMaidenUnapplied
    {
        public uint worldId;
        public string peer;
        public float requestedDamage, landed;
        public bool healthDeltaReadable;
        public int tick;
    }

    private readonly Dictionary<Bullet, LeadMaidenBullet> leadMaidenBullets = new Dictionary<Bullet, LeadMaidenBullet>();
    // The same records keyed by Projectile. Projectile.HandleDamage hands out the Projectile, not the
    // Bullet, so this is what lets the damage latch recognise one of THIS ticket's bullets.
    private readonly Dictionary<Projectile, LeadMaidenBullet> leadMaidenBulletsByProjectile =
        new Dictionary<Projectile, LeadMaidenBullet>();
    private readonly Dictionary<Transform, LeadMaidenRound> leadMaidenSources = new Dictionary<Transform, LeadMaidenRound>();
    private readonly List<LeadMaidenRound> leadMaidenRounds = new List<LeadMaidenRound>();
    private readonly List<GameObject> leadMaidenSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> leadMaidenChecks = new List<Dictionary<string, object>>();
    private readonly List<string> leadMaidenBankScan = new List<string>();
    private readonly List<LeadMaidenHit> leadMaidenHits = new List<LeadMaidenHit>();
    private readonly List<LeadMaidenUnapplied> leadMaidenUnappliedHits = new List<LeadMaidenUnapplied>();
    private readonly List<LeadMaidenPendingHit> leadMaidenPendingHits = new List<LeadMaidenPendingHit>();
    private BulletScriptSource leadMaidenInitializing;
    private LeadMaidenRound leadMaidenPendingRound;
    // The root script's own Tick at the Fire call that is running right now, recorded by the Fire
    // prefix and consumed by the spawn event that same call raises.
    private Bullet leadMaidenFiringRoot;
    private int leadMaidenFiringTick = -1;
    private AIActor leadMaidenActor;
    private AIActor leadMaidenPrefabToSpawn;
    private AIBulletBank leadMaidenBank;
    private string leadMaidenMatchedEntry, leadMaidenHarnessReason, leadMaidenEntryStem;
    private int leadMaidenBankMatches, leadMaidenBankScanned, leadMaidenBankNoHealth, leadMaidenEntryExactMatches;
    private bool leadMaidenRunning, leadMaidenMotion, leadMaidenValidated, leadMaidenPassed, leadMaidenHarnessFailed;
    private bool leadMaidenUncovered;
    private readonly List<string> leadMaidenUncoveredItems = new List<string>();
    private readonly List<string> leadMaidenUncoveredGroups = new List<string>();
    // A per-bullet LEGITIMATE early end, which the ticket's own acceptance item 7 demands be recorded
    // separately and NOT scored as the lifetime ("碰撞提前结束单独记录，不当成寿命"). It is kept apart
    // from leadMaidenUncovered: an early end is a fact of this bullet's real flight through the arena,
    // not a required condition the arena failed to produce, so it is published as evidence and does not
    // by itself make the run reach no verdict. build/native49b/native49c recorded 7 of these on 36
    // bullets while 33 completed the full path, which is exactly the split the ticket describes.
    private readonly List<string> leadMaidenEarlyExits = new List<string>();
    private int leadMaidenUnbound, leadMaidenDuplicates, leadMaidenRoundsRun, leadMaidenMotionBudgetSkipped;
    private int leadMaidenNotWallStopped, leadMaidenRigidbodyEnded, leadMaidenPathComplete;
    private float leadMaidenStarted, leadMaidenObservedSeconds;
    private readonly Dictionary<string, List<Dictionary<string, object>>> leadMaidenGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> leadMaidenUnobserved = new List<string>();
    private readonly List<string> leadMaidenGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> leadMaidenRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> leadMaidenHostIds = new List<uint>();
    private readonly List<uint> leadMaidenRemoteIdCapDroppedIds = new List<uint>();
    private int leadMaidenRemoteReceived, leadMaidenRemoteMissingProjectile, leadMaidenRemoteMissingSprite;
    private int leadMaidenRemoteRendererDisabled, leadMaidenRemoteOnScreen, leadMaidenRemoteSampled;
    private int leadMaidenRemoteRowsDropped;
    private int leadMaidenNonFiniteMeasurements;
    private int leadMaidenWindowFrames, leadMaidenWindowBulletFrames, leadMaidenWindowPeakBullets;
    private bool leadMaidenVolleyCoveredWindow;
    private readonly List<Dictionary<string, object>> leadMaidenInFireCaptures = new List<Dictionary<string, object>>();
    private float leadMaidenNextCaptureAt;
    private bool leadMaidenSawRoomCameraCertificate;
    private int leadMaidenCameraFixtureFrames, leadMaidenCameraNativeFrames;
    private bool leadMaidenCaptureRequested;
    private int leadMaidenCaptureFailed;
    private int leadMaidenHitUnbound, leadMaidenHitNotApplied, leadMaidenApplyDepth, leadMaidenHitReentrantCalls, leadMaidenHitUnlatched;
    private string leadMaidenGroup = "objectExists";

    private static readonly FieldInfo LeadMaidenFireTickField =
        AccessTools.Field(typeof(LeadMaidenSustain1.SpikeBullet), "m_fireTick");
    private static readonly FieldInfo LeadMaidenHitNormalField =
        AccessTools.Field(typeof(LeadMaidenSustain1.SpikeBullet), "m_hitNormal");

    private void InstallLeadMaidenDiagnostics(Harmony observation)
    {
        if (!LeadMaidenMode) return;
        leadMaidenMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // Bind each BulletScriptSource to the round it belongs to. BulletScriptSource.Initialize assigns
        // RootTransform before it calls Bullet.Initialize, so this read-only prefix sees the source
        // transform; the script's own Top() then runs on its first tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenBeforeInitialize"));
        // The root's own Tick at each Fire. The SpikeBullet constructor argument and the wave spacing are
        // the root's own decisions, and its Tick is the clock they were made on.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenBeforeTermination"));
        // The original's own collision handler, observed where the game really runs it: this is the wall
        // stop the ticket names, read from the original's own method rather than inferred from a later
        // absence of motion.
        observation.Patch(AccessTools.Method(typeof(LeadMaidenSustain1.SpikeBullet), "OnCollision",
                new Type[] { typeof(CollisionData) }),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenAfterCollision"));
        // Installed in both measurements: the product removes a destroyed projectile from its id map, so
        // a Performance run that only read the id at termination could find nothing and publish 0.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenAfterTick"));
        // The collision flags only say a projectile was configured to be able to hit a player. This is
        // where the game's own damage really lands on one. The latch MUST be a prefix: HandleDamage calls
        // rigidbody.healthHaver.ApplyDamage and only returns afterwards, so a postfix would create the
        // latch after the very application it is meant to catch.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenBeforeHandleDamage"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "LeadMaidenAfterApplyDamage"));
    }

    public static void LeadMaidenBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody, PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.leadMaidenRunning || __instance == null || player == null || rigidbody == null) return;
        // HandleDamage runs for EVERY projectile the game resolves while this entry is live, so the latch
        // has to be limited to this ticket's own bullets. Without it an unrelated projectile landing on a
        // player during the window becomes a pending hit with no LeadMaiden world id, and
        // RecordLeadMaidenHit then counts it as hitUnbound. build/native49g measured exactly that
        // (hitUnbound=1 while both peers still PASSed their own checks); the ticket's claim is about ITS
        // SpikeBullets' damage, so a foreign projectile must not enter the accounting at all.
        LeadMaidenBullet own;
        if (!p.leadMaidenBulletsByProjectile.TryGetValue(__instance, out own)) return;
        p.leadMaidenPendingHits.Add(new LeadMaidenPendingHit {
            projectile = __instance,
            record = own,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth(),
            player = player
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage. The match is CALL-SCOPED, not "newest latch on this HealthHaver", because
    // ApplyDamageDirectional runs OnLostArmor/OnDamaged/OnHealthChanged/death callbacks in the middle of
    // its own subtraction and any of them can re-enter ApplyDamage on the same HealthHaver.
    public static void LeadMaidenAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.leadMaidenRunning || __instance == null) return;
        if (p.leadMaidenApplyDepth > 0) { p.leadMaidenHitReentrantCalls++; return; }
        p.leadMaidenApplyDepth++;
        int match = -1;
        for (int i = p.leadMaidenPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.leadMaidenPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0) { p.leadMaidenApplyDepth--; p.leadMaidenHitUnlatched++; return; }
        LeadMaidenPendingHit pending = p.leadMaidenPendingHits[match];
        p.leadMaidenPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.leadMaidenApplyDepth--;
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f) p.RecordLeadMaidenHit(pending.projectile, landed, damage, pending.record);
        else { p.leadMaidenHitNotApplied++; p.RecordLeadMaidenUnappliedHit(pending.projectile, damage, landed, finite, pending.record); }
    }

    private void RecordLeadMaidenUnappliedHit(Projectile projectile, float requestedDamage, float landed, bool finite, LeadMaidenBullet record)
    {
        uint id = projectile == null ? 0 : LeadMaidenProjectileId(projectile);
        if (id == 0 && record != null) id = record.worldId;   // same lazy-id fallback as RecordLeadMaidenHit
        LeadMaidenUnapplied unapplied = new LeadMaidenUnapplied
        {
            worldId = id,
            peer = role,
            requestedDamage = requestedDamage,
            landed = finite ? landed : float.NaN,
            healthDeltaReadable = finite,
            tick = projectile != null && projectile.braveBulletScript != null
                && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
                : Time.frameCount
        };
        leadMaidenUnappliedHits.Add(unapplied);
        Log("LEADMAIDEN-UNAPPLIED-HIT peer=" + role + " worldId=" + id + " tick=" + unapplied.tick
            + " requested=" + requestedDamage
            + " landed=" + (finite ? landed.ToString(CultureInfo.InvariantCulture) : "unreadable"));
    }

    private void RecordLeadMaidenHit(Projectile projectile, float appliedDamage, float requestedDamage, LeadMaidenBullet record)
    {
        uint id = LeadMaidenProjectileId(projectile);
        // The product publishes its projectile ids lazily, so a real hit can land before the map entry
        // the driver reads is resolvable. The bullet was already matched to one of THIS ticket's records
        // at latch time, so fall back to the id that record already tracked -- never to zero, which would
        // report a genuine hit on this ticket's own bullet as belonging to no replicated id.
        if (id == 0 && record != null) id = record.worldId;
        if (id == 0) { leadMaidenHitUnbound++; return; }
        int round = leadMaidenRounds.Count == 0 ? -1 : leadMaidenRounds[leadMaidenRounds.Count - 1].round;
        LeadMaidenHit hit = null;
        foreach (LeadMaidenHit candidate in leadMaidenHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new LeadMaidenHit {
                worldId = id, peer = role, damage = appliedDamage, requestedDamage = requestedDamage,
                configuredDamage = LeadMaidenProjectileDamage(projectile), round = round
            };
            leadMaidenHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        if (hit.tick <= 0) hit.tick = role == "A" && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick : Time.frameCount;
    }

    private static float LeadMaidenProjectileDamage(Projectile projectile)
    {
        if (projectile == null || projectile.baseData == null) return 0f;
        return projectile.baseData.damage;
    }

    public static void LeadMaidenBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.leadMaidenRunning || p.leadMaidenInitializing == null || p.leadMaidenPendingRound == null) return;
        if (__instance.GetType() != typeof(LeadMaidenSustain1)) return;
        p.leadMaidenSources[p.leadMaidenInitializing.transform] = p.leadMaidenPendingRound;
        p.leadMaidenPendingRound = null;
    }

    public static void LeadMaidenBeforeFire(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.leadMaidenRunning) return;
        p.leadMaidenFiringRoot = __instance;
        p.leadMaidenFiringTick = __instance == null ? -1 : __instance.Tick;
    }

    public static void LeadMaidenAfterFire()
    {
        if (instance == null) return;
        instance.leadMaidenFiringRoot = null;
        instance.leadMaidenFiringTick = -1;
    }

    public static void LeadMaidenBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordLeadMaidenTermination(deadBullet, "script_vanish");
    }

    public static void LeadMaidenBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordLeadMaidenTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    // The original's own OnCollision body, read after it ran. The wall stop is exactly this call: Speed
    // is set to 0 there, m_hitNormal is set from the collision normal, and the early Vanish fires only
    // when the collision really had another rigidbody.
    public static void LeadMaidenAfterCollision(LeadMaidenSustain1.SpikeBullet __instance, CollisionData tileCollision)
    {
        RealPlayProbe p = instance;
        LeadMaidenBullet record;
        if (p == null || __instance == null || !p.leadMaidenRunning) return;
        if (tileCollision == null || !p.leadMaidenBullets.TryGetValue(__instance, out record)) return;
        record.collisionSeen = true;
        record.collisionTick = __instance.Tick;
        record.collisionNormal = tileCollision.Normal.ToAngle();
        record.collisionType = (int)tileCollision.collisionType;
        record.collisionIsTile = tileCollision.collisionType == CollisionData.CollisionType.TileMap;
        record.collisionOther = tileCollision.OtherRigidbody == null ? null : tileCollision.OtherRigidbody.name;
        record.collisionOnRigidbody = tileCollision.OtherRigidbody != null;
        record.speedAtCollision = __instance.Speed;
        p.ReadLeadMaidenHitNormal(record);
        p.Log("LEADMAIDEN-COLLISION wave=" + record.wave + " ordinal=" + record.ordinal
            + " tick=" + record.collisionTick + " type=" + tileCollision.collisionType
            + " normal=" + record.collisionNormal.ToString("F4", CultureInfo.InvariantCulture)
            + " speedAfter=" + record.speedAtCollision.ToString("F4", CultureInfo.InvariantCulture)
            + " other=" + (record.collisionOther ?? "tilemap"));
    }

    // The script's own stored m_hitNormal, read off the live bullet after its collision handler ran.
    private void ReadLeadMaidenHitNormal(LeadMaidenBullet record)
    {
        if (record == null || record.hitNormalReadable || LeadMaidenHitNormalField == null || record.bullet == null) return;
        try
        {
            object value = LeadMaidenHitNormalField.GetValue(record.bullet);
            if (value == null) return;
            record.hitNormal = (float)value;
            record.hitNormalReadable = true;
        }
        catch (Exception) { }
    }

    private void ReadLeadMaidenFireTick(LeadMaidenBullet record)
    {
        if (record == null || record.fireTickReadable || LeadMaidenFireTickField == null || record.bullet == null) return;
        try
        {
            object value = LeadMaidenFireTickField.GetValue(record.bullet);
            if (value == null) return;
            record.fireTick = (int)value;
            record.fireTickReadable = true;
        }
        catch (Exception) { }
    }

    private void RecordLeadMaidenTermination(Bullet bullet, string reason)
    {
        LeadMaidenBullet record;
        if (!leadMaidenRunning || bullet == null || !leadMaidenBullets.TryGetValue(bullet, out record)) return;
        RefreshLeadMaidenId(record);
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the script_vanish marker
        // and a genuine collision end both arrive here. Only the native DestroyType can tell them apart,
        // so it is recorded on its own and always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            record.nativeTermination = reason.Substring("native_termination:".Length);
            record.termination = reason;
        }
        // The script's own Vanish() is the ONLY caller of AIBulletBank.DestroyBullet for this bullet, so
        // this hook is what separates the original's terminal wait from the engine's range exhaustion --
        // both of which reach HandleBulletDestruction as DestroyType.DieInAir.
        if (reason == "script_vanish") record.scriptVanishSeen = true;
        if (record.endTick < 0)
        {
            record.endTick = bullet.Tick;
            if (record.termination == null) record.termination = reason;
        }
        ReadLeadMaidenHitNormal(record);
    }

    private void OnLeadMaidenSpawned(Bullet bullet, Projectile projectile)
    {
        if (!leadMaidenRunning || bullet == null || projectile == null) return;
        if (leadMaidenBullets.ContainsKey(bullet)) { leadMaidenDuplicates++; return; }
        // The root and the spikes are both declared inside LeadMaidenSustain1, so the class the original
        // itself instantiates is what separates them -- never a name in the source text.
        if (bullet.GetType() != typeof(LeadMaidenSustain1.SpikeBullet)) { leadMaidenUnbound++; return; }
        LeadMaidenRound round = null;
        if (bullet.RootTransform != null) leadMaidenSources.TryGetValue(bullet.RootTransform, out round);
        if (round == null) { leadMaidenUnbound++; return; }
        AIBulletBank.Entry bankEntry = leadMaidenBank == null ? null : leadMaidenBank.GetBullet(LeadMaidenBankKeyOf(bullet));
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        LeadMaidenBullet record = new LeadMaidenBullet
        {
            bullet = bullet,
            projectile = projectile,
            ordinal = round.bullets.Count % LeadMaidenWaveBullets,
            wave = round.bullets.Count / LeadMaidenWaveBullets,
            waveRootTick = leadMaidenFiringTick,
            bankKey = LeadMaidenBankKeyOf(bullet),
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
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
        ReadLeadMaidenFireTick(record);
        // Per-tick rows are published for a bounded, named subset of the round; the budget and the
        // skipped count are published with them, and the sampling itself is gated on the Motion axis so
        // a Performance run records no per-tick trajectory at all (issue #64's two-axis rule).
        if (leadMaidenMotion)
        {
            int already = 0;
            foreach (LeadMaidenBullet other in round.bullets) if (other.sampled) already++;
            if (already < LeadMaidenMotionShotBudget) record.sampled = true;
            else leadMaidenMotionBudgetSkipped++;
        }
        round.bullets.Add(record);
        leadMaidenBullets.Add(bullet, record);
        leadMaidenBulletsByProjectile[projectile] = record;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (leadMaidenRunning && record.endTick < 0) record.endTick = bullet.Tick;
        };
        Log("LEADMAIDEN spawn round=" + round.round + " wave=" + record.wave + " ordinal=" + record.ordinal
            + " bank=" + record.bankKey + " type=" + bullet.GetType().FullName + " prefab=" + record.prefab
            + " size=" + record.width + "x" + record.height + " damage=" + record.damage
            + " direction=" + record.direction + " speed=" + record.speed
            + " player=" + record.hitsPlayer + " tiles=" + record.hitsTiles
            + " fireTick=" + (record.fireTickReadable ? record.fireTick.ToString(CultureInfo.InvariantCulture) : "unreadable")
            + " rootTick=" + record.waveRootTick);
        if (round.bullets.Count >= LeadMaidenVolleyLength) round.volleyDeployed = true;
    }

    // The bank key the game itself resolves for this bullet. `Bullet.BankName` is left null by the
    // original's own `new SpikeBullet(...)` (the constructor passes no bank name), and
    // AIBulletBank.BulletSpawnedHandler substitutes the literal "default" in exactly that case, so the
    // key published here is the key the game really used -- not the null field and not the prefab name.
    private static string LeadMaidenBankKeyOf(Bullet bullet)
    {
        return string.IsNullOrEmpty(bullet.BankName) ? "default" : bullet.BankName;
    }

    public static void LeadMaidenAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        LeadMaidenBullet record;
        if (p == null || !p.leadMaidenRunning
            || !p.leadMaidenBullets.TryGetValue(__instance, out record) || __instance.Destroyed) return;
        p.RefreshLeadMaidenId(record);
        if (record.hitNormalReadable || record.collisionSeen) p.ReadLeadMaidenHitNormal(record);
        // The wall stop and the re-launch are single latches, not per-tick rows: they are taken in BOTH
        // measurements -- the wall stop is the behaviour this ticket names and must be measurable under
        // load too -- while the per-tick row series below stays a Motion-axis-only record.
        if (record.collisionSeen && record.relaunchTick < 0
            && __instance.Tick > record.collisionTick && __instance.Speed > 0f)
        {
            record.relaunchTick = __instance.Tick;
            p.LatchLeadMaidenRelaunch(record, __instance);
        }
        if (!p.leadMaidenMotion || !record.sampled) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= record.sampledTicks) return;
        tk2dSpriteAnimator animator = record.projectile == null ? null : record.projectile.spriteAnimator;
        LeadMaidenSample sample = new LeadMaidenSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            aimDirection = __instance.AimDirection,
            surviveTiles = record.projectile != null && record.projectile.BulletScriptSettings != null
                && record.projectile.BulletScriptSettings.surviveTileCollisions,
            spritePlaying = animator != null && animator.Playing,
            spriteClip = animator == null || animator.CurrentClip == null ? null : animator.CurrentClip.name
        };
        record.motion.Add(sample);
        record.samples++;
        record.sampledTicks = tick;
        if (sample.spritePlaying && record.animatorPlayTick < 0)
        {
            record.animatorPlayTick = tick;
            record.animatorClip = sample.spriteClip;
            record.animatorPlayingSeen = true;
        }
        if (record.animatorPlayingSeen && !sample.spritePlaying) record.animatorResetSeen = true;
    }

    // The re-launch is a single event, so everything it is judged by is latched on the one tick it
    // really happened: the bullet's own position, direction, speed, the live AimDirection, the live
    // surviveTileCollisions setting and the player position its own BulletManager returned. Taken in
    // both measurements, so the Performance axis measures the same event the Motion axis does.
    private void LatchLeadMaidenRelaunch(LeadMaidenBullet record, Bullet bullet)
    {
        if (record == null || bullet == null) return;
        record.relaunchSpeed = bullet.Speed;
        record.relaunchDirection = bullet.Direction;
        record.relaunchAimDirection = bullet.AimDirection;
        record.relaunchX = bullet.Position.x;
        record.relaunchY = bullet.Position.y;
        if (bullet.BulletManager != null)
        {
            Vector2 player = bullet.BulletManager.PlayerPosition();
            record.relaunchPlayerX = player.x;
            record.relaunchPlayerY = player.y;
        }
        if (record.projectile != null && record.projectile.BulletScriptSettings != null)
            record.surviveTilesAfterRelaunch = record.projectile.BulletScriptSettings.surviveTileCollisions;
        LeadMaidenRelaunchBound(record);
    }

    private void RefreshLeadMaidenId(LeadMaidenBullet record)
    {
        if (record.worldId != 0 || record.projectile == null) return;
        record.worldId = LeadMaidenProjectileId(record.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns hostProjectileIds
    // and the client owns remoteProjectileIds. Reading the authority map on the client resolves nothing,
    // so the correct map is selected by role instead of hardcoding the authority's.
    private uint LeadMaidenProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void LeadMaidenCheck(bool passed, string name)
    {
        leadMaidenChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!leadMaidenGroups.TryGetValue(leadMaidenGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            leadMaidenGroups.Add(leadMaidenGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("LEADMAIDEN-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and never
    // folded into the pass/fail checks.
    private void LeadMaidenHarnessFailure(string reason)
    {
        leadMaidenHarnessFailed = true;
        if (leadMaidenHarnessReason == null) leadMaidenHarnessReason = reason;
        Log("LEADMAIDEN-HARNESS-FAILURE " + reason);
    }

    // The ticket's own acceptance item 7 requires a collision-caused early end to be recorded
    // separately and never scored as the lifetime, and item 8 requires the early Vanish on a rigidbody
    // collision to be asserted. Those ends are facts of a real flight through a real arena, not a
    // required condition the arena failed to produce, so they are published as evidence. This class of
    // end is the ORIGINAL'S OWN doing: `SpikeBullet.Top` clears surviveTileCollisions immediately before
    // the re-launch (decompiled/LeadMaidenSustain1.cs:49), which is exactly what lets the re-launched
    // bullet die on its next contact.
    private void LeadMaidenEarlyExit(LeadMaidenBullet record, string why)
    {
        leadMaidenEarlyExits.Add("wave " + record.wave + " ordinal " + record.ordinal
            + " tick " + record.endTick + " (" + (record.nativeTermination ?? "no native termination")
            + ") -- " + why);
        Log("LEADMAIDEN-EARLY-EXIT wave " + record.wave + " ordinal " + record.ordinal
            + " endTick " + record.endTick + " " + (record.nativeTermination ?? "none") + " -- " + why);
    }

    // An uncovered boundary is recorded by name and tied to the group whose required condition it was:
    // the ticket demands this behaviour, the arena did not produce it, so that group's verdict is false
    // and the run cannot read as a pass. It is still not a HARNESS failure -- nothing about the fixture
    // went wrong -- which is why it is kept apart from leadMaidenUnobserved.
    private void LeadMaidenUncovered(string name, string why)
    {
        leadMaidenUncovered = true;
        leadMaidenUncoveredItems.Add(name + " -- " + why);
        leadMaidenUncoveredGroups.Add(leadMaidenGroup + ": " + name);
        Log("LEADMAIDEN-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger than an uncovered one. "Uncovered" says the scenario the ticket
    // describes never came up; "unobserved" says an observation this harness was REQUIRED to take was
    // not taken. It is named with the group that needed it, it is published, and it makes the verdict
    // false: a missing observation must never read as a pass.
    private void LeadMaidenUnobserved(string group, string name, string why)
    {
        leadMaidenUnobserved.Add(group + ": " + name + " -- " + why);
        Log("LEADMAIDEN-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void LeadMaidenGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!leadMaidenGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            leadMaidenGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        leadMaidenChecks.Add(new Dictionary<string, object> { { "name", group + ": " + name }, { "passed", passed } });
        Log("LEADMAIDEN-GROUP-" + group + " " + passed + " " + name);
    }

    private bool LeadMaidenFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        leadMaidenNonFiniteMeasurements++;
        return false;
    }

    private Camera LeadMaidenCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool LeadMaidenOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f && viewport.y >= 0f && viewport.y <= 1f;
    }

    private static void LeadMaidenCameraGeometry(Camera camera, out float size, out float aspect, out Vector3 position)
    {
        size = camera == null ? 0f : camera.orthographicSize;
        aspect = camera == null ? 0f : camera.aspect;
        position = camera == null ? Vector3.zero : camera.transform.position;
    }

    // The per-frame sampler, called from the probe's own LateUpdate dispatch while this driver runs.
    private void ObserveLeadMaidenFrame()
    {
        if (!leadMaidenRunning) return;
        // The idle baseline (phase 1) and the post-round tail (phase 3) are deliberately not part of the
        // measured window; only the live-volley phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            leadMaidenWindowFrames++;
            leadMaidenWindowPeakBullets = Math.Max(leadMaidenWindowPeakBullets, alive);
            if (alive > 0) leadMaidenWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            leadMaidenSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) leadMaidenCameraFixtureFrames++;
            else leadMaidenCameraNativeFrames++;
        }
        Camera camera = LeadMaidenCamera();
        float size, aspect;
        Vector3 position;
        LeadMaidenCameraGeometry(camera, out size, out aspect, out position);
        foreach (LeadMaidenBullet record in leadMaidenBullets.Values)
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
            if (LeadMaidenOnScreen(camera, record.projectile.transform.position))
            {
                record.onScreenSamples++;
                if (record.firstOnScreenTick < 0) record.firstOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
                record.lastOnScreenTick = record.bullet == null ? 0 : record.bullet.Tick;
            }
        }
        if (role == "B") ObserveLeadMaidenReplicas(camera);
    }

    // Role B's real, by-id validation of the replicas it actually received. A replica whose Projectile is
    // not created yet (or already destroyed) is a genuine "not observed" state and is recorded as such,
    // never counted as a pass.
    private void ObserveLeadMaidenReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in leadMaidenRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    // The id cap is a driver budget, not a property of the product, so hitting it is
                    // recorded as a distinct truncation and answered by the peersSync verdict below. It
                    // must never be a silent skip: a truncated list read as complete is exactly how a
                    // fabricated "the client never received host id(s)" gap is manufactured.
                    if (leadMaidenRemoteRows.Count >= LeadMaidenRemoteMaximumIds)
                    {
                        leadMaidenRemoteRowsDropped++;
                        if (!leadMaidenRemoteIdCapDroppedIds.Contains(id)) leadMaidenRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    leadMaidenRemoteRows.Add(row);
                    leadMaidenRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    leadMaidenRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    leadMaidenRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) leadMaidenRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                leadMaidenRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                if (positions.Count < LeadMaidenRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y, "onScreen", LeadMaidenOnScreen(camera, world)));
                else leadMaidenRemoteRowsDropped++;
                if (LeadMaidenOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    leadMaidenRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("LEADMAIDEN replica observation error=" + error); }
    }

    // The in-fire capture is gated on the world really holding a projectile at the request frame, so a
    // burst can never photograph an empty arena.
    private bool LeadMaidenCaptureDue()
    {
        if (!leadMaidenRunning || leadMaidenInFireCaptures.Count >= LeadMaidenInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < leadMaidenNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureLeadMaidenInFire(string volleyTag)
    {
        if (!leadMaidenRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = LeadMaidenAliveIds();
        string name = "leadmaiden-fire-" + role + "-" + volleyTag + "-"
            + (leadMaidenInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        leadMaidenNextCaptureAt = Time.realtimeSinceStartup + LeadMaidenInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { leadMaidenCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        leadMaidenInFireCaptures.Add(row);
        leadMaidenCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("LEADMAIDEN capture error=" + error); leadMaidenCaptureFailed++; yield break; }
        Log("LEADMAIDEN-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = LeadMaidenFileHash(path); }
            catch (Exception) { }
        }
        else leadMaidenCaptureFailed++;
        Log("LEADMAIDEN-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string LeadMaidenFileHash(string path)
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

    private List<uint> LeadMaidenAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (LeadMaidenBullet record in leadMaidenBullets.Values)
                if (record.worldId != 0 && record.endTick < 0 && !ids.Contains(record.worldId)) ids.Add(record.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in leadMaidenRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // The bank key the original's own bullet constructor leaves. `new SpikeBullet(fireTick)` passes no
    // bank name, so Bullet.BankName stays null and the game's own BulletSpawnedHandler resolves the
    // literal "default" for it -- this is the key the discovery below has to find on a live prefab.
    private const string LeadMaidenBankKey = "default";

    // Bank discovery: LeadMaidenSustain1 has zero referencers in decompiled/, so the only honest way to
    // find the actor that carries it is to ask the live database. The name it is matched on is the
    // ENEMY's own name (`LeadMaiden`), never a hand-written GUID and never a source default; the bank
    // must really expose the key the original's own bullet resolves to, with a non-null BulletObject.
    // No GUID is published as the prefab's value. See LeadMaidenEntryStem for why the script class
    // name is the wrong key here.
    private bool DiscoverLeadMaidenBank(out string problem)
    {
        problem = null;
        leadMaidenBankScan.Clear();
        leadMaidenPrefabToSpawn = null;
        leadMaidenEntryStem = LeadMaidenEntryStem();
        List<KeyValuePair<string, AIActor>> exact = new List<KeyValuePair<string, AIActor>>();
        List<KeyValuePair<string, AIActor>> prefix = new List<KeyValuePair<string, AIActor>>();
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
            if (entry.name == null || entry.name.IndexOf(leadMaidenEntryStem, StringComparison.OrdinalIgnoreCase) < 0) continue;
            AIActor prefab;
            try { prefab = entry.GetPrefab<AIActor>(); }
            catch (Exception) { continue; }
            if (prefab == null || prefab.bulletBank == null) continue;
            // The original's own Top() dereferences the bank without a null check before it fires
            // anything, so a prefab without a health haver would only produce an NRE far from its cause.
            if (prefab.healthHaver == null) { leadMaidenBankNoHealth++; continue; }
            if (!LeadMaidenHasBankKey(prefab.bulletBank, LeadMaidenBankKey)) continue;
            if (String.Equals(entry.name, leadMaidenEntryStem, StringComparison.OrdinalIgnoreCase))
                exact.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
            else prefix.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        leadMaidenBankScanned = scanned;
        leadMaidenEntryExactMatches = exact.Count;
        // The exact stem wins; only when the live database carries no exact entry are the prefixed
        // variants considered, and then the lexicographically smallest one is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor.
        List<KeyValuePair<string, AIActor>> candidates = exact.Count > 0 ? exact : prefix;
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        leadMaidenBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab matching the enemy entry name '" + leadMaidenEntryStem
                + "' exposes the bank key " + LeadMaidenBankKey + " with a health haver.";
            return false;
        }
        for (int i = 0; i < candidates.Count; i++)
            leadMaidenBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        leadMaidenMatchedEntry = candidates[0].Key;
        leadMaidenPrefabToSpawn = candidates[0].Value;
        return true;
    }

    // The EnemyDatabase entry stem is the ENEMY's own name, which is NOT the script class name:
    // the script is `LeadMaidenSustain1` but the prefab is `LeadMaiden`
    // (`Assets/Data/Enemies/LeadMaiden.prefab`, guid cd4a4b7f612a4ba9a720b9f97c52f38c, per
    // docs/current/enemy-presentation-discovery-20261016-resources.json). Deriving the stem from
    // `typeof(LeadMaidenSustain1).Name` matched zero of the 257 live entries and failed the run as
    // FAIL_HARNESS on the first native attempt (build/native49a). The caller still filters by the
    // bank key the original really resolves and by a live health haver, and prefers an EXACT name
    // match, so a variant entry (e.g. LeadMaiden_Fridge) can never silently stand in for it.
    private const string LeadMaidenEnemyStem = "LeadMaiden";

    private static string LeadMaidenEntryStem()
    {
        return LeadMaidenEnemyStem;
    }

    private static bool LeadMaidenHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            // The comparison mirrors AIBulletBank.GetBullet's own, so the key accepted here is exactly the
            // key the game would resolve for the bullet the original fires.
            if (entry != null && entry.Name != null
                && String.Equals(entry.Name, key, StringComparison.OrdinalIgnoreCase)
                && entry.BulletObject != null) return true;
        return false;
    }

    // One round = one complete original 3x12 volley plus everything its own bullets do afterwards. The
    // seed is fixed before BulletScriptSource.Initialize; the volley itself is never cropped.
    private IEnumerator LeadMaidenFireRound(int round, int seed)
    {
        LeadMaidenRound run = new LeadMaidenRound { round = round, seed = seed };
        leadMaidenRounds.Add(run);
        GameObject obj = new GameObject("etgm-leadmaiden-source-" + round);
        leadMaidenSourceObjects.Add(obj);
        obj.transform.position = leadMaidenActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = leadMaidenBank;
        source.BulletScript = new BulletScriptSelector { scriptTypeName = typeof(LeadMaidenSustain1).AssemblyQualifiedName };
        leadMaidenInitializing = source;
        leadMaidenPendingRound = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { leadMaidenInitializing = null; leadMaidenPendingRound = null; }
        float until = Time.realtimeSinceStartup + LeadMaidenRoundSeconds;
        while (Time.realtimeSinceStartup < until)
        {
            bool complete = run.bullets.Count >= LeadMaidenVolleyLength;
            bool ended = true;
            foreach (LeadMaidenBullet record in run.bullets) if (record.endTick < 0) ended = false;
            if (complete && ended) break;
            if (LeadMaidenCaptureDue())
            {
                yield return StartCoroutine(CaptureLeadMaidenInFire("round"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            yield return null;
        }
        leadMaidenHitNotApplied += leadMaidenPendingHits.Count;
        leadMaidenPendingHits.Clear();
        leadMaidenRoundsRun = round + 1;
        Log("LEADMAIDEN round=" + round + " seed=" + seed + " bullets=" + run.bullets.Count
            + " wallStopped=" + LeadMaidenWallStoppedCount(run));
    }

    private static int LeadMaidenWallStoppedCount(LeadMaidenRound run)
    {
        int count = 0;
        foreach (LeadMaidenBullet record in run.bullets) if (record.wallStopped) count++;
        return count;
    }

    private IEnumerator LeadMaidenChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the leadmaiden entry");
            yield break;
        }
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            // The evidence's own `issue` field is read from this shared field, and the wrapper refuses
            // any peer whose issue is not this ticket's. build/native49b/49c left it at its 0 default and
            // the run was rejected by the wrapper AFTER both peers had already passed natively
            // (build/native49d: A 988 checks / 0 failed, B 14 / 0 failed, PASS on both) -- the ticket
            // number must be bound here exactly like the sibling drivers do.
            projectileInstanceIssue = LeadMaidenIssue;
            leadMaidenMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "leadmaiden fixture arena is not established");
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
            // The whole GameManager.AllPlayers set is raised, not just PrimaryPlayer. build/native49n ran
            // the Performance axis on the CLIENT and its observation window ended at frame 5072 / 40.5 s
            // while the authority's fourth round only spawned at 50.6 s: the client's own co-op character
            // still had its real 3 hearts, was downed by the volley, and its per-frame hook stopped
            // (its last window row is the same frame as the final spawn row). That is the fixture defect
            // already recorded for this family -- a PrimaryPlayer-only raise leaves the peer's own
            // character at real health. The shared helper re-scans AllPlayers every frame, which is what
            // actually covers a character the game creates through its own join path after this setup.
            // RequestFixtureHealth is the one entry point: it arms the shared per-frame path, which adopts
            // (capturing each player's real value) before it raises. The old direct capture raised once by
            // itself; the raise now lives only in the shared apply.
            RequestFixtureHealth();
            // The hit observation measures a real health DECREMENT, so every player must actually sit at
            // its maximum: ApplyDamageDirectional repairs an over-maximum health before any rejection
            // guard, and that repair would otherwise be read as a landed hit.
            foreach (PlayerController candidate in GameManager.Instance.AllPlayers)
            {
                if (candidate == null || candidate.healthHaver == null) continue;
                if (candidate.healthHaver.GetCurrentHealth() > candidate.healthHaver.GetMaxHealth() + .0001f)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "a player is above its health maximum, so a health "
                        + "repair could be mistaken for damage; the hit observation is not usable");
                    yield break;
                }
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // The source sits at the room centre, so the twelve directions of every wave each find real
            // tile walls at different distances and different incidence angles. The player stands well
            // clear of the source: a bullet that really hits the player is a legitimate early end (the
            // ticket names it) and is recorded as such, but it must not be the whole volley.
            Vector2 shooterPoint = center;
            Vector2 playerPoint = center + new Vector2(role == "A" ? -8f : -7f, -8f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverLeadMaidenBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + leadMaidenBankScanned);
                WriteLeadMaidenEvidence();
                yield break;
            }
            if (role == "A")
            {
                leadMaidenActor = AIActor.Spawn(leadMaidenPrefabToSpawn, shooterPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (leadMaidenActor == null || leadMaidenActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched leadmaiden actor/bank could not be spawned");
                    WriteLeadMaidenEvidence();
                    yield break;
                }
                if (leadMaidenActor.behaviorSpeculator != null) leadMaidenActor.behaviorSpeculator.enabled = false;
                if (leadMaidenActor.aiShooter != null) leadMaidenActor.aiShooter.enabled = false;
                leadMaidenActor.State = AIActor.ActorState.Normal;
                leadMaidenActor.IsGone = false;
                // The original script asks the bank for the player position, so the actor must really
                // have the live player as its target -- otherwise the aim direction is meaningless.
                leadMaidenActor.PlayerTarget = player;
                if (leadMaidenActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WriteLeadMaidenEvidence();
                    yield break;
                }
                leadMaidenBank = leadMaidenActor.bulletBank;
                leadMaidenBank.OnBulletSpawned += OnLeadMaidenSpawned;
                yield return Wait("LeadMaiden native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == leadMaidenActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("leadmaiden-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("leadmaiden-idle");
            BeginProjectileCasePhase(2);
            leadMaidenRunning = true;
            leadMaidenStarted = Time.realtimeSinceStartup;
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("leadmaiden-observers-ready");
            int roundsKept = 0, seedRound = 0;
            if (role == "A")
            {
                // Motion keeps one complete round; Performance runs the requested number of overlapping
                // rounds. Both are complete original 3x12 volleys -- nothing is cropped for a stress gain.
                int wanted = leadMaidenMotion ? 1 : Math.Max(1, requestedGroups);
                while (roundsKept < wanted && seedRound < LeadMaidenMaxRounds)
                {
                    yield return StartCoroutine(LeadMaidenFireRound(seedRound, 1000003 + seedRound * 7919));
                    LeadMaidenRound run = leadMaidenRounds[leadMaidenRounds.Count - 1];
                    if (run.bullets.Count >= LeadMaidenVolleyLength) roundsKept++;
                    seedRound++;
                    if (Time.realtimeSinceStartup < until && (roundsKept < wanted || leadMaidenMotion))
                        yield return new WaitForSeconds(1f);
                }
                // Fewer complete rounds than requested is a harness shortfall, not a weaker product
                // result: forcing the count later would let a run that asked for N pass on 1.
                if (roundsKept < wanted)
                    LeadMaidenHarnessFailure("only " + roundsKept + " of " + wanted
                        + " requested complete rounds fired three waves of twelve within " + seedRound
                        + " seeds; the seeds and spawns are in the evidence");
            }
            while (Time.realtimeSinceStartup < until)
            {
                // The game re-applies real health itself after a floor or session reset (and when a co-op
                // character initializes), so a raise made once at setup does not survive the window.
                // Re-asserted every frame, for every player, exactly like the shared instance path.
                InstanceApplyFixtureHealth();
                if (LeadMaidenCaptureDue())
                {
                    yield return StartCoroutine(CaptureLeadMaidenInFire("tail"));
                    continue;
                }
                // A round is a blocking coroutine: starting one near the deadline would push the volley
                // past the window both peers measure, so a re-fire only starts when a whole round fits.
                if (role == "A" && leadMaidenMotion
                    && (projectileCaseMap == null ? 0 : projectileCaseMap.Count) == 0
                    && seedRound < LeadMaidenMaxRounds
                    && Time.realtimeSinceStartup + LeadMaidenRoundSeconds < until)
                {
                    yield return StartCoroutine(LeadMaidenFireRound(seedRound, 1000003 + seedRound * 7919));
                    LeadMaidenRound more = leadMaidenRounds[leadMaidenRounds.Count - 1];
                    if (more.bullets.Count >= LeadMaidenVolleyLength) roundsKept++;
                    seedRound++;
                }
                yield return null;
            }
            leadMaidenObservedSeconds = Time.realtimeSinceStartup - leadMaidenStarted;
            leadMaidenVolleyCoveredWindow = leadMaidenWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateLeadMaiden();
            WriteLeadMaidenEvidence();
            yield return Barrier("leadmaiden-evidence");
            if (leadMaidenHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", leadMaidenHarnessReason ?? "leadmaiden harness did not produce a usable volley");
            else
                Check(leadMaidenPassed, "original LeadMaidenSustain1 SpikeBullet wall-stop observations recorded");
            yield return Barrier("leadmaiden-complete");
        }
        finally
        {
            leadMaidenRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (leadMaidenBank != null) leadMaidenBank.OnBulletSpawned -= OnLeadMaidenSpawned;
            foreach (LeadMaidenBullet record in leadMaidenBullets.Values)
                if (record.projectile != null) record.projectile.DieInAir();
            foreach (GameObject obj in leadMaidenSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (leadMaidenActor != null) UnityEngine.Object.Destroy(leadMaidenActor.gameObject);
            // Restores EVERY player the fixture raised to its own captured value, including any character
            // the game created after setup and this helper adopted mid-window.
            if (adjusted) InstanceRestoreFixtureHealth();
            WriteLeadMaidenEvidence();
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Phase reconstruction. Everything below is measured off the real per-tick samples; nothing is read
    // back out of the source text and nothing is assumed about the frame order the engine used.

    private static LeadMaidenSample LeadMaidenAt(LeadMaidenBullet record, int tick)
    {
        foreach (LeadMaidenSample sample in record.motion) if (sample.tick == tick) return sample;
        return null;
    }

    private static LeadMaidenSample LeadMaidenSampleBefore(LeadMaidenBullet record, int tick)
    {
        LeadMaidenSample best = null;
        foreach (LeadMaidenSample sample in record.motion)
            if (sample.tick < tick && (best == null || sample.tick > best.tick)) best = sample;
        return best;
    }

    // Rebuilds the phases of one bullet. The two facts the engine itself makes unambiguous are the tick
    // the original's own OnCollision ran (Speed becomes 0 there) and the tick the bullet's Speed became
    // non-zero again (the re-launch); both are latched live, so the facts that do not need a per-tick
    // series (the wall stop, the re-launch and whether the whole path completed) are decided here in
    // BOTH measurements, and only the per-tick phase boundaries are reconstructed from the sample series.
    private void LeadMaidenPhases(LeadMaidenBullet record)
    {
        record.wallStopped = record.collisionSeen && record.collisionIsTile && !record.collisionOnRigidbody;
        record.relaunched = record.relaunchTick >= 0;
        record.vanished = record.endTick >= 0;
        record.pathComplete = record.wallStopped && record.relaunched && record.vanished;
        if (record.motion.Count == 0) return;
        // The wall stop: the first sampled tick whose Speed really read 0.
        LeadMaidenSample previous = null;
        foreach (LeadMaidenSample sample in record.motion)
        {
            if (sample.speed <= 0f && record.stopTick < 0)
            {
                record.stopTick = sample.tick;
                record.speedBeforeStop = previous == null ? float.NaN : previous.speed;
            }
            previous = sample;
        }
        // The re-launch: the first sampled tick after the stop whose Speed is non-zero again. The latch
        // above already took it in both measurements; this only fills it in for a bullet whose samples
        // exist and whose latch never fired (a re-launch that happened before the first sample).
        if (record.stopTick >= 0 && record.relaunchTick < 0)
            foreach (LeadMaidenSample sample in record.motion)
                if (sample.tick > record.stopTick && sample.speed > 0f)
                {
                    record.relaunchTick = sample.tick;
                    LatchLeadMaidenRelaunch(record, record.bullet);
                    break;
                }
        record.relaunched = record.relaunchTick >= 0;
        // The original clears surviveTileCollisions immediately before it re-launches and sets it at the
        // very start of the spike's Top(), so both ends are read from the live projectile settings.
        if (record.relaunched)
        {
            LeadMaidenSample beforeRelaunch = LeadMaidenSampleBefore(record, record.relaunchTick);
            LeadMaidenSample atRelaunch = LeadMaidenAt(record, record.relaunchTick);
            if (beforeRelaunch != null) record.surviveTilesBeforeRelaunch = beforeRelaunch.surviveTiles;
            if (atRelaunch != null) record.surviveTilesAfterRelaunch = atRelaunch.surviveTiles;
        }
        // The 30-tick re-aim lerp sits immediately before the re-launch: i = 0..29 run on
        // relaunchTick - 30 .. relaunchTick - 1, and the original's own last silently-read
        // AimDirection is the one sampled on the final iteration.
        if (record.relaunched)
        {
            record.reaimEndTick = record.relaunchTick - 1;
            record.reaimStartTick = record.relaunchTick - LeadMaidenReaimTicks;
            LeadMaidenSample before = LeadMaidenSampleBefore(record, record.reaimStartTick);
            if (before != null)
            {
                record.reaimStartDirection = before.direction;
                float worst = 0f;
                int counted = 0;
                bool complete = true;
                for (int i = 0; i < LeadMaidenReaimTicks; i++)
                {
                    LeadMaidenSample sample = LeadMaidenAt(record, record.reaimStartTick + i);
                    if (sample == null) { complete = false; continue; }
                    float expected = LeadMaidenLerpAngle(record.reaimStartDirection, sample.aimDirection, (float)i / 29f);
                    float residual = Mathf.Abs(Mathf.DeltaAngle(sample.direction, expected));
                    if (!LeadMaidenFinite(residual)) { complete = false; continue; }
                    worst = Mathf.Max(worst, residual);
                    counted++;
                    if (i == LeadMaidenReaimTicks - 1)
                        record.reaimFinalAimError = Mathf.Abs(Mathf.DeltaAngle(sample.direction, sample.aimDirection));
                }
                record.reaimTicks = counted;
                record.reaimWorstResidual = counted == 0 ? float.NaN : worst;
                if (complete && counted == LeadMaidenReaimTicks)
                {
                    LeadMaidenSample last = LeadMaidenAt(record, record.reaimEndTick);
                    if (last != null) record.reaimEndDirection = last.direction;
                }
            }
        }
        // The 30-tick turn to the wall normal. The bullet's whole flight before the collision is dead
        // straight (the script never writes Direction while Speed > 0), so the first tick on which the
        // direction really differs from the previous sample IS the first iteration of the original's own
        // turn loop, and the sample before it carries the direction that loop started from. Anchoring on
        // the observed change instead of on the stop tick keeps this independent of whether the physics
        // collision lands in the same tick as the script's first MoveTowards write.
        LeadMaidenSample cursor = null;
        foreach (LeadMaidenSample sample in record.motion)
        {
            if (cursor == null) { cursor = sample; continue; }
            bool moved = Mathf.Abs(Mathf.DeltaAngle(cursor.direction, sample.direction)) > 1e-4f;
            if (record.turnStartTick < 0)
            {
                if (moved)
                {
                    record.turnStartTick = sample.tick;
                    record.turnStartDirection = cursor.direction;
                }
            }
            else if (!moved && record.turnEndTick < 0)
            {
                // The first sample that did not move again is the tick AFTER the loop's last iteration,
                // so the run of moving samples is [turnStartTick, turnEndTick - 1].
                record.turnEndTick = sample.tick;
            }
            cursor = sample;
        }
        if (record.turnStartTick >= 0 && record.turnEndTick < 0)
        {
            // The samples ran out while the direction was still changing, so the loop's own last
            // iteration was never observed. That is recorded as unresolved (turnTicks stays 0) and is
            // reported as uncovered, never filled in with an assumed length.
            record.turnEndTick = -1;
        }
        if (record.turnStartTick >= 0 && record.turnEndTick > record.turnStartTick)
        {
            record.turnTicks = record.turnEndTick - record.turnStartTick;
            LeadMaidenSample end = LeadMaidenAt(record, record.turnEndTick);
            record.turnEndDirection = end == null ? float.NaN : end.direction;
            // The whole turn is scored against a mirror of the original's own expression: the step is
            // AbsAngleBetween(m_hitNormal, Direction) / 30 taken once before the loop, and each tick
            // moves at most that step toward the normal.
            if (record.hitNormalReadable)
            {
                float step = BraveMathCollege.AbsAngleBetween(record.hitNormal, record.turnStartDirection) / 30f;
                float expected = record.turnStartDirection;
                float worst = 0f;
                for (int j = 0; j < record.turnTicks; j++)
                {
                    expected = LeadMaidenMoveTowardsAngle(expected, record.hitNormal, step);
                    LeadMaidenSample sample = LeadMaidenAt(record, record.turnStartTick + j);
                    if (sample == null) continue;
                    float residual = Mathf.Abs(Mathf.DeltaAngle(sample.direction, expected));
                    if (!LeadMaidenFinite(residual)) continue;
                    worst = Mathf.Max(worst, residual);
                }
                record.turnWorstResidual = worst;
            }
        }
        // Whether the bullet really reached the whole path the ticket names.
        record.pathComplete = record.wallStopped && record.relaunched && record.endTick >= 0;
        record.vanished = record.endTick >= 0;
    }

    // The original's own two angle helpers, mirrored read-only so a sample can be scored against the
    // formula the script really evaluates (Bullet.cs / Mathf semantics), never against a fitted curve.
    private static float LeadMaidenMoveTowardsAngle(float current, float target, float maxDelta)
    {
        return Mathf.MoveTowardsAngle(current, target, maxDelta);
    }

    private static float LeadMaidenLerpAngle(float a, float b, float t)
    {
        return Mathf.LerpAngle(a, b, t);
    }

    // The re-launch direction bound the original's own source guarantees: the target is
    // PlayerPosition() + insideUnitCircle * 3f, so the chosen direction can differ from the direction
    // straight at the player by no more than the angle a 3-unit disc subtends at the bullet's distance.
    // It is a bound the original promises, never a value it promises; the measured offset is published
    // beside it and is never compared against a fabricated number. Everything it reads is the re-launch
    // tick's own latched geometry, so it is the same measurement in both axes.
    private void LeadMaidenRelaunchBound(LeadMaidenBullet record)
    {
        if (record == null || record.relaunchTick < 0)
        {
            if (record != null) record.relaunchAimBound = float.NaN;
            return;
        }
        Vector2 position = new Vector2(record.relaunchX, record.relaunchY);
        Vector2 player = new Vector2(record.relaunchPlayerX, record.relaunchPlayerY);
        float distance = Vector2.Distance(position, player);
        record.relaunchAimError = Mathf.Abs(Mathf.DeltaAngle(record.relaunchDirection,
            (player - position).ToAngle()));
        record.relaunchAimBound = distance <= LeadMaidenTargetJitter
            ? 180f
            : Mathf.Asin(LeadMaidenTargetJitter / distance) * Mathf.Rad2Deg;
    }

    private void ValidateLeadMaiden()
    {
        leadMaidenHostIds.Clear();
        foreach (LeadMaidenRound round in leadMaidenRounds)
            foreach (LeadMaidenBullet record in round.bullets)
                if (record.worldId != 0 && !leadMaidenHostIds.Contains(record.worldId)) leadMaidenHostIds.Add(record.worldId);
        leadMaidenGroup = "objectExists";
        LeadMaidenCheck(role != "A" || leadMaidenRounds.Count > 0, "at least one complete original volley was recorded");
        LeadMaidenCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        LeadMaidenCheck(role != "A" || leadMaidenUnbound == 0, "every native spawn belonged to a recorded original source");
        LeadMaidenCheck(leadMaidenDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            // The client must not execute its own copy of the root script.
            LeadMaidenCheck(leadMaidenSources.Count == 0 && leadMaidenBullets.Count == 0,
                "client does not execute another original root");
            LeadMaidenPublishGroups();
            leadMaidenValidated = true;
            leadMaidenPassed = LeadMaidenAllChecks();
            return;
        }
        List<LeadMaidenRound> kept = new List<LeadMaidenRound>();
        foreach (LeadMaidenRound round in leadMaidenRounds)
            if (round.bullets.Count >= LeadMaidenVolleyLength) kept.Add(round);
        if (kept.Count == 0)
        {
            LeadMaidenHarnessFailure("all " + leadMaidenRoundsRun + " recorded seeds fired fewer than "
                + LeadMaidenVolleyLength + " bullets; the seeds and spawns are in the evidence");
            leadMaidenValidated = true;
            return;
        }
        foreach (LeadMaidenRound round in kept)
        {
            LeadMaidenValidateRound(round);
            foreach (LeadMaidenBullet record in round.bullets) LeadMaidenValidateBullet(record, round);
        }
        // The behaviour this ticket names is the wall stop. A round in which nothing reached a real tile
        // collision never exercised it, so the run is a harness failure and is never read as a pass.
        if (leadMaidenPathComplete == 0)
        {
            LeadMaidenHarnessFailure("no bullet in any recorded round reached a real tile collision and "
                + "completed the original's stop/turn/re-aim/re-launch path (notWallStopped="
                + leadMaidenNotWallStopped + ", rigidbodyEnded=" + leadMaidenRigidbodyEnded + ")");
            LeadMaidenUncovered("a SpikeBullet that really stopped on a wall and re-launched",
                "no bullet in any recorded round both reached a tile collision and was seen to re-launch");
        }
        LeadMaidenPublishGroups();
        leadMaidenValidated = true;
        leadMaidenPassed = LeadMaidenAllChecks();
    }

    // The round's own geometry, which is the ticket's 3x12 spawn pattern: twelve bullets per wave at the
    // original's own 30-degree spacing, three waves whose start phase steps by the original's own +10
    // degrees, fired from one source in one Fire loop per wave.
    private void LeadMaidenValidateRound(LeadMaidenRound round)
    {
        leadMaidenGroup = "objectExists";
        string tag = " round " + round.round;
        LeadMaidenCheck(round.bullets.Count == LeadMaidenVolleyLength,
            "complete original volley of three waves of twelve (" + round.bullets.Count + ")" + tag);
        for (int wave = 0; wave < LeadMaidenWaveCount; wave++)
        {
            List<LeadMaidenBullet> bullets = new List<LeadMaidenBullet>();
            foreach (LeadMaidenBullet record in round.bullets) if (record.wave == wave) bullets.Add(record);
            if (bullets.Count != LeadMaidenWaveBullets)
            {
                LeadMaidenUncovered("wave " + wave + " carries the original's own twelve bullets" + tag,
                    "the wave holds " + bullets.Count + " recorded bullets");
                continue;
            }
            // The twelve bullets of one wave are fired inside a single Fire loop, so the root's own Tick
            // is the same for all of them. That is a fact of the original's own loop, not an assumption.
            bool shared = true;
            foreach (LeadMaidenBullet record in bullets)
                if (record.waveRootTick != bullets[0].waveRootTick) shared = false;
            LeadMaidenCheck(shared, "wave " + wave + " was fired inside one original Fire loop (rootTick "
                + bullets[0].waveRootTick + ")" + tag);
            for (int j = 0; j < bullets.Count; j++)
            {
                LeadMaidenBullet record = bullets[j];
                float gap = j == 0
                    ? Mathf.Abs(Mathf.DeltaAngle(bullets[bullets.Count - 1].direction, record.direction))
                    : Mathf.Abs(Mathf.DeltaAngle(bullets[j - 1].direction, record.direction));
                // The original steps by exactly `delta = 30f` between consecutive Fire calls, including
                // the wrap from the twelfth back to the first.
                LeadMaidenCheck(Mathf.Abs(gap - LeadMaidenDelta) < LeadMaidenAngleTolerance,
                    "bullet " + j + " of wave " + wave + " is exactly the original's " + LeadMaidenDelta
                    + " degrees from its predecessor (" + gap + ")" + tag);
                // The wave's start phase is the previous wave's plus exactly 10f. The start phase itself
                // is RandomAngle(), so it is MEASURED and published, never asserted.
                if (wave > 0)
                {
                    LeadMaidenBullet reference = null;
                    foreach (LeadMaidenBullet candidate in round.bullets)
                        if (candidate.wave == wave - 1 && candidate.ordinal == record.ordinal) reference = candidate;
                    if (reference == null)
                        LeadMaidenUncovered("wave " + wave + " start phase steps by the original's own 10 degrees" + tag,
                            "wave " + (wave - 1) + " has no bullet at ordinal " + record.ordinal + " to compare against");
                    else
                        LeadMaidenCheck(Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(reference.direction, record.direction))
                            - LeadMaidenWavePhaseStep) < LeadMaidenAngleTolerance,
                            "bullet " + record.ordinal + " of wave " + wave + " is the original's own "
                            + LeadMaidenWavePhaseStep + " degrees past the same ordinal of wave " + (wave - 1)
                            + " (" + Mathf.Abs(Mathf.DeltaAngle(reference.direction, record.direction)) + ")" + tag);
                }
                // The original's own `new SpikeBullet(90 + (3 - i) * 30)`, checked against the wave index
                // this run MEASURED rather than against a value this driver placed. The source's `i` IS the
                // wave index (0..2), so the expression is 90 + (3 - wave) * 30 -- wave 0 carries the fire
                // tick 180, wave 1 the 150, wave 2 the 120. build/native49b measured exactly 180/150/120 on
                // all 36 bullets; the earlier `(WaveCount - 1 - wave)` form was off by one whole wave and
                // reported those 36 correct readings as failures.
                int expected = LeadMaidenFireTickBase + (LeadMaidenWaveCount - wave) * LeadMaidenFireTickStep;
                if (!record.fireTickReadable)
                    LeadMaidenUnobserved("objectExists", "the bullet's own m_fireTick on wave " + wave + tag,
                        "the original's private m_fireTick field was not readable on the live bullet");
                else
                    LeadMaidenCheck(record.fireTick == expected,
                        "wave " + wave + " carries the original's own SpikeBullet(" + expected + ") fire tick ("
                        + record.fireTick + ")" + tag);
            }
        }
        // The original waits 30 ticks between waves on the ROOT's own clock. Read from the root's own
        // Tick at each wave's Fire, so it measures the script's own pacing rather than frame timing.
        for (int wave = 1; wave < LeadMaidenWaveCount; wave++)
        {
            int previous = -1, current = -1;
            foreach (LeadMaidenBullet record in round.bullets)
            {
                if (record.wave == wave - 1 && previous < 0) previous = record.waveRootTick;
                if (record.wave == wave && current < 0) current = record.waveRootTick;
            }
            if (previous < 0 || current < 0)
                LeadMaidenUncovered("the original's own 30-tick wait between waves" + tag,
                    "the root's own Tick at wave " + (wave - 1) + " and wave " + wave + " was not recorded");
            else
                LeadMaidenCheck(Math.Abs((current - previous) - 30) <= 1,
                    "wave " + wave + " was fired " + (current - previous) + " root ticks after wave " + (wave - 1)
                    + ", the original's own 30-tick wait" + tag);
        }
    }

    // One real SpikeBullet. Everything asserted from here to the end of the method is either a constant
    // in decompiled/LeadMaidenSustain1.cs or a value this run measured.
    private void LeadMaidenValidateBullet(LeadMaidenBullet record, LeadMaidenRound round)
    {
        leadMaidenGroup = "objectExists";
        LeadMaidenPhases(record);
        LeadMaidenRelaunchBound(record);
        // Counted once, from the path predicate, in BOTH measurements: the wall-stop condition this
        // ticket names must be reachable on the Performance axis too, or a Performance run could never
        // report the behaviour it is supposed to measure. It is counted HERE, not at the end of the
        // method, because the Performance branch returns early (only the per-tick phase boundaries below
        // are Motion-axis measurements) and a counter placed after that return would read 0 in
        // Performance. build/native49k hit exactly that: 124 of 144 bullets had pathComplete=True in the
        // published per-bullet rows while the run-level counter read 0 and raised FAIL_HARNESS.
        if (record.pathComplete) leadMaidenPathComplete++;
        string tag = " round " + round.round + " wave " + record.wave + " ordinal " + record.ordinal;
        LeadMaidenCheck(record.prefab != null && record.sprite != null && record.width > 0f && record.height > 0f
            && record.rendererEnabled, "original resource with dimensions and an enabled renderer" + tag);
        LeadMaidenCheck(record.damage > 0f && record.hitsPlayer, "normal damage and player collision" + tag);
        LeadMaidenCheck(record.endTick >= 0, "native termination observed" + tag);
        // Both peers need a non-zero world id: the authority publishes it, but it is the client that reads
        // the id back out of the replicated map, so a client seeing zero is the louder defect.
        LeadMaidenCheck(record.worldId != 0, "native world id assigned" + tag);
        LeadMaidenCheck(record.bankKey == LeadMaidenBankKey,
            "bank key is the key the original's own bullet resolves to (" + record.bankKey + ")" + tag);
        LeadMaidenCheck(Math.Abs(record.speed - LeadMaidenLaunchSpeed) < .01f,
            "root fired the spike at the original's Speed(10f) (" + record.speed + ")" + tag);
        // surviveTileCollisions = true is what lets the bullet live through the wall instead of dying on
        // it, so the tile collision really being enabled is part of the behaviour, not a detail.
        LeadMaidenCheck(record.hitsTiles, "the bullet really collides with the tile map" + tag);
        LeadMaidenCheck(record.spawnTick >= 0, "the bullet's own spawn tick was recorded" + tag);
        if (!record.wallStopped)
        {
            // The ticket's own signature behaviour did not happen for THIS bullet. That is a fact of the
            // real flight through the arena (it hit the player, or it never reached a wall inside the
            // round), and it is reported as such -- never answered by a weaker substitute, and never
            // turned into a product failure of the bullets that did reach the wall.
            leadMaidenNotWallStopped++;
            if (record.collisionOnRigidbody) leadMaidenRigidbodyEnded++;
            // The ticket's item 7 and item 8: this bullet left the path early because the original's own
            // OnCollision Vanish()ed it on a rigidbody, or because it never met a wall inside this round.
            // Both are recorded separately and neither is scored as the lifetime. The reason it is an
            // early exit rather than an uncovered required condition is that a recorded native
            // termination means the game really ended this bullet -- what an uncovered item guards
            // against is a bullet that disappeared with nothing to attribute it to. The wrapper asserts
            // exactly that for every bullet that does not complete the path.
            LeadMaidenEarlyExit(record,
                record.collisionSeen
                    ? "the bullet's own OnCollision ran against " + (record.collisionOther ?? "an unnamed rigidbody")
                      + " at tick " + record.collisionTick + " and the original's own early Vanish applies"
                    : "no collision was observed before the bullet ended at tick " + record.endTick);
            LeadMaidenValidateEarlyVanish(record, tag);
            return;
        }
        LeadMaidenCheck(record.collisionIsTile && !record.collisionOnRigidbody,
            "the stop was a real tile-map collision with no other rigidbody" + tag);
        // Speed is latched live in both axes (it is read off the original's own OnCollision), so it is
        // asserted unconditionally. Only stopTick and speedBeforeStop come from the per-tick series, so
        // they are Motion-axis measurements: build/native49m read stopTick=-1 for all 134 stopped bullets
        // in Performance and reported 268 failures for a number that axis never samples.
        LeadMaidenCheck(record.speedAtCollision == 0f,
            "the original's own OnCollision really zeroed Speed (" + record.speedAtCollision + ")" + tag);
        if (leadMaidenMotion)
            LeadMaidenCheck(record.stopTick >= 0 && LeadMaidenFinite(record.speedBeforeStop) && record.speedBeforeStop > 0f,
                "the bullet was really moving before it stopped (" + record.speedBeforeStop + ")" + tag);
        if (!record.hitNormalReadable)
            LeadMaidenUnobserved("objectExists", "the original's own m_hitNormal on the live bullet" + tag,
                "the private m_hitNormal field was not readable after the bullet's own OnCollision ran");
        else
            LeadMaidenCheck(Mathf.Abs(Mathf.DeltaAngle(record.hitNormal, record.collisionNormal)) < LeadMaidenAngleTolerance,
                "the script's own m_hitNormal is the real collision normal (stored " + record.hitNormal
                + ", collision " + record.collisionNormal + ")" + tag);
        if (!leadMaidenMotion)
        {
            // The re-launch is a single latch taken in both measurements, so what it decides is asserted
            // here too: the original's own speed range, the surviveTileCollisions clearing that makes the
            // re-launch leave the wall, its own 3-unit jitter bound on the direction, and the 180-tick
            // terminal wait. Only the per-tick phase boundaries below are Motion-axis measurements, so
            // they are the only thing this branch leaves unasserted -- never replaced by a tautology.
            LeadMaidenCheck(record.relaunched, "the bullet really re-launched after its wall stop" + tag);
            if (record.relaunched)
            {
                LeadMaidenCheck(record.relaunchSpeed >= LeadMaidenRelaunchMinimumSpeed - .0001f
                    && record.relaunchSpeed <= LeadMaidenRelaunchMaximumSpeed + .0001f,
                    "the re-launch speed is inside the original's own Random.Range(6f, 9f) ("
                    + record.relaunchSpeed + ")" + tag);
                LeadMaidenCheck(!record.surviveTilesAfterRelaunch,
                    "the original cleared surviveTileCollisions before the re-launch" + tag);
                if (!LeadMaidenFinite(record.relaunchAimBound))
                    LeadMaidenUncovered("the re-launch direction points within the original's own 3-unit target jitter" + tag,
                        "the bullet's own BulletManager was unavailable at the re-launch tick, so the bound could not be read");
                else
                    LeadMaidenCheck(record.relaunchAimError <= record.relaunchAimBound + LeadMaidenAngleTolerance,
                        "the re-launch direction points at the player within the original's own 3-unit jitter bound "
                        + "(offset " + record.relaunchAimError + " degrees, bound " + record.relaunchAimBound + ")" + tag);
                // The 180-tick terminal wait belongs to the script's OWN Vanish. A bullet that reached
                // the re-launch and was then ended by the engine (a collision, or the projectile's own
                // default range, which Projectile.HandleRange accumulates from SPAWN) legitimately has a
                // shorter tail and is recorded as an early exit instead. build/native49m measured tails of
                // 59..177 on ten such bullets and reported them here as product failures.
                if (!record.scriptVanishSeen)
                    LeadMaidenEarlyExit(record,
                        "the bullet reached its re-launch and was then ended by the engine "
                        + (record.endTick - record.relaunchTick) + " ticks later without the script's own Vanish");
                else
                    LeadMaidenCheck(record.endTick - record.relaunchTick >= LeadMaidenPostRelaunchWait - 2,
                        "the bullet outlived the original's own 180-tick wait after its re-launch ("
                        + (record.endTick - record.relaunchTick) + ")" + tag);
            }
            return;
        }
        // The 30-tick turn to the wall normal.
        if (record.turnStartTick < 0)
            LeadMaidenUncovered("the original's own 30-tick turn to the wall normal" + tag,
                "no direction change was sampled between the wall stop at tick " + record.stopTick
                + " and the re-aim, so the turn was not observable in this flight");
        else
        {
            LeadMaidenCheck(record.turnTicks == LeadMaidenTurnTicks,
                "the turn to the wall normal ran the original's own 30 ticks (" + record.turnTicks + ")" + tag);
            LeadMaidenCheck(record.turnEndTick + 1 == record.collisionTick || record.turnStartTick >= record.collisionTick,
                "the turn began no earlier than the collision that set the normal (turn " + record.turnStartTick
                + ", collision " + record.collisionTick + ")" + tag);
            if (!record.hitNormalReadable)
                LeadMaidenUncovered("the turn follows the original's own MoveTowardsAngle formula" + tag,
                    "the bullet's own m_hitNormal was not readable, so the turn could not be scored");
            else if (!LeadMaidenFinite(record.turnWorstResidual))
                LeadMaidenUncovered("the turn follows the original's own MoveTowardsAngle formula" + tag,
                    "the turn residual was not a finite measurement");
            else
                LeadMaidenCheck(record.turnWorstResidual <= LeadMaidenAngleTolerance,
                    "every tick of the turn matches the original's own MoveTowardsAngle(normal, step) mirror "
                    + "(worst residual " + record.turnWorstResidual + ")" + tag);
        }
        // The wait to the bullet's own m_fireTick. The original's loop only leaves when Tick is at least
        // m_fireTick, and the re-aim's first iteration runs on that same tick, so the re-aim start is a
        // direct read-out of the gate.
        if (!record.relaunched)
        {
            LeadMaidenUncovered("the original's own wait to m_fireTick, then the re-aim and re-launch" + tag,
                "the bullet never re-launched, so its post-stop waiting and re-aim were not produced");
            return;
        }
        if (!record.fireTickReadable)
            LeadMaidenUnobserved("objectExists", "the bullet's own m_fireTick for the wait it performed" + tag,
                "the original's private m_fireTick field was not readable on the live bullet");
        else
            LeadMaidenCheck(record.reaimStartTick >= record.fireTick,
                "the re-aim began only after the bullet's own fire tick " + record.fireTick + " (it began at "
                + record.reaimStartTick + ")" + tag);
        // The 30-tick re-aim lerp, scored against the original's own
        // LerpAngle(startDirection, AimDirection, (float)i / 29f) with the AimDirection the live bullet
        // really returned on that tick.
        LeadMaidenCheck(record.reaimTicks == LeadMaidenReaimTicks,
            "the re-aim ran the original's own 30 ticks (" + record.reaimTicks + ")" + tag);
        if (!LeadMaidenFinite(record.reaimWorstResidual))
            LeadMaidenUncovered("the re-aim follows the original's own LerpAngle(_, AimDirection, i/29) formula" + tag,
                "the re-aim residual was not a finite measurement");
        else
            LeadMaidenCheck(record.reaimWorstResidual <= LeadMaidenAngleTolerance,
                "every tick of the re-aim matches the original's own LerpAngle mirror (worst residual "
                + record.reaimWorstResidual + ")" + tag);
        LeadMaidenCheck(record.reaimFinalAimError <= LeadMaidenAngleTolerance,
            "the last re-aim tick really points at the live AimDirection (error " + record.reaimFinalAimError + ")" + tag);
        // The sprite animator the original plays for the re-aim and resets afterwards, read from the live
        // animator rather than from the source text.
        LeadMaidenCheck(record.animatorPlayingSeen && record.animatorResetSeen,
            "the original's own sprite animator ran for the re-aim and was reset afterwards (play tick "
            + record.animatorPlayTick + ", clip " + (record.animatorClip ?? "none") + ")" + tag);
        // The re-launch itself: the original's own Random.Range(6f, 9f) speed and its own
        // insideUnitCircle * 3f target, both measured and published against the bound the source promises.
        LeadMaidenCheck(record.relaunchSpeed >= LeadMaidenRelaunchMinimumSpeed - .0001f
            && record.relaunchSpeed <= LeadMaidenRelaunchMaximumSpeed + .0001f,
            "the re-launch speed is inside the original's own Random.Range(6f, 9f) (" + record.relaunchSpeed + ")" + tag);
        LeadMaidenCheck(!record.surviveTilesAfterRelaunch,
            "the original cleared surviveTileCollisions before the re-launch" + tag);
        if (!LeadMaidenFinite(record.relaunchAimBound))
            LeadMaidenUncovered("the re-launch direction points within the original's own 3-unit target jitter" + tag,
                "the bullet's own BulletManager was unavailable at the re-launch tick, so the bound could not be read");
        else
            LeadMaidenCheck(record.relaunchAimError <= record.relaunchAimBound + LeadMaidenAngleTolerance,
                "the re-launch direction points at the player within the original's own 3-unit jitter bound "
                + "(offset " + record.relaunchAimError + " degrees, bound " + record.relaunchAimBound + ")" + tag);
        // The terminal Vanish after the original's own 180-tick wait. A collision end is a legitimate
        // early end and is stated, never silently counted as the lifetime. The discriminator is the
        // AIBulletBank.DestroyBullet hook, NOT DestroyType.DieInAir: Projectile.HandleRange reaches
        // HandleBulletDestruction as DieInAir too (decompiled/Projectile.cs:1416-1423), and its
        // m_distanceElapsed accumulates from SPAWN, not from the re-launch -- so a bullet that already
        // flew far before re-launching can exhaust the default range mid-wait and end 146 ticks later
        // without the script ever asking to vanish. build/native49b hit exactly that on one bullet and
        // the DieInAir test reported the product as failing for an end the engine chose.
        if (record.scriptVanishSeen)
        {
            int tail = record.endTick - record.relaunchTick;
            LeadMaidenCheck(tail >= LeadMaidenPostRelaunchWait - 2 && tail <= LeadMaidenPostRelaunchWait + 2,
                "the bullet's own flight ended the original's own 180 ticks after its re-launch (" + tail + ")" + tag);
            LeadMaidenCheck(record.spawnTick >= 0 && record.endTick > record.spawnTick,
                "the lifetime was measured between the bullet's own spawn tick (" + record.spawnTick
                + ") and its own termination tick (" + record.endTick + ")" + tag);
        }
        else
            // The bullet's flight ended without the script's own Vanish -- the engine's own range
            // exhaustion or a real collision. The ticket requires this to be recorded separately and
            // never scored as the script's own 180-tick lifetime (acceptance item 7), so it is an early
            // exit with the native termination published, not a missing required condition.
            LeadMaidenEarlyExit(record,
                "the bullet ended by " + (record.nativeTermination ?? "an unrecorded native termination")
                + " (" + (record.termination ?? "no hook fired") + ") without the script's own Vanish ever "
                + "running, so this end was the engine's own (a real collision or the projectile's default "
                + "range) and cannot be attributed to the script's own wait");
    }

    // The ticket's other end: the original's own OnCollision Vanish()es the bullet immediately when the
    // collision carried another rigidbody. Where that happened it is asserted; where it never happened it
    // is reported as unobserved rather than presented as a covered branch.
    private void LeadMaidenValidateEarlyVanish(LeadMaidenBullet record, string tag)
    {
        if (!record.collisionOnRigidbody) return;
        LeadMaidenCheck(record.endTick >= 0 && record.endTick - record.collisionTick <= 1,
            "the original's own early Vanish landed on the collision tick (collision " + record.collisionTick
            + ", end " + record.endTick + ")" + tag);
    }

    private void LeadMaidenPublishGroups()
    {
        foreach (string group in leadMaidenGroupOrder)
            if (!leadMaidenGroups.ContainsKey(group)) leadMaidenGroups.Add(group, new List<Dictionary<string, object>>());
        LeadMaidenGroupWindow();
        LeadMaidenGroupSync();
        LeadMaidenGroupScreen();
    }

    private void LeadMaidenGroupWindow()
    {
        string group = "performance";
        leadMaidenGroup = group;
        LeadMaidenGroupCheck(group, leadMaidenWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + leadMaidenWindowBulletFrames
            + " of " + leadMaidenWindowFrames + " frames, peak " + leadMaidenWindowPeakBullets);
        if (leadMaidenWindowBulletFrames == 0)
        {
            LeadMaidenUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + leadMaidenWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            LeadMaidenHarnessFailure("the measured window contained no frame with live bullets ("
                + leadMaidenWindowFrames + " frames sampled)");
        }
    }

    private void LeadMaidenGroupSync()
    {
        leadMaidenGroup = "peersSync";
        if (role == "A")
        {
            LeadMaidenGroupCheck("peersSync", leadMaidenHostIds.Count > 0,
                "authority published its SpikeBullet world ids: " + leadMaidenHostIds.Count);
            if (leadMaidenHostIds.Count == 0)
                LeadMaidenUnobserved("peersSync", "the SpikeBullet world id on the authority",
                    "no recorded bullet carried a non-zero world id");
            return;
        }
        LeadMaidenGroupCheck("peersSync", leadMaidenRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + leadMaidenRemoteReceived);
        LeadMaidenGroupCheck("peersSync", leadMaidenRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + leadMaidenRemoteSampled);
        LeadMaidenGroupCheck("peersSync", leadMaidenRemoteReceived > 0 && leadMaidenRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + leadMaidenRemoteMissingSprite);
        LeadMaidenGroupCheck("peersSync", leadMaidenRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + leadMaidenRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in leadMaidenRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        LeadMaidenGroupCheck("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        LeadMaidenGroupCheck("peersSync", leadMaidenRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + leadMaidenRemoteOnScreen);
        if (leadMaidenRemoteReceived == 0)
            LeadMaidenUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (leadMaidenRemoteSampled == 0)
            LeadMaidenUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (leadMaidenRemoteOnScreen == 0)
            LeadMaidenUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        if (leadMaidenRemoteIdCapDroppedIds.Count > 0)
            LeadMaidenUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                leadMaidenRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused by "
                + "LeadMaidenRemoteMaximumIds (" + LeadMaidenRemoteMaximumIds + "), so remoteProjectiles is a "
                + "truncated list and cannot answer whether the client received every host id");
    }

    private void LeadMaidenGroupScreen()
    {
        leadMaidenGroup = "screenVisible";
        bool targetOnScreen = false, cameraRead = false;
        foreach (LeadMaidenBullet record in leadMaidenBullets.Values)
        {
            if (record.cameraSampled) cameraRead = true;
            if (record.onScreenSamples > 0) targetOnScreen = true;
        }
        if (role == "A")
        {
            LeadMaidenGroupCheck("screenVisible", targetOnScreen,
                "a real SpikeBullet projected inside the camera rectangle on at least one sampled frame");
            if (!targetOnScreen)
                LeadMaidenUnobserved("screenVisible", "a SpikeBullet inside the camera viewport",
                    "no sampled frame put a bullet's centre inside the viewport rectangle, so the run cannot "
                    + "claim a bullet was ever on screen");
            LeadMaidenGroupCheck("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                LeadMaidenUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in leadMaidenInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        LeadMaidenGroupCheck("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            LeadMaidenUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                leadMaidenCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (leadMaidenCaptureFailed > 0)
            LeadMaidenUnobserved("screenVisible", "every requested capture landed",
                leadMaidenCaptureFailed + " capture request(s) never produced a non-empty file");
        if (leadMaidenSawRoomCameraCertificate)
            LeadMaidenGroupCheck("screenVisible", leadMaidenCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the volley ran: fixtureFrames="
                + leadMaidenCameraFixtureFrames + " nativeFrames=" + leadMaidenCameraNativeFrames);
        if (leadMaidenSawRoomCameraCertificate && leadMaidenCameraFixtureFrames == 0)
            LeadMaidenUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + leadMaidenCameraNativeFrames + " frames stayed native)");
    }

    private bool LeadMaidenAllChecks()
    {
        if (leadMaidenHarnessFailed) return false;
        if (leadMaidenUnobserved.Count > 0) return false;
        // Kept as a veto, but after the item-7 split the only condition that still lands in
        // leadMaidenUncovered is the pathComplete == 0 case, which already raises a harness failure
        // above. A LEGITIMATE early end is recorded in leadMaidenEarlyExits instead, which is evidence
        // and not a veto -- that is what the ticket's acceptance item 7 requires
        // ("碰撞提前结束单独记录，不当成寿命"). Keeping the veto means a future uncovered call cannot
        // silently become a pass.
        if (leadMaidenUncovered) return false;
        if (!leadMaidenValidated) return false;
        foreach (Dictionary<string, object> item in leadMaidenChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in leadMaidenGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!leadMaidenGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> LeadMaidenGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!leadMaidenGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in leadMaidenUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in leadMaidenUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    private List<Dictionary<string, object>> LeadMaidenMotionRows(LeadMaidenBullet record)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < record.motion.Count && i < LeadMaidenMotionRowLimit; i++)
        {
            LeadMaidenSample sample = record.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed, "aimDirection", sample.aimDirection,
                "surviveTiles", sample.surviveTiles, "spritePlaying", sample.spritePlaying,
                "spriteClip", sample.spriteClip));
        }
        return rows;
    }

    private void WriteLeadMaidenEvidence()
    {
        List<Dictionary<string, object>> rounds = new List<Dictionary<string, object>>();
        foreach (LeadMaidenRound round in leadMaidenRounds)
        {
            List<Dictionary<string, object>> bullets = new List<Dictionary<string, object>>();
            foreach (LeadMaidenBullet record in round.bullets)
                bullets.Add(ChancebulonObject("wave", record.wave, "ordinal", record.ordinal,
                    "waveRootTick", record.waveRootTick, "bankKey", record.bankKey, "worldId", record.worldId,
                    "direction", record.direction, "speed", record.speed, "damage", record.damage,
                    "prefab", record.prefab, "sprite", record.sprite, "spriteId", record.spriteId,
                    "material", record.material, "components", record.components,
                    "width", record.width, "height", record.height,
                    "rendererEnabled", record.rendererEnabled,
                    "onScreenSamples", record.onScreenSamples, "screenSamples", record.screenSamples,
                    "firstOnScreenTick", record.firstOnScreenTick, "lastOnScreenTick", record.lastOnScreenTick,
                    "cameraSampled", record.cameraSampled, "cameraAvailable", record.cameraAvailable,
                    "cameraOrthographicSize", record.cameraOrthographicSize, "cameraAspect", record.cameraAspect,
                    "cameraPositionX", record.cameraPosition.x, "cameraPositionY", record.cameraPosition.y,
                    "cameraPositionZ", record.cameraPosition.z,
                    "originX", record.origin.x, "originY", record.origin.y,
                    "collidesWithPlayer", record.hitsPlayer, "collidesWithTileMap", record.hitsTiles,
                    "spawnTick", record.spawnTick, "endTick", record.endTick,
                    "termination", record.termination, "nativeTermination", record.nativeTermination,
                    "scriptVanishSeen", record.scriptVanishSeen,
                    "fireTickReadable", record.fireTickReadable, "fireTick", record.fireTick,
                    // The wall stop the ticket names, read where the original's own OnCollision ran.
                    "collisionSeen", record.collisionSeen, "collisionIsTile", record.collisionIsTile,
                    "collisionOnRigidbody", record.collisionOnRigidbody, "collisionTick", record.collisionTick,
                    "collisionType", record.collisionType, "collisionNormal", record.collisionNormal,
                    "collisionOther", record.collisionOther, "speedAtCollision", record.speedAtCollision,
                    "hitNormalReadable", record.hitNormalReadable, "hitNormal", record.hitNormal,
                    "stopTick", record.stopTick, "speedBeforeStop", record.speedBeforeStop,
                    "wallStopped", record.wallStopped,
                    // The 30-tick turn, the re-aim lerp and the measured re-launch.
                    "turnStartTick", record.turnStartTick, "turnEndTick", record.turnEndTick,
                    "turnTicks", record.turnTicks, "turnStartDirection", record.turnStartDirection,
                    "turnEndDirection", record.turnEndDirection, "turnWorstResidual", record.turnWorstResidual,
                    "reaimStartTick", record.reaimStartTick, "reaimEndTick", record.reaimEndTick,
                    "reaimTicks", record.reaimTicks, "reaimStartDirection", record.reaimStartDirection,
                    "reaimEndDirection", record.reaimEndDirection, "reaimWorstResidual", record.reaimWorstResidual,
                    "reaimFinalAimError", record.reaimFinalAimError,
                    "relaunchTick", record.relaunchTick, "relaunchSpeed", record.relaunchSpeed,
                    "relaunchDirection", record.relaunchDirection, "relaunchAimDirection", record.relaunchAimDirection,
                    "relaunchAimError", record.relaunchAimError, "relaunchAimBound", record.relaunchAimBound,
                    "surviveTilesAfterRelaunch", record.surviveTilesAfterRelaunch,
                    "animatorPlayingSeen", record.animatorPlayingSeen, "animatorResetSeen", record.animatorResetSeen,
                    "animatorPlayTick", record.animatorPlayTick, "animatorClip", record.animatorClip,
                    "pathComplete", record.pathComplete,
                    "sampled", record.sampled, "samples", record.samples,
                    "motionRows", LeadMaidenMotionRows(record),
                    "motionRowsBounded", record.motion.Count > LeadMaidenMotionRowLimit,
                    "motionRowsTotal", record.motion.Count,
                    "motionRowLimit", LeadMaidenMotionRowLimit));
            rounds.Add(ChancebulonObject("round", round.round, "seed", round.seed,
                "volleyDeployed", round.volleyDeployed, "bulletCount", round.bullets.Count,
                "wallStoppedCount", LeadMaidenWallStoppedCount(round), "bullets", bullets));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "leadmaiden-frames.tsv")))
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
        foreach (uint id in leadMaidenHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in leadMaidenGroupOrder) groups.Add(group, LeadMaidenGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", projectileInstanceIssue,
            "instanceId", projectileInstanceId, "projectileId", "PRJ-ENEMY-LEADMAIDEN-SPIKE",
            "role", role, "validated", leadMaidenValidated, "passed", leadMaidenPassed,
            "harnessFailed", leadMaidenHarnessFailed, "harnessReason", leadMaidenHarnessReason,
            "status", leadMaidenHarnessFailed ? "FAIL_HARNESS" : leadMaidenPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(LeadMaidenSustain1).FullName,
            "targetType", typeof(LeadMaidenSustain1.SpikeBullet).FullName,
            "measurement", leadMaidenMotion ? "Motion" : "Performance",
            "entryStem", leadMaidenEntryStem, "actorEntry", leadMaidenMatchedEntry,
            "bankKey", LeadMaidenBankKey, "bankMatches", leadMaidenBankMatches,
            "bankExactMatches", leadMaidenEntryExactMatches,
            "bankScanned", leadMaidenBankScanned, "bankSkippedNoHealthHaver", leadMaidenBankNoHealth,
            "bankScan", leadMaidenBankScan,
            "roundsRun", leadMaidenRoundsRun, "rounds", rounds,
            "notWallStopped", leadMaidenNotWallStopped, "rigidbodyEnded", leadMaidenRigidbodyEnded,
            "pathComplete", leadMaidenPathComplete, "motionBudgetSkipped", leadMaidenMotionBudgetSkipped,
            "motionShotBudget", LeadMaidenMotionShotBudget, "motionRowLimit", LeadMaidenMotionRowLimit,
            "conclusions", groups,
            "unobserved", leadMaidenUnobserved.Count > 0, "unobservedCount", leadMaidenUnobserved.Count,
            "unobservedItems", leadMaidenUnobserved,
            "hostIds", hostIds, "remoteProjectiles", leadMaidenRemoteRows,
            "remoteReceived", leadMaidenRemoteReceived, "remoteSampled", leadMaidenRemoteSampled,
            "remoteOnScreenSamples", leadMaidenRemoteOnScreen,
            "remoteMissingProjectileSamples", leadMaidenRemoteMissingProjectile,
            "remoteMissingSpriteSamples", leadMaidenRemoteMissingSprite,
            "remoteRendererDisabledSamples", leadMaidenRemoteRendererDisabled,
            "remoteRowsDropped", leadMaidenRemoteRowsDropped,
            "remoteIdCapDropped", leadMaidenRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", LeadMaidenRemoteMaximumIds, "remoteSampleLimit", LeadMaidenRemoteMaximumSamples,
            "windowFrames", leadMaidenWindowFrames, "windowBulletFrames", leadMaidenWindowBulletFrames,
            "windowPeakBullets", leadMaidenWindowPeakBullets,
            "windowCoveredVolley", leadMaidenVolleyCoveredWindow,
            "roomCameraCertificateRead", leadMaidenSawRoomCameraCertificate,
            "cameraFixtureFrames", leadMaidenCameraFixtureFrames, "cameraNativeFrames", leadMaidenCameraNativeFrames,
            "nonFiniteMeasurements", leadMaidenNonFiniteMeasurements,
            "inFireCaptures", leadMaidenInFireCaptures,
            "inFireCaptureLandings", LeadMaidenCaptureLandings(),
            "unbound", leadMaidenUnbound, "duplicates", leadMaidenDuplicates,
            "hitUnbound", leadMaidenHitUnbound, "hits", LeadMaidenHitRows(), "unappliedHits", LeadMaidenUnappliedRows(),
            "hitLatched", leadMaidenPendingHits.Count, "hitNotApplied", leadMaidenHitNotApplied,
            "hitReentrantCalls", leadMaidenHitReentrantCalls, "hitUnlatched", leadMaidenHitUnlatched,
            "checks", leadMaidenChecks,
            "uncovered", leadMaidenUncovered, "uncoveredCount", leadMaidenUncoveredItems.Count,
            "uncoveredItems", leadMaidenUncoveredItems,
            // Acceptance item 7's own list: the collisions that ended a SpikeBullet before the script's
            // own 180-tick wait. Published separately from uncoveredItems so a reader can see the real
            // split (33 complete paths / 7 early ends on 36 bullets in build/native49c) instead of a
            // single undifferentiated count.
            "earlyExits", leadMaidenEarlyExits, "earlyExitCount", leadMaidenEarlyExits.Count,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", leadMaidenObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            // The raised maximum is the shared fixture health, and the count is how many players this
            // run really raised -- published rather than assumed, because a peer whose own co-op
            // character was never covered is exactly the defect build/native49n exposed.
            "fixtureHealth", InstanceFixtureHealth, "fixtureHealthPlayers", fixtureHealthPlayers.Count,
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original LeadMaidenSustain1 volley per recorded seed: the root script "
                + "fires its own three waves of twelve SpikeBullets and every spike is the SAME bullet that "
                + "stops on the wall and re-launches; the probe never constructs a SpikeBullet and never calls "
                + "Fire itself. The wall stop is read where the original's own OnCollision ran, m_hitNormal is "
                + "read off the live bullet, and the 30-tick turn, the wait to the bullet's own m_fireTick, the "
                + "30-tick re-aim lerp and the 180-tick terminal wait are scored against mirrors of the "
                + "original's own expressions, anchored on the two facts the engine makes unambiguous (the "
                + "collision tick and the re-launch tick). Every angle, count and tick is a constant in "
                + "decompiled/LeadMaidenSustain1.cs; the RANDOM parts (the root's RandomAngle start phase, the "
                + "insideUnitCircle target jitter and the Random.Range(6f, 9f) re-launch speed) are published "
                + "and measured against the bound the source itself promises, never against a fabricated value. "
                + "rendererEnabled is Unity's Renderer.enabled component flag and is never presented as evidence "
                + "that a bullet reached the screen; onScreenSamples is the separate, real viewport evidence. The "
                + "in-fire PNGs are the human-checkable artifact: their rows carry the request frame and say so.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("LeadMaiden evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private int LeadMaidenCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in leadMaidenInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private List<Dictionary<string, object>> LeadMaidenHitRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (LeadMaidenHit hit in leadMaidenHits)
            rows.Add(ChancebulonObject("worldId", hit.worldId, "peer", hit.peer, "round", hit.round,
                "damage", hit.damage, "requestedDamage", hit.requestedDamage,
                "configuredDamage", hit.configuredDamage, "tick", hit.tick, "count", hit.count));
        return rows;
    }

    private List<Dictionary<string, object>> LeadMaidenUnappliedRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (LeadMaidenUnapplied unapplied in leadMaidenUnappliedHits)
            rows.Add(ChancebulonObject("worldId", unapplied.worldId, "peer", unapplied.peer,
                "requestedDamage", unapplied.requestedDamage,
                "healthDeltaReadable", unapplied.healthDeltaReadable, "landed", unapplied.landed,
                "tick", unapplied.tick));
        return rows;
    }
}
