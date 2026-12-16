using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class EtgMultiplayerGoopState
    {
        internal long goopFreshBaselineThrottled;
        internal long goopFreshBaselineInFlight;

        // Goop op containment (2026-09-20).  The op apply path used to let a native failure escape
        // into the receive pump, which discarded the rest of the datagram *and* the rest of the
        // frame's datagrams while every counter still looked consistent: the clients held 432 of the
        // host's 956 ops while reporting `ops432/432`.  A fault now leaves the op unresolved and is
        // counted here instead.  `:gl` counts the ops deferred because the game was loading the
        // level (the native entry silently discards cells then).
        internal long goopOpApplyFaults;
        internal long goopOpsDeferredWhileLoading;
        // Round 2: whole-datagram stale drops (live stream only), the local game asking for a goop
        // mutation on a non-host end, and the prompt re-ask that follows a loading deferral.
        internal long goopStaleDatagramDrops;
        internal long goopLocalAuthorRejects;
        internal bool goopDeferredPrompt;

        internal readonly Stack<EtgMultiplayerPlugin.GoopOp> goopFreeCells = new Stack<EtgMultiplayerPlugin.GoopOp>();
        internal readonly byte[][] goopLiveBuffers = new byte[GoopWire.MaxOpsPerMessage + 1][];
        internal ulong goopDeferredLiveFrom;
        internal bool goopLiveDebtPending;
        internal readonly EtgMultiplayerPlugin.GoopLiveCoverage[] goopLiveCoverage = new EtgMultiplayerPlugin.GoopLiveCoverage[EtgMultiplayerPlugin.GoopHostRequestSlots];
        internal readonly List<EtgMultiplayerPlugin.GoopOp> goopBatch = new List<EtgMultiplayerPlugin.GoopOp>();
        internal readonly List<EtgMultiplayerPlugin.GoopOp> goopJournal = new List<EtgMultiplayerPlugin.GoopOp>();
        internal readonly Queue<byte[]> goopResendQueue = new Queue<byte[]>();
        internal readonly List<GoopOpWire> receivedGoopOps = new List<GoopOpWire>(GoopWire.MaxOpsPerMessage);
        internal readonly Queue<EtgMultiplayerPlugin.PendingGoopOp> pendingGoopOps = new Queue<EtgMultiplayerPlugin.PendingGoopOp>();
        internal uint goopSequence;
        internal uint appliedGoopSequence;   // datagram-level "this whole frame is old" filter
        internal bool hasAppliedGoopSequence;
        internal bool goopSnapshotRequired;
        internal ulong nextGoopOpId = 1UL;
        // How far into goopBatch the paced flush has sent (see TickGoop).
        internal int goopBatchSent;
        internal long goopLiveFlushPaced;

        internal EtgMultiplayerPlugin.GoopTickClock goopClock;
        internal uint goopSelfTestFrame;
        internal bool applyingNetworkGoop;
        internal float goopFlushAt = -1f;
        internal float goopDiagAt;
        internal long goopStamps, goopReplayDuplicates, goopExpiredReplayRejects, goopUnknownDefinitions;
        internal long goopOpsReceived, goopOpsApplied, goopOpsSkipped, goopInvalidDrops;
        // Per-epoch attribution (user ruling 2026-09-21): `stamps/applied/gap` used to be cumulative
        // only, so a run could not say *which phase* lost the ids - a boss fight spans several
        // floor/session epochs (`ClearGoopState` runs on each; measured ~4 in `20260921-034758-058`).
        // An epoch is exactly one `ClearGoopState`, `:epn` is its 1-based index, and every `:ep*` value
        // is (cumulative - value at the epoch's start), so two samples with the same `:epn` compare
        // directly while the closing values of the epoch that just ended stay readable as `:eplast`.
        internal long goopEpochIndex;
        internal long goopEpochStartStamps, goopEpochStartOpsReceived, goopEpochStartOpsApplied;
        internal long goopEpochStartOpsSkipped, goopEpochStartReplayDuplicates;
        internal long goopEpochStartOpsDeferred, goopEpochStartPumpFrames;
        // `goopGapDetected` is a ulong (`:goopGapDetected` below), so the epoch snapshots of it are too.
        internal ulong goopEpochStartGap, goopLastEpochGap;
        internal long goopLastEpochStamps, goopLastEpochApplied;
        internal long goopDefinitionMismatches, goopDefinitionOverflow, goopRequestsReceived;
        // Round 3: the two apply-path refusals that used to return false without incrementing anything,
        // which makes them invisible to the counters even though they are counted in `:skip` (found by
        // exhausting `skip = dup + exp + gl` on the boss floor; both stayed 0 there, which is how the
        // duplicate-refusal question got settled).  A refusal that no counter explains is a refusal no
        // diagnosis can attribute.
        internal long goopMissingManagerRejects, goopUnknownOpKindRejects;
        // Round 3: the duplicate refusals that named an id the receiver still reports as a hole (see the
        // dup branch in ApplyGoopOp).  Non-zero here is the pin's own signature; the log lines carry it.
        internal long goopUnresolvedDuplicateLogs;
        // E6 诊断计数（限量记录未解析的表项名字，见 Apply 路径）。
        internal long goopDefinitionResolveMisses;
        // E6 诊断计数（限量记录基线格引用的未知定义索引，见 baseline 解码路径）。
        internal long goopBaselineUnknownLogged;
        internal long goopBaselineRequestsUnserved, goopDefinitionResends, goopUncoverableCuts;
        // The host's proactive offer of the real cells after a burst too big for any receiver to
        // follow from the journal (see TickGoop), and its throttle.
        internal long goopBaselineProactiveOffers;
        internal float goopBaselineProactiveAt = -1000f;
        internal long goopTransformUnknowns;
        // Source causality (see GoopWire.CauseFormExact).  `goopSourceCauseZeroCaptured` counts a
        // host cause that really was 0; `goopSourceCauseReplays` counts replayed adds that handed
        // the native entry a known cause rather than the "no known cause" default;
        // `goopCauseFormUnknowns` counts records whose form byte is neither legacy nor exact, which
        // are read as legacy rather than guessed at.
        internal long goopSourceCauseZeroCaptured, goopSourceCauseReplays, goopCauseFormUnknowns;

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
        internal int goopPrimitiveDepth, goopTransformDepth, goopAddPointsDepth, goopAddPositionDepth,
            goopForceClearDepth;
        // Adapter-initiated native writes (a baseline sweep removing a stale cell) are replays, not the
        // client authoring goop: the capture gate skips them instead of counting them as :glc.
        internal int goopCellReplayGuard;
        // Per-call decisions made in a prefix and consumed by the paired postfix (the pre-state has to
        // be read before the native body runs).
        internal bool goopIgniteCellPublishable, goopRemoveCellPublishable, goopForceClearPublishable,
            goopAddPointsAuthority;
        internal long goopCellPublishedAdd, goopCellPublishedRemove, goopCellPublishedIgnite,
            goopCellPublishedForceClear;
        internal long goopCellNestedPrim, goopCellNestedTransform, goopCellNestedAddPos, goopCellRmReadd,
            goopCellRmOp4, goopCellRmForceClear, goopCellRmAbsent, goopCellRmOther,
            goopCellRmBulkSnapshot, goopCellApplySuppressed, goopCellInstallSuppressed,
            goopCellAddArgs, goopCellDedupe,
            goopCellNoDefinition, goopCellInjected, goopCellHookFailures;
        internal bool goopCellCaptureUnsupported;
        // Receive side: parsed per kind, applied per kind, and the two refusal classes.
        internal long goopCellRecvAdd, goopCellRecvRemove, goopCellRecvIgnite, goopCellRecvForceClear;
        internal long goopCellAppliedAdd, goopCellAppliedRemove, goopCellAppliedIgnite,
            goopCellAppliedForceClear;
        internal long goopCellRefused, goopCellFaults;
        // Client-side effect verification of an applied cell op (the selftest samples are included;
        // the host's own injection is counted separately as `:injected`).
        internal long goopCellInjectedIgniteVerified, goopCellInjectedRemoveVerified,
            goopCellInjectedForceClearApplied;
        // R2 fix2: the positive control is done only when each of the four classes injected at least
        // once, so a landed ④②③ attempt cannot hide a missing ①.  The free cell ④ created is kept so a
        // later attempt can retry ②/③ against the same cell instead of opening a new one each time.
        internal long goopCellInjectedAdd, goopCellInjectedRemove, goopCellInjectedIgnite,
            goopCellInjectedForceClear;
        internal IntVector2 goopCellSelfTestCell;
        internal bool goopCellSelfTestCellValid;
        internal bool goopCellSelfTestDone;
        internal int goopCellSelfTestAttempts;
        internal int goopCellSelfTestFloorAttempts;
        internal int goopCellSelfTestFloor = -1;
        internal uint goopCellSelfTestRetryAt;
        // Epoch window (PREREG fixed口径: extend ClearGoopState rather than a log-diff script).
        internal long goopEpochStartCellPubAdd, goopEpochStartCellPubRemove, goopEpochStartCellPubIgnite,
            goopEpochStartCellPubForceClear;
        internal long goopEpochStartCellNatAdd, goopEpochStartCellNatRemove, goopEpochStartCellNatIgnite,
            goopEpochStartCellNatForceClear;
        internal long goopLastEpochCellPubAdd, goopLastEpochCellPubRemove, goopLastEpochCellPubIgnite,
            goopLastEpochCellPubForceClear;
        internal long goopLastEpochCellNatAdd, goopLastEpochCellNatRemove, goopLastEpochCellNatIgnite,
            goopLastEpochCellNatForceClear;

        // ---- definition table ---------------------------------------------

        internal readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();
        internal readonly List<EtgMultiplayerPlugin.GoopDefinitionKey> goopRegisteredDefinitionKeys = new List<EtgMultiplayerPlugin.GoopDefinitionKey>();
        internal readonly List<EtgMultiplayerPlugin.GoopDefinitionKey> goopReceivedDefinitionKeys = new List<EtgMultiplayerPlugin.GoopDefinitionKey>();
        internal readonly Dictionary<EtgMultiplayerPlugin.GoopDefinitionKey, ushort> goopDefinitionIndex =
            new Dictionary<EtgMultiplayerPlugin.GoopDefinitionKey, ushort>();
        internal readonly Dictionary<string, GoopDefinition> goopDefinitionByName = new Dictionary<string, GoopDefinition>();
        internal CompatCustomGoopRegistry goopCustomRegistry = null;
        internal bool goopDefinitionsDirty;
        internal long goopDefinitionTablesSent, goopDefinitionTablesReceived;

        // ---- capture ----
        internal bool goopClientNativeDecayRemoving;

        // Only unfinished owners fence a cut. A line can own several iterators.
        internal readonly HashSet<EtgMultiplayerPlugin.GoopOp> goopSuspendedHostFloods = new HashSet<EtgMultiplayerPlugin.GoopOp>();
        internal EtgMultiplayerPlugin.GoopOp goopPublishingFlood;

        // A factory can return an iterator that Unity has not advanced yet. Fence
        // its owner immediately, not at the first yield, and keep the generation
        // on the lease itself. A line shares one journal record across all seeds.
        internal readonly EtgMultiplayerPlugin.GoopTransformFlood.Pool goopFloodPool = new EtgMultiplayerPlugin.GoopTransformFlood.Pool();

        internal bool goopPrimitiveChanged, goopTransformChanged, goopPrimitiveBurnRefresh;
        internal readonly List<EtgMultiplayerPlugin.GoopPrimitiveBurnOutcome> goopPrimitiveBurnEvidence =
            new List<EtgMultiplayerPlugin.GoopPrimitiveBurnOutcome>();

        internal EtgMultiplayerPlugin.GoopAddObservation goopAddObservation;
        internal readonly Dictionary<EtgMultiplayerPlugin.GoopCellRefreshKey, float> goopCellRefreshSentAt =
            new Dictionary<EtgMultiplayerPlugin.GoopCellRefreshKey, float>();
        internal readonly Queue<KeyValuePair<EtgMultiplayerPlugin.GoopCellRefreshKey, float>> goopCellRefreshExpiry =
            new Queue<KeyValuePair<EtgMultiplayerPlugin.GoopCellRefreshKey, float>>();

        // ---- live journal and replay ----
        internal readonly List<GoopOpWire> goopOpWireScratch = new List<GoopOpWire>(64);

        internal int goopOpsAreaOutOfRangeLogs;

        // #255: arm the exact native write sites before invoking the original entry.
        // Even a full-duration op needs a scope: its flood can resume many frames later.
        internal bool goopTransformTimerHooksReady;
        internal int goopTransformGeneration;
        internal ulong? goopTransformBaselineCut; // null until publication; zero is a valid cut
        // One clock per oil cell, not per shape. Keep it across local fade/expiry
        // for lost refreshes, without retaining the native cell or its neighbors.
        internal readonly Dictionary<IntVector2, EtgMultiplayerPlugin.GoopTransformTiming.Burn> goopCellBurns =
            new Dictionary<IntVector2, EtgMultiplayerPlugin.GoopTransformTiming.Burn>(EtgMultiplayerPlugin.GoopCellComparer);
        // Installation spans frames. Publish only the accepted baseline's
        // finite oil clocks, including the unlit tail between fade and expiry.
        internal uint goopRestoredBurnId;
        internal readonly Dictionary<IntVector2, EtgMultiplayerPlugin.GoopTransformTiming.Burn> goopRestoredBurns =
            new Dictionary<IntVector2, EtgMultiplayerPlugin.GoopTransformTiming.Burn>(EtgMultiplayerPlugin.GoopCellComparer);
        internal EtgMultiplayerPlugin.GoopTransformTiming goopTransformTiming;
        internal EtgMultiplayerPlugin.GoopTransformFlood goopTransformFlood;
        internal readonly Dictionary<IntVector2, EtgMultiplayerPlugin.GoopTransformWrite.Owners> goopTransformOwners =
            new Dictionary<IntVector2, EtgMultiplayerPlugin.GoopTransformWrite.Owners>(EtgMultiplayerPlugin.GoopCellComparer);

        internal readonly HashSet<ulong> appliedGoopOpIds = new HashSet<ulong>();
        internal readonly Queue<ulong> appliedGoopOpOrder = new Queue<ulong>();
        internal ulong appliedGoopOpPrefix;

        // ---- requests and recovery ----
        // One exact-size cache per simultaneous queue position, separate from
        // live. Broadcast wraps/copies synchronously; never refill a partial queue.
        internal readonly byte[][][] goopResendBuffers = {
            new byte[GoopWire.MaxOpsPerMessage + 1][], new byte[GoopWire.MaxOpsPerMessage + 1][] };
        internal readonly EtgMultiplayerPlugin.GoopHostRequestWork[] goopHostRequests = new EtgMultiplayerPlugin.GoopHostRequestWork[EtgMultiplayerPlugin.GoopHostRequestSlots];
        internal readonly Queue<string> goopPendingLogLines = new Queue<string>();
        internal byte[] goopDefinitionTableBytes;
        internal bool goopDefinitionResendPending;
        internal long goopDefinitionTablesBuilt;
        internal long goopHostRequestQueued, goopHostRequestHandled, goopHostRequestStale, goopHostRequestFloorDrops, goopHostRequestDeferred;
        internal long goopHostHandlerCount, goopHostHandlerTicks, goopHostHandlerMaxTicks;
        internal long goopLogRingDrops;
        internal bool goopCutCollecting;
        internal ulong goopGlobalClearWatermark;
        internal bool goopProactiveCutPending;
        internal float goopProactiveCutAt = -1000f;
        internal int goopProactiveCutFloor;
        internal bool goopReplayJobActive;
        internal EtgMultiplayerPlugin.Peer goopReplayJobPeer;
        internal Guid goopReplayJobIncarnation;
        internal int goopReplayJobSlot;
        internal ushort goopReplayJobFloor;
        internal uint goopReplayJobCut;
        internal readonly List<EtgMultiplayerPlugin.GoopOp> goopReplayJobValid = new List<EtgMultiplayerPlugin.GoopOp>();
        internal int goopReplayJobIndex;
        internal long goopReplayJobs, goopReplayBuilt;
        internal long goopUncoverableReroutes;

        // A client asks for the floor's journal (and, when its cut is older than
        // the journal, the cell baseline) once per floor, after the native load
        // finished and the descriptor is live.
        internal int goopRequestedFloor = -1;

        // 0x49 is already a floor-scoped reliable control row. In the reverse
        // direction the host asks peers to compare their cut with its head.
        // Repeat even when the map is empty or no more ops follow a UDP loss.
        internal float goopWatermarkAt;
        internal uint goopWatermarkThrough;
        internal byte[] goopWatermarkPacket;

        // The next op id this client expects and the ids it knows are still
        // missing or unappliable.  A gap in a received datagram and a refusal the
        // host can answer (its definition table never arrived) both land here, so
        // one bounded repair loop covers both.
        internal ulong goopNextExpectedOpId = 1UL;
        internal ulong goopCutApplied;
        internal readonly List<ulong> goopUnresolvedOpIds = new List<ulong>();
        internal long goopUnresolvedDropped;
        internal bool goopRepairPending;
        internal bool goopBaselineTailPending;
        internal float goopRepairNextAt;
        internal string goopRepairReason = "";
        // #1447：goopRepairGaveUp（:rg）已退役——#253 C4 已移除放弃路径，改由无进展/达上限后升级基线快照（goopRepairEscalations）。
        internal long goopExpiredReplaySettled;
        internal ulong goopGapDetected;
        internal long goopExpiredReplayMarkers;
        internal long goopReplayRequests;
        internal bool goopBaselineRequested;
        // P0-1: the moment the receiver last asked the host for its real cells.  A
        // baseline transfer is a bulk snapshot (tens of thousands of cells on a
        // goop-heavy floor); asking again before the previous answer has had a
        // chance to arrive and drain only makes the host cut a fresh snapshot each
        // time, which is exactly the "baseline id 658 -> 671+, one every 0.1-0.5s"
        // storm.  The first ask is immediate; repeats are rate-limited.
        internal float goopBaselineRequestedAt = -1000f;
        internal long goopBaselineRequestsSuppressed;
        internal uint goopRepairLastCut;
        internal int goopRepairStalls;
        internal long goopBaselineEscalations;

        // D2 (#253): the definition wire table is only asked for when this end has evidence it
        // is missing; the bit is cleared on send and only re-armed by a new need episode (2s
        // debounce), so the host answers at most once per request and :dr <= :drs <= :dmn.
        internal bool goopDefinitionTableNeed;
        internal float goopDefinitionNeedAt = -1000f;
        internal long goopDefinitionNeedEpisodes, goopDefinitionAsks;
        internal long goopDefinitionShapeSeen;
        // D1 (#253): per-id replay ask counts, bounded by GoopUnresolvedCapacity by construction
        // (entries are added with the unresolved id and removed when it is applied or settled).
        internal readonly Dictionary<ulong, byte> goopUnresolvedAsks = new Dictionary<ulong, byte>();
        internal int goopRepairNoProgress;
        internal int goopRepairSnapshotWait;
        internal float goopRepairStallAt = -1f;
        // C11 (momus): the stall diagnostics used to print every repair tick (10250 lines in R1).
        // Only the *edges* are logged now; :stl/:rescal/:s2w keep their counter semantics.
        internal bool goopRepairStallLogged, goopRepairWaitLogged;
        internal long goopRepairStallEvents, goopRepairAskMax, goopRepairAskCapped, goopRepairWaits;
        internal long goopRepairEscalations, goopRepairStallToAskMaxMs, goopRepairBaselineAckWhileBusy;
        internal long goopExpiredDistinctIds;
        internal ulong goopRepairSigLowest, goopRepairSigExpected;
        internal uint goopRepairSigCut;
        internal int goopRepairSigCount;
        // S8 (#253): a floor that ends with holes is reported once on the *next* floor (so the
        // :rgf residual is not counted from a teardown), and a teardown is counted separately.
        internal bool goopRepairResidualPending;
        internal int goopRepairResidualFloor, goopRepairResidualEpoch, goopRepairResidualUnresolved;
        internal uint goopRepairResidualCut;
        internal ulong goopRepairResidualExpected;
        internal uint goopRepairResidualWire;
        internal long goopRepairResidualFloorEnds, goopRepairResidualTeardowns;
    }
}
