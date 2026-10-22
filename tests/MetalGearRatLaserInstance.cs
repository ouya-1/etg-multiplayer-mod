// #68 (parent #23): the original MetalGearRatLaserBullets1 -- the multi-beam attack that fires a
// LaserBullet at the real end of a real AIBeamShooter beam every 25 root ticks.
//   ticket: PRJ-BOSS-METALGEARRAT-LASER-BULLET, test id metalgearrat-laser-tip-bullet
//   instance: metalgearrat-laser-hold
// The instance id is the record's own file name, so the runner's `projectile-instances\<id>.json`
// lookup and the wrapper's admission both address this ticket and no other.
//
// Binding, read from the decompiled runtime rather than assumed
// (decompiled/MetalGearRatLaserBullets1.cs, SHA256
//  B43652C31BB9057D9D05E77BED6498F2959EA200FE264E2851385F63B1451395):
//   * Root Top() (:22-39) takes `AIBeamShooter[] beams = base.BulletBank.GetComponents<AIBeamShooter>()`
//     -- the array comes from the BANK's own GameObject -- then loops
//     `yield return Wait(25); ... beams[Random.Range(1, beams.Length)] ...` and fires only when the
//     selected shooter AND its `LaserBeam` are non-null. Not one beam, and never `beams[0]`, because
//     the original's own lower bound is 1.
//   * The spawn point is `beam.LaserBeam.Origin + beam.LaserBeam.Direction.normalized *
//     beam.MaxBeamLength` wrapped in `Offset.OverridePosition`, and `Offset.GetPosition` returns an
//     override verbatim. `AIBeamShooter.FireBeam` writes `Direction` as a 10x-magnitude vector
//     (`DegreesToVector(clampedAngle) * 10f`), which is exactly why the original normalizes it; this
//     driver reads the beam's own live values and never re-derives the direction from an angle.
//   * `Fire(Offset, new LaserBullet())` passes neither a Direction nor a Speed, so the child is born
//     with `Direction = 0f` and `Speed = 0f` -- it sits on the beam tip.
//   * LaserBullet.Top() (:11-17) is `Projectile.IgnoreTileCollisionsFor(1.25f); yield return Wait(60);
//     Direction = base.AimDirection; ChangeSpeed(new Speed(11f), 30);` -- the dwell is the ticket's
//     subject, and `AimDirection` is `(BulletManager.PlayerPosition() - Position).ToAngle()` read at
//     the instant the Wait ends, i.e. against the position BEFORE that tick's step.
//   * The real producer of the volley is MetalGearRatBeamsBehavior: `Fire()` (:257) sets each
//     shooter's `MaxBeamLength` from the random target, calls `StartFiringLaser`, then initializes
//     `m_bulletSource` with the prefab's own configured `BulletScript` selector; `ContinuousUpdate()`
//     (:154) rewrites every shooter's `LaserAngle`/`MaxBeamLength` from the moving target every
//     frame. This driver invokes the real `Fire()` and pumps the real `ContinuousUpdate()` at the
//     engine's own per-frame point, so the beams, the bank and the root script are the originals;
//     nothing here creates a beam, a bullet, or a spawn position.
//
// Timing, derived from Bullet.Task.Tick and Bullet.DoTick and asserted rather than absorbed:
//   * `Wait(d)` yields d and `Task.Tick` stores `m_wait = d - 1`, so the root's `Wait(25)` makes one
//     Fire every 25 root ticks and the first Fire runs on the root's 26th DoTick, where the root's
//     Tick still reads 25. The recorded per-invocation spawn ticks are therefore spaced by exactly
//     25 and the first is 25.
//   * The child's `Wait(60)` sets `m_wait = 59` on its first DoTick, so the bullet is still for its
//     whole first 60 DoTicks and the turn + acceleration run on DoTick 61: the sampled `Tick` at the
//     turn is 61 for every node, and `ChangeSpeedTask` adds `11/30` per tick for 30 ticks, so the
//     speed reaches 11 on tick 90. Both are asserted per node from the real series.
//
// Honest coverage gaps (stated here so a later reader does not have to guess):
//   * `Random.Range(1, beams.Length)` is never observed directly -- which shooter is picked is
//     private to the root script. What is asserted is stronger and real: the spawned bullet's
//     position is compared against EVERY live shooter's own endpoint at the fire instant, and the
//     count of matches and the distinct-match distance are published, so a spawn that came from
//     nowhere, or from a shooter that was not firing, is visible instead of absorbed.
//   * Only one invocation is live at a time, so a LaserBullet whose spawn cannot be attributed to
//     the invocation in flight is counted as unbound rather than guessed into one.
//   * The prefab, the bank entry, the beam prefab, the sprite and the component inventory are read
//     from the object the runtime really produced. No GUID, bank key or prefab name is written here
//     as a stand-in for the discovered value.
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
    private const string MetalGearRatLaserInstanceId = "metalgearrat-laser-hold";
    private const int MetalGearRatLaserIssueId = 68;
    private const string MetalGearRatLaserProjectileId = "PRJ-BOSS-METALGEARRAT-LASER-BULLET";
    private const string MetalGearRatLaserTestId = "metalgearrat-laser-tip-bullet";

    // Root Top() (decompiled/MetalGearRatLaserBullets1.cs:22-39).
    private const int MetalGearRatLaserSpawnIntervalTicks = 25;
    // `Random.Range(1, beams.Length)` needs at least two shooters to be a non-degenerate pick, and the
    // original dereferences `specificBeamShooters[0]` when it decides the attack is over.
    private const int MetalGearRatLaserMinimumBeams = 2;
    // The root's first Fire runs on its 26th DoTick, at which its Tick still reads 25.
    private const int MetalGearRatLaserFirstSpawnTick = MetalGearRatLaserSpawnIntervalTicks;
    // The ticket's cadence claim needs at least two deltas inside ONE invocation, so a usable
    // invocation must carry three real spawns. That needs the prefab's own firingTime to outlive
    // 3 * 25 = 75 ticks = 1.25s; the floor below is that bound with a small margin.
    private const int MetalGearRatLaserMinimumSpawnsPerInvocation = 3;
    private const float MetalGearRatLaserMinimumFiringTime = 1.5f;

    // LaserBullet.Top() (decompiled/MetalGearRatLaserBullets1.cs:11-17).
    private const int MetalGearRatLaserDwellTicks = 60;
    private const float MetalGearRatLaserTunedSpeed = 11f;
    private const int MetalGearRatLaserRampTicks = 30;
    private const float MetalGearRatLaserTileIgnoreSeconds = 1.25f;
    // The Wait(60) ends on DoTick 61, so the turn and the first acceleration step share that tick.
    private const int MetalGearRatLaserTurnTick = MetalGearRatLaserDwellTicks + 1;
    private const int MetalGearRatLaserRampEndTick = MetalGearRatLaserTurnTick + MetalGearRatLaserRampTicks - 1;

    // Tolerances. The speed series is written by the engine as exact float additions of 11/30, the
    // aim angle is the original's own ToAngle of two live positions, and the position is the script's
    // own repeated accumulation, so these absorb float rounding (measured to stay under 1e-4 over
    // 600 steps) and never an interpretation.
    private const float MetalGearRatLaserSpeedTolerance = .01f;
    private const float MetalGearRatLaserAngleTolerance = .01f;
    private const float MetalGearRatLaserAimTolerance = .02f;
    private const float MetalGearRatLaserPositionTolerance = .05f;
    private const float MetalGearRatLaserEndpointTolerance = .001f;
    private const float MetalGearRatLaserStationaryTolerance = .0005f;

    private const float MetalGearRatLaserRoundSeconds = 20f;
    private const float MetalGearRatLaserTailSeconds = 6f;
    private const int MetalGearRatLaserMaxRounds = 32;
    private const int MetalGearRatLaserInFireCaptureLimit = 3;
    private const float MetalGearRatLaserInFireCaptureSpacing = 10f;

    // Bounds. Each is derived from the real worst case and each drop is routed into the unobserved
    // machinery below; raising a number is never the fix.
    //
    // MetalGearRatLaserMaximumNodes. One invocation fires ONE LaserBullet per 25 root ticks, and a
    // round may only stay open while the prefab's own beams are firing plus a bounded tail, so a
    // single round cannot exceed MetalGearRatLaserMaximumSpawnsPerRound = 64 spawns (64 * 25 = 1600
    // ticks = 26.7s of continuous fire, more than twice the longest round this driver runs). The
    // wrapper admits at most 64 groups (-Groups ValidateRange(1,64)), so the worst admitted run
    // records at most 64 * 64 = 4096 nodes. 8192 = 2 * 4096 is that worst case with the stated
    // factor-of-two margin, which also covers a client's replica table for the same run.
    private const int MetalGearRatLaserMaximumNodes = 8192;
    private const int MetalGearRatLaserMaximumSpawnsPerRound = 64;
    // MetalGearRatLaserMaximumSamples, per node. A LaserBullet is still for its 60-tick dwell and
    // then accelerates to 11 u/s, so its longest possible straight flight in this ticket's fixture
    // arena (ProjectileInstanceArenaPlan.RoomWidth x RoomHeight = 40 x 30 cells, i.e. a 50-unit
    // diagonal) is 60 + ceil(50 / (11/60)) = 60 + 273 = 333 ticks. 600 = ceil(333 * 1.8) covers that
    // with margin and still bounds the published series.
    private const int MetalGearRatLaserMaximumSamples = 600;
    // MetalGearRatLaserMaximumBeams. The candidate list is the bank's own component array; a boss
    // carrying more than 16 beam shooters on its bank object is not this ticket's shape, and any
    // surplus is counted and published instead of silently truncated.
    private const int MetalGearRatLaserMaximumBeams = 16;
    // A client's replica table: same 4096-node worst case as the authority, doubled for margin, and
    // a per-replica position series bounded by the same 600-tick flight as the authority's.
    private const int MetalGearRatLaserRemoteMaximumIds = MetalGearRatLaserMaximumNodes;
    private const int MetalGearRatLaserRemoteMaximumSamples = MetalGearRatLaserMaximumSamples;

    private bool MetalGearRatLaserMode
    {
        get { return String.Equals(projectileInstanceId, MetalGearRatLaserInstanceId, StringComparison.Ordinal); }
    }

    private sealed class MetalGearRatLaserBeamCandidate
    {
        public int index, firing;
        public float originX, originY, directionX, directionY, maxLength;
        public float endpointX, endpointY, distance;
        public float approximateDistance, beamRange;
        public bool beamPresent;
        public string beamType, beamName, beamPrefab;
    }

    private sealed class MetalGearRatLaserSample
    {
        public int tick, localTick;
        public float x, y, direction, speed, along, expectedAlong, speedResidual;
        public bool tileCollides;
    }

    private sealed class MetalGearRatLaserNode
    {
        public Bullet bullet;
        public Projectile projectile;
        public MetalGearRatLaserInvocation invocation;
        public readonly List<MetalGearRatLaserSample> motion = new List<MetalGearRatLaserSample>();
        // Identity really read off the live objects.
        public string bankKey, bankEntryName, prefab, sprite, material, components, rootTransform;
        public string beamKeys, termination, nativeTermination;
        public int ordinal, invocationIndex, spriteId, fireTick = -1, spawnTick = -1, endTick = -1;
        public uint worldId;
        public float spawnDirection, spawnSpeed, damage, width, height;
        public Vector2 spawnPosition;
        public bool hitsPlayer, rendererEnabled;
        public bool tileCollisionIgnored, tileCollisionRestored;
        public int ignoreTick = -1, ignoreEndTick = -1, ignoreCalls, ignoreWrongArgument;
        public float ignoreSeconds = float.NaN;
        // The endpoint comparison, per live shooter, at the fire instant.
        public readonly List<MetalGearRatLaserBeamCandidate> candidates = new List<MetalGearRatLaserBeamCandidate>();
        public int candidateCount, candidatesDropped, endpointMatches, endpointFiringMatches, endpointBestIndex = -1;
        public float endpointBestResidual = float.NaN, endpointSecondBestDistance = float.NaN;
        // The dwell / turn / ramp series.
        public int firstSampledTick = -1, lastSampledTick = -1, samples, sampledTicks;
        public int turnTick = -1, rampEndTick = -1, firstMoveTick = -1;
        // The ramp outcome, classified from the node's own recorded series: finished on tick 90, or
        // ended early by the original's own native termination after the turn. Both flags are
        // published so the wrapper scores the same distinction the driver does.
        public bool rampCompleted, endedEarly;
        public float aimResidual = float.NaN, aimExpected, aimActual, aimPlayerX, aimPlayerY, aimPreMoveX, aimPreMoveY;
        public int moveBad, speedBad, directionEarlyBad, positionBad, nonFinite, dwellSamples;
        public int onScreenSamples, screenSamples, firstOnScreenTick = -1, lastOnScreenTick = -1;
        public bool cameraSampled, cameraAvailable;
        public float cameraOrthographicSize, cameraAspect;
        public Vector3 cameraPosition;
        // #68 measurement (evidence-only): frame/UTC/seconds stamps for this node's hold. These are
        // published only; no existing check reads them.
        public int spawnFrame = -1, turnFrame = -1, firstMoveFrame = -1, endFrame = -1, firstOnScreenFrame = -1;
        public long spawnUtcTicks, firstOnScreenUtcTicks;
        public float spawnSeconds = -1f, turnSeconds = -1f, firstOnScreenSeconds = -1f;
    }

    private sealed class MetalGearRatLaserInvocation
    {
        public int round, seed, fireRootTick = -1;
        public int nodes, firstSpawnTick = -1, lastSpawnTick = -1, spawnTicksDropped;
        public int beamCount, beamShootersStarted, beamShootersStopped;
        public float firingTime, attackSeconds;
        public bool beamsStarted, beamsStopped, selfStopped, usable;
        public string failure;
        public readonly List<int> spawnTicks = new List<int>();
        public readonly List<MetalGearRatLaserNode> nodeList = new List<MetalGearRatLaserNode>();
        // #68 measurement (evidence-only): frame/UTC/seconds stamps for this invocation's beam hold.
        public int fireFrame = -1, holdFirstFrame = -1, holdLastFrame = -1, holdFrames, holdMaxActiveBeams, beamObjectsMax;
        public int firstSpawnFrame = -1, lastSpawnFrame = -1;
        public long fireUtcTicks, holdFirstUtcTicks;
        public float holdStartAt = -1f, holdEndAt = -1f, holdStartSeconds = -1f, holdEndSeconds = -1f;
    }

    // #283 (fixture-only): one watched PlayerController inside the shared fixture-health window.
    // The window itself is the survivability fix: it raises EVERY PlayerController this process has,
    // because a co-op client's own second seat is not PrimaryPlayer and the game re-applies real health
    // on a floor/session reset. This watch adds observation only, never a second health policy: the drop
    // accounting is read from HealthHaver.OnHealthChanged instead of a per-frame sample, because the
    // shared top-up runs earlier in the same frame than this fixture's observer and would hide every drop.
    private sealed class MetalGearRatLaserHealthWatch
    {
        public PlayerController player;
        public HealthHaver.OnHealthChangedEvent handler;
        public string name;
        public int index, isPrimary, isGhost;
        public float originalMaximum = -1f, originalHealth = -1f, observedMaximum = -1f;
        public float health = -1f, armor, minHealth = -1f, maximumDrop;
        public int samples, events, armorDropFrames, downCount, firstDownFrame = -1;
        public float firstDownSeconds = -1f;
        public long firstDownUtcTicks;
        public bool aliveAtEnd;
    }

    private readonly Dictionary<Bullet, MetalGearRatLaserNode> metalGearRatLaserNodes =
        new Dictionary<Bullet, MetalGearRatLaserNode>();
    private readonly Dictionary<Projectile, MetalGearRatLaserNode> metalGearRatLaserByProjectile =
        new Dictionary<Projectile, MetalGearRatLaserNode>();
    private readonly List<MetalGearRatLaserNode> metalGearRatLaserNodeList = new List<MetalGearRatLaserNode>();
    private readonly List<MetalGearRatLaserInvocation> metalGearRatLaserInvocations =
        new List<MetalGearRatLaserInvocation>();
    private readonly List<Dictionary<string, object>> metalGearRatLaserChecks =
        new List<Dictionary<string, object>>();
    private readonly List<string> metalGearRatLaserBankScan = new List<string>();
    private MetalGearRatLaserInvocation metalGearRatLaserCurrent;
    private List<MetalGearRatLaserBeamCandidate> metalGearRatLaserFireCandidates;
    private AIActor metalGearRatLaserActor;
    private AIActor metalGearRatLaserPrefabToSpawn;
    private AIBulletBank metalGearRatLaserBank;
    private MetalGearRatBeamsBehavior metalGearRatLaserBehavior;
    private AIBeamShooter[] metalGearRatLaserBankShooters;
    private string metalGearRatLaserMatchedEntry, metalGearRatLaserHarnessReason;
    private string metalGearRatLaserScriptName, metalGearRatLaserBankName, metalGearRatLaserActorName;
    private string metalGearRatLaserBeamPrefab, metalGearRatLaserBeamComponents, metalGearRatLaserBeamType;
    private int metalGearRatLaserBankMatches, metalGearRatLaserBankScanned, metalGearRatLaserBankNoHealth;
    private int metalGearRatLaserBankNoBehavior, metalGearRatLaserBankWrongScript, metalGearRatLaserBankFewBeams;
    private int metalGearRatLaserBankShooterMismatch;
    private bool metalGearRatLaserRunning, metalGearRatLaserMotion, metalGearRatLaserValidated;
    private bool metalGearRatLaserPassed, metalGearRatLaserHarnessFailed, metalGearRatLaserUncovered;
    private readonly List<string> metalGearRatLaserUncoveredItems = new List<string>();
    private int metalGearRatLaserUnbound, metalGearRatLaserDuplicates, metalGearRatLaserSeedsTried;
    private int metalGearRatLaserNodesDropped, metalGearRatLaserSamplesDropped, metalGearRatLaserBeamsDropped;
    private float metalGearRatLaserStarted, metalGearRatLaserObservedSeconds;
    // #287: the only run-level mirror, the tile-restore three-way ledger. It is accumulated across all
    // kept invocations (MetalGearRatLaserValidateInvocation runs once per invocation), so it is a sum,
    // never the last invocation's value. -1 means the observation does not apply to this peer (the
    // client), not "zero nodes"; a measured authority run starts at 0 and adds one per node below.
    private int metalGearRatLaserTileRestoreSeen = -1, metalGearRatLaserTileRestoreMissing = -1;
    private int metalGearRatLaserTileRestoreInvalid = -1;
    // Per-node counters (turnTick/rampEndTick/ignoreCalls/tileCollisionRestored) are the real ones and
    // are published on each node row; apart from the #287 restore ledger above, no run-level mirror of
    // them is kept here, because an aggregate that is declared but never populated reads as a counted
    // total to a later reader.

    private readonly Dictionary<string, List<Dictionary<string, object>>> metalGearRatLaserGroups =
        new Dictionary<string, List<Dictionary<string, object>>>();
    private readonly List<string> metalGearRatLaserUnobserved = new List<string>();
    private readonly List<string> metalGearRatLaserGroupOrder =
        new List<string>(new string[] { "objectExists", "screenVisible", "peersSync", "performance" });
    private readonly List<Dictionary<string, object>> metalGearRatLaserRemoteRows =
        new List<Dictionary<string, object>>();
    private readonly List<uint> metalGearRatLaserHostIds = new List<uint>();
    private int metalGearRatLaserRemoteReceived, metalGearRatLaserRemoteMissingProjectile;
    private int metalGearRatLaserRemoteMissingSprite, metalGearRatLaserRemoteRendererDisabled;
    private int metalGearRatLaserRemoteOnScreen, metalGearRatLaserRemoteSampled;
    private int metalGearRatLaserRemoteRowsDropped, metalGearRatLaserRemoteIdsDropped;
    private int metalGearRatLaserNonFiniteMeasurements;
    private int metalGearRatLaserWindowFrames, metalGearRatLaserWindowBulletFrames, metalGearRatLaserWindowPeakBullets;
    private bool metalGearRatLaserVolleyCoveredWindow;
    private readonly List<Dictionary<string, object>> metalGearRatLaserInFireCaptures =
        new List<Dictionary<string, object>>();
    private float metalGearRatLaserNextCaptureAt;
    private bool metalGearRatLaserSawRoomCameraCertificate;
    private int metalGearRatLaserCameraFixtureFrames, metalGearRatLaserCameraNativeFrames;
    // The beam's own on-screen evidence, sampled per frame while the beams are really firing. The old
    // read happened at validation time, after the behaviour had already stopped its beams, so it could
    // only ever report zero: the timing was the bug, not the predicate.
    private int metalGearRatLaserBeamOnScreenSamples, metalGearRatLaserBeamSampledFrames;
    private bool metalGearRatLaserCaptureRequested;
    private int metalGearRatLaserCaptureFailed;
    // #68 measurement (evidence-only): the run-level beam-hold ledger, the time anchors and the
    // local player's health/armor hit accounting. None of these fields is read by an existing check.
    private int metalGearRatLaserHoldFrames, metalGearRatLaserHoldMaxActiveBeams, metalGearRatLaserBeamObjectsMax;
    private int metalGearRatLaserHoldFirstFrame = -1, metalGearRatLaserHoldLastFrame = -1;
    private int metalGearRatLaserHoldOnScreenFrames;
    private int metalGearRatLaserIdleFrame = -1;
    private float metalGearRatLaserIdleAt = -1f;
    private long metalGearRatLaserIdleUtcTicks, metalGearRatLaserPhase2StartUtcTicks;
    private int metalGearRatLaserPhase2FirstFrame = -1;
    private float metalGearRatLaserPhase2FirstSeconds = -1f;
    private float metalGearRatLaserHealthStart = -1f, metalGearRatLaserHealthEnd = -1f;
    private float metalGearRatLaserArmorStart = -1f, metalGearRatLaserArmorEnd = -1f;
    // #283 (fixture-only): the watched players of the shared fixture-health window plus the survival
    // window this entry publishes. Evidence only: no check reads these, so the #68 / #281 frozen check
    // counts (A 149 / B 13) stay exactly what they were.
    private readonly List<MetalGearRatLaserHealthWatch> metalGearRatLaserHealthWatches =
        new List<MetalGearRatLaserHealthWatch>();
    private bool metalGearRatLaserFixtureHealthArmed;
    private float metalGearRatLaserPlayerMinHealth = -1f, metalGearRatLaserPlayerMaximumDrop;
    private int metalGearRatLaserPlayerDeaths, metalGearRatLaserFirstDownFrame = -1;
    private float metalGearRatLaserFirstDownSeconds = -1f;
    private long metalGearRatLaserFirstDownUtcTicks, metalGearRatLaserSurvivalWindowEndUtcTicks;
    private int metalGearRatLaserPlayerHitEvents, metalGearRatLaserHealthSamples;
    private int metalGearRatLaserHitEventFramesPhase2, metalGearRatLaserHitEventFramesTail;
    private float metalGearRatLaserPlayerMinDrop = -1f, metalGearRatLaserPlayerTotalDrop;
    private float metalGearRatLaserPlayerWeightedDropTotal, metalGearRatLaserHealthDropTotal, metalGearRatLaserArmorDropTotal;
    private float metalGearRatLaserHealthDropPhase2, metalGearRatLaserHealthDropTail;
    private float metalGearRatLaserArmorDropPhase2, metalGearRatLaserArmorDropTail;
    private bool metalGearRatLaserHealthStartCaptured, metalGearRatLaserHealthEndCaptured;
    // #282v (fixture-only, default OFF): force ONE down of the client seat at
    // ETGM_FIXTURE_FORCE_DOWN_SECONDS after the measured window opened, through the game's own death
    // entry; no product file, damage, collision or authority flag changes.
    private static readonly bool MetalGearRatLaserForceDown =
        Environment.GetEnvironmentVariable("ETGM_FIXTURE_FORCE_DOWN") == "1";
    private static readonly string MetalGearRatLaserForceDownSecondsRaw =
        Environment.GetEnvironmentVariable("ETGM_FIXTURE_FORCE_DOWN_SECONDS");
    private static readonly float MetalGearRatLaserForceDownSeconds =
        MetalGearRatLaserForceDownSecondsFromEnvironment();
    // -1 is the "requested but missing/invalid" sentinel: setup turns it into a harness failure.
    private static float MetalGearRatLaserForceDownSecondsFromEnvironment()
    {
        float value;
        if (string.IsNullOrEmpty(MetalGearRatLaserForceDownSecondsRaw)) return -1f;
        return float.TryParse(MetalGearRatLaserForceDownSecondsRaw, NumberStyles.Float,
            CultureInfo.InvariantCulture, out value) && value >= 5f && value <= 80f ? value : -1f;
    }
    private bool metalGearRatLaserForceDownFired, metalGearRatLaserForceDownVerified;
    private bool metalGearRatLaserForceDownClearing;
    private float metalGearRatLaserForceDownAtSeconds = -1f, metalGearRatLaserForceDownDownedSeconds = -1f;
    private float metalGearRatLaserForceDownHealthBefore = -1f, metalGearRatLaserForceDownHealthAfter = -1f;
    private float metalGearRatLaserForceDownArmorBefore = -1f, metalGearRatLaserForceDownArmorAfter = -1f;
    private long metalGearRatLaserForceDownUtcTicks;
    private int metalGearRatLaserForceDownFrame = -1, metalGearRatLaserForceDownVerifyFrame = -1;
    private int metalGearRatLaserForceDownIsDead = -1, metalGearRatLaserForceDownLocalDowned = -1;
    private int metalGearRatLaserForceDownApplied = -1, metalGearRatLaserForceDownPlayerGhost = -1;
    private int metalGearRatLaserForceDownPreventAllDamageBefore = -1;
    private string metalGearRatLaserForceDownOutcome = "disabled";
    private string metalGearRatLaserActorGuid;
    // #68 H2 (evidence-only): the bounded three-layer scene/pool scan. The attribution layer is
    // BasicBeamController; the diagnostic layer also counts the BeamController base type so a
    // non-basic beam cannot hide inside the "no BasicBeamController" reading.
    private int metalGearRatLaserSceneActorCount, metalGearRatLaserSceneActorLive, metalGearRatLaserSceneActorPooled, metalGearRatLaserSceneActorAssets;
    private int metalGearRatLaserSceneBossActorCount, metalGearRatLaserSceneBossActorGuidMatch;
    private int metalGearRatLaserSceneBossBeamShooterComponents, metalGearRatLaserSceneBossBeamShooterComponentsSum;
    private int metalGearRatLaserSceneBossShootersWithLaserBeam, metalGearRatLaserSceneBossShootersFiring;
    private int metalGearRatLaserSceneActorWithShooters;
    private int metalGearRatLaserSceneShooterLive, metalGearRatLaserSceneShooterPooled, metalGearRatLaserSceneShooterAssets;
    private int metalGearRatLaserSceneBeamLive, metalGearRatLaserSceneBeamPooled, metalGearRatLaserSceneBeamAssets;
    private int metalGearRatLaserSceneAllBeamLive, metalGearRatLaserSceneAllBeamPooled, metalGearRatLaserSceneAllBeamAssets;
    private int metalGearRatLaserSceneBeamRenderers, metalGearRatLaserSceneBeamMaxLive;
    private int metalGearRatLaserSceneBeamFirstFrame = -1, metalGearRatLaserSceneBeamLastFrame = -1;
    private int metalGearRatLaserSceneBeamScans, metalGearRatLaserSceneBeamLoadScans;
    private bool metalGearRatLaserSceneBeamAvailable, metalGearRatLaserABeamControlScanned;
    private string metalGearRatLaserSceneBeamFailure;
    private float metalGearRatLaserSceneBeamAt = -1f, metalGearRatLaserSceneBeamScanMs;
    private int metalGearRatLaserBankShootersWithLaserBeam = -1, metalGearRatLaserBankShootersFiring = -1;
    private bool metalGearRatLaserABankControlCaptured;
    private readonly List<string> metalGearRatLaserSceneActorNames = new List<string>();
    private readonly List<string> metalGearRatLaserSceneBeamTypes = new List<string>();
    private string metalGearRatLaserGroup = "objectExists";

    // The original's own private entry points. They are invoked, never reimplemented: `Fire` is the
    // behaviour's real start (it is what sets MaxBeamLength, starts the beams and initializes the
    // real BulletScriptSource with the prefab's own selector) and `StopLasers` is its real teardown.
    private static readonly MethodInfo MetalGearRatLaserFireMethod =
        AccessTools.Method(typeof(MetalGearRatBeamsBehavior), "Fire");
    private static readonly MethodInfo MetalGearRatLaserStopLasersMethod =
        AccessTools.Method(typeof(MetalGearRatBeamsBehavior), "StopLasers");

    private void InstallMetalGearRatLaserDiagnostics(Harmony observation)
    {
        if (!MetalGearRatLaserMode) return;
        metalGearRatLaserMotion =
            String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
        // The Fire prefix is the only place the root script's own Tick is readable at the instant it
        // spawns, and it is also where every live shooter's real endpoint can be read before the
        // child object exists.
        observation.Patch(AccessTools.Method(typeof(Bullet), "Fire",
                new Type[] { typeof(Offset), typeof(Direction), typeof(Speed), typeof(Bullet) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MetalGearRatLaserBeforeFire"));
        // The dwell's first line, recorded so the 1.25s argument is asserted and not assumed.
        observation.Patch(AccessTools.Method(typeof(Projectile), "IgnoreTileCollisionsFor",
                new Type[] { typeof(float) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MetalGearRatLaserBeforeIgnoreTileCollisions"));
        observation.Patch(AccessTools.Method(typeof(AIBulletBank), "DestroyBullet",
                new Type[] { typeof(Bullet), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MetalGearRatLaserBeforeVanish"));
        observation.Patch(AccessTools.Method(typeof(BulletScriptBehavior), "HandleBulletDestruction",
                new Type[] { typeof(Bullet.DestroyType), typeof(SpeculativeRigidbody), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(RealPlayProbe), "MetalGearRatLaserBeforeTermination"));
        // The per-tick series. The postfix reads the script's own output for that tick and nothing
        // else, and it is frame-rate independent because the tick number is Bullet.Tick itself.
        observation.Patch(AccessTools.Method(typeof(Bullet), "DoTick"),
            postfix: new HarmonyMethod(typeof(RealPlayProbe), "MetalGearRatLaserAfterTick"));
    }

    // Which LaserBullet a fire belongs to is read from the object the runtime really produced, so an
    // unbound spawn is counted instead of being attributed to whichever invocation happens to be open.
    public static void MetalGearRatLaserBeforeFire(Bullet __instance)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metalGearRatLaserRunning) return;
        if (__instance == null || __instance.GetType() != typeof(MetalGearRatLaserBullets1)) return;
        p.metalGearRatLaserCurrentRootTick = __instance.Tick;
        // The drop total is read before and after this fire so the node row carries the beams THIS
        // fire lost, not the run's running total repeated on every later node.
        int beamsDroppedBefore = p.metalGearRatLaserBeamsDropped;
        p.metalGearRatLaserFireCandidates = p.MetalGearRatLaserBeamEndpoints();
        p.metalGearRatLaserFireBeamsDropped = p.metalGearRatLaserBeamsDropped - beamsDroppedBefore;
    }

    private int metalGearRatLaserCurrentRootTick = -1;
    private int metalGearRatLaserFireBeamsDropped;

    // The live beam object the original's spawn point is defined against, read once while the beams
    // are really up. Nothing here is written as a stand-in: every value comes off the BeamController
    // the runtime produced, and the fields stay null if no shooter carried one.
    private void MetalGearRatLaserCaptureBeamIdentity()
    {
        if (metalGearRatLaserBeamType != null || metalGearRatLaserBankShooters == null) return;
        for (int i = 0; i < metalGearRatLaserBankShooters.Length; i++)
        {
            AIBeamShooter shooter = metalGearRatLaserBankShooters[i];
            if (shooter == null || shooter.LaserBeam == null) continue;
            BeamController beam = shooter.LaserBeam;
            metalGearRatLaserBeamType = beam.GetType().FullName;
            metalGearRatLaserBeamPrefab = beam.projectile == null ? null : beam.projectile.name;
            List<string> parts = new List<string>();
            foreach (Component component in beam.GetComponents<Component>())
                if (component != null) parts.Add(component.GetType().FullName);
            metalGearRatLaserBeamComponents = String.Join(";", parts.ToArray());
            Log("METALGEARRAT-LASER beam identity type=" + metalGearRatLaserBeamType
                + " prefab=" + metalGearRatLaserBeamPrefab + " components=" + metalGearRatLaserBeamComponents);
            return;
        }
    }

    private List<MetalGearRatLaserBeamCandidate> MetalGearRatLaserBeamEndpoints()
    {
        List<MetalGearRatLaserBeamCandidate> rows = new List<MetalGearRatLaserBeamCandidate>();
        if (metalGearRatLaserBankShooters == null) return rows;
        for (int i = 0; i < metalGearRatLaserBankShooters.Length; i++)
        {
            if (rows.Count >= MetalGearRatLaserMaximumBeams) { metalGearRatLaserBeamsDropped += metalGearRatLaserBankShooters.Length - i; break; }
            AIBeamShooter shooter = metalGearRatLaserBankShooters[i];
            MetalGearRatLaserBeamCandidate row = new MetalGearRatLaserBeamCandidate();
            row.index = i;
            if (shooter == null) { row.beamPresent = false; rows.Add(row); continue; }
            row.firing = shooter.IsFiringLaser ? 1 : 0;
            row.maxLength = shooter.MaxBeamLength;
            BeamController beam = shooter.LaserBeam;
            if (beam == null) { row.beamPresent = false; rows.Add(row); continue; }
            row.beamPresent = true;
            row.beamType = beam.GetType().FullName;
            row.beamName = beam.name;
            row.originX = beam.Origin.x;
            row.originY = beam.Origin.y;
            row.directionX = beam.Direction.x;
            row.directionY = beam.Direction.y;
            // The original's own expression, evaluated on the beam's own live values.
            Vector2 unit = beam.Direction.normalized;
            Vector2 endpoint = beam.Origin + unit * shooter.MaxBeamLength;
            row.endpointX = endpoint.x;
            row.endpointY = endpoint.y;
            row.distance = unit.magnitude;
            BasicBeamController basic = beam as BasicBeamController;
            row.approximateDistance = basic == null ? float.NaN : basic.ApproximateDistance;
            row.beamRange = beam.projectile == null || beam.projectile.baseData == null
                ? float.NaN : beam.projectile.baseData.range;
            row.beamPrefab = beam.projectile == null ? null : beam.projectile.name;
            rows.Add(row);
        }
        return rows;
    }

    public static void MetalGearRatLaserBeforeIgnoreTileCollisions(Projectile __instance, float time)
    {
        RealPlayProbe p = instance;
        if (p == null || !p.metalGearRatLaserRunning || __instance == null) return;
        MetalGearRatLaserNode node;
        if (!p.metalGearRatLaserByProjectile.TryGetValue(__instance, out node)) return;
        node.ignoreCalls++;
        if (node.ignoreTick < 0) node.ignoreTick = node.bullet == null ? 0 : node.bullet.Tick;
        node.ignoreSeconds = time;
        if (Mathf.Abs(time - MetalGearRatLaserTileIgnoreSeconds) > .0001f) node.ignoreWrongArgument++;
    }

    public static void MetalGearRatLaserBeforeVanish(Bullet deadBullet)
    {
        if (instance != null) instance.RecordMetalGearRatLaserTermination(deadBullet, "script_vanish");
    }

    public static void MetalGearRatLaserBeforeTermination(BulletScriptBehavior __instance, Bullet.DestroyType destroyType)
    {
        if (instance != null && __instance != null)
            instance.RecordMetalGearRatLaserTermination(__instance.bullet, "native_termination:" + destroyType);
    }

    private void RecordMetalGearRatLaserTermination(Bullet bullet, string reason)
    {
        MetalGearRatLaserNode node;
        if (!metalGearRatLaserRunning || bullet == null
            || !metalGearRatLaserNodes.TryGetValue(bullet, out node)) return;
        RefreshMetalGearRatLaserId(node);
        if (reason != null && reason.StartsWith("native_termination:", StringComparison.Ordinal))
        {
            node.nativeTermination = reason.Substring("native_termination:".Length);
            node.termination = reason;
        }
        if (node.endTick < 0)
        {
            node.endTick = bullet.Tick;
            node.endFrame = Time.frameCount;
            if (node.termination == null) node.termination = reason;
        }
    }

    private void OnMetalGearRatLaserSpawned(Bullet bullet, Projectile projectile)
    {
        if (!metalGearRatLaserRunning || bullet == null || projectile == null) return;
        if (metalGearRatLaserNodes.ContainsKey(bullet)) { metalGearRatLaserDuplicates++; return; }
        // The ticket is a property of the original's own LaserBullet, so any other bank spawn is
        // counted as unbound rather than folded into the ticket's nodes.
        if (bullet.GetType() != typeof(MetalGearRatLaserBullets1.LaserBullet)) { metalGearRatLaserUnbound++; return; }
        MetalGearRatLaserInvocation invocation = metalGearRatLaserCurrent;
        if (invocation == null) { metalGearRatLaserUnbound++; return; }
        if (metalGearRatLaserNodeList.Count >= MetalGearRatLaserMaximumNodes)
        {
            // A dropped node is an observation this peer was required to take and did not: it is
            // counted on its own so MetalGearRatLaserGroupObject can name it.
            metalGearRatLaserNodesDropped++;
            return;
        }
        AIBulletBank.Entry bankEntry = metalGearRatLaserBank == null ? null : metalGearRatLaserBank.GetBullet(bullet.BankName);
        List<string> components = new List<string>();
        foreach (Component component in projectile.GetComponents<Component>())
            if (component != null) components.Add(component.GetType().FullName);
        MetalGearRatLaserNode node = new MetalGearRatLaserNode();
        node.bullet = bullet;
        node.projectile = projectile;
        node.invocation = invocation;
        node.ordinal = metalGearRatLaserNodeList.Count;
        node.invocationIndex = invocation.nodeList.Count;
        node.bankKey = bullet.BankName;
        node.bankEntryName = bankEntry == null ? null : bankEntry.Name;
        node.prefab = bankEntry == null || bankEntry.BulletObject == null ? null : bankEntry.BulletObject.name;
        node.sprite = projectile.sprite == null ? null : projectile.sprite.name;
        node.spriteId = projectile.sprite == null ? 0 : projectile.sprite.spriteId;
        node.material = projectile.sprite == null || projectile.sprite.renderer == null
            || projectile.sprite.renderer.sharedMaterial == null ? null : projectile.sprite.renderer.sharedMaterial.name;
        node.width = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.x;
        node.height = projectile.sprite == null ? 0f : projectile.sprite.GetBounds().size.y;
        node.components = String.Join(";", components.ToArray());
        node.rootTransform = bullet.RootTransform == null ? null : bullet.RootTransform.name;
        node.damage = projectile.baseData == null ? 0f : projectile.baseData.damage;
        node.hitsPlayer = projectile.collidesWithPlayer;
        node.rendererEnabled = projectile.sprite != null && projectile.sprite.renderer != null
            && projectile.sprite.renderer.enabled;
        node.spawnPosition = bullet.Position;
        node.spawnDirection = bullet.Direction;
        node.spawnSpeed = bullet.Speed;
        node.spawnTick = bullet.Tick;
        node.spawnFrame = Time.frameCount;
        node.spawnUtcTicks = DateTime.UtcNow.Ticks;
        node.spawnSeconds = Time.realtimeSinceStartup - projectileCaseStarted;
        if (invocation != null)
        {
            if (invocation.firstSpawnFrame < 0) invocation.firstSpawnFrame = node.spawnFrame;
            invocation.lastSpawnFrame = node.spawnFrame;
        }
        node.fireTick = metalGearRatLaserCurrentRootTick;
        // Birth-instant snapshot only: this runs in the bank's spawn callback, before the child script's
        // first DoTick, and LaserBullet.Top() only then calls IgnoreTileCollisionsFor(1.25). The flag is
        // therefore false by construction and is excluded from the restore accounting (see the three-way
        // restoreSeen/restoreMissing/restoreInvalid split in MetalGearRatLaserValidateInvocation).
        node.tileCollisionIgnored = projectile.specRigidbody != null && !projectile.specRigidbody.CollideWithTileMap;
        node.candidatesDropped = metalGearRatLaserFireBeamsDropped;
        // The endpoint comparison: every live shooter's own expression, against the position the
        // original's Offset.OverridePosition wrote verbatim.
        List<MetalGearRatLaserBeamCandidate> candidates = metalGearRatLaserFireCandidates;
        List<string> beamKeys = new List<string>();
        float best = float.MaxValue, second = float.MaxValue;
        int bestIndex = -1, matches = 0, firingMatches = 0;
        if (candidates != null)
        {
            node.candidateCount = candidates.Count;
            for (int i = 0; i < candidates.Count; i++)
            {
                MetalGearRatLaserBeamCandidate candidate = candidates[i];
                MetalGearRatLaserBeamCandidate copy = new MetalGearRatLaserBeamCandidate();
                copy.index = candidate.index;
                copy.firing = candidate.firing;
                copy.originX = candidate.originX;
                copy.originY = candidate.originY;
                copy.directionX = candidate.directionX;
                copy.directionY = candidate.directionY;
                copy.maxLength = candidate.maxLength;
                copy.endpointX = candidate.endpointX;
                copy.endpointY = candidate.endpointY;
                copy.distance = candidate.distance;
                copy.approximateDistance = candidate.approximateDistance;
                copy.beamRange = candidate.beamRange;
                copy.beamPresent = candidate.beamPresent;
                copy.beamType = candidate.beamType;
                copy.beamName = candidate.beamName;
                copy.beamPrefab = candidate.beamPrefab;
                if (!candidate.beamPresent) { node.candidates.Add(copy); continue; }
                Vector2 residual = new Vector2(candidate.endpointX, candidate.endpointY) - node.spawnPosition;
                copy.distance = residual.magnitude;
                copy.endpointX = candidate.endpointX;
                copy.endpointY = candidate.endpointY;
                // endpointX/endpointY above are the beam's endpoint; vertex distance is recomputed
                // here into `distance` so the row carries both the point and the disagreement.
                Vector2 beamEndpoint = new Vector2(candidate.endpointX, candidate.endpointY);
                copy.endpointX = beamEndpoint.x;
                copy.endpointY = beamEndpoint.y;
                copy.distance = (beamEndpoint - node.spawnPosition).magnitude;
                node.candidates.Add(copy);
                beamKeys.Add(i.ToString(CultureInfo.InvariantCulture) + ":"
                    + (candidate.beamPresent ? 1 : 0) + ":" + candidate.firing);
                if (copy.distance <= MetalGearRatLaserEndpointTolerance)
                {
                    matches++;
                    if (candidate.firing != 0) firingMatches++;
                }
                if (copy.distance < best)
                {
                    second = best;
                    best = copy.distance;
                    bestIndex = i;
                }
                else if (copy.distance < second) second = copy.distance;
            }
        }
        node.endpointMatches = matches;
        node.endpointFiringMatches = firingMatches;
        node.endpointBestIndex = bestIndex;
        node.endpointBestResidual = best == float.MaxValue ? float.NaN : best;
        node.endpointSecondBestDistance = second == float.MaxValue ? float.NaN : second;
        node.beamKeys = String.Join(",", beamKeys.ToArray());
        invocation.nodeList.Add(node);
        invocation.nodes++;
        if (invocation.firstSpawnTick < 0) invocation.firstSpawnTick = node.fireTick;
        invocation.lastSpawnTick = node.fireTick;
        if (invocation.spawnTicks.Count < MetalGearRatLaserMaximumSpawnsPerRound)
            invocation.spawnTicks.Add(node.fireTick);
        else invocation.spawnTicksDropped++;
        metalGearRatLaserNodeList.Add(node);
        metalGearRatLaserNodes.Add(bullet, node);
        metalGearRatLaserByProjectile[projectile] = node;
        Projectile owned = projectile;
        projectile.OnDestruction += delegate(Projectile ending) {
            if (metalGearRatLaserRunning && node.endTick < 0 && owned != null)
            {
                node.endTick = bullet.Tick;
                node.endFrame = Time.frameCount;
            }
        };
        Log("METALGEARRAT-LASER spawn round=" + invocation.round + " index=" + node.invocationIndex
            + " rootTick=" + node.fireTick + " bulletTick=" + node.spawnTick
            + " position=" + Vec(node.spawnPosition) + " direction=" + node.spawnDirection
            + " speed=" + node.spawnSpeed + " prefab=" + node.prefab + " bank=" + node.bankEntryName
            + " size=" + node.width + "x" + node.height + " damage=" + node.damage
            + " endpointMatches=" + node.endpointMatches + "/" + node.candidateCount
            + " firingMatches=" + node.endpointFiringMatches
            + " bestResidual=" + node.endpointBestResidual
            + " beamKeys=" + node.beamKeys);
    }

    // The per-tick scoring. The expectation is the original's own arithmetic (the Wait(60) boundary,
    // the 11/30 ramp and the AimDirection it stored); the measurement is the real bullet's own
    // script state, never the transform, so a collision cannot masquerade as a motion error.
    public static void MetalGearRatLaserAfterTick(Bullet __instance)
    {
        RealPlayProbe p = instance;
        MetalGearRatLaserNode node;
        if (p == null || !p.metalGearRatLaserRunning
            || !p.metalGearRatLaserNodes.TryGetValue(__instance, out node) || __instance.Destroyed) return;
        p.RefreshMetalGearRatLaserId(node);
        int tick = __instance.Tick;
        if (tick < 1 || tick <= node.sampledTicks) return;
        node.sampledTicks = tick;
        if (node.firstSampledTick < 0) node.firstSampledTick = tick;
        node.lastSampledTick = tick;
        Vector2 position = __instance.Position;
        float direction = __instance.Direction;
        float speed = __instance.Speed;
        // AimDirection is read inside the task, i.e. against the position BEFORE this tick's step, and
        // UpdatePosition adds exactly Velocity/60 afterwards, so the pre-move point is recoverable
        // from the script's own velocity without replaying the tick.
        Vector2 preMove = position - __instance.Velocity / 60f;
        if (node.projectile != null && node.projectile.specRigidbody != null
            && node.projectile.specRigidbody.CollideWithTileMap && !node.tileCollisionRestored)
        {
            node.tileCollisionRestored = true;
            node.ignoreEndTick = tick;
        }
        float expectedSpeed = MetalGearRatLaserExpectedSpeed(tick);
        float speedResidual = speed - expectedSpeed;
        // A non-finite measurement is named separately from a merely out-of-tolerance one: NaN or an
        // infinity is not "the original's arithmetic disagreed by a little", it is a measurement that
        // cannot be scored at all. Both counts are published.
        if (!MetalGearRatLaserFinite(speedResidual)) { node.nonFinite++; p.metalGearRatLaserNonFiniteMeasurements++; }
        if (!MetalGearRatLaserFinite(direction) || !MetalGearRatLaserFinite(position.x)
            || !MetalGearRatLaserFinite(position.y))
        { node.nonFinite++; p.metalGearRatLaserNonFiniteMeasurements++; }
        if (!MetalGearRatLaserFinite(speedResidual) || Mathf.Abs(speedResidual) > MetalGearRatLaserSpeedTolerance)
            node.speedBad++;
        float moved = (position - node.spawnPosition).magnitude;
        if (tick < MetalGearRatLaserTurnTick)
        {
            node.dwellSamples++;
            if (moved > MetalGearRatLaserStationaryTolerance) node.moveBad++;
            if (Mathf.Abs(Mathf.DeltaAngle(direction, node.spawnDirection)) > MetalGearRatLaserAngleTolerance)
                node.directionEarlyBad++;
        }
        if (tick == MetalGearRatLaserTurnTick && node.turnTick < 0)
        {
            node.turnTick = tick;
            node.turnFrame = Time.frameCount;
            node.turnSeconds = Time.realtimeSinceStartup - p.projectileCaseStarted;
            node.aimActual = direction;
            Vector2 player = p.metalGearRatLaserBank == null ? Vector2.zero : p.metalGearRatLaserBank.PlayerPosition();
            node.aimPlayerX = player.x;
            node.aimPlayerY = player.y;
            node.aimPreMoveX = preMove.x;
            node.aimPreMoveY = preMove.y;
            node.aimExpected = (player - preMove).ToAngle();
            node.aimResidual = Mathf.DeltaAngle(node.aimExpected, direction);
        }
        float along = float.NaN, expectedAlong = float.NaN;
        if (node.turnTick > 0 && tick >= node.turnTick)
        {
            Vector2 heading = BraveMathCollege.DegreesToVector(direction);
            along = Vector2.Dot(position - node.spawnPosition, heading);
            expectedAlong = MetalGearRatLaserExpectedDistance(tick);
            if (!MetalGearRatLaserFinite(along) || Mathf.Abs(along - expectedAlong) > MetalGearRatLaserPositionTolerance)
                node.positionBad++;
            if (node.rampEndTick < 0 && tick >= MetalGearRatLaserRampEndTick
                && Mathf.Abs(speed - MetalGearRatLaserTunedSpeed) <= MetalGearRatLaserSpeedTolerance)
                node.rampEndTick = tick;
        }
        if (node.firstMoveTick < 0 && moved > MetalGearRatLaserStationaryTolerance)
        {
            node.firstMoveTick = tick;
            node.firstMoveFrame = Time.frameCount;
        }
        if (!p.metalGearRatLaserMotion) return;
        if (node.motion.Count < MetalGearRatLaserMaximumSamples)
        {
            MetalGearRatLaserSample sample = new MetalGearRatLaserSample();
            sample.tick = tick;
            sample.localTick = tick - node.spawnTick;
            sample.x = position.x;
            sample.y = position.y;
            sample.direction = direction;
            sample.speed = speed;
            sample.along = along;
            sample.expectedAlong = expectedAlong;
            sample.speedResidual = speedResidual;
            sample.tileCollides = node.projectile != null && node.projectile.specRigidbody != null
                && node.projectile.specRigidbody.CollideWithTileMap;
            node.motion.Add(sample);
        }
        else p.metalGearRatLaserSamplesDropped++;
        node.samples++;
    }

    private static bool MetalGearRatLaserFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    // The original's own ramp: ChangeSpeedTask adds (11 - 0)/30 per tick for 30 ticks, starting on
    // the tick the Wait(60) ended. Step n therefore carries n * 11/30, capped at 11.
    private static float MetalGearRatLaserExpectedSpeed(int tick)
    {
        if (tick < MetalGearRatLaserTurnTick) return 0f;
        float steps = (float)(tick - MetalGearRatLaserTurnTick + 1);
        float rate = MetalGearRatLaserTunedSpeed / (float)MetalGearRatLaserRampTicks;
        return Mathf.Min(MetalGearRatLaserTunedSpeed, steps * rate);
    }

    // The closed form of sum(ExpectedSpeed(k) / 60, k = turnTick .. tick): a quadratic while the ramp
    // runs and a straight line afterwards. It is O(1) so a 600-tick series stays cheap to score.
    private static float MetalGearRatLaserExpectedDistance(int tick)
    {
        if (tick < MetalGearRatLaserTurnTick) return 0f;
        int steps = tick - MetalGearRatLaserTurnTick + 1;
        float unit = MetalGearRatLaserTunedSpeed / (float)MetalGearRatLaserRampTicks / 60f;
        if (steps <= MetalGearRatLaserRampTicks)
            return unit * (float)steps * (float)(steps + 1) / 2f;
        float rampTotal = unit * (float)MetalGearRatLaserRampTicks * (float)(MetalGearRatLaserRampTicks + 1) / 2f;
        return rampTotal + (float)(steps - MetalGearRatLaserRampTicks) * MetalGearRatLaserTunedSpeed / 60f;
    }

    private uint MetalGearRatLaserWorldIdOf(Projectile projectile)
    {
        if (projectile == null) return 0;
        IDictionary<Projectile, uint> ids =
            Field<IDictionary<Projectile, uint>>(role == "A" ? "hostProjectileIds" : "remoteProjectileIds");
        uint id;
        return ids != null && ids.TryGetValue(projectile, out id) ? id : 0;
    }

    private void RefreshMetalGearRatLaserId(MetalGearRatLaserNode node)
    {
        if (node == null || node.worldId != 0 || node.projectile == null) return;
        node.worldId = MetalGearRatLaserWorldIdOf(node.projectile);
    }

    private void MetalGearRatLaserCheck(bool passed, string name)
    {
        metalGearRatLaserChecks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        List<Dictionary<string, object>> group;
        if (!metalGearRatLaserGroups.TryGetValue(metalGearRatLaserGroup, out group))
        {
            group = new List<Dictionary<string, object>>();
            metalGearRatLaserGroups.Add(metalGearRatLaserGroup, group);
        }
        group.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        Log("METALGEARRAT-LASER-CHECK " + passed + " " + name);
    }

    private void MetalGearRatLaserHarnessFailure(string reason)
    {
        metalGearRatLaserHarnessFailed = true;
        if (metalGearRatLaserHarnessReason == null) metalGearRatLaserHarnessReason = reason;
        Log("METALGEARRAT-LASER-HARNESS-FAILURE " + reason);
    }

    // An uncovered boundary is neither a pass nor a failure: the scenario the ticket describes never
    // came up in this arena, so the assertion is recorded by name and left out of the checks list.
    private void MetalGearRatLaserUncovered(string name, string why)
    {
        metalGearRatLaserUncovered = true;
        metalGearRatLaserUncoveredItems.Add(name + " -- " + why);
        Log("METALGEARRAT-LASER-UNCOVERED " + name + " (" + why + ")");
    }

    // An unobserved item is stronger: an observation this harness was REQUIRED to take was not taken.
    // It is named with the group that needed it, published, and makes the verdict false.
    private void MetalGearRatLaserUnobserved(string group, string name, string why)
    {
        metalGearRatLaserUnobserved.Add(group + ": " + name + " -- " + why);
        Log("METALGEARRAT-LASER-UNOBSERVED " + group + " " + name + " (" + why + ")");
    }

    private void MetalGearRatLaserGroup(string group, bool passed, string name)
    {
        List<Dictionary<string, object>> checks;
        if (!metalGearRatLaserGroups.TryGetValue(group, out checks))
        {
            checks = new List<Dictionary<string, object>>();
            metalGearRatLaserGroups.Add(group, checks);
        }
        checks.Add(new Dictionary<string, object> { { "name", name }, { "passed", passed } });
        metalGearRatLaserChecks.Add(new Dictionary<string, object> {
            { "name", group + ": " + name }, { "passed", passed } });
        Log("METALGEARRAT-LASER-GROUP-" + group + " " + passed + " " + name);
    }

    private Camera MetalGearRatLaserCamera()
    {
        if (!GameManager.HasInstance) return null;
        CameraController controller = GameManager.Instance.MainCameraController;
        return controller == null ? null : controller.Camera;
    }

    private static bool MetalGearRatLaserOnScreen(Camera camera, Vector3 world)
    {
        if (camera == null) return false;
        Vector3 viewport = camera.WorldToViewportPoint(world);
        return viewport.z > 0f && viewport.x >= 0f && viewport.x <= 1f
            && viewport.y >= 0f && viewport.y <= 1f;
    }


    // #68 H2 (evidence-only): one bounded, read-only scene/pool scan. The attribution layer is the
    // ticket's own BasicBeamController; the diagnostic layer also counts the BeamController base type
    // so another beam subclass cannot hide inside a "no BasicBeamController" reading. The boss actor
    // layer deliberately does NOT reference MetalGearRatBeamsBehavior: that type is a plain
    // [Serializable] behaviour class, not a Component, so it cannot be passed to
    // FindObjectsOfTypeAll or GetComponentInChildren. It is identified by the bank's own
    // AIBeamShooter signature instead. Nothing here creates, enables or changes a scene object.
    private void ScanMetalGearRatLaserBeamsOnce()
    {
        int actorCount = 0, actorLive = 0, actorPooled = 0, actorAssets = 0;
        int bossCount = 0, bossGuidMatch = 0, bossWithShooters = 0;
        int bossShootersMax = 0, bossShootersSum = 0, bossWithBeam = 0, bossFiring = 0;
        int shooterLive = 0, shooterPooled = 0, shooterAssets = 0;
        int beamLive = 0, beamPooled = 0, beamAssets = 0, beamRenderers = 0;
        int allBeamLive = 0, allBeamPooled = 0, allBeamAssets = 0;
        List<string> actorNames = new List<string>();
        List<string> beamTypes = new List<string>();
        float scanStart = Time.realtimeSinceStartup;
        try
        {
            foreach (AIActor actor in Resources.FindObjectsOfTypeAll<AIActor>())
            {
                if (actor == null) continue;
                GameObject go = actor.gameObject;
                if (go == null) continue;
                AIBeamShooter[] shooters = actor.bulletBank == null
                    ? null : actor.bulletBank.GetComponents<AIBeamShooter>();
                bool bossCandidate = shooters != null && shooters.Length >= 2;
                if (!go.scene.IsValid())
                {
                    if (bossCandidate) actorAssets++;
                    continue;
                }
                actorCount++;
                if (!bossCandidate) continue;
                bossCount++;
                if (!String.IsNullOrEmpty(metalGearRatLaserActorGuid)
                    && String.Equals(actor.EnemyGuid, metalGearRatLaserActorGuid, StringComparison.Ordinal))
                    bossGuidMatch++;
                if (go.activeInHierarchy) actorLive++; else actorPooled++;
                if (shooters.Length > bossShootersMax) bossShootersMax = shooters.Length;
                bossShootersSum += shooters.Length;
                bossWithShooters++;
                if (actorNames.Count < 8 && !actorNames.Contains(actor.name)) actorNames.Add(actor.name);
                for (int i = 0; i < shooters.Length; i++)
                {
                    AIBeamShooter shooter = shooters[i];
                    if (shooter == null) continue;
                    if (shooter.LaserBeam != null) bossWithBeam++;
                    if (shooter.IsFiringLaser) bossFiring++;
                }
            }
            foreach (AIBeamShooter shooter in Resources.FindObjectsOfTypeAll<AIBeamShooter>())
            {
                if (shooter == null) continue;
                GameObject go = shooter.gameObject;
                if (go == null) continue;
                if (!go.scene.IsValid()) { shooterAssets++; continue; }
                if (go.activeInHierarchy) shooterLive++; else shooterPooled++;
            }
            foreach (BasicBeamController beam in Resources.FindObjectsOfTypeAll<BasicBeamController>())
            {
                if (beam == null) continue;
                GameObject go = beam.gameObject;
                if (go == null) continue;
                if (!go.scene.IsValid()) { beamAssets++; continue; }
                if (go.activeInHierarchy) beamLive++; else beamPooled++;
                Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
                if (renderers != null)
                    for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) beamRenderers++;
            }
            foreach (BeamController beam in Resources.FindObjectsOfTypeAll<BeamController>())
            {
                if (beam == null) continue;
                GameObject go = beam.gameObject;
                if (go == null) continue;
                if (!go.scene.IsValid()) { allBeamAssets++; continue; }
                if (go.activeInHierarchy) allBeamLive++; else allBeamPooled++;
                string type = beam.GetType().FullName;
                if (beamTypes.Count < 8 && !beamTypes.Contains(type)) beamTypes.Add(type);
            }
            // The authority positive control is bound to the bank the fixture discovered, not to the
            // whole scene: a stray beam elsewhere cannot make the ticket's own shooters look alive.
            // It is captured ONCE, on the first scan that sees the ticket's own shooters firing. The
            // later start/evidence scans must not overwrite it: by evidence time the actor is already
            // destroyed, so a fresh scan would write 0 over the only real positive control.
            if (role == "A" && !metalGearRatLaserABankControlCaptured && metalGearRatLaserBankShooters != null)
            {
                int withBeam = 0, firing = 0;
                for (int i = 0; i < metalGearRatLaserBankShooters.Length; i++)
                {
                    AIBeamShooter shooter = metalGearRatLaserBankShooters[i];
                    if (shooter == null) continue;
                    if (shooter.LaserBeam != null) withBeam++;
                    if (shooter.IsFiringLaser) firing++;
                }
                if (firing > 0)
                {
                    metalGearRatLaserBankShootersWithLaserBeam = withBeam;
                    metalGearRatLaserBankShootersFiring = firing;
                    metalGearRatLaserABankControlCaptured = true;
                }
            }
            metalGearRatLaserSceneActorCount = actorCount;
            metalGearRatLaserSceneActorLive = actorLive;
            metalGearRatLaserSceneActorPooled = actorPooled;
            metalGearRatLaserSceneActorAssets = actorAssets;
            metalGearRatLaserSceneBossActorCount = bossCount;
            metalGearRatLaserSceneBossActorGuidMatch = bossGuidMatch;
            metalGearRatLaserSceneBossBeamShooterComponents = bossShootersMax;
            metalGearRatLaserSceneBossBeamShooterComponentsSum = bossShootersSum;
            metalGearRatLaserSceneBossShootersWithLaserBeam = bossWithBeam;
            metalGearRatLaserSceneBossShootersFiring = bossFiring;
            metalGearRatLaserSceneActorWithShooters = bossWithShooters;
            // Keep the first-seen names: the evidence-time A scan runs after the actor is destroyed,
            // so a Clear/AddRange there would erase the only names the run ever saw.
            if (metalGearRatLaserSceneActorNames.Count == 0)
                metalGearRatLaserSceneActorNames.AddRange(actorNames);
            metalGearRatLaserSceneShooterLive = shooterLive;
            metalGearRatLaserSceneShooterPooled = shooterPooled;
            metalGearRatLaserSceneShooterAssets = shooterAssets;
            metalGearRatLaserSceneBeamLive = beamLive;
            metalGearRatLaserSceneBeamPooled = beamPooled;
            metalGearRatLaserSceneBeamAssets = beamAssets;
            metalGearRatLaserSceneBeamRenderers = beamRenderers;
            if (beamLive > metalGearRatLaserSceneBeamMaxLive) metalGearRatLaserSceneBeamMaxLive = beamLive;
            if (beamLive > 0 && metalGearRatLaserSceneBeamFirstFrame < 0)
                metalGearRatLaserSceneBeamFirstFrame = Time.frameCount;
            if (beamLive > 0) metalGearRatLaserSceneBeamLastFrame = Time.frameCount;
            metalGearRatLaserSceneAllBeamLive = allBeamLive;
            metalGearRatLaserSceneAllBeamPooled = allBeamPooled;
            metalGearRatLaserSceneAllBeamAssets = allBeamAssets;
            metalGearRatLaserSceneBeamTypes.Clear();
            metalGearRatLaserSceneBeamTypes.AddRange(beamTypes);
            metalGearRatLaserSceneBeamScans++;
            metalGearRatLaserSceneBeamAvailable = true;
            metalGearRatLaserSceneBeamFailure = null;
        }
        catch (Exception error)
        {
            metalGearRatLaserSceneBeamAvailable = false;
            string message = error.GetType().Name + ": " + error.Message;
            if (metalGearRatLaserSceneBeamFailure == null)
                Log("METALGEARRAT-LASER scene scan failed " + message);
            metalGearRatLaserSceneBeamFailure = message.Length > 200 ? message.Substring(0, 200) : message;
        }
        finally
        {
            metalGearRatLaserSceneBeamAt = Time.realtimeSinceStartup;
            metalGearRatLaserSceneBeamScanMs = (Time.realtimeSinceStartup - scanStart) * 1000f;
        }
    }

    private void ObserveMetalGearRatLaserFrame()
    {
        if (!metalGearRatLaserRunning) return;
        MetalGearRatLaserMaybeForceDown();
        // The idle baseline (phase 1) and the post-volley tail (phase 3) are deliberately not part of
        // the measured window; only the live attack phase is.
        if (projectileCasePhase == 2)
        {
            int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
            metalGearRatLaserWindowFrames++;
            metalGearRatLaserWindowPeakBullets = Math.Max(metalGearRatLaserWindowPeakBullets, alive);
            if (alive > 0) metalGearRatLaserWindowBulletFrames++;
        }
        if (roomCameraEnabled)
        {
            metalGearRatLaserSawRoomCameraCertificate = true;
            if (roomCameraApplied != null && GameManager.HasInstance
                && GameManager.Instance.MainCameraController == roomCameraApplied)
                metalGearRatLaserCameraFixtureFrames++;
            else metalGearRatLaserCameraNativeFrames++;
        }
        Camera camera = MetalGearRatLaserCamera();
        // The real beams are only up while the original's own shooters are firing, so their visibility
        // is sampled here, every frame, on the authority. Every frame that carried a firing beam is
        // counted even when its origin is outside the viewport, so the published ratio has a real
        // denominator instead of being divided by the whole window.
        if (role == "A" && metalGearRatLaserBankShooters != null)
        {
            bool sawFiringBeam = false;
            bool firingOnScreen = false;
            int firing = 0, present = 0;
            for (int i = 0; i < metalGearRatLaserBankShooters.Length; i++)
            {
                AIBeamShooter shooter = metalGearRatLaserBankShooters[i];
                if (shooter == null) continue;
                if (shooter.LaserBeam != null) present++;
                if (!shooter.IsFiringLaser || shooter.LaserBeam == null) continue;
                sawFiringBeam = true;
                firing++;
                Vector2 origin = shooter.LaserBeam.Origin;
                if (MetalGearRatLaserOnScreen(camera, new Vector3(origin.x, origin.y, 0f))) firingOnScreen = true;
            }
            // Preserve the existing per-frame meaning of these two counters: one increment for a frame
            // that carried at least one firing beam, and one for a frame whose firing-beam origin was
            // inside the viewport. The hold ledger below is a separate, additive read.
            if (firingOnScreen) metalGearRatLaserBeamOnScreenSamples++;
            if (sawFiringBeam) metalGearRatLaserBeamSampledFrames++;
            if (present > metalGearRatLaserBeamObjectsMax) metalGearRatLaserBeamObjectsMax = present;
            if (firing > 0)
            {
                metalGearRatLaserHoldFrames++;
                if (metalGearRatLaserHoldFirstFrame < 0) metalGearRatLaserHoldFirstFrame = Time.frameCount;
                metalGearRatLaserHoldLastFrame = Time.frameCount;
                if (firing > metalGearRatLaserHoldMaxActiveBeams) metalGearRatLaserHoldMaxActiveBeams = firing;
                if (firingOnScreen) metalGearRatLaserHoldOnScreenFrames++;
                MetalGearRatLaserInvocation current = metalGearRatLaserCurrent;
                if (current != null)
                {
                    if (current.holdFirstFrame < 0)
                    {
                        current.holdFirstFrame = Time.frameCount;
                        current.holdStartAt = Time.realtimeSinceStartup;
                        current.holdStartSeconds = Time.realtimeSinceStartup - projectileCaseStarted;
                        current.holdFirstUtcTicks = DateTime.UtcNow.Ticks;
                    }
                    current.holdLastFrame = Time.frameCount;
                    current.holdFrames++;
                    if (firing > current.holdMaxActiveBeams) current.holdMaxActiveBeams = firing;
                    if (present > current.beamObjectsMax) current.beamObjectsMax = present;
                }
                if (!metalGearRatLaserABeamControlScanned)
                {
                    metalGearRatLaserABeamControlScanned = true;
                    ScanMetalGearRatLaserBeamsOnce();
                }
            }
        }
        foreach (MetalGearRatLaserNode node in metalGearRatLaserNodeList)
        {
            if (node.projectile == null || node.endTick >= 0) continue;
            node.screenSamples++;
            if (!node.cameraSampled)
            {
                node.cameraSampled = true;
                node.cameraAvailable = camera != null;
                node.cameraOrthographicSize = camera == null ? 0f : camera.orthographicSize;
                node.cameraAspect = camera == null ? 0f : camera.aspect;
                node.cameraPosition = camera == null ? Vector3.zero : camera.transform.position;
            }
            if (MetalGearRatLaserOnScreen(camera, node.projectile.transform.position))
            {
                node.onScreenSamples++;
                int tick = node.bullet == null ? 0 : node.bullet.Tick;
                if (node.firstOnScreenTick < 0) node.firstOnScreenTick = tick;
                node.lastOnScreenTick = tick;
                if (node.firstOnScreenFrame < 0)
                {
                    node.firstOnScreenFrame = Time.frameCount;
                    node.firstOnScreenUtcTicks = DateTime.UtcNow.Ticks;
                    node.firstOnScreenSeconds = Time.realtimeSinceStartup - projectileCaseStarted;
                }
            }
        }
        // #283 (fixture-only): survivability observation. The health/armor drop accounting itself is
        // read from HealthHaver.OnHealthChanged (MetalGearRatLaserObserveHealthChange), not from a
        // per-frame sample: the shared fixture-health window re-arms every player earlier in this same
        // frame than this observer runs, so a sample would only ever see the topped-up value and every
        // drop would be swallowed. The game's own callback still sees each drop, so "damage was not
        // cancelled" stays a live observation. This call only tracks the minimum seen and the first down.
        MetalGearRatLaserObserveSurvival();
        if (role == "B")
        {
            ObserveMetalGearRatLaserReplicas(camera);
            // The client's bounded load-time scan: at most 20 one-second samples, so a Performance
            // run's frame cost is not dominated by the observer. The scan is evidence only.
            if (metalGearRatLaserRunning && projectileCasePhase == 2
                && metalGearRatLaserSceneBeamLoadScans < 20
                && (metalGearRatLaserSceneBeamAt < 0f
                    || Time.realtimeSinceStartup - metalGearRatLaserSceneBeamAt >= 1f))
            {
                metalGearRatLaserSceneBeamLoadScans++;
                ScanMetalGearRatLaserBeamsOnce();
            }
        }
    }

    private void ObserveMetalGearRatLaserReplicas(Camera camera)
    {
        try
        {
            IDictionary worlds = Field<IDictionary>("remoteProjectiles");
            if (worlds == null) return;
            foreach (DictionaryEntry entry in worlds)
            {
                uint id = Convert.ToUInt32(entry.Key, CultureInfo.InvariantCulture);
                Dictionary<string, object> row = null;
                foreach (Dictionary<string, object> candidate in metalGearRatLaserRemoteRows)
                    if ((uint)candidate["id"] == id) { row = candidate; break; }
                if (row == null)
                {
                    // A dropped id is an observation this peer was required to take and did not: it is
                    // counted on its own so MetalGearRatLaserGroupSync can name it, because the
                    // wrapper joins the authority's ids against exactly this table.
                    if (metalGearRatLaserRemoteRows.Count >= MetalGearRatLaserRemoteMaximumIds)
                    { metalGearRatLaserRemoteIdsDropped++; metalGearRatLaserRemoteRowsDropped++; continue; }
                    row = ChancebulonObject("id", id, "spriteId", -1, "spriteName", null, "collection", null,
                        "rendererEnabled", false, "samples", 0, "onScreenSamples", 0,
                        "missingProjectileSamples", 0, "missingSpriteSamples", 0,
                        "firstX", 0f, "firstY", 0f, "lastX", 0f, "lastY", 0f,
                        "firstFrame", Time.frameCount, "lastFrame", Time.frameCount,
                        "firstSeenUtcTicks", DateTime.UtcNow.Ticks,
                        "firstSeenSeconds", Time.realtimeSinceStartup - projectileCaseStarted,
                        "lastSeenSeconds", Time.realtimeSinceStartup - projectileCaseStarted,
                        "firstOnScreenFrame", -1, "lastOnScreenFrame", -1,
                        "firstOnScreenUtcTicks", 0L, "firstOnScreenSeconds", -1f,
                        "positions", new List<Dictionary<string, object>>());
                    metalGearRatLaserRemoteRows.Add(row);
                    metalGearRatLaserRemoteReceived++;
                }
                object state = entry.Value;
                Projectile projectile = state == null ? null : Member<Projectile>(state, "projectile");
                row["lastFrame"] = Time.frameCount;
                row["lastSeenSeconds"] = Time.realtimeSinceStartup - projectileCaseStarted;
                List<Dictionary<string, object>> positions = (List<Dictionary<string, object>>)row["positions"];
                if (projectile == null)
                {
                    row["missingProjectileSamples"] = (int)row["missingProjectileSamples"] + 1;
                    metalGearRatLaserRemoteMissingProjectile++;
                    continue;
                }
                tk2dBaseSprite sprite = projectile.sprite;
                if (sprite == null)
                {
                    row["missingSpriteSamples"] = (int)row["missingSpriteSamples"] + 1;
                    metalGearRatLaserRemoteMissingSprite++;
                    continue;
                }
                row["spriteId"] = sprite.spriteId;
                row["spriteName"] = sprite.name;
                row["collection"] = sprite.Collection == null ? null : sprite.Collection.name;
                bool enabled = sprite.renderer != null && sprite.renderer.enabled;
                row["rendererEnabled"] = (bool)row["rendererEnabled"] || enabled;
                if (!enabled) metalGearRatLaserRemoteRendererDisabled++;
                row["samples"] = (int)row["samples"] + 1;
                metalGearRatLaserRemoteSampled++;
                Vector3 world = projectile.transform.position;
                if ((int)row["samples"] == 1)
                {
                    row["firstX"] = world.x;
                    row["firstY"] = world.y;
                    row["firstFrame"] = Time.frameCount;
                }
                row["lastX"] = world.x;
                row["lastY"] = world.y;
                // The per-id trajectory is bounded and the bound is published, so a truncated series
                // is visible instead of pretending the sampling window was the whole flight.
                if (positions.Count < MetalGearRatLaserRemoteMaximumSamples)
                    positions.Add(ChancebulonObject("frame", Time.frameCount,
                        "x", world.x, "y", world.y,
                        "onScreen", MetalGearRatLaserOnScreen(camera, world)));
                else metalGearRatLaserRemoteRowsDropped++;
                if (MetalGearRatLaserOnScreen(camera, world))
                {
                    row["onScreenSamples"] = (int)row["onScreenSamples"] + 1;
                    metalGearRatLaserRemoteOnScreen++;
                    if ((int)row["firstOnScreenFrame"] < 0)
                    {
                        row["firstOnScreenFrame"] = Time.frameCount;
                        row["firstOnScreenUtcTicks"] = DateTime.UtcNow.Ticks;
                        row["firstOnScreenSeconds"] = Time.realtimeSinceStartup - projectileCaseStarted;
                    }
                    row["lastOnScreenFrame"] = Time.frameCount;
                }
            }
        }
        catch (Exception error) { Log("METALGEARRAT-LASER replica observation error=" + error); }
    }

    private bool MetalGearRatLaserCaptureDue()
    {
        if (!metalGearRatLaserRunning
            || metalGearRatLaserInFireCaptures.Count >= MetalGearRatLaserInFireCaptureLimit) return false;
        if (Time.realtimeSinceStartup < metalGearRatLaserNextCaptureAt) return false;
        return (projectileCaseMap == null ? 0 : projectileCaseMap.Count) > 0;
    }

    private IEnumerator CaptureMetalGearRatLaserInFire(string volleyTag)
    {
        if (!metalGearRatLaserRunning) yield break;
        int alive = projectileCaseMap == null ? 0 : projectileCaseMap.Count;
        if (alive <= 0) yield break;
        List<uint> ids = MetalGearRatLaserAliveIds();
        string name = "metalgearrat-laser-fire-" + role + "-" + volleyTag + "-"
            + (metalGearRatLaserInFireCaptures.Count + 1).ToString("D2", CultureInfo.InvariantCulture) + ".png";
        metalGearRatLaserNextCaptureAt = Time.realtimeSinceStartup + MetalGearRatLaserInFireCaptureSpacing;
        string path = Path.Combine(output, name);
        if (File.Exists(path)) { metalGearRatLaserCaptureFailed++; yield break; }
        Dictionary<string, object> row = ChancebulonObject("file", name, "role", role, "volley", volleyTag,
            "requestFrame", Time.frameCount, "requestUnscaledTime", Time.unscaledTime,
            "liveProjectiles", alive, "worldIds", ids, "bytes", -1L, "sha256", null, "landed", false,
            "note", "request-time metadata; the asynchronous PNG may land on a later frame");
        metalGearRatLaserInFireCaptures.Add(row);
        metalGearRatLaserCaptureRequested = true;
        try { CaptureProbeScreenshot(path); }
        catch (Exception error) { Log("METALGEARRAT-LASER capture error=" + error); metalGearRatLaserCaptureFailed++; yield break; }
        Log("METALGEARRAT-LASER-CAPTURE request role=" + role + " file=" + name + " live=" + alive);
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
            try { row["sha256"] = MetalGearRatLaserFileHash(path); }
            catch (Exception) { }
        }
        else metalGearRatLaserCaptureFailed++;
        Log("METALGEARRAT-LASER-CAPTURE landed=" + (landed > 0) + " file=" + name + " bytes=" + landed);
    }

    private static string MetalGearRatLaserFileHash(string path)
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

    private List<uint> MetalGearRatLaserAliveIds()
    {
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            foreach (MetalGearRatLaserNode node in metalGearRatLaserNodeList)
                if (node.worldId != 0 && node.endTick < 0 && !ids.Contains(node.worldId)) ids.Add(node.worldId);
            return ids;
        }
        foreach (Dictionary<string, object> row in metalGearRatLaserRemoteRows) ids.Add((uint)row["id"]);
        return ids;
    }

    // MetalGearRatLaserBullets1 has zero referencers in decompiled/, so the only honest way to find
    // the actor that carries it is to ask the live database for a prefab whose own attack behaviour
    // really names this script and whose bank really carries the beam shooters the script asks for.
    // No GUID, bank key or prefab name is written here as a stand-in for the discovered value.
    private bool DiscoverMetalGearRatLaser(out string problem)
    {
        problem = null;
        metalGearRatLaserBankScan.Clear();
        metalGearRatLaserPrefabToSpawn = null;
        List<KeyValuePair<string, AIActor>> candidates = new List<KeyValuePair<string, AIActor>>();
        if (!EnemyDatabase.HasInstance)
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
            if (prefab.healthHaver == null) { metalGearRatLaserBankNoHealth++; continue; }
            if (prefab.behaviorSpeculator == null) { metalGearRatLaserBankNoBehavior++; continue; }
            List<MetalGearRatBeamsBehavior> behaviors = new List<MetalGearRatBeamsBehavior>();
            MetalGearRatLaserCollectBehaviors(prefab.behaviorSpeculator.AttackBehaviors, behaviors);
            if (behaviors.Count == 0) { metalGearRatLaserBankNoBehavior++; continue; }
            bool namesTarget = false;
            MetalGearRatBeamsBehavior usable = null;
            for (int i = 0; i < behaviors.Count; i++)
            {
                MetalGearRatBeamsBehavior behavior = behaviors[i];
                if (behavior == null || behavior.BulletScript == null) continue;
                Bullet prototype = null;
                try { prototype = behavior.BulletScript.CreateInstance(); }
                catch (Exception) { }
                if (prototype == null || !(prototype is MetalGearRatLaserBullets1)) continue;
                namesTarget = true;
                if (usable == null) usable = behavior;
            }
            if (!namesTarget) { metalGearRatLaserBankWrongScript++; continue; }
            // The script reads the shooters off the BANK's own GameObject, so the bank object must
            // really carry them; a prefab whose behaviour references shooters the bank does not have
            // could not run the original at all.
            AIBeamShooter[] shooters = prefab.bulletBank.GetComponents<AIBeamShooter>();
            if (shooters == null || shooters.Length < MetalGearRatLaserMinimumBeams)
            { metalGearRatLaserBankFewBeams++; continue; }
            if (usable.specificBeamShooters == null
                || usable.specificBeamShooters.Count < MetalGearRatLaserMinimumBeams)
            { metalGearRatLaserBankShooterMismatch++; continue; }
            bool allOnBank = true;
            for (int i = 0; i < usable.specificBeamShooters.Count && allOnBank; i++)
            {
                AIBeamShooter shooter = usable.specificBeamShooters[i];
                bool found = false;
                for (int j = 0; j < shooters.Length && !found; j++) if (shooters[j] == shooter) found = true;
                if (!found) allOnBank = false;
            }
            if (!allOnBank) { metalGearRatLaserBankShooterMismatch++; continue; }
            candidates.Add(new KeyValuePair<string, AIActor>(entry.name, prefab));
        }
        metalGearRatLaserBankScanned = scanned;
        metalGearRatLaserBankMatches = candidates.Count;
        if (candidates.Count == 0)
        {
            problem = "No EnemyDatabase prefab carries a MetalGearRatBeamsBehavior whose own BulletScript"
                + " resolves to MetalGearRatLaserBullets1 with the bank's own AIBeamShooter array and a"
                + " health haver.";
            return false;
        }
        // Multiple matches: the lexicographically smallest entry name is used and the rest are only
        // registered. That is the contract's rule, not a preference for a nicer actor.
        candidates.Sort(delegate(KeyValuePair<string, AIActor> a, KeyValuePair<string, AIActor> b) {
            return String.CompareOrdinal(a.Key, b.Key);
        });
        for (int i = 0; i < candidates.Count; i++)
            metalGearRatLaserBankScan.Add(candidates[i].Key + (i == 0 ? " (used)" : " (registered, not used)"));
        metalGearRatLaserMatchedEntry = candidates[0].Key;
        metalGearRatLaserPrefabToSpawn = candidates[0].Value;
        metalGearRatLaserActorGuid = metalGearRatLaserPrefabToSpawn == null ? null : metalGearRatLaserPrefabToSpawn.EnemyGuid;
        return true;
    }

    private static void MetalGearRatLaserCollectBehaviors(IList behaviors, List<MetalGearRatBeamsBehavior> found)
    {
        if (behaviors == null) return;
        for (int i = 0; i < behaviors.Count; i++)
        {
            object item = behaviors[i];
            if (item == null) continue;
            MetalGearRatBeamsBehavior direct = item as MetalGearRatBeamsBehavior;
            if (direct != null) { found.Add(direct); continue; }
            AttackBehaviorGroup group = item as AttackBehaviorGroup;
            if (group == null || group.AttackBehaviors == null) continue;
            List<AttackBehaviorBase> inner = new List<AttackBehaviorBase>();
            for (int j = 0; j < group.AttackBehaviors.Count; j++)
                if (group.AttackBehaviors[j] != null && group.AttackBehaviors[j].Behavior != null)
                    inner.Add(group.AttackBehaviors[j].Behavior);
            MetalGearRatLaserCollectBehaviors(inner, found);
        }
    }

    private bool MetalGearRatLaserFindBehavior(out MetalGearRatBeamsBehavior found, out string problem)
    {
        found = null;
        problem = null;
        if (metalGearRatLaserActor == null || metalGearRatLaserActor.behaviorSpeculator == null)
        {
            problem = "the spawned actor exposes no behavior speculator";
            return false;
        }
        List<MetalGearRatBeamsBehavior> behaviors = new List<MetalGearRatBeamsBehavior>();
        MetalGearRatLaserCollectBehaviors(metalGearRatLaserActor.behaviorSpeculator.AttackBehaviors, behaviors);
        for (int i = 0; i < behaviors.Count; i++)
        {
            MetalGearRatBeamsBehavior behavior = behaviors[i];
            if (behavior == null || behavior.BulletScript == null) continue;
            Bullet prototype = null;
            try { prototype = behavior.BulletScript.CreateInstance(); }
            catch (Exception) { }
            if (prototype == null || !(prototype is MetalGearRatLaserBullets1)) continue;
            if (found != null) { problem = "the spawned actor carries more than one beams behavior for this script"; return false; }
            found = behavior;
        }
        if (found == null) { problem = "the spawned actor carries no beams behavior for this script"; return false; }
        return true;
    }

    // The engine's own behaviour wiring, performed here because this fixture disables the actor's
    // BehaviorSpeculator (see the spawn block) and Unity never calls Start() on a disabled Behaviour.
    // BehaviorSpeculator.StartBehaviors (decompiled/BehaviorSpeculator.cs:582-588) is the ONLY caller
    // of BehaviorBase.Init and BehaviourBase.Start, and those are what install the fields the
    // original's own Fire() dereferences: Init sets m_gameObject/m_aiActor/m_aiShooter/m_aiAnimator
    // and BasicAttackBehavior.Init sets m_behaviorSpeculator (decompiled/BehaviorBase.cs:56-62,
    // decompiled/BasicAttackBehavior.cs:215-223), while MetalGearRatBeamsBehavior.Start sets
    // m_roomLowerLeft/m_roomUpperRight (decompiled/MetalGearRatBeamsBehavior.cs:119-120). Fire() then
    // reads m_aiAnimator (:263), m_aiActor (:268), RandomTargetPosition()'s m_roomLowerLeft/m_roomUpperRight
    // (:325-327) and m_aiActor.bulletBank (:305), so without this the real Fire() runs on an unwired
    // object. The calls below are exactly the two the speculator would have made, in its order, on
    // this same behaviour object; nothing is substituted, re-run or re-pointed, and the speculator is
    // deliberately left disabled so its own Update cannot race the driver's pump.
    private bool MetalGearRatLaserWireBehavior(out string problem)
    {
        problem = null;
        if (metalGearRatLaserBehavior == null || metalGearRatLaserActor == null)
        {
            problem = "the matched beams behavior or its actor is gone before it could be wired";
            return false;
        }
        try
        {
            metalGearRatLaserBehavior.Init(metalGearRatLaserActor.gameObject, metalGearRatLaserActor,
                metalGearRatLaserActor.aiShooter);
            metalGearRatLaserBehavior.Start();
        }
        catch (Exception error)
        {
            problem = "the original behaviour's own Init/Start threw, so the real Fire() would run on an"
                + " unwired object: " + error;
            return false;
        }
        Log("METALGEARRAT-LASER behavior wired actor=" + metalGearRatLaserActor.name
            + " speculatorEnabled=" + (metalGearRatLaserActor.behaviorSpeculator != null
                && metalGearRatLaserActor.behaviorSpeculator.enabled));
        return true;
    }

    // One complete original attack: the real Fire() starts every real shooter and the real
    // BulletScriptSource with the prefab's own selector, and the driver only pumps the behaviour's
    // own ContinuousUpdate at the frame the engine would have pumped it on. Nothing is re-aimed,
    // re-timed or re-created.
    private IEnumerator MetalGearRatLaserRound(int round, int seed)
    {
        MetalGearRatLaserInvocation invocation = new MetalGearRatLaserInvocation();
        invocation.round = round;
        invocation.seed = seed;
        invocation.firingTime = metalGearRatLaserBehavior == null ? 0f : metalGearRatLaserBehavior.firingTime;
        invocation.beamCount = metalGearRatLaserBankShooters == null ? 0 : metalGearRatLaserBankShooters.Length;
        metalGearRatLaserInvocations.Add(invocation);
        UnityEngine.Random.InitState(seed);
        metalGearRatLaserCurrentRootTick = -1;
        metalGearRatLaserFireCandidates = null;
        metalGearRatLaserCurrent = invocation;
        float started = Time.realtimeSinceStartup;
        try
        {
            if (MetalGearRatLaserFireMethod == null)
                throw new MissingMethodException("MetalGearRatBeamsBehavior.Fire is not available");
            MetalGearRatLaserFireMethod.Invoke(metalGearRatLaserBehavior, null);
        }
        catch (Exception error)
        {
            invocation.failure = "the original Fire() threw: " + error;
            metalGearRatLaserCurrent = null;
            MetalGearRatLaserHarnessFailure(invocation.failure);
            yield break;
        }
        invocation.fireFrame = Time.frameCount;
        invocation.fireUtcTicks = DateTime.UtcNow.Ticks;
        invocation.beamsStarted = MetalGearRatLaserCountFiring() > 0;
        invocation.beamShootersStarted = MetalGearRatLaserCountFiring();
        if (invocation.beamsStarted && invocation.holdFirstFrame < 0)
        {
            invocation.holdFirstFrame = Time.frameCount;
            invocation.holdStartAt = Time.realtimeSinceStartup;
            invocation.holdStartSeconds = Time.realtimeSinceStartup - projectileCaseStarted;
            invocation.holdFirstUtcTicks = DateTime.UtcNow.Ticks;
        }
        // Read the beam resource identity HERE and only here: the original's own Fire() has just run
        // StartFiringLaser on every shooter, so this is the one moment a live LaserBeam object is
        // guaranteed to exist. Late (at validation) every shooter may already have stopped and the
        // beam object be gone, which would have published nulls for a resource that really existed.
        if (invocation.beamsStarted) MetalGearRatLaserCaptureBeamIdentity();
        // The pump. The behaviour stops itself through its own m_timer / IsFiringLaser condition, and
        // that is the only thing that closes the invocation; the wall-clock bound below is a bounded
        // failure, never a truncation that could be read as the attack ending on its own.
        float deadline = started + Mathf.Max(invocation.firingTime, MetalGearRatLaserMinimumFiringTime)
            + MetalGearRatLaserRoundSeconds;
        while (true)
        {
            if (MetalGearRatLaserCaptureDue())
            {
                yield return StartCoroutine(CaptureMetalGearRatLaserInFire("round"
                    + round.ToString("D2", CultureInfo.InvariantCulture)));
                continue;
            }
            MetalGearRatLaserPump();
            if (!MetalGearRatLaserAnyFiring())
            {
                if (invocation.beamsStarted) { invocation.beamsStopped = true; invocation.selfStopped = true; }
                break;
            }
            if (Time.realtimeSinceStartup >= deadline)
            {
                invocation.failure = "the original attack was still firing after "
                    + (Time.realtimeSinceStartup - started).ToString("F2", CultureInfo.InvariantCulture)
                    + "s, so it was stopped by the driver's bound rather than by its own condition";
                break;
            }
            yield return null;
        }
        invocation.attackSeconds = Time.realtimeSinceStartup - started;
        invocation.beamShootersStopped = MetalGearRatLaserCountFiring();
        if (invocation.beamsStarted) CloseMetalGearRatLaserHold(invocation);
        if (!invocation.beamsStopped && MetalGearRatLaserStopLasersMethod != null)
        {
            // The bounded stop is the original's own teardown, so no beam and no root script is left
            // running behind the invocation.
            try { MetalGearRatLaserStopLasersMethod.Invoke(metalGearRatLaserBehavior, null); }
            catch (Exception error) { Log("METALGEARRAT-LASER stop error=" + error); }
        }
        metalGearRatLaserCurrent = null;
        metalGearRatLaserSeedsTried = round + 1;
        invocation.usable = MetalGearRatLaserRunUsable(invocation);
        // The bullets keep flying after the invocation closes, so the tail is pumped by the frame
        // loop below and not by this coroutine.
        Log("METALGEARRAT-LASER invocation round=" + round + " seed=" + seed
            + " firingTime=" + invocation.firingTime + " attackSeconds=" + invocation.attackSeconds
            + " beams=" + invocation.beamCount + " started=" + invocation.beamShootersStarted
            + " selfStopped=" + invocation.selfStopped + " nodes=" + invocation.nodes
            + " usable=" + invocation.usable
            + " spawnTicks=" + MetalGearRatLaserTickList(invocation.spawnTicks)
            + (invocation.failure == null ? "" : " failure=" + invocation.failure));
    }

    // #68 measurement helper: capture the window-end health/armor exactly once, before the
    // fixture restores its own health. WriteMetalGearRatLaserEvidence() is called once before the
    // restore and once in the finally block; without this latch the second file would overwrite the
    // real window-end values with the restored ones.
    private void CaptureMetalGearRatLaserHealthEnd()
    {
        if (metalGearRatLaserHealthEndCaptured) return;
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        if (player == null || player.healthHaver == null) return;
        metalGearRatLaserHealthEnd = player.healthHaver.GetCurrentHealth();
        metalGearRatLaserArmorEnd = player.healthHaver.Armor;
        metalGearRatLaserHealthEndCaptured = true;
    }

    // #68 measurement helper: close the frame/UTC hold window for one invocation. It is
    // idempotent and uses the run-level last firing frame, so a bounded stop does not invent a
    // frame that never carried a firing beam.
    private void CloseMetalGearRatLaserHold(MetalGearRatLaserInvocation invocation)
    {
        if (invocation == null) return;
        int last = metalGearRatLaserHoldLastFrame;
        if (last < 0) last = Time.frameCount;
        if (invocation.holdLastFrame < 0) invocation.holdLastFrame = last;
        if (invocation.holdEndAt < 0f)
        {
            invocation.holdEndAt = Time.realtimeSinceStartup;
            invocation.holdEndSeconds = Time.realtimeSinceStartup - projectileCaseStarted;
        }
    }

    // Per-ticket completeness of one round, and the ONLY thing that admits a round to the kept set.
    // The ticket is a property of ONE complete original invocation, so a round counts only when that
    // invocation really carried the material the ticket is about: the behaviour's own Fire() must
    // have started at least one real beam shooter (otherwise no beam existed and the root's
    // `beam.LaserBeam` check would have skipped every fire, so the round could not exercise the
    // spawn point at all), and the root must have fired the ticket's own cadence at least
    // MetalGearRatLaserMinimumSpawnsPerInvocation times, which is the smallest count that contains
    // two 25-tick deltas and therefore the ticket's spacing claim. A short round is RECORDED in
    // full and discarded by seed, exactly like the contract's own retry rule; it is never cropped,
    // and a run whose seeds all stay short is FAIL_HARNESS rather than a product verdict.
    private static bool MetalGearRatLaserRunUsable(MetalGearRatLaserInvocation invocation)
    {
        if (invocation == null) return false;
        if (invocation.failure != null) return false;
        if (!invocation.beamsStarted) return false;
        return invocation.nodes >= MetalGearRatLaserMinimumSpawnsPerInvocation;
    }

    private void MetalGearRatLaserPump()
    {
        if (metalGearRatLaserBehavior == null) return;
        try
        {
            // The engine's own order in BehaviorSpeculator.Update: SetDeltaTime, Upkeep, then
            // ContinuousUpdate. Only the caller changes; the behaviour's code does not.
            metalGearRatLaserBehavior.SetDeltaTime(Time.deltaTime);
            metalGearRatLaserBehavior.Upkeep();
            metalGearRatLaserBehavior.ContinuousUpdate();
        }
        catch (Exception error)
        {
            Log("METALGEARRAT-LASER pump error=" + error);
            MetalGearRatLaserHarnessFailure("the original ContinuousUpdate threw: " + error);
        }
    }

    private int MetalGearRatLaserCountFiring()
    {
        int count = 0;
        if (metalGearRatLaserBankShooters == null) return 0;
        for (int i = 0; i < metalGearRatLaserBankShooters.Length; i++)
            if (metalGearRatLaserBankShooters[i] != null && metalGearRatLaserBankShooters[i].IsFiringLaser) count++;
        return count;
    }

    private bool MetalGearRatLaserAnyFiring()
    {
        return MetalGearRatLaserCountFiring() > 0;
    }

    private static string MetalGearRatLaserTickList(List<int> ticks)
    {
        List<string> parts = new List<string>();
        for (int i = 0; i < ticks.Count; i++) parts.Add(ticks[i].ToString(CultureInfo.InvariantCulture));
        return "[" + String.Join(",", parts.ToArray()) + "]";
    }

    // #283 (fixture-only): arm the shared fixture-health window and watch every player it raised.
    // The window is the survivability fix this ticket asks for: it raises EVERY PlayerController this
    // process has (a co-op client's own second seat is not PrimaryPlayer), it re-arms the value every
    // frame because the game re-applies real health through PlayerStats.RecalculateStats,
    // and every captured original is restored by InstanceRestoreFixtureHealth at teardown. The value
    // stays the shared 1000-point fixture default (ETGM_FIXTURE_HEALTH can only lower/replace it within
    // what the product's own vitals path accepts); the formal character configuration, damage,
    // collision and authority are untouched, and no player is ever made invulnerable.
    private void MetalGearRatLaserArmFixtureHealth()
    {
        metalGearRatLaserHealthWatches.Clear();
        RequestFixtureHealth();
        metalGearRatLaserFixtureHealthArmed = fixtureHealthArmed;
        MetalGearRatLaserAdoptHealthWatches();
        Log("METALGEARRAT-LASER fixture-health maximum="
            + InstanceFixtureHealth.ToString("F1", CultureInfo.InvariantCulture)
            + " armed=" + metalGearRatLaserFixtureHealthArmed
            + " players=" + metalGearRatLaserHealthWatches.Count
            + " scope=every-PlayerController-this-process role=" + role);
        if (!metalGearRatLaserFixtureHealthArmed || metalGearRatLaserHealthWatches.Count == 0)
        {
            // Not a pass and not a check: the run simply cannot claim a survival window it never armed.
            MetalGearRatLaserUncovered("fixture-health-window",
                "the shared fixture-health window raised no PlayerController, so this peer had no"
                + " survival window to measure");
        }
    }

    // Adopt any PlayerController the shared window is responsible for that has no watch yet: the shared
    // path adopts players created after setup, and the observation has to keep step with it.
    private void MetalGearRatLaserAdoptHealthWatches()
    {
        if (!metalGearRatLaserFixtureHealthArmed) return;
        for (int i = 0; i < fixtureHealthPlayers.Count; i++)
        {
            PlayerController candidate = fixtureHealthPlayers[i];
            if (candidate == null || candidate.healthHaver == null) continue;
            bool known = false;
            for (int w = 0; w < metalGearRatLaserHealthWatches.Count; w++)
                if (metalGearRatLaserHealthWatches[w].player == candidate) { known = true; break; }
            if (known) continue;
            MetalGearRatLaserHealthWatch watch = new MetalGearRatLaserHealthWatch();
            watch.player = candidate;
            watch.index = i;
            watch.name = candidate.name;
            watch.isPrimary = GameManager.HasInstance && GameManager.Instance.PrimaryPlayer == candidate ? 1 : 0;
            // A client's AllPlayers carries its own seat and a ghost mirror of the host's player.
            // "B survived" is a statement about the local, non-ghost seat only; a ghost's health is
            // published but is never read as B being alive or down.
            watch.isGhost = candidate.IsGhost ? 1 : 0;
            watch.originalMaximum = i < fixtureHealthOriginalMaximum.Count ? fixtureHealthOriginalMaximum[i] : -1f;
            watch.originalHealth = i < fixtureHealthOriginalHealth.Count ? fixtureHealthOriginalHealth[i] : -1f;
            watch.observedMaximum = candidate.healthHaver.GetMaxHealth();
            watch.health = candidate.healthHaver.GetCurrentHealth();
            watch.armor = candidate.healthHaver.Armor;
            watch.aliveAtEnd = candidate.healthHaver.IsAlive;
            PlayerController watched = candidate;
            watch.handler = delegate(float value, float maximum) {
                MetalGearRatLaserObserveHealthChange(watched, value, maximum);
            };
            candidate.healthHaver.OnHealthChanged += watch.handler;
            metalGearRatLaserHealthWatches.Add(watch);
            Log("METALGEARRAT-LASER fixture-health watch index=" + watch.index
                + " name=" + watch.name + " primary=" + watch.isPrimary + " ghost=" + watch.isGhost
                + " original=" + watch.originalMaximum.ToString("F1", CultureInfo.InvariantCulture)
                + "/" + watch.originalHealth.ToString("F1", CultureInfo.InvariantCulture));
        }
    }

    private void MetalGearRatLaserDisarmFixtureHealth()
    {
        for (int i = 0; i < metalGearRatLaserHealthWatches.Count; i++)
        {
            MetalGearRatLaserHealthWatch watch = metalGearRatLaserHealthWatches[i];
            if (watch.player != null && watch.player.healthHaver != null)
            {
                if (watch.handler != null) watch.player.healthHaver.OnHealthChanged -= watch.handler;
                watch.observedMaximum = watch.player.healthHaver.GetMaxHealth();
                watch.aliveAtEnd = watch.player.healthHaver.IsAlive;
            }
            watch.handler = null;
            if (watch.minHealth >= 0f
                && (metalGearRatLaserPlayerMinHealth < 0f || watch.minHealth < metalGearRatLaserPlayerMinHealth))
                metalGearRatLaserPlayerMinHealth = watch.minHealth;
            if (watch.maximumDrop > metalGearRatLaserPlayerMaximumDrop)
                metalGearRatLaserPlayerMaximumDrop = watch.maximumDrop;
        }
    }

    // One native HEALTH change, read from the game's own OnHealthChanged callback. A drop is damage; an
    // increase is either the fixture top-up or a real heal, and neither is counted as a hit. Armor is
    // deliberately NOT read here: HealthHaver.ApplyDamage subtracts Armor without firing OnHealthChanged
    // (decompiled/HealthHaver.cs:689-695), so armor keeps its per-frame sample in
    // MetalGearRatLaserObserveSurvival and the two sources are published separately instead of being
    // presented as one clock.
    private void MetalGearRatLaserObserveHealthChange(PlayerController player, float health, float maximum)
    {
        if (!metalGearRatLaserRunning || player == null || player.healthHaver == null) return;
        // #282v (fixture-only): the forced down zeroes health on purpose; that one 1000->0 event is
        // fixture input, not damage, so it never enters the #283 hit/drop accounting (V3 stays
        // UNCOVERED, unchanged).
        if (metalGearRatLaserForceDownClearing) return;
        for (int i = 0; i < metalGearRatLaserHealthWatches.Count; i++)
        {
            MetalGearRatLaserHealthWatch watch = metalGearRatLaserHealthWatches[i];
            if (watch.player != player) continue;
            float healthDrop = watch.health >= 0f ? Mathf.Max(0f, watch.health - health) : 0f;
            if (healthDrop > 0f)
            {
                watch.events++;
                if (healthDrop > watch.maximumDrop) watch.maximumDrop = healthDrop;
                metalGearRatLaserPlayerHitEvents++;
                metalGearRatLaserPlayerTotalDrop += healthDrop;
                metalGearRatLaserPlayerWeightedDropTotal += healthDrop;
                metalGearRatLaserHealthDropTotal += healthDrop;
                if (metalGearRatLaserPlayerMinDrop < 0f || healthDrop < metalGearRatLaserPlayerMinDrop)
                    metalGearRatLaserPlayerMinDrop = healthDrop;
                if (projectileCasePhase == 2)
                {
                    metalGearRatLaserHitEventFramesPhase2++;
                    metalGearRatLaserHealthDropPhase2 += healthDrop;
                }
                else if (projectileCasePhase == 3)
                {
                    metalGearRatLaserHitEventFramesTail++;
                    metalGearRatLaserHealthDropTail += healthDrop;
                }
            }
            watch.samples++;
            metalGearRatLaserHealthSamples++;
            watch.health = health;
            if (!float.IsNaN(health) && (watch.minHealth < 0f || health < watch.minHealth))
                watch.minHealth = health;
            return;
        }
    }

    // #283 (fixture-only): keep the watched players' survival window and their armor. A down is the
    // game's own HealthHaver.IsAlive turning false; the shared top-up cannot revive a downed player, so
    // it is the real end of the window if it ever happens, and it is published instead of absorbed.
    // Only a non-ghost player counts: a ghost is the mirror of the OTHER peer's character, so calling it
    // "B survived" or "B went down" would be reading the wrong seat.
    private void MetalGearRatLaserObserveSurvival()
    {
        MetalGearRatLaserAdoptHealthWatches();
        for (int i = 0; i < metalGearRatLaserHealthWatches.Count; i++)
        {
            MetalGearRatLaserHealthWatch watch = metalGearRatLaserHealthWatches[i];
            if (watch.player == null || watch.player.healthHaver == null) continue;
            float health = watch.player.healthHaver.GetCurrentHealth();
            if (!float.IsNaN(health) && (watch.minHealth < 0f || health < watch.minHealth))
                watch.minHealth = health;
            // Armor is a per-frame sample on purpose: the game subtracts it without firing
            // OnHealthChanged, and the fixture-health window never writes armor, so this sample is exact.
            float armor = watch.player.healthHaver.Armor;
            float armorDrop = Mathf.Max(0f, watch.armor - armor);
            if (armorDrop > 0f)
            {
                watch.armorDropFrames++;
                if (0.5f * armorDrop > watch.maximumDrop) watch.maximumDrop = 0.5f * armorDrop;
                metalGearRatLaserPlayerHitEvents++;
                metalGearRatLaserArmorDropTotal += armorDrop;
                metalGearRatLaserPlayerWeightedDropTotal += 0.5f * armorDrop;
                metalGearRatLaserPlayerTotalDrop += 0.5f * armorDrop;
                if (metalGearRatLaserPlayerMinDrop < 0f || 0.5f * armorDrop < metalGearRatLaserPlayerMinDrop)
                    metalGearRatLaserPlayerMinDrop = 0.5f * armorDrop;
                if (projectileCasePhase == 2) metalGearRatLaserArmorDropPhase2 += armorDrop;
                else if (projectileCasePhase == 3) metalGearRatLaserArmorDropTail += armorDrop;
            }
            watch.armor = armor;
            if (watch.isGhost != 0) continue;
            if (watch.player.healthHaver.IsAlive) continue;
            if (watch.firstDownFrame >= 0) continue;
            watch.firstDownFrame = Time.frameCount;
            watch.firstDownSeconds = Time.realtimeSinceStartup - projectileCaseStarted;
            watch.firstDownUtcTicks = DateTime.UtcNow.Ticks;
            watch.downCount++;
            metalGearRatLaserPlayerDeaths++;
            if (metalGearRatLaserFirstDownFrame < 0)
            {
                metalGearRatLaserFirstDownFrame = watch.firstDownFrame;
                metalGearRatLaserFirstDownSeconds = watch.firstDownSeconds;
                metalGearRatLaserFirstDownUtcTicks = watch.firstDownUtcTicks;
                Log("METALGEARRAT-LASER player down index=" + watch.index + " primary=" + watch.isPrimary
                    + " ghost=" + watch.isGhost
                    + " frame=" + watch.firstDownFrame
                    + " seconds=" + watch.firstDownSeconds.ToString("F3", CultureInfo.InvariantCulture));
            }
        }
    }

    // #282v (fixture-only): validate the opt-in once at setup and log the host side as ignored. The
    // host is never forced down: its down books a team-wipe/settlement and would invalidate the run.
    private bool MetalGearRatLaserArmForceDown()
    {
        if (!MetalGearRatLaserForceDown) return true;
        if (MetalGearRatLaserForceDownSeconds < 0f)
        {
            metalGearRatLaserForceDownOutcome = "failed-invalid-seconds";
            InstanceFatal(false, "FAIL_HARNESS", "ETGM_FIXTURE_FORCE_DOWN=1 requires"
                + " ETGM_FIXTURE_FORCE_DOWN_SECONDS in [5,80]; got '"
                + (MetalGearRatLaserForceDownSecondsRaw ?? "") + "'");
            return false;
        }
        if (role != "B")
        {
            metalGearRatLaserForceDownOutcome = "ignored-role-A";
            Log("METALGEARRAT-LASER force-down ignored role=" + role + " (client-seat only)");
            return true;
        }
        metalGearRatLaserForceDownOutcome = "armed";
        Log("METALGEARRAT-LASER force-down armed role=B seconds="
            + MetalGearRatLaserForceDownSeconds.ToString("F1", CultureInfo.InvariantCulture));
        return true;
    }

    // #282v (fixture-only): one down of the client's own seat, by the game's own death entry
    // (PlayerController.Die) after zeroing health/armor the way the product's own fixture hook does
    // (src/EtgMultiplayerDeathSummary.cs:762-788); the product's CoopPlayerDeathPrefix
    // (src/EtgMultiplayerLifecycle.cs:200) books its normal down. Role B only, measured window only,
    // once; the fixture top-up skips !IsAlive, so the down is not healed back. Seconds are measured
    // from metalGearRatLaserStarted (the measured-window / phase-2 start), not projectileCaseStarted.
    private void MetalGearRatLaserMaybeForceDown()
    {
        if (!MetalGearRatLaserForceDown) return;
        if (metalGearRatLaserForceDownFired)
        {
            MetalGearRatLaserVerifyForceDown();
            return;
        }
        if (role != "B" || projectileCasePhase != 2) return;
        float seconds = Time.realtimeSinceStartup - metalGearRatLaserStarted;
        if (seconds < MetalGearRatLaserForceDownSeconds) return;
        metalGearRatLaserForceDownFired = true;
        metalGearRatLaserForceDownAtSeconds = seconds;
        metalGearRatLaserForceDownUtcTicks = DateTime.UtcNow.Ticks;
        metalGearRatLaserForceDownFrame = Time.frameCount;
        metalGearRatLaserForceDownVerifyFrame = Time.frameCount + 5;
        metalGearRatLaserForceDownOutcome = "pending";
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        metalGearRatLaserForceDownPlayerGhost = player != null && player.IsGhost ? 1 : 0;
        metalGearRatLaserForceDownPreventAllDamageBefore =
            player != null && player.healthHaver != null && player.healthHaver.PreventAllDamage ? 1 : 0;
        if (player == null || player.healthHaver == null || GameManager.Instance.PrimaryPlayer != player)
            metalGearRatLaserForceDownOutcome = "failed-no-player";
        else if (player.IsGhost)
            metalGearRatLaserForceDownOutcome = "failed-ghost";
        else if (player.healthHaver.PreventAllDamage)
            metalGearRatLaserForceDownOutcome = "failed-damage-disabled";
        else
            metalGearRatLaserForceDownOutcome = MetalGearRatLaserApplyForceDown(player);
        if (player != null && player.healthHaver != null)
        {
            metalGearRatLaserForceDownHealthAfter = player.healthHaver.GetCurrentHealth();
            metalGearRatLaserForceDownArmorAfter = player.healthHaver.Armor;
            metalGearRatLaserForceDownIsDead = player.healthHaver.IsDead ? 1 : 0;
            metalGearRatLaserForceDownLocalDowned = MetalGearRatLaserReadLocalDowned();
            metalGearRatLaserForceDownApplied =
                metalGearRatLaserForceDownIsDead == 1 && metalGearRatLaserForceDownLocalDowned == 1 ? 1 : 0;
            if (metalGearRatLaserForceDownApplied == 1)
                metalGearRatLaserForceDownDownedSeconds = Time.realtimeSinceStartup - metalGearRatLaserStarted;
        }
        Log("METALGEARRAT-LASER force-down request role=" + role
            + " base=windowStart seconds=" + seconds.ToString("F3", CultureInfo.InvariantCulture)
            + " outcome=" + metalGearRatLaserForceDownOutcome);
    }

    // The product's own fixture hook does exactly this (DeathSummary KillLocalPlayerForDeathPage):
    // zero health/armor, then call the game's own Die(Vector2), so CoopPlayerDeathPrefix sees IsDead
    // and books the down instead of letting the native death path run.
    private string MetalGearRatLaserApplyForceDown(PlayerController player)
    {
        MethodInfo die = typeof(PlayerController).GetMethod("Die",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null,
            new Type[] { typeof(Vector2) }, null);
        if (die == null) return "failed-no-death-entry";
        metalGearRatLaserForceDownHealthBefore = player.healthHaver.GetCurrentHealth();
        metalGearRatLaserForceDownArmorBefore = player.healthHaver.Armor;
        try
        {
            metalGearRatLaserForceDownClearing = true;
            try { player.healthHaver.ForceSetCurrentHealth(0f); }
            finally { metalGearRatLaserForceDownClearing = false; }
            player.healthHaver.Armor = 0f;
            die.Invoke(player, new object[] { Vector2.zero });
            return "applied";
        }
        catch (Exception error)
        {
            Exception cause = error is TargetInvocationException && error.InnerException != null
                ? error.InnerException : error;
            return "failed-" + cause.GetType().Name + ": " + cause.Message;
        }
    }

    private int MetalGearRatLaserReadLocalDowned()
    {
        try { return Field<bool>("localDowned") ? 1 : 0; }
        catch (Exception) { return -1; }
    }

    // Five frames after the request: the product's downing state is set synchronously in the Die
    // prefix, so this only catches a resurrection/undo. If neither IsDead nor localDowned remains,
    // the requested down did not take and the run may not claim it as covered.
    private void MetalGearRatLaserVerifyForceDown()
    {
        if (metalGearRatLaserForceDownVerified || metalGearRatLaserForceDownVerifyFrame < 0) return;
        if (Time.frameCount < metalGearRatLaserForceDownVerifyFrame) return;
        metalGearRatLaserForceDownVerified = true;
        PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
        bool dead = player != null && player.healthHaver != null && player.healthHaver.IsDead;
        metalGearRatLaserForceDownIsDead = dead ? 1 : 0;
        metalGearRatLaserForceDownLocalDowned = MetalGearRatLaserReadLocalDowned();
        metalGearRatLaserForceDownApplied =
            metalGearRatLaserForceDownIsDead == 1 && metalGearRatLaserForceDownLocalDowned == 1 ? 1 : 0;
        if (metalGearRatLaserForceDownLocalDowned != 1
            && metalGearRatLaserForceDownOutcome == "applied")
            metalGearRatLaserForceDownOutcome = dead
                ? "failed-isdead-without-localdowned" : "failed-not-down-after-5-frames";
        if (metalGearRatLaserForceDownOutcome.StartsWith("failed", StringComparison.Ordinal))
            MetalGearRatLaserUncovered("force-down", "the forced client down did not take ("
                + metalGearRatLaserForceDownOutcome + "), so V0 cannot be claimed");
        Log("METALGEARRAT-LASER force-down verify dead=" + metalGearRatLaserForceDownIsDead
            + " localDowned=" + metalGearRatLaserForceDownLocalDowned
            + " outcome=" + metalGearRatLaserForceDownOutcome);
    }

    private List<Dictionary<string, object>> MetalGearRatLaserHealthWatchRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        for (int i = 0; i < metalGearRatLaserHealthWatches.Count; i++)
        {
            MetalGearRatLaserHealthWatch watch = metalGearRatLaserHealthWatches[i];
            rows.Add(ChancebulonObject(
                "index", watch.index, "name", watch.name, "isPrimary", watch.isPrimary,
                "isGhost", watch.isGhost,
                "originalMaximum", watch.originalMaximum, "originalHealth", watch.originalHealth,
                "observedMaximum", watch.observedMaximum, "minHealth", watch.minHealth,
                "maximumDrop", watch.maximumDrop, "healthEvents", watch.events,
                "armorDropFrames", watch.armorDropFrames,
                "healthSamples", watch.samples, "downCount", watch.downCount,
                "firstDownFrame", watch.firstDownFrame, "firstDownSeconds", watch.firstDownSeconds,
                "firstDownUtcTicks", watch.firstDownUtcTicks, "aliveAtEnd", watch.aliveAtEnd));
        }
        return rows;
    }

    private int MetalGearRatLaserLocalPlayerCount()
    {
        int count = 0;
        for (int i = 0; i < metalGearRatLaserHealthWatches.Count; i++)
            if (metalGearRatLaserHealthWatches[i].isGhost == 0) count++;
        return count;
    }

    // The window a pairing statistic may use: [phase-2 start, first down of any watched player] or the
    // case end when nobody went down. Published so a later reader does not have to re-derive it.
    private long MetalGearRatLaserAliveWindowEndUtcTicks()
    {
        long end = metalGearRatLaserSurvivalWindowEndUtcTicks;
        for (int i = 0; i < metalGearRatLaserHealthWatches.Count; i++)
        {
            MetalGearRatLaserHealthWatch watch = metalGearRatLaserHealthWatches[i];
            if (watch.isGhost != 0 || watch.firstDownUtcTicks <= 0) continue;
            if (end <= 0 || watch.firstDownUtcTicks < end) end = watch.firstDownUtcTicks;
        }
        return end;
    }

    private IEnumerator MetalGearRatLaserChecks()
    {
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player == null || player.healthHaver == null)
        {
            InstanceFatal(false, "FAIL_HARNESS", "no primary player is available for the metal gear rat laser entry");
            yield break;
        }
        int oldFps = Application.targetFrameRate, oldVsync = QualitySettings.vSyncCount;
        int requestedGroups = int.Parse(Arg("-etgm-projectile-count"), CultureInfo.InvariantCulture);
        int seconds = int.Parse(Arg("-etgm-projectile-seconds"), CultureInfo.InvariantCulture);
        try
        {
            projectileInstanceIssue = MetalGearRatLaserIssueId;
            metalGearRatLaserMotion =
                String.Equals(Arg("-etgm-projectile-observation"), "Motion", StringComparison.OrdinalIgnoreCase);
            Application.targetFrameRate = int.Parse(Arg("-etgm-projectile-fps"), CultureInfo.InvariantCulture);
            QualitySettings.vSyncCount = 0;
            RoomHandler room = player.CurrentRoom;
            string problem;
            bool arenaRequested = ProjectileInstanceArena.Enabled;
            string arenaProblem;
            instanceArenaRequested = arenaRequested;
            instanceArenaIdentityOk = arenaRequested && ProjectileInstanceArena.Validate(room, out arenaProblem,
                out instanceArenaRoomIndex, out instanceArenaPrototypeIndex);
            if (!instanceArenaIdentityOk)
            {
                InstanceFatal(false, "FAIL_ARENA", "metal gear rat laser fixture arena is not established");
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
            // #283 (fixture-only): survivability. The old single write to PrimaryPlayer could not keep a
            // co-op client's own seat alive (it is not PrimaryPlayer) and was undone by the game's own
            // PlayerStats.RecalculateStats -> SetHealthMaximum. The shared fixture-health window raises
            // EVERY PlayerController this process has and re-arms the value on every frame, with the
            // per-player originals captured before the first raise and restored at teardown. It is a
            // fixture-health window, not a difficulty change: the character config, damage, collision and
            // authority are untouched, PreventAllDamage is still asserted false, and the value stays the
            // shared 1000-point fixture default (the product's own vitals path rejects maximum > 1000).
            MetalGearRatLaserArmFixtureHealth();
            if (!MetalGearRatLaserArmForceDown()) { WriteMetalGearRatLaserEvidence(); yield break; }
            metalGearRatLaserHealthStart = player.healthHaver.GetCurrentHealth();
            metalGearRatLaserArmorStart = player.healthHaver.Armor;
            metalGearRatLaserHealthStartCaptured = metalGearRatLaserFixtureHealthArmed;
            if (player.healthHaver.GetCurrentHealth() > player.healthHaver.GetMaxHealth() + .0001f)
            {
                InstanceFatal(false, "FAIL_HARNESS", "the player is above its health maximum, so the damage "
                    + "path is not in a usable state");
                yield break;
            }
            Vector2 center = room.area.UnitCenter;
            // Staging only: the actor sits on the room's own centre column so every beam has the same
            // clearance in every direction and the whole firing geometry fits the room camera fixture,
            // and the player stands clear of the beams so the ticket's own AimDirection has a target
            // that is not on top of a beam tip. No attack, script, prefab, collision, damage or VFX
            // value is changed.
            Vector2 actorPoint = center + new Vector2(0f, 2f);
            Vector2 playerPoint = center + new Vector2(role == "A" ? 8f : 7f, -8f);
            player.WarpToPoint(playerPoint, false, true);
            if (!DiscoverMetalGearRatLaser(out problem))
            {
                InstanceFatal(false, "FAIL_HARNESS", problem + " scanned=" + metalGearRatLaserBankScanned);
                WriteMetalGearRatLaserEvidence();
                yield break;
            }
            if (role == "A")
            {
                metalGearRatLaserActor = AIActor.Spawn(metalGearRatLaserPrefabToSpawn, actorPoint, room,
                    false, AIActor.AwakenAnimationType.Default, false);
                if (metalGearRatLaserActor == null || metalGearRatLaserActor.bulletBank == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "matched metal gear rat actor/bank could not be spawned");
                    WriteMetalGearRatLaserEvidence();
                    yield break;
                }
                metalGearRatLaserActorName = metalGearRatLaserActor.name;
                metalGearRatLaserBankName = metalGearRatLaserActor.bulletBank.name;
                if (metalGearRatLaserActor.behaviorSpeculator != null)
                    metalGearRatLaserActor.behaviorSpeculator.enabled = false;
                if (metalGearRatLaserActor.aiShooter != null) metalGearRatLaserActor.aiShooter.enabled = false;
                metalGearRatLaserActor.State = AIActor.ActorState.Normal;
                metalGearRatLaserActor.IsGone = false;
                // The original asks the bank for the player position, and AIBulletBank only answers
                // with a real player when the actor really has a target. The target is the live
                // player, set the same way the game's own target behaviour sets it.
                metalGearRatLaserActor.PlayerTarget = player;
                if (metalGearRatLaserActor.TargetRigidbody == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the spawned actor did not accept the live player as its target");
                    WriteMetalGearRatLaserEvidence();
                    yield break;
                }
                metalGearRatLaserBank = metalGearRatLaserActor.bulletBank;
                metalGearRatLaserBankShooters = metalGearRatLaserBank.GetComponents<AIBeamShooter>();
                if (!MetalGearRatLaserFindBehavior(out metalGearRatLaserBehavior, out problem)
                    || metalGearRatLaserBehavior == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    WriteMetalGearRatLaserEvidence();
                    yield break;
                }
                metalGearRatLaserScriptName = metalGearRatLaserBehavior.BulletScript.scriptTypeName;
                if (metalGearRatLaserBehavior.ShootPoint == null)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched beams behavior exposes no ShootPoint, "
                        + "so the original Fire() could not create its BulletScriptSource");
                    WriteMetalGearRatLaserEvidence();
                    yield break;
                }
                if (metalGearRatLaserBehavior.firingTime < MetalGearRatLaserMinimumFiringTime)
                {
                    InstanceFatal(false, "FAIL_HARNESS", "the matched prefab's own firingTime is "
                        + metalGearRatLaserBehavior.firingTime + "s, which cannot carry the ticket's "
                        + MetalGearRatLaserMinimumSpawnsPerInvocation + " spawns at "
                        + MetalGearRatLaserSpawnIntervalTicks + " ticks apart");
                    WriteMetalGearRatLaserEvidence();
                    yield break;
                }
                if (!MetalGearRatLaserWireBehavior(out problem))
                {
                    InstanceFatal(false, "FAIL_HARNESS", problem);
                    WriteMetalGearRatLaserEvidence();
                    yield break;
                }
                metalGearRatLaserBank.OnBulletSpawned += OnMetalGearRatLaserSpawned;
                yield return Wait("Metal gear rat laser native bank registered", delegate {
                    foreach (DictionaryEntry entry in Field<IDictionary>("enemyStates"))
                        if (Member<AIActor>(entry.Value, "actor") == metalGearRatLaserActor) return true;
                    return false;
                }, 10f);
            }
            yield return Barrier("metalgearrat-laser-ready");
            projectileCaseFrames = new List<ProjectileCaseFrame>(20000);
            projectileCaseFrameDrops = 0;
            projectileCaseMap = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            projectileCaseStarted = Time.realtimeSinceStartup;
            BeginProjectileCasePhase(1);
            yield return new WaitForSeconds(2f);
            yield return Barrier("metalgearrat-laser-idle");
            metalGearRatLaserIdleFrame = Time.frameCount;
            metalGearRatLaserIdleAt = Time.realtimeSinceStartup;
            metalGearRatLaserIdleUtcTicks = DateTime.UtcNow.Ticks;
            ScanMetalGearRatLaserBeamsOnce();
            BeginProjectileCasePhase(2);
            metalGearRatLaserPhase2StartUtcTicks = DateTime.UtcNow.Ticks;
            metalGearRatLaserRunning = true;
            metalGearRatLaserStarted = Time.realtimeSinceStartup;
            // The measured window opens BEFORE the first invocation fires and stays open while rounds
            // keep coming: the window is what must contain the bullets, not the other way round.
            float until = Time.realtimeSinceStartup + seconds;
            yield return Barrier("metalgearrat-laser-observers-ready");
            int roundsKept = 0, seedRound = 0;
            if (role == "A")
            {
                // Motion keeps the first invocation that really satisfies the ticket, retrying seeds up
                // to the contract's 32-round cap. Performance runs the requested number of complete
                // invocations, each of which must satisfy it. Each invocation is one complete original
                // attack: both bound modes keep the beams and the endpoint bullets, so nothing is
                // removed to buy a stress gain.
                int wanted = metalGearRatLaserMotion ? 1 : Math.Max(1, requestedGroups);
                while (roundsKept < wanted && seedRound < MetalGearRatLaserMaxRounds
                    && Time.realtimeSinceStartup < until)
                {
                    yield return StartCoroutine(MetalGearRatLaserRound(seedRound, 1000003 + seedRound * 7919));
                    MetalGearRatLaserInvocation run = metalGearRatLaserInvocations[metalGearRatLaserInvocations.Count - 1];
                    if (run.usable) roundsKept++;
                    else Log("METALGEARRAT-LASER round=" + seedRound + " did not produce a usable invocation: "
                        + (run.failure == null ? "fewer than " + MetalGearRatLaserMinimumSpawnsPerInvocation
                            + " real spawns (" + run.nodes + ")" : run.failure));
                    seedRound++;
                    if (Time.realtimeSinceStartup < until && roundsKept < wanted)
                        yield return new WaitForSeconds(1f);
                }
                if (metalGearRatLaserMotion)
                    Log("METALGEARRAT-LASER motion rounds=" + roundsKept + " seeds=" + seedRound
                        + " window-remaining=" + (until - Time.realtimeSinceStartup).ToString("F3", CultureInfo.InvariantCulture));
                if (roundsKept < wanted)
                    MetalGearRatLaserHarnessFailure("only " + roundsKept + " of " + wanted
                        + " requested complete invocations satisfied the laser ticket within " + seedRound
                        + " seeds; the seeds and per-round counts are in the evidence");
            }
            // The tail is spent with the invocation's own bullets still in the world, so the dwell,
            // the turn, the ramp and the real termination are all observed inside the measured window.
            float tailUntil = Time.realtimeSinceStartup + MetalGearRatLaserTailSeconds;
            while (Time.realtimeSinceStartup < until || Time.realtimeSinceStartup < tailUntil)
            {
                if (MetalGearRatLaserCaptureDue())
                {
                    yield return StartCoroutine(CaptureMetalGearRatLaserInFire("tail"));
                    continue;
                }
                if (Time.realtimeSinceStartup >= until && Time.realtimeSinceStartup >= tailUntil) break;
                yield return null;
            }
            metalGearRatLaserObservedSeconds = Time.realtimeSinceStartup - metalGearRatLaserStarted;
            metalGearRatLaserVolleyCoveredWindow = metalGearRatLaserWindowBulletFrames > 0;
            BeginProjectileCasePhase(3);
            yield return new WaitForSeconds(3f);
            ValidateMetalGearRatLaser();
            WriteMetalGearRatLaserEvidence();
            yield return Barrier("metalgearrat-laser-evidence");
            if (metalGearRatLaserHarnessFailed)
                InstanceFatal(false, "FAIL_HARNESS",
                    metalGearRatLaserHarnessReason ?? "metal gear rat laser harness did not produce a usable attack");
            else
                Check(metalGearRatLaserPassed, "original MetalGearRatLaserBullets1 laser-endpoint observations recorded");
            yield return Barrier("metalgearrat-laser-complete");
        }
        finally
        {
            metalGearRatLaserRunning = false;
            BeginProjectileCasePhase(0);
            Application.targetFrameRate = oldFps;
            QualitySettings.vSyncCount = oldVsync;
            if (metalGearRatLaserBank != null) metalGearRatLaserBank.OnBulletSpawned -= OnMetalGearRatLaserSpawned;
            foreach (MetalGearRatLaserNode node in metalGearRatLaserNodeList)
                if (node.projectile != null) node.projectile.DieInAir();
            if (metalGearRatLaserActor != null) UnityEngine.Object.Destroy(metalGearRatLaserActor.gameObject);
            CaptureMetalGearRatLaserHealthEnd();
            // Teardown ownership stays with the shared window: it restores every captured player to its
            // own pre-raise value. The fixture no longer writes a restore of its own, so an original can
            // never be captured after a raise or be overwritten by two competing restores.
            MetalGearRatLaserDisarmFixtureHealth();
            if (MetalGearRatLaserForceDown && role == "B" && !metalGearRatLaserForceDownFired)
                MetalGearRatLaserUncovered("force-down",
                    "ETGM_FIXTURE_FORCE_DOWN=1 was set but the trigger never became due (outcome="
                    + metalGearRatLaserForceDownOutcome + ")");
            metalGearRatLaserSurvivalWindowEndUtcTicks = DateTime.UtcNow.Ticks;
            if (metalGearRatLaserFixtureHealthArmed) fixtureHealthRestored = InstanceRestoreFixtureHealth();
            Log("METALGEARRAT-LASER fixture-health restored=" + fixtureHealthRestored
                + " players=" + metalGearRatLaserHealthWatches.Count
                + " down=" + metalGearRatLaserPlayerDeaths
                + " minHealth=" + metalGearRatLaserPlayerMinHealth.ToString("F1", CultureInfo.InvariantCulture));
            WriteMetalGearRatLaserEvidence();
        }
    }

    private void MetalGearRatLaserPublishGroups()
    {
        foreach (string group in metalGearRatLaserGroupOrder)
            if (!metalGearRatLaserGroups.ContainsKey(group))
                metalGearRatLaserGroups.Add(group, new List<Dictionary<string, object>>());
        MetalGearRatLaserGroupObject();
        MetalGearRatLaserGroupWindow();
        MetalGearRatLaserGroupSync();
        MetalGearRatLaserGroupScreen();
    }

    // The window really had bullets in it, or the harness says it did not cover the attack. This is a
    // harness shortfall, not a product verdict, and it is never silently a pass.
    private void MetalGearRatLaserGroupWindow()
    {
        string group = "performance";
        metalGearRatLaserGroup = group;
        MetalGearRatLaserGroup(group, metalGearRatLaserWindowBulletFrames > 0,
            "measured window contained frames with live projectiles: " + metalGearRatLaserWindowBulletFrames
            + " of " + metalGearRatLaserWindowFrames + " frames, peak " + metalGearRatLaserWindowPeakBullets);
        if (metalGearRatLaserWindowBulletFrames == 0)
        {
            MetalGearRatLaserUnobserved(group, "a frame with live bullets inside the measured window",
                "the window sampled " + metalGearRatLaserWindowFrames
                + " frames and none of them had a projectile in the world, so sampleSeconds measured silence");
            MetalGearRatLaserHarnessFailure("the measured window contained no frame with live bullets ("
                + metalGearRatLaserWindowFrames + " frames sampled)");
        }
    }

    // The bounded node table and the bounded per-node series. A truncated table cannot answer "how
    // many bullets this attack produced" nor "was every spawn point a real beam endpoint", so each
    // bound is named through the unobserved mechanism, which fails the group row and the verdict.
    private void MetalGearRatLaserGroupObject()
    {
        string group = "objectExists";
        metalGearRatLaserGroup = group;
        if (role != "A") return;
        MetalGearRatLaserGroup(group, metalGearRatLaserUnbound == 0,
            "every native spawn was an original LaserBullet of an open invocation: unbound="
            + metalGearRatLaserUnbound);
        if (metalGearRatLaserUnbound > 0)
            MetalGearRatLaserUnobserved(group, "every native spawn attributed to an invocation",
                metalGearRatLaserUnbound + " bank spawn(s) were not an original LaserBullet of the open "
                + "invocation, so they were recorded as unbound instead of being guessed into a round");
        // The bounded node table: a dropped node is a required observation that was not taken.
        if (metalGearRatLaserNodesDropped > 0)
            MetalGearRatLaserUnobserved(group, "every projectile this attack really produced",
                metalGearRatLaserNodesDropped + " node(s) were discarded after the table reached its "
                + MetalGearRatLaserMaximumNodes + "-entry bound, so the produced bullet set is truncated");
        if (metalGearRatLaserSamplesDropped > 0)
            MetalGearRatLaserUnobserved(group, "the complete per-tick series of every laser bullet",
                metalGearRatLaserSamplesDropped + " per-tick sample(s) were discarded after a node's series "
                + "reached its " + MetalGearRatLaserMaximumSamples + "-sample bound");
        if (metalGearRatLaserBeamsDropped > 0)
            MetalGearRatLaserUnobserved(group, "every live beam of the fired volley",
                metalGearRatLaserBeamsDropped + " beam candidate(s) were discarded after the candidate list "
                + "reached its " + MetalGearRatLaserMaximumBeams + "-entry bound, so a spawn point's beam "
                + "attribution is incomplete");
    }

    // What the client really received, by id. Nothing here is answered by the authority's own numbers:
    // every value comes from the replica table on this peer.
    private void MetalGearRatLaserGroupSync()
    {
        metalGearRatLaserGroup = "peersSync";
        if (role == "A")
        {
            MetalGearRatLaserGroup("peersSync", metalGearRatLaserHostIds.Count > 0,
                "authority published its laser-bullet world ids: " + metalGearRatLaserHostIds.Count);
            if (metalGearRatLaserHostIds.Count == 0)
                MetalGearRatLaserUnobserved("peersSync", "the laser bullet's world id on the authority",
                    "no recorded laser node carried a non-zero world id");
            return;
        }
        MetalGearRatLaserGroup("peersSync", metalGearRatLaserRemoteReceived > 0,
            "client received replicated projectiles in remoteProjectiles: " + metalGearRatLaserRemoteReceived);
        MetalGearRatLaserGroup("peersSync", metalGearRatLaserRemoteSampled > 0,
            "at least one replica resolved a live Projectile and was sampled: " + metalGearRatLaserRemoteSampled);
        MetalGearRatLaserGroup("peersSync", metalGearRatLaserRemoteReceived > 0
            && metalGearRatLaserRemoteMissingSprite == 0,
            "every sampled replica resolved a real sprite: missingSpriteSamples=" + metalGearRatLaserRemoteMissingSprite);
        MetalGearRatLaserGroup("peersSync", metalGearRatLaserRemoteRendererDisabled == 0,
            "no sampled replica had a disabled renderer: disabledSamples=" + metalGearRatLaserRemoteRendererDisabled);
        bool series = false;
        foreach (Dictionary<string, object> row in metalGearRatLaserRemoteRows)
            if (((List<Dictionary<string, object>>)row["positions"]).Count > 1) series = true;
        MetalGearRatLaserGroup("peersSync", series, "at least one replica has a non-empty per-tick trajectory series");
        MetalGearRatLaserGroup("peersSync", metalGearRatLaserRemoteOnScreen > 0,
            "at least one replica was inside the camera viewport: onScreenSamples=" + metalGearRatLaserRemoteOnScreen);
        if (metalGearRatLaserRemoteReceived == 0)
            MetalGearRatLaserUnobserved("peersSync", "a replicated projectile received on the client",
                "remoteProjectiles was empty for the whole window, so no received bullet was ever validated");
        if (metalGearRatLaserRemoteSampled == 0)
            MetalGearRatLaserUnobserved("peersSync", "a replica whose Projectile really existed",
                "every received replica had a null or destroyed Projectile, which is a not-observed state");
        if (metalGearRatLaserRemoteOnScreen == 0)
            MetalGearRatLaserUnobserved("peersSync", "a received replica seen inside the viewport",
                "no replica projected inside the camera rectangle at any sampled frame");
        // A truncated replica table cannot answer "which ids arrived": the wrapper joins the
        // authority's ids against exactly this table, so a cap hit here would masquerade as a sync gap.
        if (metalGearRatLaserRemoteIdsDropped > 0)
            MetalGearRatLaserUnobserved("peersSync", "every replicated projectile id in the replica table",
                metalGearRatLaserRemoteIdsDropped + " replica id(s) were discarded after the table reached its "
                + MetalGearRatLaserRemoteMaximumIds + "-entry bound, so the received id set is truncated and "
                + "cannot be compared with the authority's published ids");
        if (metalGearRatLaserRemoteRowsDropped > 0)
            MetalGearRatLaserUnobserved("peersSync", "the complete per-replica trajectory series",
                metalGearRatLaserRemoteRowsDropped + " per-replica position sample(s) were discarded at the "
                + MetalGearRatLaserRemoteMaximumSamples + "-sample bound");
    }

    // The real screen evidence and the real picture, per peer, both of them named and neither one
    // standing in for the other.
    private void MetalGearRatLaserGroupScreen()
    {
        string group = "screenVisible";
        metalGearRatLaserGroup = group;
        bool nodeOnScreen = false, cameraRead = false, beamOnScreen = false;
        foreach (MetalGearRatLaserNode node in metalGearRatLaserNodeList)
        {
            if (node.cameraSampled) cameraRead = true;
            if (node.screenSamples > 0 && node.onScreenSamples > 0) nodeOnScreen = true;
        }
        if (role == "A")
        {
            // The ticket's visual claim covers the real beam AND the bullet it spawns, and the two are
            // separate objects, so each is measured on its own instead of one standing for the other.
            // The beam half is read from the per-frame samples taken while the shooters were really
            // firing (see ObserveMetalGearRatLaserFrame); reading the beam here, at validation time,
            // could only ever see the behaviour's own already-stopped beams.
            beamOnScreen = metalGearRatLaserBeamOnScreenSamples > 0;
            MetalGearRatLaserGroup(group, nodeOnScreen,
                "a recorded laser bullet projected inside the camera rectangle on at least one sampled frame");
            if (!nodeOnScreen)
                MetalGearRatLaserUnobserved(group, "a laser bullet inside the camera viewport",
                    "no sampled frame put a bullet's centre inside the viewport rectangle, so the run "
                    + "cannot claim any bullet was ever on screen");
            MetalGearRatLaserGroup(group, beamOnScreen,
                "a really firing beam's own origin projected inside the camera rectangle on a sampled"
                + " frame: beamOnScreenSamples=" + metalGearRatLaserBeamOnScreenSamples
                + " of " + metalGearRatLaserBeamSampledFrames + " frames that carried a firing beam");
            if (!beamOnScreen)
                MetalGearRatLaserUnobserved(group, "a real beam visible inside the viewport",
                    "no live firing shooter's beam origin projected inside the camera rectangle on any"
                    + " sampled frame of the window (" + metalGearRatLaserBeamSampledFrames
                    + " frames carried a firing beam)");
            MetalGearRatLaserGroup(group, cameraRead, "the main camera was readable while sampling");
            if (!cameraRead)
                MetalGearRatLaserUnobserved(group, "a readable main camera",
                    "GameManager.MainCameraController.Camera was unavailable for the whole window");
        }
        bool landed = false;
        foreach (Dictionary<string, object> row in metalGearRatLaserInFireCaptures)
            if ((bool)row["landed"]) landed = true;
        MetalGearRatLaserGroup(group, landed, "an in-fire screenshot landed on disk on this peer");
        if (!landed)
            MetalGearRatLaserUnobserved(group, "an in-fire screenshot on peer " + role,
                metalGearRatLaserCaptureRequested
                    ? "a capture was requested while bullets were alive but no non-empty PNG appeared within the timeout"
                    : "no capture was ever requested: no frame in the window had a live projectile to photograph");
        if (metalGearRatLaserCaptureFailed > 0)
            MetalGearRatLaserUnobserved(group, "every requested capture landed",
                metalGearRatLaserCaptureFailed + " capture request(s) never produced a non-empty file");
        // The whole-room camera fixture is what makes the beams and their tips fit one frame at all.
        if (metalGearRatLaserSawRoomCameraCertificate)
            MetalGearRatLaserGroup(group, metalGearRatLaserCameraFixtureFrames > 0,
                "the room camera fixture owned the camera while the attack ran: fixtureFrames="
                + metalGearRatLaserCameraFixtureFrames + " nativeFrames=" + metalGearRatLaserCameraNativeFrames);
        if (metalGearRatLaserSawRoomCameraCertificate && metalGearRatLaserCameraFixtureFrames == 0)
            MetalGearRatLaserUnobserved(group, "the whole-room camera fixture posed the camera",
                "the fixture was enabled but never owned the camera during the window ("
                + metalGearRatLaserCameraNativeFrames + " frames stayed native), so the picture is a "
                + "native-zoom view that cannot contain the whole firing geometry");
    }

    private void ValidateMetalGearRatLaser()
    {
        List<MetalGearRatLaserInvocation> kept = MetalGearRatLaserKeptInvocations();
        List<MetalGearRatLaserNode> nodes = MetalGearRatLaserKeptNodes();
        metalGearRatLaserGroup = "objectExists";
        // The authority's own world ids, published top-level so the wrapper's join needs no
        // interpretation.
        metalGearRatLaserHostIds.Clear();
        foreach (MetalGearRatLaserNode node in nodes)
            if (node.worldId != 0 && !metalGearRatLaserHostIds.Contains(node.worldId))
                metalGearRatLaserHostIds.Add(node.worldId);
        MetalGearRatLaserCheck(role != "A" || kept.Count > 0,
            "at least one complete original invocation satisfied the laser ticket");
        MetalGearRatLaserCheck(projectileCaseFrameDrops == 0, "bounded frame series has no dropped rows");
        MetalGearRatLaserCheck(metalGearRatLaserDuplicates == 0, "no bullet was recorded twice");
        // The beam-shooter identity the whole ticket rests on: the bank's own array is what the root
        // script reads, and the behaviour's list must be the same objects or the beams the driver
        // pumps are not the beams the script samples. Only the authority owns this bank: the client
        // never spawns the actor (that block is role A only above), so scoring the client's empty
        // field would be a fixture artifact rather than a product failure. The client publishes
        // bankBinding=not-applicable instead of a zero that would read as "the bank had no shooters".
        if (role == "A")
            MetalGearRatLaserCheck(metalGearRatLaserBankShooters != null
                && metalGearRatLaserBankShooters.Length >= MetalGearRatLaserMinimumBeams,
                "the bank really carries at least " + MetalGearRatLaserMinimumBeams + " AIBeamShooter components: "
                + (metalGearRatLaserBankShooters == null ? 0 : metalGearRatLaserBankShooters.Length));
        // The beam resource identity was read from the live beam the runtime produced at the moment
        // the original's own Fire() had every shooter up (see MetalGearRatLaserCaptureBeamIdentity);
        // it is never a name written here as a stand-in. A run that started beams but never resolved
        // one is a required observation that was not taken, so it is named rather than dropped.
        if (role == "A")
        {
            MetalGearRatLaserCheck(metalGearRatLaserBeamType != null,
                "the real beam object was identified so the spawn point could be measured against it: "
                + metalGearRatLaserBeamType);
            if (metalGearRatLaserBeamType == null)
                MetalGearRatLaserUnobserved("objectExists", "the real beam object the spawn point uses",
                    "the attack started its shooters but no live LaserBeam object could be read, so the"
                    + " beam resource the ticket's spawn point is defined against was never identified");
        }
        if (role == "B")
        {
            MetalGearRatLaserCheck(metalGearRatLaserInvocations.Count == 0 && metalGearRatLaserNodeList.Count == 0,
                "client does not execute another original attack");
            MetalGearRatLaserPublishGroups();
            metalGearRatLaserValidated = true;
            metalGearRatLaserPassed = MetalGearRatLaserAllChecks();
            return;
        }
        // #287: the restore ledger is a run-level total, so it is zeroed once per validated authority
        // run and accumulated invocation by invocation below; the client returned above and keeps -1.
        metalGearRatLaserTileRestoreSeen = 0;
        metalGearRatLaserTileRestoreMissing = 0;
        metalGearRatLaserTileRestoreInvalid = 0;
        if (kept.Count == 0)
        {
            MetalGearRatLaserHarnessFailure("all " + metalGearRatLaserSeedsTried + " recorded seeds ran without a "
                + "usable invocation; the seeds and per-round counts are in the evidence");
            metalGearRatLaserValidated = true;
            return;
        }
        // A ticket is a property of ONE complete original invocation: the 25-tick cadence and the
        // per-beam endpoint geometry only exist inside a single attack. Each kept invocation is
        // therefore validated on its own nodes, so Performance still demands that every one of its
        // Groups invocations satisfies the ticket on its own.
        for (int i = 0; i < kept.Count; i++)
        {
            List<MetalGearRatLaserInvocation> one = new List<MetalGearRatLaserInvocation>();
            one.Add(kept[i]);
            MetalGearRatLaserValidateInvocation(one);
        }
        MetalGearRatLaserPublishGroups();
        metalGearRatLaserValidated = true;
        metalGearRatLaserPassed = MetalGearRatLaserAllChecks();
    }

    private List<MetalGearRatLaserInvocation> MetalGearRatLaserKeptInvocations()
    {
        List<MetalGearRatLaserInvocation> kept = new List<MetalGearRatLaserInvocation>();
        foreach (MetalGearRatLaserInvocation invocation in metalGearRatLaserInvocations)
            if (invocation.usable) kept.Add(invocation);
        return kept;
    }

    private List<MetalGearRatLaserNode> MetalGearRatLaserKeptNodes()
    {
        List<MetalGearRatLaserNode> nodes = new List<MetalGearRatLaserNode>();
        foreach (MetalGearRatLaserInvocation invocation in metalGearRatLaserInvocations)
            if (invocation.usable) nodes.AddRange(invocation.nodeList);
        return nodes;
    }

    private void MetalGearRatLaserValidateInvocation(List<MetalGearRatLaserInvocation> kept)
    {
        MetalGearRatLaserInvocation invocation = kept[0];
        string roundTag = " (round " + invocation.round + ")";
        List<MetalGearRatLaserNode> nodes = new List<MetalGearRatLaserNode>(invocation.nodeList);
        // -------------------------------------------------------------- the 25-tick cadence
        MetalGearRatLaserCheck(nodes.Count >= MetalGearRatLaserMinimumSpawnsPerInvocation,
            "the original root fired at least " + MetalGearRatLaserMinimumSpawnsPerInvocation
            + " laser bullets in this invocation (" + nodes.Count + " recorded)" + roundTag);
        MetalGearRatLaserCheck(invocation.spawnTicksDropped == 0,
            "the invocation's own spawn-tick list is complete" + roundTag);
        if (invocation.spawnTicksDropped > 0)
            MetalGearRatLaserUnobserved("objectExists", "the invocation's complete spawn-tick list",
                invocation.spawnTicksDropped + " spawn tick(s) were discarded at the "
                + MetalGearRatLaserMaximumSpawnsPerRound + "-entry bound of the invocation record");
        MetalGearRatLaserCheck(invocation.spawnTicks.Count > 0
            && invocation.spawnTicks[0] == MetalGearRatLaserFirstSpawnTick,
            "the root's first spawn ran on its " + MetalGearRatLaserFirstSpawnTick
            + "th tick, where Wait(25)'s m_wait arithmetic puts it: " + MetalGearRatLaserTickList(invocation.spawnTicks)
            + roundTag);
        bool spacingOk = invocation.spawnTicks.Count >= 2;
        for (int i = 1; i < invocation.spawnTicks.Count && spacingOk; i++)
            if (invocation.spawnTicks[i] - invocation.spawnTicks[i - 1] != MetalGearRatLaserSpawnIntervalTicks)
                spacingOk = false;
        MetalGearRatLaserCheck(spacingOk && invocation.spawnTicks.Count >= 2,
            "every recorded spawn is exactly " + MetalGearRatLaserSpawnIntervalTicks
            + " root ticks after the previous one: " + MetalGearRatLaserTickList(invocation.spawnTicks) + roundTag);
        MetalGearRatLaserCheck(nodes.Count == invocation.spawnTicks.Count,
            "every recorded node carries its own root tick (" + nodes.Count + " nodes, "
            + invocation.spawnTicks.Count + " ticks)" + roundTag);
        // -------------------------------------------------------------- the beam end and the dwell
        int endpointOk = 0, endpointFiringOk = 0, bestSecondOk = 0, endpointCandidates = 0;
        int ignoreCalled = 0, ignoreRight = 0, restoreSeen = 0, restoreMissing = 0, restoreInvalid = 0;
        int turnOk = 0, turnBad = 0, rampOk = 0, rampEarlyOk = 0, rampBad = 0;
        int spawnZeroOk = 0, spawnZeroBad = 0, positionBad = 0, speedBad = 0, moveBad = 0, earlyBad = 0;
        int aimScored = 0, aimBad = 0, endsObserved = 0, identityOk = 0, worldIdsOk = 0;
        foreach (MetalGearRatLaserNode node in nodes)
        {
            string tag = " laser index " + node.invocationIndex + " round " + invocation.round;
            endpointCandidates += node.candidateCount;
            if (node.endpointBestIndex >= 0
                && !float.IsNaN(node.endpointBestResidual)
                && node.endpointBestResidual <= MetalGearRatLaserEndpointTolerance) endpointOk++;
            if (node.endpointFiringMatches > 0) endpointFiringOk++;
            // The spawn point must pin down ONE beam: a coincidence that fitted two shooters would mean
            // the geometry did not discriminate, and that is published rather than read as a pass.
            if (node.endpointMatches == 1) bestSecondOk++;
            if (node.ignoreCalls == 1) ignoreCalled++;
            if (node.ignoreCalls == 1 && node.ignoreWrongArgument == 0) ignoreRight++;
            if (node.turnTick == MetalGearRatLaserTurnTick) turnOk++; else turnBad++;
            // The ramp outcome is classified from this node's own recorded series. A node that lived
            // to tick 90 must have finished the ramp there; a node the original's own prefab
            // terminated before then is a native early end, acceptable only if it happened after the
            // turn (not during the dwell), the turn was really observed (firstMoveTick), and a native
            // termination was really recorded. Anything else is a failure, not a coverage gap.
            bool rampCompleted = node.rampEndTick == MetalGearRatLaserRampEndTick;
            bool endedEarly = !rampCompleted && node.endTick >= 0
                && node.endTick < MetalGearRatLaserRampEndTick;
            node.rampCompleted = rampCompleted;
            node.endedEarly = endedEarly;
            // #287: the restore split reads the classification just made, so it must run after
            // node.endedEarly is set. A node that never ran the original's own IgnoreTileCollisionsFor
            // is not absorbed here: the ignoreCalls check above owns that case.
            if (node.ignoreCalls == 1 && node.tileCollisionRestored)
            {
                restoreSeen++;
                metalGearRatLaserTileRestoreSeen++;
            }
            else if (node.ignoreCalls == 1 && !node.tileCollisionRestored && node.endedEarly)
            {
                restoreMissing++;
                metalGearRatLaserTileRestoreMissing++;
            }
            else if (node.ignoreCalls == 1 && !node.tileCollisionRestored && !node.endedEarly)
            {
                restoreInvalid++;
                metalGearRatLaserTileRestoreInvalid++;
            }
            if (rampCompleted) rampOk++;
            else if (endedEarly && node.endTick >= MetalGearRatLaserTurnTick
                && node.firstMoveTick == MetalGearRatLaserTurnTick
                && !String.IsNullOrEmpty(node.nativeTermination)) rampEarlyOk++;
            else rampBad++;
            if (Mathf.Abs(node.spawnDirection) <= MetalGearRatLaserAngleTolerance
                && Mathf.Abs(node.spawnSpeed) <= MetalGearRatLaserSpeedTolerance) spawnZeroOk++;
            else spawnZeroBad++;
            if (node.positionBad > 0) positionBad++;
            if (node.speedBad > 0) speedBad++;
            if (node.moveBad > 0) moveBad++;
            if (node.directionEarlyBad > 0) earlyBad++;
            if (!float.IsNaN(node.aimResidual)) { aimScored++; if (Mathf.Abs(node.aimResidual) > MetalGearRatLaserAimTolerance) aimBad++; }
            if (node.endTick >= 0) endsObserved++;
            if (node.prefab != null && node.sprite != null && node.width > 0f && node.height > 0f
                && node.rendererEnabled && node.damage > 0f && node.hitsPlayer) identityOk++;
            if (node.worldId != 0) worldIdsOk++;
        }
        MetalGearRatLaserCheck(endpointCandidates > 0 && endpointOk == nodes.Count,
            "every laser bullet spawned exactly on a live beam's own Origin + normalized(Direction) *"
            + " MaxBeamLength: " + endpointOk + " of " + nodes.Count + roundTag);
        MetalGearRatLaserCheck(endpointFiringOk == nodes.Count,
            "the beam that matched the spawn point was really firing: " + endpointFiringOk + " of "
            + nodes.Count + roundTag);
        MetalGearRatLaserCheck(bestSecondOk == nodes.Count,
            "each spawn point discriminated exactly one beam, so the endpoint attribution is not a"
            + " coincidence: " + bestSecondOk + " of " + nodes.Count + roundTag);
        if (endpointOk != nodes.Count)
            MetalGearRatLaserUnobserved("objectExists", "a spawn point on a real beam end",
                (nodes.Count - endpointOk) + " of " + nodes.Count + " laser bullets did not match any live"
                + " shooter's own endpoint within " + MetalGearRatLaserEndpointTolerance + " units");
        MetalGearRatLaserCheck(ignoreRight == nodes.Count,
            "every laser bullet ran the original's own IgnoreTileCollisionsFor(1.25): " + ignoreRight
            + " of " + nodes.Count + " called it exactly once with 1.25s" + roundTag);
        if (ignoreCalled != nodes.Count)
            MetalGearRatLaserUnobserved("objectExists", "the original's own tile-ignore call",
                (nodes.Count - ignoreCalled) + " of " + nodes.Count + " laser bullets never ran"
                + " IgnoreTileCollisionsFor at all");
        // #287: an outlived node that never showed the restore is a failure, not a coverage gap, so the
        // driver's verdict here matches the wrapper's own final tile criterion. The sentence reports the
        // ledger's restoreSeen count instead of inferring it from nodes.Count.
        MetalGearRatLaserCheck(restoreInvalid == 0,
            "every laser bullet that outlived the original's 60-tick dwell showed Projectile.Update"
            + " restoring its tile collisions: " + restoreSeen + " of " + nodes.Count + roundTag);
        if (restoreInvalid > 0)
            MetalGearRatLaserUnobserved("objectExists",
                "the moment tile collisions came back for a laser bullet that outlived its dwell",
                restoreInvalid + " of " + nodes.Count + " laser bullets outlived the dwell without"
                + " Projectile.Update restoring CollideWithTileMap");
        MetalGearRatLaserCheck(spawnZeroOk == nodes.Count,
            "every laser bullet was born with Direction 0 and Speed 0, i.e. sitting on the beam tip: "
            + spawnZeroOk + " of " + nodes.Count + roundTag);
        MetalGearRatLaserCheck(turnOk == nodes.Count && rampOk + rampEarlyOk == nodes.Count,
            "every laser bullet stayed still for the original's 60-tick Wait and then turned, and each"
            + " either finished its 30-tick ramp or was ended by the original's own native termination"
            + " after the turn: turnTick==61 " + turnOk + " of " + nodes.Count + ", rampEndTick==90 "
            + rampOk + " of " + nodes.Count + ", native-ended-after-turn " + rampEarlyOk + " of "
            + nodes.Count + roundTag);
        if (rampBad > 0)
            MetalGearRatLaserUnobserved("objectExists", "every laser bullet's own ramp outcome",
                rampBad + " of " + nodes.Count + " laser bullets neither finished the 30-tick ramp on"
                + " tick 90 nor ended early by a recorded native termination after the turn, so their"
                + " acceleration could not be scored");
        MetalGearRatLaserCheck(moveBad == 0 && earlyBad == 0,
            "no laser bullet moved or turned during its dwell: moving=" + moveBad + " earlyTurn=" + earlyBad
            + roundTag);
        MetalGearRatLaserCheck(positionBad == 0 && speedBad == 0,
            "every sampled laser position and speed equals the original's own 11/30-per-tick ramp:"
            + " positionViolations=" + positionBad + " speedViolations=" + speedBad + roundTag);
        MetalGearRatLaserCheck(aimScored == nodes.Count && aimBad == 0,
            "every laser bullet's Direction at the turn equals AimDirection against the bank's own"
            + " PlayerPosition and the pre-step position: scored=" + aimScored + " out of tolerance="
            + aimBad + roundTag);
        MetalGearRatLaserCheck(identityOk == nodes.Count,
            "every laser bullet carried the original's real resource, dimensions, damage and player"
            + " collision: " + identityOk + " of " + nodes.Count + roundTag);
        MetalGearRatLaserCheck(worldIdsOk == nodes.Count,
            "every laser bullet was assigned a real world id: " + worldIdsOk + " of " + nodes.Count + roundTag);
        MetalGearRatLaserCheck(endsObserved == nodes.Count,
            "every laser bullet reached a real termination: " + endsObserved + " of " + nodes.Count + roundTag);
        if (restoreMissing > 0)
            MetalGearRatLaserUncovered("the moment tile collisions came back for every laser bullet",
                restoreMissing + " of " + nodes.Count + " laser bullets ended before tick 90 by the"
                + " original's own native termination, before Projectile.Update's 1.25s timer could"
                + " restore CollideWithTileMap, so the window's far end was never reached by them");
        // The per-tick series itself, in the motion measurement only: the original's own closed form
        // scored against the real series.
        if (metalGearRatLaserMotion) MetalGearRatLaserValidateMotion(nodes);
    }

    private void MetalGearRatLaserValidateMotion(List<MetalGearRatLaserNode> nodes)
    {
        int scored = 0, alongBad = 0, speedResidualBad = 0, dwellSamples = 0, dwellBad = 0;
        foreach (MetalGearRatLaserNode node in nodes)
        {
            for (int i = 0; i < node.motion.Count; i++)
            {
                MetalGearRatLaserSample sample = node.motion[i];
                scored++;
                if (sample.tick < MetalGearRatLaserTurnTick)
                {
                    dwellSamples++;
                    if (Mathf.Abs(sample.speed) > MetalGearRatLaserSpeedTolerance) dwellBad++;
                    continue;
                }
                if (!MetalGearRatLaserFinite(sample.along)
                    || !MetalGearRatLaserFinite(sample.expectedAlong)
                    || Mathf.Abs(sample.along - sample.expectedAlong) > MetalGearRatLaserPositionTolerance)
                    alongBad++;
                if (!MetalGearRatLaserFinite(sample.speedResidual)
                    || Mathf.Abs(sample.speedResidual) > MetalGearRatLaserSpeedTolerance)
                    speedResidualBad++;
            }
        }
        if (scored == 0)
        {
            MetalGearRatLaserUnobserved("objectExists", "a sampled laser bullet flight to score",
                "no per-tick sample was recorded for any laser bullet, so the dwell and the ramp were"
                + " never measured");
            return;
        }
        MetalGearRatLaserCheck(alongBad == 0,
            "every sampled laser position lies on the original's own V/t integral from the spawn point ("
            + scored + " samples, " + alongBad + " out of tolerance)");
        MetalGearRatLaserCheck(speedResidualBad == 0,
            "every sampled laser speed equals the original's own n * 11/30 series ("
            + speedResidualBad + " out of tolerance)");
        MetalGearRatLaserCheck(dwellBad == 0,
            "every sampled laser bullet was exactly stationary through its dwell ("
            + dwellSamples + " dwell samples, " + dwellBad + " with non-zero speed)");
    }

    private bool MetalGearRatLaserAllChecks()
    {
        if (metalGearRatLaserHarnessFailed) return false;
        // An unobserved required observation is not a pass. It is named in the evidence and it makes
        // the verdict false, exactly like a failed check.
        if (metalGearRatLaserUnobserved.Count > 0) return false;
        foreach (Dictionary<string, object> item in metalGearRatLaserChecks)
            if (!(bool)item["passed"]) return false;
        foreach (string group in metalGearRatLaserGroupOrder)
        {
            List<Dictionary<string, object>> checks;
            if (!metalGearRatLaserGroups.TryGetValue(group, out checks)) return false;
            foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) return false;
        }
        return true;
    }

    private Dictionary<string, object> MetalGearRatLaserGroupRow(string group)
    {
        List<Dictionary<string, object>> checks;
        if (!metalGearRatLaserGroups.TryGetValue(group, out checks)) checks = new List<Dictionary<string, object>>();
        bool passed = checks.Count > 0;
        foreach (Dictionary<string, object> item in checks) if (!(bool)item["passed"]) passed = false;
        foreach (string item in metalGearRatLaserUnobserved)
            if (item.StartsWith(group + ":", StringComparison.Ordinal)) passed = false;
        return ChancebulonObject("passed", passed, "checks", checks);
    }

    private List<Dictionary<string, object>> MetalGearRatLaserNodeRows()
    {
        List<Dictionary<string, object>> rows = new List<Dictionary<string, object>>();
        foreach (MetalGearRatLaserNode node in metalGearRatLaserNodeList)
        {
            List<Dictionary<string, object>> candidates = new List<Dictionary<string, object>>();
            for (int i = 0; i < node.candidates.Count; i++)
            {
                MetalGearRatLaserBeamCandidate candidate = node.candidates[i];
                candidates.Add(ChancebulonObject("index", candidate.index, "firing", candidate.firing,
                    "beamPresent", candidate.beamPresent, "beamType", candidate.beamType,
                    "beamName", candidate.beamName, "beamPrefab", candidate.beamPrefab,
                    "originX", candidate.originX, "originY", candidate.originY,
                    "directionX", candidate.directionX, "directionY", candidate.directionY,
                    "directionMagnitude", candidate.distance, "maxLength", candidate.maxLength,
                    "endpointX", candidate.endpointX, "endpointY", candidate.endpointY,
                    "distanceToSpawn", candidate.distance,
                    "approximateDistance", candidate.approximateDistance,
                    "beamRange", candidate.beamRange));
            }
            List<Dictionary<string, object>> motion = new List<Dictionary<string, object>>();
            for (int i = 0; i < node.motion.Count; i++)
            {
                MetalGearRatLaserSample sample = node.motion[i];
                motion.Add(ChancebulonObject("tick", sample.tick, "localTick", sample.localTick,
                    "x", sample.x, "y", sample.y, "direction", sample.direction, "speed", sample.speed,
                    "along", sample.along, "expectedAlong", sample.expectedAlong,
                    "speedResidual", sample.speedResidual, "tileCollides", sample.tileCollides));
            }
            rows.Add(ChancebulonObject("ordinal", node.ordinal, "round", node.invocation == null ? -1 : node.invocation.round,
                "invocationIndex", node.invocationIndex, "bankKey", node.bankKey,
                "bankEntryName", node.bankEntryName, "prefab", node.prefab,
                "sprite", node.sprite, "spriteId", node.spriteId, "material", node.material,
                "components", node.components, "rootTransform", node.rootTransform,
                "width", node.width, "height", node.height, "rendererEnabled", node.rendererEnabled,
                "damage", node.damage, "collidesWithPlayer", node.hitsPlayer, "worldId", node.worldId,
                "fireTick", node.fireTick, "spawnTick", node.spawnTick,
                "spawnX", node.spawnPosition.x, "spawnY", node.spawnPosition.y,
                "spawnDirection", node.spawnDirection, "spawnSpeed", node.spawnSpeed,
                "spawnFrame", node.spawnFrame, "spawnUtcTicks", node.spawnUtcTicks,
                "spawnSeconds", node.spawnSeconds, "turnFrame", node.turnFrame,
                "turnSeconds", node.turnSeconds, "firstMoveFrame", node.firstMoveFrame,
                "endFrame", node.endFrame, "firstOnScreenFrame", node.firstOnScreenFrame,
                "firstOnScreenUtcTicks", node.firstOnScreenUtcTicks,
                "firstOnScreenSeconds", node.firstOnScreenSeconds,
                "holdFramesNode", node.spawnFrame >= 0 && node.turnFrame >= 0
                    ? node.turnFrame - node.spawnFrame : -1,
                "candidateCount", node.candidateCount, "candidatesDropped", node.candidatesDropped,
                "beamKeys", node.beamKeys, "beamCandidates", candidates,
                "endpointBestIndex", node.endpointBestIndex,
                "endpointBestResidual", node.endpointBestResidual,
                "endpointMatches", node.endpointMatches,
                "endpointFiringMatches", node.endpointFiringMatches,
                "endpointSecondBestDistance", node.endpointSecondBestDistance,
                "endpointTolerance", MetalGearRatLaserEndpointTolerance,
                "tileCollisionIgnored", node.tileCollisionIgnored,
                "tileCollisionRestored", node.tileCollisionRestored,
                "ignoreTick", node.ignoreTick, "ignoreEndTick", node.ignoreEndTick,
                "ignoreCalls", node.ignoreCalls, "ignoreSeconds", node.ignoreSeconds,
                "ignoreWrongArgument", node.ignoreWrongArgument,
                "firstSampledTick", node.firstSampledTick, "lastSampledTick", node.lastSampledTick,
                "samples", node.samples, "dwellSamples", node.dwellSamples,
                "firstMoveTick", node.firstMoveTick, "turnTick", node.turnTick, "rampEndTick", node.rampEndTick,
                "rampCompleted", node.rampCompleted, "endedEarly", node.endedEarly,
                "turnTickExpected", MetalGearRatLaserTurnTick, "rampEndTickExpected", MetalGearRatLaserRampEndTick,
                "aimResidual", node.aimResidual, "aimExpected", node.aimExpected, "aimActual", node.aimActual,
                "aimPlayerX", node.aimPlayerX, "aimPlayerY", node.aimPlayerY,
                "aimPreMoveX", node.aimPreMoveX, "aimPreMoveY", node.aimPreMoveY,
                "moveBad", node.moveBad, "speedBad", node.speedBad, "directionEarlyBad", node.directionEarlyBad,
                "positionBad", node.positionBad, "nonFinite", node.nonFinite,
                "onScreenSamples", node.onScreenSamples, "screenSamples", node.screenSamples,
                "firstOnScreenTick", node.firstOnScreenTick, "lastOnScreenTick", node.lastOnScreenTick,
                "cameraSampled", node.cameraSampled, "cameraAvailable", node.cameraAvailable,
                "cameraOrthographicSize", node.cameraOrthographicSize, "cameraAspect", node.cameraAspect,
                "cameraPositionX", node.cameraPosition.x, "cameraPositionY", node.cameraPosition.y,
                "cameraPositionZ", node.cameraPosition.z,
                "endTick", node.endTick, "termination", node.termination,
                "nativeTermination", node.nativeTermination,
                "motionRowsTotal", node.motion.Count, "motion", motion));
        }
        return rows;
    }

    private void WriteMetalGearRatLaserEvidence()
    {
        // One final bounded scan at evidence time. On the authority this is a post-stop snapshot
        // (pooled beams, if any); on the client it is the third layer of the same read.
        ScanMetalGearRatLaserBeamsOnce();
        // #68 measurement (evidence-only): phase-2 start frame/seconds from this peer's own frame
        // series; the other peer's values are never read here. The analyzer joins the two files.
        int phase2First = -1;
        float phase2FirstSeconds = -1f;
        foreach (ProjectileCaseFrame frame in projectileCaseFrames ?? new List<ProjectileCaseFrame>())
                if (frame.phase == 2) { phase2First = frame.frame; phase2FirstSeconds = frame.seconds; break; }
        metalGearRatLaserPhase2FirstFrame = phase2First;
        metalGearRatLaserPhase2FirstSeconds = phase2FirstSeconds;
        // Health/armor end is latched before the finally block restores the fixture health; the
        // latch makes the second (finally) write keep the real window-end values.
        CaptureMetalGearRatLaserHealthEnd();
        float playerHealthDrop = metalGearRatLaserHealthStart >= 0f && metalGearRatLaserHealthEnd >= 0f
            ? metalGearRatLaserHealthStart - metalGearRatLaserHealthEnd : -1f;
        float playerArmorDrop = metalGearRatLaserArmorStart >= 0f && metalGearRatLaserArmorEnd >= 0f
            ? metalGearRatLaserArmorStart - metalGearRatLaserArmorEnd : -1f;
        List<Dictionary<string, object>> invocations = new List<Dictionary<string, object>>();
        foreach (MetalGearRatLaserInvocation invocation in metalGearRatLaserInvocations)
        {
            invocations.Add(ChancebulonObject("round", invocation.round, "seed", invocation.seed,
                "fireRootTick", invocation.fireRootTick, "nodes", invocation.nodes,
                "firstSpawnTick", invocation.firstSpawnTick, "lastSpawnTick", invocation.lastSpawnTick,
                "spawnTicks", invocation.spawnTicks, "spawnTicksDropped", invocation.spawnTicksDropped,
                "beamCount", invocation.beamCount, "beamShootersStarted", invocation.beamShootersStarted,
                "beamShootersStopped", invocation.beamShootersStopped,
                "firingTime", invocation.firingTime, "attackSeconds", invocation.attackSeconds,
                "beamsStarted", invocation.beamsStarted, "beamsStopped", invocation.beamsStopped,
                "selfStopped", invocation.selfStopped, "usable", invocation.usable,
                "failure", invocation.failure,
                "fireFrame", invocation.fireFrame, "fireUtcTicks", invocation.fireUtcTicks,
                "holdFirstFrame", invocation.holdFirstFrame, "holdLastFrame", invocation.holdLastFrame,
                "holdFrames", invocation.holdFrames, "holdMaxActiveBeams", invocation.holdMaxActiveBeams,
                "beamObjectsMax", invocation.beamObjectsMax,
                "holdStartAt", invocation.holdStartAt, "holdEndAt", invocation.holdEndAt,
                "holdFirstUtcTicks", invocation.holdFirstUtcTicks,
                "firstSpawnFrame", invocation.firstSpawnFrame, "lastSpawnFrame", invocation.lastSpawnFrame,
                "holdStartSeconds", invocation.holdStartSeconds, "holdEndSeconds", invocation.holdEndSeconds,
                "holdLatencyFrames", invocation.holdFirstFrame >= 0 && phase2First >= 0
                    ? invocation.holdFirstFrame - phase2First : -1));
        }
        List<float> times = new List<float>();
        int over50 = 0, over100 = 0, firstGc = -1, lastGc = 0;
        using (StreamWriter writer = new StreamWriter(Path.Combine(output, "metalgearrat-laser-frames.tsv")))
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
                if (firstGc < 0) firstGc = frame.startGc0;
                lastGc = frame.gc0;
            }
        }
        times.Sort();
        List<Dictionary<string, object>> hostIds = new List<Dictionary<string, object>>();
        foreach (uint id in metalGearRatLaserHostIds) hostIds.Add(ChancebulonObject("worldId", id));
        Dictionary<string, object> groups = new Dictionary<string, object>();
        foreach (string group in metalGearRatLaserGroupOrder)
            groups.Add(group, MetalGearRatLaserGroupRow(group));
        List<MetalGearRatLaserInvocation> kept = MetalGearRatLaserKeptInvocations();
        // #68 measurement aggregates (evidence-only). Cross-peer deltas are NOT computed here: each
        // peer only sees its own frames/clock; the analyzer joins the two evidence files by world id.
        List<float> holdFrameList = new List<float>();
        List<float> holdNodeList = new List<float>();
        float firstAObjectFrame = -1f, firstAOnScreenFrame = -1f;
        float firstBObjectFrame = -1f, firstBOnScreenFrame = -1f;
        int termHitRigidbody = 0, termHitTile = 0, termDieInAir = 0, termScriptVanish = 0, termOther = 0;
        foreach (MetalGearRatLaserInvocation invocation in metalGearRatLaserInvocations)
            if (invocation.holdFrames > 0) holdFrameList.Add(invocation.holdFrames);
        foreach (MetalGearRatLaserNode node in metalGearRatLaserNodeList)
        {
            if (node.spawnFrame >= 0 && node.turnFrame >= node.spawnFrame)
                holdNodeList.Add(node.turnFrame - node.spawnFrame);
            if (node.spawnFrame >= 0 && (firstAObjectFrame < 0f || node.spawnFrame < firstAObjectFrame))
                firstAObjectFrame = node.spawnFrame;
            if (node.firstOnScreenFrame >= 0
                && (firstAOnScreenFrame < 0f || node.firstOnScreenFrame < firstAOnScreenFrame))
                firstAOnScreenFrame = node.firstOnScreenFrame;
            if (node.termination == "script_vanish") termScriptVanish++;
            else if (node.nativeTermination == "HitRigidbody") termHitRigidbody++;
            else if (node.nativeTermination == "HitTile") termHitTile++;
            else if (node.nativeTermination == "DieInAir") termDieInAir++;
            else if (node.endTick >= 0) termOther++;
        }
        foreach (Dictionary<string, object> replica in metalGearRatLaserRemoteRows)
        {
            int firstFrame = (int)replica["firstFrame"];
            if (firstFrame >= 0 && (firstBObjectFrame < 0f || firstFrame < firstBObjectFrame))
                firstBObjectFrame = firstFrame;
            int replicaFirstOnScreen = (int)replica["firstOnScreenFrame"];
            if (replicaFirstOnScreen >= 0
                && (firstBOnScreenFrame < 0f || replicaFirstOnScreen < firstBOnScreenFrame))
                firstBOnScreenFrame = replicaFirstOnScreen;
        }
        holdFrameList.Sort();
        holdNodeList.Sort();
        float firstObjectFrame = role == "A" ? firstAObjectFrame : firstBObjectFrame;
        float firstOnScreen = role == "A" ? firstAOnScreenFrame : firstBOnScreenFrame;
        int objectLatencyFrames = firstObjectFrame >= 0f && phase2First >= 0
            ? (int)(firstObjectFrame - phase2First) : -1;
        int onScreenLatencyFrames = firstOnScreen >= 0f && phase2First >= 0
            ? (int)(firstOnScreen - phase2First) : -1;
        int holdLatencyFrames = metalGearRatLaserHoldFirstFrame >= 0 && phase2First >= 0
            ? metalGearRatLaserHoldFirstFrame - phase2First : -1;
        Dictionary<string, object> evidence = ChancebulonObject(
            "schema", 1, "issue", MetalGearRatLaserIssueId,
            "instanceId", projectileInstanceId, "projectileId", MetalGearRatLaserProjectileId,
            "testId", MetalGearRatLaserTestId,
            "role", role, "validated", metalGearRatLaserValidated, "passed", metalGearRatLaserPassed,
            "harnessFailed", metalGearRatLaserHarnessFailed, "harnessReason", metalGearRatLaserHarnessReason,
            "status", metalGearRatLaserHarnessFailed ? "FAIL_HARNESS"
                : metalGearRatLaserPassed ? "NATIVE_OBSERVED_REVIEW_REQUIRED" : "FAIL_NATIVE",
            "selector", typeof(MetalGearRatLaserBullets1).FullName,
            "runtimeType", typeof(MetalGearRatLaserBullets1.LaserBullet).FullName,
            "behavior", typeof(MetalGearRatBeamsBehavior).FullName,
            "scriptTypeName", metalGearRatLaserScriptName,
            "measurement", metalGearRatLaserMotion ? "Motion" : "Performance",
            "actorEntry", metalGearRatLaserMatchedEntry, "actorName", metalGearRatLaserActorName,
            "bankName", metalGearRatLaserBankName,
            // The authority's live bank is the only bank this fixture binds; the client never spawns
            // the actor, so it publishes "not-applicable" instead of a measured-looking zero.
            "bankBinding", role == "A" ? "authority-bank" : "not-applicable",
            "bankMatches", metalGearRatLaserBankMatches, "bankScanned", metalGearRatLaserBankScanned,
            "bankScan", metalGearRatLaserBankScan,
            "bankSkippedNoHealthHaver", metalGearRatLaserBankNoHealth,
            "bankSkippedNoBehavior", metalGearRatLaserBankNoBehavior,
            "bankSkippedWrongScript", metalGearRatLaserBankWrongScript,
            "bankSkippedFewBeams", metalGearRatLaserBankFewBeams,
            "bankSkippedShooterMismatch", metalGearRatLaserBankShooterMismatch,
            "beamShooters", metalGearRatLaserBankShooters == null ? 0 : metalGearRatLaserBankShooters.Length,
            "beamPrefab", metalGearRatLaserBeamPrefab, "beamType", metalGearRatLaserBeamType,
            "beamComponents", metalGearRatLaserBeamComponents,
            "seedsTried", metalGearRatLaserSeedsTried, "invocations", invocations,
            // How many complete invocations were kept, and how many were each validated on their own.
            // The node count below is the pooled total across those invocations: it is a total, not the
            // per-invocation number the ticket asserts, and every per-invocation check carries its own
            // round tag so the two can never be read one for the other.
            "keptInvocations", kept.Count, "validatedInvocations", kept.Count,
            "laserNodes", MetalGearRatLaserKeptNodes().Count,
            "allLaserNodes", MetalGearRatLaserNodeRows(),
            "spawnIntervalTicks", MetalGearRatLaserSpawnIntervalTicks,
            "firstSpawnTick", MetalGearRatLaserFirstSpawnTick,
            "dwellTicks", MetalGearRatLaserDwellTicks,
            "turnTick", MetalGearRatLaserTurnTick, "rampEndTick", MetalGearRatLaserRampEndTick,
            "tunedSpeed", MetalGearRatLaserTunedSpeed, "rampTicks", MetalGearRatLaserRampTicks,
            "tileIgnoreSeconds", MetalGearRatLaserTileIgnoreSeconds,
            // #287 observation-based accounting over all kept invocations: restore seen / ended before
            // tick 90 by the original's own native termination / outlived the dwell without a restore.
            // -1 = not applicable on this peer (the client publishes no laser nodes).
            "tileRestoreSeen", metalGearRatLaserTileRestoreSeen,
            "tileRestoreMissing", metalGearRatLaserTileRestoreMissing,
            "tileRestoreInvalid", metalGearRatLaserTileRestoreInvalid,
            "conclusions", groups,
            "unobserved", metalGearRatLaserUnobserved.Count > 0,
            "unobservedCount", metalGearRatLaserUnobserved.Count,
            "unobservedItems", metalGearRatLaserUnobserved,
            "hostIds", hostIds, "remoteProjectiles", metalGearRatLaserRemoteRows,
            "remoteReceived", metalGearRatLaserRemoteReceived,
            "remoteSampled", metalGearRatLaserRemoteSampled,
            "remoteOnScreenSamples", metalGearRatLaserRemoteOnScreen,
            "remoteMissingProjectileSamples", metalGearRatLaserRemoteMissingProjectile,
            "remoteMissingSpriteSamples", metalGearRatLaserRemoteMissingSprite,
            "remoteRendererDisabledSamples", metalGearRatLaserRemoteRendererDisabled,
            "remoteRowsDropped", metalGearRatLaserRemoteRowsDropped,
            "remoteIdsDropped", metalGearRatLaserRemoteIdsDropped,
            "remoteIdLimit", MetalGearRatLaserRemoteMaximumIds,
            "remoteSampleLimit", MetalGearRatLaserRemoteMaximumSamples,
            "nodeLimit", MetalGearRatLaserMaximumNodes,
            "sampleLimit", MetalGearRatLaserMaximumSamples,
            "beamLimit", MetalGearRatLaserMaximumBeams,
            "nodesDropped", metalGearRatLaserNodesDropped,
            "samplesDropped", metalGearRatLaserSamplesDropped,
            "beamsDropped", metalGearRatLaserBeamsDropped,
            "windowFrames", metalGearRatLaserWindowFrames,
            "windowBulletFrames", metalGearRatLaserWindowBulletFrames,
            "windowPeakBullets", metalGearRatLaserWindowPeakBullets,
            "windowCoveredVolley", metalGearRatLaserVolleyCoveredWindow,
            "roomCameraCertificateRead", metalGearRatLaserSawRoomCameraCertificate,
            "cameraFixtureFrames", metalGearRatLaserCameraFixtureFrames,
            "cameraNativeFrames", metalGearRatLaserCameraNativeFrames,
            "beamOnScreenSamples", metalGearRatLaserBeamOnScreenSamples,
            "beamSampledFrames", metalGearRatLaserBeamSampledFrames,
            // #68 measurement fields (evidence-only). No check reads these; the analyzer does.
            "phase2StartUtcTicks", metalGearRatLaserPhase2StartUtcTicks,
            "phase2FirstFrame", phase2First, "phase2FirstSeconds", phase2FirstSeconds,
            "idleFrame", metalGearRatLaserIdleFrame, "idleAt", metalGearRatLaserIdleAt,
            "idleUtcTicks", metalGearRatLaserIdleUtcTicks,
            "holdFrames", metalGearRatLaserHoldFrames,
            "holdFirstFrame", metalGearRatLaserHoldFirstFrame,
            "holdLastFrame", metalGearRatLaserHoldLastFrame,
            "holdMaxActiveBeams", metalGearRatLaserHoldMaxActiveBeams,
            "beamObjectsMax", metalGearRatLaserBeamObjectsMax,
            "holdOnScreenFrames", metalGearRatLaserHoldOnScreenFrames,
            "holdLatencyFrames", holdLatencyFrames,
            "holdFramesMin", holdFrameList.Count == 0 ? -1f : holdFrameList[0],
            "holdFramesMedian", holdFrameList.Count == 0 ? -1f : ProjectileCasePercentile(holdFrameList, .5f),
            "holdFramesMax", holdFrameList.Count == 0 ? -1f : holdFrameList[holdFrameList.Count - 1],
            "holdFramesNodeMin", holdNodeList.Count == 0 ? -1f : holdNodeList[0],
            "holdFramesNodeMedian", holdNodeList.Count == 0 ? -1f : ProjectileCasePercentile(holdNodeList, .5f),
            "holdFramesNodeMax", holdNodeList.Count == 0 ? -1f : holdNodeList[holdNodeList.Count - 1],
            "firstObjectFrame", firstObjectFrame, "firstOnScreenFrame", firstOnScreen,
            "objectLatencyFrames", objectLatencyFrames, "onScreenLatencyFrames", onScreenLatencyFrames,
            "scenarioFirstAObjectFrame", firstAObjectFrame, "scenarioFirstBObjectFrame", firstBObjectFrame,
            "scenarioFirstAOnScreenFrame", firstAOnScreenFrame, "scenarioFirstBOnScreenFrame", firstBOnScreenFrame,
            "objectLatencyBasis", "per-peer first object frame - per-peer phase2 first frame",
            "onScreenLatencyBasis", "per-peer first on-screen frame - per-peer phase2 first frame",
            "bankShootersWithLaserBeam", metalGearRatLaserBankShootersWithLaserBeam,
            "bankShootersFiring", metalGearRatLaserBankShootersFiring,
            "sceneActorPresent", metalGearRatLaserSceneActorLive + metalGearRatLaserSceneActorPooled > 0,
            "sceneActorCount", metalGearRatLaserSceneActorCount,
            "sceneActorLive", metalGearRatLaserSceneActorLive,
            "sceneActorPooled", metalGearRatLaserSceneActorPooled,
            "sceneActorAssets", metalGearRatLaserSceneActorAssets,
            "sceneActorNames", new List<string>(metalGearRatLaserSceneActorNames),
            "sceneBossActorCount", metalGearRatLaserSceneBossActorCount,
            "sceneBossActorNames", new List<string>(metalGearRatLaserSceneActorNames),
            "sceneBossActorGuidMatch", metalGearRatLaserSceneBossActorGuidMatch,
            "sceneBossBeamShooterComponents", metalGearRatLaserSceneBossBeamShooterComponents,
            "sceneBossBeamShooterComponentsSum", metalGearRatLaserSceneBossBeamShooterComponentsSum,
            "sceneBossShootersWithLaserBeam", metalGearRatLaserSceneBossShootersWithLaserBeam,
            "sceneBossShootersFiring", metalGearRatLaserSceneBossShootersFiring,
            "sceneActorWithShooters", metalGearRatLaserSceneActorWithShooters,
            "sceneShooterLive", metalGearRatLaserSceneShooterLive,
            "sceneShooterPooled", metalGearRatLaserSceneShooterPooled,
            "sceneShooterAssets", metalGearRatLaserSceneShooterAssets,
            "sceneBeamLive", metalGearRatLaserSceneBeamLive,
            "sceneBeamPooled", metalGearRatLaserSceneBeamPooled,
            "sceneBeamAssets", metalGearRatLaserSceneBeamAssets,
            "sceneBeamRenderers", metalGearRatLaserSceneBeamRenderers,
            "sceneBeamMaxLive", metalGearRatLaserSceneBeamMaxLive,
            "sceneBeamFirstFrame", metalGearRatLaserSceneBeamFirstFrame,
            "sceneBeamLastFrame", metalGearRatLaserSceneBeamLastFrame,
            "sceneBeamScans", metalGearRatLaserSceneBeamScans,
            "sceneBeamLoadScans", metalGearRatLaserSceneBeamLoadScans,
            "sceneBeamAvailable", metalGearRatLaserSceneBeamAvailable,
            "sceneBeamFailure", metalGearRatLaserSceneBeamFailure,
            "sceneBeamTypes", new List<string>(metalGearRatLaserSceneBeamTypes),
            "sceneBeamScanMs", metalGearRatLaserSceneBeamScanMs,
            "sceneBeamAt", metalGearRatLaserSceneBeamAt,
            "sceneAllBeamLive", metalGearRatLaserSceneAllBeamLive,
            "sceneAllBeamPooled", metalGearRatLaserSceneAllBeamPooled,
            "sceneAllBeamAssets", metalGearRatLaserSceneAllBeamAssets,
            "playerHitEvents", metalGearRatLaserPlayerHitEvents,
            "playerMinDrop", metalGearRatLaserPlayerMinDrop,
            "playerTotalDrop", metalGearRatLaserPlayerWeightedDropTotal,
            "playerWeightedDropTotal", metalGearRatLaserPlayerWeightedDropTotal,
            "playerHealthDropTotal", metalGearRatLaserHealthDropTotal,
            "playerArmorDropTotal", metalGearRatLaserArmorDropTotal,
            "hitEventFramesPhase2", metalGearRatLaserHitEventFramesPhase2,
            "hitEventFramesTail", metalGearRatLaserHitEventFramesTail,
            "healthDropPhase2", metalGearRatLaserHealthDropPhase2,
            "healthDropTail", metalGearRatLaserHealthDropTail,
            "armorDropPhase2", metalGearRatLaserArmorDropPhase2,
            "armorDropTail", metalGearRatLaserArmorDropTail,
            "healthSamples", metalGearRatLaserHealthSamples,
            "playerHealthStart", metalGearRatLaserHealthStart,
            "playerHealthEnd", metalGearRatLaserHealthEnd,
            "playerHealthDrop", playerHealthDrop,
            "playerArmorStart", metalGearRatLaserArmorStart,
            "playerArmorEnd", metalGearRatLaserArmorEnd,
            "playerArmorDrop", playerArmorDrop,
            "fixtureHealthAdjusted", metalGearRatLaserHealthStartCaptured,
            "terminationHitRigidbody", termHitRigidbody,
            "terminationHitTile", termHitTile,
            "terminationDieInAir", termDieInAir,
            "terminationScriptVanish", termScriptVanish,
            "terminationOther", termOther,
            "nonFiniteMeasurements", metalGearRatLaserNonFiniteMeasurements,
            "inFireCaptures", metalGearRatLaserInFireCaptures,
            "inFireCaptureLandings", MetalGearRatLaserCaptureLandings(),
            "unbound", metalGearRatLaserUnbound, "duplicates", metalGearRatLaserDuplicates,
            "checks", metalGearRatLaserChecks,
            "uncovered", metalGearRatLaserUncovered, "uncoveredCount", metalGearRatLaserUncoveredItems.Count,
            "uncoveredItems", metalGearRatLaserUncoveredItems,
            "frameDrops", projectileCaseFrameDrops,
            "sampleSeconds", metalGearRatLaserObservedSeconds, "frames", times.Count,
            "p50Ms", ProjectileCasePercentile(times, .5f), "p95Ms", ProjectileCasePercentile(times, .95f),
            "p99Ms", ProjectileCasePercentile(times, .99f),
            "maximumMs", times.Count == 0 ? 0f : times[times.Count - 1],
            "framesOver50", over50, "framesOver100", over100, "gc0", firstGc < 0 ? 0 : lastGc - firstGc,
            "arenaRequested", instanceArenaRequested, "arenaIdentityOk", instanceArenaIdentityOk,
            "arenaEntrance", instanceArenaEntrance, "arenaIdentity", instanceArenaIdentity,
            "arenaLayoutHash", instanceArenaLayoutHash, "arenaRoomIndex", instanceArenaRoomIndex,
            "arenaPrototypeIndex", instanceArenaPrototypeIndex,
            // #283 (fixture-only, evidence-only): the survivability window this entry now runs under.
            // None of these fields is read by a check, so the #68 check counts A 149 / B 13 are unchanged.
            "fixtureHealth", InstanceFixtureHealth,
            "fixtureHealthMaximum", InstanceFixtureHealth,
            "fixtureHealthScope", "every-PlayerController-this-process (client: own seat plus ghost mirror),"
                + " raised at setup and re-armed every frame by the shared fixture-health path, per-player"
                + " originals restored at teardown",
            "fixtureHealthArmed", metalGearRatLaserFixtureHealthArmed,
            "fixtureHealthRestored", fixtureHealthRestored,
            "fixtureHealthPlayers", metalGearRatLaserHealthWatches.Count,
            "fixtureHealthPlayerRows", MetalGearRatLaserHealthWatchRows(),
            "survivalWindowStartUtcTicks", metalGearRatLaserPhase2StartUtcTicks,
            "survivalWindowEndUtcTicks", metalGearRatLaserSurvivalWindowEndUtcTicks,
            // The window a pairing statistic may use: end of the local (non-ghost) seat, or the case end.
            "survivalAliveWindowEndUtcTicks", MetalGearRatLaserAliveWindowEndUtcTicks(),
            "survivalLocalPlayers", MetalGearRatLaserLocalPlayerCount(),
            "playerDeaths", metalGearRatLaserPlayerDeaths,
            "playerFirstDownFrame", metalGearRatLaserFirstDownFrame,
            "playerFirstDownSeconds", metalGearRatLaserFirstDownSeconds,
            "playerFirstDownUtcTicks", metalGearRatLaserFirstDownUtcTicks,
            // #282v (fixture-only, evidence-only): the forced-down input and its read-back.
            "forceDownRequested", MetalGearRatLaserForceDown,
            "forceDownSeconds", MetalGearRatLaserForceDownSeconds,
            "forceDownRole", role,
            "forceDownOutcome", metalGearRatLaserForceDownOutcome,
            "forceDownApplied", metalGearRatLaserForceDownApplied == 1,
            "forceDownAppliedValue", metalGearRatLaserForceDownApplied,
            "forceDownAtSeconds", metalGearRatLaserForceDownAtSeconds,
            "forceDownDownedSeconds", metalGearRatLaserForceDownDownedSeconds,
            "forceDownUtcTicks", metalGearRatLaserForceDownUtcTicks,
            "forceDownFrame", metalGearRatLaserForceDownFrame,
            "forceDownPlayerGhost", metalGearRatLaserForceDownPlayerGhost,
            "forceDownPreventAllDamageBefore", metalGearRatLaserForceDownPreventAllDamageBefore,
            "forceDownHealthBefore", metalGearRatLaserForceDownHealthBefore,
            "forceDownHealthAfter", metalGearRatLaserForceDownHealthAfter,
            "forceDownArmorBefore", metalGearRatLaserForceDownArmorBefore,
            "forceDownArmorAfter", metalGearRatLaserForceDownArmorAfter,
            "forceDownIsDeadAfter", metalGearRatLaserForceDownIsDead,
            "forceDownIsDead", metalGearRatLaserForceDownIsDead == 1,
            "forceDownLocalDownedValue", metalGearRatLaserForceDownLocalDowned,
            "forceDownLocalDowned", metalGearRatLaserForceDownLocalDowned == 1,
            "forceDownVerified", metalGearRatLaserForceDownVerified,
            "forceDownHealthAccounting", "the forced 1000->0 health event is fixture input and is"
                + " suppressed from the #283 hit/drop accounting; -1 on the fields above means not readable",
            "forceDownClockBasis", "seconds are measured from metalGearRatLaserStarted (the measured"
                + " window / phase-2 start), not from projectileCaseStarted",
            "playerMinHealth", metalGearRatLaserPlayerMinHealth,
            "playerMaximumDrop", metalGearRatLaserPlayerMaximumDrop,
            "healthAccountingSource", "health: HealthHaver.OnHealthChanged drops (one event per callback that"
                + " lowers the value; the fixture top-up is a raise and is not counted); armor: per-frame"
                + " sample, because ApplyDamage subtracts armor without firing that callback",
            "collisionAndDamageUnmodified", true, "nativeEffectsUnmodified", true,
            "boundary", "One complete original MetalGearRatBeamsBehavior attack per recorded seed: the"
                + " behaviour's own Fire() starts every real AIBeamShooter (which sets each MaxBeamLength"
                + " from its own random target) and initializes the real BulletScriptSource with the"
                + " prefab's own BulletScript selector, and the driver only calls the behaviour's own"
                + " SetDeltaTime/Upkeep/ContinuousUpdate at the frame the engine's BehaviorSpeculator"
                + " would have called them. Nothing is cropped, re-aimed, re-timed or reduced: both the"
                + " beams and the endpoint bullets are kept in both measurements, and a seed only selects"
                + " an invocation that really carries the ticket's own coverage. The per-tick expectation"
                + " is a read-only re-implementation of the original's own lines (Wait(60)'s boundary,"
                + " AimDirection against the bank's own PlayerPosition, and ChangeSpeedTask's 11/30 per"
                + " tick for 30 ticks) used only to score the observed series; it never drives a bullet."
                + " The spawn point is compared with every live shooter's own Origin +"
                + " normalized(Direction) * MaxBeamLength, so a spawn that came from nowhere, or from a"
                + " shooter that was not firing, is published instead of absorbed; the original's own"
                + " Random.Range(1, beams.Length) selection is not observed directly and is not claimed."
                + " rendererEnabled is Unity's Renderer.enabled component flag and is never presented as"
                + " evidence that a bullet reached the screen; onScreenSamples is the separate, real"
                + " viewport evidence computed with camera.WorldToViewportPoint against the live main"
                + " camera, and the beam's own visibility is measured separately from the bullet's. The"
                + " in-fire PNGs are the human-checkable artifact: their rows carry the request frame and"
                + " say so. Every bounded collection's drop total is published and routed into the"
                + " unobserved list, which fails the group that needed it and the peer verdict."
                + " #68 adds frame/UTC stamps (node spawn/turn/firstMove/end/firstOnScreen, invocation"
                + " fire/hold, phase-2 start), a bounded three-layer scene scan (AIActor with the bank's"
                + " own >=2 AIBeamShooter signature, AIBeamShooter, BasicBeamController; the BeamController"
                + " base type is a diagnostic second layer), and per-frame local player health/armor"
                + " accounting split by phase. Cross-process frameCount values are not subtracted; the"
                + " analyzer joins the two peers by world id and uses same-host OS UTC only as a"
                + " supplementary basis. The client scan cannot prove the absence of a beam that its"
                + " fixture never spawned: a missing actor/shooter layer is UNCOVERED, not a product"
                + " failure. A client with beam objects but IsFiringLaser==0 is reported as 'object"
                + " present, not firing', not as consistent. Same-frame multiple hits are not separable"
                + " and health/armor drops do not attribute beam vs endpoint-bullet damage. The"
                + " authority's final scene snapshot is post-stop (the actor is already destroyed); its"
                + " P4 positive control is bankShootersWithLaserBeam/Firing, captured on the first scan"
                + " that saw the ticket's own shooters firing, not the final scene counts."
                + " #283 adds the fixture-health window (every PlayerController this process, 1000 by"
                + " default, re-armed every frame, per-player originals restored at teardown) and the"
                + " survival window (per-player start/minimum/first down, local non-ghost seat called out"
                + " separately from the ghost mirror), because this entry has to outlive its own eight"
                + " invocations. The health accounting is therefore event-sourced from"
                + " HealthHaver.OnHealthChanged while armor keeps a per-frame sample: the old #68 P6 numbers"
                + " (a per-frame sampled drop) are NOT numerically comparable with the new ones, and the"
                + " window is a fixture allowance, never a difficulty verdict.");
        PlayerController player = GameManager.Instance == null ? null : GameManager.Instance.PrimaryPlayer;
        if (player != null && player.specRigidbody != null)
        {
            Vector2 live = player.specRigidbody.GetUnitCenter(ColliderType.HitBox);
            evidence.Add("livePlayerX", live.x);
            evidence.Add("livePlayerY", live.y);
        }
        fsData data;
        fsResult result = new fsSerializer().TrySerialize(evidence, out data);
        if (result.Failed)
            throw new InvalidDataException("Metal gear rat laser evidence serialization failed: " + result.FormattedMessages);
        File.WriteAllText(Path.Combine(output, "projectile-instance.json"), fsJsonPrinter.PrettyJson(ChancebulonPlainJson(data)));
    }

    private int MetalGearRatLaserCaptureLandings()
    {
        int landed = 0;
        foreach (Dictionary<string, object> row in metalGearRatLaserInFireCaptures)
            if ((bool)row["landed"]) landed++;
        return landed;
    }
}
