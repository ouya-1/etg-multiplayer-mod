using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    // R4-D cell/chunk baseline (plan 7.4).  A receiver whose cut is older than the
    // journal, or that enters a floor with terrain already on it, gets the host's
    // real cells instead of a replay it can no longer follow.
    //
    // Host: read the live managers through the native adapter, group into 16x16
    // native cells (4x4 world units - the transport chunk, not the native mesh
    // CHUNK_SIZE=5), run-length encode, split into bounded parts, and send
    // Begin/Chunk.../End with per-part hashes and one aggregate hash.
    //
    // Receiver: parts are collected per chunk; a chunk is only decoded when all its
    // parts are present and each part hash matches, the aggregate hash is checked
    // against the end marker, and only then are the cells installed - in frames,
    // through the native adapter, with the player still under recovery protection.
    public partial class EtgMultiplayerPlugin
    {
        private const int GoopBaselineChunkCells = GoopWire.ChunkCells;      // 16 cells = 4 world units
        private const int GoopBaselinePartPayload = 800;                     // bytes of RLE per datagram
        private const int GoopBaselineInstallCellsPerFrame = 192;
        private const int GoopBaselineMaxCells = 20000;
        private const float GoopBaselineMaxChunkMilliseconds = 4f;

        private sealed class GoopBaselineChunk
        {
            public int chunkX, chunkY, roomId;
            public uint revision;
            public ushort partCount;
            public int cellCount;                       // raster slots (16x16)
            public byte[][] partBytes;                  // sender side
            public List<GoopCellRecord>[] partCells;    // receiver side
            public bool[] received;
            // R1 (plan §4.3): the receiver's expanded per-part hash, computed once when the
            // part arrives so HandleGoopBaselineEnd only folds cached values.  Local cache,
            // not a wire field.
            public uint[] partHashes;
            public bool decoded;
            public List<GoopCellRecord> cells;
        }

        private uint hostGoopBaselineId;
        private uint clientGoopBaselineId;
        private uint clientGoopBaselineNewestId;
        private ulong clientGoopBaselineOpCut, clientGoopBaselineDefinitionHash;
        private uint clientGoopBaselineDecodedCells;
        private uint clientGoopBaselineReceivedCells;
        private uint clientGoopBaselineHash;
        private int clientGoopBaselineChunks;
        private int clientGoopBaselineFloor;
        private float clientGoopBaselineAt;
        // E6：最近一次**成功接收分片**的时刻 —— 看门狗用它区分"传输在进行"与"真的停滞"，
        // 否则一个耗时超过 TTL 的健康大传输会被误判为停滞并触发快照重拉（P0-1 的churn）。
        private float goopBaselineProgressAt;
        private readonly Dictionary<long, GoopBaselineChunk> clientGoopBaselineParts =
            new Dictionary<long, GoopBaselineChunk>();
        // Bounded history of the blocks this receiver already verified, so a repeated answer is
        // ignored instead of re-queueing its cells (see HandleGoopBaselineBegin).
        private readonly List<uint> clientGoopBaselineVerifiedIds = new List<uint>();
        private long goopBaselineRepeatsIgnored;

        // P4 (plan 10.3): one transfer per peer over one shared, immutable snapshot.  Each transfer
        // keeps its own cursor, so a slow peer stalls only its own stream.  This replaced a single
        // broadcast outbox whose drain could not tell "sent" from "would-block" from "no peer at all".
        private BaselineTransferTracker baselineTransfers;
        private int goopBaselineNextStream;
        private long goopBaselineOutboxDropped;
        // R6-P03: frames in which the bulk reservation refused a datagram; the transfer keeps it, so
        // this is deferral evidence, not loss.
        private long goopBaselineOutboxDeferred;
        // R6-P11: the transfers' own byte ledger (the window's consumer side) and the
        // refusals the declared transfer ran into.
        private long goopBaselineOutboxBytes;
        private long goopBaselineOutboxPeak;
        private long goopBaselineOutboxDrains;
        private long goopBaselineWindowRefused;
        // P4 (plan 10.3): a cut may open for some peers and be refused for others (per-peer byte
        // cap, per-peer not-yet-installed credit, or the global 4MiB window).  A refused peer is a
        // bounded retry - its want bit stays set - so these are deferral evidence, not loss.
        private long goopBaselineTransfersRefused;
        private long goopBaselineTransfersSuspended;
        // Receipts (MsgGoopBaselineApplied) that retired a peer's transfer, and snapshots refused
        // because the receiver's floor moved out from under them (plan 10.4 floor barrier).
        private long goopBaselineRetiredReports;
        private long goopBaselineFloorBarrier;

        // Install queue: verified cells waiting for their frame slice.
        private readonly List<KeyValuePair<IntVector2, GoopNativeCell>> goopBaselineInstall =
            new List<KeyValuePair<IntVector2, GoopNativeCell>>();
        private readonly List<int> goopBaselineInstallManager = new List<int>();
        // The queue is consumed through a head index, never through `RemoveAt(0)`.  `GoopNativeCell`
        // is a wide struct, so removing the first element of a queued block memmoves the whole list:
        // with the queue at 68,964 cells (run `20260920-235241-355`) a single dequeue moves ~8 MB, the
        // drain's own 4 ms/16 ms budgets are consumed by the moves instead of by installing, and the
        // client's p95 went to 76-79 ms on the very frames the queue was being drained (the same build
        // passed at p99 <= 38.6 ms in a run that ended with 0-3.9k queued).  A head index makes one
        // dequeue O(1) and the compaction amortised (one O(n) pass per `head` cells, not per cell).
        private int goopBaselineInstallHead;
        // Arrival order is preserved, so each queued cell can remember which snapshot produced it.
        // A newer snapshot is authoritative for the whole floor, which is what makes the superseded
        // ones cancellable (see DropSupersededGoopInstall).
        private readonly List<uint> goopBaselineInstallBaseline = new List<uint>();
        private long goopBaselineInstallPeak;
        private long goopBaselineInstallSuperseded;
        private long goopBaselineInstallDrainPeak;
        private long goopBaselineSupersededLogged;

        // A repeat request inside this window is answered with the *same* datagrams:
        // a fresh snapshot would invalidate the parts the receiver already collected
        // (measured: four snapshots in a few seconds, and since goop decays the last
        // one carried a single cell while the receiver's expectation was 387).
        private const float GoopBaselineReserveSeconds = 30f;
        private readonly List<byte[]> goopBaselineLastDatagrams = new List<byte[]>();
        private uint goopBaselineLastId;
        private float goopBaselineLastAt = -1000f;
        // Throttle snapshot generation globally; opening the existing snapshot for another
        // peer does not move this timestamp.
        private float goopBaselineServedAt = -1000f;
        private const float GoopBaselineServedWindowSeconds = 2f;
        private int goopBaselineLastFloor;
        // The host's goop datagram counter when the cached snapshot was taken.  The cache may only
        // answer a re-request while the terrain has not moved on: a stale snapshot leaves the
        // receiver permanently short of the cells laid after it, so it asks again, receives the same
        // stale bytes and repeats - measured as 24 identical "Goop baseline 1 verified: 29 chunks,
        // 3783 cells" installs on one peer while the host already held 3876 cells.
        private uint goopBaselineLastSequence;
        private long goopBaselineReserves;

        private long goopBaselinesSent, goopBaselineRequestServed, goopBaselineCellsSent;
        private long goopBaselineChunksSent, goopBaselinePartsSent, goopBaselinePartsReceived;
        private long goopBaselineChunksReceived, goopBaselineAggregateRejects, goopBaselineInstalls;
        // R6-P12: baselines refused because chunks were missing entirely (the receiver
        // held fewer chunks than the Begin announced), not just parts of a known chunk.
        private long goopBaselineMissingChunks;
        private long goopChunkHandlerSeen;
        // R6-P12 install landing: cells read back from the manager the batch wrote to,
        // the batches that came back empty, and one sample datum naming the manager.
        private long goopBaselineVerifyCells;
        private long goopBaselineVerifyEmptyBatches;
        private string goopBaselineVerifySample = string.Empty;
        // R6-P12 keep-set/residency: the cells the whole install declares (so a slice's
        // sweep can tell "another slice will write this" from "this is stale"), and the
        // native residency read back once the queue drained - the number an independent
        // enumeration of the room's managers has to agree with.
        private long goopBaselineKeepCells;
        private long goopBaselineFinalCells;
        private long goopBaselineFinalEmpty;
        private string goopBaselineFinalSample = string.Empty;
        // The install's whole-snapshot cell set per manager, computed once per baseline
        // id and reused by every slice of every tick.
        private Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>> goopBaselineKeep;
        private uint goopBaselineKeepForId;
        private long goopChunkPartCountMismatch;
        private long goopChunkPartIndexReject;
        private long goopChunkDuplicateParts;
        private string goopChunkGuardSample = string.Empty;
        private long goopBaselineInstalledCells, goopBaselineApplied, goopBaselineAppliedReports;
        // R6-P03: reports that matched a baseline this host sent (full install)
        // versus reports that could not be a full install of a known baseline.
        private long goopBaselineVerifiedReports, goopBaselineHalfReadyRejects;
        private long goopBaselineStaleDrops, goopBaselineShapeRejects, goopBaselineTooManyCells;
        // P0-1: begins refused because a previous baseline's cells were still draining.  A
        // non-zero value is not an error: it means the backpressure kept the install queue
        // from growing faster than the per-frame budget can empty it.
        private long goopBaselineBackpressureRejects;
        private float goopBaselinePeakChunkMs, goopBaselineLastChunkMs;

        // S3-01/S3-04: the receive state machine and the install ledger.  A live snapshot is
        // either still assembling (waiting for parts, or for the end marker that carries the
        // aggregate) or installing the cells it claimed.  The ledger records what this
        // snapshot promised, how many cells the queue handed to the native adapter and how
        // many the adapter confirmed writing, so the Applied report can only be sent once the
        // whole snapshot is accounted for.  `clientGoopBaselineInstallId` is what keeps a
        // newer snapshot's cells from being credited to an older install, and the phase is
        // what the watchdog reports (a zero-entry dictionary is not "nothing to do").
        private const byte GoopBaselinePhaseIdle = 0;
        private const byte GoopBaselinePhaseAwaitingParts = 1;
        private const byte GoopBaselinePhaseAwaitingEnd = 2;
        private const byte GoopBaselinePhaseInstalling = 3;
        private byte clientGoopBaselinePhase;
        private uint clientGoopBaselineInstallId;
        private long clientGoopBaselineInstallExpected;
        private long clientGoopBaselineInstallSeen;
        private long clientGoopBaselineInstallWritten;
        private long clientGoopBaselineInstallDropped;
        // S3-01: the claim's installable position set (the queue's own set for this
        // snapshot) and how many of those positions the native map actually holds when the
        // queue drained.  This pair - not the write counter and not the queue depth - is what
        // the Applied gate compares.
        private long clientGoopBaselineInstallWanted;
        private long clientGoopBaselineInstallCovered;
        private long goopBaselineInstallTimeouts;
        private long goopBaselineInstallStallLogged;
        // S3-01: the "this claim has already said why it is not reporting" flag for the drop
        // path, separate from the gate's own so both events are logged exactly once per claim.
        private long goopBaselineInstallDropLogged;

        // ---- R1 install framing (plan v3 §4.1-§4.6; sisyphus 2026-10-21 approved counters here) ----
        // Every stage below runs inside TickGoopBaselineInstall and stops at a unit boundary once
        // the soft budget is reached; the hard budget is a second, non-negotiable stop.  The old
        // 192*4 cells / 4ms*4 limits are gone: GoopBaselineInstallCellsPerFrame stays only as the
        // backpressure window constant (192*8 cells in HandleGoopBaselineBegin).
        private const float GoopBaselineInstallSoftBudgetMs = 3.0f;
        private const float GoopBaselineInstallHardBudgetMs = 4.5f;
        private const int GoopBaselineCommitCellsPerStep = 1024;
        private const int GoopBaselineInstallBatchCells = 16;
        // R4 (V3): per-cell accepted-removed samples logged per claim (bounded; the gate only
        // needs the count, the log exists so N2 can attribute the removals).
        private const int GoopBaselineRemovalSampleLogs = 8;
        private const int GoopBaselineManifestSweepManagersPerStep = 1;
        // H1 (#252b, plan 3.1): one Commit step hands the frame back once this much of the tick
        // budget is used (64-cell granularity), so a 1024-cell cold unit cannot overshoot the
        // frame budget on its own.  The tick loop honours goopBaselineInstallYield before the
        // hard/soft checks, so a yielded unit is not counted as a budget overshoot.
        private const float GoopBaselineCommitUnitBudgetMs = 1.5f;
        private const int GoopBaselineCommitBudgetCheckCells = 64;
        // H2 (#252b, plan 3.2): the manifest sweep removes a non-snapshot manager's cells through
        // the same sliceable collect/remove API as the R2 claim sweep, at these caps.
        private const int GoopBaselineManifestSweepRemovesPerStep = 128;
        private const int GoopBaselineManifestSweepKeysPerStep = 512;
        private const int GoopBaselineCoverageReadsPerStep = 1024;
        private const float GoopBaselineExpiryMarginSeconds = 0.2f;
        // N1 calibration knob for the K3(V4) upper bound: the smallest number of cells a tick is
        // expected to drain, used only by the analyzer bound and the offline budget test.
        private const int GoopBaselineInstallMinCellsPerTick = 128;
        private const int GoopBaselineInstallSamples = 4096;
        private const int GoopBaselineInstallSampleLogs = 32;
        private const float GoopBaselineInstallBucketMs = 0.25f;
        private const int GoopBaselineInstallBuckets = 128;

        private const byte GoopBaselinePhaseCommitting = 4;
        private const byte GoopBaselineStageIdle = 0;
        private const byte GoopBaselineStageCommit = 1;
        private const byte GoopBaselineStageManifestSweep = 2;
        private const byte GoopBaselineStageDrain = 3;
        private const byte GoopBaselineStageCover = 4;
        private const byte GoopBaselineStageReport = 5;
        private byte goopBaselineInstallStage;
        // Commit (End -> install) cursors.  The sorted chunk list is walked one cached part at a
        // time so a 7000-cell conversion is spread over frames instead of running in the receive
        // handler (plan §4.3).
        private List<GoopBaselineChunk> goopBaselineCommitChunks;
        private int goopBaselineCommitChunkIndex;
        private int goopBaselineCommitPartIndex;
        private int goopBaselineCommitCellIndex;
        private int goopBaselineCommitRasterIndex;
        private uint goopBaselineCommitAggregate;
        private int goopBaselineCommitDecodedCells;
        private long goopBaselineCommitClaimed;
        private long goopBaselineCommitConverted;
        private long goopBaselineCommitDropped;
        // The claim: manager -> position -> expireAt.  A cell is stored with its wire lifespan
        // when the conversion enqueues it and is rewritten to writeAt+lifespan once its write
        // batch returns (plan §4.5 B4); float.MaxValue is the eternal marker and never expires.
        private Dictionary<DeadlyDeadlyGoopManager, Dictionary<IntVector2, float>> goopBaselineClaim;
        private uint goopBaselineClaimId;
        private long goopBaselineClaimWanted;
        private long goopBaselineClaimCovered;
        private long goopBaselineClaimAcceptedExpired;
        // R4 (V3): cells the claim expected but the native map never kept and whose lifespan has
        // not expired (a live op / native add refusal, i.e. dynamic removal).  The gate accepts
        // up to RemovedCap(wanted) of them; more is still a refusal (removal-cap-exceeded).
        private long goopBaselineClaimAcceptedRemoved;
        private long goopBaselineClaimRemovalsLogged;
        private bool goopBaselineClaimRemovalCapExceeded;
        // R5: the first install of a process pays the JIT cost of Commit conversion and the
        // adapter restore path in a normal gameplay frame (N2: claim1 frame 6997, 6.11 ms with
        // batches=0).  Warm those paths once in the earliest loading/pending-start window.
        // The conversions need no manager and only run once; the empty restore batch needs a
        // manager and is retried on each loading/pending frame until one is available.
        private bool goopBaselineWarmupConversionsDone;
        private bool goopBaselineWarmupAttempted;
        private bool goopBaselineWarmupDone;
        private long goopBaselineClaimUnexplained;
        private long goopBaselineClaimTicks;
        private float goopBaselineClaimFirstWriteAt;
        private float goopBaselineClaimLastWriteAt;
        private bool goopBaselineClaimRefused;
        private bool goopBaselineClaimManagerMissing;
        private long goopBaselineClaimHolesLogged;
        private string goopBaselineClaimHoleSample = string.Empty;
        // #267: goop cells whose tile resolves to no room (outside the stamped floor grid, in the
        // generator's null band, or nulled later by PostGenerationCleanup).  They keep roomId 0 and
        // are still cut; the first one per cut is logged and the running total stays visible in the
        // ":gb" line as ":rrf".
        private long goopBaselineRoomFallbacks;
        private uint goopBaselineRoomFallbackLoggedCut = uint.MaxValue;
        // Definition/manager resolution cache for one claim.  GoopDefinitionByIndex itself
        // fingerprints the definition on every call, so the conversion must resolve each
        // definitionIndex once (A3), not once per cell.
        private GoopDefinition[] goopBaselineClaimDefinitions;
        private bool[] goopBaselineClaimDefinitionValid;
        private DeadlyDeadlyGoopManager[] goopBaselineClaimManagers;
        private long goopBaselineClaimDefinitionTables;
        // Manifest sweep: every registered definition's manager that receives no cell from this
        // snapshot is cleared whole, one manager per unit (replaces the unpaced first-tick sweep).
        private int goopBaselineManifestSweepIndex;
        // H2 (#252b): per-manager slice state for the budgeted manifest sweep.  The key list is
        // taken once per manager (read-only collect) and consumed remove-by-remove.
        private DeadlyDeadlyGoopManager goopBaselineManifestSweepManager;
        private List<IntVector2> goopBaselineManifestSweepKeys;
        private int goopBaselineManifestSweepKeyIndex;
        // H2 diag: per-claim manifest-sweep work (:msk keys scanned / :msr cells removed).
        private long goopBaselineManifestSweepKeysScanned;
        private long goopBaselineManifestSweepRemoved;
        private long goopBaselineManifestSweepFailures;
        // H1 (#252b): the tick's start clock and the "unit handed the frame back" flag.
        private float goopBaselineInstallTickStarted;
        private bool goopBaselineInstallYield;
        // Coverage cursors (one map handle per manager, then presence checks).
        private List<DeadlyDeadlyGoopManager> goopBaselineCoverManagers;
        private int goopBaselineCoverManagerIndex;
        private List<IntVector2> goopBaselineCoverCells;
        private int goopBaselineCoverCellIndex;
        private long goopBaselineCoverReads;
        private long goopBaselineTickBatches;
        private int goopBaselineTickDrainCells;
        // Install-frame samples (fixed arrays, no per-tick allocation).  A12/B3: the GC delta is
        // recorded next to every section ms so the analyzer can separate install cost from
        // GC/stall frames.
        private readonly float[] goopInstallSampleMs = new float[GoopBaselineInstallSamples];
        private readonly int[] goopInstallSampleFrame = new int[GoopBaselineInstallSamples];
        private readonly int[] goopInstallSampleBatches = new int[GoopBaselineInstallSamples];
        private readonly int[] goopInstallSampleCells = new int[GoopBaselineInstallSamples];
        private readonly int[] goopInstallSampleExtras = new int[GoopBaselineInstallSamples];
        private readonly byte[] goopInstallSampleGc = new byte[GoopBaselineInstallSamples];
        private readonly float[] goopInstallSampleSort = new float[GoopBaselineInstallSamples];
        private readonly int[] goopInstallClaimBuckets = new int[GoopBaselineInstallBuckets];
        private readonly int[] goopInstallRunBuckets = new int[GoopBaselineInstallBuckets];
        private int goopInstallSampleCount;
        private long goopInstallGcFrames;
        private long goopInstallBudgetOvershoots;
        private long goopBaselineInstallTicksTotal;
        private long goopBaselineClaimMaxTicks;
        private long goopBaselineAcceptedExpiredTotal;
        private long goopBaselineAcceptedRemovedTotal;
        private float goopBaselineExpiryWindowMax;
        // F1 (minilead R1-fix): the Applied line reports this claim's own peak install frame,
        // not the run's cumulative peak (:ms keeps the cumulative semantics).
        private float goopBaselineClaimPeakMs;
        private long goopBaselineCutFresh;
        private float goopBaselineCutPeakMs;

        // R2 (plan §3.2): the budgeted Sweep stage replaces the adapter's per-batch
        // authoritative extras scan.  One manager's keys are collected once (bounded map read),
        // then the cells the claim does not hold are removed at 128/step; the terminal map
        // equals the legacy union-of-batches sweep (A4).
        private const byte GoopBaselineStageSweep = 6;
        private const int GoopBaselineSweepKeysPerStep = 512;
        private const int GoopBaselineSweepRemovesPerStep = 128;
        private List<DeadlyDeadlyGoopManager> goopBaselineSweepManagers;
        private int goopBaselineSweepManagerIndex;
        private DeadlyDeadlyGoopManager goopBaselineSweepCurrent;
        private List<IntVector2> goopBaselineSweepKeyList;
        private int goopBaselineSweepKeyIndex;
        private long goopBaselineSweepKeys;
        private long goopBaselineSweepRemoves;
        private long goopBaselineSweepMapPeak;

        // R3 (plan §4.4): in-handler cut-path caches.  The manager list is discovered once per
        // floor / AllGoops.Count; the raster and encoded-part bookkeeping are reused across
        // chunks, so a cut no longer allocates a full 16x16-layer array per chunk or decodes
        // every part back before hashing it.
        private List<DeadlyDeadlyGoopManager> goopBaselineCutManagers;
        private int goopBaselineCutManagerFloor = -1;
        private int goopBaselineCutManagerAllGoops = -1;
        private readonly List<IntVector2> goopBaselineCutKeys = new List<IntVector2>();
        private static readonly List<GoopCellRecord> goopBaselineRasterScratch = new List<GoopCellRecord>();
        private static readonly List<ushort> goopBaselineRasterDefinitions = new List<ushort>();
        private static readonly List<int> goopBaselinePartCellCounts = new List<int>();

        // R1 (plan §6.2): pure budget/expiry/integrity math, extracted verbatim by
        // tests/test_goop_baseline_budget.ps1.  No Unity or product types are referenced here so
        // the offline test compiles the same source without the game.
        private static class GoopBaselineBudgetMath
        {
            internal static bool SoftBudgetReached(float elapsedMs, float softMs)
            {
                return elapsedMs >= softMs;
            }

            internal static bool HardBudgetReached(float elapsedMs, float hardMs)
            {
                return elapsedMs > hardMs;
            }

            internal static int BatchCells(int remainingCells, int batchCells)
            {
                return remainingCells < batchCells ? remainingCells : batchCells;
            }

            internal static bool Expired(float now, float expireAt, float marginSeconds)
            {
                return expireAt != float.MaxValue && now >= expireAt + marginSeconds;
            }

            internal static long RemovedCap(long wanted)
            {
                long percent = wanted * 2 / 100;
                return percent > 8 ? percent : 8;
            }

            internal static bool CoverageComplete(long covered, long acceptedExpired,
                long acceptedRemoved, long wanted)
            {
                return covered + acceptedExpired + acceptedRemoved == wanted;
            }

            internal static bool ClaimInstalled(bool sameId, long dropped, long seen, long expected,
                long covered, long acceptedExpired, long acceptedRemoved, long wanted,
                bool managerMissing)
            {
                // R4 (V3): a short write is explained by acceptedRemoved (dynamic/native removal)
                // up to the cap; dropped cells, a different id, a missing manager or more
                // removals than the cap still refuse the whole block.
                return sameId && dropped == 0 && seen >= expected && !managerMissing
                    && acceptedRemoved <= RemovedCap(wanted)
                    && CoverageComplete(covered, acceptedExpired, acceptedRemoved, wanted);
            }

            internal static long MinTicksUpperBound(long cells, int minCellsPerTick)
            {
                if (cells <= 0 || minCellsPerTick <= 0) return 3;
                return (cells + minCellsPerTick - 1) / minCellsPerTick + 3;
            }

            // A1 (#252b, plan 3.2): one manifest-sweep step ends as soon as either cap is hit.
            // Pure predicate so the offline gate can mutation-test the boundary; the only caller
            // is GoopBaselineManifestSweepStep (commit C), so this helper changes no behaviour.
            internal static bool SweepStepFull(int removedThisStep, int removesPerStep,
                int examinedThisStep, int keysPerStep)
            {
                return removedThisStep >= removesPerStep || examinedThisStep >= keysPerStep;
            }
        }

        // The end marker's id is read through the wire's own field layout instead of
        // re-deriving offsets here.
        private static uint ReadGoopBaselineId(byte[] packet)
        {
            return packet != null && packet.Length >= 10
                ? BitConverter.ToUInt32(packet, 6) : 0u;
        }

        // A collision-free packing, not a folded hash: the first version XOR-ed the
        // coordinates together and different chunks of the same room landed on one key,
        // so a baseline merged 9 chunks into 1 and the raster kept a single cell
        // (measured in the T06 baseline check).  The receiver builds the same key from
        // the chunk header, so both sides agree by construction.
        private const int GoopBaselineChunkKeyBias = 1 << 20;
        private const long GoopBaselineChunkKeyMask = (1L << 21) - 1L;

        private static long GoopBaselineChunkKey(int roomId, int chunkX, int chunkY)
        {
            long packed = ((long)(uint)roomId & 0x3FFFFFL) << 42;
            packed |= ((long)(chunkX + GoopBaselineChunkKeyBias) & GoopBaselineChunkKeyMask) << 21;
            packed |= (long)(chunkY + GoopBaselineChunkKeyBias) & GoopBaselineChunkKeyMask;
            return packed;
        }

        // ---- host: snapshot and send ----

        private void SendGoopBaseline(Peer peer)
        {
            SendGoopBaseline(peer, false);
        }

        // freshSnapshot: an answer to a receiver whose cut is below the journal.  The cache may not
        // be reused there even when nothing changed since it was built: that receiver is short of
        // cells *now*, so only a snapshot taken now can be the answer.  Serving the cache left one
        // peer verifying the same 15k-cell block 24 times while the host held more cells than it.
        private void SendGoopBaseline(Peer peer, bool freshSnapshot)
        {
            if (!hosting) return;
            BaselineTransfers().Expire((System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency));
            if (!CanOpenBaselineTransfers(peer))
            {
                goopFreshBaselineThrottled++;
                return;
            }
            // E6 实验记录（2026-09-19）：曾在此处"每次发送基线前同步补发一次定义表"，想让 Begin 之前
            // 表一定就绪。实测（弱网 80/20/3，`r1-20260920-020019-995`）**计数逐字不变**
            // （`baseline-check … parts=14 chunks=0 installs=0`，`gp` 行同前）⇒ 该假设不成立
            // （UDP 抖动下"先发"不保证"先到"），已在 F.11 记录；为不给 P0-1 的风暴场景增加流量，已回退。
            float now = Time.unscaledTime;
            if (!freshSnapshot && goopBaselineLastDatagrams.Count > 0 && goopBaselineLastFloor == GoopTransferFloor
                && now - goopBaselineLastAt <= GoopBaselineReserveSeconds
                && goopBaselineLastSequence == goopSequence)
            {
                // P4 (plan 10.3): the reserve path no longer re-queues into a broadcast outbox - it
                // opens one transfer per target peer over the same cached datagrams (no copy: the
                // cache is immutable while its window is open).  A peer whose previous transfer is
                // still unconfirmed is refused by the credit rule and asks again later; its want bit
                // was never cleared, so the retry is bounded, not a lost baseline.
                if (OpenBaselineTransfers(peer, goopBaselineLastId, goopBaselineLastFloor,
                        goopBaselineLastDatagrams) == 0)
                {
                    goopBaselineWindowRefused++;
                    LogBoth("Goop baseline reserve " + goopBaselineLastId + " not opened for any peer: "
                        + workGovernor.BulkPendingBytes + " bytes pending over the bulk window (cap="
                        + FrameWorkGovernor.BulkWindowBytes + ")");
                    return;
                }
                goopBaselineReserves++;
                return;
            }
            // Throttle expensive fresh cuts, not another peer opening the cached cut.
            if (now - goopBaselineServedAt < GoopBaselineServedWindowSeconds)
            {
                goopFreshBaselineThrottled++;
                return;
            }
            goopBaselineServedAt = now;
            float started = Time.realtimeSinceStartup;
            hostGoopBaselineId++;
            uint baselineId = hostGoopBaselineId;
            // A cut supersedes what is still queued: the receiver drops its parts and adopts the new
            // id the moment the new Begin arrives, so an older baseline's datagrams can only be
            // rejected as stale while they spend the reserved bulk share and delay the transfer that
            // *is* the answer.  Measured on the boss floor (run 20260920-232828-615): 17 cuts in one
            // fight, 571 parts rejected at every client, and the loss stayed invisible because the
            // receiver's id check ran inside the shape validator instead of the stale counter.
            // P4 (plan 10.3): the purge now lives inside BaselineTransferTracker.TryOpen, which
            // releases the superseded transfer's remaining bytes (per-peer ledger *and* bulk window)
            // before the new transfer declares its own - otherwise the bytes still holding the
            // window would be exactly the dead ones.  A peer whose previous transfer is merely
            // unconfirmed is refused instead, and keeps it until its receipt or the retire window.
            List<DeadlyDeadlyGoopManager> managers = GoopBaselineCutManagerList();

            // One spatial chunk may contain several definition layers at the same position.
            Dictionary<long, GoopBaselineChunk> chunks = new Dictionary<long, GoopBaselineChunk>();
            Dictionary<long, List<GoopCellRecord>> chunkCells = new Dictionary<long, List<GoopCellRecord>>();
            Dictionary<long, List<IntVector2>> chunkPositions = new Dictionary<long, List<IntVector2>>();
            Dictionary<long, DeadlyDeadlyGoopManager> chunkManager = new Dictionary<long, DeadlyDeadlyGoopManager>();
            int totalCells = 0;
            for (int m = 0; m < managers.Count; m++)
            {
                DeadlyDeadlyGoopManager manager = managers[m];
                // R3: index/fingerprint is resolved once per manager by GoopDefinitionIndexFor,
                // the native map is taken once per manager, and the cut no longer refetches it
                // per cell (the light read takes the held map).
                ushort definitionIndex = GoopDefinitionIndexFor(manager.goopDefinition);
                System.Collections.IDictionary map = GoopNativeCellMap(manager);
                if (map == null) continue;
                List<IntVector2> keys = goopBaselineCutKeys;
                keys.Clear();
                foreach (object key in map.Keys) keys.Add((IntVector2)key);
                for (int k = 0; k < keys.Count; k++)
                {
                    IntVector2 cell = keys[k];
                    GoopNativeLightCell record;
                    if (!GoopNativeTryReadLight(map, cell, out record)) continue;
                    int roomId = GoopBaselineRoomId(cell);
                    int chunkX = cell.x >> 4, chunkY = cell.y >> 4;
                    long key2 = GoopBaselineChunkKey(roomId, chunkX, chunkY);
                    List<GoopCellRecord> cells;
                    if (!chunkCells.TryGetValue(key2, out cells))
                    {
                        cells = new List<GoopCellRecord>();
                        chunkCells[key2] = cells;
                        chunkPositions[key2] = new List<IntVector2>();
                        GoopBaselineChunk chunk = new GoopBaselineChunk();
                        chunk.roomId = roomId;
                        chunk.chunkX = chunkX;
                        chunk.chunkY = chunkY;
                        chunks[key2] = chunk;
                        chunkManager[key2] = manager;
                    }
                    cells.Add(GoopNativeLightToWire(record, definitionIndex));
                    chunkPositions[key2].Add(cell);
                    totalCells++;
                    if (totalCells > GoopBaselineMaxCells)
                    {
                        goopBaselineTooManyCells++;
                        LogBoth("Goop baseline refused: more than " + GoopBaselineMaxCells + " cells");
                        return;
                    }
                }
            }
            // Deterministic chunk order, then deterministic cell order inside a
            // chunk, so every role's aggregate hash is comparable.
            List<long> order = new List<long>(chunks.Keys);
            order.Sort(delegate(long a, long b)
            {
                GoopBaselineChunk ca = chunks[a], cb = chunks[b];
                int compare = cb.roomId.CompareTo(ca.roomId);
                if (compare != 0) return compare;
                compare = ca.chunkX.CompareTo(cb.chunkX);
                if (compare != 0) return compare;
                return ca.chunkY.CompareTo(cb.chunkY);
            });

            List<GoopChunkHash> hashes = new List<GoopChunkHash>();
            List<byte[]> chunkDatagrams = new List<byte[]>();
            int totalEncoded = 0;
            int totalDecoded = 0;
            List<GoopCellRecord> partCells = new List<GoopCellRecord>();
            for (int c = 0; c < order.Count; c++)
            {
                GoopBaselineChunk chunk = chunks[order[c]];
                List<GoopCellRecord> cells = chunkCells[order[c]];
                List<IntVector2> positions = chunkPositions[order[c]];
                SortCells(cells, positions);
                int occupied;
                List<GoopCellRecord> raster = BuildChunkRaster(chunk, cells, positions, out occupied);
                int encodedBytes;
                List<byte[]> parts = EncodeCellParts(raster, out encodedBytes);
                totalEncoded += encodedBytes;
                // R3 (plan §4.4 ④): the encode pass recorded each part's raster cell span; the
                // hash and the datagram count now read that slice instead of decoding the
                // payload back through CellsOfPart.
                int partOffset = 0;
                totalDecoded += raster.Count;
                if (totalDecoded > GoopWire.MaxDecodedCellsPerChunk * 64)
                {
                    goopBaselineTooManyCells++;
                    return;
                }
                chunk.partCount = (ushort)parts.Count;
                chunk.partBytes = parts.ToArray();
                chunk.received = new bool[parts.Count];
                chunk.cellCount = raster.Count;
                GoopChunkHash hash = new GoopChunkHash();
                hash.chunkX = chunk.chunkX;
                hash.chunkY = chunk.chunkY;
                hash.revision = 0;
                for (int p = 0; p < parts.Count; p++)
                {
                    hash.partIndex = (ushort)p;
                    hash.partCount = (ushort)parts.Count;
                    int partCount = goopBaselinePartCellCounts[p];
                    if (partCount < 0 || partOffset + partCount > raster.Count)
                        partCount = raster.Count - partOffset;
                    if (partCount < 0) partCount = 0;
                    partCells.Clear();
                    for (int i = 0; i < partCount; i++) partCells.Add(raster[partOffset + i]);
                    partOffset += partCount;
                    hash.payloadHash = GoopWire.HashCells(partCells);
                    hashes.Add(hash);
                    // R6-P12: each part datagram declares ITS OWN decoded cell count.
                    // Writing the whole chunk's raster size here made every part of a
                    // multi-part chunk fail the receiver's count check
                    // (cells.Count != chunk.cellCount) and be dropped silently at the
                    // completeness gate: measured on T06, a 480-part transfer reached
                    // the dispatcher only for its 160 single-part datagrams, every
                    // multi-part one was refused, so the baseline could never
                    // assemble and install.
                    chunkDatagrams.Add(GoopWire.BuildChunk(baselineId, (ushort)p, (ushort)parts.Count,
                        chunk.chunkX, chunk.chunkY, 0u, chunk.roomId, partCells.Count, parts[p], ProtocolRevision));
                }
                chunk.partBytes = null;   // the datagrams own the bytes now
            }
            uint aggregate = GoopWire.AggregateChunkHash(hashes);
            // Order matters on an unreliable channel: a chunk whose baseline id the
            // receiver has not been told yet is dropped as stale (measured in the T06
            // baseline check: chunks arrived first and were refused 177 times, then the
            // aggregate could not match).  Begin, then the chunks, then End.
            byte[] beginDatagram = GoopWire.BuildBaselineBegin(baselineId, goopHostTick, order.Count,
                GoopDefinitionTableFingerprint(), totalDecoded, ProtocolRevision, nextGoopOpId - 1UL);
            byte[] endDatagram = GoopWire.BuildBaselineEnd(baselineId, aggregate, ProtocolRevision);
            long transferBytes = beginDatagram.Length + endDatagram.Length;
            for (int i = 0; i < chunkDatagrams.Count; i++) transferBytes += chunkDatagrams[i].Length;
            if (transferBytes > FrameWorkGovernor.MaxBulkTransferBytes)
            {
                goopBaselineWindowRefused++;
                LogBoth("Goop baseline exceeds the snapshot storage cap: " + transferBytes);
                return;
            }
            // Keep the exact datagrams for the reserve window, and mark the world as
            // one that must not be re-snapshotted while a receiver is mid-install.
            // These are the shared immutable fragments every peer's transfer reads from: the cut
            // happens once, the cursors are what is per peer.
            List<byte[]> snapshot = new List<byte[]>(chunkDatagrams.Count + 2);
            snapshot.Add(beginDatagram);
            for (int i = 0; i < chunkDatagrams.Count; i++) snapshot.Add(chunkDatagrams[i]);
            snapshot.Add(endDatagram);
            goopBaselineLastDatagrams.Clear();
            goopBaselineLastDatagrams.AddRange(snapshot);
            goopBaselineLastId = baselineId;
            goopBaselineLastFloor = GoopTransferFloor;
            goopBaselineLastAt = now;
            goopBaselineLastSequence = goopSequence;
            RememberSentBaselineAggregate(baselineId, aggregate);
            // Snapshot storage, receive credit and bounded pending-submit windows are
            // admitted separately. A refused peer retains its want bit and may retry.
            int openedPeers = OpenBaselineTransfers(peer, baselineId, GoopTransferFloor, snapshot);
            if (openedPeers == 0)
            {
                goopBaselineWindowRefused++;
                LogBoth("Goop baseline " + baselineId + " not opened for any peer: " + transferBytes
                    + " bytes over the bulk window (pending=" + workGovernor.BulkPendingBytes
                    + " cap=" + FrameWorkGovernor.BulkWindowBytes + ")");
                return;
            }
            goopBaselineServedAt = now;
            goopBaselinesSent++;
            goopBaselineRequestServed++;
            goopBaselineCellsSent += totalCells;
            goopBaselineChunksSent += order.Count;
            // R1 (plan B2): the cut's own synchronous cost is recorded here (fresh cuts only);
            // the "X ms to snapshot" line keeps its exact old text and value u2014 the counter is
            // the comparable sample the analyzer reads.
            float cutMs = (Time.realtimeSinceStartup - started) * 1000f;
            goopBaselineCutFresh++;
            if (cutMs > goopBaselineCutPeakMs) goopBaselineCutPeakMs = cutMs;
            LogBoth("Goop baseline " + baselineId + " open for " + openedPeers + " peer(s): " + totalCells
                + " cells in " + order.Count + " chunks, " + totalEncoded + " encoded bytes, aggregate="
                + aggregate.ToString("X8") + ", " + cutMs
                + "ms to snapshot");
        }

        private static System.Collections.IDictionary GoopNativeCellMap(DeadlyDeadlyGoopManager manager)
        {
            if (goopLens == null || !goopLens.supported) return null;
            return goopLens.cells.GetValue(manager) as System.Collections.IDictionary;
        }

        // R3 (plan §4.4 ①): a cache hit does zero scene enumeration; a floor change or a change
        // in the native goop population count rebuilds exactly one list.
        private List<DeadlyDeadlyGoopManager> GoopBaselineCutManagerList()
        {
            int allGoops = StaticReferenceManager.AllGoops == null ? 0 : StaticReferenceManager.AllGoops.Count;
            if (goopBaselineCutManagers != null && goopBaselineCutManagerFloor == GoopTransferFloor
                && goopBaselineCutManagerAllGoops == allGoops)
                return goopBaselineCutManagers;
            goopBaselineCutManagerFloor = GoopTransferFloor;
            goopBaselineCutManagerAllGoops = allGoops;
            List<DeadlyDeadlyGoopManager> managers = new List<DeadlyDeadlyGoopManager>();
            foreach (DeadlyDeadlyGoopManager manager in UnityEngine.Object.FindObjectsOfType<DeadlyDeadlyGoopManager>())
                if (manager != null && manager.goopDefinition != null) managers.Add(manager);
            goopBaselineCutManagers = managers;
            return managers;
        }

        private int GoopBaselineRoomId(IntVector2 cell)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return 0;
            Vector2 world = cell.ToVector2() * DeadlyDeadlyGoopManager.GOOP_GRID_SIZE;
            IntVector2 position = world.ToIntVector2(VectorConversions.Floor);
            // #267: two native paths leave in-bounds null CellData behind:
            // LoopDungeonGenerator.CreateCellDataIntelligently only stamps cells within a
            // seven-tile band of an occupied cell (LoopDungeonGenerator.cs:250-266), and
            // DungeonData.PostGenerationCleanup (DungeonData.cs:737-775, called from
            // Dungeon.cs:481) nulls every generated cell without a non-wall neighbour within
            // +-3.  The old GetRoomFromPosition ("this[pos].parentRoom", DungeonData.cs:806)
            // dereferenced those cells and threw the NRE that killed the whole cut six times in
            // the frozen-n3 floor-5 window; an out-of-range cell threw IndexOutOfRangeException
            // instead.  The CheckInBounds below needs no try/catch: a live DungeonData is only
            // built from fully allocated jagged arrays (both generators allocate every row,
            // MultidimensionalArrayResize allocates every row, and cellData is never assigned
            // null), so Width/Height and row dereferences are safe once data != null.  A missing
            // cell keeps roomId 0 - the same "no room" sentinel the guards above return - and is
            // still cut; a cell whose room resolves keeps exactly the old id.
            bool inBounds = gm.Dungeon.data.CheckInBounds(position);
            CellData roomCell = inBounds ? gm.Dungeon.data[position] : null;
            if (roomCell == null)
            {
                goopBaselineRoomFallbacks++;
                if (goopBaselineRoomFallbackLoggedCut != hostGoopBaselineId)
                {
                    goopBaselineRoomFallbackLoggedCut = hostGoopBaselineId;
                    LogBoth("Goop baseline room-less cell cut=" + hostGoopBaselineId
                        + " native=" + cell.x + "," + cell.y + " tile=" + position.x + "," + position.y
                        + " floor=" + GoopTransferFloor + " inBounds=" + (inBounds ? 1 : 0)
                        + ": roomId 0 (fallbacks=" + goopBaselineRoomFallbacks + ")");
                }
                return 0;
            }
            RoomHandler room = roomCell.parentRoom;
            if (room == null) return 0;
            IntVector2 coords = room.area.basePosition;
            return (coords.x << 16) ^ (coords.y & 0xFFFF);
        }

        private static void SortCells(List<GoopCellRecord> cells, List<IntVector2> positions)
        {
            for (int i = 1; i < positions.Count; i++)
            {
                IntVector2 position = positions[i];
                GoopCellRecord cell = cells[i];
                int j = i - 1;
                while (j >= 0 && (positions[j].x > position.x
                        || (positions[j].x == position.x && positions[j].y > position.y)))
                {
                    positions[j + 1] = positions[j];
                    cells[j + 1] = cells[j];
                    j--;
                }
                positions[j + 1] = position;
                cells[j + 1] = cell;
            }
        }

        // Each definition owns a full 16x16 layer. Empty slots preserve position;
        // layers preserve overlapping native managers without last-writer data loss.
        private static List<GoopCellRecord> BuildChunkRaster(GoopBaselineChunk chunk,
            List<GoopCellRecord> cells, List<IntVector2> positions, out int occupied)
        {
            int side = GoopBaselineChunkCells;
            // R3 (plan §4.4 ⑤): both buffers are reused across chunks; the raster is consumed
            // by EncodeCellParts before the next chunk starts, so the same list is safe.
            List<ushort> definitions = goopBaselineRasterDefinitions;
            definitions.Clear();
            for (int i = 0; i < cells.Count; i++)
                if (!definitions.Contains(cells[i].definitionIndex)) definitions.Add(cells[i].definitionIndex);
            definitions.Sort();
            int slots = side * side * Math.Max(1, definitions.Count);
            List<GoopCellRecord> raster = goopBaselineRasterScratch;
            raster.Clear();
            for (int i = 0; i < slots; i++)
            {
                GoopCellRecord empty = new GoopCellRecord();
                empty.stateFlags = GoopCellFlags.EmptySlot;
                raster.Add(empty);
            }
            occupied = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                int slotX = positions[i].x - (chunk.chunkX << 4);
                int slotY = positions[i].y - (chunk.chunkY << 4);
                if (slotX < 0 || slotY < 0 || slotX >= side || slotY >= side) continue;
                int layer = definitions.IndexOf(cells[i].definitionIndex);
                raster[layer * side * side + slotY * side + slotX] = cells[i];
                occupied++;
            }
            return raster;
        }

        private static List<byte[]> EncodeCellParts(List<GoopCellRecord> cells, out int totalEncoded)
        {
            List<byte[]> parts = new List<byte[]>();
            List<byte> current = new List<byte>();
            totalEncoded = 0;
            // R3: the parallel cell counts let the cut hash the raster slices it just encoded.
            goopBaselinePartCellCounts.Clear();
            int currentCells = 0;
            int index = 0;
            while (index < cells.Count)
            {
                int run = 1;
                while (index + run < cells.Count && run < 255 && SameCell(cells[index], cells[index + run])) run++;
                byte[] encoded = GoopWire.EncodeCellRun(cells[index], run);
                if (current.Count > 0 && current.Count + encoded.Length > GoopBaselinePartPayload)
                {
                    parts.Add(current.ToArray());
                    goopBaselinePartCellCounts.Add(currentCells);
                    current.Clear();
                    currentCells = 0;
                }
                current.AddRange(encoded);
                currentCells += run;
                totalEncoded += encoded.Length;
                index += run;
            }
            if (current.Count > 0)
            {
                parts.Add(current.ToArray());
                goopBaselinePartCellCounts.Add(currentCells);
            }
            return parts;
        }

        private static List<GoopCellRecord> CellsOfPart(byte[] payload)
        {
            List<GoopCellRecord> cells;
            GoopWireError error;
            if (!GoopWire.TryDecodeCells(payload, 0, payload.Length, out cells, out error)) return new List<GoopCellRecord>();
            return cells;
        }

        private static bool SameCell(GoopCellRecord a, GoopCellRecord b)
        {
            return a.definitionIndex == b.definitionIndex && a.stateFlags == b.stateFlags
                && a.strength == b.strength && a.remainingLife == b.remainingLife
                && a.fireTimer == b.fireTimer && a.electrifiedTime == b.electrifiedTime
                && a.freezeTimer == b.freezeTimer && a.sourceId == b.sourceId && a.frameGooped == b.frameGooped;
        }

        private ulong GoopDefinitionTableFingerprint()
        {
            uint hash = 2166136261u;
            List<GoopDefinitionKey> keys = goopReceivedDefinitionKeys.Count != 0
                ? goopReceivedDefinitionKeys : goopRegisteredDefinitionKeys;
            for (int i = 0; i < keys.Count; i++)
            {
                GoopDefinitionKey key = keys[i];
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes(key.Name);
                for (int b = 0; b < bytes.Length; b++) hash = MixBits(hash, bytes[b]);
                hash = MixBits(hash, (uint)(key.Content & 0xFFFFFFFFu));
                hash = MixBits(hash, (uint)((key.Content >> 32) & 0xFFFFFFFFu));
            }
            return hash;
        }

        // P4 (plan 10.3): opens one transfer per target peer over an already-cut snapshot.
        // `requester` is the peer that asked for this cut (null for the proactive offer); when it is
        // set, only that peer is targeted, because a repair serves the peer that reported the hole
        // instead of re-spending the lobby's bulk share on everyone.  Returns how many transfers were
        // opened; a refusal is counted by reason inside the tracker and by goopBaselineTransfersRefused
        // here.
        private int OpenBaselineTransfers(Peer requester, uint baselineId, int floorEpoch,
            List<byte[]> datagrams)
        {
            if (datagrams == null || datagrams.Count == 0) return 0;
            BaselineTransferTracker tracker = BaselineTransfers();
            double trackerNow = (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);
            int opened = 0;
            if (requester != null)
            {
                if (requester.assignedSlot > 0 && PeerSendable(requester.handle)
                    && tracker.TryOpen(requester.handle, BaselineStreamPeer(requester), baselineId,
                        floorEpoch, datagrams, trackerNow, WorldEnvelopeSize))
                    opened++;
                if (opened == 0) goopBaselineTransfersRefused++;
                return opened;
            }
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer target = entry.Value;
                if (target == null || target.assignedSlot <= 0) continue;
                if (!PeerSendable(target.handle)) continue;
                if (tracker.TryOpen(target.handle, BaselineStreamPeer(target), baselineId, floorEpoch,
                        datagrams, trackerNow, WorldEnvelopeSize)) opened++;
                else goopBaselineTransfersRefused++;
            }
            if (opened == 0) goopBaselineTransfersRefused++;
            return opened;
        }

        // The tracker is created on first use: `workGovernor` is a readonly field of this partial
        // class and the declaration order across partial files is not a contract, so it cannot be
        // touched from a field initializer here.
        private BaselineTransferTracker BaselineTransfers()
        {
            if (baselineTransfers == null) baselineTransfers = new BaselineTransferTracker(workGovernor);
            return baselineTransfers;
        }

        // C12 (#253, sisyphus-approved temporary write-domain extension; momus recorded): the host
        // never writes myFloor (client-only field - only the descriptor path sets it), so every
        // transfer floor tag/comparison read 0 on the host and the applied-report retire (:2516),
        // the transfer floorEpoch guard (:1082) and the open/cache paths silently never matched.
        // This is the floor this end is actually on; the client value is unchanged.
        private int GoopTransferFloor
        {
            get { return hosting ? hostFloorCounter : myFloor; }
        }

        private bool CanOpenBaselineTransfers(Peer requester)
        {
            if (requester != null)
                return requester.assignedSlot > 0 && PeerSendable(requester.handle)
                    && BaselineTransfers().CanOpen(requester.handle, BaselineStreamPeer(requester), GoopTransferFloor);
            foreach (KeyValuePair<PeerHandle, Peer> entry in peers)
            {
                Peer peer = entry.Value;
                if (peer != null && peer.assignedSlot > 0 && PeerSendable(peer.handle)
                    && BaselineTransfers().CanOpen(peer.handle, BaselineStreamPeer(peer), GoopTransferFloor))
                    return true;
            }
            return false;
        }

        private void ClearGoopBaselineSender()
        {
            if (baselineTransfers != null) baselineTransfers.AbandonAll();
            goopBaselineLastDatagrams.Clear();
            goopBaselineOutboxBytes = 0;
            goopBaselineNextStream = 0;
            goopBaselineLastAt = -1000f;
            goopBaselineServedAt = -1000f;
        }

        // The governor's stream table has WorkStreamPeers slots per work class, and a peer's assigned
        // slot is its scheduler identity (a four-player session uses slots 1..4).  A peer without a
        // slot yet has no stream of its own and shares the fallback one.
        private static int BaselineStreamPeer(Peer peer)
        {
            if (peer == null || peer.assignedSlot <= 0) return 0;
            if (peer.assignedSlot >= FrameWorkGovernor.WorkStreamPeers) return 0;
            return peer.assignedSlot;
        }

        // S3-04: every announced chunk holds all of its parts.  This is what separates
        // "still waiting for parts" from "waiting for the end marker"; the dictionary's entry
        // count cannot, because a chunk with one of two parts present is still one entry.
        private bool GoopBaselineAllChunksReady()
        {
            if (clientGoopBaselineChunks <= 0 || clientGoopBaselineParts.Count < clientGoopBaselineChunks)
                return false;
            foreach (KeyValuePair<long, GoopBaselineChunk> pair in clientGoopBaselineParts)
                if (!GoopBaselineChunkReady(pair.Value)) return false;
            return true;
        }

        // S3-01: the ledger belongs to one snapshot.  A new Begin, a floor change and a
        // completed install all reset it, so cells of an older snapshot can never be credited
        // to a newer one (and a newer snapshot's cells can never finish an older claim).
        private void ResetGoopBaselineInstallLedger()
        {
            clientGoopBaselineInstallId = 0;
            clientGoopBaselineInstallExpected = 0;
            clientGoopBaselineInstallSeen = 0;
            clientGoopBaselineInstallWritten = 0;
            clientGoopBaselineInstallDropped = 0;
            clientGoopBaselineInstallWanted = 0;
            clientGoopBaselineInstallCovered = 0;
            goopBaselineInstallStallLogged = 0;
            goopBaselineInstallDropLogged = 0;
        }

        // S3-01/S3-04: throw the assembly away (floor barrier, teardown).  The phase and the
        // ledger go with it: a superseded snapshot must not keep a live Applied claim, and a
        // torn-down assembly must not be reported as pending progress by the watchdog.
        private void AbandonGoopBaselineAssembly()
        {
            clientGoopBaselineId = 0;
            clientGoopBaselineHash = 0;
            clientGoopBaselineChunks = 0;
            clientGoopBaselineFloor = 0;
            clientGoopBaselineAt = 0f;
            goopBaselineProgressAt = 0f;
            clientGoopBaselineParts.Clear();
            clientGoopBaselineReceivedCells = 0;
            clientGoopBaselinePhase = GoopBaselinePhaseIdle;
            ResetGoopBaselineInstallLedger();
        }

        // S3-01: a snapshot only joins the bounded "already verified" history once its cells
        // were actually installed and reported - the history is what makes a repeated answer
        // to a still-unresolved receiver cheap (see HandleGoopBaselineBegin).
        private void MarkGoopBaselineVerified(uint baselineId)
        {
            if (!clientGoopBaselineVerifiedIds.Contains(baselineId))
            {
                clientGoopBaselineVerifiedIds.Add(baselineId);
                if (clientGoopBaselineVerifiedIds.Count > 8) clientGoopBaselineVerifiedIds.RemoveAt(0);
            }
        }

        // S3-03: the history is a cache of *finished* snapshots.  A snapshot with a live
        // transfer still owns confirmation credit for up to the 30s retire window, so evicting
        // its hash would make the peer's legitimate Applied look unknown and the snapshot would
        // never retire.  The bound still holds: the oldest entry that is neither the snapshot
        // being recorded nor live is the victim.
        private void PruneSentBaselineAggregates(uint keepId)
        {
            while (goopBaselineSentOrder.Count > GoopBaselineSentHistory)
            {
                int victim = -1;
                for (int i = 0; i < goopBaselineSentOrder.Count; i++)
                {
                    uint candidate = goopBaselineSentOrder[i];
                    if (candidate == keepId) continue;
                    if (baselineTransfers != null && baselineTransfers.HasTransfer(candidate)) continue;
                    victim = i;
                    break;
                }
                if (victim < 0) return;
                goopBaselineSentAggregates.Remove(goopBaselineSentOrder[victim]);
                goopBaselineSentOrder.RemoveAt(victim);
            }
        }

        // S3-03: once nothing depends on a snapshot's hash it may go - this is the explicit
        // collector that keeps the history from holding retired snapshots until the bound
        // pushes them out.
        private void ReleaseSentBaselineAggregate(uint baselineId)
        {
            if (baselineTransfers != null && baselineTransfers.HasTransfer(baselineId)) return;
            if (baselineId == goopBaselineLastId && goopBaselineLastDatagrams.Count > 0) return;
            if (!goopBaselineSentAggregates.Remove(baselineId)) return;
            for (int i = 0; i < goopBaselineSentOrder.Count; i++)
            {
                if (goopBaselineSentOrder[i] != baselineId) continue;
                goopBaselineSentOrder.RemoveAt(i);
                return;
            }
        }

        // Drains the per-peer baseline transfers (still named after the broadcast outbox it replaced).
        // The frame budget is shared, but each peer has its own cursor and its own governor stream, so
        // a peer that would block stops only its own transfer - plan 10.2's "a slow end must not drag
        // the other ends".
        //
        // The cursor advances only on Sent/BufferConsumed (plan 9.6/T17): WouldBlock leaves the
        // datagram at the cursor and is not busy-retried inside the same frame, and NotConnected
        // suspends the transfer until recovery re-cuts the snapshot.
        private void TickGoopBaselineOutbox()
        {
            if (!hosting)
            {
                if (baselineTransfers != null)
                {
                    baselineTransfers.AbandonAll();
                    goopBaselineOutboxBytes = 0L;
                }
                return;
            }
            BaselineTransferTracker tracker = BaselineTransfers();
            double now = (System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency);
            // A receiver that never confirms (its BaselineApplied was lost, or it left) must not hold
            // a peer's window forever: the retire window is the same 30s the reserve cache uses.
            tracker.Expire(now);
            List<int> streamPeers = tracker.StreamPeers();
            if (streamPeers.Count == 0)
            {
                goopBaselineOutboxBytes = 0L;
                return;
            }
            // Register every stream before spending the shared budget. Round-robin starts
            // after the last serviced slot, including when the frame budget runs out.
            for (int i = 0; i < streamPeers.Count; i++)
            {
                int streamPeer = streamPeers[i];
                BaselineTransferTracker.Transfer transfer;
                BaselineTransferTracker.Verdict verdict = tracker.Peek(streamPeer, out transfer);
                if (transfer != null && transfer.floorEpoch != GoopTransferFloor)
                {
                    goopBaselineFloorBarrier++;
                    tracker.Abandon(streamPeer);
                    workGovernor.ClearStreamWaiting(FrameWorkGovernor.WorkClassBaseline, streamPeer);
                }
                else if (verdict == BaselineTransferTracker.Verdict.Send)
                    workGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBaseline, streamPeer, now * 1000.0);
                else
                    workGovernor.ClearStreamWaiting(FrameWorkGovernor.WorkClassBaseline, streamPeer);
            }
            int index = streamPeers.FindIndex(delegate(int slot) { return slot >= goopBaselineNextStream; });
            if (index < 0) index = 0;
            HashSet<int> stopped = new HashSet<int>();
            int budget = 8;
            int visits = 0;
            while (budget > 0 && stopped.Count < streamPeers.Count && visits < streamPeers.Count * 8)
            {
                int streamPeer = streamPeers[index];
                index = (index + 1) % streamPeers.Count;
                visits++;
                if (stopped.Contains(streamPeer)) continue;
                goopBaselineNextStream = streamPeer + 1;
                BaselineTransferTracker.Transfer transfer;
                BaselineTransferTracker.Verdict verdict = tracker.Peek(streamPeer, out transfer);
                if (verdict != BaselineTransferTracker.Verdict.Send)
                {
                    // Idle / Suspended / Complete: no fragment is ready for this peer.
                    workGovernor.ClearStreamWaiting(FrameWorkGovernor.WorkClassBaseline, streamPeer);
                    stopped.Add(streamPeer);
                    continue;
                }
                if (!tracker.PrepareCurrent(streamPeer, now))
                {
                    stopped.Add(streamPeer);
                    goopBaselineOutboxDeferred++;
                    continue;
                }
                // Preserve the stream's waiting age when its reserved share cannot fit.
                workGovernor.NoteStreamWaiting(FrameWorkGovernor.WorkClassBaseline, streamPeer, now * 1000.0);
                double estimate = workGovernor.WorkEstimateMs(FrameWorkGovernor.WorkClassBaseline);
                if (!workGovernor.TryReserveWorkFor(FrameWorkGovernor.WorkClassBaseline, streamPeer,
                    estimate, (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)))
                {
                    workGovernor.NoteStreamDeferred(FrameWorkGovernor.WorkClassBaseline, streamPeer,
                        (System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
                    goopBaselineOutboxDeferred++;
                    stopped.Add(streamPeer);
                    continue;
                }
                long started = profileClock.ElapsedTicks;
                SendResult result = TrySendWorldPacketToPeer(transfer.Current, transfer.handle);
                workGovernor.SettleWork(FrameWorkGovernor.WorkClassBaseline, estimate,
                    ProfileSeconds(profileClock.ElapsedTicks - started) * 1000.0);
                budget--;
                if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                {
                    tracker.NoteAccepted(streamPeer, now);
                    goopBaselinePartsSent++;
                    continue;
                }
                if (result == SendResult.WouldBlock)
                {
                    // Keep the current fragment and do not busy-retry this peer in this frame.
                    tracker.NoteWouldBlock(streamPeer);
                    goopBaselineOutboxDeferred++;
                    stopped.Add(streamPeer);
                    continue;
                }
                if (result == SendResult.NotConnected)
                {
                    tracker.NoteNotConnected(streamPeer);
                    goopBaselineTransfersSuspended++;
                    stopped.Add(streamPeer);
                    continue;
                }
                tracker.NoteFailed(streamPeer);
                goopBaselineOutboxDropped++;
                stopped.Add(streamPeer);
            }
            if (tracker.ActiveCount == 0) goopBaselineOutboxDrains++;
            goopBaselineOutboxBytes = tracker.TotalRemainingBytes;
            if (goopBaselineOutboxBytes > goopBaselineOutboxPeak) goopBaselineOutboxPeak = goopBaselineOutboxBytes;
        }

        // ---- receiver: collect, verify, install ----

        private void HandleGoopBaselineBegin(byte[] packet)
        {
            uint baselineId, tick;
            int chunkCount;
            GoopWireError error;
            if (!GoopWire.ValidateBaselineBegin(packet, ProtocolRevision, out baselineId, out tick,
                out chunkCount, out error))
            {
                goopBaselineShapeRejects++;
                return;
            }
            ulong opCut = GoopWire.ReadUInt64(packet, 28);
            ulong definitionHash = GoopWire.ReadUInt64(packet, 16);
            uint decodedCells = GoopWire.ReadUInt32(packet, 24);
            uint advance = unchecked(baselineId - clientGoopBaselineNewestId);
            if (opCut < goopCutApplied || (clientGoopBaselineNewestId != 0
                && advance >= 0x80000000u))
            {
                goopBaselineStaleDrops++;
                return;
            }
            if (baselineId == clientGoopBaselineId
                && (clientGoopBaselineOpCut != opCut || clientGoopBaselineChunks != chunkCount
                    || clientGoopBaselineDefinitionHash != definitionHash
                    || clientGoopBaselineDecodedCells != decodedCells))
            {
                goopBaselineShapeRejects++;
                return;
            }
            if (goopDefinitions.Count == 0 && chunkCount != 0)
            {
                // Without the negotiated table no cell can be resolved: ask for it and
                // let the host re-offer the baseline.
                // E6 实验记录（2026-09-19）：曾在此处同时把 `goopBaselineRequested = true`（想让它去要真实格子），
                // 弱网复跑 `r1-20260920-015535-464` 计数逐字不变 ⇒ 已回退。真实缺口见 F.11。
                RequestGoopReplay("baseline-table");
                goopBaselineShapeRejects++;
                return;
            }
            if (definitionHash != GoopDefinitionTableFingerprint())
            {
                goopBaselineShapeRejects++;
                RequestGoopReplay("baseline-table-identity");
                return;
            }
            // R1 (plan N5 ①): a duplicate Begin of a block that is already committing is
            // ignored; a same-id Begin for a refused install is still processed (the
            // "repeated answer" path S3-01 exercised) and replaces the retained claim.
            if (baselineId == clientGoopBaselineId
                && clientGoopBaselinePhase == GoopBaselinePhaseCommitting) return;
            if (baselineId == clientGoopBaselineId && clientGoopBaselineParts.Count > 0
                && clientGoopBaselinePhase != GoopBaselinePhaseInstalling) return;
            if (baselineId == clientGoopBaselineId
                && clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                && goopBaselineInstallStallLogged == 0) return;
            // A block that was already verified must not be verified again: every verification
            // appends its cells to the install queue, so a repeated answer to a still-unresolved
            // receiver (the host may legitimately resend) multiplied the queue instead of
            // converging - measured as "Goop baseline 6 verified: 30 chunks, 88412 cells queued"
            // growing to 103745 in a few seconds on one peer.
            for (int i = 0; i < clientGoopBaselineVerifiedIds.Count; i++)
                if (clientGoopBaselineVerifiedIds[i] == baselineId)
                {
                    goopBaselineRepeatsIgnored++;
                    return;
                }
            // P0-1 install-queue backpressure: the receiver drains GoopBaselineInstallCellsPerFrame
            // cells per frame.  If a previous baseline's cells are still draining, accepting another
            // snapshot only refills the queue faster than it empties (measured: 31896 cells queued
            // per baseline while the host rotated ids every 0.1-0.5s).  An UNSOLICITED begin is a
            // deferrable extra; a begin the receiver asked for (goopBaselineRequested) is the answer
            // to its own repair and is always accepted, so a genuinely stuck receiver is never starved.
            if (!goopBaselineRequested && GoopInstallQueued > GoopBaselineInstallCellsPerFrame * 8)
            {
                goopBaselineBackpressureRejects++;
                return;
            }
            // A newer baseline replaces an unfinished older one, and the old id can
            // never be installed afterwards (every part carries its id).
            // R1 (plan K2 ③): a new Begin is one of the four claim-release events; the claim
            // and every commit cursor die with the assembly they belonged to.
            GoopBaselineReleaseClaim();
            clientGoopBaselineParts.Clear();
            clientGoopBaselineReceivedCells = 0;
            goopBaselineKeep = null;
            goopBaselineKeepForId = 0;
            clientGoopBaselineId = baselineId;
            clientGoopBaselineNewestId = baselineId;
            clientGoopBaselineOpCut = opCut;
            clientGoopBaselineDefinitionHash = definitionHash;
            clientGoopBaselineDecodedCells = decodedCells;
            clientGoopBaselineChunks = chunkCount;
            clientGoopBaselineHash = 0;
            clientGoopBaselineFloor = myFloor;
            clientGoopBaselineAt = Time.unscaledTime;
            goopBaselineProgressAt = Time.unscaledTime;
            // S3-04/S3-01: the announced snapshot owns the receive state from here on.  The
            // request flag is cleared because the request this Begin answers has just been
            // fulfilled - if this very assembly then stalls, the watchdog has to be able to
            // ask again (with the flag left set it never would).  The install ledger is
            // per-snapshot, so cells and counters of an older install can never complete it.
            clientGoopBaselinePhase = chunkCount == 0
                ? GoopBaselinePhaseAwaitingEnd : GoopBaselinePhaseAwaitingParts;
            goopBaselineRequested = false;
            ResetGoopBaselineInstallLedger();
            LogBoth("Goop baseline " + baselineId + " announced: " + chunkCount + " chunks");
        }

        private void HandleGoopChunk(byte[] packet)
        {
            // R1 (plan N5 ②): parts can no longer rebuild a verified block while it is
            // committing or installing; only a new Begin replaces it.
            if (clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                || clientGoopBaselinePhase == GoopBaselinePhaseCommitting) return;
            goopChunkHandlerSeen++;
            GoopChunkWire chunk;
            List<GoopCellRecord> cells;
            GoopWireError error;
            // Stale before malformed: the validator refuses a part of a superseded baseline
            // through its own id expectation (StaleBaseline), so every one of them used to land
            // in the shape counter while the stale counter stayed 0 (measured: 571 per client in
            // run 20260920-232828-615, a real loss that read as a wire defect).  The guard keeps
            // genuine malformed datagrams in `sh`: it only diverts a datagram that really is a
            // chunk message of the goop wire with a readable id, and only once this receiver has
            // an announced baseline id - before the first Begin (`clientGoopBaselineId == 0`)
            // nothing changes.
            if (clientGoopBaselineId != 0 && packet != null && packet.Length >= 14
                && packet[4] == GoopWire.MsgGoopChunk
                && ReadGoopBaselineId(packet) != clientGoopBaselineId)
            {
                goopBaselineStaleDrops++;
                return;
            }
            if (!GoopWire.ValidateChunk(packet, ProtocolRevision, clientGoopBaselineId, 0, out chunk, out cells,
                    out error))
            {
                goopBaselineShapeRejects++;
                return;
            }
            if (chunk.baselineId != clientGoopBaselineId || clientGoopBaselineId == 0)
            {
                // R6-P12: this used to drop silently, which is why a baseline whose
                // id never matched looked like "no parts arrived" instead of "parts
                // arrived for the wrong baseline".  A chunk that reaches the handler
                // and cannot be used is always counted now.
                goopBaselineStaleDrops++;
                return;
            }
            // P4 / plan 10.4 floor barrier: the announced baseline was cut for the floor this receiver
            // was on when it arrived.  If the floor changed while its parts were in flight, the parts
            // describe a floor that is no longer current, so the assembly is dropped and the current
            // floor's baseline is requested instead.  `clientGoopBaselineFloor` was captured at Begin
            // for exactly this comparison - before P4 it was written and never read.  Clearing the
            // announced id is what keeps the remaining parts of the old baseline out of the assembly
            // (they land in the stale counter) and makes the old baseline's End return silently
            // instead of being counted as an aggregate mismatch.
            if (clientGoopBaselineFloor != myFloor)
            {
                goopBaselineFloorBarrier++;
                // S3-01/S3-04: the barrier drops the assembly *including* its phase and
                // install ledger - a block cut for another floor must not keep a live
                // Applied claim, and the watchdog must not treat it as pending progress.
                AbandonGoopBaselineAssembly();
                clientGoopBaselineFloor = myFloor;
                RequestGoopReplay("baseline-floor");
                return;
            }
            long key = GoopBaselineChunkKey(chunk.roomId, chunk.chunkX, chunk.chunkY);
            GoopBaselineChunk entry;
            if (!clientGoopBaselineParts.TryGetValue(key, out entry))
            {
                if (clientGoopBaselineParts.Count >= clientGoopBaselineChunks)
                {
                    goopBaselineShapeRejects++;
                    return;
                }
                entry = new GoopBaselineChunk();
                entry.chunkX = chunk.chunkX;
                entry.chunkY = chunk.chunkY;
                entry.roomId = chunk.roomId;
                entry.revision = chunk.revision;
                entry.partCount = chunk.partCount;
                entry.partCells = new List<GoopCellRecord>[chunk.partCount];
                entry.received = new bool[chunk.partCount];
                entry.partHashes = new uint[chunk.partCount];
                clientGoopBaselineParts[key] = entry;
            }
            if (entry.partCount != chunk.partCount || chunk.partIndex >= entry.partCount
                || entry.received[chunk.partIndex])
            {
                // R6-P12: this guard was the last silent return - 128 chunk datagrams
                // reached the handler, 4 were accepted, and 0 were counted as stale or
                // malformed, so the loss had to be here.  Count the two causes apart
                // and keep one sample datum of the key so a collision (two chunks
                // sharing a key) is distinguishable from a duplicated part.
                if (entry.partCount != chunk.partCount) goopChunkPartCountMismatch++;
                else if (chunk.partIndex >= entry.partCount) goopChunkPartIndexReject++;
                else goopChunkDuplicateParts++;
                if (goopChunkGuardSample.Length == 0)
                    goopChunkGuardSample = "key=" + key + " part=" + chunk.partIndex + "/" + chunk.partCount
                        + " entry=" + entry.partCount + " chunks=" + clientGoopBaselineParts.Count
                        + " room=" + chunk.roomId + " at=" + chunk.chunkX + "," + chunk.chunkY;
                return;
            }
            // ValidateChunk already checked the declared count, the payload hash and
            // the decoding, so the cells kept here are the host's exact records.
            if ((ulong)clientGoopBaselineReceivedCells + (uint)cells.Count > clientGoopBaselineDecodedCells)
            {
                goopBaselineShapeRejects++;
                return;
            }
            entry.partCells[chunk.partIndex] = cells;
            entry.received[chunk.partIndex] = true;
            // R1 (plan §4.3): HashCells already ran once inside ValidateChunk's payload check;
            // this is the receiver's expanded projection of the same cells, cached here so the
            // End handler and every later aggregate pass never re-hash a part again.
            entry.partHashes[chunk.partIndex] = GoopWire.HashCells(cells);
            clientGoopBaselineReceivedCells += (uint)cells.Count;
            goopBaselinePartsReceived++;
            goopBaselineProgressAt = Time.unscaledTime;
            // S3-04: only a valid new part moves the progress stamp (duplicates and
            // out-of-range parts returned above), and the phase advances only once every
            // announced chunk is complete - the end marker is then the only piece missing,
            // and the watchdog measures the wait from this last real progress.
            if (clientGoopBaselinePhase == GoopBaselinePhaseAwaitingParts && GoopBaselineAllChunksReady())
                clientGoopBaselinePhase = GoopBaselinePhaseAwaitingEnd;
        }

        private bool GoopBaselineChunkReady(GoopBaselineChunk chunk)
        {
            for (int i = 0; i < chunk.partCount; i++) if (!chunk.received[i]) return false;
            return true;
        }

        private void HandleGoopBaselineEnd(byte[] packet)
        {
            // R1 (plan N5 ③): an End that arrives while committing/installing was already
            // verified and folded; ignore the duplicate.
            if (clientGoopBaselinePhase == GoopBaselinePhaseInstalling
                || clientGoopBaselinePhase == GoopBaselinePhaseCommitting) return;
            uint aggregate = GoopWire.ReadBaselineEndAggregate(packet);
            uint baselineId = ReadGoopBaselineId(packet);
            GoopWireError error;
            if (!GoopWire.ValidateBaselineEnd(packet, ProtocolRevision, clientGoopBaselineId, aggregate, out error))
            {
                goopBaselineShapeRejects++;
                return;
            }
            if (baselineId != clientGoopBaselineId || clientGoopBaselineId == 0) return;
            // P4 / plan 10.4: the same floor barrier as the chunk path, for the case where the very
            // next datagram of a superseded snapshot is its End.  Counted once per floor change
            // because the field is re-baselined here.
            if (clientGoopBaselineFloor != myFloor)
            {
                goopBaselineFloorBarrier++;
                // S3-01/S3-04: same barrier and same reasoning as the chunk path - the
                // abandoned assembly takes its phase and install ledger with it.
                AbandonGoopBaselineAssembly();
                clientGoopBaselineFloor = myFloor;
                RequestGoopReplay("baseline-floor");
                return;
            }
            // R1 (plan §4.3): the End handler's work is constant in the cell count - it only
            // folds the per-part hashes HandleGoopChunk already cached, checks the aggregate and
            // the declared size, and parks the verified block in Committing.  The per-cell
            // conversion/enqueue/claim runs in TickGoopBaselineInstall's Commit stage.
            List<GoopChunkHash> hashes = new List<GoopChunkHash>();
            int decodedCells = 0;
            List<GoopBaselineChunk> complete = new List<GoopBaselineChunk>();
            // R6-P12: the aggregate is order sensitive and the host builds it in the
            // deterministic order (roomId descending, then chunkX, then chunkY), so
            // the receiver has to fold the chunks in that *same* order.  Enumerating
            // the dictionary instead made the receiver's aggregate depend on the
            // arrival order of the first part of each chunk - measured on the T06
            // baseline: 43 parts received, every chunk "ready", aggregate mismatch
            // every round, install never happened.
            List<KeyValuePair<long, GoopBaselineChunk>> ordered =
                new List<KeyValuePair<long, GoopBaselineChunk>>(clientGoopBaselineParts);
            ordered.Sort(delegate(KeyValuePair<long, GoopBaselineChunk> a, KeyValuePair<long, GoopBaselineChunk> b)
            {
                int compare = b.Value.roomId.CompareTo(a.Value.roomId);
                if (compare != 0) return compare;
                compare = a.Value.chunkX.CompareTo(b.Value.chunkX);
                if (compare != 0) return compare;
                return a.Value.chunkY.CompareTo(b.Value.chunkY);
            });
            foreach (KeyValuePair<long, GoopBaselineChunk> pair in ordered)
            {
                GoopBaselineChunk chunk = pair.Value;
                if (!GoopBaselineChunkReady(chunk))
                {
                    // A missing part is requested by key; the host answers with the
                    // whole chunk (parts are small) instead of a half baseline being
                    // published.
                    RequestGoopReplay("baseline-part");
                    return;
                }
                // A chunk whose parts all arrived is not enough: a chunk whose parts
                // were all lost has no entry at all, and folding the chunks the
                // receiver happens to know about can never match the announced
                // aggregate.  The Begin's chunk count is the completeness contract.
                if (clientGoopBaselineChunks > 0 && ordered.Count < clientGoopBaselineChunks)
                {
                    goopBaselineMissingChunks++;
                    RequestGoopReplay("baseline-chunks");
                    return;
                }
                for (int p = 0; p < chunk.partCount; p++)
                {
                    GoopChunkHash hash = new GoopChunkHash();
                    hash.chunkX = chunk.chunkX;
                    hash.chunkY = chunk.chunkY;
                    hash.partIndex = (ushort)p;
                    hash.partCount = chunk.partCount;
                    hash.revision = chunk.revision;
                    // R1 (plan §4.3): the expanded hash was computed once when the part
                    // arrived (HandleGoopChunk), so End never re-hashes a part.
                    hash.payloadHash = chunk.partHashes == null ? 0u : chunk.partHashes[p];
                    hashes.Add(hash);
                    decodedCells += chunk.partCells[p].Count;
                }
                complete.Add(chunk);
            }
            uint computed = GoopWire.AggregateChunkHash(hashes);
            if (ordered.Count != clientGoopBaselineChunks || decodedCells != clientGoopBaselineDecodedCells)
            {
                goopBaselineShapeRejects++;
                RequestGoopReplay("baseline-declared-size");
                return;
            }
            if (computed != aggregate)
            {
                // A hash mismatch never publishes a half baseline: the parts are
                // dropped and the block is requested again.
                goopBaselineAggregateRejects++;
                clientGoopBaselineParts.Clear();
                clientGoopBaselineReceivedCells = 0;
                // S3-04: the announced snapshot is still live - it is back to waiting for
                // parts.  The phase says so explicitly and the watchdog measures the wait
                // from this request instead of from the last part that arrived.
                clientGoopBaselinePhase = GoopBaselinePhaseAwaitingParts;
                goopBaselineProgressAt = Time.unscaledTime;
                RequestGoopReplay("baseline-hash");
                LogBoth("Goop baseline " + baselineId + " aggregate mismatch: have " + computed.ToString("X8")
                    + " want " + aggregate.ToString("X8"));
                return;
            }
            // R1 (plan §4.3/§4.5): hand the verified block to the Commit stage.  The
            // supersede/drop pass, the install ledger, the queue entries and the claim are all
            // produced there in 1024-cell units so this handler stays constant-cost.
            GoopBaselineBeginCommit(aggregate, complete, decodedCells);
            goopBaselineProgressAt = Time.unscaledTime;
            LogBoth("Goop baseline " + baselineId + " end verified: " + complete.Count + " chunks, "
                + decodedCells + " cells committing");
        }

        // The wire record is a projection: the receiver reconstructs a native cell
        // with the quantized timers and lets the local definition resolve the type.
        private bool GoopWireCellToNative(GoopCellRecord wire, out GoopNativeCell record)
        {
            record = new GoopNativeCell();
            GoopDefinition definition = GoopDefinitionByIndexForClaim(wire.definitionIndex);
            if (definition == null)
            {
                goopUnknownDefinitions++;
                // E6 诊断（2026-09-19）：弱网下客户端 `unk16`/`skip24`、毒池永不出现，而**表应用路径没有报过
                // 未解析项**（另一处诊断零命中）⇒ 未解析的是**基线格**引用的索引。这里把"请求的索引"与
                // "本端表的规模/该槽位是否为空"一起记下来（限量），才能区分三种成因：
                //   ① 本端表还没有这一项（基线比表新 → 排序/修复缺陷）；
                //   ② 槽位存在但为空（定义本端不可解析）；
                //   ③ 索引越界（基线用了更早一代的索引空间）。
                if (goopBaselineUnknownLogged < 8)
                {
                    goopBaselineUnknownLogged++;
                    LogBoth("Goop baseline cell UNKNOWN definition: index=" + wire.definitionIndex
                        + " tableCount=" + goopDefinitions.Count
                        + " slotNull=" + (wire.definitionIndex < goopDefinitions.Count
                            ? (goopDefinitions[wire.definitionIndex] == null).ToString() : "oob"));
                }
                RequestGoopReplay("baseline-definition");
                return false;
            }
            record.occupied = true;
            // R1 (plan §4.3/§4.4): definitionName/definitionFingerprint have no reader on any
            // path (adapter write uses the flags/timers below; the wire projection uses
            // definitionIndex), so the per-cell fingerprint is gone.
            record.definitionIndex = wire.definitionIndex;
            record.stateFlags = wire.stateFlags;
            record.strength = wire.strength;
            record.isOnFire = (wire.stateFlags & GoopCellFlags.OnFire) != 0;
            record.isElectrified = (wire.stateFlags & GoopCellFlags.Electrified) != 0;
            record.isFrozen = (wire.stateFlags & GoopCellFlags.Frozen) != 0;
            record.eternal = (wire.stateFlags & GoopCellFlags.Eternal) != 0;
            record.selfIgnites = (wire.stateFlags & GoopCellFlags.SelfIgnites) != 0;
            record.hasFireIntro = (wire.stateFlags & GoopCellFlags.HasFireIntro) != 0;
            record.lifespanOverridden = (wire.stateFlags & GoopCellFlags.LifespanOverridden) != 0;
            record.remainingLifespan = wire.remainingLife == ushort.MaxValue
                ? float.MaxValue : wire.remainingLife / (float)GoopWire.TicksPerSecond;
            record.remainingFireTimer = wire.fireTimer / (float)GoopWire.TicksPerSecond;
            record.remainingElectrifiedTime = wire.electrifiedTime / (float)GoopWire.TicksPerSecond;
            record.remainingFreezeTimer = wire.freezeTimer / (float)GoopWire.TicksPerSecond;
            record.remainingElecTimer = record.remainingElectrifiedTime;
            record.sourceId = wire.sourceId;
            record.frameGooped = wire.frameGooped;
            return true;
        }

        // Install is bounded per frame and goes through one batch per manager, so a
        // large floor never stalls a frame and the native add/remove entries keep
        // occupancy, neighbors and dirty bins consistent.
        // P0-2: a baseline Begin that never completes (chunks lost to the kernel buffer or
        // the application backlog) would otherwise leave this receiver stuck on stale
        // terrain forever.  The watchdog re-arms the baseline request so the repair loop
        // asks again; the host-side throttle keeps the re-ask from becoming a snapshot
        // storm, and the install-queue backpressure keeps a still-draining queue safe.
        private const float GoopBaselineAssemblyTtlSeconds = 3f;
        private long goopBaselineAssemblyTimeouts;

        private void TickGoopBaselineWatchdog()
        {
            if (clientGoopBaselineId == 0) return;
            // S3-04: the *phase* decides what is still expected - the parts dictionary
            // cannot.  Two shapes used to return here before the TTL ever ran:
            //   * `Parts.Count == 0` (a Begin whose chunks never arrived, or whose parts
            //     all decoded away) read as "the End handshake queued cells, install in
            //     progress" even though nothing had been received at all;
            //   * `hash == 0 && Chunks > 0 && Parts.Count >= Chunks` treated "one entry per
            //     announced chunk" as "all parts present", so a chunk missing one of its
            //     parts was indistinguishable from a wait for the end marker.
            // Now only a live assembly (awaiting parts, or awaiting the end marker) is the
            // watchdog's business; Idle means nothing was announced, and Installing means the
            // cells are queued and S3-01's install gate owns completion.
            if (clientGoopBaselinePhase != GoopBaselinePhaseAwaitingParts
                && clientGoopBaselinePhase != GoopBaselinePhaseAwaitingEnd) return;
            float lastProgress = goopBaselineProgressAt > clientGoopBaselineAt
                ? goopBaselineProgressAt : clientGoopBaselineAt;
            if (Time.unscaledTime - lastProgress < GoopBaselineAssemblyTtlSeconds) return;
            if (goopBaselineRequested) return;
            goopBaselineAssemblyTimeouts++;
            LogBoth("Goop baseline " + clientGoopBaselineId + " incomplete after "
                + GoopBaselineAssemblyTtlSeconds.ToString("0") + "s (phase=" + clientGoopBaselinePhase
                + " chunks=" + clientGoopBaselineParts.Count + "/" + clientGoopBaselineChunks
                + "): re-requesting the snapshot");
            RequestGoopBaseline("assembly-timeout");
        }

        // R1 (plan 4.1-4.6): the install is an explicit staged state machine.  Each stage
        // advances in fixed units (1024 commit cells, 32-cell write batches, one manifest
        // manager, 1024 presence reads) and TickGoopBaselineInstall stops at a unit boundary
        // once the soft budget is used; the hard budget is a second stop that is never bypassed.
        private void TickGoopBaselineInstall()
        {
            if (goopBaselineClaimRefused) return;
            // R5: bounded warm-up while the client is loading a floor / pending a start.  It is
            // outside the install timing below and never runs in normal gameplay.  The empty
            // restore batch retries (at most once per frame) until a manager exists; when the
            // window closes without one, the conversions are still considered warm.
            if (clientLoadingFloor != null || pendingStartSeen)
            {
                if (!goopBaselineWarmupDone) TryGoopBaselineWarmUp();
                return;
            }
            if (!goopBaselineWarmupDone && goopBaselineWarmupAttempted)
            {
                goopBaselineWarmupDone = true;
                LogBoth("Goop baseline warm-up done manager=false");
            }
            if (clientGoopBaselinePhase != GoopBaselinePhaseCommitting
                && clientGoopBaselinePhase != GoopBaselinePhaseInstalling) return;
            // P4 floor barrier on the tick path: a block cut for another floor must never be
            // installed, and Committing/Drain state dies with the assembly (plan N5 6).
            if (clientGoopBaselineId != 0 && clientGoopBaselineFloor != myFloor)
            {
                goopBaselineFloorBarrier++;
                AbandonGoopBaselineAssembly();
                clientGoopBaselineFloor = myFloor;
                RequestGoopReplay("baseline-floor");
                return;
            }
            if (goopBaselineInstallStage == GoopBaselineStageIdle) return;
            float started = Time.realtimeSinceStartup;
            goopBaselineInstallTickStarted = started;
            goopBaselineInstallYield = false;
            int gcBefore = GoopBaselineGcCount();
            goopBaselineInstallTicksTotal++;
            goopBaselineClaimTicks++;
            goopBaselineTickBatches = 0;
            goopBaselineTickDrainCells = 0;
            while (goopBaselineInstallStage != GoopBaselineStageIdle
                && goopBaselineInstallStage != GoopBaselineStageReport)
            {
                if (goopBaselineInstallStage == GoopBaselineStageCommit)
                {
                    if (GoopBaselineCommitStep()) GoopBaselineCompleteCommit();
                }
                else if (goopBaselineInstallStage == GoopBaselineStageManifestSweep)
                {
                    GoopBaselineManifestSweepStep();
                }
                else if (goopBaselineInstallStage == GoopBaselineStageDrain)
                {
                    GoopBaselineDrainStep();
                }
                else if (goopBaselineInstallStage == GoopBaselineStageSweep)
                {
                    GoopBaselineSweepStep();
                }
                else if (goopBaselineInstallStage == GoopBaselineStageCover)
                {
                    GoopBaselineCoverStep();
                }
                // H1 (#252b): a stage that hits its own unit budget has already handed the frame
                // back; stop before the shared hard/soft checks so it is not counted as an
                // overshoot (the next tick resumes from the persisted cursors).
                if (goopBaselineInstallYield) break;
                if (goopBaselineInstallStage == GoopBaselineStageIdle
                    || goopBaselineInstallStage == GoopBaselineStageReport) break;
                float elapsed = (Time.realtimeSinceStartup - started) * 1000f;
                // The hard stop is tested first: a unit that overshoots the hard budget must be
                // counted even though it also satisfies the soft rule.
                if (GoopBaselineBudgetMath.HardBudgetReached(elapsed, GoopBaselineInstallHardBudgetMs))
                {
                    goopInstallBudgetOvershoots++;
                    break;
                }
                if (GoopBaselineBudgetMath.SoftBudgetReached(elapsed, GoopBaselineInstallSoftBudgetMs)) break;
            }
            float elapsedMs = (Time.realtimeSinceStartup - started) * 1000f;
            int gcDelta = GoopBaselineGcCount() - gcBefore;
            GoopBaselineRecordInstallSample(elapsedMs, Time.frameCount, (int)goopBaselineTickBatches,
                goopBaselineTickDrainCells, 0, gcDelta);
            if (elapsedMs > goopBaselinePeakChunkMs) goopBaselinePeakChunkMs = elapsedMs;
            if (elapsedMs > goopBaselineClaimPeakMs) goopBaselineClaimPeakMs = elapsedMs;
            goopBaselineLastChunkMs = elapsedMs;
            goopBaselineInstalls++;
            if (goopBaselineClaimTicks > goopBaselineClaimMaxTicks)
                goopBaselineClaimMaxTicks = goopBaselineClaimTicks;
            if (goopBaselineInstallStage == GoopBaselineStageReport) GoopBaselineReportStep();
        }

        // R5: bounded one-time JIT warm-up for the paths the first install touches cold.  It
        // performs no native write: the empty restore batch only exercises the method body, the
        // map read is a read, and the two conversions use dummy records.
        private void TryGoopBaselineWarmUp()
        {
            if (goopBaselineWarmupDone) return;
            goopBaselineWarmupAttempted = true;
            if (!goopBaselineWarmupConversionsDone)
            {
                goopBaselineWarmupConversionsDone = true;
                GoopCellRecord warmWire = new GoopCellRecord();
                GoopNativeCell warmNative;
                GoopWireCellToNative(warmWire, out warmNative);
                GoopNativeLightToWire(new GoopNativeLightCell(), 0);
            }
            DeadlyDeadlyGoopManager manager = GoopBaselineWarmupManager();
            if (manager == null) return;
            GoopNativeCells(manager);
            // sweepExtras must stay false: with authoritative=false/keep=null a true flag would
            // make the adapter treat every resident cell as an extra and remove it (N2 review P1).
            GoopNativeRestoreBatch(manager, new List<IntVector2>(), new List<GoopNativeCell>(),
                false, 0, 0, null, false);
            goopBaselineWarmupDone = true;
            LogBoth("Goop baseline warm-up done manager=true");
        }

        // Any usable native manager is enough to warm the read/restore paths; the earliest
        // loading window may have none (then only the reflection/conversion part is warmed).
        private DeadlyDeadlyGoopManager GoopBaselineWarmupManager()
        {
            if (goopBaselineClaimManagers != null)
            {
                for (int i = 0; i < goopBaselineClaimManagers.Length; i++)
                {
                    DeadlyDeadlyGoopManager candidate = goopBaselineClaimManagers[i];
                    if (candidate != null && candidate.goopDefinition != null) return candidate;
                }
            }
            // Same path the first real write uses: resolve each definition's manager; a null just
            // means the manager does not exist yet and the next loading frame retries.
            for (int i = 0; i < goopDefinitions.Count; i++)
            {
                GoopDefinition definition = goopDefinitions[i];
                if (definition == null) continue;
                DeadlyDeadlyGoopManager manager =
                    DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(definition);
                if (manager != null) return manager;
            }
            return null;
        }

        private void GoopBaselineResetCommit()
        {
            goopBaselineInstallStage = GoopBaselineStageIdle;
            goopBaselineCommitChunks = null;
            goopBaselineCommitChunkIndex = 0;
            goopBaselineCommitPartIndex = 0;
            goopBaselineCommitCellIndex = 0;
            goopBaselineCommitRasterIndex = 0;
            goopBaselineCommitAggregate = 0;
            goopBaselineCommitDecodedCells = 0;
            goopBaselineCommitClaimed = 0;
            goopBaselineCommitConverted = 0;
            goopBaselineCommitDropped = 0;
            goopBaselineClaimDefinitions = null;
            goopBaselineClaimDefinitionValid = null;
            goopBaselineClaimManagers = null;
            goopBaselineManifestSweepIndex = 0;
            goopBaselineManifestSweepManager = null;
            goopBaselineManifestSweepKeys = null;
            goopBaselineManifestSweepKeyIndex = 0;
            goopBaselineInstallYield = false;
            goopBaselineInstallTickStarted = 0f;
            goopBaselineCoverManagers = null;
            goopBaselineCoverCells = null;
            goopBaselineCoverManagerIndex = 0;
            goopBaselineCoverCellIndex = 0;
            goopBaselineCoverReads = 0;
            goopBaselineSweepManagers = null;
            goopBaselineSweepManagerIndex = 0;
            goopBaselineSweepCurrent = null;
            goopBaselineSweepKeyList = null;
            goopBaselineSweepKeyIndex = 0;
            goopInstallSampleCount = 0;
            for (int i = 0; i < GoopBaselineInstallBuckets; i++) goopInstallClaimBuckets[i] = 0;
        }

        private void GoopBaselineReleaseClaim()
        {
            if (goopBaselineClaim != null) goopBaselineClaim.Clear();
            goopBaselineClaim = null;
            goopBaselineClaimId = 0;
            goopBaselineClaimWanted = 0;
            goopBaselineClaimCovered = 0;
            goopBaselineClaimAcceptedExpired = 0;
            goopBaselineClaimAcceptedRemoved = 0;
            goopBaselineClaimRemovalsLogged = 0;
            goopBaselineClaimRemovalCapExceeded = false;
            goopBaselineClaimUnexplained = 0;
            goopBaselineClaimTicks = 0;
            goopBaselineClaimFirstWriteAt = 0f;
            goopBaselineClaimLastWriteAt = 0f;
            goopBaselineClaimPeakMs = 0f;
            goopBaselineClaimRefused = false;
            goopBaselineClaimManagerMissing = false;
            goopBaselineClaimHolesLogged = 0;
            goopBaselineClaimHoleSample = string.Empty;
            goopBaselineKeep = null;
            goopBaselineKeepForId = 0;
            GoopBaselineResetCommit();
        }

        private void GoopBaselineBeginCommit(uint aggregate, List<GoopBaselineChunk> ordered, int decodedCells)
        {
            GoopBaselineReleaseClaim();
            goopBaselineClaim = new Dictionary<DeadlyDeadlyGoopManager, Dictionary<IntVector2, float>>();
            goopBaselineKeep = new Dictionary<DeadlyDeadlyGoopManager, HashSet<IntVector2>>();
            goopBaselineKeepForId = clientGoopBaselineId;
            goopBaselineClaimId = clientGoopBaselineId;
            goopBaselineClaimDefinitionTables = goopDefinitionTablesReceived;
            // R2: the sweep counters are per claim and survive the success release so the diag
            // (:swk/:swr/:swm) still describes the last installed claim.
            goopBaselineSweepKeys = 0;
            goopBaselineSweepRemoves = 0;
            goopBaselineSweepMapPeak = 0;
            // H2 (#252b): per-claim manifest-sweep diag, same lifetime as the R2 sweep counters.
            goopBaselineManifestSweepKeysScanned = 0;
            goopBaselineManifestSweepRemoved = 0;
            goopBaselineCommitChunks = ordered;
            goopBaselineCommitAggregate = aggregate;
            // S3-01 precondition: the whole-snapshot hash is retained from the verified End
            // until the Applied report clears it, independent of which tick installs the cells.
            clientGoopBaselineHash = aggregate;
            goopBaselineCommitDecodedCells = decodedCells;
            goopBaselineCommitChunkIndex = 0;
            goopBaselineCommitPartIndex = 0;
            goopBaselineCommitCellIndex = 0;
            goopBaselineCommitRasterIndex = 0;
            goopBaselineCommitClaimed = 0;
            goopBaselineCommitConverted = 0;
            goopBaselineCommitDropped = 0;
            goopBaselineInstallDropLogged = 0;
            goopBaselineClaimTicks = 0;
            goopBaselineClaimFirstWriteAt = 0f;
            goopBaselineClaimLastWriteAt = 0f;
            goopBaselineInstallStage = GoopBaselineStageCommit;
            clientGoopBaselinePhase = GoopBaselinePhaseCommitting;
            goopBaselineProgressAt = Time.unscaledTime;
        }

        // Resolving one definitionIndex per claim: GoopDefinitionByIndex fingerprints the
        // definition on every call, so A3 asserts the call count stays at the distinct-index
        // count, not the cell count.  A received table replacement invalidates the whole cache.
        private GoopDefinition GoopDefinitionByIndexForClaim(ushort index)
        {
            if (goopBaselineClaimDefinitionTables != goopDefinitionTablesReceived)
            {
                goopBaselineClaimDefinitions = null;
                goopBaselineClaimDefinitionValid = null;
                goopBaselineClaimManagers = null;
                goopBaselineClaimDefinitionTables = goopDefinitionTablesReceived;
            }
            if (goopBaselineClaimDefinitions != null && index < goopBaselineClaimDefinitions.Length
                && goopBaselineClaimDefinitionValid[index])
                return goopBaselineClaimDefinitions[index];
            GoopDefinition definition = GoopDefinitionByIndex(index);
            if (goopBaselineClaimDefinitions == null || index >= goopBaselineClaimDefinitions.Length)
            {
                int wanted = (int)index + 1;
                if (wanted < goopDefinitions.Count + 8) wanted = goopDefinitions.Count + 8;
                GoopDefinition[] grown = new GoopDefinition[wanted];
                bool[] grownValid = new bool[wanted];
                DeadlyDeadlyGoopManager[] grownManagers = new DeadlyDeadlyGoopManager[wanted];
                if (goopBaselineClaimDefinitions != null)
                {
                    int copy = goopBaselineClaimDefinitions.Length;
                    if (copy > wanted) copy = wanted;
                    Array.Copy(goopBaselineClaimDefinitions, grown, copy);
                    Array.Copy(goopBaselineClaimDefinitionValid, grownValid, copy);
                    Array.Copy(goopBaselineClaimManagers, grownManagers, copy);
                }
                goopBaselineClaimDefinitions = grown;
                goopBaselineClaimDefinitionValid = grownValid;
                goopBaselineClaimManagers = grownManagers;
            }
            goopBaselineClaimDefinitions[index] = definition;
            goopBaselineClaimDefinitionValid[index] = true;
            return definition;
        }

        private DeadlyDeadlyGoopManager GoopManagerForClaim(ushort index)
        {
            GoopDefinition definition = GoopDefinitionByIndexForClaim(index);
            if (definition == null) return null;
            if (goopBaselineClaimManagers == null || index >= goopBaselineClaimManagers.Length) return null;
            DeadlyDeadlyGoopManager manager = goopBaselineClaimManagers[index];
            if (manager == null)
            {
                manager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(definition);
                goopBaselineClaimManagers[index] = manager;
            }
            return manager;
        }

        // Commit: convert and enqueue at most GoopBaselineCommitCellsPerStep cells.  H1 (#252b):
        // the step also stops once GoopBaselineCommitUnitBudgetMs of the tick has been used, at
        // GoopBaselineCommitBudgetCheckCells granularity, returning false so the next tick resumes
        // from the persisted chunk/part/cell/raster cursors (the tick clock is goopBaselineInstallTickStarted).
        private bool GoopBaselineCommitStep()
        {
            int processed = 0;
            while (processed < GoopBaselineCommitCellsPerStep
                && goopBaselineCommitChunks != null
                && goopBaselineCommitChunkIndex < goopBaselineCommitChunks.Count)
            {
                // H1 (#252b): the sub-budget is checked before any cursor moves.  A yielded tick
                // must never consume a snapshot cell (advance cell/raster index) without also
                // converting and claiming it - that would silently drop a cell from the claim
                // while Coverage could still pass (ticket item 5).  The first iteration is
                // checked too: if earlier stages already spent the unit budget, the frame is
                // handed back with zero cells lost.
                if ((processed % GoopBaselineCommitBudgetCheckCells) == 0
                    && GoopBaselineBudgetMath.SoftBudgetReached(
                        (Time.realtimeSinceStartup - goopBaselineInstallTickStarted) * 1000f,
                        GoopBaselineCommitUnitBudgetMs))
                {
                    goopBaselineInstallYield = true;
                    return false;
                }
                GoopBaselineChunk chunk = goopBaselineCommitChunks[goopBaselineCommitChunkIndex];
                if (goopBaselineCommitPartIndex >= chunk.partCount)
                {
                    goopBaselineCommitChunkIndex++;
                    goopBaselineCommitPartIndex = 0;
                    goopBaselineCommitCellIndex = 0;
                    goopBaselineCommitRasterIndex = 0;
                    continue;
                }
                List<GoopCellRecord> partCells = chunk.partCells[goopBaselineCommitPartIndex];
                if (goopBaselineCommitCellIndex >= partCells.Count)
                {
                    goopBaselineCommitPartIndex++;
                    goopBaselineCommitCellIndex = 0;
                    continue;
                }
                GoopCellRecord wire = partCells[goopBaselineCommitCellIndex];
                int rasterIndex = goopBaselineCommitRasterIndex;
                goopBaselineCommitCellIndex++;
                goopBaselineCommitRasterIndex++;
                processed++;
                if ((wire.stateFlags & GoopCellFlags.EmptySlot) != 0) continue;
                goopBaselineCommitClaimed++;
                IntVector2 position = new IntVector2(
                    (chunk.chunkX << 4) + (rasterIndex % GoopBaselineChunkCells),
                    (chunk.chunkY << 4) + ((rasterIndex / GoopBaselineChunkCells) % GoopBaselineChunkCells));
                GoopNativeCell record;
                if (!GoopWireCellToNative(wire, out record))
                {
                    goopBaselineCommitDropped++;
                    continue;
                }
                DeadlyDeadlyGoopManager manager = GoopManagerForClaim(wire.definitionIndex);
                if (manager == null)
                {
                    goopBaselineCommitDropped++;
                    if (goopBaselineInstallDropLogged == 0)
                    {
                        goopBaselineInstallDropLogged++;
                        LogBoth("Goop baseline " + clientGoopBaselineId
                            + " install could not resolve a queued cell (definitionIndex="
                            + wire.definitionIndex + "): the snapshot will not report");
                    }
                    continue;
                }
                EnqueueGoopInstall(position, record, clientGoopBaselineId);
                goopBaselineCommitConverted++;
                Dictionary<IntVector2, float> cells;
                if (!goopBaselineClaim.TryGetValue(manager, out cells))
                {
                    cells = new Dictionary<IntVector2, float>();
                    goopBaselineClaim[manager] = cells;
                }
                if (cells.ContainsKey(position)) continue;
                cells[position] = record.remainingLifespan;
                goopBaselineClaimWanted++;
                HashSet<IntVector2> keep;
                if (!goopBaselineKeep.TryGetValue(manager, out keep))
                {
                    keep = new HashSet<IntVector2>();
                    goopBaselineKeep[manager] = keep;
                }
                keep.Add(position);
            }
            return goopBaselineCommitChunks == null
                || goopBaselineCommitChunkIndex >= goopBaselineCommitChunks.Count;
        }

        private void GoopBaselineCompleteCommit()
        {
            int chunks = goopBaselineCommitChunks == null ? 0 : goopBaselineCommitChunks.Count;
            long claimed = goopBaselineCommitClaimed;
            long converted = goopBaselineCommitConverted;
            long dropped = goopBaselineCommitDropped;
            goopBaselineChunksReceived += chunks;
            clientGoopBaselineParts.Clear();
            clientGoopBaselineReceivedCells = 0;
            clientGoopBaselineHash = goopBaselineCommitAggregate;
            goopBaselineKeepCells = goopBaselineClaimWanted;
            int superseded = DropSupersededGoopInstall(clientGoopBaselineId);
            if (superseded > 0 && goopBaselineSupersededLogged < 8)
            {
                goopBaselineSupersededLogged++;
                LogBoth("Goop baseline " + clientGoopBaselineId + " supersedes " + superseded
                    + " queued cells from older snapshots (queued=" + GoopInstallQueued + ")");
            }
            // S3-01: the snapshot becomes the install ledger's claim.  It joins the bounded
            // "already verified" history only after install *and* report, so a repeated Begin
            // of an unresolved snapshot is processed again instead of being ignored as done.
            clientGoopBaselinePhase = GoopBaselinePhaseInstalling;
            clientGoopBaselineInstallId = clientGoopBaselineId;
            clientGoopBaselineInstallExpected = claimed;
            clientGoopBaselineInstallSeen = 0;
            clientGoopBaselineInstallWritten = 0;
            clientGoopBaselineInstallDropped = dropped;
            clientGoopBaselineInstallWanted = goopBaselineClaimWanted;
            clientGoopBaselineInstallCovered = 0;
            goopBaselineInstallStallLogged = 0;
            goopBaselineManifestSweepIndex = 0;
            goopBaselineInstallStage = GoopBaselineStageManifestSweep;
            LogBoth("Goop baseline " + clientGoopBaselineId + " verified: " + chunks + " chunks, "
                + converted + "/" + claimed + " cells queued for install (queued=" + GoopInstallQueued + ")");
        }

        // Manifest sweep: every registered definition's manager that receives no cell from this
        // snapshot is cleared whole.  H2 (#252b, plan 3.2) keeps the legacy terminal state (A4:
        // the manager's map is empty afterwards and map.Count is verified) but performs the removal
        // through the same sliceable collect/remove API as the R2 claim sweep: keys once per
        // manager, then a bounded step of removes, handing the frame back at the caps.
        // N1: a native exception is contained and turns into the same dropped++ the legacy batch
        // produced (the tick must never propagate it).
        private void GoopBaselineManifestSweepStep()
        {
            if (goopBaselineManifestSweepManager == null && !GoopBaselineManifestSweepNextManager())
            {
                goopBaselineInstallStage = GoopBaselineStageDrain;
                return;
            }
            DeadlyDeadlyGoopManager manager = goopBaselineManifestSweepManager;
            int removed = 0;
            int examined = 0;
            // The legacy authoritative batch ran with the native install flag set, so effects
            // raised by its removals were attributed to the install.  Keep that diag semantics
            // (P2) while the removals themselves go through the stepwise API.
            bool previousApplying = applyingNetworkGoop;
            bool previousInstalling = goopNativeInstalling;
            applyingNetworkGoop = true;
            try
            {
                // The native install flag is only set for the removal calls (N1: any native
                // exception is caught below, never propagated into the tick); the outer finally
                // stays the same single-line guard literal as the R1 write path (N5: exactly 2).
                goopNativeInstalling = true;
                try
                {
                    while (goopBaselineManifestSweepKeyIndex < goopBaselineManifestSweepKeys.Count
                        && !GoopBaselineBudgetMath.SweepStepFull(removed,
                            GoopBaselineManifestSweepRemovesPerStep, examined,
                            GoopBaselineManifestSweepKeysPerStep))
                    {
                        IntVector2 cell = goopBaselineManifestSweepKeys[goopBaselineManifestSweepKeyIndex];
                        goopBaselineManifestSweepKeyIndex++;
                        examined++;
                        if (GoopNativeRemoveCell(manager, cell)) removed++;
                    }
                }
                catch (Exception exception)
                {
                    if (goopBaselineManifestSweepFailures == 0)
                        LogBoth("Goop baseline manifest sweep failed: " + exception.Message);
                    goopBaselineManifestSweepFailures++;
                    // Give up on this manager; the terminal check below records the same drop the
                    // legacy catch-all produced instead of retrying forever.
                    goopBaselineManifestSweepKeyIndex = goopBaselineManifestSweepKeys.Count;
                }
                finally { goopNativeInstalling = previousInstalling; }
            }
            finally { applyingNetworkGoop = previousApplying; }
            goopBaselineManifestSweepKeysScanned += examined;
            goopBaselineManifestSweepRemoved += removed;
            if (goopBaselineManifestSweepKeyIndex < goopBaselineManifestSweepKeys.Count)
            {
                // The step caps were hit before the manager was cleared; the next tick continues.
                goopBaselineInstallYield = true;
                return;
            }
            // N6: when the cap coincides with the last key, finish the manager first (terminal
            // verify + state clear) and only then hand the frame back.
            System.Collections.IDictionary map = GoopNativeCells(manager);
            if (map == null || map.Count != 0) clientGoopBaselineInstallDropped++;
            goopBaselineManifestSweepManager = null;
            goopBaselineManifestSweepKeys = null;
            goopBaselineManifestSweepKeyIndex = 0;
            if (goopBaselineInstallYield) return;
            if (!GoopBaselineManifestSweepNextManager()) goopBaselineInstallStage = GoopBaselineStageDrain;
        }

        // Advances to the next registered definition whose manager is not part of the claim and
        // takes that manager's key list once.  A missing manager keeps the legacy dropped++.
        private bool GoopBaselineManifestSweepNextManager()
        {
            while (goopBaselineManifestSweepIndex < goopDefinitions.Count)
            {
                GoopDefinition definition = goopDefinitions[goopBaselineManifestSweepIndex];
                goopBaselineManifestSweepIndex++;
                if (definition == null) continue;
                DeadlyDeadlyGoopManager manager = DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(definition);
                if (manager == null)
                {
                    clientGoopBaselineInstallDropped++;
                    continue;
                }
                if (goopBaselineClaim != null && goopBaselineClaim.ContainsKey(manager)) continue;
                goopBaselineManifestSweepManager = manager;
                goopBaselineManifestSweepKeys = new List<IntVector2>();
                goopBaselineManifestSweepKeyIndex = 0;
                GoopNativeCollectCells(manager, goopBaselineManifestSweepKeys);
                return true;
            }
            return false;
        }
        // Drain: at most GoopBaselineInstallBatchCells cells, grouped per manager.  The legacy
        // adapter call still runs its per-batch authoritative extras sweep (TODO R2 replaces it
        // with the budgeted Sweep stage); this stage only owns the frame budget and the claim's
        // writeAt bookkeeping.
        private void GoopBaselineDrainStep()
        {
            Dictionary<DeadlyDeadlyGoopManager, List<IntVector2>> positions =
                new Dictionary<DeadlyDeadlyGoopManager, List<IntVector2>>();
            Dictionary<DeadlyDeadlyGoopManager, List<GoopNativeCell>> records =
                new Dictionary<DeadlyDeadlyGoopManager, List<GoopNativeCell>>();
            int cells = 0;
            while (cells < GoopBaselineInstallBatchCells && GoopInstallQueued > 0)
            {
                KeyValuePair<IntVector2, GoopNativeCell> pair =
                    goopBaselineInstall[goopBaselineInstallHead];
                goopBaselineInstallHead++;
                cells++;
                DeadlyDeadlyGoopManager manager = GoopManagerForClaim(pair.Value.definitionIndex);
                if (manager == null)
                {
                    if (goopBaselineClaimId == clientGoopBaselineInstallId)
                        clientGoopBaselineInstallDropped++;
                    continue;
                }
                List<IntVector2> cellList;
                if (!positions.TryGetValue(manager, out cellList))
                {
                    cellList = new List<IntVector2>();
                    positions[manager] = cellList;
                    records[manager] = new List<GoopNativeCell>();
                }
                cellList.Add(pair.Key);
                records[manager].Add(pair.Value);
            }
            int installed = 0;
            foreach (KeyValuePair<DeadlyDeadlyGoopManager, List<IntVector2>> batch in positions)
            {
                HashSet<IntVector2> keep = null;
                if (goopBaselineKeep != null) goopBaselineKeep.TryGetValue(batch.Key, out keep);
                bool previousApplying = applyingNetworkGoop;
                applyingNetworkGoop = true;
                int written;
                try
                {
                    // R2: sweepExtras=false.  The install write path only adds and writes; the
                    // extras are removed by GoopBaselineSweepStep under the same frame budget.
                    written = GoopNativeRestoreBatch(batch.Key, batch.Value, records[batch.Key],
                        true, 0, 0, keep, false);
                }
                finally { applyingNetworkGoop = previousApplying; }
                installed += written;
                clientGoopBaselineInstallSeen += batch.Value.Count;
                if (written > 0) clientGoopBaselineInstallWritten += written;
                goopBaselineTickBatches++;
                goopBaselineTickDrainCells += batch.Value.Count;
                // B4 (plan 4.5): the write is complete when the batch returns, so the natural
                // expiry deadline starts at this instant, not at claim start.
                Dictionary<IntVector2, float> claimed;
                if (goopBaselineClaim != null && goopBaselineClaim.TryGetValue(batch.Key, out claimed))
                {
                    float writeAt = Time.realtimeSinceStartup;
                    if (goopBaselineClaimFirstWriteAt == 0f) goopBaselineClaimFirstWriteAt = writeAt;
                    goopBaselineClaimLastWriteAt = writeAt;
                    for (int i = 0; i < batch.Value.Count; i++)
                    {
                        float value;
                        if (!claimed.TryGetValue(batch.Value[i], out value)) continue;
                        if (value != float.MaxValue) claimed[batch.Value[i]] = writeAt + value;
                    }
                }
                System.Collections.IDictionary verifyMap = GoopNativeCells(batch.Key);
                int verifyCount = verifyMap == null ? 0 : verifyMap.Count;
                goopBaselineVerifyCells += verifyCount;
                if (verifyCount == 0) goopBaselineVerifyEmptyBatches++;
                if (goopBaselineVerifySample.Length == 0 && verifyCount == 0)
                    goopBaselineVerifySample = "manager=" + batch.Key.GetInstanceID()
                        + " batch=" + batch.Value.Count + " resident=0";
            }
            goopBaselineInstalledCells += installed;
            goopBaselineInstalls++;
            if (cells > goopBaselineInstallDrainPeak) goopBaselineInstallDrainPeak = cells;
            CompactGoopInstallQueue();
            if (GoopInstallQueued != 0) return;
            goopBaselineInstallStage = GoopBaselineStageSweep;
        }

        // R2 (plan §3.2): budgeted sweep over the claim managers.  Keys are collected once per
        // manager, then every map position the claim does not hold is removed (128/step).  This
        // is exactly the terminal state of the legacy per-batch authoritative scan (A4): a cell
        // absent from the whole snapshot is removed, a cell any slice wrote is kept.
        private void GoopBaselineSweepStep()
        {
            if (goopBaselineSweepManagers == null)
            {
                goopBaselineSweepManagers = new List<DeadlyDeadlyGoopManager>();
                if (goopBaselineClaim != null)
                    foreach (DeadlyDeadlyGoopManager manager in goopBaselineClaim.Keys)
                        goopBaselineSweepManagers.Add(manager);
                goopBaselineSweepManagerIndex = 0;
                goopBaselineSweepKeyList = null;
                goopBaselineSweepCurrent = null;
            }
            int removed = 0;
            int examined = 0;
            while (removed < GoopBaselineSweepRemovesPerStep && examined < GoopBaselineSweepKeysPerStep)
            {
                if (goopBaselineSweepKeyList == null)
                {
                    if (goopBaselineSweepManagerIndex >= goopBaselineSweepManagers.Count)
                    {
                        goopBaselineSweepManagers = null;
                        GoopBaselineSweepComplete();
                        return;
                    }
                    DeadlyDeadlyGoopManager manager = goopBaselineSweepManagers[goopBaselineSweepManagerIndex];
                    goopBaselineSweepManagerIndex++;
                    if (manager == null || goopBaselineClaim == null
                        || !goopBaselineClaim.ContainsKey(manager)) continue;
                    goopBaselineSweepCurrent = manager;
                    List<IntVector2> keys = new List<IntVector2>();
                    GoopNativeCollectCells(manager, keys);
                    goopBaselineSweepKeyList = keys;
                    goopBaselineSweepKeyIndex = 0;
                    goopBaselineSweepKeys += keys.Count;
                    if (keys.Count > goopBaselineSweepMapPeak) goopBaselineSweepMapPeak = keys.Count;
                }
                Dictionary<IntVector2, float> claimed;
                if (goopBaselineClaim == null || goopBaselineSweepCurrent == null
                    || !goopBaselineClaim.TryGetValue(goopBaselineSweepCurrent, out claimed))
                {
                    goopBaselineSweepKeyList = null;
                    continue;
                }
                while (goopBaselineSweepKeyIndex < goopBaselineSweepKeyList.Count
                    && removed < GoopBaselineSweepRemovesPerStep
                    && examined < GoopBaselineSweepKeysPerStep)
                {
                    IntVector2 cell = goopBaselineSweepKeyList[goopBaselineSweepKeyIndex];
                    goopBaselineSweepKeyIndex++;
                    examined++;
                    if (claimed.ContainsKey(cell)) continue;
                    if (GoopNativeRemoveCell(goopBaselineSweepCurrent, cell))
                    {
                        removed++;
                        goopBaselineSweepRemoves++;
                    }
                }
                if (goopBaselineSweepKeyIndex >= goopBaselineSweepKeyList.Count)
                    goopBaselineSweepKeyList = null;
            }
        }

        private void GoopBaselineSweepComplete()
        {
            goopBaselineSweepCurrent = null;
            goopBaselineSweepKeyList = null;
            // Terminal read (R6-P12): after the sweep the map's occupancy is what the read-back
            // oracle has always reported; the legacy drain swept per batch, same end state.
            goopBaselineFinalCells = 0;
            goopBaselineFinalEmpty = 0;
            goopBaselineFinalSample = string.Empty;
            if (goopBaselineKeep != null)
            {
                foreach (KeyValuePair<DeadlyDeadlyGoopManager, HashSet<IntVector2>> kept in goopBaselineKeep)
                {
                    if (kept.Key == null) continue;
                    System.Collections.IDictionary map = GoopNativeCells(kept.Key);
                    int count = map == null ? 0 : map.Count;
                    goopBaselineFinalCells += count;
                    if (count == 0) goopBaselineFinalEmpty++;
                    if (goopBaselineFinalSample.Length == 0 && count < kept.Value.Count)
                        goopBaselineFinalSample = "manager=" + kept.Key.GetInstanceID()
                            + " kept=" + kept.Value.Count + " resident=" + count;
                }
            }
            goopBaselineInstallStage = GoopBaselineStageCover;
        }

        // Cover: presence-only walk of the claim.  A resident cell is covered; an absent cell
        // whose writeAt+lifespan (+margin) has passed is accepted-expired (natural expiry); any
        // other absent cell is a hole and the snapshot must not report.
        private void GoopBaselineCoverStep()
        {
            if (goopBaselineCoverManagers == null)
            {
                goopBaselineCoverManagers = new List<DeadlyDeadlyGoopManager>();
                foreach (DeadlyDeadlyGoopManager manager in goopBaselineClaim.Keys)
                    goopBaselineCoverManagers.Add(manager);
                goopBaselineCoverManagerIndex = 0;
                goopBaselineCoverCells = null;
                goopBaselineCoverCellIndex = 0;
            }
            int reads = 0;
            while (reads < GoopBaselineCoverageReadsPerStep)
            {
                if (goopBaselineCoverCells == null)
                {
                    if (goopBaselineCoverManagerIndex >= goopBaselineCoverManagers.Count)
                    {
                        goopBaselineInstallStage = GoopBaselineStageReport;
                        return;
                    }
                    DeadlyDeadlyGoopManager manager = goopBaselineCoverManagers[goopBaselineCoverManagerIndex];
                    goopBaselineCoverManagerIndex++;
                    Dictionary<IntVector2, float> claimed;
                    if (manager == null || goopBaselineClaim == null
                        || !goopBaselineClaim.TryGetValue(manager, out claimed)) continue;
                    goopBaselineCoverCells = new List<IntVector2>(claimed.Keys);
                    goopBaselineCoverCellIndex = 0;
                }
                DeadlyDeadlyGoopManager coverManager =
                    goopBaselineCoverManagers[goopBaselineCoverManagerIndex - 1];
                System.Collections.IDictionary map = GoopNativeCells(coverManager);
                if (map == null)
                {
                    // A destroyed manager is a real hole, never a natural expiry (plan 4.5).
                    goopBaselineClaimManagerMissing = true;
                    goopBaselineCoverCells = null;
                    continue;
                }
                Dictionary<IntVector2, float> coverClaim = goopBaselineClaim[coverManager];
                float now = Time.realtimeSinceStartup;
                while (goopBaselineCoverCellIndex < goopBaselineCoverCells.Count
                    && reads < GoopBaselineCoverageReadsPerStep)
                {
                    IntVector2 cell = goopBaselineCoverCells[goopBaselineCoverCellIndex];
                    goopBaselineCoverCellIndex++;
                    reads++;
                    if (map.Contains(cell))
                    {
                        goopBaselineClaimCovered++;
                        continue;
                    }
                    float expireAt;
                    coverClaim.TryGetValue(cell, out expireAt);
                    if (GoopBaselineBudgetMath.Expired(now, expireAt, GoopBaselineExpiryMarginSeconds))
                    {
                        goopBaselineClaimAcceptedExpired++;
                        continue;
                    }
                    // R4 (V3): the cell was claimed, the native map does not hold it, and its
                    // lifespan has not run out - a live op / a native add refusal removed it
                    // dynamically.  Record it instead of turning the whole block into a refusal;
                    // the count is capped in the report gate so a systematic failure still fails.
                    goopBaselineClaimAcceptedRemoved++;
                    if (goopBaselineClaimRemovalsLogged < GoopBaselineRemovalSampleLogs)
                    {
                        goopBaselineClaimRemovalsLogged++;
                        LogBoth("Goop baseline " + clientGoopBaselineId + " accepted-removed pos="
                            + cell.x + "," + cell.y + " expireAt=" + expireAt.ToString("F3")
                            + " now=" + now.ToString("F3")
                            + " writeWindow=" + goopBaselineClaimFirstWriteAt.ToString("F3")
                            + ".." + goopBaselineClaimLastWriteAt.ToString("F3"));
                    }
                    if (goopBaselineClaimHoleSample.Length == 0)
                        goopBaselineClaimHoleSample = "pos=" + cell.x + "," + cell.y
                            + " expireAt=" + expireAt.ToString("F3")
                            + " now=" + now.ToString("F3")
                            + " writeWindow=" + goopBaselineClaimFirstWriteAt.ToString("F3")
                            + ".." + goopBaselineClaimLastWriteAt.ToString("F3");
                }
                if (goopBaselineCoverCellIndex >= goopBaselineCoverCells.Count)
                    goopBaselineCoverCells = null;
            }
            goopBaselineCoverReads += reads;
            if (goopBaselineCoverManagerIndex >= goopBaselineCoverManagers.Count
                && goopBaselineCoverCells == null)
                goopBaselineInstallStage = GoopBaselineStageReport;
        }

        // Report: the only place the install claim is released on success.  A refusal keeps the
        // claim (K2 2) and stops the tick; a new Begin replaces it.  It can never fall back to
        // "empty queue means wanted==covered==0" (A10).
        private void GoopBaselineReportStep()
        {
            bool sameId = goopBaselineClaimId == clientGoopBaselineId
                && goopBaselineClaimId == clientGoopBaselineInstallId;
            long removalCap = GoopBaselineBudgetMath.RemovedCap(goopBaselineClaimWanted);
            goopBaselineClaimRemovalCapExceeded = goopBaselineClaimAcceptedRemoved > removalCap;
            bool claimInstalled = GoopBaselineBudgetMath.ClaimInstalled(sameId,
                clientGoopBaselineInstallDropped, clientGoopBaselineInstallSeen,
                clientGoopBaselineInstallExpected, goopBaselineClaimCovered,
                goopBaselineClaimAcceptedExpired, goopBaselineClaimAcceptedRemoved,
                goopBaselineClaimWanted, goopBaselineClaimManagerMissing);
            clientGoopBaselineInstallWanted = goopBaselineClaimWanted;
            clientGoopBaselineInstallCovered = goopBaselineClaimCovered
                + goopBaselineClaimAcceptedExpired + goopBaselineClaimAcceptedRemoved;
            float writeWindow = goopBaselineClaimLastWriteAt - goopBaselineClaimFirstWriteAt;
            if (writeWindow > goopBaselineExpiryWindowMax) goopBaselineExpiryWindowMax = writeWindow;
            if (!claimInstalled)
            {
                if (goopBaselineInstallStallLogged == 0)
                {
                    goopBaselineInstallStallLogged++;
                    goopBaselineInstallTimeouts++;
                    LogBoth("Goop baseline " + clientGoopBaselineId + " not installed: expected="
                        + clientGoopBaselineInstallExpected + " seen=" + clientGoopBaselineInstallSeen
                        + " written=" + clientGoopBaselineInstallWritten + " dropped="
                        + clientGoopBaselineInstallDropped + " wanted=" + goopBaselineClaimWanted
                        + " covered=" + goopBaselineClaimCovered + " accepted-expired="
                        + goopBaselineClaimAcceptedExpired + " accepted-removed="
                        + goopBaselineClaimAcceptedRemoved + " cap=" + removalCap
                        + (goopBaselineClaimRemovalCapExceeded ? " reason=removal-cap-exceeded" : "")
                        + " unexplained=" + goopBaselineClaimUnexplained
                        + " missing-manager=" + goopBaselineClaimManagerMissing
                        + (goopBaselineClaimHoleSample.Length == 0 ? "" : " hole=" + goopBaselineClaimHoleSample)
                        + " (not reporting it)");
                }
                goopBaselineClaimRefused = true;
                goopBaselineInstallStage = GoopBaselineStageIdle;
                if (!goopBaselineRequested) RequestGoopBaseline("baseline-install");
                return;
            }
            // The baseline is published: report it so the host knows this receiver is at the
            // snapshot, and only then accept live deltas.
            SendWorldPacket(GoopWire.BuildBaselineApplied(clientGoopBaselineId, (ushort)myFloor,
                (int)clientGoopBaselineInstallExpected, clientGoopBaselineHash, ProtocolRevision), manualPeer);
            goopBaselineApplied++;
            goopBaselineAppliedReports++;
            clientGoopBaselineHash = 0;
            PublishGoopBaselineCut(clientGoopBaselineOpCut);
            // The snapshot is the receiver's new ground truth, so the stall counter that drove the
            // escalation starts over with it (the replay bookkeeping has just been abandoned).
            goopRepairStalls = 0;
            goopBaselineAcceptedExpiredTotal += goopBaselineClaimAcceptedExpired;
            goopBaselineAcceptedRemovedTotal += goopBaselineClaimAcceptedRemoved;
            GoopBaselineLogInstallSamples();
            // F1 (minilead R1-fix): "cells" is THIS claim's cell count (the old cumulative
            // counter is kept as cum=), and peak= is this claim's peak install frame.  The
            // ticket already had one misread of the cumulative as a single snapshot (7257).
            LogBoth("Goop baseline " + clientGoopBaselineId + " applied: cells=" + goopBaselineClaimWanted
                + " accepted-expired=" + goopBaselineClaimAcceptedExpired
                + " accepted-removed=" + goopBaselineClaimAcceptedRemoved + " cap=" + removalCap
                + " ticks=" + goopBaselineClaimTicks
                + " peak=" + goopBaselineClaimPeakMs.ToString("F1") + "ms"
                + " window=" + writeWindow.ToString("F3") + "s"
                + " cum=" + goopBaselineInstalledCells);
            // S3-01/S3-03: only now, with the snapshot installed *and* reported, is it
            // "already verified" on this end.  Until this point a repeated Begin is
            // processed again (that is how a re-sent snapshot completes an install that
            // could not finish locally), and the host keeps its copy as long as this
            // peer's transfer is still open.  The floor is deliberately left as it was:
            // it is the reference the chunk floor barrier compares against, and this end
            // is still standing on that floor.
            MarkGoopBaselineVerified(clientGoopBaselineId);
            clientGoopBaselineId = 0;
            clientGoopBaselinePhase = GoopBaselinePhaseIdle;
            clientGoopBaselineChunks = 0;
            clientGoopBaselineAt = 0f;
            goopBaselineProgressAt = 0f;
            ResetGoopBaselineInstallLedger();
            GoopBaselineReleaseClaim();
        }

        // A12/B3: samples are fixed-size and allocation-free; gcDelta comes from the injectable
        // counter so the offline witness can reproduce a GC frame.
        private void GoopBaselineRecordInstallSample(float elapsedMs, int frame, int batches, int cells,
            int extras, int gcDelta)
        {
            if (goopInstallSampleCount < GoopBaselineInstallSamples)
            {
                int index = goopInstallSampleCount++;
                goopInstallSampleMs[index] = elapsedMs;
                goopInstallSampleFrame[index] = frame;
                goopInstallSampleBatches[index] = batches;
                goopInstallSampleCells[index] = cells;
                goopInstallSampleExtras[index] = extras;
                goopInstallSampleGc[index] = (byte)(gcDelta <= 0 ? 0 : (gcDelta > 255 ? 255 : gcDelta));
                int bucket = (int)(elapsedMs / GoopBaselineInstallBucketMs);
                if (bucket < 0) bucket = 0;
                if (bucket >= GoopBaselineInstallBuckets) bucket = GoopBaselineInstallBuckets - 1;
                goopInstallClaimBuckets[bucket]++;
            }
            if (gcDelta > 0) goopInstallGcFrames++;
        }

        private void GoopBaselineLogInstallSamples()
        {
            int count = goopInstallSampleCount;
            if (count <= 0) return;
            for (int i = 0; i < count; i++) goopInstallSampleSort[i] = goopInstallSampleMs[i];
            Array.Sort(goopInstallSampleSort, 0, count);
            int over5 = 0, over8 = 0, over16 = 0, over50 = 0, over100 = 0;
            for (int i = 0; i < count; i++)
            {
                float sample = goopInstallSampleSort[i];
                if (sample > 5f) over5++;
                if (sample > 8f) over8++;
                if (sample > 16f) over16++;
                if (sample > 50f) over50++;
                if (sample > 100f) over100++;
            }
            // F2 (minilead R1-fix): nearest-rank quantiles, ceil(q*n)-1, instead of a floor
            // index that biases p95/p99 downward on small sample counts.
            int p95Index = (int)Math.Ceiling(count * 0.95f) - 1;
            if (p95Index < 0) p95Index = 0;
            int p99Index = (int)Math.Ceiling(count * 0.99f) - 1;
            if (p99Index < 0) p99Index = 0;
            LogBoth("Goop baseline " + clientGoopBaselineId + " install frames: n=" + count
                + " p50=" + goopInstallSampleSort[count / 2].ToString("F2")
                + " p95=" + goopInstallSampleSort[p95Index].ToString("F2")
                + " p99=" + goopInstallSampleSort[p99Index].ToString("F2")
                + " max=" + goopInstallSampleSort[count - 1].ToString("F2")
                + " >5=" + over5 + " >8=" + over8 + " >16=" + over16
                + " >50=" + over50 + " >100=" + over100
                + " gcf=" + goopInstallGcFrames
                + " overshoots=" + goopInstallBudgetOvershoots);
            int logged = 0;
            for (int i = 0; i < count && logged < GoopBaselineInstallSampleLogs; i++, logged++)
                LogBoth("Goop baseline " + clientGoopBaselineId + " install frame "
                    + goopInstallSampleFrame[i] + ":" + goopInstallSampleMs[i].ToString("F2")
                    + "ms batches=" + goopInstallSampleBatches[i] + " cells=" + goopInstallSampleCells[i]
                    + " extras=" + goopInstallSampleExtras[i] + " gc=" + goopInstallSampleGc[i]);
            for (int i = 0; i < GoopBaselineInstallBuckets; i++)
                goopInstallRunBuckets[i] += goopInstallClaimBuckets[i];
        }

        // A12: indirection so the offline witness can simulate a GC delta; the product version
        // is the same collection counter AllocAttribution/GapHooks already use.
        private static int GoopBaselineGcCount()
        {
            return GC.CollectionCount(0);
        }

        private void HandleGoopBaselineApplied(byte[] packet, PeerHandle from)
        {
            uint baselineId, aggregate;
            ushort floor;
            int cells;
            GoopWireError error;
            if (!GoopWire.ValidateBaselineApplied(packet, ProtocolRevision, out baselineId, out floor, out cells,
                out aggregate, out error))
            {
                goopBaselineShapeRejects++;
                return;
            }
            goopBaselineAppliedReports++;
            // R6-P03 (plan 9.6): "no half-baseline Ready".  A receiver publishes
            // its baseline only after every part verified against the aggregate
            // it was sent, so the host can check the report against the baselines
            // it actually sent: an aggregate that does not match a known id is a
            // half or bogus install claim and is counted instead of accepted.
            uint known;
            bool verified = false;
            if (!goopBaselineSentAggregates.TryGetValue(baselineId, out known))
            {
                goopBaselineHalfReadyRejects++;
            }
            else if (known != aggregate)
            {
                goopBaselineHalfReadyRejects++;
            }
            else
            {
                goopBaselineVerifiedReports++;
                verified = true;
            }
            // P4 (plan 10.3): the second layer of the budget release.  A verified report is the
            // transfer's install confirmation, so retiring the sender-side window happens here and
            // not when the last datagram was handed to the SDK - that split is what keeps "sent"
            // apart from "installed".  A report from a peer that has no transfer, or one whose
            // transfer was already superseded, is counted by the tracker as stale and moves nothing.
            if (verified && baselineTransfers != null)
            {
                Peer reporter;
                if (peers.TryGetValue(from, out reporter) && reporter != null)
                {
                    if (floor == GoopTransferFloor && baselineTransfers.NoteApplied(from,
                        BaselineStreamPeer(reporter), baselineId, floor))
                    {
                        goopBaselineRetiredReports++;
                        // S3-03: nobody needs this snapshot's confirmation credit any more.
                        // While the transfer is still live (another peer has not reported, or
                        // the retire window is still running) this is a no-op and the hash
                        // stays; once it is gone the entry is dropped here instead of
                        // lingering until the bounded history pushes it out.
                        ReleaseSentBaselineAggregate(baselineId);
                    }
                }
            }
            // What the receiver says it installed: recorded so a run can compare
            // the host's aggregate with what every role reported.
            goopBaselineLastAppliedHash = aggregate;
            goopBaselineLastAppliedCells = cells;
            goopBaselineLastAppliedSlot = baselineId;
            goopBaselineLastAppliedFloor = floor;
        }

        // The aggregates of the baselines this host sent, bounded like the other
        // retransmission windows (a report for anything older is simply not a
        // match for the current run anymore).
        private readonly Dictionary<uint, uint> goopBaselineSentAggregates = new Dictionary<uint, uint>();
        private readonly List<uint> goopBaselineSentOrder = new List<uint>();
        private const int GoopBaselineSentHistory = 8;

        private void RememberSentBaselineAggregate(uint baselineId, uint aggregate)
        {
            if (!goopBaselineSentAggregates.ContainsKey(baselineId))
            {
                goopBaselineSentOrder.Add(baselineId);
                // S3-03: eviction must not take the snapshot recorded here (the report about
                // to arrive is validated against this very entry) nor any snapshot whose
                // transfer is still live: those are the only reports the 30s credit is for.
                // The history stays bounded because live transfers are bounded by the
                // governor's stream peers, so at most that many entries are held back.
                PruneSentBaselineAggregates(baselineId);
            }
            goopBaselineSentAggregates[baselineId] = aggregate;
        }

        private uint goopBaselineLastAppliedHash;
        private int goopBaselineLastAppliedCells;
        private uint goopBaselineLastAppliedSlot;
        private int goopBaselineLastAppliedFloor;

        // Queued cells are `Count - head`; everything at or below the head has been handed to the
        // native adapter already.
        private int GoopInstallQueued { get { return goopBaselineInstall.Count - goopBaselineInstallHead; } }

        // Amortised compaction: one O(n) pass per `head` consumed cells instead of one memmove per
        // cell.  The threshold keeps the wasted front small relative to the live part.
        private void CompactGoopInstallQueue()
        {
            if (goopBaselineInstallHead < 256) return;
            if (goopBaselineInstallHead * 2 < goopBaselineInstall.Count) return;
            goopBaselineInstall.RemoveRange(0, goopBaselineInstallHead);
            goopBaselineInstallBaseline.RemoveRange(0, goopBaselineInstallHead);
            goopBaselineInstallHead = 0;
        }

        private void EnqueueGoopInstall(IntVector2 position, GoopNativeCell record, uint baselineId)
        {
            goopBaselineInstall.Add(new KeyValuePair<IntVector2, GoopNativeCell>(position, record));
            goopBaselineInstallBaseline.Add(baselineId);
            if (GoopInstallQueued > goopBaselineInstallPeak) goopBaselineInstallPeak = GoopInstallQueued;
        }

        // Drop every still-queued cell that came from a snapshot older than `keepId`.  The newer
        // snapshot is authoritative for the whole floor, so those cells are not merely redundant - if
        // they were installed after it they would write older state on top of newer.  The queue is in
        // arrival order, so one linear compaction pass is enough.
        //
        // Measured without this (run `20260920-235241-355`, same build as the passing one): 37
        // verified snapshots queued ~1.5k cells each while the drain was suspended for the floor's
        // start, the queue ended at 68,964 cells, and the frames in which the drain reopened were
        // dominated by `RemoveAt(0)` memmoves - the client's p95 was 76-79 ms there and <= 38.6 ms
        // (p99) in the run that ended with 0-3.9k queued.
        private int DropSupersededGoopInstall(uint keepId)
        {
            int write = goopBaselineInstallHead;
            for (int read = goopBaselineInstallHead; read < goopBaselineInstall.Count; read++)
            {
                if (goopBaselineInstallBaseline[read] < keepId) continue;
                if (write != read)
                {
                    goopBaselineInstall[write] = goopBaselineInstall[read];
                    goopBaselineInstallBaseline[write] = goopBaselineInstallBaseline[read];
                }
                write++;
            }
            int dropped = goopBaselineInstall.Count - write;
            if (dropped > 0)
            {
                goopBaselineInstall.RemoveRange(write, dropped);
                goopBaselineInstallBaseline.RemoveRange(write, dropped);
                goopBaselineInstallSuperseded += dropped;
            }
            return dropped;
        }

        private string DescribeGoopBaseline()
        {
            return "gb=" + goopBaselinesSent + ":epn" + goopEpochIndex
                + ":req" + goopBaselineRequestServed + ":cells" + goopBaselineCellsSent
                + ":ch" + goopBaselineChunksSent + ":pt" + goopBaselinePartsSent + "/" + goopBaselinePartsReceived
                + ":rc" + goopBaselineChunksReceived + ":ah" + goopBaselineAggregateRejects
                + ":mc" + goopBaselineMissingChunks
                + ":hs" + goopChunkHandlerSeen + ":ds" + goopChunkDispatchSeen
                + ":pcm" + goopChunkPartCountMismatch + ":pir" + goopChunkPartIndexReject
                + ":dup" + goopChunkDuplicateParts
                + ":pd" + goopChunkPumpDeferred + ":bd" + goopChunkBacklogDrops
                + ":lo" + goopChunkPumpLeftover + "/" + pumpLeftoverPeak + "f" + pumpFramesWithLeftover
                + ":rb" + receiveBufferBytes
                + ":uw" + unwrappedGoopChunkDrops + "/" + unwrappedGoopBeginDrops + "/" + unwrappedGoopEndDrops
                + "/" + unwrappedWorldDrops
                + ":iv" + PerfInvalidCount(MsgGoopChunk) + "/" + PerfInvalidCount(MsgWorldEnvelope)
                + ":rd" + goopChunkReadFromSocket + "->" + goopChunkHandedToPacket
                + ":sm" + srcMismatch + "/" + srcMismatchChunk + "/" + envSrcMismatch + "/" + envSrcMismatchChunk
                + ":fl" + envFloorRejectsChunk
                + ":env" + envChunkToDispatch + ":hwp" + hwpChunkEntered
                + ":irb" + goopBaselineVerifyCells + "/" + goopBaselineVerifyEmptyBatches
                + ":irs" + (goopBaselineVerifySample.Length == 0 ? "-" : goopBaselineVerifySample)
                + ":kc" + goopBaselineKeepCells
                + ":fin" + goopBaselineFinalCells + "/" + goopBaselineFinalEmpty
                + ":fins" + (goopBaselineFinalSample.Length == 0 ? "-" : goopBaselineFinalSample)
                + ":ep" + envChunkEpochRejectsEver + "/" + envBeginEpochRejectsEver + "/" + envEndEpochRejectsEver
                + ":wr" + envChunkWireRejectsEver + ":fr" + envChunkFloorRejectsEver
                + "/" + envBeginFloorRejectsEver + "/" + envEndFloorRejectsEver
                + ":st" + goopBaselineStaleDrops + ":sh" + goopBaselineShapeRejects
                + ":in" + goopBaselineInstalls + ":ic" + goopBaselineInstalledCells
                + ":ap" + goopBaselineApplied + ":rp" + goopBaselineAppliedReports
                + ":rsv" + goopBaselineReserves
                + ":ri" + goopBaselineRepeatsIgnored
                // P4 (plan 10.2/10.3): the transfer layer's own evidence - refusals per peer
                // (per-peer cap, not-yet-installed credit or the global window), transfers suspended
                // by a dead connection, receipts that retired a peer's window, and snapshots dropped
                // because the receiver's floor moved out from under them.
                + ":tref" + goopBaselineTransfersRefused
                + ":tsus" + goopBaselineTransfersSuspended
                + ":tret" + goopBaselineRetiredReports
                + ":tfb" + goopBaselineFloorBarrier
                // P0-1 diag: "verified but not yet applied" is published explicitly, plus the
                // live install-queue depth and the backpressure refusals.  Before this the gap
                // had to be inferred from :vr vs :ap and the queue depth was invisible.
                + ":va" + (goopBaselineVerifiedReports - goopBaselineAppliedReports)
                + ":qc" + GoopInstallQueued
                + ":qpk" + goopBaselineInstallPeak + ":qsk" + goopBaselineInstallSuperseded
                + ":qdr" + goopBaselineInstallDrainPeak
                + ":bp" + goopBaselineBackpressureRejects
                + ":at" + goopBaselineAssemblyTimeouts
                + ":od" + goopBaselineOutboxDeferred
                // 跨轮可比口径（用户裁定采纳）：`:od` 是**发送侧**被工作预算推迟的次数，`opeak` 是发送侧
                // outbox 的积压**峰值字节**，`bod` 是"因被更新的 cut 取代而在发送端就作废的包数"。
                // `:st`（staleDrops）不再是成功信号：作废包在发送端就被扔掉，风暴跑里它同样是 0，
                // 所以"作废真的生效"只有 `bod` 能证明（`DropSupersededBaselineOutbox`）。
                + ":opeak" + goopBaselineOutboxPeak + ":bod" + goopBaselineOutboxDropped
                + ":vr" + goopBaselineVerifiedReports
                + ":hr" + goopBaselineHalfReadyRejects
                + ":cf" + goopBaselineCutFresh + ":bm" + goopBaselineCutPeakMs.ToString("F1")
                + ":rrf" + goopBaselineRoomFallbacks
                // H2 (#252b): per-claim manifest-sweep work.  :ex / :installs no longer include
                // these removals (they used to ride the legacy authoritative batch); :msk/:msr do.
                + ":msk" + goopBaselineManifestSweepKeysScanned + ":msr" + goopBaselineManifestSweepRemoved
                + ":eg" + goopBaselineAcceptedExpiredTotal + ":ew" + goopBaselineExpiryWindowMax.ToString("F3")
                + ":er" + goopBaselineClaimAcceptedRemoved + ":ers" + goopBaselineAcceptedRemovedTotal
                + ":eq" + goopBaselineClaimWanted + ":eqm" + goopBaselineClaimMaxTicks
                + ":swk" + goopBaselineSweepKeys + ":swr" + goopBaselineSweepRemoves
                + ":swm" + goopBaselineSweepMapPeak
                + ":it" + goopBaselineInstallTicksTotal + ":gcf" + goopInstallGcFrames
                + ":ib" + goopInstallBudgetOvershoots
                + ":ms" + goopBaselinePeakChunkMs.ToString("F1");
        }
    }
}
