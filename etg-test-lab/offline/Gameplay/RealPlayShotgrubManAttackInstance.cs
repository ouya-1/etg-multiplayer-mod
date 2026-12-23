// #50/#51: the original ShotgrubManAttack1 volley and the GrubBullet wiggle its children fly.
// Contract: docs/current/projectile-family-batches-20261017.md (W3), shape copied from
// etg-test-lab/offline/Gameplay/RealPlayPurpleWizardInstance.cs (#53/#54/#55/#56).
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real ShotgrubManAttack1 script running on a real AIBulletBank;
//     the probe never constructs a GrossBullet/GrubBullet and never calls Fire itself. The root fires
//     five GrossBullets at once; each GrossBullet splits into six GrubBullets from its own
//     OnBulletDestruction, which the game calls out of HandleBulletDestruction.
//   * the two tickets are separated by the bullet class the original itself instantiates, never by a
//     launch argument: #50 owns the GrossBullet parents, #51 owns the GrubBullet children. Each
//     ticket publishes an independent verdict and the parent's pass can never stand in for the
//     child's.
//   * the bank is discovered from the live EnemyDatabase by the "gross" bullet key, never by a guessed
//     GUID: ShotgrubManAttack1 has no referencers in decompiled/. A scan with zero matches is
//     FAIL_HARNESS and is never recorded as a product failure.
//   * every angle, offset and tick this driver asserts is a quantity the original's own code decides
//     from a constant in the source; the RANDOM parts (child phase startVal, the +-1 speed jitter,
//     the split's random base angle) are measured and published, and are never compared against a
//     fabricated value.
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
    // #50 = the five GrossBullets the root script fires; #51 = the six GrubBullets each of those
    // GrossBullets produces when the game destroys it.
    private const string ShotgrubGrossInstanceId = "shotgrub-gross-split";
    private const string ShotgrubGrubInstanceId = "shotgrub-grub-wiggle";
    private const string ShotgrubBranchArgument = "-etgm-shotgrub-branch";
    private const string ShotgrubGrossBranch = "gross";
    private const string ShotgrubGrubBranch = "grub";
    // The wrapper admits -Groups 1..64 and the case record asks the performance axis for 8 overlapping
    // volleys, so the seed budget covers the largest count the wrapper can request. It is a cap on
    // starts, never a target: the schedule below fires exactly the requested number of complete rounds
    // inside the window, and a run that cannot is a harness failure rather than a weaker run.
    private const int ShotgrubMaxRounds = 64;
    private const int ShotgrubVolleyLength = 5;
    private const int ShotgrubSplitLength = 6;
    // The original's own constants (decompiled/ShotgrubManAttack1.cs): NumBullets 5, root base angle
    // -22.5 with a 9 degree step, Spread 45, 6 death bullets at 60 degrees and speed 8, GrubMagnitude
    // .75 on a 3-second period, a 360-tick flight and a 20-tick delay before the gross spread.
    private const int ShotgrubParentFirstTick = 2;
    private const float ShotgrubRootSpeed = 9f;
    // One round budget in real seconds. The root fires its five parents immediately and each parent
    // waits 20 ticks before spreading, then flies until its own resource ends it; in the arena the
    // parents reach their collide-with-tile end within a few dozen ticks, so a whole round including
    // every child's 360-tick flight fits well inside this. It is read by the Motion axis' optional
    // re-fire ("would one further whole round still fit before the deadline").
    private const float ShotgrubRoundSeconds = 30f;
    // Rounds are STARTED on a schedule instead of being waited out one after the other: a stagger below
    // one 360-tick flight keeps several real volleys in the air at once, which is the overlap the
    // performance axis asks for. The last start keeps this much room before the measured window closes,
    // so the last volley really starts and flies inside it, and the settle then waits for every bullet's
    // own end tick OUTSIDE the window both peers measure. The settle bound is the same one round budget
    // the old blocking loop used, because a tick is a frame: under load 360 ticks take longer than six
    // real seconds, and a too-short bound would read a real flight as a missing end tick.
    private const float ShotgrubSettleSeconds = 30f;
    private const float ShotgrubStartRoomSeconds = 8f;
    private const float ShotgrubStartMarginSeconds = 0.5f;
    // A stagger above one flight would serialise the volleys again, so the slot never exceeds this.
    private const float ShotgrubStaggerMaximum = 2f;

    private bool ShotgrubMode
    {
        get
        {
            return projectileInstanceId == ShotgrubGrossInstanceId
                || projectileInstanceId == ShotgrubGrubInstanceId;
        }
    }

    // The requested branch, spelled exactly as the original's own bullet class that owns it. The
    // branch is also the only thing that selects which ticket this run publishes.
    private string ShotgrubBranch
    {
        get
        {
            string value = Arg(ShotgrubBranchArgument);
            if (value == ShotgrubGrossBranch || value == ShotgrubGrubBranch) return value;
            if (projectileInstanceId == ShotgrubGrossInstanceId) return ShotgrubGrossBranch;
            if (projectileInstanceId == ShotgrubGrubInstanceId) return ShotgrubGrubBranch;
            return null;
        }
    }

    // The branch name as it should appear in this run's own published evidence. A conclusion string
    // that named the other ticket's bullet would settle a per-instance ticket with another instance's
    // evidence, so every group text is parameterised by this.
    private string ShotgrubBranchName
    {
        get { return ShotgrubBranch ?? "requested-branch"; }
    }

    // The bullet class this ticket owns, as the original declares it.
    private Type ShotgrubTargetType
    {
        get
        {
            if (ShotgrubBranch == ShotgrubGrossBranch) return typeof(ShotgrubManAttack1.GrossBullet);
            if (ShotgrubBranch == ShotgrubGrubBranch) return typeof(ShotgrubManAttack1.GrubBullet);
            return null;
        }
    }

    // Whether THIS ticket makes "the volley really landed on a player" one of its acceptance points.
    // NEITHER #50 nor #51 does. Both ask for the cross-peer comparison of 出生/轨迹/攻击几何/可见效果/
    // 伤害碰撞/结束 -- a comparison, not "this volley must hit". Whether any bullet of a real volley
    // reaches the player is a fact of the real flight through the arena: the gross parents fly into the
    // tile map and the children are fired radially from wherever the parent died, so a volley that
    // applies no damage is a perfectly ordinary outcome and must never be read as a gap in this ticket's
    // evidence. Stating the requirement once, here, keeps it from being applied to both branches by
    // accident. Tickets that do not ask for a hit are not weakened: everything they do ask for (the
    // 20-tick spread, the terminations, the six children with their ordinals, directions and 禁止派生
    // flag results, the per-id cross-peer comparison) is still asserted unconditionally.
    private bool ShotgrubHitIsTicketRequirement
    {
        get { return false; }
    }

    private sealed class ShotgrubSample
    {
        public int tick;
        public float x, y, direction, speed, lateral;
        // Lateral signed distance from the bullet's own straight centre track. The uniform-motion
        // centre is the original's own model (truePosition += DegreesToVector(Direction, Speed/60) per
        // tick), evaluated from the bullet's OBSERVED spawn state and tick index, never fitted to the
        // observed positions -- otherwise the residual would be zero by construction and the wiggle
        // could not be measured at all.
        public bool manualControl, suppressVfx;
        public float aimError;
    }

    // One bullet of either class. The two tickets read the same record through their own fields, so a
    // GrubBullet's row is never borrowed to answer the GrossBullet's question or the other way round.
    private sealed class ShotgrubBullet
    {
        public Bullet bullet;
        public Projectile projectile;
        public string branch;
        public int ordinal, spawnTick = -1, endTick = -1, sampledTicks, samples;
        // The tick the GrubBullet's parent was destroyed on, which is the tick the child was born. It is
        // kept apart from spawnTick on purpose: spawnTick is the bullet's OWN tick clock (0 at birth for
        // a child, because Bullet.DoTick counts per bullet), so subtracting the parent's tick from the
        // child's end would compare two unrelated clocks.
        public int parentTick = -1;
        public uint worldId;
        public string bankKey, prefab, sprite, material, components, termination;
        public int spriteId;
        public float direction, speed, damage, width, height;
        public Vector2 origin;
        // rendererEnabled is exactly Unity's Renderer.enabled component flag; it is never published as
        // evidence that the bullet appeared on screen. onScreenSamples is the separate real viewport
        // evidence, sampled once per Unity frame from the live main camera.
        public bool rendererEnabled, hitsPlayer, hitsTiles;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public List<ShotgrubSample> motion = new List<ShotgrubSample>();
        // The native DestroyType, recorded separately from the script_vanish marker: a script Vanish and
        // a plain air expiry both report DieInAir through HandleBulletDestruction.
        public string nativeTermination;
        // #50 asks for the preventSpawningProjectiles flag's ACTUAL result, and the whole split depends on
        // it being false. It is read off the original's own OnBulletDestruction override, so the split is
        // attributed to the original's own path rather than inferred from the child count. -1 means the
        // override never ran for this bullet.
        public int preventSpawnsSeen = -1;
        // GrossBullet: the angle the original adds to Direction after its 20-tick wait. -1 until the
        // corresponding script task has really run.
        public bool deltaAngleReadable, deltaAngleSeen;
        public float deltaAngle;
        // GrossBullet: the six GrubBullets its own OnBulletDestruction fired, in fire order. Each is a
        // full record of its own -- #51 needs the child's own per-tick samples, so a child cannot be a
        // lighter side-structure that the tick sampler never sees.
        public readonly List<ShotgrubBullet> children = new List<ShotgrubBullet>();
        // GrubBullet: whether the original's own Top() really set ManualControl/SuppressVfx on this
        // bullet (read from the live bulletin, never from the source text).
        public bool manualControlSeen, suppressVfxSeen;
        // The whole flight's measured wiggle, published per bullet so the "random startVal drives the
        // phase" story is answerable from the evidence rather than only from the source.
        public float lateralFirst, lateralLast;
        public int wiggleSamples;
        // The alternate phase hypothesis (the falling branch of the inverted cubic) the waveform fit is
        // scored against as well; see ShotgrubRecoverPhase. Kept on the record so the fit is a pure
        // function of what was observed.
        public float phaseAlternate;
        // The result of the waveform fit, published so the wrapper can assert the number itself instead
        // of re-deriving it. waveformCovered says the fit was possible at all; residual -1 means it was
        // not, and the driver reports that as uncovered rather than as a pass.
        public bool waveformCovered;
        public float waveformPhase = -1f, waveformResidual = -1f;
        // Whether the flight was long enough for a turning point to be guaranteed inside it.
        public bool excursionCovered;
        public float excursionWorst;
        // How this bullet's flight really ended. The script's own 360-tick Vanish is told apart from an
        // external destroy (room/pool cleanup) by the bank's DestroyBullet hook, and from a real collision
        // by the native DestroyType. The three endings are never read as each other, and only the
        // script's own Vanish may be asserted as the original's 360-tick lifetime.
        public bool vanishSeen;
        public int vanishTick = -1;
        // The last position the original itself wrote, published so the authority's end can be bound to
        // the client's last observed replica without inferring it from a tick count.
        public float endX, endY;
    }

    private sealed class ShotgrubRound
    {
        public int round, seed;
        public bool parentsDeployed;
        public List<ShotgrubBullet> bullets = new List<ShotgrubBullet>();
    }

    // One real hit: the game's own damage landing on a player, latched at Projectile.HandleDamage and
    // only counted once the player's HealthHaver really takes the call. Keyed by the projectile's
    // replicated world id, because the child ticket's bullets are separate replicated entities.
    private sealed class ShotgrubHit
    {
        public uint worldId;
        public string branch;
        public string peer;
        public float damage, requestedDamage, configuredDamage;
        public int tick, round, count;
    }

    private sealed class ShotgrubPendingHit
    {
        public Projectile projectile;
        public HealthHaver healthHaver;
        public float healthBefore;
        public PlayerController player;
    }

    // One HandleDamage that latched on a peer but whose ApplyDamage never produced a health drop. It is
    // published so the two peers' damage application can be compared by world id: the authority applying
    // damage through an id while the client latches and does not is a real difference, and it is the
    // reader's to judge, never this driver's to assert as a defect.
    private sealed class ShotgrubUnapplied
    {
        public uint worldId;
        public string branch;
        public string peer;
        public float requestedDamage, landed;
        public bool healthDeltaReadable;
        public int tick;
    }

    private readonly Dictionary<Bullet, ShotgrubBullet> shotgrubBullets = new Dictionary<Bullet, ShotgrubBullet>();
    private readonly Dictionary<Transform, ShotgrubRound> shotgrubSources = new Dictionary<Transform, ShotgrubRound>();
    private readonly List<ShotgrubRound> shotgrubRounds = new List<ShotgrubRound>();
    private readonly List<GameObject> shotgrubSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> shotgrubChecks = new List<Dictionary<string, object>>();
    private readonly List<string> shotgrubBankScan = new List<string>();
    private readonly List<ShotgrubHit> shotgrubHits = new List<ShotgrubHit>();
    private readonly List<ShotgrubUnapplied> shotgrubUnappliedHits = new List<ShotgrubUnapplied>();
    private readonly List<ShotgrubPendingHit> shotgrubPendingHits = new List<ShotgrubPendingHit>();
    private BulletScriptSource shotgrubInitializing;
    private ShotgrubRound shotgrubPendingRound;
    private Bullet shotgrubFiringParent;
    private AIActor shotgrubActor;
    private AIActor shotgrubPrefabToSpawn;
    private AIBulletBank shotgrubBank;
    private string shotgrubMatchedEntry, shotgrubHarnessReason;
    private int shotgrubBankMatches, shotgrubBankScanned, shotgrubBankNoHealth;
    private bool shotgrubRunning, shotgrubMotion, shotgrubValidated, shotgrubPassed, shotgrubHarnessFailed;
    // An uncovered boundary is not a failure and not a pass: the scenario that would have exercised the
    // assertion never happened in this arena, so it is reported as unobserved instead of being
    // silently skipped or answered by a weaker substitute.
    private bool shotgrubUncovered;
    private readonly List<string> shotgrubUncoveredItems = new List<string>();
    private int shotgrubUnbound, shotgrubDuplicates, shotgrubRoundsRun;
    private float shotgrubStarted, shotgrubObservedSeconds;
    // The separately-answered conclusion groups. Each carries its own named checks and its own verdict,
    // so a claim about existence is never answered by the picture and a claim about the picture is
    // never answered by existence. A required observation that simply was not obtained lands in
    // shotgrubUnobserved with the group that needed it, and makes the top-level verdict false.
    private readonly Dictionary<string, List<Dictionary<string, object>>> shotgrubGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> shotgrubUnobserved = new List<string>();
    private readonly List<string> shotgrubGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance", "perIdCompare" });
    private readonly List<Dictionary<string, object>> shotgrubRemoteRows = new List<Dictionary<string, object>>();
    private readonly List<uint> shotgrubHostIds = new List<uint>();
    // The split phase/spacing summary of the measured load (authority only), and the driver's own
    // waveform-formula self-check with its negative control. Both are published, never inferred.
    private Dictionary<string, object> shotgrubPressure;
    private Dictionary<string, object> shotgrubWaveformSelfCheck;
    private int shotgrubRemoteReceived, shotgrubRemoteMissingProjectile, shotgrubRemoteMissingSprite;
    private int shotgrubRemoteRendererDisabled, shotgrubRemoteOnScreen, shotgrubRemoteSampled;
    private int shotgrubRemoteRowsDropped, shotgrubRemoteRemoved;
    // #23 诊断（只读）：复制弹丸冻结的那几帧，游戏时间是否也停了。冻结帧与 Time.timeScale 的
    // 对应关系决定「客机弹幕跳变」是本地 hit-stop 造成的采样时钟错位，还是主机侧停包。
    private int shotgrubScaleSlowFrames, shotgrubScaleLogs;
    private float shotgrubScaleMin = 1f;
    // Evidence-row budget, not a product property. The original 4096 covered the volley alone (35 ids per
    // volley, worst case 2240), but the #23 high-load add-on (30 host-native shooters) publishes thousands
    // more ids: at 4096 the client's list was truncated and its grub verdict failed on the truncation
    // rather than on a missing observation. Truncation is still counted and still reported by peersSync,
    // never as a silent drop.
    private const int ShotgrubRemoteMaximumIds = 32768;
    // O(1) row lookup by world id. The original linear scan ran once per received projectile per frame,
    // i.e. O(rows x projectiles): under the high-load scene that is millions of comparisons per frame and
    // a fixture cost of its own, which is never allowed to stand in for the product's frame cost.
    private readonly Dictionary<uint, Dictionary<string, object>> shotgrubRemoteRowIndex =
        new Dictionary<uint, Dictionary<string, object>>();
    // Per-tick trajectory samples are kept as a flat struct list and only turned into the evidence
    // dictionaries when the run is written out. One Dictionary<string, object> per sample per projectile
    // per frame was the fixture's own allocation source (hundreds of MB on the client), and it must not
    // be what the client's heap growth is measuring.
    private struct ShotgrubRemoteSample
    {
        public int frame;
        public float x;
        public float y;
        public bool onScreen;
    }
    private readonly Dictionary<uint, List<ShotgrubRemoteSample>> shotgrubRemoteSeries =
        new Dictionary<uint, List<ShotgrubRemoteSample>>();
    private static FieldInfo shotgrubRemoteProjectileField;
    private float shotgrubReplicaSampleMs;
    private int shotgrubReplicaSampleFrames;
    // A distinct cause of loss from shotgrubRemoteRowsDropped: that counter also counts the per-replica
    // position-series bound, which a healthy run hits constantly (thousands of times), so it cannot
    // answer "was the client's id list complete". Only distinct ids refused by the id cap are counted
    // here (a refused id is seen again on every later frame, so the ids themselves are listed to keep
    // this a count of ids rather than of frames), and this is the counter the peersSync verdict reads.
    private readonly List<uint> shotgrubRemoteIdCapDroppedIds = new List<uint>();
    // Per-replica per-tick series bound. 900 ticks cover a 30 s window at 30 fps and every real shotgrub
    // flight; the old 2400 let ~4.9k rows hold ~190 MB of samples on the client for no extra evidence.
    private const int ShotgrubRemoteMaximumSamples = 900;
    // A non-finite measurement is unusable, so it is counted and published instead of being silently
    // coerced into a failed product comparison.
    private int shotgrubNonFiniteMeasurements;
    // How much of the measured window really had bullets in the world.
    private int shotgrubWindowFrames, shotgrubWindowBulletFrames, shotgrubWindowPeakBullets;
    // How many of the window's frames had more than one original volley airborne at once. The
    // performance axis asks for OVERLAPPING volleys, so the overlap is measured from the recorded
    // bullets and published instead of being assumed from the launch argument.
    private int shotgrubWindowOverlapFrames, shotgrubWindowPeakVolleys;
    private bool shotgrubVolleyCoveredWindow;
    // The in-fire screenshots. The PNG is the human-checkable artifact; the numeric viewport evidence
    // above is the machine-checkable one, and this list never claims to be the other.
    private readonly List<Dictionary<string, object>> shotgrubInFireCaptures = new List<Dictionary<string, object>>();
    private float shotgrubNextCaptureAt;
    private const int ShotgrubInFireCaptureLimit = 3;
    private const float ShotgrubInFireCaptureSpacing = 12f;
    // Whether the whole-room camera fixture really owned the camera while the volley ran, read from the
    // fixture's own ownership state rather than assumed from the launch argument.
    private bool shotgrubSawRoomCameraCertificate;
    private int shotgrubCameraFixtureFrames, shotgrubCameraNativeFrames;
    private bool shotgrubCaptureRequested;
    private int shotgrubCaptureFailed;
    private int shotgrubHitUnbound, shotgrubHitNotApplied, shotgrubApplyDepth, shotgrubHitReentrantCalls, shotgrubHitUnlatched;
    // The group every check recorded from here on belongs to, so the flat checks list and the
    // separated conclusion groups are the SAME assertions reported two ways.
    private string shotgrubGroup = "objectExists";

    private static readonly FieldInfo ShotgrubDeltaAngle =
        AccessTools.Field(typeof(ShotgrubManAttack1.GrossBullet), "deltaAngle");

    private void InstallShotgrubDiagnostics(Harmony observation)
    {
        if (!ShotgrubMode) return;
        shotgrubMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // Bind each BulletScriptSource to the round it belongs to. BulletScriptSource.Initialize
        // assigns RootTransform before it calls Bullet.Initialize, so this read-only prefix sees the
        // source transform; the script's own Top() then runs on its first tick.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubBeforeInitialize"));
        // The GrubBullets are fired from GrossBullet.OnBulletDestruction (a Bullet, not a Script), so
        // Fire does not copy RootTransform onto them. This pair records the firing bullet so each child
        // is attached to the parent that really produced it instead of being guessed by proximity.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubBeforeTermination"));
        // #50 asks for the preventSpawningProjectiles flag's real result. Bullet.HandleBulletDestruction
        // computes it and passes it to the virtual OnBulletDestruction, so this prefix on the ORIGINAL's
        // own override reads the exact value its split decision was made with -- no inference from the
        // child count. GrubBullet inherits the base no-op override, which simply never records here.
        observation.Patch(AccessTools.Method(typeof(ShotgrubManAttack1.GrossBullet), "OnBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubBeforeGrossDestruction"));
        // Installed in both measurements: the product removes a destroyed projectile from its id map, so
        // a Performance run that only read the id at termination could find nothing and publish 0.
        // Resolving it every tick keeps the authority's read-back alive while the bullet still exists.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubAfterTick"));
        // The collision flags only say a projectile was configured to be able to hit a player. This is
        // where the game's own damage really lands on one. The latch MUST be a prefix: HandleDamage
        // calls rigidbody.healthHaver.ApplyDamage and only returns afterwards, so a postfix would
        // create the latch after the very application it is meant to catch.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubBeforeHandleDamage"));
        // The damage boundary itself. HandleDamage can return before applying anything (reflection, a
        // corpse, the player-delay flag, an invulnerability frame), so a hit is only counted once the
        // player's own HealthHaver takes the call the original makes.
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "ShotgrubAfterApplyDamage"));
    }

    // The player parameter is non-null exactly when this projectile hit a player, so the hit is
    // attributed by the projectile the game itself passed in -- never by proximity or by a nearby
    // health drop.
    public static void ShotgrubBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody, PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.shotgrubRunning || __instance == null || player == null || rigidbody == null) return;
        p.shotgrubPendingHits.Add(new ShotgrubPendingHit {
            projectile = __instance,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth(),
            player = player
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage. The match is CALL-SCOPED, not "newest latch on this HealthHaver":
    // ApplyDamageDirectional runs OnLostArmor/OnDamaged/OnHealthChanged/death callbacks in the middle
    // of its own subtraction, and any of them can re-enter ApplyDamage on the same HealthHaver.
    public static void ShotgrubAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.shotgrubRunning || __instance == null) return;
        if (p.shotgrubApplyDepth > 0) { p.shotgrubHitReentrantCalls++; return; }
        p.shotgrubApplyDepth++;
        int match = -1;
        for (int i = p.shotgrubPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.shotgrubPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0)
        {
            p.shotgrubApplyDepth--;
            p.shotgrubHitUnlatched++;
            return;
        }
        ShotgrubPendingHit pending = p.shotgrubPendingHits[match];
        p.shotgrubPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.shotgrubApplyDepth--;
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f)
            p.RecordShotgrubHit(pending.projectile, landed, damage);
        else
        {
            p.shotgrubHitNotApplied++;
            // A latch that resolveDamage never turned into a real health drop is a cross-peer fact worth
            // keeping, not a counter to swallow. It is recorded with the bullet's own replicated id and
            // the tick it was latched on, so the two peers' damage application can be compared by id
            // rather than by totals.
            p.RecordShotgrubUnappliedHit(pending.projectile, damage, landed, finite);
        }
    }

    // The latched-but-never-applied side of the damage comparison. The peer, the id, the tick and the
    // numbers the original itself passed are recorded; no verdict is drawn, because whether the client
    // re-applies damage is the product's question and the tickets explicitly say a state difference is
    // not by itself a sync defect.
    private void RecordShotgrubUnappliedHit(Projectile projectile, float requestedDamage, float landed, bool finite)
    {
        uint id = projectile == null ? 0 : ShotgrubProjectileId(projectile);
        ShotgrubUnapplied unapplied = new ShotgrubUnapplied
        {
            worldId = id,
            branch = projectile == null ? ShotgrubBranch : ShotgrubBranchOfProjectile(projectile),
            peer = role,
            requestedDamage = requestedDamage,
            landed = finite ? landed : float.NaN,
            healthDeltaReadable = finite,
            tick = projectile != null && projectile.braveBulletScript != null
                && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
                : Time.frameCount
        };
        shotgrubUnappliedHits.Add(unapplied);
        Log("SHOTGRUB-UNAPPLIED-HIT peer=" + role + " worldId=" + id + " branch=" + unapplied.branch
            + " tick=" + unapplied.tick + " requested=" + requestedDamage
            + " landed=" + (finite ? landed.ToString(CultureInfo.InvariantCulture) : "unreadable"));
    }

    // The hit is attributed by the projectile the game itself applied it through, and its branch on
    // THIS peer is recorded beside the peer's A/B label so the two are never confused.
    private void RecordShotgrubHit(Projectile projectile, float appliedDamage, float requestedDamage)
    {
        uint id = ShotgrubProjectileId(projectile);
        if (id == 0) { shotgrubHitUnbound++; return; }
        string branch = ShotgrubBranchOfProjectile(projectile);
        int round = shotgrubRounds.Count == 0 ? -1 : shotgrubRounds[shotgrubRounds.Count - 1].round;
        ShotgrubHit hit = null;
        foreach (ShotgrubHit candidate in shotgrubHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new ShotgrubHit {
                worldId = id,
                branch = branch,
                peer = role,
                damage = appliedDamage,
                requestedDamage = requestedDamage,
                configuredDamage = ShotgrubProjectileDamage(projectile),
                round = round
            };
            shotgrubHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        if (hit.tick <= 0) hit.tick = role == "A" && projectile.braveBulletScript != null
            && projectile.braveBulletScript.bullet != null ? projectile.braveBulletScript.bullet.Tick
            : Time.frameCount;
    }

    // Which story branch a projectile belongs to, answered from this peer's own records where it has
    // them and from the replicated world id where it does not. A projectile that is neither a recorded
    // parent nor a recorded child is reported as unattributed rather than guessed at: the client keeps
    // no shot records at all, so returning the requested branch here would fabricate one.
    private string ShotgrubBranchOfProjectile(Projectile projectile)
    {
        if (projectile != null && projectile.braveBulletScript != null && projectile.braveBulletScript.bullet != null)
        {
            ShotgrubBullet bullet;
            if (shotgrubBullets.TryGetValue(projectile.braveBulletScript.bullet, out bullet) && bullet != null)
                return bullet.branch;
        }
        uint id = ShotgrubProjectileId(projectile);
        if (id != 0)
        {
            foreach (ShotgrubRound round in shotgrubRounds)
                foreach (ShotgrubBullet record in round.bullets)
                {
                    if (record.worldId == id) return record.branch;
                    foreach (ShotgrubBullet child in record.children)
                        if (child.worldId == id) return ShotgrubGrubBranch;
                }
        }
        return "unattributed";
    }

    private static float ShotgrubProjectileDamage(Projectile projectile)
    {
        if (projectile == null || projectile.baseData == null) return 0f;
        return projectile.baseData.damage;
    }

    public static void ShotgrubBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.shotgrubRunning || p.shotgrubInitializing == null
            || p.shotgrubPendingRound == null) return;
        if (__instance.GetType() != typeof(ShotgrubManAttack1)) return;
        p.shotgrubSources[p.shotgrubInitializing.transform] = p.shotgrubPendingRound;
        p.shotgrubPendingRound = null;
    }

    public static void ShotgrubBeforeFire(Bullet __instance)
    {
        if (instance != null) instance.shotgrubFiringParent = __instance;
    }

    public static void ShotgrubAfterFire()
    {
        if (instance != null) instance.shotgrubFiringParent = null;
    }

    public static void ShotgrubBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordShotgrubTermination(deadBullet, "script_vanish");
    }

    public static void ShotgrubBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordShotgrubTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    // The original's own split gate, read where the original reads it. The prefix runs BEFORE the body, so
    // the value is recorded whether or not the guard lets the six children through, which is what makes
    // "the flag was true and the split was suppressed" a visible fact instead of a silent absence.
    public static void ShotgrubBeforeGrossDestruction(ShotgrubManAttack1.GrossBullet __instance,
        bool preventSpawningProjectiles)
    {
        RealPlayProbe p = instance;
        ShotgrubBullet record;
        if (p == null || __instance == null || !p.shotgrubRunning) return;
        if (!p.shotgrubBullets.TryGetValue(__instance, out record)) return;
        record.preventSpawnsSeen = preventSpawningProjectiles ? 1 : 0;
    }

    private void RecordShotgrubTermination(Bullet bullet, string reason)
    {
        ShotgrubBullet record;
        if (!shotgrubRunning || bullet == null || !shotgrubBullets.TryGetValue(bullet, out record)) return;
        RefreshShotgrubId(record);
        // AIBulletBank.DestroyBullet is the path the script's own Vanish() takes (Bullet.Vanish ->
        // BulletManager.DestroyBullet -> AIBulletBank.DestroyBullet, decompiled/Brave.BulletScript/Bullet.cs:467-471
        // and decompiled/AIBulletBank.cs:655-681); a projectile killed by a collision or by the room never
        // passes through it. That marker is what distinguishes the script's own 360-loop Vanish from an
        // external destroy that also reports DieInAir.
        if (reason == "script_vanish" && !record.vanishSeen)
        {
            record.vanishSeen = true;
            record.vanishTick = bullet.Tick;
        }
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the script_vanish marker
        // and a genuine range expiry both arrive here as DieInAir. Only the native DestroyType can tell
        // a collapse in the air apart from a collision, so it is recorded on its own and always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            record.nativeTermination = reason.Substring("native_termination:".Length);
            record.termination = reason;
        }
        if (record.endTick < 0)
        {
            record.endTick = bullet.Tick;
            // Bullet.Position is the original's own last written position (a plain property, never a
            // transform read), so the end position is the real one at the moment the game ended it.
            record.endX = bullet.Position.x;
            record.endY = bullet.Position.y;
            if (record.termination == null) record.termination = reason;
        }
    }

    // The root script and the gross split both declare their bullets inside ShotgrubManAttack1, so the
    // branch is identified by the live bullet's own type -- the class the original instantiates -- and
    // never by a name that happens to be in the source text.
    private static string ShotgrubBranchOf(Bullet bullet)
    {
        if (bullet == null) return null;
        if (bullet.GetType() == typeof(ShotgrubManAttack1.GrossBullet)) return ShotgrubGrossBranch;
        if (bullet.GetType() == typeof(ShotgrubManAttack1.GrubBullet)) return ShotgrubGrubBranch;
        return null;
    }

    private void OnShotgrubSpawned(Bullet bullet, Projectile projectile)
    {
        if (!shotgrubRunning || bullet == null || projectile == null) return;
        if (shotgrubBullets.ContainsKey(bullet)) { shotgrubDuplicates++; return; }
        string branch = ShotgrubBranchOf(bullet);
        if (branch == null) { shotgrubUnbound++; return; }
        if (branch == ShotgrubGrubBranch)
        {
            RecordShotgrubChild(bullet, projectile);
            return;
        }
        ShotgrubRound round = null;
        if (bullet.RootTransform != null) shotgrubSources.TryGetValue(bullet.RootTransform, out round);
        if (round == null) { shotgrubUnbound++; return; }
        AIBulletBank.Entry bankEntry = shotgrubBank == null ? null : shotgrubBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        ShotgrubBullet record = new ShotgrubBullet
        {
            bullet = bullet,
            projectile = projectile,
            branch = branch,
            ordinal = round.bullets.Count,
            bankKey = bullet.BankName,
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
        round.bullets.Add(record);
        shotgrubBullets.Add(bullet, record);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (shotgrubRunning && record.endTick < 0)
            {
                record.endTick = bullet.Tick;
                record.endX = bullet.Position.x;
                record.endY = bullet.Position.y;
            }
        };
        Log("SHOTGRUB spawn round=" + round.round + " ordinal=" + record.ordinal + " branch=" + record.branch
            + " bank=" + record.bankKey + " type=" + bullet.GetType().FullName + " prefab=" + record.prefab
            + " size=" + record.width + "x" + record.height + " damage=" + record.damage
            + " direction=" + record.direction + " speed=" + record.speed
            + " player=" + record.hitsPlayer + " tiles=" + record.hitsTiles);
        // The round is complete once the root has fired its five parents; a parent is never added later.
        if (round.bullets.Count >= ShotgrubVolleyLength) round.parentsDeployed = true;
    }

    // The GrubBullet inherits no RootTransform, so it is attached to the bullet that fired it, recorded
    // by the Fire prefix. The original passes only a Direction and a Speed (no Offset), so the child
    // spawns exactly at its parent's script position and that is published rather than assumed.
    //
    // The child is registered in shotgrubBullets and given its own OnDestruction hook and its own
    // per-tick samples: #51's whole condition is the child's own flight, so a record that the tick
    // sampler never saw would make every one of its assertions unreachable.
    private void RecordShotgrubChild(Bullet bullet, Projectile projectile)
    {
        ShotgrubBullet parent;
        if (shotgrubFiringParent == null || !shotgrubBullets.TryGetValue(shotgrubFiringParent, out parent))
        { shotgrubUnbound++; return; }
        if (shotgrubBullets.ContainsKey(bullet)) { shotgrubDuplicates++; return; }
        AIBulletBank.Entry bankEntry = shotgrubBank == null ? null : shotgrubBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        ShotgrubBullet child = new ShotgrubBullet
        {
            bullet = bullet,
            projectile = projectile,
            branch = ShotgrubGrubBranch,
            ordinal = parent.children.Count,
            // `Bullet.BankName` is left null on this path, and `AIBulletBank.GetBullet` falls back to
            // the literal "default" entry in that case (decompiled/AIBulletBank.cs:478-492), so the
            // key the game really resolved this child through is that fallback -- not the null field,
            // and not the prefab name (the ticket requires the two to stay separate facts).
            bankKey = string.IsNullOrEmpty(bullet.BankName) ? "default" : bullet.BankName,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            // The bullet's OWN tick clock starts at 0 for a child, so this is its own birth; the parent's
            // destruction tick is published separately as parentTick.
            spawnTick = bullet.Tick,
            parentTick = parent.bullet.Tick,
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
            hitsTiles = projectile.specRigidbody != null && projectile.specRigidbody.CollideWithTileMap,
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled
        };
        parent.children.Add(child);
        shotgrubBullets.Add(bullet, child);
        projectile.OnDestruction += delegate(Projectile ending) {
            if (shotgrubRunning && child.endTick < 0)
            {
                child.endTick = bullet.Tick;
                child.endX = bullet.Position.x;
                child.endY = bullet.Position.y;
            }
        };
        RefreshShotgrubChildId(child, projectile);
        Log("SHOTGRUB child parent=" + parent.ordinal + " ordinal=" + child.ordinal + " tick=" + child.spawnTick
            + " direction=" + child.direction + " speed=" + child.speed + " prefab=" + child.prefab);
    }

    private void RefreshShotgrubChildId(ShotgrubBullet child, Projectile projectile)
    {
        if (child.worldId != 0 || projectile == null) return;
        child.worldId = ShotgrubProjectileId(projectile);
    }

    public static void ShotgrubAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        ShotgrubBullet record;
        if (p == null || !p.shotgrubRunning
            || !p.shotgrubBullets.TryGetValue(__instance, out record) || __instance.Destroyed) return;
        p.RefreshShotgrubId(record);
        // The live flags the original itself sets are read in BOTH measurements, before the Motion
        // guard: they are part of the ticket's native condition and must be observable under load too.
        if (record.branch == ShotgrubGrubBranch)
        {
            if (__instance.ManualControl) record.manualControlSeen = true;
            if (__instance.SuppressVfx) record.suppressVfxSeen = true;
        }
        if (record.branch == ShotgrubGrossBranch) p.ReadShotgrubDeltaAngle(record);
        if (!p.shotgrubMotion) return;
        int tick = __instance.Tick;
        if (tick < 1 || tick <= record.sampledTicks) return;
        ShotgrubSample sample = new ShotgrubSample
        {
            tick = tick,
            x = __instance.Position.x,
            y = __instance.Position.y,
            direction = __instance.Direction,
            speed = __instance.Speed,
            manualControl = __instance.ManualControl,
            suppressVfx = __instance.SuppressVfx
        };
        sample.lateral = p.ShotgrubLateral(record, sample);
        sample.aimError = p.ShotgrubAimError(__instance);
        record.motion.Add(sample);
        record.samples++;
        record.sampledTicks = tick;
        if (record.branch == ShotgrubGrubBranch && sample.manualControl && !float.IsNaN(sample.lateral))
        {
            if (record.wiggleSamples == 0) record.lateralFirst = sample.lateral;
            record.lateralLast = sample.lateral;
            record.wiggleSamples++;
        }
        p.RefreshShotgrubId(record);
    }

    // The signed lateral residual against the original's own straight centre track. The straight track
    // is the bullet's OBSERVED spawn position advanced by its own Direction and Speed/60 per tick, the
    // exact expression GrubBullet.Top evaluates for truePosition. Using the observed spawn state keeps
    // this read-only: it never drives the bullet and never refits the track to the observed positions.
    private float ShotgrubLateral(ShotgrubBullet record, ShotgrubSample sample)
    {
        if (record == null) return float.NaN;
        float speed = record.speed;
        Vector2 left = BraveMathCollege.DegreesToVector(record.direction - 90f, 1f);
        Vector2 center = record.origin + BraveMathCollege.DegreesToVector(record.direction, speed / 60f) * sample.tick;
        return Vector2.Dot(new Vector2(sample.x, sample.y) - center, left);
    }

    // Read-only reimplementation of the aim direction the original would have used, only for scoring.
    private float ShotgrubAimError(Bullet bullet)
    {
        if (bullet == null || bullet.BulletManager == null) return float.NaN;
        float want = (bullet.BulletManager.PlayerPosition() - bullet.Position).ToAngle();
        return Mathf.DeltaAngle(bullet.Direction, want);
    }

    // GrossBullet's own private deltaAngle, read from the live object once its Top() has really run.
    // Before the 20-tick wait the field is the constructor's value but the script has not applied it, so
    // the read is gated on the observed tick and published with that gate.
    private void ReadShotgrubDeltaAngle(ShotgrubBullet record)
    {
        if (record == null || record.deltaAngleSeen || ShotgrubDeltaAngle == null || record.bullet == null) return;
        if (record.bullet.Tick <= 20) return;
        object value;
        try { value = ShotgrubDeltaAngle.GetValue(record.bullet); }
        catch (Exception) { return; }
        if (value == null) return;
        record.deltaAngle = (float)value;
        record.deltaAngleReadable = true;
        record.deltaAngleSeen = true;
    }

    private void RefreshShotgrubId(ShotgrubBullet record)
    {
        if (record.worldId != 0 || record.projectile == null) return;
        record.worldId = ShotgrubProjectileId(record.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns hostProjectileIds
    // and the client owns remoteProjectileIds. Reading the authority map on the client resolves nothing,
    // so the correct map is selected by role instead of hardcoding the authority's.
    private uint ShotgrubProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void ShotgrubCheck(bool passed, string name)
    {
        shotgrubChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!shotgrubGroups.TryGetValue(shotgrubGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            shotgrubGroups.Add(shotgrubGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("SHOTGRUB-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and never
    // folded into the pass/fail checks.
    private void ShotgrubHarnessFailure(string reason)
    {
        shotgrubHarnessFailed = true;
        if (shotgrubHarnessReason == null) shotgrubHarnessReason = reason;
        Log("SHOTGRUB-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is recorded by name and, unlike a mere absent observation, it is tied to the
    // group whose required condition it was: the ticket demands this behaviour, the arena did not produce
    // it, so that group's verdict is false and the run cannot read as a pass. It is still not a HARNESS
    // failure -- nothing about the fixture went wrong -- which is why it is kept apart from
    // shotgrubUnobserved and from shotgrubHarnessFailed.
    private readonly List<string> shotgrubUncoveredGroups = new List<string>();

    private void ShotgrubUncovered(string name, string why)
    {
        shotgrubUncovered = true;
        shotgrubUncoveredItems.Add(name + " -- " + why);
        shotgrubUncoveredGroups.Add(shotgrubGroup + ": " + name);
        Log("SHOTGRUB-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger than an uncovered one. "Uncovered" says the scenario the ticket
    // describes never came up; "unobserved" says an observation this harness was REQUIRED to take was
    // not taken. It is named with the group that needed it, it is published, and it makes the verdict
    // false: a missing observation must never read as a pass.
    private void ShotgrubUnobserved(string group, string name, string why)
    {
        shotgrubUnobserved.Add(group + ": " + name + " -- " + why);
        Log("SHOTGRUB-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void ShotgrubGroupCheck(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!shotgrubGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            shotgrubGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        shotgrubChecks.Add(new Dictionary<string, object> { { "name", group + ": " + name }, { "passed", passed } });
        Log("SHOTGRUB-GROUP-" + group + " " + passed + " " + name);
    }

    // A measurement that is not finite cannot answer a comparison one way or the other. It is counted
    // and named rather than being coerced into a failed product check by float arithmetic.
    private bool ShotgrubFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        shotgrubNonFiniteMeasurements++;
        return false;
    }

    private Camera ShotgrubCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool ShotgrubOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    private static void ShotgrubCameraGeometry(Camera camera, out float size, out float aspect, out Vector3 position)
    {
        size = camera == null ? 0f : camera.orthographicSize;
        aspect = camera == null ? 0f : camera.aspect;
        position = camera == null ? Vector3.zero : camera.transform.position;
    }

    // The per-frame sampler, called from the probe's own LateUpdate dispatch while this driver runs. It
    // takes the real on-screen evidence for every live local bullet and every replica the client
    // really received, and it counts how much of the measured window had bullets.
    private void ObserveShotgrubFrame()
    {
        if (!shotgrubRunning) return;
        // The idle baseline (phase 1) and the post-round tail (phase 3) are deliberately not part of the
        // measured window; only the live-volley phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            shotgrubWindowFrames++;
            shotgrubWindowPeakBullets = Math.Max(shotgrubWindowPeakBullets, alive);
            if (alive > 0) shotgrubWindowBulletFrames++;
            ShotgrubCountLiveVolleys();
        }
        // The whole-room camera fixture's own ownership state, read from the fixture rather than
        // assumed from the launch argument.
        if (roomCameraEnabled)
        {
            shotgrubSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) shotgrubCameraFixtureFrames++;
            else shotgrubCameraNativeFrames++;
        }
        Camera camera = ShotgrubCamera();
        float size, aspect;
        Vector3 position;
        ShotgrubCameraGeometry(camera, out size, out aspect, out position);
        foreach (ShotgrubBullet record in shotgrubBullets.Values)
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
        if (role == "B")
        {
            // Attribution A/B only (ETGM_HURT_NOSAMPLE=1): the sampler is the measuring instrument, so a
            // run with it switched off says how much of the client's window is product/engine cost and
            // how much is the instrument. Never used for a verdict: the peersSync checks go unobserved.
            if (Environment.GetEnvironmentVariable("ETGM_HURT_NOSAMPLE") == "1") return;
            float replicaStarted = Time.realtimeSinceStartup;
            ObserveShotgrubReplicas(camera);
            shotgrubReplicaSampleMs += (Time.realtimeSinceStartup - replicaStarted) * 1000f;
            shotgrubReplicaSampleFrames++;
            // The fixture's own sampler cost is published: if it ever becomes a visible share of the
            // frame it disqualifies the frame cost as product evidence, and this line is how that is
            // caught instead of argued about.
            if (shotgrubReplicaSampleFrames >= 300)
            {
                Log("SHOTGRUB replica-sampler role=" + role + " frames=" + shotgrubReplicaSampleFrames
                    + " avgMs=" + (shotgrubReplicaSampleMs / shotgrubReplicaSampleFrames).ToString("0.000", CultureInfo.InvariantCulture)
                    + " rows=" + shotgrubRemoteRows.Count);
                shotgrubReplicaSampleMs = 0f;
                shotgrubReplicaSampleFrames = 0;
            }
        }
    }

    // Counts how many recorded original volleys still have a bullet airborne. A volley is its own
    // source object, so its five parents and the children those parents produced are one volley; two
    // live volleys in the same frame is the overlap the performance axis asks for.
    private void ShotgrubCountLiveVolleys()
    {
        int live = 0;
        foreach (ShotgrubRound round in shotgrubRounds)
        {
            bool any = false;
            foreach (ShotgrubBullet record in round.bullets)
            {
                if (record.endTick < 0 && record.projectile != null) { any = true; break; }
                foreach (ShotgrubBullet child in record.children)
                    if (child.endTick < 0 && child.projectile != null) { any = true; break; }
                if (any) break;
            }
            if (any) live++;
        }
        if (live >= 2) shotgrubWindowOverlapFrames++;
        shotgrubWindowPeakVolleys = Math.Max(shotgrubWindowPeakVolleys, live);
    }

    // Role B's real, by-id validation of the replicas it actually received. A replica whose Projectile
    // is not created yet (or already destroyed) is a genuine "not observed" state and is recorded as
    // such, never counted as a pass.
    private void ObserveShotgrubReplicas(Camera camera)
    {
        try
        {
            // #23：每帧只读一次缩放与缓存增量；命中 hit-stop/慢动作时记一行（上限 200 行）。
            float scale = Time.timeScale;
            if (scale < shotgrubScaleMin) shotgrubScaleMin = scale;
            if (scale < 0.999f)
            {
                shotgrubScaleSlowFrames++;
                if (shotgrubScaleLogs < 200)
                {
                    shotgrubScaleLogs++;
                    Log("SHOTGRUB-TIMESCALE frame=" + Time.frameCount
                        + " scale=" + scale.ToString("0.0000", CultureInfo.InvariantCulture)
                        + " dt=" + Time.deltaTime.ToString("0.00000", CultureInfo.InvariantCulture)
                        + " brave=" + BraveTime.DeltaTime.ToString("0.00000", CultureInfo.InvariantCulture)
                        + " slowFrames=" + shotgrubScaleSlowFrames);
                }
            }
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            // A replica row that is absent from remoteProjectiles this frame was really removed by the
            // product; its removal frame is published so the cross-peer per-id join has an end on the
            // client side as well as on the authority's tick clock.
            foreach (Dictionary<string, object> seen in shotgrubRemoteRows) seen["aliveThisFrame"] = false;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row;
                if (!shotgrubRemoteRowIndex.TryGetValue(id, out row))
                {
                    // The id cap is a driver budget, not a property of the product, so hitting it is
                    // recorded as a distinct truncation and answered by the peersSync verdict below. It
                    // must never be a silent skip: a truncated list read as complete is exactly how a
                    // fabricated "the client never received host id(s)" gap is manufactured.
                    if (shotgrubRemoteRows.Count >= ShotgrubRemoteMaximumIds)
                    {
                        shotgrubRemoteRowsDropped++;
                        if (shotgrubRemoteIdCapDroppedIds.Count < 8192 && !shotgrubRemoteIdCapDroppedIds.Contains(id))
                            shotgrubRemoteIdCapDroppedIds.Add(id);
                        continue;
                    }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        // The replica's own geometry, read from the real replicated object: the spawn
                        // rotation the client itself built from the authority's angle, and the speed
                        // the product wrote into its baseData. Both are recorded once and published.
                        "direction", null, "speed", null,
                        // The frame the product removed the replica from remoteProjectiles (-1 = still
                        // present when the run ended), and this frame's membership flag.
                        "removedFrame", -1, "aliveThisFrame", false,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    shotgrubRemoteRows.Add(row);
                    shotgrubRemoteRowIndex[id] = row;
                    shotgrubRemoteSeries[id] = new List<ShotgrubRemoteSample>(64);
                    shotgrubRemoteReceived++;
                }
                object state = entry.Value;
                if (state != null && shotgrubRemoteProjectileField == null)
                    shotgrubRemoteProjectileField = AccessTools.Field(state.GetType(), "projectile");
                Projectile projectile = state == null || shotgrubRemoteProjectileField == null
                    ? null : shotgrubRemoteProjectileField.GetValue(state) as Projectile;
                row["aliveThisFrame"] = true;
                row["lastFrame"] = Time.frameCount;
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    shotgrubRemoteMissingProjectile++;
                    continue;
                }
                // The replica's real geometry is read as soon as the live Projectile exists, before
                // the sprite gate, so a visible replica's heading/speed is never lost to a frame in
                // which the sprite was briefly absent.
                if (row["direction"] == null)
                {
                    row["direction"] = Mathf.Repeat(projectile.transform.eulerAngles.z, 360f);
                    row["speed"] = projectile.baseData.speed;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    shotgrubRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) shotgrubRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                shotgrubRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // The per-tick trajectory is bounded and the bound is published, so a truncated series is
                // visible instead of pretending the sampling window was the whole flight. This is a
                // per-replica position-series bound and is a separate concern from the id cap above: it
                // limits how many positions one replica records, never how many replicas are observed.
                bool sampleOnScreen = ShotgrubOnScreen(camera, world);
                List<ShotgrubRemoteSample> series;
                if (shotgrubRemoteSeries.TryGetValue(id, out series) && series.Count < ShotgrubRemoteMaximumSamples)
                {
                    ShotgrubRemoteSample sample;
                    sample.frame = Time.frameCount;
                    sample.x = world.x;
                    sample.y = world.y;
                    sample.onScreen = sampleOnScreen;
                    series.Add(sample);
                }
                else shotgrubRemoteRowsDropped++;
                if (sampleOnScreen)
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    shotgrubRemoteOnScreen++;
                }
            }
            // A row whose id was absent from the whole frame was really retired by the product. The
            // frame is recorded once; a still-present replica keeps removedFrame -1 and says so.
            int removalFrame = Time.frameCount;
            foreach (Dictionary<string, object> seen in shotgrubRemoteRows)
                if (!(bool)seen["aliveThisFrame"] && (int)seen["removedFrame"] < 0)
                {
                    seen["removedFrame"] = removalFrame;
                    shotgrubRemoteRemoved++;
                }
        }
        catch (Exception error) { Log("SHOTGRUB replica observation error=" + error); }
    }

    // The in-fire capture is gated on the world really holding a projectile at the request frame, so a
    // burst can never photograph an empty arena.
    private bool ShotgrubCaptureDue()
    {
        if (!shotgrubRunning || shotgrubInFireCaptures.Count >= ShotgrubInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < shotgrubNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureShotgrubInFire(string volleyTag)
    {
        if (!shotgrubRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = ShotgrubAliveIds();
        string name = "shotgrub-fire-" + role + "-" + ShotgrubBranchName + "-" + volleyTag + "-"
            + (shotgrubInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        // The spacing is re-armed at the request, so a slow capture cannot tighten the burst.
        shotgrubNextCaptureAt = Time.realtimeSinceStartup + ShotgrubInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { shotgrubCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            // The sidecar metadata belongs to the request, not to the asynchronous PNG: the picture may
            // be taken on a later frame, and this row never claims otherwise.
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        shotgrubInFireCaptures.Add(row);
        shotgrubCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("SHOTGRUB capture error=" + error); shotgrubCaptureFailed++; yield break; }
        Log("SHOTGRUB-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
        else shotgrubCaptureFailed++;
        Log("SHOTGRUB-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string ShotgrubFileHash(string path)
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

    private List<uint> ShotgrubAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (ShotgrubBullet record in shotgrubBullets.Values)
                if (record.worldId != 0 && record.endTick < 0 && !ids.Contains(record.worldId)) ids.Add(record.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in shotgrubRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // Bank discovery: ShotgrubManAttack1 has zero referencers in decompiled/, so the only honest way to
    // find the actor that carries it is to ask the live database for a prefab whose real bank exposes
    // the "gross" key with a non-null BulletObject. No GUID is guessed.
    private bool DiscoverShotgrubBank(out string problem)
    {
        problem = null;
        shotgrubBankScan.Clear();
        shotgrubPrefabToSpawn = null;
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
            // The original Top() dereferences the bank without a null check before it fires anything,
            // so a prefab without a health haver would only produce an NRE far from its cause.
            if (prefab.healthHaver == null) { shotgrubBankNoHealth++; continue; }
            if (!ShotgrubHasBankKey(prefab.bulletBank, ShotgrubGrossBranch)) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        shotgrubBankScanned = scanned;
        shotgrubBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes the bank key gross with a health haver.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. This is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            shotgrubBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        shotgrubMatchedEntry = candidates[0].Key;
        shotgrubPrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool ShotgrubHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // One round = one complete original volley plus the split its parents really produce. It is STARTED
    // here and deliberately NOT waited out: the per-frame observer samples the volley's own bullets and
    // the next round starts on its own slot, so several volleys really overlap. The seed is fixed before
    // BulletScriptSource.Initialize; the volley itself is never cropped or re-weighted.
    private void BeginShotgrubRound(int round, int seed)
    {
        if (shotgrubActor == null)
        {
            // A destroyed source is a harness condition, not a product verdict: name it and let the
            // round-count check report the shortfall instead of throwing out of the coroutine.
            ShotgrubHarnessFailure("the volley source actor was destroyed before round " + round
                + "; the mixed menagerie's explosives must not be able to remove the source");
            Log("SHOTGRUB round-start=" + round + " skipped: source actor is gone");
            return;
        }
        ShotgrubRound run = new ShotgrubRound { round = round, seed = seed };
        shotgrubRounds.Add(run);
        GameObject obj = new GameObject("etgm-shotgrub-source-" + round);
        shotgrubSourceObjects.Add(obj);
        obj.transform.position = shotgrubActor.transform.position;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = shotgrubBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(ShotgrubManAttack1).AssemblyQualifiedName
        };
        shotgrubInitializing = source;
        shotgrubPendingRound = run;
        UnityEngine.Random.InitState(seed);
        try { source.Initialize(); }
        finally { shotgrubInitializing = null; shotgrubPendingRound = null; }
        shotgrubRoundsRun = Math.Max(shotgrubRoundsRun, round + 1);
        Log("SHOTGRUB round-start=" + round + " seed=" + seed + " at="
            + (Time.realtimeSinceStartup - shotgrubStarted).ToString("F3", CultureInfo.InvariantCulture));
    }

    // The gap between consecutive volley starts. Every requested volley must be launched inside the
    // measured window with enough of the window left for its own 360-tick flight, so the start room is
    // the window minus that reservation; inside the room the slot is short enough that consecutive
    // volleys are airborne together (a slot above one flight would serialise them again).
    private static float ShotgrubStagger(int wanted, int seconds)
    {
        float room = seconds - ShotgrubStartRoomSeconds - ShotgrubStartMarginSeconds;
        if (room < .5f) room = .5f;
        // One slot per requested volley, so the LAST start still lands inside the room even when the
        // wrapper asks for its maximum group count.
        float slot = wanted <= 1 ? ShotgrubStaggerMaximum : room / wanted;
        return Mathf.Clamp(slot, .1f, ShotgrubStaggerMaximum);
    }

    private int ShotgrubCompleteRounds()
    {
        int kept = 0;
        foreach (ShotgrubRound round in shotgrubRounds)
            if (ShotgrubGrossCount(round) >= ShotgrubVolleyLength) kept++;
        return kept;
    }

    // Every recorded bullet's own end tick is part of the evidence, so the settle waits for the last
    // volley's children to end. It runs OUTSIDE the measured window (both peers close their window at
    // their own `until`) and is bounded: a bullet that never ends is published as such instead of being
    // waited on forever, and validation afterwards names it.
    private IEnumerator SettleShotgrubRounds()
    {
        float until = Time.realtimeSinceStartup + ShotgrubSettleSeconds;
        while (Time.realtimeSinceStartup < until && ShotgrubAnyBulletAlive()) yield return null;
        // Latches still open at the end of the schedule entered HandleDamage but never reached
        // ApplyDamage at all (an early return before the call). Counted, never dropped.
        shotgrubHitNotApplied += shotgrubPendingHits.Count;
        shotgrubPendingHits.Clear();
        Log("SHOTGRUB settle done alive=" + (ShotgrubAnyBulletAlive() ? 1 : 0) + " rounds=" + shotgrubRounds.Count);
    }

    private bool ShotgrubAnyBulletAlive()
    {
        foreach (ShotgrubBullet record in shotgrubBullets.Values)
            if (record.endTick < 0 && record.projectile != null) return true;
        return false;
    }

    private static int ShotgrubGrossCount(ShotgrubRound run)
    {
        int count = 0;
        foreach (ShotgrubBullet record in run.bullets) if (record.branch == ShotgrubGrossBranch) count++;
        return count;
    }

    private static int ShotgrubChildCount(ShotgrubRound run)
    {
        int count = 0;
        foreach (ShotgrubBullet record in run.bullets) count += record.children.Count;
        return count;
    }

    // Test-only (#23 client-hit): keep the real Shotgrub volley firing, move the local player on a
    // slow sinusoid and take one screenshot per second. It does not change the original bullet
    // scripts, the arena or damage; it only makes the "moving client under fire" window observable.
    // Selected by ETGM_HURT_MOVE=1; the normal Shotgrub checks still run, so a failed assertion is
    // recorded as the case verdict and never as a pass.
    // Two frames are sampled: a coroutine started by the action runs its first MoveNext inside the
    // action but can do its heavy work on a later frame, and a single-frame sample would charge that
    // frame to the NEXT warmup instead of to the one that started it.
    private IEnumerator MeasureHurtWarm(string label, Action action)
    {
        long before = GC.GetTotalMemory(false);
        int gc = GC.CollectionCount(0);
        float started = Time.realtimeSinceStartup;
        try { action(); } catch (Exception error) { Log("HURT-MOVE warm " + label + " failed: " + error.GetType().Name + ": " + error.Message); }
        yield return null;
        float first = Time.realtimeSinceStartup;
        int gcFirst = GC.CollectionCount(0) - gc;
        yield return null;
        Log("HURT-MOVE warm " + label + " role=" + role
            + " frameMs=" + ((first - started) * 1000f).ToString("0.00", CultureInfo.InvariantCulture)
            + " frame2Ms=" + ((Time.realtimeSinceStartup - first) * 1000f).ToString("0.00", CultureInfo.InvariantCulture)
            + " gc=" + (GC.CollectionCount(0) - gc)
            + " gcFirst=" + gcFirst
            + " heapDelta=" + (GC.GetTotalMemory(false) - before));
    }

    private IEnumerator HurtMoveCapture(float seconds)
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null) yield break;
        Vector2 origin = player.CenterPosition;
        float started = Time.realtimeSinceStartup;
        float until = started + seconds;
        float nextShot = started;
        float nextHit = started + 2f;
        float nextBreak = started + 3f;
        float nextReplicaLog = started + 5f;
        int index = 0, hits = 0, breaks = 0;
        bool controlDone = false;
        // Mixed bullet-hell load, AUTHORITY ONLY: a few of each enemy whose own original bullet script
        // has a fixture/ticket (Shotgrub #50/#51, Purple Wizard #53–#56, Lead Maiden, Tank Treader,
        // Mine Flayer). Repeating one actor 30 times measured one pattern; the client's cost is driven
        // by the mix of patterns and objects, so the load uses the real ones. Every monster keeps its
        // native AI and shooter, so the host really fires those patterns; the client must see all of
        // them through the product's EtgmEnemy_ replicas and replicated projectiles, because a local
        // spawn here would be fixture load, never the product path.
        int extraMonsters = 0;
        string menagerieKinds = "";
        int menageriePerKind = 4;
        if (role == "A" && player.CurrentRoom != null)
        {
            List<KeyValuePair<string, AIActor>> kinds = new List<KeyValuePair<string, AIActor>>();
            string problem;
            try { if (DiscoverShotgrubBank(out problem) && shotgrubPrefabToSpawn != null) kinds.Add(new KeyValuePair<string, AIActor>("shotgrub", shotgrubPrefabToSpawn)); }
            catch (Exception) { }
            try { if (DiscoverPurpleWizardBank(out problem) && purpleWizardPrefabToSpawn != null) kinds.Add(new KeyValuePair<string, AIActor>("purpleWizard", purpleWizardPrefabToSpawn)); }
            catch (Exception) { }
            try { if (DiscoverLeadMaidenBank(out problem) && leadMaidenPrefabToSpawn != null) kinds.Add(new KeyValuePair<string, AIActor>("leadMaiden", leadMaidenPrefabToSpawn)); }
            catch (Exception) { }
            try { if (DiscoverTankTreaderBank(out problem) && tankTreaderPrefabToSpawn != null) kinds.Add(new KeyValuePair<string, AIActor>("tankTreader", tankTreaderPrefabToSpawn)); }
            catch (Exception) { }
            try { if (DiscoverMineFlayerBank(out problem) && mineFlayerPrefabToSpawn != null) kinds.Add(new KeyValuePair<string, AIActor>("mineFlayer", mineFlayerPrefabToSpawn)); }
            catch (Exception) { }
            int slot = 0, slots = Mathf.Max(1, kinds.Count * menageriePerKind);
            for (int k = 0; k < kinds.Count; k++)
            {
                menagerieKinds += (menagerieKinds.Length == 0 ? "" : ",") + kinds[k].Key;
                for (int i = 0; i < menageriePerKind; i++)
                {
                    float angle = slot * (360f / slots) * Mathf.Deg2Rad;
                    float radius = 5f + (slot % 4) * 2f;
                    slot++;
                    Vector2 at = origin + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
                    AIActor extra = null;
                    try
                    {
                        extra = AIActor.Spawn(kinds[k].Value, at, player.CurrentRoom,
                            false, AIActor.AwakenAnimationType.Default, false);
                    }
                    catch (Exception error)
                    {
                        Log("HURT-MOVE menagerie spawn failed kind=" + kinds[k].Key + " " + error.GetType().Name);
                        continue;
                    }
                    if (extra == null) continue;
                    if (extra.behaviorSpeculator != null) extra.behaviorSpeculator.enabled = true;
                    if (extra.aiShooter != null) extra.aiShooter.enabled = true;
                    extra.State = AIActor.ActorState.Normal;
                    extra.IsGone = false;
                    extra.PlayerTarget = player;
                    extraMonsters++;
                }
            }
            Log("HURT-MOVE menagerie role=" + role + " kinds=" + menagerieKinds
                + " perKind=" + menageriePerKind + " spawned=" + extraMonsters);
        }
        // Breakables: ONLY the room's native MinorBreakable objects. Clones are not part of the product's
        // environment index (ENV-PROBE registers native objects only), so a broken clone proves nothing
        // about sync. The host calls Break() on native bodies; the client's native bodies must follow.
        List<MinorBreakable> testBreakables = new List<MinorBreakable>();
        if (player.CurrentRoom != null)
            foreach (MinorBreakable native in player.CurrentRoom.GetComponentsAbsoluteInRoom<MinorBreakable>())
                if (native != null && !native.IsBroken) testBreakables.Add(native);
        Log("HURT-MOVE load role=" + role + " monsters=" + extraMonsters
            + " kinds=" + (menagerieKinds.Length == 0 ? "-" : menagerieKinds)
            + " nativeBreakables=" + testBreakables.Count);
        if (role == "A") Log("HURT-MOVE breakables are native and host-broken; the client must follow product sync");
        // One forced collection before the measured window: separates "this hit allocated a lot"
        // from "the scene was still sitting just under the GC threshold". Test-only.
        long gcPre = GC.GetTotalMemory(false);
        float gcStarted = Time.realtimeSinceStartup;
        GC.Collect();
        yield return null;
        Log("HURT-MOVE gc-pre role=" + role
            + " frameMs=" + ((Time.realtimeSinceStartup - gcStarted) * 1000f).ToString("0.00", CultureInfo.InvariantCulture)
            + " heapBefore=" + gcPre + " heapAfter=" + GC.GetTotalMemory(false));
        // #23 DIAG (ETGM_HURT_DIAG=1, attribution only): every remaining candidate of the one-time
        // first-hit cost is run once, BEFORE the standard warmups, and measured on its own. Whichever
        // line eats the ~500 ms / ~50 MB names the owner; the standard run (flag off) is byte-for-byte
        // the old sequence so the acceptance window stays comparable with run50/54/57.
        if (Environment.GetEnvironmentVariable("ETGM_HURT_DIAG") == "1")
        {
            yield return MeasureHurtWarm("diag-sprite-material", delegate {
                tk2dBaseSprite body = player.sprite;
                if (body == null) return;
                body.usesOverrideMaterial = true;
                Material material = body.renderer == null ? null : body.renderer.material;
                if (material != null)
                {
                    material.DisableKeyword("BRIGHTNESS_CLAMP_ON");
                    material.EnableKeyword("BRIGHTNESS_CLAMP_OFF");
                    material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
                    material.DisableKeyword("BRIGHTNESS_CLAMP_OFF");
                    material.SetColor("_OverrideColor", Color.white);
                }
                tk2dSprite[] outlines = SpriteOutlineManager.GetOutlineSprites(body);
                if (outlines == null) return;
                for (int i = 0; i < outlines.Length; i++)
                    if (outlines[i] != null && outlines[i].renderer != null)
                    {
                        Material outline = outlines[i].renderer.material;
                        if (outline != null) outline.SetColor("_OverrideColor", Color.white);
                    }
            });
            yield return MeasureHurtWarm("diag-enemy-hurt-audio", delegate {
                AkSoundEngine.PostEvent("Play_ENM_hurt", player.gameObject);
            });
            yield return MeasureHurtWarm("diag-sticky-friction", delegate {
                if (StickyFrictionManager.Instance != null)
                    StickyFrictionManager.Instance.RegisterPlayerDamageStickyFriction(0.5f);
            });
            yield return MeasureHurtWarm("diag-invuln-period", delegate {
                HealthHaver health = player.healthHaver;
                MethodInfo period = AccessTools.Method(typeof(HealthHaver), "HandleInvulnerablePeriod");
                if (period != null) health.StartCoroutine((IEnumerator)period.Invoke(health, new object[] { 0.01f }));
                AccessTools.Field(typeof(HealthHaver), "vulnerable").SetValue(health, true);
            });
            yield return MeasureHurtWarm("diag-modify-damage", delegate {
                System.Action<HealthHaver, HealthHaver.ModifyDamageEventArgs> modify = player.healthHaver.ModifyDamage;
                if (modify == null) return;
                HealthHaver.ModifyDamageEventArgs args = new HealthHaver.ModifyDamageEventArgs();
                args.InitialDamage = 0.001f;
                args.ModifiedDamage = 0.001f;
                modify(player.healthHaver, args);
            });
            // Control frames: a no-op next to the handler tells "the heap crossed its GC threshold on
            // this frame" apart from "this handler costs half a second".
            yield return MeasureHurtWarm("diag-idle", delegate { });
            yield return MeasureHurtWarm("diag-idle-b", delegate { });
            // The handler's own calls, in the order PlayerController.Damaged makes them. Each one is
            // measured on its own; the full handler runs afterwards and must be cheap if one of these
            // owned the spike.
            yield return MeasureHurtWarm("diag-pc-alienfx", delegate {
                PlatformInterface.SetAlienFXColor(Color.white, 1f);
            });
            yield return MeasureHurtWarm("diag-pc-vibration", delegate {
                player.DoVibration(Vibration.Time.Quick, Vibration.Strength.Medium);
            });
            yield return MeasureHurtWarm("diag-pc-vignette", delegate {
                if (Pixelator.Instance != null) Pixelator.Instance.HandleDamagedVignette(Vector2.zero);
            });
            yield return MeasureHurtWarm("diag-pc-exploder", delegate {
                Exploder.DoRadialKnockback(player.CenterPosition, 50f, 3f);
            });
            yield return MeasureHurtWarm("diag-pc-cease", delegate {
                if (player.CurrentGun != null && player.CurrentGun.IsCharging) player.CurrentGun.CeaseAttack(false);
            });
            yield return MeasureHurtWarm("diag-pc-received", delegate {
                // Field-like event: the compiler's backing field carries the same name.
                System.Delegate subscriber = AccessTools.Field(typeof(PlayerController), "OnReceivedDamage") == null
                    ? null : (System.Delegate)AccessTools.Field(typeof(PlayerController), "OnReceivedDamage").GetValue(player);
                if (subscriber == null) { Log("HURT-MOVE diag-pc-received role=" + role + " subscribers=0"); return; }
                Log("HURT-MOVE diag-pc-received role=" + role + " subscribers=" + subscriber.GetInvocationList().Length);
                subscriber.DynamicInvoke(new object[] { player });
            });
            yield return MeasureHurtWarm("diag-player-damaged", delegate {
                MethodInfo damaged = AccessTools.Method(typeof(PlayerController), "Damaged");
                if (damaged == null) return;
                damaged.Invoke(player, new object[] { player.healthHaver.GetCurrentHealth(),
                    player.healthHaver.GetMaxHealth(), CoreDamageTypes.None, DamageCategory.Normal, Vector2.zero });
            });
            yield return MeasureHurtWarm("diag-player-damaged-b", delegate {
                MethodInfo damaged = AccessTools.Method(typeof(PlayerController), "Damaged");
                if (damaged == null) return;
                damaged.Invoke(player, new object[] { player.healthHaver.GetCurrentHealth(),
                    player.healthHaver.GetMaxHealth(), CoreDamageTypes.None, DamageCategory.Normal, Vector2.zero });
            });
            yield return MeasureHurtWarm("diag-flash-on-hit", delegate {
                HealthHaver health = player.healthHaver;
                AccessTools.Field(typeof(HealthHaver), "materialsToFlash").SetValue(health, new List<Material>());
                AccessTools.Field(typeof(HealthHaver), "outlineMaterialsToFlash").SetValue(health, new List<Material>());
                AccessTools.Field(typeof(HealthHaver), "sourceColors").SetValue(health, new List<Color>());
                MethodInfo flash = AccessTools.Method(typeof(HealthHaver), "FlashOnHit");
                if (flash != null)
                    health.StartCoroutine((IEnumerator)flash.Invoke(health,
                        new object[] { DamageCategory.Normal, null }));
            });
            yield return MeasureHurtWarm("diag-apply-early-return", delegate {
                HealthHaver health = player.healthHaver;
                bool saved = health.PreventAllDamage;
                health.PreventAllDamage = true;
                try
                {
                    health.ApplyDamage(0.001f, Vector2.zero, "etgm-hurt-diag-prevent",
                        CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
                }
                finally { health.PreventAllDamage = saved; }
            });
        }
        // Preload one native hit before the measured window: if the 47 MB / GC is a one-time
        // first-hit asset load, this hit absorbs it and the measured hits stay small.
        yield return MeasureHurtWarm("vignette", delegate {
            if (Pixelator.Instance != null) Pixelator.Instance.HandleDamagedVignette(Vector2.zero);
        });
        yield return MeasureHurtWarm("exploder", delegate { Exploder.DoRadialKnockback(origin, 50f, 3f); });
        yield return MeasureHurtWarm("shake", delegate {
            if (GameManager.Instance.MainCameraController != null)
                GameManager.Instance.MainCameraController.DoScreenShake(
                    new ScreenShakeSettings(0.25f, 7f, 0.1f, 0.3f), origin);
        });
        yield return MeasureHurtWarm("health-ui", delegate {
            if (GameUIRoot.Instance != null)
                GameUIRoot.Instance.UpdatePlayerHealthUI(player, player.healthHaver);
        });
        yield return MeasureHurtWarm("debug-log", delegate { Debug.Log("etgm-hurt-warm"); });
        yield return MeasureHurtWarm("flash-on-hit", delegate {
            System.Reflection.MethodInfo flash = AccessTools.Method(typeof(HealthHaver), "FlashOnHit");
            if (flash != null)
                player.healthHaver.StartCoroutine((IEnumerator)flash.Invoke(player.healthHaver,
                    new object[] { DamageCategory.Normal, null }));
        });
        yield return MeasureHurtWarm("hurt-audio", delegate {
            AkSoundEngine.PostEvent("Play_CHR_general_hurt_01", player.gameObject);
        });
        yield return MeasureHurtWarm("dot-hit", delegate {
            GameManager.Instance.PrimaryPlayer.healthHaver.ApplyDamage(0.001f, Vector2.zero,
                "etgm-hurt-warm-dot", CoreDamageTypes.None, DamageCategory.DamageOverTime, false, null, false);
        });
        long preloadHeap = GC.GetTotalMemory(false);
        int preloadGc = GC.CollectionCount(0);
        float preloadStarted = Time.realtimeSinceStartup;
        player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "etgm-hurt-preload",
            CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
        yield return null;
        Log("HURT-MOVE preload-hit role=" + role
            + " frameMs=" + ((Time.realtimeSinceStartup - preloadStarted) * 1000f).ToString("0.00", CultureInfo.InvariantCulture)
            + " gc=" + (GC.CollectionCount(0) - preloadGc)
            + " heapDelta=" + (GC.GetTotalMemory(false) - preloadHeap));
        player.forceFire = true;
        player.forceAimPoint = origin + new Vector2(1f, 0f);
        while (Time.realtimeSinceStartup < until && player != null)
        {
            float t = Time.realtimeSinceStartup - started;
            // 连续移动（不是每帧瞬移）：forcedInput 走原生 locomotion/碰撞，子弹才有真实命中窗口。
            // 幅度压在 1.2 单位内，仍然停留在原始 volley 的瞄准线附近。
            Vector2 dir = new Vector2(Mathf.Sin(t * 1.1f), Mathf.Cos(t * 0.7f) * 0.35f);
            player.usingForcedInput = true;
            player.forcedInput = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.zero;
            if (!controlDone && Time.realtimeSinceStartup >= started + 2f)
            {
                controlDone = true;
                long heapBefore = GC.GetTotalMemory(false);
                int gcBefore = GC.CollectionCount(0);
                float controlStarted = Time.realtimeSinceStartup;
                yield return null;
                Log("HURT-MOVE control role=" + role
                    + " frameMs=" + ((Time.realtimeSinceStartup - controlStarted) * 1000f).ToString("0.00", CultureInfo.InvariantCulture)
                    + " gc=" + (GC.CollectionCount(0) - gcBefore)
                    + " heapDelta=" + (GC.GetTotalMemory(false) - heapBefore));
            }
            if (Time.realtimeSinceStartup >= nextHit)
            {
                nextHit += 2f;
                long heapBefore = GC.GetTotalMemory(false);
                int gcBefore = GC.CollectionCount(0);
                float hitStarted = Time.realtimeSinceStartup;
                player.healthHaver.ApplyDamage(0.5f, Vector2.zero, "etgm-hurt-move",
                    CoreDamageTypes.None, DamageCategory.Normal, false, null, false);
                yield return null;
                hits++;
                Log("HURT-MOVE hit role=" + role + " n=" + hits
                    + " frameMs=" + ((Time.realtimeSinceStartup - hitStarted) * 1000f).ToString("0.00", CultureInfo.InvariantCulture)
                    + " gc=" + (GC.CollectionCount(0) - gcBefore)
                    + " heapDelta=" + (GC.GetTotalMemory(false) - heapBefore)
                    + " health=" + player.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture));
            }
            if (role == "A" && Time.realtimeSinceStartup >= nextBreak)
            {
                nextBreak += 0.5f;
                for (int b = 0; b < testBreakables.Count; b++)
                {
                    MinorBreakable mb = testBreakables[b];
                    if (mb == null || mb.IsBroken) continue;
                    mb.Break();
                    breaks++;
                    Log("HURT-MOVE break role=" + role + " n=" + breaks + " prop=" + mb.name);
                    break;
                }
            }
            if (Time.realtimeSinceStartup >= nextReplicaLog)
            {
                nextReplicaLog += 5f;
                Log("HURT-MOVE replicas role=" + role + " t=" + t.ToString("0.0", CultureInfo.InvariantCulture)
                    + " clientReplicas=" + CountEtgmEnemyReplicas() + " enemyStates=" + EnemyStateCount());
            }
            if (Time.realtimeSinceStartup >= nextShot)
            {
                nextShot += 1f;
                index++;
                string path = Path.Combine(output, "hurt-move-" + role + "-" + index.ToString("D3", CultureInfo.InvariantCulture) + ".png");
                try { CaptureProbeScreenshot(path); } catch (Exception) { }
                Log("HURT-MOVE role=" + role + " shot=" + index
                    + " health=" + player.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture)
                    + " pos=" + player.CenterPosition.x.ToString("0.00", CultureInfo.InvariantCulture)
                    + "," + player.CenterPosition.y.ToString("0.00", CultureInfo.InvariantCulture));
            }
            yield return null;
        }
        if (player != null)
        {
            player.usingForcedInput = false;
            player.forcedInput = Vector2.zero;
            player.forceFire = false;
            player.forceAimPoint = null;
        }
        int nativeBroken = 0;
        for (int i = 0; i < testBreakables.Count; i++)
            if (testBreakables[i] == null || testBreakables[i].IsBroken) nativeBroken++;
        Log("HURT-MOVE end role=" + role + " shots=" + index
            + " nativeBroken=" + nativeBroken + "/" + testBreakables.Count
            + " clientReplicas=" + CountEtgmEnemyReplicas() + " enemyStates=" + EnemyStateCount());
    }

    // Replicas the PRODUCT created (HandleEnemySpawn names them EtgmEnemy_<id>). A locally spawned
    // native actor never carries that name, so this count cannot be inflated by the fixture itself.
    private int CountEtgmEnemyReplicas()
    {
        int count = 0;
        try
        {
            AIActor[] actors = UnityEngine.Object.FindObjectsOfType<AIActor>();
            for (int i = 0; i < actors.Length; i++)
                if (actors[i] != null && actors[i].gameObject != null
                    && actors[i].gameObject.name.StartsWith("EtgmEnemy_", StringComparison.Ordinal)) count++;
        }
        catch (Exception) { }
        return count;
    }

    private int EnemyStateCount()
    {
        try { return Field<IDictionary>("enemyStates").Count; } catch (Exception) { return -1; }
    }

    private IEnumerator ShotgrubChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the shotgrub entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = ShotgrubIssue();
            shotgrubMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "shotgrub fixture arena is not established");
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
            // The hit observation measures a real health DECREMENT, so the player must actually sit at
            // its maximum: ApplyDamageDirectional repairs an over-maximum health before any rejection
            // guard, and that repair would otherwise be read as a landed hit.
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so a health "
                    + "repair could be mistaken for damage; the hit observation is not usable");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // The staging puts the shooter, the player and the whole flight path between them inside
            // the arena -- and therefore inside the whole-room camera fixture's view. The shooter is
            // placed so the volley's aim line crosses the room rather than leaving it immediately.
            Vector2 shooterPoint = center + new Vector2(4f, 6f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? -6f : -5f, -6f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverShotgrubBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + shotgrubBankScanned);
                WriteShotgrubEvidence();
                yield break;
            }
            if (role == "A")
            {
                shotgrubActor = AIActor.Spawn(shotgrubPrefabToSpawn, shooterPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                // Fixture-only: the volley SOURCE must survive the scene's own load. The mixed
                // menagerie (#23, run69) fires real explosives (TankTreader huge bullets, MineFlayer
                // mines) and one of them destroyed the source mid-window, after which BeginShotgrubRound
                // dereferenced a destroyed actor. The source is a harness instrument, not a participant:
                // it takes no damage, and its volley script is unchanged.
                if (shotgrubActor != null && shotgrubActor.healthHaver != null)
                    shotgrubActor.healthHaver.PreventAllDamage = true;
                if (shotgrubActor == null || shotgrubActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched shotgrub actor/bank could not be spawned");
                    WriteShotgrubEvidence();
                    yield break;
                }
                if (shotgrubActor.behaviorSpeculator != null) shotgrubActor.behaviorSpeculator.enabled = false;
                if (shotgrubActor.aiShooter != null) shotgrubActor.aiShooter.enabled = false;
                shotgrubActor.State = AIActor.ActorState.Normal;
                shotgrubActor.IsGone = false;
                // The original script asks the bank for the player position, so the actor must really
                // have the live player as its target -- otherwise the aim direction is meaningless.
                shotgrubActor.PlayerTarget = player;
                if (shotgrubActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WriteShotgrubEvidence();
                    yield break;
                }
                shotgrubBank = shotgrubActor.bulletBank;
                shotgrubBank.OnBulletSpawned += OnShotgrubSpawned;
                yield return Wait("Shotgrub native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == shotgrubActor) return true;
                    return false;
                }, 10f);
            }
            if (Environment.GetEnvironmentVariable("ETGM_HURT_MOVE") == "1")
            {
                Log("HURT-MOVE begin role=" + role + " seconds=" + seconds
                    + " health=" + player.healthHaver.GetCurrentHealth().ToString("0.0", CultureInfo.InvariantCulture));
                StartCoroutine(HurtMoveCapture(seconds));
            }
            yield return Barrier("shotgrub-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("shotgrub-idle");
            BeginProjectileCasePhase(2);
            shotgrubRunning = true;
            shotgrubStarted = Time.realtimeSinceStartup;
            // The measured window opens BEFORE the first round fires and stays open while rounds keep
            // coming: the window is what must contain the bullets, not the other way round.
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("shotgrub-observers-ready");
            int roundsKept = 0, seedRound = 0;
            if (role == "A")
            {
                // Motion keeps one complete round; Performance fires the requested number of volleys on
                // a stagger, so they are really airborne together instead of one after another. Both are
                // complete original volleys -- nothing is cropped to buy a stress gain.
                int wanted = shotgrubMotion ? 1 : Math.Max(1, requestedGroups);
                float stagger = ShotgrubStagger(wanted, seconds);
                float fireUntil = until - ShotgrubStartRoomSeconds - ShotgrubStartMarginSeconds;
                while (roundsKept < wanted && seedRound < ShotgrubMaxRounds)
                {
                    if (Time.realtimeSinceStartup > fireUntil) break;
                    BeginShotgrubRound(seedRound, 1000003 + seedRound * 7919);
                    seedRound++;
                    // The slot is what makes the next volley overlap this one: the round is never
                    // waited out here, only sampled by the per-frame observer. The same slot gives the
                    // volley's own first tick time to spawn its five parents before they are counted.
                    yield return new WaitForSeconds(stagger);
                    roundsKept = ShotgrubCompleteRounds();
                    // The in-fire burst is requested while the scheduled volleys are really alive, and
                    // it is started WITHOUT being waited for: the PNG's landing is recorded on its own
                    // row, and waiting here would stretch the slot and serialise the volleys again.
                    if (ShotgrubCaptureDue()) StartCoroutine(CaptureShotgrubInFire("schedule"
                        + (seedRound - 1).ToString("D2", CultureInfo.InvariantCulture)));
                }
                // A start made in the last slot may not have spawned its parents on the very frame the
                // slot ended (the script ticks on its own first tick), so the count gets a bounded
                // grace instead of failing a volley that is really there.
                float graceUntil = Time.realtimeSinceStartup + 1f;
                while (roundsKept < wanted && Time.realtimeSinceStartup < graceUntil)
                {
                    yield return null;
                    roundsKept = ShotgrubCompleteRounds();
                }
                Log("SHOTGRUB volleys wanted=" + wanted + " started=" + seedRound + " complete="
                    + roundsKept + " stagger=" + stagger.ToString("F3", CultureInfo.InvariantCulture)
                    + " window-remaining=" + (until - Time.realtimeSinceStartup).ToString("F3", CultureInfo.InvariantCulture));
                // Fewer complete rounds than requested is a harness shortfall, not a weaker product
                // result: forcing the count later would let a run that asked for N pass on fewer.
                if (roundsKept < wanted)
                    ShotgrubHarnessFailure("only " + roundsKept + " of " + wanted
                        + " requested complete rounds fired five parents within " + seedRound
                        + " seeds inside the measured window; the seeds and spawns are in the evidence");
            }
            // The rest of the window is spent with bullets in the world. The in-fire capture burst is
            // taken from inside this loop, gated on the world really holding a projectile at the
            // request frame.
            while (Time.realtimeSinceStartup < until)
            {
                if (ShotgrubCaptureDue())
                {
                    yield return StartCoroutine(CaptureShotgrubInFire("tail"));
                    continue;
                }
                // A further Motion round is only started when a whole round still fits before the
                // deadline, and it is started on the same schedule rather than waited out: a volley
                // started near the end would push its own flight past the window both peers measure.
                if (role == "A" && shotgrubMotion
                    && (projectileCaseMap == null ? 0 : projectileCaseMap.Count) == 0
                    && seedRound < ShotgrubMaxRounds
                    && Time.realtimeSinceStartup + ShotgrubRoundSeconds < until)
                {
                    BeginShotgrubRound(seedRound, 1000003 + seedRound * 7919);
                    seedRound++;
                }
                yield return null;
            }
            shotgrubObservedSeconds = Time.realtimeSinceStartup - shotgrubStarted;
            shotgrubVolleyCoveredWindow = shotgrubWindowBulletFrames > 0;
            // The measured window closes HERE, at both peers' own `until`. The volleys started late in
            // it are still in the air at that instant, so their own end ticks are waited for OUTSIDE
            // the window: leaving those frames in phase 2 would make the authority's window longer than
            // the client's and the two peers' numbers would stop describing the same span.
            BeginProjectileCasePhase(3);
            yield return StartCoroutine(SettleShotgrubRounds());
            yield return new WaitForSeconds(3f);
            ValidateShotgrub();
            WriteShotgrubEvidence();
            yield return Barrier("shotgrub-evidence");
            if (shotgrubHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", shotgrubHarnessReason ?? "shotgrub harness did not produce a usable volley");
            else
                Check(shotgrubPassed, "original ShotgrubManAttack1 " + ShotgrubBranchName + " observations recorded");
            yield return Barrier("shotgrub-complete");
        }
        finally
        {
            shotgrubRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (shotgrubBank != null) shotgrubBank.OnBulletSpawned -= OnShotgrubSpawned;
            foreach (ShotgrubBullet record in shotgrubBullets.Values)
                if (record.projectile != null) record.projectile.DieInAir();
            foreach (GameObject obj in shotgrubSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (shotgrubActor != null) UnityEngine.Object.Destroy(shotgrubActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteShotgrubEvidence();
        }
    }

    private int ShotgrubIssue()
    {
        return ShotgrubBranch == ShotgrubGrubBranch ? 51 : 50;
    }

    private void ShotgrubPublishGroups()
    {
        foreach (string group in shotgrubGroupOrder)
            if (!shotgrubGroups.ContainsKey(group)) shotgrubGroups.Add(group, new List<Dictionary<string, object>>());
        ShotgrubGroupWindow();
        ShotgrubGroupSync();
        ShotgrubGroupScreen();
    }

    // The window really had bullets in it, or the harness says it did not cover the volley. This is a
    // harness shortfall, not a product verdict, and it is never silently a pass.
    private void ShotgrubGroupWindow()
    {
        string group = "performance";
        shotgrubGroup = group;
        ShotgrubGroupCheck(group, shotgrubWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + shotgrubWindowBulletFrames
            + " of " + shotgrubWindowFrames + " frames, peak " + shotgrubWindowPeakBullets);
        if (shotgrubWindowBulletFrames == 0)
        {
            ShotgrubUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + shotgrubWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            ShotgrubHarnessFailure("the measured window contained no frame with live bullets ("
                + shotgrubWindowFrames + " frames sampled)");
        }
        // The performance axis asks for OVERLAPPING original volleys, so more than one volley really
        // airborne at the same instant is asserted where the frames are counted. The client never runs
        // a volley of its own, and Motion deliberately keeps one round, so the check belongs to the
        // authority's performance run only.
        if (role == "A" && !shotgrubMotion)
            ShotgrubGroupCheck(group, shotgrubWindowOverlapFrames > 0,
                "more than one original volley was airborne at once inside the measured window: "
                + shotgrubWindowOverlapFrames + " of " + shotgrubWindowFrames
                + " frames, peak " + shotgrubWindowPeakVolleys + " volleys");
    }

    // What the client really received, by id. Nothing here is answered by the authority's own numbers.
    private void ShotgrubGroupSync()
    {
        shotgrubGroup = "peersSync";
        if (role == "A")
        {
            ShotgrubGroupCheck("peersSync", shotgrubHostIds.Count > 0,
                "authority published its " + ShotgrubBranchName + " world ids: " + shotgrubHostIds.Count);
            if (shotgrubHostIds.Count == 0)
                ShotgrubUnobserved("peersSync", "the " + ShotgrubBranchName + " world id on the authority",
                    "no recorded " + ShotgrubBranchName + " bullet carried a non-zero world id");
            return;
        }
        ShotgrubGroupCheck("peersSync", shotgrubRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + shotgrubRemoteReceived);
        ShotgrubGroupCheck("peersSync", shotgrubRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + shotgrubRemoteSampled);
        ShotgrubGroupCheck("peersSync", shotgrubRemoteReceived > 0 && shotgrubRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + shotgrubRemoteMissingSprite);
        ShotgrubGroupCheck("peersSync", shotgrubRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + shotgrubRemoteRendererDisabled);
        bool series = false;
        foreach (KeyValuePair<uint, List<ShotgrubRemoteSample>> entry in shotgrubRemoteSeries)
            if (entry.Value.Count > 1) { series = true; break; }
        ShotgrubGroupCheck("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        ShotgrubGroupCheck("peersSync", shotgrubRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + shotgrubRemoteOnScreen);
        if (shotgrubRemoteReceived == 0)
            ShotgrubUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (shotgrubRemoteSampled == 0)
            ShotgrubUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (shotgrubRemoteOnScreen == 0)
            ShotgrubUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        // The driver's own id cap is a budget, and a run that hit it did not observe every replica the
        // authority published. That is an unobserved required observation, so it is named here and it
        // makes the peersSync group's verdict false. Without this, the cap silently truncates
        // remoteProjectiles and the truncated list is read as if it were complete -- which is how a
        // driver budget was previously reported as a client that never received those ids.
        if (shotgrubRemoteIdCapDroppedIds.Count > 0)
            ShotgrubUnobserved("peersSync", "every published replica id observed within the driver's id cap",
                shotgrubRemoteIdCapDroppedIds.Count + " distinct distributed projectile id(s) were refused by "
                + "ShotgrubRemoteMaximumIds (" + ShotgrubRemoteMaximumIds + "), so remoteProjectiles is a "
                + "truncated list and cannot answer whether the client received every host id");
    }

    // The real screen evidence and the real picture, per peer, both named and neither standing in for
    // the other.
    private void ShotgrubGroupScreen()
    {
        shotgrubGroup = "screenVisible";
        bool targetOnScreen = false, cameraRead = false;
        int childrenOnScreen = 0, childrenSeen = 0;
        // A child is a full record in shotgrubBullets, so the sampled children are counted by walking that
        // map once; walking the parents' own child lists as well would count each child twice.
        foreach (ShotgrubBullet record in shotgrubBullets.Values)
        {
            if (record.branch == ShotgrubBranch && record.cameraSampled) cameraRead = true;
            if (record.branch == ShotgrubBranch && record.onScreenSamples > 0) targetOnScreen = true;
            if (record.branch == ShotgrubGrubBranch && record.screenSamples > 0)
            {
                childrenSeen++;
                if (record.onScreenSamples > 0) childrenOnScreen++;
            }
        }
        if (role == "A")
        {
            ShotgrubGroupCheck("screenVisible", targetOnScreen,
                "the requested " + ShotgrubBranchName + " bullet projected inside the camera rectangle on at "
                + "least one sampled frame");
            if (!targetOnScreen)
                ShotgrubUnobserved("screenVisible", "a " + ShotgrubBranchName + " bullet inside the camera viewport",
                    "no sampled frame put the bullet's centre inside the viewport rectangle, so the run "
                    + "cannot claim the bullet was ever on screen");
            ShotgrubGroupCheck("screenVisible", cameraRead, "the shader camera was readable while sampling");
            if (!cameraRead)
                ShotgrubUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
            // The children get the same treatment as the bullet the ticket owns, but only on the run
            // where they were really sampled, so the parent ticket is not judged on them.
            if (childrenSeen > 0)
                ShotgrubGroupCheck("screenVisible", childrenOnScreen > 0,
                    "an original GrubBullet child projected inside the camera rectangle: "
                    + childrenOnScreen + " of " + childrenSeen + " sampled children");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in shotgrubInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        ShotgrubGroupCheck("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            ShotgrubUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                shotgrubCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (shotgrubCaptureFailed > 0)
            ShotgrubUnobserved("screenVisible", "every requested capture landed",
                shotgrubCaptureFailed + " capture request(s) never produced a non-empty file");
        if (shotgrubSawRoomCameraCertificate)
            ShotgrubGroupCheck("screenVisible", shotgrubCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the volley ran: fixtureFrames="
                + shotgrubCameraFixtureFrames + " nativeFrames=" + shotgrubCameraNativeFrames);
        if (shotgrubSawRoomCameraCertificate && shotgrubCameraFixtureFrames == 0)
            ShotgrubUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + shotgrubCameraNativeFrames + " frames stayed native), so the picture is a native-zoom "
                + "view that cannot contain the whole lane");
    }

    // Every record of one branch across the given rounds, each returned exactly once. A GrossBullet is
    // its own record and a GrubBullet is its parent's child, so the two classes never overlap and a
    // ticket can only ever be answered by its own bullets.
    private static List<ShotgrubBullet> ShotgrubBranchRecords(List<ShotgrubRound> rounds, string branch)
    {
        List<ShotgrubBullet> found = new List<ShotgrubBullet>();
        foreach (ShotgrubRound round in rounds)
        {
            foreach (ShotgrubBullet record in round.bullets)
            {
                if (record.branch == branch && !found.Contains(record)) found.Add(record);
                foreach (ShotgrubBullet child in record.children)
                    if (child.branch == branch && !found.Contains(child)) found.Add(child);
            }
        }
        return found;
    }

    private static List<ShotgrubBullet> ShotgrubBranchRecords(ShotgrubRound round, string branch)
    {
        return ShotgrubBranchRecords(new List<ShotgrubRound>(new ShotgrubRound[] { round }), branch);
    }

    private void ValidateShotgrub()
    {
        string branch = ShotgrubBranch;
        if (branch == null)
        {
            ShotgrubHarnessFailure("requested branch is neither gross nor grub");
            shotgrubValidated = true;
            return;
        }
        // The authority's own world ids for THIS ticket's bullets, published top-level so the wrapper
        // can join without reconstructing which rounds counted. A GrossBullet round publishes its
        // parents; a GrubBullet round publishes the children those parents really produced.
        shotgrubHostIds.Clear();
        if (branch == ShotgrubGrossBranch)
        {
            foreach (ShotgrubRound round in shotgrubRounds)
                foreach (ShotgrubBullet record in round.bullets)
                    if (record.branch == ShotgrubGrossBranch && record.worldId != 0 && !shotgrubHostIds.Contains(record.worldId))
                        shotgrubHostIds.Add(record.worldId);
        }
        else
        {
            foreach (ShotgrubRound round in shotgrubRounds)
                foreach (ShotgrubBullet record in round.bullets)
                    foreach (ShotgrubBullet child in record.children)
                        if (child.worldId != 0 && !shotgrubHostIds.Contains(child.worldId)) shotgrubHostIds.Add(child.worldId);
        }
        shotgrubGroup = "objectExists";
        // shotgrubRounds is filled only by ShotgrubRound, which only the authority runs, so a client has
        // no local volley by construction.
        ShotgrubCheck(role != "A" || shotgrubRounds.Count > 0, "at least one complete original volley was recorded");
        ShotgrubCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        ShotgrubCheck(role != "A" || shotgrubUnbound == 0, "every native spawn belonged to a recorded round or parent");
        ShotgrubCheck(shotgrubDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            // The client must not execute its own copy of the root script.
            ShotgrubCheck(shotgrubSources.Count == 0 && shotgrubBullets.Count == 0,
                "client does not execute another original root");
            ShotgrubValidateHits(" end of run on peer B");
            ShotgrubPublishGroups();
            shotgrubValidated = true;
            shotgrubPassed = ShotgrubAllChecks();
            return;
        }
        List<ShotgrubRound> kept = new List<ShotgrubRound>();
        foreach (ShotgrubRound round in shotgrubRounds)
            if (ShotgrubGrossCount(round) >= ShotgrubVolleyLength) kept.Add(round);
        if (kept.Count == 0)
        {
            ShotgrubHarnessFailure("all " + shotgrubRoundsRun + " recorded seeds fired fewer than "
                + ShotgrubVolleyLength + " parents; the seeds and spawns are in the evidence");
            shotgrubValidated = true;
            return;
        }
        foreach (ShotgrubRound round in kept)
        {
            ShotgrubCheck(ShotgrubGrossCount(round) == ShotgrubVolleyLength,
                "complete original volley of five parents, round " + round.round);
            // #50 is answered by the parents and #51 by the children the parents produced, so each
            // ticket's validator is handed exactly its own class of record. A ticket whose records are
            // absent is answered by its own harness failure below, never by the other ticket's bullets.
            foreach (ShotgrubBullet record in ShotgrubBranchRecords(round, branch))
                ShotgrubValidateTarget(record, round);
        }
        if (branch == ShotgrubGrubBranch && ShotgrubBranchRecords(shotgrubRounds, branch).Count == 0)
        {
            // The parents flew but the game never destroyed one with a collision, so the original's own
            // split never ran. That is an unobserved condition of the real encounter, not a defect: it is
            // named and it makes the verdict false, and it is never answered by a synthetic destroy.
            ShotgrubUnobserved("objectExists", "a GrubBullet really produced by the original's own split",
                "no gross parent in any recorded round ended in a collision, so OnBulletDestruction ran "
                + "with preventSpawningProjectiles true (or never ran) and no child was ever created");
        }
        ShotgrubPublishGroups();
        shotgrubValidated = true;
        shotgrubPassed = ShotgrubAllChecks();
    }

    private bool ShotgrubAllChecks()
    {
        if (shotgrubHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes the
        // verdict false, exactly like a failed check.
        if (shotgrubUnobserved.Count > 0) return false;
        // An uncovered boundary is not a pass either. The ticket names the behaviour, the arena did not
        // produce it, so the verdict is false and the run is reported as incomplete instead of quietly
        // dropping the assertion. It remains distinct from a failed check and from a harness failure, so
        // the report can still say which one happened.
        if (shotgrubUncovered) return false;
        // A run that never even obtained its own verdict is not a pass.
        if (!shotgrubValidated) return false;
        foreach (Dictionary<string, object> item in shotgrubChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in shotgrubGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!shotgrubGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> ShotgrubGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!shotgrubGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        // A group whose required condition was merely absent is not true either. An unobserved item names
        // its group directly; an uncovered item records the group it was raised inside, because the ticket
        // demanded that behaviour and this run did not produce it.
        foreach (string item in shotgrubUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        foreach (string item in shotgrubUncoveredGroups)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // Per-ticket acceptance. The two tickets share this file's scaffolding, not their verdicts.
    private void ShotgrubValidateTarget(ShotgrubBullet record, ShotgrubRound round)
    {
        string tag = " round " + round.round + " ordinal " + record.ordinal;
        // Everything asserted about THIS ticket's bullet belongs to the ticket's own existence claim and
        // to the performance group's window bookkeeping; the groups that own the picture and the peers
        // are answered separately below, so a missing picture can never be the same claim as a missing
        // bullet. An uncovered condition raised from here is therefore attributed to objectExists.
        if (record.branch == ShotgrubGrossBranch) ShotgrubValidateGross(record, round, tag);
        else ShotgrubValidateGrub(record, tag);
    }

    // #50: the root's five parents. The bank key, the speed and the five deltas are what the original's
    // own source decides, so they are asserted exactly; the 20-tick delay is asserted from the observed
    // samples, and the split is asserted from the six children the original really fired.
    private void ShotgrubValidateGross(ShotgrubBullet record, ShotgrubRound round, string tag)
    {
        shotgrubGroup = "objectExists";
        ShotgrubCheck(record.prefab != null && record.sprite != null && record.width > 0f && record.height > 0f
            && record.rendererEnabled, "original resource with dimensions and an enabled renderer" + tag);
        ShotgrubCheck(record.damage > 0f && record.hitsPlayer, "normal damage and player collision" + tag);
        ShotgrubCheck(record.endTick >= 0, "native termination observed" + tag);
        // Both peers need a non-zero world id: the authority publishes it, but it is the client that reads
        // the id back out of the replicated map, so a client seeing zero is the louder defect.
        ShotgrubCheck(record.worldId != 0, "native world id assigned" + tag);
        ShotgrubCheck(record.bankKey == ShotgrubGrossBranch, "bank key is the original's own gross key" + tag);
        ShotgrubCheck(Math.Abs(record.speed - ShotgrubRootSpeed) < .01f,
            "root fired the parent at the original's speed 9 (" + record.speed + ")" + tag);
        // The root's own deltaAngle sequence is -22.5 + i * 9 for i = 0..4. The ticket warns the last
        // angle is 13.5 and not a symmetric +22.5, so the whole five-value sequence is pinned.
        float[] expected = new float[] { -22.5f, -13.5f, -4.5f, 4.5f, 13.5f };
        if (!record.deltaAngleReadable)
            ShotgrubUncovered("GrossBullet deltaAngle " + expected[Math.Min(record.ordinal, 4)] + tag,
                "the parent's own deltaAngle field was not readable after its 20-tick wait "
                + "(ticks observed: " + record.samples + ")");
        else if (record.ordinal >= 0 && record.ordinal < expected.Length)
            ShotgrubCheck(Math.Abs(record.deltaAngle - expected[record.ordinal]) < .01f,
                "GrossBullet deltaAngle is the original's own " + expected[record.ordinal]
                + " for ordinal " + record.ordinal + " (observed " + record.deltaAngle + ")" + tag);
        // #50's 延迟散开: before the wait every parent points the same way and carries the same speed; the
        // angle only changes after tick 20. Both sides are stated, so a bullet that spread early or never
        // spread cannot pass by producing only one of them.
        if (!shotgrubMotion) { ShotgrubValidateGrossChildren(record, tag); ShotgrubValidateHits(tag); return; }
        ShotgrubSample before = ShotgrubAt(record, 20);
        // Bullet.DoTick runs the script task FIRST and increments Tick afterwards, and ShotgrubAfterTick
        // is a postfix on DoTick, so a sample at tick N already reflects the script state after the N-th
        // DoTick. Wait(20) returns on the 20th tick and Task.Tick then stores its remaining wait, so the
        // angle change lands on sample 21 and sample 20 must still show the unspread heading.
        bool sameHeadingBefore = true;
        int beforePairs = 0;
        foreach (ShotgrubBullet other in round.bullets)
        {
            if (other.branch != ShotgrubGrossBranch || ReferenceEquals(other, record)) continue;
            ShotgrubSample mine = ShotgrubAt(record, 20), theirs = ShotgrubAt(other, 20);
            if (mine == null || theirs == null) continue;
            if (Mathf.Abs(Mathf.DeltaAngle(mine.direction, theirs.direction)) > .01f) sameHeadingBefore = false;
            beforePairs++;
        }
        if (beforePairs == 0)
            ShotgrubUncovered("all five parents share one heading before the 20-tick wait" + tag,
                "no second parent had a sample at tick 20 to compare against");
        else
            ShotgrubCheck(sameHeadingBefore, "all five parents share one heading before the 20-tick wait" + tag);
        if (before == null)
            ShotgrubUncovered("the parent turns by its own deltaAngle after the 20-tick wait" + tag,
                "no sample at tick 20 was recorded");
        else if (!record.deltaAngleReadable)
            ShotgrubUncovered("the parent turns by its own deltaAngle after the 20-tick wait" + tag,
                "the parent's deltaAngle was not readable, so the turn could not be compared against it");
        else
        {
            ShotgrubSample after = ShotgrubAt(record, 21);
            if (after == null)
                ShotgrubUncovered("the parent turns by its own deltaAngle after the 20-tick wait" + tag,
                    "no sample at tick 21 was recorded");
            else
            {
                float turned = Mathf.DeltaAngle(before.direction, after.direction);
                ShotgrubCheck(Math.Abs(turned - record.deltaAngle) < .01f,
                    "the parent turned by exactly its own deltaAngle after the 20-tick wait (expected "
                    + record.deltaAngle + ", observed " + turned + ")" + tag);
                // The random speed jitter is Random.Range(-1f, 1f), so the observed change must stay
                // inside the original's own bound. This is a bound the original guarantees, never a
                // value it promises.
                float speedDelta = after.speed - before.speed;
                if (!ShotgrubFinite(speedDelta))
                    ShotgrubUncovered("the random speed jitter stays inside +/-1" + tag,
                        "the speed change across the 20-tick wait was not a finite measurement");
                else
                    ShotgrubCheck(Math.Abs(speedDelta) <= 1f + .01f,
                        "the random speed jitter stays inside the original's +/-1 (" + speedDelta + ")" + tag);
            }
        }
        ShotgrubValidateGrossChildren(record, tag);
        ShotgrubValidateHits(tag);
    }

    // The parent's own split. Everything here is read off the real Fire calls the original makes inside
    // OnBulletDestruction, so it is asserted in every measurement mode.
    private void ShotgrubValidateGrossChildren(ShotgrubBullet record, string tag)
    {
        List<ShotgrubBullet> children = record.children;
        // The ticket's 死亡六分裂: the split only happens when the game destroys the parent with
        // preventSpawningProjectiles false, which is a real collision end and not a script Vanish.
        if (record.nativeTermination != "HitTile" && record.nativeTermination != "HitRigidbody")
        {
            ShotgrubUncovered("the parent really produced six GrubBullets when the game destroyed it" + tag,
                "the parent ended by " + (record.nativeTermination ?? "an unrecorded native termination")
                + " (" + (record.termination ?? "no hook fired") + ") instead of a collision, so the split "
                + "was suppressed or never reached and cannot be attributed to the original's own path");
            return;
        }
        // #50 asks for the preventSpawningProjectiles flag's real result. It was read off the original's
        // own override, so a split produced with the flag set would be a real defect and is failed rather
        // than inferred from the children merely being present.
        if (record.preventSpawnsSeen < 0)
            ShotgrubUnobserved("objectExists",
                "the original's own OnBulletDestruction ran for the destroyed parent" + tag,
                "the parent ended by " + record.nativeTermination + " but the original's own override was "
                + "never entered, so the flag its split decision used was never observed");
        else
            ShotgrubCheck(record.preventSpawnsSeen == 0,
                "the original's split ran with preventSpawningProjectiles false (observed "
                + (record.preventSpawnsSeen == 1) + ")" + tag);
        ShotgrubCheck(children.Count == ShotgrubSplitLength,
            "the destroyed parent fired the original's own six GrubBullets (observed " + children.Count + ")" + tag);
        ShotgrubCheck(record.projectile != null && record.projectile.collidesWithPlayer,
            "the parent's real collision configuration is recorded beside its split" + tag);
        ShotgrubCheck(record.hitsTiles, "the parent really collided with the tile map, which is what ended it" + tag);
        for (int i = 0; i < children.Count; i++)
        {
            ShotgrubCheck(children[i].prefab != null && children[i].sprite != null && children[i].rendererEnabled,
                "child " + i + " real resource with an enabled renderer" + tag);
            ShotgrubCheck(children[i].damage > 0f && children[i].hitsPlayer, "child " + i + " normal damage/collision" + tag);
            ShotgrubCheck(Math.Abs(children[i].speed - 8f) < .01f,
                "child " + i + " was fired at the original's speed 8 (" + children[i].speed + ")" + tag);
            ShotgrubCheck(children[i].worldId != 0, "child " + i + " carries its own replicated world id" + tag);
            // The original shares ONE random base angle across the six and steps by exactly 60 degrees,
            // so consecutive children must differ by 60 modulo the full turn. Anchoring the first child
            // to child 0 would assume the loop order of a for loop the ticket does not promise, so the
            // spacing is asserted pairwise against the predecessor the Fire order really produced.
            if (i > 0)
            {
                float gap = Mathf.Abs(Mathf.DeltaAngle(children[i - 1].direction, children[i].direction));
                ShotgrubCheck(Math.Abs(gap - 60f) < .01f,
                    "child " + i + " is exactly 60 degrees from child " + (i - 1) + " (" + gap + ")" + tag);
            }
            ShotgrubCheck(children[i].parentTick == record.endTick || children[i].parentTick == record.endTick - 1,
                "child " + i + " was fired on the parent's destruction tick (" + children[i].parentTick
                + " vs end " + record.endTick + ")" + tag);
        }
        // The ticket's 独立ID: the six children are separate replicated entities, so they are pairwise
        // distinct and none of them reuses the parent's own id.
        bool distinct = children.Count > 0;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].worldId == 0 || children[i].worldId == record.worldId) distinct = false;
            for (int j = i + 1; j < children.Count; j++)
                if (children[i].worldId == children[j].worldId) distinct = false;
        }
        ShotgrubCheck(distinct, "child world ids are distinct from each other and from the parent" + tag);
    }

    // #51: the GrubBullet's own wiggle. The original drives its centre straight at Speed/60 and offsets
    // the rendered position laterally by SmoothStep(-.75,.75, PingPong(startVal + i/60*3, 1)); the
    // residual measured against that straight centre is therefore the original's own lateral offset, and
    // everything asserted below is a property of that offset the ticket itself states.
    private void ShotgrubValidateGrub(ShotgrubBullet record, string tag)
    {
        shotgrubGroup = "objectExists";
        ShotgrubCheck(record.prefab != null && record.sprite != null && record.width > 0f && record.height > 0f
            && record.rendererEnabled, "original resource with dimensions and an enabled renderer" + tag);
        ShotgrubCheck(record.damage > 0f && record.hitsPlayer, "normal damage and player collision" + tag);
        ShotgrubCheck(record.endTick >= 0, "native termination observed" + tag);
        ShotgrubCheck(record.worldId != 0, "native world id assigned" + tag);
        // The child must carry the bank key the game resolved for it, and the ticket warns the bank key is
        // not to be mistaken for the prefab name, so both are asserted as separate facts.
        ShotgrubCheck(record.bankKey != null && record.prefab != null, "bank key and prefab are both recorded" + tag);
        ShotgrubCheck(record.manualControlSeen,
            "the original's own GrubBullet.Top set ManualControl on the live bullet" + tag);
        ShotgrubCheck(record.suppressVfxSeen,
            "the original's own GrubBullet constructor suppressed VFX on the live bullet" + tag);
        // The wiggle assertions below need the per-tick samples, so they belong to the Motion
        // measurement. Nothing is checked here in a Performance run: a tautology would be a silent pass,
        // and the ticket's own condition is asserted only where it was really observed.
        if (!shotgrubMotion) { ShotgrubValidateHits(tag); return; }
        // The lateral offset is bounded by construction: the offset magnitude is SmoothStep(-.75,.75,...)
        // and SmoothStep is monotone inside [-.75,.75], so |lateral| <= .75 on every tick.
        float worst = 0f;
        int bounded = 0;
        bool nonFinite = false;
        foreach (ShotgrubSample sample in record.motion)
        {
            if (!sample.manualControl) continue;
            if (!ShotgrubFinite(sample.lateral)) { nonFinite = true; continue; }
            worst = Mathf.Max(worst, Mathf.Abs(sample.lateral));
            bounded++;
        }
        if (nonFinite)
            ShotgrubUnobserved("objectExists", "a finite lateral measurement" + tag,
                "at least one sample carried a non-finite lateral residual; nonFiniteMeasurements="
                + shotgrubNonFiniteMeasurements);
        if (bounded == 0)
        {
            ShotgrubUncovered("the lateral wiggle stays inside the original's +/-0.75" + tag,
                "the bullet produced no per-tick sample while ManualControl was set");
            ShotgrubUncovered("the lateral wiggle really moves and reverses" + tag,
                "the bullet produced no per-tick sample while ManualControl was set");
            ShotgrubUncovered("the bullet's own flight ends 360 ticks after it started" + tag,
                "the bullet produced no per-tick sample to anchor the flight on");
            ShotgrubValidateHits(tag);
            return;
        }
        ShotgrubCheck(worst <= .75f + .002f,
            "the lateral wiggle stays inside the original's +/-0.75 (worst |lateral| " + worst + ")" + tag);
        // The ticket's 横向摆动: the offset must really oscillate, not sit at one place. The original's
        // expression is SmoothStep(-.75, .75, PingPong(startVal + i/60*3, 1)) with
        // PingPong(x,1) = 1 - |Repeat(x,2) - 1| (decompiled/ShotgrubManAttack1.cs:52), so lateral(t) is
        // fixed once the bullet's one random startVal is chosen: the whole waveform is a ONE-PARAMETER
        // family and the parameter is recovered from the first observed sample alone (see
        // ShotgrubRecoverPhase; the sampled tick t is loop iteration i = t-1). The recovered phase is
        // then checked against every sample the flight really produced. The old read used a period-1
        // triangle (1 - |1 - 2*frac|), which is a different function from Unity's PingPong and failed a
        // correct flight; the driver's own self-check below proves the two are not interchangeable.
        //
        // This replaces a sign-change count that was wrong in principle: an envelope that oscillates four
        // times per period can legitimately reach only one turning point, and a child whose flight a real
        // collision cut short would have been failed for the original behaving correctly. The fit below
        // measures against the original's own equation instead, so its threshold is absolute.
        float phase = ShotgrubRecoverPhase(record);
        if (float.IsNaN(phase))
            ShotgrubUncovered("the lateral wiggle follows the original's own PingPong/SmoothStep waveform" + tag,
                "the first sampled lateral value did not invert to a real phase, so the waveform could not "
                + "be reconstructed from this bullet's own observations");
        else
        {
            float residual = ShotgrubWaveResidual(record, phase);
            if (!ShotgrubFinite(residual))
                ShotgrubUncovered("the lateral wiggle follows the original's own PingPong/SmoothStep waveform" + tag,
                    "the fit residual was not a finite measurement");
            else
            {
                record.waveformCovered = true;
                record.waveformPhase = phase;
                record.waveformResidual = residual;
                // The bound is absolute, not fitted: the model's own output spans [-.75,.75], so any
                // departure from the original's equation anywhere in the flight is a real defect.
                ShotgrubCheck(residual <= .02f,
                    "the lateral wiggle follows the original's own PingPong/SmoothStep waveform at every "
                    + "sample (worst residual " + residual + " over " + record.wiggleSamples + " samples)" + tag);
            }
        }
        // Whether the excursion reaches the extremes depends on where in the period the bullet's flight
        // happened to fall, which the random startVal decides. A flight too short to reach a turning point
        // is reported as uncovered rather than failed, and the samples counted here are the real ones.
        int needed = ShotgrubSamplesPerPeriod() + 1;
        // A flight cut short by a real collision is an observation, not a missing scenario: it is
        // recorded as "not covered" here and the motion verdict separately requires at least ONE flight
        // that did cover a whole period (the wrapper's coverage gate). A short flight is never read as
        // the original's excursion either way.
        if (record.wiggleSamples >= needed)
        {
            record.excursionCovered = true;
            record.excursionWorst = worst;
            ShotgrubCheck(worst >= .5f,
                "the lateral wiggle really reaches the original's excursion (best |lateral| " + worst
                + " of 0.75)" + tag);
        }
        // The ticket's 360tick/碰撞终止: the original's own Top waits out 360 ticks and then calls Vanish
        // itself; a real collision may end the flight earlier and is a legitimate end the ticket names
        // separately. The three endings are told apart by the hooks (bank DestroyBullet = the script's
        // own Vanish, native DestroyType = what the game reports) and are never inferred from a lifetime.
        string endClass = ShotgrubTerminationClass(record);
        if (endClass == "scriptVanish")
        {
            ShotgrubCheck(record.endTick - record.spawnTick >= 358,
                "the bullet's own flight ran the original's 360 ticks before it vanished ("
                + (record.endTick - record.spawnTick) + ")" + tag);
            ShotgrubCheck(record.endTick - record.spawnTick <= 362,
                "the bullet did not outlive the original's 360-tick Vanish ("
                + (record.endTick - record.spawnTick) + ")" + tag);
            // Guard the tick anchoring itself: if the clamp were measured from a shifted anchor the
            // numbers above would still look plausible, so both endpoints are stated explicitly.
            ShotgrubCheck(record.spawnTick >= 0 && record.endTick > record.spawnTick,
                "the lifetime was measured between the bullet's own spawn tick (" + record.spawnTick
                + ") and its own termination tick (" + record.endTick + ")" + tag);
        }
        else if (endClass == "collision")
        {
            // A real collision end is not a 360-tick lifetime and is not a missing observation: it is
            // stated with its own tick and class, and it is never folded into the lifetime above.
            ShotgrubCheck(record.endTick >= record.spawnTick,
                "the original's bullet ended by a real collision (" + record.nativeTermination
                + ") at tick " + record.endTick + ", a legitimate early end named separately" + tag);
        }
        else
        {
            // DieInAir without the script's own Vanish is an external destroy (room, pool, another
            // system). Its cause cannot be proven from this run, so it is named and the run reaches no
            // verdict instead of reading it as either the 360-tick Vanish or a collision.
            ShotgrubUncovered("the bullet's own flight ends 360 ticks after it started" + tag,
                "the bullet ended by " + (record.nativeTermination ?? "an unrecorded native termination")
                + " (" + (record.termination ?? "no hook fired") + ") neither through the original's own "
                + "Vanish nor through a real collision, so its end cannot be attributed");
        }
        ShotgrubValidateHits(tag);
    }

    // How many sampled ticks one full PingPong period takes. The original advances the phase by i/60*3
    // per tick, so the argument grows by 3/60 = .05 per tick and PingPong(x,1) repeats every 2/.05 = 40
    // ticks. It is derived from the source's own numbers rather than written as a literal.
    private static int ShotgrubSamplesPerPeriod()
    {
        return (int)Math.Round(2f / (3f / 60f));
    }

    // The original's own lateral waveform, evaluated at one of the bullet's own sampled ticks.
    //   offset(i) = SmoothStep(-.75, .75, PingPong(startVal + i/60*3, 1))   (decompiled/ShotgrubManAttack1.cs:52)
    // PingPong(x,1) = 1 - |Repeat(x,2) - 1| is a triangle of PERIOD 2 in its argument: Unity's
    // Mathf.PingPong repeats every length*2, so the earlier 1 - |1 - 2*frac(x)| (period 1) was a
    // different function, and a fit built on it could only ever score the original's own flight as a
    // departure. The sampled tick t is loop iteration i = t-1: the i-th body runs inside the same
    // DoTick that then increments Bullet.Tick (decompiled/Brave.BulletScript/Bullet.cs:253-272), so the
    // tick postfix observes Tick=1 for i=0. Only the observable lateral and the recovered phase go in;
    // nothing here is fitted to the samples it is later compared against.
    private static float ShotgrubWaveform(float phase, int tick)
    {
        float argument = phase + (float)(tick - 1) / 60f * 3f;
        float triangle = 1f - Mathf.Abs(Mathf.Repeat(argument, 2f) - 1f);
        float smooth = 3f * triangle * triangle - 2f * triangle * triangle * triangle;
        return -.75f + 1.5f * smooth;
    }

    // Recovers the bullet's own random startVal phase from its FIRST observed lateral value.
    // SmoothStep(-.75,.75,Pi) = -.75 + 1.5*(3Pi^2 - 2Pi^3) is strictly increasing in Pi on [0,1], so
    // v = (lateral + .75)/1.5 inverts uniquely to Pi = .5 - sin(asin(1 - 2v)/3) -- that is the triangle
    // wave's VALUE at the first sample, not a phase yet.
    // PingPong(x,1) = 1 - |Repeat(x,2) - 1| maps two argument residues to the same value, so the first
    // sample admits BOTH Repeat(arg,2) = Pi and Repeat(arg,2) = 2 - Pi (the falling branch). Each is
    // reduced back to a startVal in [0,1): the original's argument is startVal + (t-1)/60*3, so
    // startVal = Repeat(candidate - (t-1)/60*3, 1). Both candidates are kept and the fit below reports
    // the smaller residual, so a correct flight can never be failed by the branch choice.
    private static float ShotgrubRecoverPhase(ShotgrubBullet record)
    {
        ShotgrubSample first = null;
        foreach (ShotgrubSample sample in record.motion)
            if (sample.manualControl) { first = sample; break; }
        if (first == null) return float.NaN;
        float v = (first.lateral + .75f) / 1.5f;
        if (v < 0f || v > 1f) return float.NaN;
        float triangle = .5f - Mathf.Sin(Mathf.Asin(1f - 2f * v) / 3f);
        float advance = (float)(first.tick - 1) / 60f * 3f;
        record.phaseAlternate = Mathf.Repeat(2f - triangle - advance, 1f);
        return Mathf.Repeat(triangle - advance, 1f);
    }

    // The worst departure between the observed lateral series and the reconstructed waveform, over the
    // samples this bullet really produced. Returns the smaller of the two phase branches' residuals, so a
    // flight that started on the falling branch is measured on its own hypothesis.
    private static float ShotgrubWaveResidual(ShotgrubBullet record, float phase)
    {
        float best = float.NaN;
        for (int pass = 0; pass < 2; pass++)
        {
            float candidate = pass == 0 ? phase : record.phaseAlternate;
            float worst = 0f;
            int counted = 0;
            foreach (ShotgrubSample sample in record.motion)
            {
                if (!sample.manualControl) continue;
                if (float.IsNaN(sample.lateral) || float.IsInfinity(sample.lateral)) continue;
                worst = Mathf.Max(worst, Mathf.Abs(sample.lateral - ShotgrubWaveform(candidate, sample.tick)));
                counted++;
            }
            if (counted == 0) continue;
            if (float.IsNaN(best) || worst < best) best = worst;
        }
        return best;
    }

    // The three endings the ticket tells apart. A script Vanish, a real collision and an external
    // destroy are different facts; none is ever read as another.
    private static string ShotgrubTerminationClass(ShotgrubBullet record)
    {
        if (record.nativeTermination == "HitTile" || record.nativeTermination == "HitRigidbody") return "collision";
        if (record.nativeTermination == "DieInAir" && record.vanishSeen) return "scriptVanish";
        if (record.nativeTermination == "DieInAir") return "externalDestroy";
        return "unknown";
    }

    // The cross-peer damage/collision comparison both tickets really ask for, plus -- only where the
    // ticket asks for it -- the "this volley landed on a player" requirement. Neither #50 nor #51 states
    // a hit as an acceptance point, so the requirement below never fires for them; the comparison always
    // does, and neither peer's result is answered by the other's numbers.
    private void ShotgrubValidateHits(string tag)
    {
        bool hit = false;
        if (role == "A")
        {
            foreach (ShotgrubHit observed in shotgrubHits)
            {
                if (observed.count <= 0 || observed.peer != role) continue;
                if (observed.branch != ShotgrubBranch) continue;
                hit = true;
            }
        }
        else
        {
            foreach (ShotgrubHit observed in shotgrubHits)
            {
                if (observed.count <= 0 || observed.peer != role) continue;
                if (!ShotgrubHitIsReplica(observed)) continue;
                hit = true;
            }
        }
        // Uncovered, not failed: whether any of this volley's bullets reaches the player is a fact of
        // the real flight through the arena, and the harness must never fabricate a trajectory to force
        // it. It is raised ONLY for a ticket that makes a hit its own acceptance point; for #50/#51 the
        // absence of a hit is an ordinary outcome of the real volley and is not a gap in this evidence.
        if (!hit && ShotgrubHitIsTicketRequirement)
            ShotgrubUncovered("a real hit by this volley on a player" + tag,
                "no " + ShotgrubBranchName + " bullet of this volley applied damage to the player on peer " + role);
    }

    private bool ShotgrubHitIsReplica(ShotgrubHit hit)
    {
        if (hit == null || hit.worldId == 0) return false;
        foreach (Dictionary<string, object> row in shotgrubRemoteRows)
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

    private static ShotgrubSample ShotgrubAt(ShotgrubBullet record, int tick)
    {
        foreach (ShotgrubSample sample in record.motion) if (sample.tick == tick) return sample;
        return null;
    }

    // The per-tick motion rows are published, not dropped. The series is bounded and the bound and the
    // sampling interval are stated in the evidence rather than silently truncating the record.
    private const int ShotgrubMotionRowsPerBullet = 400;

    private List<Dictionary<string, object>> ShotgrubMotionRows(ShotgrubBullet record)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < record.motion.Count && i < ShotgrubMotionRowsPerBullet; i++)
        {
            ShotgrubSample sample = record.motion[i];
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "direction", sample.direction, "speed", sample.speed, "lateral", sample.lateral,
                "aimError", sample.aimError, "manualControl", sample.manualControl,
                "suppressVfx", sample.suppressVfx));
        }
        return rows;
    }

    private void WriteShotgrubEvidence()
    {
        // Evidence keeps a BOUNDED, evenly spaced sample of each replica's per-tick series and streams
        // the full series to its own TSV. Materialising every sample as a Dictionary<string, object> at
        // write time is exactly what produced run68's single-frame +3.49 GB allocation (16.3 s stall,
        // heap 3.95 GB on the client) — the shape must never come back.
        using (StreamWriter seriesWriter = new StreamWriter(Path.Combine(output, "shotgrub-remote-series.tsv")))
        {
            seriesWriter.WriteLine("id\tframe\tx\ty\tonScreen");
            foreach (Dictionary<string, object> row in shotgrubRemoteRows)
            {
                uint rowId = (uint)row["id"];
                List<ShotgrubRemoteSample> compact;
                if (!shotgrubRemoteSeries.TryGetValue(rowId, out compact) || compact.Count == 0) continue;
                row["seriesSamples"] = compact.Count;
                // The full series is the TSV; the JSON row must not carry it. Even the bounded 32-sample
                // copy (run70) cost a 4.4 s / +992 MB write frame when FullSerializer built the whole
                // document, so the row keeps only the count and the streamed TSV keeps the samples.
                row.Remove("positions");
                for (int i = 0; i < compact.Count; i++)
                    seriesWriter.WriteLine(rowId.ToString(CultureInfo.InvariantCulture) + "\t"
                        + compact[i].frame.ToString(CultureInfo.InvariantCulture) + "\t"
                        + compact[i].x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + compact[i].y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                        + (compact[i].onScreen ? "1" : "0"));
            }
        }
        List<Dictionary<string, object>> rounds = new List<Dictionary<string, object>>();
        foreach (ShotgrubRound round in shotgrubRounds)
        {
            List<Dictionary<string, object>> bullets = new List<Dictionary<string, object>>();
            foreach (ShotgrubBullet record in round.bullets)
            {
                bullets.Add(ShotgrubBulletRow(record));
                // #51's bullet is the child the parent's own split fired, and the per-tick wiggle
                // evidence belongs to THAT record, so it is published at the same per-bullet level as
                // its parent. The nested `children` row stays as the split's own identity row (16
                // fields, no motion); a wiggle read from it would be a read of a row that never
                // carries one. Nothing is dropped: the child's identity fields stay in both rows.
                foreach (ShotgrubBullet child in record.children) bullets.Add(ShotgrubBulletRow(child));
            }
            rounds.Add(ChancebulonObject("round", round.round, "seed", round.seed,
                "parentsDeployed", round.parentsDeployed,
                "parentCount", ShotgrubGrossCount(round), "childCount", ShotgrubChildCount(round),
                "bullets", bullets));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "shotgrub-frames.tsv")))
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
        string branch = ShotgrubBranch ?? "?";
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        foreach (uint id in shotgrubHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        // The gross parents' own ids are published separately from the grub children's, so the wrapper
        // can bind a hit to the exact ticket it belongs to even when both classes are in one world.
        List<uint> parentIds = new List<uint>(), childIds = new List<uint>();
        foreach (ShotgrubRound published in shotgrubRounds)
            foreach (ShotgrubBullet record in published.bullets)
            {
                if (record.branch == ShotgrubGrossBranch && record.worldId != 0 && !parentIds.Contains(record.worldId))
                    parentIds.Add(record.worldId);
                foreach (ShotgrubBullet child in record.children)
                    if (child.worldId != 0 && !childIds.Contains(child.worldId)) childIds.Add(child.worldId);
            }
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in shotgrubGroupOrder) groups.Add(group, ShotgrubGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", ShotgrubIssue(),
            "instanceId", projectileInstanceId,
            "projectileId", branch == ShotgrubGrubBranch ? "PRJ-ENEMY-SHOTGRUB-GRUB" : "PRJ-ENEMY-SHOTGRUB-GROSS",
            "role", role, "validated", shotgrubValidated, "passed", shotgrubPassed,
            "harnessFailed", shotgrubHarnessFailed, "harnessReason", shotgrubHarnessReason,
            "status", shotgrubHarnessFailed ? "FAIL_HARNESS" : shotgrubPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(ShotgrubManAttack1).FullName, "branch", branch,
            "targetType", ShotgrubTargetType == null ? null : ShotgrubTargetType.FullName,
            "measurement", shotgrubMotion ? "Motion" : "Performance",
            "actorEntry", shotgrubMatchedEntry, "bankMatches", shotgrubBankMatches,
            "bankScanned", shotgrubBankScanned, "bankSkippedNoHealthHaver", shotgrubBankNoHealth,
            "bankScan", shotgrubBankScan, "roundsRun", shotgrubRoundsRun, "rounds", rounds,
            // The four separately-answered conclusion groups and the observations that were missing.
            "conclusions", groups,
            "unobserved", shotgrubUnobserved.Count > 0, "unobservedCount", shotgrubUnobserved.Count,
            "unobservedItems", shotgrubUnobserved,
            // The ids the authority really published, and the client's per-id replica trajectory.
            "hostIds", hostIds, "hostParentIds", ShotgrubIdRows(parentIds), "hostChildIds", ShotgrubIdRows(childIds),
            "remoteProjectiles", shotgrubRemoteRows,
            "remoteReceived", shotgrubRemoteReceived,
            "remoteSampled", shotgrubRemoteSampled,
            "remoteOnScreenSamples", shotgrubRemoteOnScreen,
            "remoteMissingProjectileSamples", shotgrubRemoteMissingProjectile,
            "remoteMissingSpriteSamples", shotgrubRemoteMissingSprite,
            "remoteRendererDisabledSamples", shotgrubRemoteRendererDisabled,
            "remoteRowsDropped", shotgrubRemoteRowsDropped,
            "remoteIdCapDropped", shotgrubRemoteIdCapDroppedIds.Count,
            "remoteIdLimit", ShotgrubRemoteMaximumIds,
            "remoteSampleLimit", ShotgrubRemoteMaximumSamples,
            // What view the on-screen judgement used, and how much of the window had bullets.
            "windowFrames", shotgrubWindowFrames,
            "windowBulletFrames", shotgrubWindowBulletFrames,
            "windowPeakBullets", shotgrubWindowPeakBullets,
            // How much of the window really held more than one volley at once.
            "windowOverlapFrames", shotgrubWindowOverlapFrames,
            "windowPeakVolleys", shotgrubWindowPeakVolleys,
            "windowCoveredVolley", shotgrubVolleyCoveredWindow,
            "roomCameraCertificateRead", shotgrubSawRoomCameraCertificate,
            "cameraFixtureFrames", shotgrubCameraFixtureFrames,
            "cameraNativeFrames", shotgrubCameraNativeFrames,
            "nonFiniteMeasurements", shotgrubNonFiniteMeasurements,
            // The in-fire pictures, with the request-time metadata they were taken under.
            "inFireCaptures", shotgrubInFireCaptures,
            "inFireCaptureLandings", ShotgrubCaptureLandings(),
            "unbound", shotgrubUnbound, "duplicates", shotgrubDuplicates,
            "hitUnbound", shotgrubHitUnbound, "hits", ShotgrubHitRows(),
            // The other side of the damage comparison: every HandleDamage that latched on this peer but
            // whose ApplyDamage never produced a health drop. Published with the same world id the hits
            // carry, so the reader can join the two peers by id. It is an observation, not a verdict.
            "unappliedHits", ShotgrubUnappliedRows(),
            "hitLatched", shotgrubPendingHits.Count, "hitNotApplied", shotgrubHitNotApplied,
            "hitReentrantCalls", shotgrubHitReentrantCalls, "hitUnlatched", shotgrubHitUnlatched,
            "checks", shotgrubChecks,
            "uncovered", shotgrubUncovered, "uncoveredCount", shotgrubUncoveredItems.Count,
            "uncoveredItems", shotgrubUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", shotgrubObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original ShotgrubManAttack1 volley per recorded seed: the root script fires its own five GrossBullets and each GrossBullet's own OnBulletDestruction fires its six GrubBullets; the probe never constructs a bullet and never calls Fire itself. #50 owns the GrossBullet parents, #51 owns the GrubBullet children, and the split is only attributed to the original when the game really destroyed the parent with a collision. The uniform-motion centre the wiggle is measured against is the original's own expression (spawn position advanced by Direction and Speed/60 per tick), evaluated from the OBSERVED spawn state so it can never be refitted to the observed positions; the wiggle assertions are bounds the original guarantees (|offset| <= .75, the 60-degree split spacing, the 360-tick Vanish, the 20-tick delay) and the RANDOM parts (child phase, the +-1 speed jitter, the split's base angle) are published and measured, never compared against a fabricated value. rendererEnabled is Unity's Renderer.enabled component flag and is never presented as evidence that a bullet reached the screen; onScreenSamples is the separate, real viewport evidence, computed with camera.WorldToViewportPoint against the live main camera. The in-fire PNGs are the human-checkable artifact: their rows carry the request frame and say so. boundary candidate: this is the \"" + branch + "\" ticket only.");
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Shotgrub evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private static List<Dictionary<string, object>> ShotgrubIdRows(List<uint> ids)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (uint id in ids) rows.Add(ChancebulonObject("worldId", id));
        return rows;
    }

    private int ShotgrubCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in shotgrubInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private List<Dictionary<string, object>> ShotgrubHitRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (ShotgrubHit hit in shotgrubHits)
            rows.Add(ChancebulonObject("worldId", hit.worldId,
                "branch", hit.branch, "peer", hit.peer, "round", hit.round,
                "damage", hit.damage, "requestedDamage", hit.requestedDamage, "configuredDamage", hit.configuredDamage,
                "tick", hit.tick, "count", hit.count));
        return rows;
    }

    private List<Dictionary<string, object>> ShotgrubUnappliedRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (ShotgrubUnapplied unapplied in shotgrubUnappliedHits)
            rows.Add(ChancebulonObject("worldId", unapplied.worldId,
                "branch", unapplied.branch, "peer", unapplied.peer,
                "requestedDamage", unapplied.requestedDamage,
                "healthDeltaReadable", unapplied.healthDeltaReadable, "landed", unapplied.landed,
                "tick", unapplied.tick));
        return rows;
    }

    // One per-bullet row. Every per-tick observation either ticket asserts lives here, so a GrubBullet
    // child gets its own row at this level and is never answered by the lighter identity row nested
    // under its parent. The keys are the same for both classes; a GrossBullet simply never sets the
    // child-only fields and a GrubBullet never sets the gross-only ones.
    private Dictionary<string, object> ShotgrubBulletRow(ShotgrubBullet record)
    {
        return ChancebulonObject("ordinal", record.ordinal, "branch", record.branch, "bankKey", record.bankKey,
            "worldId", record.worldId, "direction", record.direction, "speed", record.speed,
            "prefab", record.prefab, "sprite", record.sprite, "spriteId", record.spriteId,
            "material", record.material,
            "components", record.components, "width", record.width, "height", record.height,
            // rendererEnabled is the component flag, onScreenSamples is the real viewport evidence,
            // and they are published as two different facts.
            "rendererEnabled", record.rendererEnabled, "damage", record.damage,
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
            "preventSpawnsSeen", record.preventSpawnsSeen,
            "samples", record.samples, "motionRows", ShotgrubMotionRows(record),
            "motionRowsBounded", record.motion.Count > ShotgrubMotionRowsPerBullet,
            "motionRowsTotal", record.motion.Count,
            "motionRowLimit", ShotgrubMotionRowsPerBullet,
            "deltaAngleReadable", record.deltaAngleReadable, "deltaAngle", record.deltaAngle,
            "manualControlSeen", record.manualControlSeen, "suppressVfxSeen", record.suppressVfxSeen,
            "wiggleSamples", record.wiggleSamples, "lateralFirst", record.lateralFirst,
            // The waveform fit's own result, and whether each sampled condition was observable at
            // all, so the wrapper asserts the measured number instead of re-deriving it.
            "waveformCovered", record.waveformCovered, "waveformPhase", record.waveformPhase,
            "waveformResidual", record.waveformResidual,
            "excursionCovered", record.excursionCovered, "excursionWorst", record.excursionWorst,
            "lateralLast", record.lateralLast,
            "children", ShotgrubChildRows(record));
    }

    // The split's own identity row: the six children a destroyed parent fired, in fire order. It stays
    // deliberately light (16 fields) and carries no motion; the child's per-tick wiggle is published by
    // ShotgrubBulletRow above, which is the row the child's own ticket is answered from.
    private static List<Dictionary<string, object>> ShotgrubChildRows(ShotgrubBullet record)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (ShotgrubBullet child in record.children)
            rows.Add(ChancebulonObject("ordinal", child.ordinal, "tick", child.spawnTick,
                "direction", child.direction, "speed", child.speed, "damage", child.damage,
                // `bankKey` is a separate fact from the prefab name (the ticket says so explicitly),
                // and `ShotgrubValidateGrub` asserts both are recorded -- so the row has to carry it.
                "bankKey", child.bankKey,
                "prefab", child.prefab, "sprite", child.sprite, "spriteId", child.spriteId,
                "rendererEnabled", child.rendererEnabled,
                "onScreenSamples", child.onScreenSamples, "screenSamples", child.screenSamples,
                "firstOnScreenTick", child.firstOnScreenTick, "lastOnScreenTick", child.lastOnScreenTick,
                "collidesWithPlayer", child.hitsPlayer, "worldId", child.worldId));
        return rows;
    }
}
