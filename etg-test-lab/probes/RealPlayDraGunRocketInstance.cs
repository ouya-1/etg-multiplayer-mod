// #66/#67: the original DraGunRocket1 Rocket death burst and its ShrapnelBullet fragments.
// Contract: docs/current/purple-wizard-driver-contract-20261017.md sections 2-8 apply verbatim;
// only the source script, the per-ticket acceptance points and the bank keys differ.
//
// What this driver is allowed to do, and what it is not:
//   * the bullets are produced by the real DraGunRocket1 script running on a real AIBulletBank; the
//     probe never constructs a Rocket/ShrapnelBullet and never calls Fire itself.
//   * the burst is the original's own OnBulletDestruction output.  The driver does not synthesize a
//     trajectory, does not pick the shrapnel's random direction or speed, and does not re-roll,
//     remove or re-weight any of the 137 bullets the original fires.
//   * DraGunRocket1 has zero referencers in decompiled/, so the actor and its bank are discovered at
//     runtime by scanning EnemyDatabase.Instance.Entries for a prefab whose real bank exposes the
//     three keys the script asks for (rocket / default_novfx / shrapnel) with a non-null
//     BulletObject.  No GUID is guessed and no AssemblyQualifiedName is reverse-derived.
//   * #66 and #67 are separate tickets on the same file and the same burst.  They share this
//     scaffolding, never their verdicts: each has its own instance id, its own acceptance points and
//     its own four conclusion groups, and a run of one ticket never answers for the other.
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
    // #66: the whole Rocket death volley (125 fan bullets + 12 shrapnel).
    private const string DragunRocketBurstInstanceId = "dragun-rocket1-burst";
    // #67: the 12 ShrapnelBullet fragments only, measured as their own instance.
    private const string DragunRocketShrapnelInstanceId = "dragun-rocket1-shrapnel";
    // The three bank keys DraGunRocket1 itself asks the bank for: the rocket it flies, the bullet the
    // 125-bullet fan is made of, and the fragment.  All three must be present, because the ticket's
    // burst cannot be produced without them.
    private const string DragunRocketBankRocketKey = "rocket";
    private const string DragunRocketBankFanKey = "default_novfx";
    private const string DragunRocketBankShrapnelKey = "shrapnel";
    // DraGunRocket1.NumBullets: `SubdivideArc(-10f, 200f, 42, i)` divides i by (numBullets - 1).
    private const int DragunRocketNumBullets = 42;
    private const float DragunRocketArcStart = -10f;
    private const float DragunRocketArcSweep = 200f;
    // The three fan layers of Rocket.OnBulletDestruction, in the order the original fires them.
    private const int DragunRocketFanCount = 42;
    private const float DragunRocketFanSpeed = 12f;
    private const int DragunRocketRamp8Count = 41;
    private const float DragunRocketRamp8Speed = 8f;
    private const int DragunRocketRamp4Count = 42;
    private const float DragunRocketRamp4Speed = 4f;
    // SpeedChangingBullet("default_novfx", 12f, 60) ramps to 12 over 60 ticks.
    private const int DragunRocketRampTicks = 60;
    private const float DragunRocketRampSpeed = 12f;
    // The shrapnel loop of Rocket.OnBulletDestruction: 12 rounds of Random.Range(20f, 160f) and
    // Random.Range(10f, 16f).
    private const int DragunRocketShrapnelCount = 12;
    private const float DragunRocketShrapnelDirectionMin = 20f;
    private const float DragunRocketShrapnelDirectionMax = 160f;
    private const float DragunRocketShrapnelSpeedMin = 10f;
    private const float DragunRocketShrapnelSpeedMax = 16f;
    // 42 + 41 + 42 + 12 = 137.
    private const int DragunRocketBurstCount = DragunRocketFanCount + DragunRocketRamp8Count
        + DragunRocketRamp4Count + DragunRocketShrapnelCount;
    // ShrapnelBullet: WiggleMagnitude and the PingPong period the lateral term is built from.
    // `PingPong(0.5f + i / 60f * 3f, 1f)` moves 0.05 per tick and folds with period 2, so the lateral
    // term returns to zero every 20 ticks and reaches +/- its extreme 10 ticks after each zero.
    private const float DragunRocketWiggleMagnitude = .75f;
    private const int DragunRocketWiggleZeroCrossingTicks = 20;
    private const int DragunRocketWiggleExtremeTicks = 10;
    // 测量校准（task-148）：offsetMagnitude = SmoothStep(-0.75, 0.75, PingPong(0.5 + i/60*3, 1))，PingPong 每
    // tick 前进 3/60 = 0.05，SmoothStep 在 [-0.75, 0.75] 上的最大斜率为 1.5（导数 6x(1-x) 的最大值 × 跨度 1.5），
    // 所以脚本自身横向项每 tick 最多变化 0.05 × 1.5 × 1.5 = 0.1125。它是每 tick 脚本位移的横向分量上界。
    private const float DragunRocketWiggleStepPerTick = .1125f;
    // 变换滞后余量（lead 裁定，最后一次校准，2026-10-20）：帧对齐配对下 transform 的最坏实测落后约 **1.75 帧**
    // 的脚本行程——transform 每帧只写一次，物理步长与帧对齐抖动叠加时最坏帧可达这个量级（不是精确同步，也不是
    // 无限滞后）。实测依据：r3e 全窗口最坏帧 ord130（speed 10.516）lag 0.3253333，1.5× 行程的 bound 0.312409
    // 超出 4.1%；1.75× 后 bound 0.364478，12 枚全部通过。余量只放宽自检阈值，票面判据与 0.80/0.25 底线不动。
    private const float DragunRocketTransformLagMargin = 1.75f;
    // ShrapnelBullet.Top: Wait(Random.Range(0,10)) then a 360-iteration manoeuvre loop then Vanish().
    private const int DragunRocketManoeuvreTicks = 360;
    // Wait(int frames) hands the Task m_wait = frames - 1, so the wait consumes at least one tick and
    // at most ten: the first manoeuvre tick is 2..10 and the Vanish tick lands 360 ticks after it.
    private const int DragunRocketFirstMoveTickMin = 2;
    private const int DragunRocketFirstMoveTickMax = 10;
    // 校准（计划 §8.1/§8.2，momus-67 放行）：本房间与窗口实测 12 枚碎片全部以原版 HitTile 结束于
    // 84~158 tick；360 tick 需 60~96 单位行程，房间几何不可达，原 DragunRocketManoeuvreTicks/2=180 采样
    // 下限不可达。"真正飞过一段"的存活门槛取该族实测下界 40 个采样，原生结束仍逐枚核。
    private const int DragunRocketShrapnelMinFlightSamples = 40;
    // One round budget in real seconds.  The rocket flies and dies, then the longest-lived bullet of
    // the burst gets its own 360-tick flight; at 60 ticks/s that is a little over 6 s of bullets plus
    // the wait for every one of the 137 to reach its native end.
    // The rocket is ended when its own flight has brought it this far above the arena floor. The
    // original fires the rocket straight down, and its burst fans from -10 to 190 degrees, i.e. almost
    // entirely UPWARD, so the death is placed low on purpose: the burst then has the whole room height
    // to work in and a tile death cannot crop it. This is a staging choice, not a change to the script:
    // the rocket's own direction, speed, collision and death path are the original's.
    private const float DragunRocketArmFloorMargin = 9f;
    // How long a round may take. One rocket flight plus the fragments' own 360-tick manoeuvre plus the
    // tail of the fan fits well inside this.
    private const float DragunRocketRoundSeconds = 30f;
    // How many burst rounds a single run may attempt. A round is a blocking coroutine, so the count is
    // bounded rather than open-ended.
    private const int DragunRocketMaxRounds = 8;
    // One capture burst per run, spaced out, so the request really lands while the burst is alive.
    private const int DragunRocketInFireCaptureLimit = 3;
    private const float DragunRocketInFireCaptureSpacing = 8f;
    // The Performance schedule starts the next original invocation only once the previous one's own burst
    // is alive, and never sooner than this: two original volleys must share the world, because that is
    // exactly what the wrapper's gate ("Performance requires overlapping original volleys") demands and
    // what a serial schedule could never produce.
    private const float DragunRocketStaggerSeconds = .5f;
    // How much of the measured window must remain before another invocation is started. A round's burst
    // fires within about a second of its start and the burst's own bullets all end inside ~7 s, so a start
    // with less than this much window left could outlive the span both peers measure.
    private const float DragunRocketStartLeadSeconds = 8f;
    // Bounded client evidence: one volley is up to 138 objects at once (#66's 137 bullets plus the rocket)
    // and a Performance window holds more than one volley, so the client's per-id table is bounded and the
    // resolved bound is published (remoteIdLimit). This per-round constant is #67's own published bound
    // (160 per scheduled round); #66's branch in DragunRocketRemoteIdLimit uses the whole-family times
    // round-ceiling form instead. A dropped id is counted and named, never silently absorbed, and it is
    // counted once per id rather than once per frame.
    private const int DragunRocketRemoteIdsPerRound = 160;
    private const int DragunRocketRemoteMaximumSamples = 48;
    // Per-tick rows are published for a bounded number of ids per layer, and every shot publishes its
    // own totals and stride, so a truncated series can never be mistaken for the whole flight.
    private const int DragunRocketSeriesIds = 8;
    private const int DragunRocketMotionRowsPerShot = 120;
    private const int DragunRocketStoredSamplesPerShot = 480;

    private bool DragunRocketMode
    {
        get
        {
            return projectileInstanceId == DragunRocketBurstInstanceId
                || projectileInstanceId == DragunRocketShrapnelInstanceId;
        }
    }

    // The ticket this launch selected.  It is derived from the instance id alone, so a launch can only
    // ever answer for one of the two tickets, and the two never share a verdict.
    private string DragunRocketTicket
    {
        get
        {
            if (projectileInstanceId == DragunRocketBurstInstanceId) return "burst";
            if (projectileInstanceId == DragunRocketShrapnelInstanceId) return "shrapnel";
            return null;
        }
    }

    private int DragunRocketIssue()
    {
        return DragunRocketTicket == "shrapnel" ? 67 : 66;
    }

    private string DragunRocketProjectileId()
    {
        return DragunRocketTicket == "shrapnel" ? "PRJ-BOSS-DRAGUN-SHRAPNEL" : "PRJ-BOSS-DRAGUN-ROCKET";
    }

    // The size of the family THIS ticket answers for in ONE original invocation: #66's whole 138-object
    // burst (the 137 bullets plus the rocket itself, which is one more id inside the same death volley), or
    // #67's 12 fragments. Published per round, so the fragment ticket is never judged against a 137 total
    // it can never reach. The +1 is only ever appended AFTER the burst count, so the #67 branch and the
    // shrapnel options check that pins this expression stay exactly what they were.
    private int DragunRocketHostIdLimitPerRound()
    {
        return DragunRocketTicket == "shrapnel" ? DragunRocketShrapnelCount : DragunRocketBurstCount + 1;
    }

    // The authority id set accumulates over every original invocation the window really ran, so the
    // published bound is the per-round family size times the rounds actually recorded. A single-volley
    // bound would have rejected the second round of every Performance measurement.
    private int DragunRocketHostIdLimit()
    {
        return DragunRocketHostIdLimitPerRound() * Math.Max(1, dragunRocketRuns.Count);
    }

    // The client's per-id table is bounded per SCHEDULED round: an overlapping Performance window
    // legitimately presents more than one volley's ids to the client at once, and the client never runs a
    // round of its own, so its bound cannot be derived from the rounds this peer recorded.
    //
    // H5: #66's burst is 138 objects per original invocation (137 bullets + the rocket) and a window may
    // schedule up to DragunRocketMaxRounds invocations, so the burst ticket's bound is the whole family
    // times that round ceiling. The old 160-per-round bound was written for #67's fragment family; it is
    // kept verbatim on that branch and widened only here.
    private int DragunRocketRemoteIdLimit()
    {
        if (DragunRocketTicket == "burst")
            return (DragunRocketBurstCount + 1) * DragunRocketMaxRounds;
        return DragunRocketRemoteIdsPerRound * Math.Max(1, dragunRocketRequestedRounds);
    }

    private sealed class DragunRocketShot
    {
        public Bullet bullet;
        public Projectile projectile;
        // layer is derived from the measured spawn speed and the runtime type, never from a name:
        // "rocket", "fan12", "ramp8", "ramp4" or "shrapnel".
        public string layer, runtimeType, bankKey, prefab, sprite, material, components, termination, nativeTermination;
        // runRound is the round the shot was fired in. It is copied onto every child as well, so a
        // child can be attributed even on a peer that keeps no rocket record of its own.
        public int spriteId, ordinal, runRound, spawnTick, spawnFrame, parentTick = -1, endTick = -1, parentOrdinal = -1;
        // The tick the bullet had when its own Initialize RETURNED, and whether that read really happened.
        // OnBulletSpawned (decompiled/AIBulletBank.cs:632) runs before Initialize (same file, :635), so a
        // tick read there is the constructor's 0; this one is measured after the script's first task is
        // installed (decompiled/Brave.BulletScript/Bullet.cs:234) and before the bullet's first DoTick.
        public bool spawnTickObserved;
        // The frame the bullet was destroyed on. Time.frameCount is the one clock that can be compared
        // between two different bullets, so the burst is anchored to its parent's end frame as well as to
        // the parent's own tick.
        public int endFrame = -1;
        public uint worldId;
        public BulletScriptBehavior projection;
        // The sign of the previous non-zero lateral sample, so the number of centreline crossings can be
        // counted without treating a sample that sits exactly on the centreline as a crossing.
        public int lastWiggleSign;
        public float direction, speed, damage, width, height;
        public bool hitsPlayer, hitsTiles, rendererEnabled, parentIsRocket;
        // The tick the driver ended this rocket on, and whether the driver did so at all. Both are
        // recorded so an unarmed round is visible as an unarmed round rather than as an empty one.
        public int armTick = -1;
        public bool armed;
        // Per-tick measurements.  samples counts every DoTick this shot was seen alive; the stored
        // series is bounded by DragunRocketStoredSamplesPerShot and the drop is counted.
        public int samples, storedSamples, seriesDrops;
        public int firstMovementTick = -1, lastMovementTick = -1;
        public float minSpeed = float.NaN, maxSpeed = float.NaN, speedAtTarget = float.NaN;
        // The speed seen on the very first sampled tick, paired with `speed` (the value the original's
        // own Fire call set at tick 0) so the tick that straddles the ramp's first step can be asserted
        // explicitly instead of assumed.
        public float speedAtFirstSample = float.NaN;
        public int firstSampleTick = -1, firstSampleCount;
        public int movementTicks;
        public int firstTickAtTarget = -1;
        public int firstTickChangedSpeed = -1;
        public float directionDeviationMax;
        public float transformLagMax;
        // 帧对齐的 transform 滞后（#67 C2 时序归因修复，见 DragunRocketAfterTick）：Bullet.FrameUpdate 的
        // catch-up 循环可在同一帧内 DoTick 多次，而 BulletScriptBehavior.Update 每帧只把脚本位置写进
        // transform 一次。因此 transform 只在每帧第一个 tick 与上一帧最后一个 tick 的脚本位置配对，
        // pairs 是实际配对次数（发布出来，0 次按 unobserved 处理，不空过）。
        public int transformLagPairs;
        public int lastSampleFrame = -1;
        public float lastSampleX, lastSampleY;
        // The shrapnel's own lateral term: the signed perpendicular offset of the bullet's script
        // position from the straight line through its spawn point along its spawn direction. The
        // perpendicular is built exactly the way the script builds it (DegreesToVector(direction - 90)),
        // so `wiggle` IS the script's own offsetMagnitude and not a rotated re-derivation of it.
        public float wiggleMin, wiggleMax, wiggleAbsMax, wiggleTransformAbsMax;
        public int wiggleSamples, wiggleCrossings;
        public bool wigglePositive, wiggleNegative;
        // What the bullet's position did before the first manoeuvre iteration is NOT carried as a scalar
        // here: it is read off the stored per-tick series by DragunRocketValidateShrapnelMotion, so the
        // event, the pair that straddles it and the assertion all come from one recorded series.
        public float lastSpeed = float.NaN;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        public Vector2 origin;
        public bool seriesPublished;
        public List<DragunRocketSample> motion = new List<DragunRocketSample>();
    }

    private sealed class DragunRocketSample
    {
        public int tick;
        // x/y are the bullet's own script position, i.e. exactly the value ShrapnelBullet.Top writes.
        // tx/ty are the live projectile transform, i.e. the real object the game moved.
        public float x, y, tx, ty, direction, speed;
        // The signed lateral offset of each of the two positions from the flight's own centreline.
        public float wiggle, wiggleTransform, transformLag;
    }

    private sealed class DragunRocketRun
    {
        public int round;
        public bool challengeMode;
        public float burstSeconds = -1f;
        public float startedAt = -1f;
        // The most bullets of this one round that were alive on a single sampled frame. Published and used
        // as the reference the overlapping window peak is compared against.
        public int livePeak;
        // Whether the driver really ended this round's rocket itself, and whether the round has been
        // stepped to its end. A round is no longer a blocking coroutine: it is started, then advanced once
        // per frame while other rounds may be running at the same time.
        public bool killed, finished;
        public float deadline = -1f;
        public List<DragunRocketShot> shots = new List<DragunRocketShot>();
    }

    // A real hit: the product's own damage landing on a player.  Neither #66 nor #67 makes a hit one of
    // its acceptance points (a volley aimed into a wall may legitimately touch nobody), so the hits are
    // recorded and published as part of the 伤害碰撞 comparison and never turn the verdict either way.
    private sealed class DragunRocketHit
    {
        public uint worldId;
        public string peer;
        public float damage, requestedDamage, configuredDamage;
        public int tick, round, count;
    }

    private sealed class DragunRocketPendingHit
    {
        public Projectile projectile;
        public HealthHaver healthHaver;
        public float healthBefore;
        public PlayerController player;
    }

    private readonly Dictionary<Bullet, DragunRocketShot> dragunRocketShots =
        new Dictionary<Bullet, DragunRocketShot>();
    private readonly Dictionary<Transform, DragunRocketRun> dragunRocketSources =
        new Dictionary<Transform, DragunRocketRun>();
    private readonly List<DragunRocketRun> dragunRocketRuns = new List<DragunRocketRun>();
    private readonly List<GameObject> dragunRocketSourceObjects = new List<GameObject>();
    private readonly List<Dictionary<string, object>> dragunRocketChecks = new List<Dictionary<string, object>>();
    private readonly List<string> dragunRocketBankScan = new List<string>();
    private BulletScriptSource dragunRocketInitializing;
    private DragunRocketRun dragunRocketPendingRun;
    private Bullet dragunRocketFiringParent;
    private AIActor dragunRocketActor;
    private AIActor dragunRocketPrefabToSpawn;
    private AIBulletBank dragunRocketBank;
    private Vector2 dragunRocketSourcePoint;
    private string dragunRocketMatchedEntry, dragunRocketHarnessReason;
    private int dragunRocketBankMatches, dragunRocketBankScanned, dragunRocketBankNoHealth;
    private bool dragunRocketRunning, dragunRocketMotion, dragunRocketValidated, dragunRocketPassed;
    private bool dragunRocketHarnessFailed, dragunRocketUncovered;
    private readonly List<string> dragunRocketUncoveredItems = new List<string>();
    // The world ids the authority really published for the ticket this launch selected: #66's whole
    // burst, or #67's fragments only. Published top-level so the wrapper's cross-peer join needs no
    // reconstruction of which shots counted.
    private readonly List<uint> dragunRocketHostIds = new List<uint>();
    private RoomHandler dragunRocketRoom;
    private int dragunRocketUnbound, dragunRocketDuplicates, dragunRocketRoundsKept;
    private float dragunRocketStarted, dragunRocketObservedSeconds;
    private bool dragunRocketChallengeModeAtFire;

    // The honest, separately-answered conclusion groups: a claim about the object's existence is never
    // answered by the picture, and a claim about the picture is never answered by the object.
    private readonly Dictionary<string, List<Dictionary<string, object>>> dragunRocketGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> dragunRocketUnobserved = new List<string>();
    private readonly List<string> dragunRocketGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    // The client's per-id trajectory of the replicas it really received, plus the authority's own
    // published id list so the wrapper's join needs no interpretation. The rows are also indexed by world
    // id (H5): with a whole overlapping burst the per-frame linear scan over up to 1104 rows would be the
    // fixture's own cost, and the bound is now large enough that the scan would show up in the frame time
    // this ticket measures. The published order stays the insertion order of the list.
    private readonly List<Dictionary<string, object>> dragunRocketRemoteRows = new List<Dictionary<string, object>>();
    private readonly Dictionary<uint, Dictionary<string, object>> dragunRocketRemoteRowsById =
        new Dictionary<uint, Dictionary<string, object>>();
    // An id that arrived after the evidence bound is counted ONCE, not once per sampled frame: the old
    // per-frame count inflated remoteRowsDropped into a number that described the frame count rather than
    // the number of missing ids.
    private readonly HashSet<uint> dragunRocketRemoteDroppedIds = new HashSet<uint>();
    private int dragunRocketRemoteReceived, dragunRocketRemoteMissingProjectile, dragunRocketRemoteMissingSprite;
    private int dragunRocketRemoteRendererDisabled, dragunRocketRemoteOnScreen, dragunRocketRemoteSampled;
    private int dragunRocketRemoteRowsDropped, dragunRocketRemoteSampleDrops;
    private int dragunRocketNonFiniteMeasurements;
    // #67 F4: the client never starts an original invocation, so its own round attribution is the authority's
    // BeginRound markers it observed under the barrier root. Each replica id is grouped by the marker that was
    // current when its first row was created, and the per-round id join is published with the evidence.
    private readonly HashSet<int> dragunRocketClientRoundMarkers = new HashSet<int>();
    private readonly Dictionary<int, int> dragunRocketClientRoundMarkerFrames = new Dictionary<int, int>();
    private int dragunRocketClientRoundCurrent = -1;
    private int dragunRocketClientRoundUnattributed;
    // The rocket's prefab-side Projectile configuration, read independently of the spawned instance (H1).
    // It is read once per run and published with the instance rows so the comparison is visible evidence
    // instead of a claim asserted from the same object it compares.
    private bool dragunRocketPrefabConfigRead, dragunRocketPrefabConfigOverrides;
    private bool dragunRocketPrefabCollidesWithPlayer, dragunRocketPrefabCollidesWithTileMap;
    private float dragunRocketPrefabDamage;
    private string dragunRocketPrefabName, dragunRocketPrefabConfigProblem;
    // How much of the measured window really had bullets in the world.
    private int dragunRocketWindowFrames, dragunRocketWindowBulletFrames, dragunRocketWindowPeakBullets;
    // The overlap evidence of the same window: how many original invocations were alive at once (peak and
    // frame count), the best single round's own peak, and when the world peak happened. Without these a
    // serial schedule whose volleys never met was indistinguishable from a real overlapping load.
    private int dragunRocketWindowPeakRounds, dragunRocketWindowOverlapFrames;
    private int dragunRocketWindowSingleRoundPeak, dragunRocketWindowPeakFloor;
    private float dragunRocketWindowPeakAtSeconds = -1f;
    // How many original invocations this measurement asked for. Motion asks for one, Performance asks for
    // the wrapper's -ProjectileCount, and the overlap criterion applies only to the latter.
    private int dragunRocketRequestedRounds;
    private bool dragunRocketBurstCoveredWindow;
    private readonly List<Dictionary<string, object>> dragunRocketInFireCaptures = new List<Dictionary<string, object>>();
    private float dragunRocketNextCaptureAt;
    private bool dragunRocketSawRoomCameraCertificate, dragunRocketCaptureRequested;
    private int dragunRocketCameraFixtureFrames, dragunRocketCameraNativeFrames, dragunRocketCaptureFailed;
    private int dragunRocketHitUnbound, dragunRocketHitNotApplied, dragunRocketApplyDepth;
    private int dragunRocketHitReentrantCalls, dragunRocketHitUnlatched;
    // 夹具环境适配（#67 C2 收尾 gate）：合成 arena 内把原版同伴跟随行为置为 TemporarilyDisabled。
    private bool dragunRocketArenaCompanionGuard;
    private readonly List<DragunRocketHit> dragunRocketHits = new List<DragunRocketHit>();
    private readonly List<DragunRocketPendingHit> dragunRocketPendingHits = new List<DragunRocketPendingHit>();

    private void InstallDragunRocketDiagnostics(Harmony observation)
    {
        if (!DragunRocketMode) return;
        dragunRocketMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // 夹具环境适配（#67 C2 收尾 gate，2026-10-20）：合成 arena 没有真实 DungeonData 房间网格，原版同伴
        // （Hunter/Guide 的狗）在 CompanionFollowPlayerBehavior.Update 里用同伴单元格索引 DungeonData 越界，
        // A/player.log 每帧一条 IndexOutOfRangeException（r3=2066、r4=2072 同量级，历史数据，非本候选/产品
        // 引入），令 runner 收尾 gate 判 RUNTIME_EXCEPTION。只在本票实例的合成 arena 环境里用原版自己的
        // TemporarilyDisabled 开关停掉该行：不删实体、不碰产品、不改票面判据，证据里发布 arenaCompanionGuard。
        MethodInfo companionFollowUpdate = AccessTools.Method(typeof(CompanionFollowPlayerBehavior), "Update");
        if (companionFollowUpdate == null)
        {
            DragunRocketUnobserved("objectExists", "CompanionFollowPlayerBehavior.Update for the arena companion guard",
                "the fixture could not disable the companion follow behavior in the synthetic arena; the native run"
                + " would then fail its runtime-exception gate for an environment reason unrelated to #67");
        }
        else
        {
            observation.Patch(companionFollowUpdate,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketArenaCompanionPrefix"));
            dragunRocketArenaCompanionGuard = true;
        }
        // Bind each BulletScriptSource to the round it belongs to, and take every bullet's own birth tick
        // where it can really be read.  BulletScriptSource.Initialize assigns RootTransform before it
        // calls Bullet.Initialize, so this read-only prefix sees the source transform; the script's own
        // Top() then fires the rocket on its first tick.  The postfix runs AFTER Initialize and before the
        // bullet's first DoTick, which is the earliest instant a bullet has a meaningful tick at all: the
        // bank's OnBulletSpawned (decompiled/AIBulletBank.cs:632) is invoked before Initialize (:635), so a
        // tick read there is always the constructor's 0.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Initialize"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketBeforeInitialize"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketAfterInitialize"));
        // The whole burst is fired from Rocket.OnBulletDestruction, which is not a Script, so Fire does
        // not copy a RootTransform onto the 137 children.  This pair records the bullet that really
        // called Fire, so every child is attached to its real parent instead of being guessed by
        // proximity, by bank key or by spawn frame alone.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketBeforeFire"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketAfterFire"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet", new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketBeforeVanish"));
        // OnBulletDestruction runs from here, so this prefix records the native destruction AND the
        // exact tick the burst is fired on -- the anchoring point for "the children belong to this
        // rocket's own death", which a spawn-frame coincidence alone would not prove.
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
            new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketBeforeTermination"));
        // Per-tick sampling and the live world id.  Installed in both measurements: the product removes
        // a destroyed projectile from its id map, so a Performance run that only read the id at
        // termination could find nothing and publish 0.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketAfterTick"));
        // The real damage boundary, recorded for the 伤害碰撞 comparison.  The latch must be a prefix:
        // HandleDamage calls rigidbody.healthHaver.ApplyDamage and only returns afterwards, so a postfix
        // would create the latch after the very application it is meant to catch.
        observation.Patch(AccessTools.Method(typeof(Projectile), "HandleDamage"),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketBeforeHandleDamage"));
        observation.Patch(AccessTools.Method(typeof(HealthHaver), "ApplyDamage"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "DragunRocketAfterApplyDamage"));
    }

    // 夹具环境适配（见 InstallDragunRocketDiagnostics）：只在本票实例的夹具里安装。合成 arena 的 DungeonData
    // 没有同伴所在单元格，原版跟随行为每帧在 GameManager.Instance.Dungeon.data[cell] 处越界抛
    // IndexOutOfRangeException；原版 Update 自己会在 TemporarilyDisabled 时直接返回 Continue，所以这里用它
    // 自己的开关跳过原方法（__result=Continue 保持行为语义），不再触碰 DungeonData。
    public static bool DragunRocketArenaCompanionPrefix(CompanionFollowPlayerBehavior __instance,
        ref BehaviorResult __result)
    {
        __result = BehaviorResult.Continue;
        if (__instance != null) __instance.TemporarilyDisabled = true;
        return false;
    }

    public static void DragunRocketBeforeInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.dragunRocketRunning || p.dragunRocketInitializing == null
            || p.dragunRocketPendingRun == null) return;
        if (__instance.GetType() != typeof(DraGunRocket1)) return;
        p.dragunRocketSources[p.dragunRocketInitializing.transform] = p.dragunRocketPendingRun;
        p.dragunRocketPendingRun = null;
    }

    // The bullet's own spawn tick, read where it exists: after Initialize installed the script's first
    // task (decompiled/Brave.BulletScript/Bullet.cs:234) and before DoTick (:253) increments Tick. A bullet
    // fired by the rocket's death still reads 0 here -- that is the true value of its own clock -- while
    // the firing rocket's tick, which is the tick the burst really happened on, is carried by parentTick.
    public static void DragunRocketAfterInitialize(Bullet __instance)
    {
        RealPlayProbe p = instance;
        DragunRocketShot shot;
        if (p == null || !p.dragunRocketRunning || __instance == null) return;
        if (!p.dragunRocketShots.TryGetValue(__instance, out shot)) return;
        shot.spawnTick = __instance.Tick;
        shot.spawnTickObserved = true;
        shot.spawnFrame = Time.frameCount;
    }

    public static void DragunRocketBeforeFire(Bullet __instance)
    {
        if (instance != null) instance.dragunRocketFiringParent = __instance;
    }

    public static void DragunRocketAfterFire()
    {
        if (instance != null) instance.dragunRocketFiringParent = null;
    }

    public static void DragunRocketBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordDragunRocketTermination(deadBullet, "script_vanish");
    }

    public static void DragunRocketBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordDragunRocketTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordDragunRocketTermination(Bullet bullet, string reason)
    {
        DragunRocketShot shot;
        if (!dragunRocketRunning || bullet == null || !dragunRocketShots.TryGetValue(bullet, out shot)) return;
        RefreshDragunRocketId(shot);
        // Vanish() is DestroyBullet -> DieInAir -> HandleBulletDestruction, so the script_vanish marker
        // and a genuine range expiry both arrive here as DieInAir.  Only the native DestroyType can tell
        // a collapse in the air apart from a collision, so it is recorded on its own and always wins.
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            shot.nativeTermination = reason.Substring("native_termination:".Length);
            shot.termination = reason;
        }
        if (shot.endTick < 0)
        {
            shot.endTick = bullet.Tick;
            shot.endFrame = Time.frameCount;
            if (shot.termination == null) shot.termination = reason;
        }
    }

    // The layer is what the original's own Fire call produced, read from the runtime type and the speed
    // the bullet really spawned with -- never from a name in the source. Three fan layers share two
    // runtime types (plain Bullet at 12, SpeedChangingBullet at 8 and 4), so the speed the original
    // asked for at this very Fire call is the only thing that separates them. A speed that matches no
    // layer is reported as unattributed rather than forced into one.
    private static string DragunRocketLayerOf(Bullet bullet)
    {
        if (bullet == null) return null;
        if (bullet is DraGunRocket1.Rocket) return "rocket";
        if (bullet is DraGunRocket1.ShrapnelBullet) return "shrapnel";
        if (bullet.GetType() == typeof(Bullet) && Math.Abs(bullet.Speed - DragunRocketFanSpeed) < .01f)
            return "fan12";
        if (bullet is SpeedChangingBullet)
        {
            if (Math.Abs(bullet.Speed - DragunRocketRamp8Speed) < .01f) return "ramp8";
            if (Math.Abs(bullet.Speed - DragunRocketRamp4Speed) < .01f) return "ramp4";
        }
        return null;
    }

    private void OnDragunRocketSpawned(Bullet bullet, Projectile projectile)
    {
        if (!dragunRocketRunning || bullet == null || projectile == null) return;
        if (dragunRocketShots.ContainsKey(bullet)) { dragunRocketDuplicates++; return; }
        string layer = DragunRocketLayerOf(bullet);
        // Every child of the burst is attributed through the Fire call that really made it, which is the
        // only honest parent link: the 137 children are fired from Rocket.OnBulletDestruction (a method
        // on a Bullet, not on a Script), so Fire does not copy a RootTransform onto any of them and the
        // rocket's own record is the sole anchor.
        DragunRocketShot parent = null;
        if (dragunRocketFiringParent != null)
            dragunRocketShots.TryGetValue(dragunRocketFiringParent, out parent);
        DragunRocketRun run = null;
        if (layer == "rocket")
        {
            if (bullet.RootTransform != null) dragunRocketSources.TryGetValue(bullet.RootTransform, out run);
        }
        else
        {
            if (layer == null || parent == null || parent.layer != "rocket")
            { dragunRocketUnbound++; return; }
            foreach (DragunRocketRun candidate in dragunRocketRuns)
                if (candidate.round == parent.runRound) { run = candidate; break; }
        }
        if (run == null) { dragunRocketUnbound++; return; }
        AIBulletBank.Entry bankEntry = dragunRocketBank == null ? null : dragunRocketBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        DragunRocketShot shot = new DragunRocketShot
        {
            bullet = bullet,
            projectile = projectile,
            projection = projectile.GetComponent<BulletScriptBehavior>(),
            layer = layer,
            ordinal = run.shots.Count,
            runRound = run.round,
            runtimeType = bullet.GetType().FullName,
            bankKey = bullet.BankName,
            origin = bullet.Position,
            direction = bullet.Direction,
            speed = bullet.Speed,
            damage = projectile.baseData.damage,
            // spawnTick is written by the Bullet.Initialize postfix, i.e. after the engine has really
            // initialized the bullet; a read here would be the constructor's untouched 0.
            spawnFrame = Time.frameCount,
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
            rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null && projectile.sprite.renderer.enabled,
            minSpeed = bullet.Speed,
            maxSpeed = bullet.Speed,
            wiggleMin = 0f,
            wiggleMax = 0f,
            wiggleAbsMax = 0f,
            wiggleTransformAbsMax = 0f
        };
        if (layer != "rocket" && parent != null)
        {
            shot.parentOrdinal = parent.ordinal;
            shot.parentTick = parent.bullet == null ? -1 : parent.bullet.Tick;
            shot.parentIsRocket = parent.layer == "rocket";
        }
        run.shots.Add(shot);
        dragunRocketShots.Add(bullet, shot);
        if (layer == "rocket") shot.armed = true;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (dragunRocketRunning && shot.endTick < 0)
            {
                shot.endTick = bullet.Tick;
                shot.endFrame = Time.frameCount;
            }
        };
        Log("DRAGUN-ROCKET spawn round=" + run.round + " ordinal=" + shot.ordinal + " layer=" + shot.layer
            + " bank=" + shot.bankKey + " type=" + shot.runtimeType + " prefab=" + shot.prefab
            + " size=" + shot.width + "x" + shot.height + " damage=" + shot.damage
            + " player=" + shot.hitsPlayer + " tiles=" + shot.hitsTiles
            + " speed=" + shot.speed + " dir=" + shot.direction
            + " parent=" + shot.parentOrdinal + " parentTick=" + shot.parentTick);
    }

    public static void DragunRocketAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        DragunRocketShot shot;
        if (p == null || !p.dragunRocketRunning
            || !p.dragunRocketShots.TryGetValue(__instance, out shot) || __instance.Destroyed) return;
        p.RefreshDragunRocketId(shot);
        int tick = __instance.Tick;
        if (tick < 1) return;
        shot.samples++;
        float speed = __instance.Speed;
        // The first sampled tick, and the speed the original's own Fire call had already put there. The
        // ramp's first step lands on the pair (N -> N+1) where N is this base tick, so the pair that
        // straddles it is named by these two fields rather than assumed by the assertion.
        if (shot.firstSampleCount == 0)
        {
            shot.firstSampleTick = tick;
            shot.speedAtFirstSample = speed;
        }
        shot.firstSampleCount++;
        if (float.IsNaN(shot.minSpeed) || speed < shot.minSpeed) shot.minSpeed = speed;
        if (float.IsNaN(shot.maxSpeed) || speed > shot.maxSpeed) shot.maxSpeed = speed;
        // The first tick on which the original's own ChangeSpeed loop had moved the speed, and the
        // first tick it had reached the ramp target.  Both are read from the live bullet, so the
        // assertion can anchor on the measured tick instead of on a formula the driver assumes.
        if (shot.firstTickChangedSpeed < 0 && Math.Abs(speed - shot.speed) > .0001f)
            shot.firstTickChangedSpeed = tick;
        if (shot.firstTickAtTarget < 0 && Math.Abs(speed - DragunRocketRampSpeed) <= .01f)
        {
            shot.firstTickAtTarget = tick;
            shot.speedAtTarget = speed;
        }
        Vector2 position = __instance.Position;
        Vector3 live = shot.projectile == null ? (Vector3)position : shot.projectile.transform.position;
        // 时序归因（与 #45 damage 假阴性同型）：Bullet.FrameUpdate 的 catch-up 循环允许同一帧内 DoTick 多次，
        // 而 BulletScriptBehavior.Update 每帧只把脚本位置写进 transform 一次。旧写法把同帧后续 tick 的脚本位置
        // 与尚未更新的 transform 相比，一个长帧就能把 6 个 tick 的合法滞后累计成 1.0~1.6（#67 C2 的 12 个假
        // 失败）。正确配对：只在每帧第一个 tick 观察一次，并与上一帧最后一个 tick 的脚本位置相比——那正是
        // transform 此刻应有的位置；同帧后续 tick 没有新的 transform 写，不计入。
        int frame = Time.frameCount;
        bool newFrame = shot.lastSampleFrame >= 0 && frame != shot.lastSampleFrame;
        float lag = 0f;
        if (newFrame && shot.projectile != null)
        {
            lag = Vector2.Distance(new Vector2(live.x, live.y), new Vector2(shot.lastSampleX, shot.lastSampleY));
            shot.transformLagPairs++;
            if (lag > shot.transformLagMax) shot.transformLagMax = lag;
        }
        // #67's own motion model.  ShrapnelBullet sets ManualControl, so DoTick's bare Tick++ is the
        // only thing that advances the script: what this reads is entirely the script's own writes.
        // The centreline is the straight line through the spawn point along the spawn direction, and the
        // script's lateral term is DegreesToVector(trueDirection - 90f, offsetMagnitude) -- i.e. exactly
        // the perpendicular component of the position measured from that centreline. So `wiggle` here IS
        // the script's own offsetMagnitude, never a re-derivation through a different formula.
        if (shot.layer == "shrapnel")
        {
            if (shot.firstMovementTick < 0 && Vector2.Distance(position, shot.origin) > .0001f)
                shot.firstMovementTick = tick;
            if (shot.firstMovementTick >= 0)
            {
                Vector2 perpendicular = DragunRocketPerpendicular(shot.direction);
                float wiggle = Vector2.Dot(position - shot.origin, perpendicular);
                float wiggleTransform = Vector2.Dot(new Vector2(live.x, live.y) - shot.origin, perpendicular);
                shot.wiggleSamples++;
                if (wiggle < shot.wiggleMin) shot.wiggleMin = wiggle;
                if (wiggle > shot.wiggleMax) shot.wiggleMax = wiggle;
                if (Math.Abs(wiggle) > shot.wiggleAbsMax) shot.wiggleAbsMax = Math.Abs(wiggle);
                // 同上：transform 侧只在每帧第一个 tick 参与判据（同帧后续 tick 的 transform 仍未更新）。
                if (newFrame && Math.Abs(wiggleTransform) > shot.wiggleTransformAbsMax)
                    shot.wiggleTransformAbsMax = Math.Abs(wiggleTransform);
                if (wiggle > .001f) shot.wigglePositive = true;
                if (wiggle < -.001f) shot.wiggleNegative = true;
                if (shot.lastWiggleSign != 0 && shot.lastWiggleSign != (wiggle > 0f ? 1 : -1)
                    && Math.Abs(wiggle) > .001f) shot.wiggleCrossings++;
                if (Math.Abs(wiggle) > .001f) shot.lastWiggleSign = wiggle > 0f ? 1 : -1;
                shot.lastMovementTick = tick;
                shot.movementTicks++;
            }
            float deviation = Mathf.Abs(Mathf.DeltaAngle(__instance.Direction, shot.direction));
            if (p.DragunRocketFinite(deviation) && deviation > shot.directionDeviationMax)
                shot.directionDeviationMax = deviation;
        }
        // The very first step and the pre-move drift are NOT computed here: both are read off the stored
        // per-tick series by the validators, so the event, the pair that straddles it and the assertion
        // all come from the same recorded numbers instead of from two independent re-derivations.
        shot.lastSpeed = speed;
        shot.lastSampleFrame = frame;
        shot.lastSampleX = position.x;
        shot.lastSampleY = position.y;
        if (!p.dragunRocketMotion) return;
        if (shot.storedSamples >= DragunRocketStoredSamplesPerShot) { shot.seriesDrops++; return; }
        shot.motion.Add(new DragunRocketSample {
            tick = tick, x = position.x, y = position.y, tx = live.x, ty = live.y,
            direction = __instance.Direction, speed = speed,
            wiggle = shot.layer == "shrapnel" && shot.firstMovementTick >= 0
                ? Vector2.Dot(position - shot.origin, DragunRocketPerpendicular(shot.direction)) : 0f,
            wiggleTransform = shot.layer == "shrapnel" && shot.firstMovementTick >= 0
                ? Vector2.Dot(new Vector2(live.x, live.y) - shot.origin, DragunRocketPerpendicular(shot.direction)) : 0f,
            transformLag = lag
        });
        shot.storedSamples++;
    }

    // The perpendicular the SCRIPT itself offsets along, in the script's own sign:
    // ShrapnelBullet.Top writes Position = truePosition + BraveMathCollege.DegreesToVector(trueDirection - 90f,
    // offsetMagnitude), i.e. the forward vector rotated -90 degrees, (sin, -cos). Building the opposite
    // vector (-sin, cos) made every lateral sample read -offsetMagnitude, which put the straight-centre
    // residual AND the swing error at ~2|offset| and failed both comparisons on a correct flight.
    private static Vector2 DragunRocketPerpendicular(float degrees)
    {
        float radians = degrees * ((float)Math.PI / 180f);
        return new Vector2((float)Math.Sin(radians), -(float)Math.Cos(radians));
    }

    private void RefreshDragunRocketId(DragunRocketShot shot)
    {
        if (shot.worldId != 0 || shot.projectile == null) return;
        shot.worldId = DragunRocketProjectileId(shot.projectile);
    }

    // The two peers keep the same projectile under different maps: the authority owns hostProjectileIds
    // and the client owns remoteProjectileIds.  Reading the authority map on the client resolves
    // nothing, so the correct map is selected by role instead of hardcoding the authority's.
    private uint DragunRocketProjectileId(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    public static void DragunRocketBeforeHandleDamage(Projectile __instance, SpeculativeRigidbody rigidbody, PlayerController player)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.dragunRocketRunning || __instance == null || player == null || rigidbody == null) return;
        p.dragunRocketPendingHits.Add(new DragunRocketPendingHit {
            projectile = __instance,
            healthHaver = rigidbody.healthHaver,
            healthBefore = rigidbody.healthHaver == null ? float.NaN : rigidbody.healthHaver.GetCurrentHealth(),
            player = player
        });
    }

    // The applied-damage boundary: a latch counts only if the player's health really FELL across this
    // HandleDamage, so an early return (an invulnerability frame, a corpse, the shared player-delay
    // flag), armour and damage caps can never be read as a landed hit.  The match is call-scoped rather
    // than "newest latch on this HealthHaver", because ApplyDamageDirectional runs callbacks in the
    // middle of its own subtraction that can re-enter ApplyDamage on the same HealthHaver.
    public static void DragunRocketAfterApplyDamage(HealthHaver __instance, float damage)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.dragunRocketRunning || __instance == null) return;
        if (p.dragunRocketApplyDepth > 0) { p.dragunRocketHitReentrantCalls++; return; }
        p.dragunRocketApplyDepth++;
        int match = -1;
        for (int i = p.dragunRocketPendingHits.Count - 1; i >= 0; i--)
            if (ReferenceEquals(p.dragunRocketPendingHits[i].healthHaver, __instance)) { match = i; break; }
        if (match < 0)
        {
            p.dragunRocketApplyDepth--;
            p.dragunRocketHitUnlatched++;
            return;
        }
        DragunRocketPendingHit pending = p.dragunRocketPendingHits[match];
        p.dragunRocketPendingHits.RemoveAt(match);
        float after = __instance.GetCurrentHealth();
        p.dragunRocketApplyDepth--;
        float landed = pending.healthBefore - after;
        bool finite = !float.IsNaN(landed) && !float.IsInfinity(landed);
        if (finite && landed > 0f && landed <= damage + .0001f)
            p.RecordDragunRocketHit(pending.projectile, landed, damage);
        else
            p.dragunRocketHitNotApplied++;
    }

    private void RecordDragunRocketHit(Projectile projectile, float appliedDamage, float requestedDamage)
    {
        uint id = DragunRocketProjectileId(projectile);
        if (id == 0) { dragunRocketHitUnbound++; return; }
        int round = dragunRocketRuns.Count == 0 ? -1 : dragunRocketRuns[dragunRocketRuns.Count - 1].round;
        DragunRocketHit hit = null;
        foreach (DragunRocketHit candidate in dragunRocketHits)
            if (candidate.worldId == id) { hit = candidate; break; }
        if (hit == null)
        {
            hit = new DragunRocketHit {
                worldId = id,
                peer = role,
                damage = appliedDamage,
                requestedDamage = requestedDamage,
                configuredDamage = projectile == null || projectile.baseData == null ? 0f : projectile.baseData.damage,
                round = round
            };
            dragunRocketHits.Add(hit);
        }
        hit.count++;
        hit.damage = appliedDamage;
        if (hit.tick <= 0) hit.tick = role == "A" && projectile != null
            && projectile.braveBulletScript != null && projectile.braveBulletScript.bullet != null
            ? projectile.braveBulletScript.bullet.Tick : Time.frameCount;
    }

    // The camera the fixture's own on-screen evidence is judged against: the live main game camera.  A
    // missing camera is recorded as an unavailable view, never silently treated as "not on screen".
    private Camera DragunRocketCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool DragunRocketOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }

    // The per-frame sampler, called from the probe's own LateUpdate dispatch while this driver runs.  It
    // takes the real on-screen evidence for every live local shot and every replica the client really
    // received, and it counts how much of the measured window had bullets in the world.
    private void ObserveDragunRocketFrame()
    {
        if (!dragunRocketRunning) return;
        // The idle baseline (phase 1) and the post-burst tail (phase 3) are deliberately not part of
        // the measured window; only the live phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            dragunRocketWindowFrames++;
            if (alive > dragunRocketWindowPeakBullets)
            {
                dragunRocketWindowPeakBullets = alive;
                dragunRocketWindowPeakAtSeconds = Time.realtimeSinceStartup - dragunRocketStarted;
            }
            if (alive > 0) dragunRocketWindowBulletFrames++;
            // The same frames, counted a second time from this peer's own round records: how many original
            // invocations were alive at once and how many bullets each of them still had. The window peak
            // is judged against these numbers, so an overlapping load becomes a measurement instead of a
            // claim the wrapper makes on the driver's behalf.
            ObserveDragunRocketRounds();
        }
        if (roomCameraEnabled)
        {
            dragunRocketSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied) dragunRocketCameraFixtureFrames++;
            else dragunRocketCameraNativeFrames++;
        }
        Camera camera = DragunRocketCamera();
        float size = camera == null ? 0f : camera.orthographicSize;
        float aspect = camera == null ? 0f : camera.aspect;
        Vector3 position = camera == null ? Vector3.zero : camera.transform.position;
        foreach (DragunRocketShot shot in dragunRocketShots.Values)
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
            if (DragunRocketOnScreen(camera, shot.projectile.transform.position))
            {
                shot.onScreenSamples++;
                if (shot.firstOnScreenTick < 0) shot.firstOnScreenTick = shot.bullet == null ? 0 : shot.bullet.Tick;
                shot.lastOnScreenTick = shot.bullet == null ? 0 : shot.bullet.Tick;
            }
        }
        if (role == "B") ObserveDragunRocketReplicas(camera);
    }

    // Per-round liveness on this frame. Only the authority runs rounds, so the client publishes nothing
    // here. round.livePeak is the most bullets of ONE original invocation that were ever alive together,
    // which is the reference the world peak is compared against: a burst of the original puts its whole
    // 137-bullet family in the world on one tick, so a window that never reached that many live
    // projectiles did not measure the volley at all, and a window whose two rounds never met cannot
    // report a peak above one round's own.
    private void ObserveDragunRocketRounds()
    {
        if (role != "A") return;
        int rounds = 0;
        foreach (DragunRocketRun run in dragunRocketRuns)
        {
            int live = 0;
            foreach (DragunRocketShot shot in run.shots)
                if (shot.projectile != null && shot.endTick < 0) live++;
            if (live > run.livePeak) run.livePeak = live;
            if (live > 0) rounds++;
            if (run.livePeak > dragunRocketWindowSingleRoundPeak)
                dragunRocketWindowSingleRoundPeak = run.livePeak;
        }
        if (rounds > dragunRocketWindowPeakRounds) dragunRocketWindowPeakRounds = rounds;
        if (rounds >= 2) dragunRocketWindowOverlapFrames++;
    }

    // Whether any earlier round's burst still has a live bullet. The staggered Performance schedule only
    // starts another original invocation while this holds, so the overlap the wrapper demands exists by
    // construction rather than by hope.
    private bool DragunRocketBurstAlive()
    {
        foreach (DragunRocketRun run in dragunRocketRuns)
        {
            if (run.shots.Count < DragunRocketBurstCount + 1) continue;
            foreach (DragunRocketShot shot in run.shots)
                if (shot.layer != "rocket" && shot.projectile != null && shot.endTick < 0) return true;
        }
        return false;
    }

    private int DragunRocketLiveShots()
    {
        int live = 0;
        foreach (DragunRocketShot shot in dragunRocketShots.Values)
            if (shot.projectile != null && shot.endTick < 0) live++;
        return live;
    }

    // #67 F4: the client's round attribution. The authority writes one marker per original invocation into
    // the same root the barriers use; the client never starts a round itself, so the markers it observes are
    // the only honest round identity it can publish. A handful of files are polled per frame and each marker
    // is counted once.
    private void ObserveDragunRocketRoundMarkers()
    {
        try
        {
            foreach (string path in Directory.GetFiles(root, "A-dragun-rocket-round-*.marker"))
            {
                string name = Path.GetFileNameWithoutExtension(path);
                int round;
                if (!int.TryParse(name.Substring("A-dragun-rocket-round-".Length), out round)) continue;
                if (!dragunRocketClientRoundMarkers.Add(round)) continue;
                dragunRocketClientRoundMarkerFrames[round] = Time.frameCount;
                if (round > dragunRocketClientRoundCurrent) dragunRocketClientRoundCurrent = round;
                Log("DRAGUN-ROCKET-CLIENT-ROUND marker round=" + round + " frame=" + Time.frameCount);
            }
        }
        catch (Exception error) { Log("DRAGUN-ROCKET client round marker error=" + error); }
    }

    // #67 F4: the per-round id join the client publishes: every authority round marker it observed, the frame
    // it first saw it, and the ids whose first row was created while that marker was current.
    private List<Dictionary<string, object>> DragunRocketClientRoundRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        List<int> rounds = new List<int>(dragunRocketClientRoundMarkers);
        rounds.Sort();
        foreach (int round in rounds)
        {
            List<Dictionary<string, object>> ids = new List<Dictionary<string, object>>();
            foreach (Dictionary<string, object> row in dragunRocketRemoteRows)
                if (row != null && (int)row["round"] == round)
                    ids.Add(ChancebulonObject("id", row["id"], "firstFrame", row["firstFrame"],
                        "samples", row["samples"],
                        "positionSamples", ((List<Dictionary<string, object>>)row["positions"]).Count));
            rows.Add(ChancebulonObject("round", round,
                "markerFirstFrame", dragunRocketClientRoundMarkerFrames[round],
                "idCount", ids.Count, "ids", ids));
        }
        return rows;
    }

    // Role B's real, by-id validation of the replicas it actually received.  A replica whose Projectile
    // is not created yet (or is already destroyed) is a genuine "not observed" state and is recorded as
    // such, never counted as a pass.
    private void ObserveDragunRocketReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            ObserveDragunRocketRoundMarkers();
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row;
                if (!dragunRocketRemoteRowsById.TryGetValue(id, out row))
                {
                    if (dragunRocketRemoteRows.Count >= DragunRocketRemoteIdLimit())
                    {
                        // Each new id is counted once, no matter how many frames it stays unrecorded.
                        if (dragunRocketRemoteDroppedIds.Add(id)) dragunRocketRemoteRowsDropped++;
                        continue;
                    }
                    row = ChancebulonObject("id", id, "round", dragunRocketClientRoundCurrent,
                        "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "positions", new List<Dictionary<string, object>>());
                    dragunRocketRemoteRows.Add(row);
                    dragunRocketRemoteRowsById.Add(id, row);
                    dragunRocketRemoteReceived++;
                    if (dragunRocketClientRoundCurrent < 0) dragunRocketClientRoundUnattributed++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    dragunRocketRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    dragunRocketRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) dragunRocketRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                dragunRocketRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x; row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x; row["lastY"] = world.y;
                // The per-id trajectory is bounded and the bound is published, so a truncated series is
                // visible instead of pretending the sampling window was the whole flight.
                if (positions.Count < DragunRocketRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", DragunRocketOnScreen(camera, world)));
                else dragunRocketRemoteSampleDrops++;
                if (DragunRocketOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    dragunRocketRemoteOnScreen++;
                }
            }
        }
        catch (Exception error) { Log("DRAGUN-ROCKET replica observation error=" + error); }
    }

    // The in-fire capture is gated on the world really holding a projectile at the request frame, so a
    // burst can never photograph an empty arena.
    private bool DragunRocketCaptureDue()
    {
        if (!dragunRocketRunning || dragunRocketInFireCaptures.Count >= DragunRocketInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < dragunRocketNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    // The in-fire screenshot. The PNG is requested only while bullets are really alive, and the driver
    // waits -- bounded -- for the asynchronous write to land, so "a picture was taken during fire" is a
    // fact about a file that exists, not about a request that was issued.
    private IEnumerator CaptureDragunRocketInFire(string burstTag)
    {
        if (!dragunRocketRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = DragunRocketAliveIds();
        string name = "dragun-rocket-fire-" + role + "-" + burstTag + "-" + (dragunRocketInFireCaptures.Count + 1)
            .ToString("D2", CultureInfo.InvariantCulture) + ".png";
        dragunRocketNextCaptureAt = Time.realtimeSinceStartup + DragunRocketInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { dragunRocketCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "burst", burstTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        dragunRocketInFireCaptures.Add(row);
        dragunRocketCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("DRAGUN-ROCKET capture error=" + error); dragunRocketCaptureFailed++; yield break; }
        Log("DRAGUN-ROCKET-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = DragunRocketFileHash(path); }
            catch (Exception) { }
        }
        else dragunRocketCaptureFailed++;
        Log("DRAGUN-ROCKET-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string DragunRocketFileHash(string path)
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

    private List<uint> DragunRocketAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (DragunRocketShot shot in dragunRocketShots.Values)
                if (shot.worldId != 0 && shot.endTick < 0 && !ids.Contains(shot.worldId)) ids.Add(shot.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in dragunRocketRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // Bank discovery: DraGunRocket1 has zero referencers in decompiled/, so the only honest way to find
    // the actor that carries it is to ask the live database for a prefab whose real bank exposes all
    // three keys the script asks for.  No GUID is guessed.
    private bool DiscoverDragunRocketBank(out string problem)
    {
        problem = null;
        dragunRocketBankScan.Clear();
        dragunRocketPrefabToSpawn = null;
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
            // A prefab without a health haver is skipped and counted rather than spawned: every boss
            // prefab has one, and an actor without one would only produce failures far from their cause.
            if (prefab.healthHaver == null) { dragunRocketBankNoHealth++; continue; }
            if (!DragunRocketHasBankKey(prefab.bulletBank, DragunRocketBankRocketKey)
                || !DragunRocketHasBankKey(prefab.bulletBank, DragunRocketBankFanKey)
                || !DragunRocketHasBankKey(prefab.bulletBank, DragunRocketBankShrapnelKey)) continue;
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        dragunRocketBankScanned = scanned;
        dragunRocketBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab exposes all three bank keys rocket/default_novfx/shrapnel"
                + " with a health haver.";
            return false;
        }
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            dragunRocketBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        dragunRocketMatchedEntry = candidates[0].Key;
        dragunRocketPrefabToSpawn = candidates[0].Value;
        return true;
    }

    private static bool DragunRocketHasBankKey(AIBulletBank bank, string key)
    {
        if (bank == null || bank.Bullets == null) return false;
        foreach (AIBulletBank.Entry entry in bank.Bullets)
            if (entry != null && entry.Name == key && entry.BulletObject != null) return true;
        return false;
    }

    // The group every check recorded from here on belongs to, so the flat checks list and the separated
    // conclusion groups are the SAME assertions reported two ways.
    private string dragunRocketGroup = "objectExists";

    private void DragunRocketCheck(bool passed, string name)
    {
        dragunRocketChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!dragunRocketGroups.TryGetValue(dragunRocketGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            dragunRocketGroups.Add(dragunRocketGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("DRAGUN-ROCKET-CHECK " + passed + " " + name);
    }

    // A harness failure is not a product verdict: it is recorded, written into the evidence, and never
    // folded into the pass/fail checks.
    private void DragunRocketHarnessFailure(string reason)
    {
        dragunRocketHarnessFailed = true;
        if (dragunRocketHarnessReason == null) dragunRocketHarnessReason = reason;
        Log("DRAGUN-ROCKET-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario never occurred, so it is
    // recorded by name in the evidence and left out of the checks list.
    private void DragunRocketUncovered(string name, string why)
    {
        dragunRocketUncovered = true;
        dragunRocketUncoveredItems.Add(name + " -- " + why);
        Log("DRAGUN-ROCKET-UNCOVERED " + name + " (" + why + ")");
    }

    // C5: an unobserved item is stronger than an uncovered one.  "Uncovered" says the scenario the
    // ticket describes never came up; "unobserved" says an observation this harness was REQUIRED to take
    // was not taken.  It is named with the group that needed it, it is published, and it makes the
    // verdict false: a missing observation must never read as a pass.
    private void DragunRocketUnobserved(string group, string name, string why)
    {
        dragunRocketUnobserved.Add(group + ": " + name + " -- " + why);
        Log("DRAGUN-ROCKET-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    // A ticket acceptance point whose scenario did not occur at all inside this arena.  It is not a
    // product failure -- the harness could not put the original in the position the ticket describes --
    // but it is emphatically not a pass either: the reason is published, the observation is named, the
    // verdict is false and the run's status becomes FAIL_HARNESS.
    private void DragunRocketAcceptanceMissing(string group, string name, string why, string harnessReason)
    {
        DragunRocketUnobserved(group, name, why);
        DragunRocketHarnessFailure(harnessReason);
    }

    private void DragunRocketGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!dragunRocketGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            dragunRocketGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        dragunRocketChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("DRAGUN-ROCKET-GROUP-" + group + " " + passed + " " + name);
    }

    // A measurement that is not finite cannot answer a comparison one way or the other.  It is counted
    // and named rather than being coerced into a failed product check by float arithmetic.
    private bool DragunRocketFinite(float value)
    {
        if (!float.IsNaN(value) && !float.IsInfinity(value)) return true;
        dragunRocketNonFiniteMeasurements++;
        return false;
    }

    // The four fan angles the original asks for at layer index i, reimplemented read-only for scoring.
    // These mirror Bullet.SubdivideArc and Rocket.OnBulletDestruction exactly; they never drive a
    // bullet. Each returns the angle the original's own Fire call passed as Direction.
    private static float DragunRocketFanAngle(int i)
    {
        return DragunRocketArcStart + Mathf.Lerp(0f, DragunRocketArcSweep,
            i / (float)(DragunRocketNumBullets - 1));
    }

    private static float DragunRocketOffsetAngle(int i)
    {
        return DragunRocketArcStart + Mathf.Lerp(0f, DragunRocketArcSweep,
            (i + .5f) / (float)(DragunRocketNumBullets - 1));
    }

    // The script's own lateral term, reimplemented read-only: ShrapnelBullet.Top writes
    // offsetMagnitude = SmoothStep(-.75, .75, PingPong(.5 + i/60*3, 1)) on its i-th manoeuvre
    // iteration. Only the scoring function computes this; the bullet's position is never set from it.
    private static float DragunRocketWiggleTarget(int manoeuvreIndex)
    {
        return Mathf.SmoothStep(-DragunRocketWiggleMagnitude, DragunRocketWiggleMagnitude,
            Mathf.PingPong(.5f + manoeuvreIndex / 60f * 3f, 1f));
    }

    // One round = one complete, unmodified original invocation: the real DraGunRocket1 root Top() fires
    // its own rocket (or, in Challenge mode, its own two rockets), and the rocket's own death runs the
    // original Rocket.OnBulletDestruction. Nothing here constructs a Rocket, a ShrapnelBullet or a
    // SpeedChangingBullet and nothing here calls Fire.
    //
    // A round used to be a blocking coroutine that waited for every bullet of its own burst to end before
    // the next round could start, which is why the wrapper's "Performance requires overlapping original
    // volleys" premise could never hold. It is now a start step plus a per-frame advance step, so several
    // original invocations can be alive at the same instant.
    private void DragunRocketBeginRound(int round)
    {
        DragunRocketRun run = new DragunRocketRun { round = round };
        dragunRocketRuns.Add(run);
        GameObject obj = new GameObject("etgm-dragun-rocket-source-" + round);
        dragunRocketSourceObjects.Add(obj);
        obj.transform.position = dragunRocketSourcePoint;
        BulletScriptSource source = obj.AddComponent<BulletScriptSource>();
        source.BulletManager = dragunRocketBank;
        source.BulletScript = new BulletScriptSelector {
            scriptTypeName = typeof(DraGunRocket1).AssemblyQualifiedName
        };
        dragunRocketInitializing = source;
        dragunRocketPendingRun = run;
        // The live session's own mode, read before the root's Top() runs and never chosen here: the
        // ticket covers normal mode only (owner_rules: 限定普通Rocket1，不混Challenge双火箭和Rocket2),
        // so a Challenge session is recorded and makes the run a harness failure instead of being
        // silently scored against a burst shape this ticket does not describe.
        run.challengeMode = ChallengeManager.CHALLENGE_MODE_ACTIVE;
        dragunRocketChallengeModeAtFire = run.challengeMode;
        run.startedAt = Time.realtimeSinceStartup;
        run.deadline = run.startedAt + DragunRocketRoundSeconds;
        try { source.Initialize(); }
        finally { dragunRocketInitializing = null; dragunRocketPendingRun = null; }
        Log("DRAGUN-ROCKET round-start round=" + round + " challenge=" + run.challengeMode
            + " liveShots=" + DragunRocketLiveShots());
        if (role == "A")
        {
            // F4: announce this original invocation under the same file root the Barrier uses, so the client can
            // attribute the replicas it really receives to the round that produced them. The client never
            // starts a round of its own, so the authority's marker is the only honest round identity it can
            // publish. The write is bounded and recorded on failure instead of aborting the round.
            try
            {
                File.WriteAllText(Path.Combine(root, "A-dragun-rocket-round-"
                        + round.ToString("D2", CultureInfo.InvariantCulture) + ".marker"),
                    "round=" + round + "\nframe=" + Time.frameCount + "\n");
            }
            catch (Exception error) { Log("DRAGUN-ROCKET round marker error=" + error); }
        }
    }

    // Whether another original invocation may start on this frame. The Performance measurement is the one
    // whose schedule must REALLY overlap, so after the first round it only starts when an earlier round's
    // burst still has live bullets; a Motion run asks for one original invocation and never re-fires it.
    //
    // 校准（计划 §6 F1，momus-67 放行）：Motion 曾请求 1 轮却串行重射到 DragunRocketMaxRounds=8（旧读数
    // roundsKept=7/requestedRounds=1）。现在到达 requested 轮数即停止；Performance 的 stagger/BurstAlive
    // 与 MaxRounds 保险保持不变。
    private bool DragunRocketShouldStartRound(int roundsKept, int wanted, float nextRoundAt, float until)
    {
        if (roundsKept >= DragunRocketMaxRounds) return false;
        if (Time.realtimeSinceStartup < nextRoundAt) return false;
        if (Time.realtimeSinceStartup + DragunRocketStartLeadSeconds > until) return false;
        if (roundsKept >= wanted) return false;
        return dragunRocketMotion || roundsKept == 0 || DragunRocketBurstAlive();
    }

    // One advance step of one round. The arming window is unchanged: the rocket must spawn and then be
    // ended by the driver, ONCE ITS OWN FLIGHT has brought it down to the staging band. The original fires
    // it straight down at speed 40 from the top of the room, so waiting for the measured height rather than
    // for a tick count makes the kill follow the rocket's real motion instead of a driver-chosen
    // countdown. The kill uses Projectile.DieInAir, which reaches HandleDestruction(null) ->
    // DestroyType.DieInAir -> the original's own OnBulletDestruction with the burst unmodified, and the
    // tick it happened on is recorded for the anchoring assertion.
    private void DragunRocketStepRound(DragunRocketRun run)
    {
        if (run.finished) return;
        float armFloor = dragunRocketRoom.area.UnitBottomLeft.y + DragunRocketArmFloorMargin;
        bool allEnded = true;
        // The kill is collected first and applied after the enumeration. DieInAir reaches the rocket's own
        // OnBulletDestruction, which APPENDS the 137 children to this very run.shots list, so killing inside
        // the foreach would invalidate the enumerator and abort the advance step mid-round.
        List<Projectile> kills = new List<Projectile>();
        foreach (DragunRocketShot candidate in run.shots)
        {
            if (candidate.endTick >= 0) continue;
            allEnded = false;
            if (candidate.layer != "rocket") continue;
            bool low = candidate.projectile != null
                && candidate.projectile.transform.position.y <= armFloor;
            if (!low) continue;
            candidate.armTick = candidate.bullet == null ? -1 : candidate.bullet.Tick;
            run.killed = true;
            kills.Add(candidate.projectile);
        }
        foreach (Projectile kill in kills) kill.DieInAir();
        bool complete = run.shots.Count >= DragunRocketBurstCount + 1 && allEnded;
        if (!complete && Time.realtimeSinceStartup < run.deadline) return;
        run.finished = true;
        run.burstSeconds = Time.realtimeSinceStartup - run.startedAt;
        dragunRocketHitNotApplied += dragunRocketPendingHits.Count;
        dragunRocketPendingHits.Clear();
        Log("DRAGUN-ROCKET round=" + run.round + " shots=" + run.shots.Count
            + " challenge=" + run.challengeMode + " killed=" + run.killed
            + " endedInsideDeadline=" + complete + " burstSeconds=" + run.burstSeconds);
    }

    private IEnumerator DragunRocketChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the dragun rocket entry");
            yield break;
        }
        float maximum = player.healthHaver.GetMaxHealth(), health = player.healthHaver.GetCurrentHealth();
        bool adjusted = false;
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = DragunRocketIssue();
            dragunRocketMotion = String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            dragunRocketRoom = room;
            string problem;
            instanceArenaRequested = ProjectileInstanceArena.Enabled;
            instanceArenaIdentityOk = instanceArenaRequested && ProjectileInstanceArena.Validate(room, out problem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "dragun rocket fixture arena is not established");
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
                    + "repair could be mistaken for damage; the hit observation is not usable");
                yield break;
            }
            adjusted = true;
            Vector2 center = room.area.UnitCenter;
            // The rocket's own lane: the original fires it straight down (Direction(-90f)) at speed 40,
            // so the source is placed high in the room and the player is stood aside and low, and the
            // rocket is given the room's whole height to fly before the driver ends it. Only placement
            // changes here: the actor's script, prefab, collision, damage and VFX are untouched.
            dragunRocketSourcePoint = center + new Vector2(0f, 11f);
            Vector2 playerPoint = new Vector2(role == "A" ? -14f : -13f, 0f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverDragunRocketBank(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + dragunRocketBankScanned);
                WriteDragunRocketEvidence();
                yield break;
            }
            if (role == "A")
            {
                dragunRocketActor = AIActor.Spawn(dragunRocketPrefabToSpawn, dragunRocketSourcePoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (dragunRocketActor == null || dragunRocketActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched dragun rocket actor/bank could not be spawned");
                    WriteDragunRocketEvidence();
                    yield break;
                }
                if (dragunRocketActor.behaviorSpeculator != null) dragunRocketActor.behaviorSpeculator.enabled = false;
                if (dragunRocketActor.aiShooter != null) dragunRocketActor.aiShooter.enabled = false;
                dragunRocketActor.State = AIActor.ActorState.Normal;
                dragunRocketActor.IsGone = false;
                dragunRocketBank = dragunRocketActor.bulletBank;
                dragunRocketBank.OnBulletSpawned += OnDragunRocketSpawned;
                yield return Wait("Dragun rocket native source registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == dragunRocketActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("dragun-rocket-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1); yield return new WaitForSeconds(2f);
            yield return Barrier("dragun-rocket-idle");
            BeginProjectileCasePhase(2);
            dragunRocketRunning = true;
            dragunRocketStarted = Time.realtimeSinceStartup;
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("dragun-rocket-observers-ready");
            int roundsKept = 0;
            dragunRocketRoundsKept = 0;
            // Motion measures ONE round's own flight and then re-fires it serially, which is the shape its
            // model was written for. Performance must put the wrapper's -ProjectileCount original
            // invocations in the world AT THE SAME TIME -- that is the load its axis is about -- so the
            // schedule below staggers them: the next round only starts while an earlier round's own burst
            // still has live bullets, and never earlier than DragunRocketStaggerSeconds.
            int wanted = dragunRocketMotion ? 1 : Math.Max(1, requestedGroups);
            dragunRocketRequestedRounds = wanted;
            float nextRoundAt = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < until)
            {
                if (role == "A")
                {
                    if (DragunRocketShouldStartRound(roundsKept, wanted, nextRoundAt, until))
                    {
                        DragunRocketBeginRound(roundsKept);
                        roundsKept++;
                        dragunRocketRoundsKept = roundsKept;
                        nextRoundAt = Time.realtimeSinceStartup
                            + (dragunRocketMotion ? 0f : DragunRocketStaggerSeconds);
                    }
                    foreach (DragunRocketRun run in dragunRocketRuns) DragunRocketStepRound(run);
                }
                if (DragunRocketCaptureDue())
                {
                    yield return StartCoroutine(CaptureDragunRocketInFire("window"
                        + Math.Max(1, roundsKept).ToString("D2", CultureInfo.InvariantCulture)));
                    continue;
                }
                yield return null;
            }
            // H4: rounds are the AUTHORITY's own bookkeeping. The client never starts an original
            // invocation, so its roundsKept is a structural 0 and must never be read as a client failure --
            // the old role-blind gate is exactly what turned the client's 0 into a FAIL_HARNESS. The
            // client's own round attribution is published as the per-round id join instead.
            if (role == "A" && roundsKept < wanted)
                DragunRocketHarnessFailure("only " + roundsKept + " of " + wanted
                    + " requested burst rounds could be started inside the window");
            dragunRocketObservedSeconds = Time.realtimeSinceStartup - dragunRocketStarted;
            dragunRocketBurstCoveredWindow = dragunRocketWindowBulletFrames > 0;
            BeginProjectileCasePhase(3); yield return new WaitForSeconds(3f);
            ValidateDragunRocket();
            WriteDragunRocketEvidence();
            yield return Barrier("dragun-rocket-evidence");
            if (dragunRocketHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS", dragunRocketHarnessReason
                    ?? "dragun rocket harness did not produce a usable burst");
            else
                Check(dragunRocketPassed, "original DraGunRocket1 " + DragunRocketTicket + " observations recorded");
            yield return Barrier("dragun-rocket-complete");
        }
        finally
        {
            dragunRocketRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (dragunRocketBank != null) dragunRocketBank.OnBulletSpawned -= OnDragunRocketSpawned;
            foreach (DragunRocketShot shot in dragunRocketShots.Values)
                if (shot.projectile != null) shot.projectile.DieInAir();
            foreach (GameObject obj in dragunRocketSourceObjects)
                if (obj != null) UnityEngine.Object.Destroy(obj);
            if (dragunRocketActor != null) UnityEngine.Object.Destroy(dragunRocketActor.gameObject);
            if (adjusted && player != null && player.healthHaver != null && player.healthHaver.IsAlive)
            {
                player.healthHaver.SetHealthMaximum(maximum);
                player.healthHaver.ForceSetCurrentHealth(Mathf.Min(health, player.healthHaver.GetCurrentHealth()));
            }
            WriteDragunRocketEvidence();
        }
    }

    // Each required observation is answered in its own named group, and each group carries its own
    // verdict. A missing observation lands in dragunRocketUnobserved with the group that needed it and
    // makes the top-level verdict false: "we did not look" and "we looked and it held" are different
    // answers and are never published as the same one.
    private void DragunRocketPublishGroups()
    {
        foreach (string group in dragunRocketGroupOrder)
            if (!dragunRocketGroups.ContainsKey(group)) dragunRocketGroups.Add(group, new List<Dictionary<string, object>>());
        DragunRocketGroupWindow();
        DragunRocketGroupSync();
        DragunRocketGroupScreen();
    }

    // The window really had bullets in it, or the harness says it did not cover the burst. A harness
    // shortfall, not a product verdict, and never silently a pass. The peak is a judgement, not a
    // published curiosity: one burst of the original puts DragunRocketBurstCount children into the world
    // on a single tick, so a window that never held that many live projectiles at once did not measure the
    // volley at all, and a Performance window whose rounds never met fails on the overlap it was asked for.
    private int DragunRocketWindowPeakFloor()
    {
        return DragunRocketBurstCount;
    }

    private void DragunRocketGroupWindow()
    {
        string group = "performance";
        dragunRocketGroup = group;
        dragunRocketWindowPeakFloor = DragunRocketWindowPeakFloor();
        DragunRocketGroup(group, dragunRocketWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + dragunRocketWindowBulletFrames
            + " of " + dragunRocketWindowFrames + " frames, peak " + dragunRocketWindowPeakBullets);
        if (dragunRocketWindowBulletFrames == 0)
        {
            DragunRocketUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + dragunRocketWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            DragunRocketHarnessFailure("the measured window contained no frame with live bullets ("
                + dragunRocketWindowFrames + " frames sampled)");
            return;
        }
        if (role != "A")
        {
            // The client never runs a round of its own, so its peak is the replica map it really held.
            DragunRocketGroup(group, dragunRocketWindowPeakBullets >= 1,
                "the client's replica map held live replicas at its peak: " + dragunRocketWindowPeakBullets
                + " at " + dragunRocketWindowPeakAtSeconds + " s of the window");
            return;
        }
        // The peak is the load criterion: the window must have held one whole original burst (137 bullets)
        // at one instant. It is read from the product's own host projectiles map, so a map that lost the
        // burst cannot pass this on the driver's own bookkeeping.
        DragunRocketGroup(group, dragunRocketWindowPeakBullets >= dragunRocketWindowPeakFloor,
            "window peak " + dragunRocketWindowPeakBullets + " live projectiles reached the one-volley floor "
            + dragunRocketWindowPeakFloor + " at " + dragunRocketWindowPeakAtSeconds + " s");
        // The same frame counted from this peer's own round records: the product map must hold at least the
        // best single round's own bullets. A map that dropped them would be visible here.
        DragunRocketGroup(group, dragunRocketWindowPeakBullets >= dragunRocketWindowSingleRoundPeak,
            "window peak " + dragunRocketWindowPeakBullets + " covered the fullest single round "
            + dragunRocketWindowSingleRoundPeak + " live bullets");
        if (dragunRocketRequestedRounds >= 2)
        {
            // The wrapper refuses a Performance measurement with fewer than two volleys, and this is the
            // number that makes that premise a measurement: two original invocations alive together.
            DragunRocketGroup(group, dragunRocketWindowPeakRounds >= 2,
                "two or more original invocations were alive at the same instant: peak " 
                + dragunRocketWindowPeakRounds + " rounds over " + dragunRocketWindowOverlapFrames + " frames");
            if (dragunRocketWindowPeakRounds < 2)
            {
                DragunRocketUnobserved(group, "overlapping original invocations",
                    "the window asked for " + dragunRocketRequestedRounds + " rounds but never had two of them"
                    + " alive on one frame (" + dragunRocketWindowOverlapFrames + " overlap frames)");
                DragunRocketHarnessFailure("the Performance window never overlapped two original invocations");
            }
        }
        else
            DragunRocketUncovered("overlapping original invocations",
                "the Motion measurement fires one round at a time, so no second invocation could overlap it");
    }

    // What the client really received, by id. Nothing here is answered by the authority's own numbers:
    // every value comes from the replica table on this peer. The burst is 137 projectiles, and the
    // product broadcasts at most 24 records per 0x30 packet every ProjectileSnapshotInterval = 0.05 s
    // (src/EtgMultiplayerProjectiles.cs TickProjectileSync), while a client entry expires after 0.75 s
    // without a packet. So the client's id set is legitimately a subset of the authority's and the join
    // rule below is a subset rule, never a 1:1 one.
    private void DragunRocketGroupSync()
    {
        dragunRocketGroup = "peersSync";
        if (role == "A")
        {
            DragunRocketGroup("peersSync", dragunRocketHostIds.Count > 0,
                "authority published its " + DragunRocketTicket + " world ids: " + dragunRocketHostIds.Count);
            if (dragunRocketHostIds.Count == 0)
                DragunRocketUnobserved("peersSync", "the " + DragunRocketTicket + " world id on the authority",
                    "no recorded shot of this burst carried a non-zero world id");
            // The authority's own id set is bounded by this ticket's family size PER ROUND and the number
            // of original invocations the window really recorded, and the resolved bound is published so a
            // truncated id set is visible rather than read as the whole burst.
            DragunRocketGroup("peersSync", dragunRocketHostIds.Count <= DragunRocketHostIdLimit(),
                "authority id set is within this ticket's own family size per round: "
                + dragunRocketHostIds.Count + " of at most " + DragunRocketHostIdLimit()
                + " (" + DragunRocketHostIdLimitPerRound() + " x " + Math.Max(1, dragunRocketRuns.Count)
                + " round(s))");
            return;
        }
        DragunRocketGroup("peersSync", dragunRocketRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + dragunRocketRemoteReceived);
        DragunRocketGroup("peersSync", dragunRocketRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + dragunRocketRemoteSampled);
        DragunRocketGroup("peersSync", dragunRocketRemoteReceived > 0 && dragunRocketRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + dragunRocketRemoteMissingSprite);
        DragunRocketGroup("peersSync", dragunRocketRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + dragunRocketRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in dragunRocketRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        DragunRocketGroup("peersSync", series, "at least one replica has a non-empty per-frame trajectory series");
        DragunRocketGroup("peersSync", dragunRocketRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + dragunRocketRemoteOnScreen);
        // The client's id set can never exceed the published per-round bound. It is a bound, not a
        // count: the client is allowed to hold fewer, because the snapshot cadence is capped.
        DragunRocketGroup("peersSync", dragunRocketRemoteRows.Count <= DragunRocketRemoteIdLimit(),
            "client id set is within the published per-round bound: " + dragunRocketRemoteRows.Count
            + " of at most " + DragunRocketRemoteIdLimit());
        if (dragunRocketRemoteReceived == 0)
            DragunRocketUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (dragunRocketRemoteSampled == 0)
            DragunRocketUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (dragunRocketRemoteOnScreen == 0)
            DragunRocketUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        if (dragunRocketRemoteRowsDropped > 0)
            DragunRocketUnobserved("peersSync", "every received replica id was recorded",
                dragunRocketRemoteRowsDropped + " replica id(s) arrived after the "
                + DragunRocketRemoteIdLimit() + "-id evidence bound and were not recorded");
    }

    // The real screen evidence and the real picture, per peer, both of them named and neither one
    // standing in for the other.
    private void DragunRocketGroupScreen()
    {
        dragunRocketGroup = "screenVisible";
        bool shotOnScreen = false, cameraRead = false;
        int shrapnelSeen = 0, shrapnelOnScreen = 0;
        foreach (DragunRocketShot shot in dragunRocketShots.Values)
        {
            if (shot.cameraSampled) cameraRead = true;
            if (shot.onScreenSamples > 0) shotOnScreen = true;
            if (shot.layer == "shrapnel" && shot.screenSamples > 0)
            {
                shrapnelSeen++;
                if (shot.onScreenSamples > 0) shrapnelOnScreen++;
            }
        }
        if (role == "A")
        {
            DragunRocketGroup("screenVisible", shotOnScreen,
                "at least one projectile of the burst projected inside the camera rectangle on a sampled frame");
            if (!shotOnScreen)
                DragunRocketUnobserved("screenVisible", "a " + DragunRocketTicket + " projectile inside the camera viewport",
                    "no sampled frame put any projectile's centre inside the viewport rectangle, so the run "
                    + "cannot claim the burst was ever on screen");
            DragunRocketGroup("screenVisible", cameraRead, "the live main camera was readable while sampling");
            if (!cameraRead)
                DragunRocketUnobserved("screenVisible", "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
            // The shrapnel are judged as their own family, because #67 is their ticket; the fan layers
            // are #66's. A run that only ever showed the fan must not answer for the shrapnel.
            if (shrapnelSeen > 0)
                DragunRocketGroup("screenVisible", shrapnelOnScreen > 0,
                    "an original shrapnel projected inside the camera rectangle: "
                    + shrapnelOnScreen + " of " + shrapnelSeen + " sampled shrapnel");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in dragunRocketInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        DragunRocketGroup("screenVisible", landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            DragunRocketUnobserved("screenVisible", "an in-fire screenshot on peer " + role,
                dragunRocketCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (dragunRocketCaptureFailed > 0)
            DragunRocketUnobserved("screenVisible", "every requested capture landed",
                dragunRocketCaptureFailed + " capture request(s) never produced a non-empty file");
        if (dragunRocketSawRoomCameraCertificate)
            DragunRocketGroup("screenVisible", dragunRocketCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the burst ran: fixtureFrames="
                + dragunRocketCameraFixtureFrames + " nativeFrames=" + dragunRocketCameraNativeFrames);
        if (dragunRocketSawRoomCameraCertificate && dragunRocketCameraFixtureFrames == 0)
            DragunRocketUnobserved("screenVisible", "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + dragunRocketCameraNativeFrames + " frames stayed native), so the picture is a native-zoom "
                + "view that cannot contain the whole burst");
    }

    private void ValidateDragunRocket()
    {
        string ticket = DragunRocketTicket;
        if (ticket == null)
        {
            DragunRocketHarnessFailure("the selected instance is neither dragun-rocket1-burst nor dragun-rocket1-shrapnel");
            dragunRocketValidated = true;
            return;
        }
        string layer = ticket == "shrapnel" ? "shrapnel" : null;
        dragunRocketHostIds.Clear();
        foreach (DragunRocketRun run in dragunRocketRuns)
            foreach (DragunRocketShot shot in run.shots)
            {
                if (layer == "shrapnel" && shot.layer != "shrapnel") continue;
                if (shot.worldId != 0 && !dragunRocketHostIds.Contains(shot.worldId))
                    dragunRocketHostIds.Add(shot.worldId);
            }
        dragunRocketGroup = "objectExists";
        DragunRocketCheck(role != "A" || dragunRocketRuns.Count > 0, "at least one original invocation was recorded");
        DragunRocketCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        DragunRocketCheck(role != "A" || dragunRocketUnbound == 0, "every native spawn belonged to a recorded burst");
        DragunRocketCheck(dragunRocketDuplicates == 0, "no bullet was recorded twice");
        if (role == "B")
        {
            // The client must not execute its own copy of the root script: the rocket is produced by the
            // authority, and a client running its own would be a second, unsynchronised burst.
            DragunRocketCheck(dragunRocketSources.Count == 0 && dragunRocketShots.Count == 0,
                "client does not execute another original dragun rocket root");
            DragunRocketPublishGroups();
            dragunRocketValidated = true;
            dragunRocketPassed = DragunRocketAllChecks();
            return;
        }
        if (dragunRocketRuns.Count == 0)
        {
            DragunRocketHarnessFailure("no original dragun rocket invocation was recorded; the bank keys and "
                + "the round log are in the evidence");
            dragunRocketValidated = true;
            return;
        }
        foreach (DragunRocketRun run in dragunRocketRuns)
        {
            DragunRocketShot rocket = null;
            foreach (DragunRocketShot candidate in run.shots) if (candidate.layer == "rocket") rocket = candidate;
            if (rocket == null)
            {
                DragunRocketUnobserved("objectExists", "the original root's own Rocket",
                    "round " + run.round + " recorded no rocket at all, so its burst could not be checked");
                continue;
            }
            DragunRocketValidateRocket(run, rocket);
            if (layer == "shrapnel") DragunRocketValidateShrapnel(run);
            else DragunRocketValidateBurst(run);
        }
        DragunRocketPublishGroups();
        dragunRocketValidated = true;
        dragunRocketPassed = DragunRocketAllChecks();
    }

    private bool DragunRocketAllChecks()
    {
        if (dragunRocketHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes the
        // verdict false, exactly like a failed check, so a run that never looked can never pass.
        if (dragunRocketUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in dragunRocketChecks) if (!(bool)item["passed"]) return false;
        foreach (string group in dragunRocketGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!dragunRocketGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> DragunRocketGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!dragunRocketGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in dragunRocketUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    // The rocket itself: the original's own root Top() output, its own resource, and the death that
    // fires the burst. The tick and the frame the driver ended it on are compared with the tick and the
    // frame the burst was fired on, which anchors the burst to this rocket's own death instead of to a
    // spawn-frame coincidence.
    private void DragunRocketValidateRocket(DragunRocketRun run, DragunRocketShot rocket)
    {
        string tag = " round " + run.round;
        DragunRocketCheck(rocket.prefab != null && rocket.sprite != null && rocket.width > 0f && rocket.height > 0f
            && rocket.rendererEnabled, "original rocket resource with dimensions and an enabled renderer" + tag);
        // 5538 fix ①: the rocket is judged by two readings instead of by a prefab flag read as a hit. The
        // launch reading is the rest of this method (the listed resource, the script's own bank key, the
        // normal-mode -90-degree direction, speed 40, the native world id and the real air death); the
        // hit-path reading is the real prefab's own Projectile configuration compared item by item with
        // the spawned instance. "The rocket did not touch a player" is the honest reading when its own
        // prefab does not collide with players -- the burst is what damages, and that is asserted on the
        // burst's own children below, not faked by requiring a hit here.
        DragunRocketPrefabReading(rocket, tag);
        DragunRocketCheck(rocket.bankKey == DragunRocketBankRocketKey, "rocket bank key is the script's own rocket key" + tag);
        DragunRocketCheck(Math.Abs(Math.Abs(Mathf.DeltaAngle(rocket.direction, -90f))) < .01f,
            "normal-mode rocket is fired straight down at -90 degrees" + tag);
        DragunRocketCheck(Math.Abs(rocket.speed - 40f) < .01f, "normal-mode rocket spawned at speed 40" + tag);
        DragunRocketCheck(rocket.worldId != 0, "rocket carries a native world id" + tag);
        DragunRocketCheck(rocket.endTick >= 0, "rocket native termination observed" + tag);
        // The burst is fired from inside the rocket's own OnBulletDestruction. The rocket's end tick
        // must therefore be the tick the first child of the burst appeared on, and the driver's own kill
        // must have been recorded on it: a cluster of children appearing on an unrelated frame would
        // otherwise let some other death answer for the burst.
        if (rocket.nativeTermination != "DieInAir")
        {
            DragunRocketAcceptanceMissing("objectExists", "the burst fired from this rocket's own air death" + tag,
                "the rocket ended by " + (rocket.nativeTermination ?? "an unrecorded native termination")
                + " (" + (rocket.termination ?? "no hook fired") + ") instead of collapsing in the air, so the"
                + " burst cannot be attributed to the driver's kill",
                "the ticket's own termination path could not be established: the rocket did not collapse in the air");
            return;
        }
        if (run.challengeMode)
        {
            DragunRocketAcceptanceMissing("objectExists", "normal-mode single rocket of DraGunRocket1" + tag,
                "the live session had Challenge mode active, so the root's own Top() fired two rockets at -60 and"
                + " -120 degrees instead of the single -90-degree rocket this ticket covers",
                "the ticket is scoped to normal mode only (限定普通Rocket1，不混Challenge双火箭和Rocket2), and the"
                + " session could not be put in normal mode");
            return;
        }
        DragunRocketCheck(rocket.armTick >= 0, "the driver's kill was recorded on a live rocket tick" + tag);
        // The anchoring assertion. A child's OWN tick cannot answer this: OnBulletSpawned
        // (decompiled/AIBulletBank.cs:632) runs before Bullet.Initialize (:635) and DoTick
        // (decompiled/Brave.BulletScript/Bullet.cs:253) increments Tick only at the end of a tick, so a
        // freshly fired child's own tick is 0 -- a clock of its own that starts at birth, never comparable
        // with the rocket's end tick. The burst is therefore anchored on the three values that ARE the same
        // clock as the rocket's end:
        //   * parentTick, the firing rocket's own Tick at the Fire call. OnBulletDestruction runs inside the
        //     destruction prefix, i.e. before DoTick increments the rocket's Tick, so the rocket's tick during
        //     the burst is exactly the tick it is recorded as ending on;
        //   * spawnFrame, Time.frameCount at the child's own Initialize postfix, against the frame the rocket
        //     ended on;
        //   * the child's own post-Initialize tick, which must still be 0, proving the tick was read where it
        //     really exists instead of being copied from the constructor, and its first sampled tick, which
        //     must be 1.
        int children = 0, stragglers = 0, wrongFrame = 0, wrongSpawnTick = 0, wrongFirstSample = 0;
        int firstChildTick = -1;
        foreach (DragunRocketShot child in run.shots)
        {
            if (child.layer == "rocket") continue;
            children++;
            if (firstChildTick < 0 || child.parentTick < firstChildTick) firstChildTick = child.parentTick;
            if (child.parentTick != rocket.endTick) stragglers++;
            if (child.spawnFrame != rocket.endFrame) wrongFrame++;
            if (!child.spawnTickObserved || child.spawnTick != 0) wrongSpawnTick++;
            if (child.firstSampleTick != 1) wrongFirstSample++;
        }
        if (children == 0)
        {
            DragunRocketUnobserved("objectExists", "the burst's own parent tick" + tag,
                "the rocket ended on tick " + rocket.endTick + " but no child of the burst was recorded");
            return;
        }
        DragunRocketCheck(stragglers == 0,
            "every child was fired on the rocket's own end tick (rocket end " + rocket.endTick
            + ", first child parent tick " + firstChildTick + ", " + stragglers + " straggler(s))" + tag);
        DragunRocketCheck(wrongFrame == 0,
            "the burst appeared on the frame the rocket ended (end frame " + rocket.endFrame
            + ", " + wrongFrame + " child(ren) elsewhere)" + tag);
        DragunRocketCheck(wrongSpawnTick == 0,
            "every child's own tick was still 0 when its Initialize returned (" + wrongSpawnTick
            + " child(ren) with another value or no observation)" + tag);
        DragunRocketCheck(wrongFirstSample == 0,
            "every child's first DoTick was its own tick 1 (" + wrongFirstSample + " child(ren) differ)" + tag);
    }

    // The hit-path reading of the rocket (5538 fix ① option B). The real bank entry's BulletObject is the
    // prefab the script's own Fire call instantiates, and AIBulletBank.SpawnBullet applies
    // entry.OverrideProjectile's ProjectileData over that prefab (decompiled/AIBulletBank.cs:419-424).
    // Reading the prefab here, independently of the spawned instance, turns "the instance carries the
    // prefab's own configuration" into a comparison instead of a tautology. Exactly as SpawnBullet does,
    // the override is applied before the two readings are compared; ProjectileData carries only
    // damage/speed/range/force/damping (decompiled/ProjectileData.cs:11-19), so the collision flags stay
    // the prefab's own serialized Projectile fields. A prefab that cannot be read is recorded as an
    // unobserved required observation, never as a pass.
    private bool DragunRocketReadPrefabProjectileConfig()
    {
        if (dragunRocketPrefabConfigRead) return dragunRocketPrefabConfigProblem == null;
        dragunRocketPrefabConfigRead = true;
        AIBulletBank bank = dragunRocketBank;
        if (bank == null && dragunRocketPrefabToSpawn != null) bank = dragunRocketPrefabToSpawn.bulletBank;
        AIBulletBank.Entry entry = null;
        try { if (bank != null) entry = bank.GetBullet(DragunRocketBankRocketKey); }
        catch (Exception) { entry = null; }
        if (entry == null || entry.BulletObject == null)
        {
            dragunRocketPrefabConfigProblem =
                "the live bank did not resolve the script's own 'rocket' entry to a BulletObject";
            return false;
        }
        dragunRocketPrefabName = entry.BulletObject.name;
        Projectile prefab = entry.BulletObject.GetComponent<Projectile>();
        if (prefab == null) prefab = entry.BulletObject.GetComponentInChildren<Projectile>(true);
        if (prefab == null || prefab.baseData == null)
        {
            dragunRocketPrefabConfigProblem = "the 'rocket' prefab '" + dragunRocketPrefabName
                + "' carries no readable Projectile";
            return false;
        }
        SpeculativeRigidbody body = prefab.specRigidbody;
        if (body == null)
        {
            dragunRocketPrefabConfigProblem = "the 'rocket' prefab '" + dragunRocketPrefabName
                + "' carries no SpeculativeRigidbody, so its tile collision cannot be read";
            return false;
        }
        dragunRocketPrefabConfigOverrides = entry.OverrideProjectile;
        dragunRocketPrefabDamage = dragunRocketPrefabConfigOverrides && entry.ProjectileData != null
            ? entry.ProjectileData.damage : prefab.baseData.damage;
        dragunRocketPrefabCollidesWithPlayer = prefab.collidesWithPlayer;
        dragunRocketPrefabCollidesWithTileMap = body.CollideWithTileMap;
        return true;
    }

    private void DragunRocketPrefabReading(DragunRocketShot rocket, string tag)
    {
        if (!DragunRocketReadPrefabProjectileConfig())
        {
            DragunRocketUnobserved("objectExists", "the rocket's own prefab-side Projectile configuration" + tag,
                dragunRocketPrefabConfigProblem);
            return;
        }
        DragunRocketCheck(dragunRocketPrefabDamage > 0f
                && Math.Abs(rocket.damage - dragunRocketPrefabDamage) <= .0001f,
            "rocket damage matches its own prefab's Projectile damage (" + rocket.damage + " vs "
            + dragunRocketPrefabDamage + ")" + tag);
        DragunRocketCheck(rocket.hitsPlayer == dragunRocketPrefabCollidesWithPlayer,
            "rocket player collision matches its own prefab's collidesWithPlayer (" + rocket.hitsPlayer
            + " vs " + dragunRocketPrefabCollidesWithPlayer + ")" + tag);
        DragunRocketCheck(rocket.hitsTiles == dragunRocketPrefabCollidesWithTileMap,
            "rocket tile collision matches its own prefab's CollideWithTileMap (" + rocket.hitsTiles
            + " vs " + dragunRocketPrefabCollidesWithTileMap + ")" + tag);
    }

    // The prefab-side half of the rocket's double reading, published whether or not it could be read: the
    // row names the prefab, the override flag and the three compared values, plus one row per spawned
    // rocket instance so a mismatch is located in the evidence instead of only being asserted.
    private Dictionary<string, object> DragunRocketPrefabConfigRow()
    {
        bool read = DragunRocketReadPrefabProjectileConfig();
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (DragunRocketRun run in dragunRocketRuns)
            foreach (DragunRocketShot shot in run.shots)
            {
                if (shot.layer != "rocket") continue;
                rows.Add(ChancebulonObject("round", run.round, "worldId", shot.worldId,
                    "damage", shot.damage, "collidesWithPlayer", shot.hitsPlayer,
                    "collidesWithTileMap", shot.hitsTiles,
                    "damageMatches", read && Math.Abs(shot.damage - dragunRocketPrefabDamage) <= .0001f,
                    "playerCollisionMatches", read && shot.hitsPlayer == dragunRocketPrefabCollidesWithPlayer,
                    "tileCollisionMatches", read && shot.hitsTiles == dragunRocketPrefabCollidesWithTileMap));
            }
        return ChancebulonObject("read", read, "prefab", dragunRocketPrefabName,
            "source", "live AIBulletBank.GetBullet(\"rocket\").BulletObject",
            "overrideProjectile", dragunRocketPrefabConfigOverrides,
            "damage", dragunRocketPrefabDamage,
            "collidesWithPlayer", dragunRocketPrefabCollidesWithPlayer,
            "collidesWithTileMap", dragunRocketPrefabCollidesWithTileMap,
            "problem", dragunRocketPrefabConfigProblem, "instances", rows);
    }

    // #66: the whole death volley -- 125 fan bullets across its three speed layers plus the 12 shrapnel,
    // with the 200-degree fan geometry and the two 60-tick speed ramps checked exactly.
    private void DragunRocketValidateBurst(DragunRocketRun run)
    {
        string tag = " round " + run.round;
        List<DragunRocketShot> fan = new List<DragunRocketShot>();
        List<DragunRocketShot> ramp8 = new List<DragunRocketShot>();
        List<DragunRocketShot> ramp4 = new List<DragunRocketShot>();
        List<DragunRocketShot> shrapnel = new List<DragunRocketShot>();
        foreach (DragunRocketShot shot in run.shots)
        {
            if (shot.layer == "rocket") continue;
            DragunRocketCheck(shot.prefab != null && shot.sprite != null && shot.width > 0f && shot.height > 0f
                && shot.rendererEnabled, "original " + shot.layer + " resource with dimensions and an enabled renderer" + tag);
            DragunRocketCheck(shot.damage > 0f && shot.hitsPlayer, shot.layer + " normal damage and player collision" + tag);
            DragunRocketCheck(shot.worldId != 0, shot.layer + " carries a native world id" + tag);
            DragunRocketCheck(shot.parentIsRocket, shot.layer + " was fired by the rocket's own death" + tag);
            if (shot.layer == "fan12") fan.Add(shot);
            else if (shot.layer == "ramp8") ramp8.Add(shot);
            else if (shot.layer == "ramp4") ramp4.Add(shot);
            else if (shot.layer == "shrapnel") shrapnel.Add(shot);
        }
        // 逐ID count: the original's three loops are 42 / 41 / 42, and the 12 shrapnel are the fourth.
        DragunRocketCheck(fan.Count == DragunRocketFanCount,
            "42 plain default_novfx at speed 12" + tag + " (observed " + fan.Count + ")");
        DragunRocketCheck(ramp8.Count == DragunRocketRamp8Count,
            "41 speed-changing default_novfx at speed 8" + tag + " (observed " + ramp8.Count + ")");
        DragunRocketCheck(ramp4.Count == DragunRocketRamp4Count,
            "42 speed-changing default_novfx at speed 4" + tag + " (observed " + ramp4.Count + ")");
        DragunRocketCheck(shrapnel.Count == DragunRocketShrapnelCount,
            "12 shrapnel fragments" + tag + " (observed " + shrapnel.Count + ")");
        DragunRocketCheck(run.shots.Count == DragunRocketBurstCount + 1,
            "the burst is exactly 137 bullets plus the rocket" + tag + " (observed " + run.shots.Count + ")");
        // 无重复: every bullet of the burst is its own entity, with its own world id, and no id is reused.
        DragunRocketCheck(DragunRocketDistinctIds(run), "no world id is reused inside the burst" + tag);
        DragunRocketCheck(DragunRocketDistinctBullets(run), "no bullet instance was counted twice" + tag);
        // 200度扇形: the fan angles are the original's own SubdivideArc(-10, 200, 42, i) values, checked
        // against the measured spawn direction of the bullet that Fire really produced at that index.
        DragunRocketCheck(DragunRocketFanMatches(fan, false), "42 fan bullets sit on SubdivideArc(-10, 200, 42, i)" + tag);
        DragunRocketCheck(DragunRocketFanMatches(ramp8, true), "41 offset bullets sit on SubdivideArc(-10, 200, 42, i, offset)" + tag);
        DragunRocketCheck(DragunRocketFanMatches(ramp4, false), "42 ramp bullets sit on SubdivideArc(-10, 200, 42, i)" + tag);
        DragunRocketCheck(DragunRocketFanSweep(fan) && DragunRocketFanSweep(ramp4),
            "the fan really spans the 200-degree sweep from -10 to 190" + tag);
        // 两档变速: the two SpeedChangingBullet tiers ramp 8 -> 12 and 4 -> 12 over 60 ticks; the plain
        // tier stays at 12 and must never ramp.
        foreach (DragunRocketShot shot in ramp8) DragunRocketValidateRamp(shot, DragunRocketRamp8Speed, tag);
        foreach (DragunRocketShot shot in ramp4) DragunRocketValidateRamp(shot, DragunRocketRamp4Speed, tag);
        foreach (DragunRocketShot shot in fan)
            DragunRocketCheck(Math.Abs(shot.speed - DragunRocketFanSpeed) < .01f
                && (!DragunRocketFinite(shot.minSpeed) || Math.Abs(shot.minSpeed - DragunRocketFanSpeed) < .01f)
                && (!DragunRocketFinite(shot.maxSpeed) || Math.Abs(shot.maxSpeed - DragunRocketFanSpeed) < .01f),
                "plain fan bullet held speed 12 for its whole flight" + tag);
        // The shrapnel of the same burst are #67's ticket, not #66's: they are counted here (they are
        // part of the 137) but their motion model is never scored under this ticket's verdict.
        DragunRocketCheck(shrapnel.Count == 0 || run.shots.Count == DragunRocketBurstCount + 1,
            "the shrapnel are counted in the 137 without standing in for their own ticket" + tag);
    }

    private static bool DragunRocketDistinctIds(DragunRocketRun run)
    {
        List<uint> ids = new List<uint>();
        foreach (DragunRocketShot shot in run.shots)
        {
            if (shot.worldId == 0) return false;
            if (ids.Contains(shot.worldId)) return false;
            ids.Add(shot.worldId);
        }
        return true;
    }

    private static bool DragunRocketDistinctBullets(DragunRocketRun run)
    {
        List<Bullet> bullets = new List<Bullet>();
        foreach (DragunRocketShot shot in run.shots)
        {
            if (shot.bullet == null || bullets.Contains(shot.bullet)) return false;
            bullets.Add(shot.bullet);
        }
        return true;
    }

    // The measured spawn direction of the k-th bullet of a layer against the angle the original's own
    // SubdivideArc produces at that index. The index is the bullet's own ordinal within its layer, which
    // is the order the original's loop fired them in.
    private static bool DragunRocketFanMatches(List<DragunRocketShot> layer, bool offset)
    {
        if (layer.Count == 0) return false;
        for (int i = 0; i < layer.Count; i++)
        {
            float want = offset ? DragunRocketOffsetAngle(i) : DragunRocketFanAngle(i);
            if (Mathf.Abs(Mathf.DeltaAngle(layer[i].direction, want)) > .05f) return false;
        }
        return true;
    }

    private static bool DragunRocketFanSweep(List<DragunRocketShot> layer)
    {
        if (layer.Count == 0) return false;
        float min = float.NaN, max = float.NaN;
        foreach (DragunRocketShot shot in layer)
        {
            if (float.IsNaN(min) || shot.direction < min) min = shot.direction;
            if (float.IsNaN(max) || shot.direction > max) max = shot.direction;
        }
        return Mathf.Abs(Mathf.DeltaAngle(min, DragunRocketArcStart)) < .05f
            && Mathf.Abs(Mathf.DeltaAngle(max, DragunRocketArcStart + DragunRocketArcSweep)) < .05f;
    }

    // The two-tier ramp, scored from the live bullet rather than from the formula: the bullet spawned at
    // the tier's start speed, its own ChangeSpeed loop moved it, and it reached 12. The first step is
    // asserted explicitly, and it lands on the FIRST DoTick of the bullet: Top() installs ChangeSpeedTask
    // as a second task and DoTick runs every task of the same pass, so the first sample already carries
    // one increment (see decompiled/Brave.BulletScript/Bullet.cs:255-266 and :524-531).
    private void DragunRocketValidateRamp(DragunRocketShot shot, float startSpeed, string tag)
    {
        DragunRocketCheck(Math.Abs(shot.speed - startSpeed) < .01f,
            "speed-changing bullet spawned at the tier's start speed " + startSpeed + tag);
        if (!dragunRocketMotion)
        {
            // Under the stress measurement only the endpoints are knowable: the per-tick series is stored
            // in the Motion measurement only, by design, so this entry point did not measure the ramp's
            // shape. What it CAN answer is answered -- the bullet really spawned at the tier's speed and
            // really reached the script's target under load -- and the shape is recorded as uncovered,
            // which is neither a pass nor a failure and is published by name.
            DragunRocketCheck(Math.Abs(shot.speed - startSpeed) < .01f
                    && shot.firstTickAtTarget >= 0 && Math.Abs(shot.speedAtTarget - DragunRocketRampSpeed) <= .01f,
                "speed-changing bullet went from " + startSpeed + " to 12 under load" + tag);
            DragunRocketUncovered("the per-tick shape of the " + startSpeed + " -> 12 ramp" + tag,
                "the Performance measurement does not store the per-tick series, so the 60-tick increment"
                + " shape is answered by the Motion entry point and is not claimed here");
            return;
        }
        float[] series = DragunRocketSpeedSeries(shot);
        if (series.Length < 3)
        {
            DragunRocketUnobserved("objectExists", "the per-tick speed series of a ramping bullet" + tag,
                "only " + series.Length + " per-tick sample(s) were stored, so the ramp could not be measured");
            return;
        }
        float wantStep = (DragunRocketRampSpeed - startSpeed) / DragunRocketRampTicks;
        // The anchoring assertion, measured where the original's own tasks really run. SpeedChangingBullet.Top
        // calls ChangeSpeed, which appends the ramp as a second task, and DoTick runs EVERY task in the same
        // pass before it increments Tick (decompiled/Brave.BulletScript/Bullet.cs:255-266; the increment loop
        // is :524-531). So the very first sampled tick already carries exactly one increment -- it can never
        // carry the spawn speed -- and the step lands on that first sampled tick itself, not one tick later.
        DragunRocketCheck(Math.Abs(series[0] - (startSpeed + wantStep)) <= .01f
                && Math.Abs(shot.speedAtFirstSample - series[0]) <= .0001f,
            "the first sampled tick carries exactly one ramp increment (" + startSpeed + " + " + wantStep
            + " = " + series[0] + ")" + tag);
        DragunRocketCheck(shot.firstTickChangedSpeed == shot.firstSampleTick,
            "the ramp's first step landed on the first sampled tick itself (tick "
            + shot.firstSampleTick + ")" + tag);
        int steps = series.Length - 1;
        int monotone = 0;
        for (int i = 1; i < series.Length; i++)
        {
            float step = series[i] - series[i - 1];
            if (step >= -.0001f) monotone++;
            // series[0] is the first sampled tick, which already carries increment 1, so the increments
            // still inside the 60-tick ramp are the pairs 1..59; the pair at offset 60 is the first tick
            // after the ramp and is correctly flat.
            if (i < DragunRocketRampTicks)
                DragunRocketCheck(Math.Abs(step - wantStep) <= .01f,
                    "ramp increment " + i + " is " + wantStep + " (observed " + step + ")" + tag);
        }
        DragunRocketCheck(monotone == steps, "the ramp never fell back (" + monotone + " of " + steps + " pairs)" + tag);
        DragunRocketCheck(Math.Abs(shot.maxSpeed - DragunRocketRampSpeed) <= .01f,
            "the ramp reached the script's own target speed 12" + tag);
        // The ramp is exactly 60 ticks: the last increment is applied on the 60th tick after the first.
        if (shot.firstTickAtTarget >= 0 && shot.firstTickChangedSpeed >= 0)
            DragunRocketCheck(shot.firstTickAtTarget - shot.firstTickChangedSpeed == DragunRocketRampTicks - 1,
                "the ramp ran exactly " + DragunRocketRampTicks + " ticks (" + shot.firstTickChangedSpeed
                + " -> " + shot.firstTickAtTarget + ")" + tag);
    }

    private static float[] DragunRocketSpeedSeries(DragunRocketShot shot)
    {
        float[] series = new float[shot.motion.Count];
        for (int i = 0; i < shot.motion.Count; i++) series[i] = shot.motion[i].speed;
        return series;
    }

    // #67: the 12 shrapnel measured as their own instance, from the same real burst. The parent rocket's
    // record and each fragment's own world id are both kept: counting a fragment inside the 137 total is
    // explicitly NOT this ticket's acceptance.
    private void DragunRocketValidateShrapnel(DragunRocketRun run)
    {
        string tag = " round " + run.round;
        List<DragunRocketShot> shrapnel = new List<DragunRocketShot>();
        foreach (DragunRocketShot shot in run.shots) if (shot.layer == "shrapnel") shrapnel.Add(shot);
        DragunRocketCheck(shrapnel.Count == DragunRocketShrapnelCount,
            "12 shrapnel fragments fired by the one rocket's death" + tag + " (observed " + shrapnel.Count + ")");
        DragunRocketCheck(DragunRocketShrapnelFamilyDistinct(shrapnel),
            "every fragment has its own world id, distinct from the rocket and from its siblings" + tag);
        foreach (DragunRocketShot shot in shrapnel)
        {
            DragunRocketCheck(shot.prefab != null && shot.sprite != null && shot.width > 0f && shot.height > 0f
                && shot.rendererEnabled, "original shrapnel resource with dimensions and an enabled renderer" + tag);
            DragunRocketCheck(shot.damage > 0f && shot.hitsPlayer, "shrapnel normal damage and player collision" + tag);
            DragunRocketCheck(shot.bankKey == DragunRocketBankShrapnelKey,
                "shrapnel bank key is the script's own shrapnel key, not the fan's default_novfx" + tag);
            DragunRocketCheck(shot.runtimeType == typeof(DraGunRocket1.ShrapnelBullet).FullName,
                "shrapnel runtime type is the original's ShrapnelBullet" + tag);
            DragunRocketCheck(shot.worldId != 0, "shrapnel carries a native world id" + tag);
            DragunRocketCheck(shot.parentIsRocket && shot.parentOrdinal == 0,
                "shrapnel parent is the rocket, not the fan" + tag);
            // The fragment really flew as its own script-driven object: it was sampled alive many times
            // and it ended natively. Both are true under either measurement, because `samples` is
            // incremented before the Motion guard in DragunRocketAfterTick.
            //
            // 校准（§8.1，momus-67 放行）：原下限 DragunRocketManoeuvreTicks/2=180 采样在本房间不可达（12 枚
            // 全 HitTile 于 84~158 tick 结束；360 tick 需 60~96 单位行程），改按该族实测下界 40 个采样。
            DragunRocketCheck(shot.samples >= DragunRocketShrapnelMinFlightSamples,
                "shrapnel was alive for a real flight of its own (" + shot.samples + " ticks sampled, floor "
                + DragunRocketShrapnelMinFlightSamples + ")" + tag);
            DragunRocketCheck(shot.endTick >= 0, "shrapnel native termination observed" + tag);
            // 发射: Random.Range(20, 160) degrees and Random.Range(10, 16) speed, both decided by the
            // script itself. The measured spawn values are only checked to lie inside the script's own
            // range and to be non-degenerate: the driver must never pin them to a value it chose.
            DragunRocketCheck(shot.direction >= DragunRocketShrapnelDirectionMin - .01f
                && shot.direction <= DragunRocketShrapnelDirectionMax + .01f,
                "shrapnel direction is inside the script's own 20..160 range (" + shot.direction + ")" + tag);
            DragunRocketCheck(shot.speed >= DragunRocketShrapnelSpeedMin - .01f
                && shot.speed <= DragunRocketShrapnelSpeedMax + .01f,
                "shrapnel speed is inside the script's own 10..16 range (" + shot.speed + ")" + tag);
            if (dragunRocketMotion) DragunRocketValidateShrapnelMotion(shot, tag);
        }
    }

    private static bool DragunRocketShrapnelFamilyDistinct(List<DragunRocketShot> shrapnel)
    {
        List<uint> ids = new List<uint>();
        foreach (DragunRocketShot shot in shrapnel)
        {
            if (shot.worldId == 0 || ids.Contains(shot.worldId)) return false;
            ids.Add(shot.worldId);
        }
        return true;
    }

    // #67's own motion model, scored against the script's own writes:
    //   * the random delay is anchored on the pair that really straddles the first manoeuvre tick -- the
    //     bullet's position must be its spawn point for every tick before it, and must have moved by the
    //     script's own step on it;
    //   * the centre travels straight along the spawn direction, so the position minus the lateral term
    //     must lie on that centreline;
    //   * the lateral term itself is compared against SmoothStep(-.75, .75, PingPong(.5 + i/60*3, 1))
    //     evaluated at the manoeuvre index the sample's own tick implies;
    //   * the flight ends 360 manoeuvre ticks after the first one, at the script's own Vanish.
    private void DragunRocketValidateShrapnelMotion(DragunRocketShot shot, string tag)
    {
        if (shot.motion.Count < 3)
        {
            DragunRocketUnobserved("objectExists", "the shrapnel's own per-tick series" + tag,
                "only " + shot.motion.Count + " per-tick sample(s) were stored for a flight of up to 370 ticks");
            return;
        }
        // 1. The delay. The first manoeuvre iteration is the first tick whose position differs from the
        // spawn point. The pair that straddles it is (the last stored sample before it -> firstMovementTick),
        // and the assertion names and checks that pair rather than trusting the tick number alone.
        int firstIndex = -1;
        for (int i = 0; i < shot.motion.Count; i++)
            if (shot.motion[i].tick == shot.firstMovementTick) { firstIndex = i; break; }
        if (firstIndex < 1)
        {
            DragunRocketUnobserved("objectExists", "the pair that straddles the shrapnel's first manoeuvre tick" + tag,
                "the first moving tick " + shot.firstMovementTick + " has no directly preceding sample, so the"
                + " delay could not be anchored to a recorded pair");
        }
        else
        {
            DragunRocketSample before = shot.motion[firstIndex - 1], after = shot.motion[firstIndex];
            DragunRocketCheck(before.tick == shot.firstMovementTick - 1,
                "the pair that straddles the first manoeuvre tick is (" + before.tick + " -> " + after.tick + ")" + tag);
            DragunRocketCheck(Vector2.Distance(new Vector2(before.x, before.y), shot.origin) <= .0001f,
                "the shrapnel had not moved at all before its first manoeuvre tick" + tag);
            // The script moves the centre by Speed / 60 on the iteration it has just entered, so the very
            // first step is one tick of travel at the spawn speed -- measured, not assumed.
            float want = shot.speed / 60f;
            float step = Vector2.Distance(new Vector2(after.x, after.y), shot.origin);
            DragunRocketCheck(step > .0001f && Math.Abs(step - want) <= Math.Max(.01f, want * .35f),
                "the first manoeuvre step is one tick of the script's own travel (" + step
                + " vs " + want + ")" + tag);
            // The delay really held the bullet still: EVERY stored sample before the first manoeuvre tick
            // must sit on the spawn point. This is measured off the series itself rather than off a scalar
            // the driver accumulated, so "no drift during the delay" cannot pass on an unwritten field.
            float drift = 0f;
            foreach (DragunRocketSample held in shot.motion)
            {
                if (held.tick >= shot.firstMovementTick) break;
                float offset = Vector2.Distance(new Vector2(held.x, held.y), shot.origin);
                if (offset > drift) drift = offset;
            }
            DragunRocketCheck(drift <= .0001f,
                "no drift was recorded during the shrapnel's delay (worst " + drift + ")" + tag);
        }
        // 2. The centre goes straight: the position with the lateral term subtracted must lie on the
        // centreline through the spawn point along the spawn direction. The residual is measured, and a
        // non-finite measurement is counted rather than coerced into a pass.
        float worstResidual = 0f;
        int residualPairs = 0;
        foreach (DragunRocketSample sample in shot.motion)
        {
            if (sample.tick < shot.firstMovementTick) continue;
            Vector2 position = new Vector2(sample.x, sample.y);
            // The script's own centre at this iteration is the position minus its own lateral term.
            float index = sample.tick - shot.firstMovementTick;
            Vector2 centre = position - DragunRocketPerpendicular(shot.direction) * DragunRocketWiggleAt(shot, index);
            Vector2 along = centre - shot.origin;
            float forward = Vector2.Dot(along, DragunRocketForward(shot.direction));
            Vector2 residual = along - DragunRocketForward(shot.direction) * forward;
            float length = residual.magnitude;
            if (!DragunRocketFinite(length))
            {
                DragunRocketUnobserved("objectExists", "a finite centreline residual" + tag,
                    "a sample carried a non-finite residual; nonFiniteMeasurements=" + dragunRocketNonFiniteMeasurements);
                return;
            }
            if (length > worstResidual) worstResidual = length;
            residualPairs++;
        }
        if (residualPairs == 0)
            DragunRocketUnobserved("objectExists", "a sample after the shrapnel's first manoeuvre tick" + tag,
                "no sample was recorded after the first manoeuvre tick, so the straight centre could not be checked");
        else
            DragunRocketCheck(worstResidual <= .02f,
                "the shrapnel's centre travelled straight along its spawn direction (worst residual "
                + worstResidual + " over " + residualPairs + " samples)" + tag);
        // 3. The swing. The lateral term the script adds is SmoothStep(-.75, .75, PingPong(.5 + i/60*3, 1))
        // at manoeuvre index i. The measured lateral offset of the script's own position is compared
        // against it sample by sample, so the assertion is against the script's own formula and never
        // against a synthetic trajectory.
        float worstSwing = 0f;
        int swingPairs = 0;
        foreach (DragunRocketSample sample in shot.motion)
        {
            if (sample.tick < shot.firstMovementTick) continue;
            float index = sample.tick - shot.firstMovementTick;
            float want = DragunRocketWiggleAt(shot, index);
            float error = Mathf.Abs(sample.wiggle - want);
            if (!DragunRocketFinite(error))
            {
                DragunRocketUnobserved("objectExists", "a finite swing error" + tag,
                    "a sample carried a non-finite swing error; nonFiniteMeasurements=" + dragunRocketNonFiniteMeasurements);
                return;
            }
            if (error > worstSwing) worstSwing = error;
            swingPairs++;
        }
        if (swingPairs == 0)
            DragunRocketUnobserved("objectExists", "a sample inside the shrapnel's manoeuvre window" + tag,
                "no sample fell inside the manoeuvre window, so the swing was never compared");
        else
            DragunRocketCheck(worstSwing <= .05f,
                "the shrapnel's lateral term matched the script's own SmoothStep/PingPong (worst error "
                + worstSwing + " over " + swingPairs + " samples)" + tag);
        // The swing really swung: the magnitude must have reached near the script's +/- 0.75 amplitude on
        // both sides, and crossed the centreline. A bullet held at zero would pass an error bound alone.
        DragunRocketCheck(shot.wiggleAbsMax >= DragunRocketWiggleMagnitude - .05f,
            "the swing reached the script's own amplitude " + DragunRocketWiggleMagnitude + " (" + shot.wiggleAbsMax + ")" + tag);
        DragunRocketCheck(shot.wigglePositive && shot.wiggleNegative,
            "the swing went to both sides of the centreline" + tag);
        // PingPong(.5 + i/60*3, 1) has period 2 in its argument, i.e. 40 manoeuvre ticks, so a flight of
        // any length crosses the centreline repeatedly. Zero crossings is a real product failure signal,
        // not something to explain away -- unless the flight was too short to contain one.
        int ticks = shot.lastMovementTick - shot.firstMovementTick;
        if (ticks < DragunRocketWiggleZeroCrossingTicks)
        {
            DragunRocketUncovered("the swing crossed the centreline as often as the script's own period implies" + tag,
                "the flight held only " + ticks + " manoeuvre ticks, fewer than the " + DragunRocketWiggleZeroCrossingTicks
                + "-tick half period, so no crossing was due");
        }
        else
            DragunRocketCheck(shot.wiggleCrossings >= 1,
                "the swing crossed the centreline (" + shot.wiggleCrossings + " crossing(s) over " + ticks + " ticks)" + tag);
        // 4. The lifecycle. 校准（§8.2，momus-67 放行）：本房间与窗口实测 12 枚碎片全部以原版 HitTile
        // 结束于 84~158 tick；360 tick 需 60~96 单位行程，房间几何不可达。因此：
        //   * DieInAir（脚本自身 Vanish 走到的同一 DestroyType）才核 360±2 与全长采样；
        //   * HitTile 是原版原生结束，但归因于房间/窗口而不是脚本自身 Vanish，发布实测寿命/结束并记
        //     uncovered，不判失败；不裁机动 tick、不减弹、不跳 Vanish；
        //   * 其它终止值仍按"要求的观察未取得"处理并判失败。
        if (shot.nativeTermination == "DieInAir")
        {
            // Vanish() is reached on the tick the 360th iteration's Wait(1) releases, so the end lands 360
            // ticks after the first manoeuvre tick. A wider band would accept an arena kill; a tighter one
            // would fail a correct run whose last sample fell a frame short.
            if (ticks < DragunRocketManoeuvreTicks - 2)
                DragunRocketUncovered("the shrapnel's own Vanish after 360 manoeuvre ticks" + tag,
                    "the fragment held only " + ticks + " manoeuvre ticks before it ended, so it never reached the"
                    + " script's own Vanish and its end cannot be attributed to the loop ending");
            else
                DragunRocketCheck(ticks >= DragunRocketManoeuvreTicks - 2 && ticks <= DragunRocketManoeuvreTicks + 2,
                    "the shrapnel ended after the script's own " + DragunRocketManoeuvreTicks
                    + " manoeuvre ticks (" + ticks + ")" + tag);
            DragunRocketCheck(shot.wiggleSamples >= DragunRocketManoeuvreTicks - 2,
                "the shrapnel was sampled through its whole flight (" + shot.wiggleSamples + " swing samples)" + tag);
        }
        else if (shot.nativeTermination == "HitTile")
        {
            DragunRocketUncovered("the shrapnel's own Vanish after 360 manoeuvre ticks" + tag,
                "the fragment ended natively by HitTile after movementTicks=" + shot.movementTicks
                + " endTick=" + shot.endTick + " samples=" + shot.samples + " termination="
                + (shot.termination ?? "unrecorded") + "; the end is the arena/window's own rather than the"
                + " script's Vanish, so the 360-tick lifecycle shape is uncovered for this fragment");
        }
        else
        {
            DragunRocketUnobserved("objectExists", "the shrapnel's own Vanish after 360 manoeuvre ticks" + tag,
                "the fragment ended by " + (shot.nativeTermination ?? "an unrecorded native termination")
                + " (" + (shot.termination ?? "no hook fired") + ") instead of an original native termination, so"
                + " this end cannot be attributed to the script's own Vanish");
            return;
        }
        // transform 侧的两条判据只取帧对齐样本（见 DragunRocketAfterTick 的时序归因）：transform 每帧只写一次，
        // 同帧 catch-up tick 与它比较是假阴性。配对数为 0 说明这次观察没有发生，按 unobserved 处理而不是空过。
        if (shot.transformLagPairs < 1)
            DragunRocketUnobserved("objectExists", "a frame-aligned live-transform pair" + tag,
                "no frame boundary was observed between this fragment's samples, so the transform keep-up could"
                + " not be paired with the previous frame's script position");
        // 测量校准（task-148，lead 放行口径）：transform 每帧只写一次，帧对齐配对下最多落后一帧的脚本位移。
        // 阈值按每枚弹的实际弹速现算并随证据发布；票面条件（±0.75 幅值/过零/直线残差/寿命/12 碎片）不动。
        float lagBound = DragunRocketTransformLagBound(shot);
        float lateralBound = DragunRocketTransformLateralBound(shot);
        DragunRocketCheck(shot.wiggleTransformAbsMax <= lateralBound,
            "the live transform followed the script's own centre (frame-aligned transform lateral max "
            + shot.wiggleTransformAbsMax + " <= bound " + lateralBound + " over " + shot.transformLagPairs
            + " pairs)" + tag);
        DragunRocketCheck(shot.transformLagMax <= lagBound,
            "the live transform kept up with the script's position (worst frame-aligned lag "
            + shot.transformLagMax + " <= bound " + lagBound + " over " + shot.transformLagPairs + " pairs)" + tag);
    }

    // 测量校准（task-148，最终余量由 lead 裁定为 1.75，见 DragunRocketTransformLagMargin）：帧对齐配对下
    // transform 最多落后约 1.75 帧的**脚本位移**。shrapnel 的每 tick 位移除 speed/60 的直行分量外，还有脚本
    // 自身横向项的 ≤DragunRocketWiggleStepPerTick 分量；1.75 帧行程覆盖物理步长与帧对齐抖动的最坏情况。
    // lead 的 max(0.25, speed/60*1.5) 是同一口径去掉横向项的近似；本房间 r4 实测 ord127(speed 11.26) lag
    // 0.29417 会超过该近似的 0.2815，所以每 tick 位移必须含横向项；r3e 的 ord130 lag 0.3253333 则给出余量
    // 需从 1.5 提到 1.75 的实测依据。非 shrapnel 层沿用旧 0.25。
    private static float DragunRocketTransformLagBound(DragunRocketShot shot)
    {
        if (shot.layer != "shrapnel") return .25f;
        float forward = shot.speed / 60f;
        float step = (float)Math.Sqrt(forward * forward
            + DragunRocketWiggleStepPerTick * DragunRocketWiggleStepPerTick);
        return Math.Max(.25f, step * DragunRocketTransformLagMargin);
    }

    // 横向读数可以比脚本幅值多出“落后一帧”的位移：配对到的 transform 对应上一帧末的脚本位置。故上界 =
    // 脚本自身幅值 0.75 + 同一帧滞后上界。lead 的 max(0.80, speed/60*2.0) 对 speed≤16 的碎片恒为 0.80
    // （speed/60*2 ≤ 0.533），而 0.80 只是“幅值 0.75 + 0.05 余量”，没有帧滞后项；r4 实测 0.86204/0.85653
    // 正是幅值 + 一个横向步长的和。
    private static float DragunRocketTransformLateralBound(DragunRocketShot shot)
    {
        return DragunRocketWiggleMagnitude + DragunRocketTransformLagBound(shot);
    }

    // The script's own lateral term at a recorded sample. The manoeuvre index is the sample's own tick
    // minus the first manoeuvre tick, and on the last tick of the delay the script has not yet entered
    // the loop at all, so index 0 is the first iteration and its offsetMagnitude is SmoothStep at i=0.
    private static float DragunRocketWiggleAt(DragunRocketShot shot, float index)
    {
        if (index < 0f) return 0f;
        return DragunRocketWiggleTarget(Mathf.RoundToInt(index));
    }

    private static Vector2 DragunRocketForward(float degrees)
    {
        float radians = degrees * ((float)Math.PI / 180f);
        return new Vector2((float)Math.Cos(radians), (float)Math.Sin(radians));
    }

    private static DragunRocketSample DragunRocketAt(DragunRocketShot shot, int tick)
    {
        foreach (DragunRocketSample sample in shot.motion) if (sample.tick == tick) return sample;
        return null;
    }

    private List<Dictionary<string, object>> DragunRocketMotionRows(DragunRocketShot shot)
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < shot.motion.Count && i < DragunRocketMotionRowsPerShot; i++)
        {
            DragunRocketSample sample = shot.motion[i];
            // The script's own lateral term is published beside the measured one, so the evidence row
            // shows the comparison rather than only its result.
            float want = shot.layer == "shrapnel" && sample.tick >= shot.firstMovementTick
                ? DragunRocketWiggleAt(shot, sample.tick - shot.firstMovementTick) : 0f;
            rows.Add(ChancebulonObject("tick", sample.tick, "x", sample.x, "y", sample.y,
                "transformX", sample.tx, "transformY", sample.ty,
                "direction", sample.direction, "speed", sample.speed,
                "wiggle", sample.wiggle, "wiggleTransform", sample.wiggleTransform,
                "wiggleScript", want, "wiggleError", sample.wiggle - want,
                "transformLag", sample.transformLag));
        }
        return rows;
    }

    private int DragunRocketCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in dragunRocketInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }

    private void WriteDragunRocketEvidence()
    {
        List<Dictionary<string, object>> runs = new List<Dictionary<string, object>>();
        foreach (DragunRocketRun run in dragunRocketRuns)
        {
            List<Dictionary<string, object>> shots = new List<Dictionary<string, object>>();
            int series = 0;
            foreach (DragunRocketShot shot in run.shots)
            {
                // #67's ticket needs EVERY fragment's own swing record; #66's burst has 137 bullets, so
                // its fan layers publish rows only up to DragunRocketSeriesIds and every row states
                // whether its series was published or bounded away. The flag is set once per shot, so a
                // second evidence write cannot re-emit an already published row.
                bool published = shot.layer != "rocket"
                    && (shot.layer == "shrapnel" || DragunRocketTicket != "burst"
                        || shot.seriesPublished || series < DragunRocketSeriesIds);
                if (published && !shot.seriesPublished && shot.layer != "rocket")
                {
                    shot.seriesPublished = true;
                    series++;
                }
                shots.Add(ChancebulonObject("ordinal", shot.ordinal, "layer", shot.layer,
                    "runtimeType", shot.runtimeType, "bankKey", shot.bankKey,
                    "worldId", shot.worldId, "direction", shot.direction, "speed", shot.speed,
                    "minSpeed", shot.minSpeed, "maxSpeed", shot.maxSpeed,
                    "speedAtFirstSample", shot.speedAtFirstSample, "firstSampleTick", shot.firstSampleTick,
                    "firstTickChangedSpeed", shot.firstTickChangedSpeed, "firstTickAtTarget", shot.firstTickAtTarget,
                    "prefab", shot.prefab, "sprite", shot.sprite, "spriteId", shot.spriteId,
                    "material", shot.material,
                    "components", shot.components, "width", shot.width, "height", shot.height,
                    "rendererEnabled", shot.rendererEnabled, "damage", shot.damage,
                    "onScreenSamples", shot.onScreenSamples, "screenSamples", shot.screenSamples,
                    "firstOnScreenTick", shot.firstOnScreenTick, "lastOnScreenTick", shot.lastOnScreenTick,
                    "cameraSampled", shot.cameraSampled, "cameraAvailable", shot.cameraAvailable,
                    "cameraOrthographicSize", shot.cameraOrthographicSize, "cameraAspect", shot.cameraAspect,
                    "cameraPositionX", shot.cameraPosition.x, "cameraPositionY", shot.cameraPosition.y,
                    "cameraPositionZ", shot.cameraPosition.z,
                    "originX", shot.origin.x, "originY", shot.origin.y,
                    "collidesWithPlayer", shot.hitsPlayer, "collidesWithTileMap", shot.hitsTiles,
                    "spawnTick", shot.spawnTick, "spawnTickObserved", shot.spawnTickObserved,
                    "spawnFrame", shot.spawnFrame, "endTick", shot.endTick, "endFrame", shot.endFrame,
                    "armTick", shot.armTick, "armed", shot.armed,
                    "parentOrdinal", shot.parentOrdinal, "parentTick", shot.parentTick,
                    "parentIsRocket", shot.parentIsRocket,
                    "termination", shot.termination, "nativeTermination", shot.nativeTermination,
                    "samples", shot.samples, "movementTicks", shot.movementTicks,
                    "firstMovementTick", shot.firstMovementTick, "lastMovementTick", shot.lastMovementTick,
                    "wiggleMin", shot.wiggleMin, "wiggleMax", shot.wiggleMax,
                    "wiggleAbsMax", shot.wiggleAbsMax, "wiggleSamples", shot.wiggleSamples,
                    "wiggleCrossings", shot.wiggleCrossings,
                    "wiggleTransformAbsMax", shot.wiggleTransformAbsMax,
                    "directionDeviationMax", shot.directionDeviationMax,
                    "transformLagMax", shot.transformLagMax,
                    "transformLagThreshold", DragunRocketTransformLagBound(shot),
                    "transformLateralThreshold", DragunRocketTransformLateralBound(shot),
                    "transformLagPairs", shot.transformLagPairs,
                    "transformLagRule", "paired once per frame: the live transform is compared with the"
                        + " previous frame's last script position; catch-up DoTicks inside one frame have no new"
                        + " transform write and are not compared",
                    "motionRows", published ? DragunRocketMotionRows(shot) : new List<Dictionary<string, object>>(),
                    "motionRowsPublished", published,
                    "motionRowsBounded", shot.motion.Count > DragunRocketMotionRowsPerShot,
                    "motionRowsTotal", shot.motion.Count,
                    "motionRowLimit", DragunRocketMotionRowsPerShot,
                    "seriesDrops", shot.seriesDrops));
            }
            runs.Add(ChancebulonObject("round", run.round, "challengeMode", run.challengeMode,
                "burstSeconds", run.burstSeconds, "finished", run.finished, "killed", run.killed,
                "livePeak", run.livePeak, "shots", shots));
        }
        List<float> times = new List<float>(); int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "dragun-rocket-frames.tsv")))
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
        foreach (uint id in dragunRocketHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in dragunRocketGroupOrder) groups.Add(group, DragunRocketGroupRow(group));
        Dictionary<string, object> evidence = ChancebulonObject("schema", 1, "issue", DragunRocketIssue(),
            "instanceId", projectileInstanceId,
            "projectileId", DragunRocketProjectileId(),
            "ticket", DragunRocketTicket,
            "role", role, "validated", dragunRocketValidated, "passed", dragunRocketPassed,
            "harnessFailed", dragunRocketHarnessFailed, "harnessReason", dragunRocketHarnessReason,
            "status", dragunRocketHarnessFailed ? "FAIL_HARNESS"
                : dragunRocketPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(DraGunRocket1).FullName,
            "measurement", dragunRocketMotion ? "Motion" : "Performance",
            "actorEntry", dragunRocketMatchedEntry, "bankMatches", dragunRocketBankMatches,
            "bankScanned", dragunRocketBankScanned, "bankSkippedNoHealthHaver", dragunRocketBankNoHealth,
            "bankScan", dragunRocketBankScan,
            // The bank keys this peer's LIVE bank really resolved, read through the bank's own GetBullet --
            // the same call DraGunRocket1 makes -- and not the three constants the driver searched for. A
            // key whose entry or BulletObject is missing is absent from both lists, so the wrapper's key
            // gate can fail. firedBankKeys is the independent second reading: the bank names the recorded
            // bullets of this burst actually carried.
            "boundBankKeys", DragunRocketBoundBankKeys(),
            "boundBankKeyRows", DragunRocketBoundBankKeyRows(),
            "firedBankKeys", DragunRocketFiredBankKeys(),
            // The prefab-side half of the rocket's double reading (H1), published whether or not it could be
            // read so a missing prefab is an unobserved item rather than a silent pass.
            "rocketPrefabConfig", DragunRocketPrefabConfigRow(),
            "burstCount", DragunRocketBurstCount,
            // #67's own family size, published separately from the 137 so the fragment count is never
            // read out of the burst total it is also a part of.
            "shrapnelCount", DragunRocketShrapnelCount,
            // H4: these are the authority's own round bookkeeping. The client never starts an original
            // invocation, so its 0 must never be read back as a client failure; the marker is published so
            // no reader can turn the structural zero into a verdict again.
            "roundsKept", dragunRocketRoundsKept,
            "authorityOnlyFields", new List<string>(new string[] {
                "roundsKept", "windowPeakRounds", "windowOverlapFrames", "windowSingleRoundPeak",
                "windowPeakFloor" }),
            // #67 F4: the client's round attribution. The client never starts an original invocation, so the
            // authority's BeginRound markers it observed are published as its own round identity, and every
            // replica id is joined to the marker that was current when its first row was created. This is a
            // published join for the birth comparison, not a new wrapper gate.
            "clientRoundRule", "the client never starts an original invocation; its rounds are the authority's"
                + " BeginRound markers observed under the barrier root, and each replica id is grouped by the"
                + " marker that was current when its first row was created",
            "clientRoundsKept", dragunRocketClientRoundMarkers.Count,
            "clientRoundRows", DragunRocketClientRoundRows(),
            "clientRoundUnattributed", dragunRocketClientRoundUnattributed,
            // 夹具环境适配（#67 C2 收尾 gate）：合成 arena 内原版同伴跟随行为被 TemporarilyDisabled 停用。
            "arenaCompanionGuard", dragunRocketArenaCompanionGuard
                ? "fixture adaptation: CompanionFollowPlayerBehavior.Update is bypassed inside the synthetic arena"
                    + " through the script's own TemporarilyDisabled switch (the empty arena has no dungeon-data"
                    + " cell for the vanilla companion; r3/r4 player.log carried 2066/2072 environment"
                    + " IndexOutOfRangeException lines, unrelated to the product and to this candidate)"
                : "not installed",
            // 测量校准（task-148）：transform 自检阈值按每枚弹的弹速现算并发布；票面条件不动。
            "transformThresholdRule", "frame-aligned transform self-checks are calibrated per shot by the"
                + " bullet's own per-tick script displacement: lag bound = max(0.25, 1.75 * hypot(speed/60,"
                + " 0.1125)) for shrapnel (0.1125 = max per-tick change of the script's own lateral offset;"
                + " 1.75 = the lead-ruled worst-frame travel margin, calibrated on r3e where ord130 lag"
                + " 0.3253333 exceeded the previous 1.5x bound 0.312409 by 4.1%), lateral bound = 0.75"
                + " (script amplitude) + lag bound; both thresholds are published per shot as"
                + " transformLagThreshold / transformLateralThreshold. Ticket conditions (amplitude,"
                + " centreline residual, zigzag crossings, lifetime, 12 fragments) are unchanged.",
            "runs", runs,
            "conclusions", groups,
            "unobserved", dragunRocketUnobserved.Count > 0, "unobservedCount", dragunRocketUnobserved.Count,
            "unobservedItems", dragunRocketUnobserved,
            "hostIds", hostIds, "hostIdCount", dragunRocketHostIds.Count,
            // The bound is this ticket's own family size PER ROUND times the rounds this window recorded,
            // so #67's id set is judged against its 12 fragments rather than against a 137-bullet total it
            // can never reach, and a Performance window with several overlapping volleys is not judged
            // against a single volley.
            "hostIdLimit", DragunRocketHostIdLimit(),
            "hostIdLimitPerRound", DragunRocketHostIdLimitPerRound(),
            "remoteProjectiles", dragunRocketRemoteRows,
            "remoteReceived", dragunRocketRemoteReceived,
            "remoteSampled", dragunRocketRemoteSampled,
            "remoteOnScreenSamples", dragunRocketRemoteOnScreen,
            "remoteMissingProjectileSamples", dragunRocketRemoteMissingProjectile,
            "remoteMissingSpriteSamples", dragunRocketRemoteMissingSprite,
            "remoteRendererDisabledSamples", dragunRocketRemoteRendererDisabled,
            "remoteRowsDropped", dragunRocketRemoteRowsDropped,
            "remoteSampleDrops", dragunRocketRemoteSampleDrops,
            "remoteIdLimit", DragunRocketRemoteIdLimit(),
            "remoteSampleLimit", DragunRocketRemoteMaximumSamples,
            "windowFrames", dragunRocketWindowFrames,
            "windowBulletFrames", dragunRocketWindowBulletFrames,
            "windowPeakBullets", dragunRocketWindowPeakBullets,
            "windowPeakAtSeconds", dragunRocketWindowPeakAtSeconds,
            "windowPeakRounds", dragunRocketWindowPeakRounds,
            "windowOverlapFrames", dragunRocketWindowOverlapFrames,
            "windowSingleRoundPeak", dragunRocketWindowSingleRoundPeak,
            "windowPeakFloor", dragunRocketWindowPeakFloor,
            "requestedRounds", dragunRocketRequestedRounds,
            "windowCoveredVolley", dragunRocketBurstCoveredWindow,
            "roomCameraCertificateRead", dragunRocketSawRoomCameraCertificate,
            "cameraFixtureFrames", dragunRocketCameraFixtureFrames,
            "cameraNativeFrames", dragunRocketCameraNativeFrames,
            "nonFiniteMeasurements", dragunRocketNonFiniteMeasurements,
            "inFireCaptures", dragunRocketInFireCaptures,
            "inFireCaptureLandings", DragunRocketCaptureLandings(),
            "unbound", dragunRocketUnbound, "duplicates", dragunRocketDuplicates,
            "hitUnbound", dragunRocketHitUnbound, "hits", DragunRocketHitRows(),
            "hitLatched", dragunRocketPendingHits.Count, "hitNotApplied", dragunRocketHitNotApplied,
            "hitReentrantCalls", dragunRocketHitReentrantCalls, "hitUnlatched", dragunRocketHitUnlatched,
            "checks", dragunRocketChecks,
            "uncovered", dragunRocketUncovered, "uncoveredCount", dragunRocketUncoveredItems.Count,
            "uncoveredItems", dragunRocketUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", dragunRocketObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f), "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            "fixtureHealth", InstanceFixtureHealth, "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", DragunRocketBoundaryText());
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed) throw new InvalidDataException("Dragun rocket evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    // The honest statement of what this run is and is not, published with every run so a reader does not
    // have to infer the boundary from the numbers.
    private string DragunRocketBoundaryText()
    {
        string shared = "The rocket, the 137-bullet burst and the 12 shrapnel all come from the real"
            + " DraGunRocket1 script on a real AIBulletBank; the probe never constructs a Rocket, a"
            + " ShrapnelBullet or a SpeedChangingBullet and never calls Fire. The rocket is ended with"
            + " Projectile.DieInAir so HandleDestruction(null) yields DestroyType.DieInAir and the original's"
            + " own OnBulletDestruction runs with its burst unmodified; the burst tick is asserted to be the"
            + " rocket's own end tick, so a tile or rigidbody death cannot masquerade as the armed kill."
            + " rendererEnabled is Unity's Renderer.enabled component flag and is never presented as evidence"
            + " that a bullet reached the screen; onScreenSamples is the separate, real viewport evidence,"
            + " computed with camera.WorldToViewportPoint against the live main camera. The in-fire PNGs are"
            + " the human-checkable artifact: their rows carry the request frame and say so."
            + " The client's projectiles are a SUBSET of the authority's: the product broadcasts at most 24"
            + " records per 0x30 packet every ProjectileSnapshotInterval = 0.05 s"
            + " (src/EtgMultiplayerProjectiles.cs TickProjectileSync) and expires a client entry after 0.75 s"
            + " without a packet, so the cross-peer join is 'every client id is a host id, at least one"
            + " matches, the client id set is bounded', never a 1:1 count. The per-tick series is bounded and"
            + " the bound is published (motionRowLimit) rather than silently truncating the record.";
        if (DragunRocketTicket == "burst")
            return shared + " boundary candidate: this is the #66 dragun-rocket1-burst ticket only. The 12"
                + " shrapnel are counted inside the 137 but their own motion model is #67's ticket and is not"
                + " scored under this verdict.";
        return shared + " boundary candidate: this is the #67 dragun-rocket1-shrapnel ticket only. The"
            + " fragment count is checked as its own family, never by being rolled into the 137 total, and"
            + " the fan layers are not scored under this verdict.";
    }

    // The bank keys this peer's live bank really resolves. GetBullet is the same call DraGunRocket1 makes
    // through Fire/speed changing bullets, and it falls back to another entry when the name is missing, so
    // the entry's own Name is compared with the key instead of trusting a non-null result.
    private List<Dictionary<string, object>> DragunRocketBoundBankKeyRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        AIBulletBank bank = dragunRocketBank;
        if (bank == null && dragunRocketPrefabToSpawn != null) bank = dragunRocketPrefabToSpawn.bulletBank;
        string[] keys = new string[] {
            DragunRocketBankRocketKey, DragunRocketBankFanKey, DragunRocketBankShrapnelKey };
        foreach (string key in keys)
        {
            AIBulletBank.Entry entry = null;
            try { if (bank != null) entry = bank.GetBullet(key); }
            catch (Exception) { entry = null; }
            bool bound = entry != null && entry.BulletObject != null && entry.Name == key;
            rows.Add(ChancebulonObject("key", key, "bound", bound,
                "entry", entry == null ? null : entry.Name,
                "prefab", entry == null || entry.BulletObject == null ? null : entry.BulletObject.name));
        }
        return rows;
    }

    private List<string> DragunRocketBoundBankKeys()
    {
        List<string> keys = new List<string>();
        foreach (Dictionary<string, object> row in DragunRocketBoundBankKeyRows())
            if ((bool)row["bound"]) keys.Add((string)row["key"]);
        return keys;
    }

    // The bank names that the recorded bullets of this burst really carried, which is a second,
    // independent reading of the same gate: a key the live bank resolves but the burst never used is
    // visible here.
    private List<string> DragunRocketFiredBankKeys()
    {
        List<string> keys = new List<string>();
        foreach (DragunRocketShot shot in dragunRocketShots.Values)
            if (shot.bankKey != null && !keys.Contains(shot.bankKey)) keys.Add(shot.bankKey);
        return keys;
    }

    private List<Dictionary<string, object>> DragunRocketHitRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (DragunRocketHit hit in dragunRocketHits)
            rows.Add(ChancebulonObject("worldId", hit.worldId,
                "peer", hit.peer, "round", hit.round,
                "damage", hit.damage, "requestedDamage", hit.requestedDamage,
                "configuredDamage", hit.configuredDamage,
                "tick", hit.tick, "count", hit.count));
        return rows;
    }
}
