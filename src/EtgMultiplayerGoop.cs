using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // G/R4 batch: hostile terrain is world state, not decoration.  The host's
    // goop manager really executes every goop primitive; this module captures
    // those real primitives at the low level the plan asks for
    // (AddGoopCircle/AddGoopRing/AddGoopLine/AddGoopRect/RemoveGoopCircle - NOT
    // the Timed* wrappers, whose coroutines expand through the low-level calls
    // and would double-count), batches them per frame and broadcasts them.
    // Clients replay through the same native manager API, so geometry, gameplay
    // effects, lifespan, burning/charging and decay all come from the original
    // code instead of a second implementation.
    //
    // R4 changes the wire contract (src/EtgMultiplayerGoopWire.cs) and the
    // bookkeeping:
    //   * every op carries its own definition index, op id, host tick, source
    //     cause and remaining-ticks, so a frame that mixed definitions is no
    //     longer mislabelled and a replay can preserve the original ids;
    //   * the request is a real structure (floor + cut + want) instead of a
    //     6-byte datagram that the generic length floor rejected;
    //   * the definition table is negotiated (name hash + content fingerprint),
    //     because a definition name alone is not an identity;
    //   * a replayed op is applied only once: the client remembers the op ids it
    //     already applied and never refreshes a lifespan by re-adding terrain.
    public partial class EtgMultiplayerPlugin
    {
        // The ids live in the shared contract; these aliases keep the rest of the
        // plugin (whitelist, completeness, dispatch) reading the same names.
        private const byte MsgGoopOps = GoopWire.MsgGoopOps;
        private const byte MsgGoopRequest = GoopWire.MsgGoopRequest;
        private const byte MsgGoopDefinitions = GoopWire.MsgGoopDefinitions;
        private const byte MsgGoopBaselineBegin = GoopWire.MsgGoopBaselineBegin;
        private const byte MsgGoopChunk = GoopWire.MsgGoopChunk;
        private const byte MsgGoopBaselineEnd = GoopWire.MsgGoopBaselineEnd;
        private const byte MsgGoopBaselineApplied = GoopWire.MsgGoopBaselineApplied;

        private const int GoopJournalCapacity = 512;
        // Two live datagrams normally. Under pressure live may borrow the
        // two replay slots only when no journal replay is due.
        private const int GoopLiveDatagramsPerFrame = 2;
        private const int GoopLiveLimit = 2 * GoopJournalCapacity;
        // The journal prunes in runs when it exceeds the capacity by this many ops (GoopRecord).
        private const int GoopJournalPruneSlack = 64;
        private const float GoopReplayRequestSeconds = 0.5f;
        // D1 (#253): no-progress escalation gate - the 32-attempt give-up is gone; a repair
        // that stops moving escalates to the baseline channel instead of counting to 32.
        private const int GoopRepairNoProgressLimit = 2;
        // At the episode cap pause one poll and reset the counters, not the
        // outstanding request: an unconfirmed transfer can last several episodes.
        private const float GoopRepairSnapshotWaitMaxSeconds = 10f;
        private const int GoopRepairSnapshotWaitCap = 7;
        // D1: one unresolved id may be asked for at most this many times.
        private const int GoopRepairAskPerIdCap = 2;
        // The unresolved window is bounded; the cut only needs its lowest member,
        // so dropping a high id keeps the cut conservative (a wider replay).
        private const int GoopUnresolvedCapacity = 512;
        private long goopFreshBaselineThrottled;
        private long goopFreshBaselineInFlight;

        // Goop op containment (2026-09-20).  The op apply path used to let a native failure escape
        // into the receive pump, which discarded the rest of the datagram *and* the rest of the
        // frame's datagrams while every counter still looked consistent: the clients held 432 of the
        // host's 956 ops while reporting `ops432/432`.  A fault now leaves the op unresolved and is
        // counted here instead.  `:gl` counts the ops deferred because the game was loading the
        // level (the native entry silently discards cells then).
        private long goopOpApplyFaults;
        private long goopOpsDeferredWhileLoading;
        // Round 2: whole-datagram stale drops (live stream only), the local game asking for a goop
        // mutation on a non-host end, and the prompt re-ask that follows a loading deferral.
        private long goopStaleDatagramDrops;
        private long goopLocalAuthorRejects;
        private bool goopDeferredPrompt;
        // A replayed op younger than this is one frame or two behind, which is what the live path is
        // anyway; correcting it would cost a scan per op for no visible difference.
        private const float GoopReplayAgeFloorSeconds = 0.5f;

        // One captured primitive with its wire identity: the id and tick are
        // assigned at capture time and survive every replay, and the definition
        // index is resolved per op instead of per datagram.
        private sealed class GoopOp
        {
            public byte op;
            public ushort definitionIndex;
            public ulong opId;
            public uint tick;
            public uint sourceCauseId;
            // The host's own `suppressSplashes` argument for this op (only Circle/Ring take one).
            public bool suppressSplashes;
            public bool friendlySource;
            public float ax, ay, bx, by, cx;
            public float recordedAt;
            public float lifespanSeconds;
            public float burnRefreshSeconds; // burn only; the underlying oil is still eternal

            // Host only. One journal ID can own several native iterators (a line).
            // The latest resume bounds even an empty final slice conservatively.
            public int suspendedFloods, pendingFloodStarts;
            public bool chargeRepairRequired;
            public float lastFloodResume;
            public Guid?[] deferredChargePeers;
            // Only cell records are recycled. The journal, live queue and
            // multi-frame replay each own an independent reference.
            public int references;
            public void Release(Stack<GoopOp> free)
            {
                if (--references == 0 && GoopWire.IsCellKind(op) && free.Count < GoopLiveLimit)
                    free.Push(this);
            }

            public bool MayHaveChargeTail
            {
                get
                {
                    return suspendedFloods > 0 || (lastFloodResume > recordedAt
                        && BraveTime.ScaledTimeSinceStartup < lastFloodResume + lifespanSeconds);
                }
            }
        }

        private readonly Stack<GoopOp> goopFreeCells = new Stack<GoopOp>();
        private readonly byte[][] goopLiveBuffers = new byte[GoopWire.MaxOpsPerMessage + 1][];
        private ulong goopDeferredLiveFrom;
        private bool goopLiveDebtPending;
        private struct GoopLiveCoverage
        {
            public Peer peer;
            public Guid incarnation;
            public int floor;
            public uint offered;
            public ulong offeredCut, confirmed, debtThrough;

            public void Bind(Peer target, int currentFloor)
            {
                if (peer != target || incarnation != target.incarnationId || floor != currentFloor)
                    this = new GoopLiveCoverage { peer = target, incarnation = target.incarnationId, floor = currentFloor };
            }
        }
        private readonly GoopLiveCoverage[] goopLiveCoverage = new GoopLiveCoverage[GoopHostRequestSlots];
        private readonly List<GoopOp> goopBatch = new List<GoopOp>();
        private readonly List<GoopOp> goopJournal = new List<GoopOp>();
        private readonly Queue<byte[]> goopResendQueue = new Queue<byte[]>();
        private const int GoopReceiveOpsPerFrame = 56;
        private readonly List<GoopOpWire> receivedGoopOps = new List<GoopOpWire>(GoopWire.MaxOpsPerMessage);
        private readonly Queue<PendingGoopOp> pendingGoopOps = new Queue<PendingGoopOp>();
        private struct PendingGoopOp
        {
            public GoopOpWire op;
            public bool replay;
            public float admittedAt;
        }
        private uint goopSequence;
        private uint appliedGoopSequence;   // datagram-level "this whole frame is old" filter
        private bool hasAppliedGoopSequence;
        private bool goopSnapshotRequired;
        private ulong nextGoopOpId = 1UL;
        // How far into goopBatch the paced flush has sent (see TickGoop).
        private int goopBatchSent;
        private long goopLiveFlushPaced;
        // The wire and native lifetimes share scaled game time. TickGoop runs per
        // frame: counting calls here would make the fade boundary depend on FPS.
        private struct GoopTickClock
        {
            private uint origin, sequence;
            private bool aligned;

            private static uint LocalTick
            {
                get { return GoopReplayTimingRules.ScaledTick(BraveTime.ScaledTimeSinceStartup); }
            }

            public uint Now { get { return GoopReplayTimingRules.Offset(LocalTick, origin); } }
            public bool Aligned { get { return aligned; } }

            public static float Elapsed(uint newer, uint older)
            {
                return GoopReplayTimingRules.Elapsed(newer, older);
            }

            public float AgeSince(uint hostTick)
            {
                // Only the extra, clock-estimated delay requires an ops header.
                // The baseline carries both of its own host-side time references.
                return aligned ? Elapsed(Now, hostTick) : 0f;
            }

            public void Reset()
            {
                origin = LocalTick;
                aligned = false;
            }

            // The validated ops header carries the host's send tick, including
            // on repair. Older datagrams must not wind the estimate backwards.
            public void Observe(uint packetSequence, uint hostTick)
            {
                if (!GoopReplayTimingRules.ShouldObserve(aligned, sequence, packetSequence)) return;
                origin = GoopReplayTimingRules.Offset(LocalTick, hostTick);
                sequence = packetSequence;
                aligned = true;
            }
        }

        private GoopTickClock goopClock;
        private uint goopHostTick { get { return goopClock.Now; } }
        private uint goopSelfTestFrame;
        private bool applyingNetworkGoop;
        private float goopFlushAt = -1f;
        private float goopDiagAt;
        private long goopStamps, goopReplayDuplicates, goopExpiredReplayRejects, goopUnknownDefinitions;
        private long goopOpsReceived, goopOpsApplied, goopOpsSkipped, goopInvalidDrops;
        // Per-epoch attribution (user ruling 2026-09-21): `stamps/applied/gap` used to be cumulative
        // only, so a run could not say *which phase* lost the ids - a boss fight spans several
        // floor/session epochs (`ClearGoopState` runs on each; measured ~4 in `20260921-034758-058`).
        // An epoch is exactly one `ClearGoopState`, `:epn` is its 1-based index, and every `:ep*` value
        // is (cumulative - value at the epoch's start), so two samples with the same `:epn` compare
        // directly while the closing values of the epoch that just ended stay readable as `:eplast`.
        private long goopEpochIndex;
        private long goopEpochStartStamps, goopEpochStartOpsReceived, goopEpochStartOpsApplied;
        private long goopEpochStartOpsSkipped, goopEpochStartReplayDuplicates;
        private long goopEpochStartOpsDeferred, goopEpochStartPumpFrames;
        // `goopGapDetected` is a ulong (`:goopGapDetected` below), so the epoch snapshots of it are too.
        private ulong goopEpochStartGap, goopLastEpochGap;
        private long goopLastEpochStamps, goopLastEpochApplied;
        private long goopDefinitionMismatches, goopDefinitionOverflow, goopRequestsReceived;
        // Round 3: the two apply-path refusals that used to return false without incrementing anything,
        // which makes them invisible to the counters even though they are counted in `:skip` (found by
        // exhausting `skip = dup + exp + gl` on the boss floor; both stayed 0 there, which is how the
        // duplicate-refusal question got settled).  A refusal that no counter explains is a refusal no
        // diagnosis can attribute.
        private long goopMissingManagerRejects, goopUnknownOpKindRejects;
        // Round 3: the duplicate refusals that named an id the receiver still reports as a hole (see the
        // dup branch in ApplyGoopOp).  Non-zero here is the pin's own signature; the log lines carry it.
        private long goopUnresolvedDuplicateLogs;
        // E6 诊断计数（限量记录未解析的表项名字，见 Apply 路径）。
        private long goopDefinitionResolveMisses;
        // E6 诊断计数（限量记录基线格引用的未知定义索引，见 baseline 解码路径）。
        private long goopBaselineUnknownLogged;
        private long goopBaselineRequestsUnserved, goopDefinitionResends, goopUncoverableCuts;
        // The host's proactive offer of the real cells after a burst too big for any receiver to
        // follow from the journal (see TickGoop), and its throttle.
        private long goopBaselineProactiveOffers;
        private float goopBaselineProactiveAt = -1000f;
        private const float GoopBaselineProactiveSeconds = 2f;
        private long goopTransformUnknowns;
        // Source causality (see GoopWire.CauseFormExact).  `goopSourceCauseZeroCaptured` counts a
        // host cause that really was 0; `goopSourceCauseReplays` counts replayed adds that handed
        // the native entry a known cause rather than the "no known cause" default;
        // `goopCauseFormUnknowns` counts records whose form byte is neither legacy nor exact, which
        // are read as legacy rather than guessed at.
        private long goopSourceCauseZeroCaptured, goopSourceCauseReplays, goopCauseFormUnknowns;

        // ---- #254: per-cell capture (ticket: native ignite / decay removal / force-clear / beam add)
        // Four native entries change goop one cell at a time and none of them enters the five
        // primitives: `IgniteCell` (LateUpdate spread and self ignition), `RemoveGoopedPosition`
        // (decay and every clear), the static `ForceClearGoopsInCell` (platforms/spawners/trapdoors)
        // and `AddGoopPoints` (the beam floor, which iterates `AddGoopedPosition` itself).  Each is
        // published as its own op kind so the receiver replays the same native entry it replays for
        // every other goop primitive; the counters below are the per-class account the run table
        // needs (`native_calls == published + excluded`, every exclusion bucket has a line here).
        // Depth counters (prefix ++ / postfix --) keep one native change from being stamped twice:
        // the five primitives and six transformations already publish an area op that replays their
        // inner per-cell calls, so whatever they reach is excluded instead of re-recorded.
        private int goopPrimitiveDepth, goopTransformDepth, goopAddPointsDepth, goopAddPositionDepth,
            goopForceClearDepth;
        private static DeadlyDeadlyGoopManager goopTimedRectScope;
        // Adapter-initiated native writes (a baseline sweep removing a stale cell) are replays, not the
        // client authoring goop: the capture gate skips them instead of counting them as :glc.
        private int goopCellReplayGuard;
        // Per-call decisions made in a prefix and consumed by the paired postfix (the pre-state has to
        // be read before the native body runs).
        private bool goopIgniteCellPublishable, goopRemoveCellPublishable, goopForceClearPublishable,
            goopAddPointsAuthority;
        private long goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite,
            goopCellPublishedForceClear;
        private long goopCellNestedPrim, goopCellNestedTransform, goopCellNestedAddPos, goopCellRmReadd,
            goopCellRmOp4, goopCellRmForceClear, goopCellRmAbsent, goopCellRmOther,
            goopCellRmBulkSnapshot, goopCellApplySuppressed, goopCellInstallSuppressed,
            goopCellAddArgs, goopCellDedupe,
            goopCellNoDefinition, goopCellInjected, goopCellHookFailures;
        private bool goopCellCaptureUnsupported;
        // Receive side: parsed per kind, applied per kind, and the two refusal classes.
        private long goopCellRecvAdd, goopCellRecvRemove, goopCellRecvIgnite, goopCellRecvForceClear;
        private long goopCellAppliedAdd, goopCellAppliedRemove, goopCellAppliedIgnite,
            goopCellAppliedForceClear;
        private long goopCellRefused, goopCellFaults;
        // Client-side effect verification of an applied cell op (the selftest samples are included;
        // the host's own injection is counted separately as `:injected`).
        private long goopCellInjectedIgniteVerified, goopCellInjectedRemoveVerified,
            goopCellInjectedForceClearApplied;
        // R2 fix2: the positive control is done only when each of the four classes injected at least
        // once, so a landed ④②③ attempt cannot hide a missing ①.  The free cell ④ created is kept so a
        // later attempt can retry ②/③ against the same cell instead of opening a new one each time.
        private long goopCellInjectedAdd, goopCellInjectedRemove, goopCellInjectedIgnite,
            goopCellInjectedForceClear;
        private IntVector2 goopCellSelfTestCell;
        private bool goopCellSelfTestCellValid;
        // Default off: unset means the run behaves exactly like the shipped build (negative control).
        private static readonly bool GoopCellSelfTestEnabled =
            Environment.GetEnvironmentVariable("ETGM_GOOP_CAPTURE_SELFTEST") == "1";
        private bool goopCellSelfTestDone;
        // #254 R1: an attempt that injected nothing is not "done" (plan §10.4: retry every 10 ticks
        // until the floor ends).  The retry gate is the frame count, and the attempt count is visible in
        // the diagnostic line so a run can tell "never sampled" from "sampled too early".
        //
        // R2 (PREREG v1.5): the retry budget is *per floor*.  A floor that owns no cell-bearing goop
        // manager may burn at most `GoopCellSelfTestAttemptCap` attempts (one every
        // `GoopCellSelfTestRetryTicks` ticks), then stops logging/attempting on that floor; entering a
        // new floor resets the budget, so a later floor can still land the positive control.  The run
        // total stays in `goopCellSelfTestAttempts` (`:injTry`).
        private const int GoopCellSelfTestRetryTicks = 10;
        private const int GoopCellSelfTestAttemptCap = 600;
        private int goopCellSelfTestAttempts;
        private int goopCellSelfTestFloorAttempts;
        private int goopCellSelfTestFloor = -1;
        private uint goopCellSelfTestRetryAt;
        // Epoch window (PREREG fixed口径: extend ClearGoopState rather than a log-diff script).
        private long goopEpochStartCellPubAdd, goopEpochStartCellPubRemove, goopEpochStartCellPubIgnite,
            goopEpochStartCellPubForceClear;
        private long goopEpochStartCellNatAdd, goopEpochStartCellNatRemove, goopEpochStartCellNatIgnite,
            goopEpochStartCellNatForceClear;
        private long goopLastEpochCellPubAdd, goopLastEpochCellPubRemove, goopLastEpochCellPubIgnite,
            goopLastEpochCellPubForceClear;
        private long goopLastEpochCellNatAdd, goopLastEpochCellNatRemove, goopLastEpochCellNatIgnite,
            goopLastEpochCellNatForceClear;

        // Keep plugin fields together in declaration order. Initialization must
        // not depend on the order in which the partial files are compiled.
        private static readonly Dictionary<GoopDefinitionKey, GoopDefinition> GoopDefinitionCache =
            new Dictionary<GoopDefinitionKey, GoopDefinition>();
        private static readonly Dictionary<string, List<GoopDefinition>> GoopNamedDefinitionCache =
            new Dictionary<string, List<GoopDefinition>>(StringComparer.Ordinal);
        private static bool goopDefinitionCatalogLoaded, goopDefinitionCatalogRefreshPending;
        private static int goopDefinitionCatalogScene;
        private static float goopDefinitionCatalogRetryAt;
        private static readonly Dictionary<GoopDefinition, GoopDefinitionKey> GoopVerifiedDefinitions =
            new Dictionary<GoopDefinition, GoopDefinitionKey>(new ReferenceComparer<GoopDefinition>());
        private static int goopDefinitionVerifiedFrame;

        // ---- definition table ---------------------------------------------

        private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        private readonly List<GoopDefinitionKey> goopRegisteredDefinitionKeys = new List<GoopDefinitionKey>();
        private readonly List<GoopDefinitionKey> goopReceivedDefinitionKeys = new List<GoopDefinitionKey>();
        private readonly Dictionary<GoopDefinitionKey, ushort> goopDefinitionIndex =
            new Dictionary<GoopDefinitionKey, ushort>();
        private readonly Dictionary<string, GoopDefinition> goopDefinitionByName = new Dictionary<string, GoopDefinition>();
        private CompatCustomGoopRegistry goopCustomRegistry = null;
        private bool goopDefinitionsDirty;
        private long goopDefinitionTablesSent, goopDefinitionTablesReceived;

        [ThreadStatic]
        private static List<GoopDefinition> goopDefinitionPath;

        // ---- capture ----
        private bool goopClientNativeDecayRemoving;

        // Only unfinished owners fence a cut. A line can own several iterators.
        private readonly HashSet<GoopOp> goopSuspendedHostFloods = new HashSet<GoopOp>();
        private GoopOp goopPublishingFlood;

        // A factory can return an iterator that Unity has not advanced yet. Fence
        // its owner immediately, not at the first yield, and keep the generation
        // on the lease itself. A line shares one journal record across all seeds.
        private readonly GoopTransformFlood.Pool goopFloodPool = new GoopTransformFlood.Pool();

        private bool goopPrimitiveChanged, goopTransformChanged, goopPrimitiveBurnRefresh;
        private readonly List<GoopPrimitiveBurnOutcome> goopPrimitiveBurnEvidence =
            new List<GoopPrimitiveBurnOutcome>();

        private GoopAddObservation goopAddObservation;
        private readonly Dictionary<GoopCellRefreshKey, float> goopCellRefreshSentAt =
            new Dictionary<GoopCellRefreshKey, float>();
        private readonly Queue<KeyValuePair<GoopCellRefreshKey, float>> goopCellRefreshExpiry =
            new Queue<KeyValuePair<GoopCellRefreshKey, float>>();
        private const float GoopCellRefreshCooldownSeconds = 0.15f;

        // ---- live journal and replay ----
        private readonly List<GoopOpWire> goopOpWireScratch = new List<GoopOpWire>(64);
        private const uint GoopMinimumLiveTicks = 1u;

        private int goopOpsAreaOutOfRangeLogs;
        private const int MaxGoopOpsAreaOutOfRangeLogs = 8;

        // #255: arm the exact native write sites before invoking the original entry.
        // Even a full-duration op needs a scope: its flood can resume many frames later.
        private bool goopTransformTimerHooksReady;
        private int goopTransformGeneration;
        private ulong? goopTransformBaselineCut; // null until publication; zero is a valid cut
        // One clock per oil cell, not per shape. Keep it across local fade/expiry
        // for lost refreshes, without retaining the native cell or its neighbors.
        private readonly Dictionary<IntVector2, GoopTransformTiming.Burn> goopCellBurns =
            new Dictionary<IntVector2, GoopTransformTiming.Burn>(GoopCellComparer);
        // Installation spans frames. Publish only the accepted baseline's
        // finite oil clocks, including the unlit tail between fade and expiry.
        private uint goopRestoredBurnId;
        private readonly Dictionary<IntVector2, GoopTransformTiming.Burn> goopRestoredBurns =
            new Dictionary<IntVector2, GoopTransformTiming.Burn>(GoopCellComparer);
        private GoopTransformTiming goopTransformTiming;
        private GoopTransformFlood goopTransformFlood;
        private readonly Dictionary<IntVector2, GoopTransformWrite.Owners> goopTransformOwners =
            new Dictionary<IntVector2, GoopTransformWrite.Owners>(GoopCellComparer);

        private readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        private readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        private ulong appliedGoopOpPrefix;

        // ---- requests and recovery ----
        // One exact-size cache per simultaneous queue position, separate from
        // live. Broadcast wraps/copies synchronously; never refill a partial queue.
        private readonly byte[][][] goopResendBuffers = {
            new byte[GoopWire.MaxOpsPerMessage + 1][], new byte[GoopWire.MaxOpsPerMessage + 1][] };

        private const int GoopHostRequestSlots = MaxPeers + 1;
        private readonly GoopHostRequestWork[] goopHostRequests = new GoopHostRequestWork[GoopHostRequestSlots];
        private const int GoopPendingLogCapacity = 64;
        private readonly Queue<string> goopPendingLogLines = new Queue<string>();
        private byte[] goopDefinitionTableBytes;
        private bool goopDefinitionResendPending;
        private long goopDefinitionTablesBuilt;
        private long goopHostRequestQueued, goopHostRequestHandled, goopHostRequestStale, goopHostRequestFloorDrops, goopHostRequestDeferred;
        private long goopHostHandlerCount, goopHostHandlerTicks, goopHostHandlerMaxTicks;
        private long goopLogRingDrops;
        private bool goopCutCollecting;
        private ulong goopGlobalClearWatermark;
        private bool goopProactiveCutPending;
        private float goopProactiveCutAt = -1000f;
        private int goopProactiveCutFloor;
        private bool goopReplayJobActive;
        private Peer goopReplayJobPeer;
        private Guid goopReplayJobIncarnation;
        private int goopReplayJobSlot;
        private ushort goopReplayJobFloor;
        private uint goopReplayJobCut;
        private readonly List<GoopOp> goopReplayJobValid = new List<GoopOp>();
        private int goopReplayJobIndex;
        private long goopReplayJobs, goopReplayBuilt;
        private long goopUncoverableReroutes;

        // A client asks for the floor's journal (and, when its cut is older than
        // the journal, the cell baseline) once per floor, after the native load
        // finished and the descriptor is live.
        private int goopRequestedFloor = -1;

        // 0x49 is already a floor-scoped reliable control row. In the reverse
        // direction the host asks peers to compare their cut with its head.
        // Repeat even when the map is empty or no more ops follow a UDP loss.
        private float goopWatermarkAt;
        private uint goopWatermarkThrough;
        private byte[] goopWatermarkPacket;

        // The next op id this client expects and the ids it knows are still
        // missing or unappliable.  A gap in a received datagram and a refusal the
        // host can answer (its definition table never arrived) both land here, so
        // one bounded repair loop covers both.
        private ulong goopNextExpectedOpId = 1UL;
        private ulong goopCutApplied;
        private readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        private long goopUnresolvedDropped;
        private bool goopRepairPending;
        private bool goopBaselineTailPending;
        private float goopRepairNextAt;
        private string goopRepairReason = "";
        // #1447：goopRepairGaveUp（:rg）已退役——#253 C4 已移除放弃路径，改由无进展/达上限后升级基线快照（goopRepairEscalations）。
        private long goopExpiredReplaySettled;
        private ulong goopGapDetected;
        private long goopExpiredReplayMarkers;
        private long goopReplayRequests;
        private bool goopBaselineRequested;
        // P0-1: the moment the receiver last asked the host for its real cells.  A
        // baseline transfer is a bulk snapshot (tens of thousands of cells on a
        // goop-heavy floor); asking again before the previous answer has had a
        // chance to arrive and drain only makes the host cut a fresh snapshot each
        // time, which is exactly the "baseline id 658 -> 671+, one every 0.1-0.5s"
        // storm.  The first ask is immediate; repeats are rate-limited.
        private float goopBaselineRequestedAt = -1000f;
        private const float GoopBaselineRepeatSeconds = 1.5f;
        private long goopBaselineRequestsSuppressed;
        // R9.3 follow-up: a replay that stops moving the cut is escalated to the baseline channel.
        private const int GoopRepairStallLimit = 3;
        private uint goopRepairLastCut;
        private int goopRepairStalls;
        private long goopBaselineEscalations;

        // D2 (#253): the definition wire table is only asked for when this end has evidence it
        // is missing; the bit is cleared on send and only re-armed by a new need episode (2s
        // debounce), so the host answers at most once per request and :dr <= :drs <= :dmn.
        private bool goopDefinitionTableNeed;
        private float goopDefinitionNeedAt = -1000f;
        private long goopDefinitionNeedEpisodes, goopDefinitionAsks;
        private long goopDefinitionShapeSeen;
        // D1 (#253): per-id replay ask counts, bounded by GoopUnresolvedCapacity by construction
        // (entries are added with the unresolved id and removed when it is applied or settled).
        private readonly Dictionary<ulong, byte> goopUnresolvedAsks = new Dictionary<ulong, byte>();
        private int goopRepairNoProgress;
        private int goopRepairSnapshotWait;
        private float goopRepairStallAt = -1f;
        // C11 (momus): the stall diagnostics used to print every repair tick (10250 lines in R1).
        // Only the *edges* are logged now; :stl/:rescal/:s2w keep their counter semantics.
        private bool goopRepairStallLogged, goopRepairWaitLogged;
        private long goopRepairStallEvents, goopRepairAskMax, goopRepairAskCapped, goopRepairWaits;
        private long goopRepairEscalations, goopRepairStallToAskMaxMs, goopRepairBaselineAckWhileBusy;
        private long goopExpiredDistinctIds;
        private ulong goopRepairSigLowest, goopRepairSigExpected;
        private uint goopRepairSigCut;
        private int goopRepairSigCount;
        // S8 (#253): a floor that ends with holes is reported once on the *next* floor (so the
        // :rgf residual is not counted from a teardown), and a teardown is counted separately.
        private bool goopRepairResidualPending;
        private int goopRepairResidualFloor, goopRepairResidualEpoch, goopRepairResidualUnresolved;
        private uint goopRepairResidualCut;
        private ulong goopRepairResidualExpected;
        private uint goopRepairResidualWire;
        private long goopRepairResidualFloorEnds, goopRepairResidualTeardowns;

        private void HandleGoopRequest(byte[] packet, Peer connection)
        {
            long handlerStart = System.Diagnostics.Stopwatch.GetTimestamp();
            if (!hosting || connection == null || connection.assignedSlot <= 0) return;
            ushort floor;
            uint cut;
            byte want;
            GoopWireError error;
            if (!GoopWire.TryReadRequest(packet, ProtocolRevision, out floor, out cut, out want, out error))
            {
                goopInvalidDrops++;
                return;
            }
            // A late inner request must not replace the current slot or arm a
            // definition resend / repair before the outbox checks its floor.
            if (floor != (ushort)GoopTransferFloor) { goopHostRequestFloorDrops++; return; }
            goopRequestsReceived++;
            // #256: this handler only parses, applies the arrival-time gates and records the work.
            // The snapshot cut, the definition-table build, the replay datagrams and every
            // log flush run in the tick (TickGoopBaselineCut / TickGoopDefinitions / TickGoopResend),
            // so the receive pump is never held by a 20ms+ snapshot.
            bool canOpen = CanOpenBaselineTransfers(connection);
            // S11 (#253): one fixed-length integer line per request so the stall -> request -> cut
            // sequence can be checked from the log alone.  #256 only moves the file flush into the
            // tick's bounded log ring; the text and the per-request count are unchanged.
            if (verboseLogs)
                EnqueueGoopLogLine("Goop request: cut=" + cut + " want=" + want + " inFlight=" + (canOpen ? 0 : 1) + " floor=" + floor);
            connection.goopBandFirst = cut + 1UL;
            bool hasDefinitions = (want & GoopWire.RequestWantDefinitions) != 0 && goopDefinitions.Count > 0;
            if (hasDefinitions) goopDefinitionResendPending = true;
            bool hasReplay = (want & GoopWire.RequestWantReplay) != 0;
            bool wantsBaseline = (want & GoopWire.RequestWantBaseline) != 0;
            bool gap = (hasReplay || wantsBaseline) && goopJournal.Count != 0
                && goopJournal[0].opId > cut + 1UL;
            if (gap)
            {
                goopUncoverableCuts++;
                hasReplay = false;
            }
            bool hasBaseline = false;
            if (gap || wantsBaseline)
            {
                if (!canOpen)
                {
                    goopFreshBaselineThrottled++;
                    goopFreshBaselineInFlight++;
                }
                else if (goopNativeAdapterReady)
                {
                    connection.goopFreshBaselineAt = Time.unscaledTime;
                    hasBaseline = true;
                }
                else goopBaselineRequestsUnserved++;
            }
            if (hasBaseline || hasReplay || gap)
                NoteGoopHostRequest(connection, floor, cut, want, hasBaseline, false, gap, hasReplay);
            long handlerTicks = System.Diagnostics.Stopwatch.GetTimestamp() - handlerStart;
            goopHostHandlerTicks += handlerTicks;
            goopHostHandlerCount++;
            if (handlerTicks > goopHostHandlerMaxTicks) goopHostHandlerMaxTicks = handlerTicks;
        }
        // ---- #256 host request outbox -------------------------------------------------
        // One slot per assigned peer (fixed array, no per-request allocation).  A repeat request
        // for the same peer merges into the pending slot; the cut job serves at most one slot at a
        // time and re-checks the peer identity (slot + incarnation) before spending any work.
        private void NoteGoopHostRequest(Peer connection, ushort floor, uint cut, byte want,
            bool hasBaseline, bool freshCut, bool journalGap, bool hasReplay)
        {
            int slot = connection.assignedSlot;
            if (slot <= 0 || slot >= goopHostRequests.Length) return;
            if (journalGap)
            {
                // Eviction is not expiry. Only a matching Applied can retire the
                // missing prefix. The request slot itself may be throttled, busy
                // with an older cut or dropped entirely; the live tick retries.
                if (FindPeerBySlot(slot) != connection) return;
                GoopLiveCoverage state = goopLiveCoverage[slot];
                state.Bind(connection, floor);
                ulong through = goopJournal[0].opId - 1UL;
                if (through > state.confirmed)
                {
                    state.debtThrough = Math.Max(state.debtThrough, through);
                    goopLiveCoverage[slot] = state;
                    goopLiveDebtPending = true;
                }
                else if ((want & GoopWire.RequestWantBaseline) == 0) return;
                if (!hasBaseline) return;
                freshCut = true;
            }
            GoopHostRequestWork work = goopHostRequests[slot];
            if (work.peer != connection || work.incarnation != connection.incarnationId || work.floor != floor)
            {
                work = new GoopHostRequestWork();
                work.peer = connection;
                work.slot = slot;
                work.incarnation = connection.incarnationId;
                work.firstAt = Time.unscaledTime;
                work.cut = cut;
                work.floor = floor;
            }
            work.lastAt = Time.unscaledTime;
            work.arrivals++;
            if (hasReplay)
                work.cut = work.hasReplay ? Math.Min(work.cut, cut) : cut;
            else if (!work.hasReplay && cut > work.cut) work.cut = cut;
            work.want |= want;
            work.hasBaseline |= hasBaseline;
            work.freshCut |= freshCut;
            work.hasReplay |= hasReplay;
            goopHostRequests[slot] = work;
            goopHostRequestQueued++;
        }

        private void ConsumeGoopHostRequest(int slot, bool baseline, bool replay)
        {
            if (slot <= 0 || slot >= goopHostRequests.Length) return;
            GoopHostRequestWork work = goopHostRequests[slot];
            if (work.peer == null) return;
            if (baseline) work.hasBaseline = false;
            if (replay) work.hasReplay = false;
            if (!work.hasBaseline && !work.hasReplay)
            {
                goopHostRequests[slot] = new GoopHostRequestWork();
                goopHostRequestHandled++;
            }
            else goopHostRequests[slot] = work;
        }

        private void ClearGoopHostRequestSlots()
        {
            Array.Clear(goopChargeRepairs, 0, goopChargeRepairs.Length);
            for (int i = 0; i < goopHostRequests.Length; i++)
                goopHostRequests[i] = new GoopHostRequestWork();
        }

        // ---- #256 bounded log ring ----------------------------------------------------
        // LogBoth writes the Unity log and an AutoFlush file.  A request-rate file flush inside the
        // receive pump measurably inflates the receive p99 (see the SLOW PACKET comment in
        // EtgMultiplayerMod.cs), so the handler only enqueues the line and TickGoop flushes a
        // bounded number of lines per frame in arrival order.
        private void EnqueueGoopLogLine(string line)
        {
            if (goopPendingLogLines.Count >= GoopPendingLogCapacity)
            {
                goopPendingLogLines.Dequeue();
                goopLogRingDrops++;
            }
            goopPendingLogLines.Enqueue(line);
        }

        private void FlushGoopPendingLogLines()
        {
            for (int i = 0; i < 8 && goopPendingLogLines.Count > 0; i++)
                LogBoth(goopPendingLogLines.Dequeue());
        }

        // ---- #256 staged journal replay (two datagrams per frame) ----
        private bool StartGoopReplayJob()
        {
            if (goopReplayJobActive) return false;
            // A peer can already have another request by the time its job finishes.
            for (int offset = 0; offset < goopHostRequests.Length - 1; offset++)
            {
                int slot = 1 + (goopReplayJobSlot + offset) % (goopHostRequests.Length - 1);
                GoopHostRequestWork work = goopHostRequests[slot];
                if (work.peer == null || !work.hasReplay) continue;
                Peer peer = FindPeerBySlot(slot);
                if (peer == null || peer != work.peer || peer.incarnationId != work.incarnation)
                {
                    goopHostRequests[slot] = new GoopHostRequestWork();
                    goopHostRequestStale++;
                    continue;
                }
                if (work.floor != (ushort)GoopTransferFloor)
                {
                    goopHostRequests[slot] = new GoopHostRequestWork();
                    goopHostRequestFloorDrops++;
                    continue;
                }
                // A queued replay may lose its prefix before the first build.
                if (goopJournal.Count != 0 && goopJournal[0].opId > work.cut + 1UL)
                {
                    ConsumeGoopHostRequest(slot, false, true);
                    NoteGoopHostRequest(peer, work.floor, work.cut, work.want,
                        goopNativeAdapterReady && CanOpenBaselineTransfers(peer), false, true, false);
                    goopUncoverableReroutes++;
                    continue;
                }
                List<GoopOp> valid = goopReplayJobValid;
                ulong markerFirst = 0UL, markerLast = 0UL;
                long markers = 0;
                for (int i = 0; i < goopJournal.Count; i++)
                {
                    GoopOp op = goopJournal[i];
                    // Only what the requester is actually missing: an op id at or below its cut was
                    // already applied there, and re-sending it under the same id would be refused.
                    if (op.opId <= work.cut) continue;
                    // Ops whose terrain has since expired travel as *settle markers*: their
                    // remaining-ticks field already carries the missing sentinel.
                    if (op.op != GoopWire.OpRemoveCircle && !IsGoopIgniteKind(op.op) && !op.MayHaveChargeTail
                        && RemainingTicks(op.recordedAt, op.lifespanSeconds)
                            == GoopWire.MissingRemainingTicks)
                    {
                        goopExpiredReplayMarkers++;
                        markers++;
                        if (markerFirst == 0UL) markerFirst = op.opId;
                        markerLast = op.opId;
                    }
                    op.references++;
                    valid.Add(op);
                }
                if (valid.Count == 0)
                {
                    ConsumeGoopHostRequest(slot, false, true);
                    continue;
                }
                goopReplayJobActive = true;
                goopReplayJobSlot = slot;
                goopReplayJobPeer = work.peer;
                goopReplayJobIncarnation = work.incarnation;
                goopReplayJobFloor = work.floor;
                goopReplayJobCut = work.cut;
                goopReplayJobIndex = 0;
                goopReplayJobs++;
                // This job owns just the pinned suffix. A later request (even
                // for the same peer) may need an earlier cut or a new tail.
                ConsumeGoopHostRequest(slot, false, true);
                if (verboseLogs)
                    LogBoth("Goop journal resend queued: " + valid.Count + " ops after cut " + work.cut
                        + " for slot " + slot + " (floor " + work.floor + ")"
                        + (markers > 0 ? ", " + markers + " of them settle markers for ids " + markerFirst
                            + ".." + markerLast + " (journal " + goopJournal[0].opId + ".."
                            + goopJournal[goopJournal.Count - 1].opId + ")" : ""));
                return true;
            }
            return false;
        }

        private int BuildGoopReplayDatagrams(int slots, byte[][][] sendBuffers = null)
        {
            if (goopReplayJobActive && (goopReplayJobFloor != (ushort)GoopTransferFloor
                || !GoopResendJobSlotOwned(goopReplayJobSlot, goopReplayJobPeer, goopReplayJobIncarnation)))
            {
                goopHostRequestStale++;
                FinishGoopReplayJob();
                return slots;
            }
            while (slots > 0 && goopReplayJobActive)
            {
                int count = Math.Min(GoopWire.MaxOpsPerMessage, goopReplayJobValid.Count - goopReplayJobIndex);
                if (count <= 0) { FinishGoopReplayJob(); break; }
                goopSequence++;
                // A replay keeps the original op ids (plan 7.3): the receiver deduplicates on them
                // instead of refreshing lifespans.
                bool needsCut;
                byte[] packet = BuildGoopOps(goopReplayJobValid, goopReplayJobIndex, count, goopSequence,
                    true, out needsCut, goopReplayJobPeer, sendBuffers == null ? null : sendBuffers[goopResendQueue.Count]);
                if (packet != null)
                {
                    goopResendQueue.Enqueue(packet);
                    goopReplayBuilt++;
                }
                goopReplayJobIndex += count;
                slots--;
            }
            return slots;
        }

        private void FinishGoopReplayJob()
        {
            goopReplayJobActive = false;
            for (int i = 0; i < goopReplayJobValid.Count; i++) goopReplayJobValid[i].Release(goopFreeCells);
            goopReplayJobValid.Clear();
            goopReplayJobPeer = null;
            goopReplayJobIncarnation = Guid.Empty;
        }

        private bool GoopResendJobSlotOwned(int slot, Peer peer, Guid incarnation)
        {
            if (slot <= 0 || peer == null) return false;
            Peer current = FindPeerBySlot(slot);
            return current != null && current == peer && current.incarnationId == incarnation;
        }

        // Replay jobs are multi-frame floor state. Clear pinned ops as well as queued datagrams.
        private void ClearGoopResendJobs()
        {
            FinishGoopReplayJob();
            goopReplayJobSlot = 0;
            goopReplayJobFloor = 0;
            goopReplayJobCut = 0U;
            goopReplayJobIndex = 0;
            // #256 v2 review P2: clear the queue too, so the direct ClearGoopBaselineSender path
            // (Session/Mod teardown) cannot leave queued old-floor datagrams behind.
            goopResendQueue.Clear();
        }

        private void TickGoopResend()
        {
            if (!hosting) return;
            int buildSlots = goopResendQueue.Count == 0 ? goopResendBuffers.Length : 0;
            if (buildSlots > 0 && !goopReplayJobActive) StartGoopReplayJob();
            if (buildSlots > 0 && goopReplayJobActive) BuildGoopReplayDatagrams(buildSlots, goopResendBuffers);
            // Two journal messages per frame keep a reconnect rebuild bounded.
            for (int i = 0; i < 2 && goopResendQueue.Count > 0; i++)
                BroadcastWorldPacket(goopResendQueue.Dequeue());
        }
        // P2-3 (M11): the receiver's baseline assembly and install queue are floor state.
        // A half-received block from the old floor must not linger across a floor change: its
        // chunks name the old floor's rooms, and installing its cells onto the new floor would
        // recreate terrain the host has since rebuilt (a cross-floor leak the pending-queue
        // clear alone did not cover).
        private void ClearGoopBaselineFloorState()
        {
            ClearGoopBaselineSender();
            AbandonGoopBaselineAssembly();
            clientGoopBaselineNewestId = 0;
            clientGoopBaselineVerifiedIds.Clear();
            goopBaselineAppliedReceipt = null;
            goopBaselineSentAggregates.Clear();
            goopBaselineSentOrder.Clear();
        }

        private void ClearGoopCaptureScopes()
        {
            goopPrimitiveDepth = goopTransformDepth = goopAddPointsDepth = goopAddPositionDepth = goopForceClearDepth = 0;
            goopPrimitiveChanged = goopPrimitiveBurnRefresh = goopTransformChanged = goopAddPointsAuthority = false;
            goopPrimitiveBurnEvidence.Clear();
            goopForceClearPublishable = goopRemoveCellPublishable = false;
            goopAddObservation = default(GoopAddObservation);
            goopTimedRectScope = null;
        }

        // Identity (not the dungeon generation) owns operation ids and the
        // contiguous applied prefix. Binding refreshes keep this namespace.
        private void ResetGoopWireSession()
        {
            nextGoopOpId = goopNextExpectedOpId = 1UL;
            appliedGoopOpPrefix = goopCutApplied = 0UL;
            appliedGoopOpIds.Clear();
            appliedGoopOpOrder.Clear();
            goopSequence = appliedGoopSequence = hostGoopBaselineId = 0;
            goopBaselineAppliedReceipt = null;
            hasAppliedGoopSequence = false;
            goopRepairResidualPending = false;
        }

        private void ClearGoopState()
        {
            goopOpsAreaOutOfRangeLogs = 0;
            ClearPendingGoopBaselineRefusal();
            ResetGoopFloods();
            goopTransformBaselineCut = null;
            goopCellBurns.Clear();
            goopRestoredBurns.Clear();
            goopRestoredBurnId = 0u;
            goopTransformOwners.Clear();
            ClearGoopCaptureScopes();
            goopCellCreations.Clear();
            goopCellRefreshSentAt.Clear();
            goopCellRefreshExpiry.Clear();
            // S8 (#253): a floor that ends with holes is *pending*, not failed - the switch happens
            // before the next floor's first tick, and a teardown (session end / lobby) is counted
            // separately so a disconnect is never reported as an unconverged floor.
            // C10: the floor this clear ends.  The host never writes myFloor (client-only field), its
            // floor end is hostFloorCounter - already the previous floor at this point of BeginHostFloor.
            int checkpointFloor = hosting ? hostFloorCounter : myFloor;
            long residualUnresolved = goopUnresolvedOpIds.Count;
            if (residualUnresolved > 0)
            {
                if (sessionStarted && myFloor > 0)
                {
                    goopRepairResidualPending = true;
                    goopRepairResidualUnresolved = (int)residualUnresolved;
                    goopRepairResidualCut = GoopCut();
                    goopRepairResidualExpected = goopNextExpectedOpId;
                    goopRepairResidualFloor = myFloor;
                    goopRepairResidualEpoch = (int)sessionEpoch;
                    goopRepairResidualWire = GoopResidualWireToken();
                }
                else
                {
                    goopRepairResidualTeardowns++;
                    LogBoth("Goop repair residual at teardown: unresolved=" + residualUnresolved
                        + " cut=" + GoopCut() + " expected=" + goopNextExpectedOpId
                        + " floor=" + checkpointFloor + " epoch=" + sessionEpoch);
                    LogGoopConvergenceCheckpoint("teardown", checkpointFloor);
                }
            }
            // P1 (momus): the closing checkpoint belongs to the *floor*, not to the residual.  The
            // host never carries unresolved ids, so a checkpoint only inside the residual block made
            // acceptance 4 unpairable (host silent; client only on a holey floor).  One row per end
            // per floor end; the teardown case above has its own stage and is not paired.
            // C10: myFloor is the client's own floor field (only the descriptor path writes it), so
            // the host must use its own counter or it would never log a checkpoint at all.
            if (sessionStarted && checkpointFloor > 0) LogGoopConvergenceCheckpoint("floor-end", checkpointFloor);
            // Close the ending epoch before anything is cleared: the counters a reader compares are
            // cumulative, so its closing stamps/applied/gap are captured here and the new epoch's
            // baseline is taken from this same instant (`:eplast` is the epoch that just ended).
            // The receive-pump peak is epoch-scoped too, because `pumpLeftoverPeak` is a global max.
            goopLastEpochStamps = goopStamps - goopEpochStartStamps;
            goopLastEpochApplied = goopOpsApplied - goopEpochStartOpsApplied;
            goopLastEpochGap = goopGapDetected - goopEpochStartGap;
            // #254: the per-cell classes are compared per floor epoch, so the four published and the
            // four native counts close here with everything else and the new epoch's baselines are
            // taken from the same instant.
            goopLastEpochCellPubAdd = goopCellPublishedAdd - goopEpochStartCellPubAdd;
            goopLastEpochCellPubRemove = goopCellPublishedRemove - goopEpochStartCellPubRemove;
            goopLastEpochCellPubIgnite = goopCellPublishedIgnite - goopEpochStartCellPubIgnite;
            goopLastEpochCellPubForceClear = goopCellPublishedForceClear - goopEpochStartCellPubForceClear;
            goopLastEpochCellNatAdd = goopNativeCellAdds - goopEpochStartCellNatAdd;
            goopLastEpochCellNatRemove = goopNativeCellRemoves - goopEpochStartCellNatRemove;
            goopLastEpochCellNatIgnite = goopNativeCellIgnites - goopEpochStartCellNatIgnite;
            goopLastEpochCellNatForceClear = goopNativeCellForceClears - goopEpochStartCellNatForceClear;
            goopEpochIndex++;
            goopEpochStartStamps = goopStamps;
            goopEpochStartOpsReceived = goopOpsReceived;
            goopEpochStartOpsApplied = goopOpsApplied;
            goopEpochStartOpsSkipped = goopOpsSkipped;
            goopEpochStartReplayDuplicates = goopReplayDuplicates;
            goopEpochStartOpsDeferred = goopOpsDeferredWhileLoading;
            goopEpochStartGap = goopGapDetected;
            goopEpochStartCellPubAdd = goopCellPublishedAdd;
            goopEpochStartCellPubRemove = goopCellPublishedRemove;
            goopEpochStartCellPubIgnite = goopCellPublishedIgnite;
            goopEpochStartCellPubForceClear = goopCellPublishedForceClear;
            goopEpochStartCellNatAdd = goopNativeCellAdds;
            goopEpochStartCellNatRemove = goopNativeCellRemoves;
            goopEpochStartCellNatIgnite = goopNativeCellIgnites;
            goopEpochStartCellNatForceClear = goopNativeCellForceClears;
            goopEpochStartPumpFrames = pumpFramesWithLeftover;
            pumpLeftoverEpochPeak = 0;
            goopBatch.Clear();
            pendingGoopOps.Clear();
            receivedGoopOps.Clear();
            goopBatchSent = 0;
            goopClientNativeDecayRemoving = false;
            goopPeerSentDefFingerprints.Clear();
            goopJournal.Clear();
            goopResendQueue.Clear();
            ClearGoopResendJobs();
            goopFlushAt = -1f;
            appliedGoopSequence = 0;
            hasAppliedGoopSequence = false;
            goopSnapshotRequired = false;
            goopDeferredPrompt = false;
            goopRepairSigLowest = goopRepairSigExpected = 0UL;
            goopRepairSigCut = 0;
            goopRepairSigCount = 0;
            goopBaselineProactiveAt = -1000f;
            goopWatermarkThrough = 0;
            goopWatermarkAt = 0f;
            goopWatermarkPacket = null;
            goopDeferredLiveFrom = 0;
            goopClock.Reset();
            goopSelfTestFrame = 0;
            // The op-id space is *session* state and deliberately survives the floor.  Both ends clear
            // here at their own floor change - the host in BeginHostFloor, the receiver when it accepts
            // the descriptor, and the lock-step load puts those seconds apart - so a per-floor restart
            // lets the receiver judge the new floor's ids against the *previous* floor's applied set:
            // an id it already applied comes back a duplicate, its cells are never laid, and the hole
            // pins the cut.  That is also the one hazard that makes widening the hole list unsafe
            // below, and it is the most likely cause of the E6 regression this file records: noting a
            // refused id that belongs to a generation the host can no longer deliver leaves a hole
            // nothing can fill, so the clean-link case (`T06-01/024-reset-clean`) never converged while
            // the wi-fi counters stayed literally unchanged.  With one id space for the session the
            // receiver's "already applied" answer is about *this* sequence, so a refused id is always
            // something the host stamped and can still replay or settle.
            // This run's boss floor (`20260921-001147-758`) does *not* prove the collision fired:
            // `applied` was still 1 when the floor started, so the applied set held no previous-floor
            // ids there.  It is kept as the structural precondition, not as this run's diagnosis.
            // `appliedGoopOpPrefix` and the applied window are part of the same dedup state and stay
            // with it.
            goopUnresolvedOpIds.Clear();
            goopUnresolvedAsks.Clear();
            goopUnresolvedDropped = 0;
            goopRepairPending = false;
            goopBaselineTailPending = false;
            goopRepairNextAt = 0f;
            goopRepairNoProgress = 0;
            goopRepairSnapshotWait = 0;
            goopRepairStalls = 0;
            goopRepairLastCut = 0u;
            goopRepairStallAt = -1f;
            goopRepairStallLogged = false;
            goopRepairWaitLogged = false;
            goopRepairReason = "";
            // P0-1: the baseline-request throttle is per floor/generation, like the rest.
            goopBaselineRequested = false;
            goopBaselineRequestedAt = -1000f;
            // D2: the table need is per floor too; the shape-reject baseline is re-read so a
            // counter that did not move on this floor cannot arm the ask.
            goopDefinitionTableNeed = false;
            goopDefinitionNeedAt = -1000f;
            goopDefinitionShapeSeen = goopBaselineShapeRejects;
            goopDefinitions.Clear();
            goopReceivedDefinitionKeys.Clear();
            goopRegisteredDefinitionKeys.Clear();
            goopDefinitionIndex.Clear();
            goopDefinitionByName.Clear();
            goopDefinitionsDirty = false;
            // #256: the cached table bytes belong to the cleared definitions; pending request work and
            // the log ring are floor state too.
            goopDefinitionTableBytes = null;
            goopDefinitionResendPending = false;
            ClearGoopHostRequestSlots();
            goopPendingLogLines.Clear();
            goopProactiveCutPending = false;
            goopCutCollecting = false;
            goopRequestedFloor = -1;
            // P2-3 (M11): the baseline assembly/install queue is floor state too.
            ClearGoopBaselineFloorState();
            ClearFriendlyGoopFloorState();
        }

        // E6 判别诊断（只读，2026-09-19）：基线"分片到了却没装"的两种候选——
        // ① 每个已挂载的 chunk 都缺个别 part（分片级丢失、无重传）；② Begin 从未被接受（`chunks` 恒 0）。
        // 这里报告：已挂载块数 / 已收齐块数 / 缺的分片总数 / 第一个缺失样本 / 陈旧丢弃数。
        private string DescribeGoopBaselineAssembly()
        {
            int mounted = clientGoopBaselineParts.Count;
            int completeChunks = 0;
            int missingParts = 0;
            string sample = "none";
            foreach (KeyValuePair<long, GoopBaselineChunk> pair in clientGoopBaselineParts)
            {
                bool whole = true;
                bool[] received = pair.Value.received;
                for (int i = 0; i < received.Length; i++)
                {
                    if (received[i]) continue;
                    whole = false;
                    missingParts++;
                    if (sample == "none")
                        sample = pair.Key + "#" + i + "/" + received.Length;
                }
                if (whole) completeChunks++;
            }
            return ":bmount" + mounted + ":bwhole" + completeChunks + ":bmiss" + missingParts
                + ":bsample" + sample + ":bstale" + goopBaselineStaleDrops
                + ":brej" + goopBaselineShapeRejects + ":bparts" + goopBaselinePartsReceived;
        }

        private string DescribeGoopCounters()
        {
            return "gp=" + goopStamps + ":req" + goopRequestsReceived + ":ops" + goopOpsReceived
                + "/" + goopOpsApplied + ":skip" + goopOpsSkipped
                + ":dup" + goopReplayDuplicates + ":exp" + goopExpiredReplayRejects
                + ":unk" + goopUnknownDefinitions + ":inv" + goopInvalidDrops
                + ":def" + goopDefinitionTablesSent + "/" + goopDefinitionTablesReceived
                + ":mm" + goopDefinitionMismatches + ":of" + goopDefinitionOverflow
                + ":bl" + goopBaselineRequestsUnserved + ":dr" + goopDefinitionResends
                + ":uc" + goopUncoverableCuts
                + ":fbt" + goopFreshBaselineThrottled
                + ":brs" + goopBaselineRequestsSuppressed
                + ":gap" + goopGapDetected + ":rr" + goopReplayRequests + ":ru" + goopUnresolvedOpIds.Count
                + ":rd" + goopUnresolvedDropped
                // #253 D1/D2/D3: repair progress, per-id ask cap, in-flight suppression, residual
                // and the definition-table need counters (:exp keeps its old meaning = marker
                // receipts; :expi is the distinct-id count).
                + ":rqmax" + goopRepairAskMax + ":rcap" + goopRepairAskCapped
                + ":rwait" + goopRepairWaits + ":rescal" + goopRepairEscalations
                + ":stl" + goopRepairStallEvents + ":s2w" + goopRepairStallToAskMaxMs
                + ":rgf" + goopRepairResidualFloorEnds + ":rgtd" + goopRepairResidualTeardowns
                + ":expi" + goopExpiredDistinctIds
                + ":dmn" + goopDefinitionNeedEpisodes + ":drs" + goopDefinitionAsks
                + ":bpb" + goopRepairBaselineAckWhileBusy
                + ":fib" + goopFreshBaselineInFlight
                // #256: host request outbox and staged cut.  :h49n/:h49ms/:h49max are the handler's
                // own stopwatch samples (n, mean us, max us), so the ticket's handler-internal time
                // is readable from the same line as the frame-level samples.  :hqr queued, :hqd
                // handled, :hqs stale slot, :hqx floor drop, :hbp proactive offers, :hbu
                // execution-time CanOpen refusals, :hbc budget defers, :hba abandons (:hbj journal,
                // :hbd definitions, :hbf floor), :hbo starvation grants, :hcb hard-budget stops,
                // :hbr manager re-reads, :hbrs retry-cap abandons, :dbs table bytes built, :rq/:rb
                // replay jobs/datagrams, :ucd uncoverable reroutes. Retired band counters stay zero.
                + ":h49n" + goopHostHandlerCount
                + ":h49ms" + (goopHostHandlerCount > 0 ? (goopHostHandlerTicks * 1000000L) / System.Diagnostics.Stopwatch.Frequency / goopHostHandlerCount : 0L)
                + ":h49max" + (goopHostHandlerMaxTicks * 1000000L) / System.Diagnostics.Stopwatch.Frequency
                + ":hqr" + goopHostRequestQueued + ":hqd" + goopHostRequestHandled
                + ":hqs" + goopHostRequestStale + ":hqx" + goopHostRequestFloorDrops
                + ":hbp" + goopBaselineProactiveOffers + ":hbu" + goopHostRequestDeferred
                + ":hbc" + goopCutDeferredFrames
                + ":hba" + goopCutAbandons + ":hbj" + goopCutAbandonJournal
                + ":hbd" + goopCutAbandonDefinition + ":hbf" + goopCutAbandonFloor
                + ":hbo" + goopCutStarvedGrants + ":hcb" + goopCutBudgetOvershoots
                + ":hbr" + goopCutRetries + ":hbrs" + goopCutRetryAbandons
                + ":dbs" + goopDefinitionTablesBuilt
                + ":rq" + goopReplayJobs + ":rb" + goopReplayBuilt
                + ":skc0"
                + ":ucd" + goopUncoverableReroutes
                + ":gx" + goopOpApplyFaults + ":gl" + goopOpsDeferredWhileLoading
                + ":gmm" + goopMissingManagerRejects + ":gko" + goopUnknownOpKindRejects
                + ":gdu" + goopUnresolvedDuplicateLogs
                // Round 3: op-family datagrams the receive backlog dropped (must stay 0 now that the
                // family is exempt from the soft budget), and how often the live flush was paced across
                // frames instead of bursting.
                + ":obd" + goopOpBacklogDrops + ":glp" + goopLiveFlushPaced
                // Round 3: how many journal ops the replay answers with a settle marker, and the id span
                // of the last such answer (see the resend builder).
                + ":erm" + goopExpiredReplayMarkers
                + ":sk0/0"
                + ":gds" + goopStaleDatagramDrops + ":glc" + goopLocalAuthorRejects
                + ":gao" + goopReplayAgedOps + ":gac" + goopReplayAgedCells
                + "/" + goopNativeAgeBoxSkips
                + ":tu" + goopTransformUnknowns
                // Source causality: `sc0` is a host cause that really was 0, `scr` is replayed adds
                // that handed the native entry a known cause instead of its -1 default, `scu` is
                // records whose form byte is an unknown format.
                + ":sc0" + goopSourceCauseZeroCaptured + ":scr" + goopSourceCauseReplays
                + ":scu" + goopCauseFormUnknowns
                // Per-epoch attribution (user ruling): the cumulative numbers above cannot say which
                // phase of a fight lost the ids.  `:epg` is the gap *of this epoch* and
                // `:epl<peak>f<frames>` carries the receive-pump leftovers of the same epoch
                // (`pumpLeftoverPeak` is a global max, so a per-epoch peak is tracked separately) - the
                // two sit next to each other so "the gap grew while the pump was overflowing" is one
                // line instead of two guesses.  `:eplast` is the epoch that just ended (stamps/applied/gap).
                + ":epn" + goopEpochIndex
                + ":eps" + (goopStamps - goopEpochStartStamps)
                + ":epr" + (goopOpsReceived - goopEpochStartOpsReceived)
                + ":epa" + (goopOpsApplied - goopEpochStartOpsApplied)
                + ":epk" + (goopOpsSkipped - goopEpochStartOpsSkipped)
                + ":epd" + (goopReplayDuplicates - goopEpochStartReplayDuplicates)
                + ":epw" + (goopOpsDeferredWhileLoading - goopEpochStartOpsDeferred)
                + ":epg" + (goopGapDetected - goopEpochStartGap)
                + ":epl" + pumpLeftoverEpochPeak + "f"
                + (pumpFramesWithLeftover - goopEpochStartPumpFrames)
                + ":eplast" + goopLastEpochStamps + "/" + goopLastEpochApplied + "/" + goopLastEpochGap
                // #254: per-cell classes.  Published (host) and native entry counts per kind, the
                // receive/apply/verify counts (client), then the exclusion buckets in the plan's
                // matrix order, the selftest injection count, hook failures and the per-epoch deltas.
                + ":gcpub" + goopCellPublishedAdd + "/" + goopCellPublishedRemove + "/"
                + goopCellPublishedIgnite + "/" + goopCellPublishedForceClear
                + ":gcnat" + goopNativeCellAdds + "/" + goopNativeCellRemoves + "/"
                + goopNativeCellIgnites + "/" + goopNativeCellForceClears
                + ":gcrecv" + goopCellRecvAdd + "/" + goopCellRecvRemove + "/"
                + goopCellRecvIgnite + "/" + goopCellRecvForceClear
                + ":gcapl" + goopCellAppliedAdd + "/" + goopCellAppliedRemove + "/"
                + goopCellAppliedIgnite + "/" + goopCellAppliedForceClear
                + ":gcvfy" + goopCellInjectedIgniteVerified + "/" + goopCellInjectedRemoveVerified
                + "/" + goopCellInjectedForceClearApplied
                + ":gcx" + goopCellFaults + "/" + goopCellRefused
                + ":gcex" + goopCellNestedPrim + "/" + goopCellNestedTransform + "/"
                + goopCellNestedAddPos + "/" + goopCellRmReadd + "/" + goopCellRmOp4 + "/"
                + goopCellRmForceClear + "/" + goopCellRmAbsent + "/" + goopCellRmOther + "/"
                + goopCellRmBulkSnapshot + "/" + goopCellApplySuppressed + "/"
                + goopCellInstallSuppressed + "/" + goopCellAddArgs + "/0/0/"
                + goopCellDedupe + "/" + goopCellNoDefinition
                + ":injected" + goopCellInjected + ":injTry" + goopCellSelfTestAttempts
                + ":cellHooks" + goopCellHookFailures + "/" + (goopCellCaptureUnsupported ? 1 : 0)
                + ":epgc" + (goopCellPublishedAdd - goopEpochStartCellPubAdd) + "/"
                + (goopCellPublishedRemove - goopEpochStartCellPubRemove) + "/"
                + (goopCellPublishedIgnite - goopEpochStartCellPubIgnite) + "/"
                + (goopCellPublishedForceClear - goopEpochStartCellPubForceClear) + "n"
                + (goopNativeCellAdds - goopEpochStartCellNatAdd) + "/"
                + (goopNativeCellRemoves - goopEpochStartCellNatRemove) + "/"
                + (goopNativeCellIgnites - goopEpochStartCellNatIgnite) + "/"
                + (goopNativeCellForceClears - goopEpochStartCellNatForceClear)
                + ":epgcL" + goopLastEpochCellPubAdd + "/" + goopLastEpochCellPubRemove + "/"
                + goopLastEpochCellPubIgnite + "/" + goopLastEpochCellPubForceClear + "n"
                + goopLastEpochCellNatAdd + "/" + goopLastEpochCellNatRemove + "/"
                + goopLastEpochCellNatIgnite + "/" + goopLastEpochCellNatForceClear
                + ", " + DescribeGoopNative()
                + ", " + DescribeGoopBaseline()
                + DescribeGoopBaselineAssembly()
                + " " + DescribeCorpseSync();
        }
    }
}
