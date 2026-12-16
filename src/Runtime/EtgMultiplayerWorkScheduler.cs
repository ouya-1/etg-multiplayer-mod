using System;
using System.Collections.Generic;
using System.Text;

namespace EtgMultiplayer
{
    internal sealed class PendingCreationQueue<TKey, TValue>
    {
        private readonly LinkedList<KeyValuePair<TKey, TValue>> order = new LinkedList<KeyValuePair<TKey, TValue>>();
        private readonly Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>> entries =
            new Dictionary<TKey, LinkedListNode<KeyValuePair<TKey, TValue>>>();

        public int Count { get { return entries.Count; } }

        public bool ContainsKey(TKey key) { return entries.ContainsKey(key); }

        public bool TryGetValue(TKey key, out TValue value)
        {
            LinkedListNode<KeyValuePair<TKey, TValue>> node;
            bool found = entries.TryGetValue(key, out node);
            value = found ? node.Value.Value : default(TValue);
            return found;
        }

        public bool Set(TKey key, TValue value)
        {
            var entry = new KeyValuePair<TKey, TValue>(key, value);
            LinkedListNode<KeyValuePair<TKey, TValue>> node;
            if (entries.TryGetValue(key, out node))
            {
                node.Value = entry;
                return false;
            }
            entries.Add(key, order.AddLast(entry));
            return true;
        }

        public bool TryPeek(out KeyValuePair<TKey, TValue> entry)
        {
            var head = order.First;
            entry = head == null ? default(KeyValuePair<TKey, TValue>) : head.Value;
            return head != null;
        }

        public void Remove(TKey key)
        {
            LinkedListNode<KeyValuePair<TKey, TValue>> node;
            if (!entries.TryGetValue(key, out node)) return;
            entries.Remove(key);
            order.Remove(node);
        }

        public void Clear()
        {
            entries.Clear();
            order.Clear();
        }
    }

    // R6 (plan 9.1/9.2/9.4 step 1): one work governor for a whole plugin frame.
    //
    // The review that opened R6 found two measurement defects rather than only a
    // missing cap: phase times were reported as a plain sum (nested intervals
    // double counted), and the "2ms budget" was re-armed inside each Tick, so a
    // frame could spend an unbounded number of budgets and still report zero
    // violations.  This class fixes the accounting itself:
    //   * every frame has an id, and every interval is entered/exited against it;
    //   * nested intervals contribute their duration once to the union and their
    //     own (non-overlapping) time to the exclusive total, so a phase that
    //     contains another phase cannot inflate either number;
    //   * the budget is charged by the union of measured work for the frame, so
    //     no consumer can re-arm it;
    //   * the time a frame spends outside measured work is published as unknown
    //     instead of being presented as "the mod was idle";
    //   * work a consumer refuses because the frame has no budget left is
    //     counted as deferred (retryable) or unschedulable (a native call that
    //     cannot be split - plan 9.4 step 5).
    //
    // Frame/phase clocks, reservations and stream ages use milliseconds.
    // Only the peer-pending byte APIs explicitly named nowSeconds use seconds.
    // The class is free of Unity types on purpose: the offline contract case
    // drives it directly, and the live code publishes the same numbers.
    public sealed class FrameWorkGovernor
    {
        public const double SoftBudgetMs = 2.0;
        public const double BurstBudgetMs = 4.0;

        // Initial reserve shares (plan 9.4 step 2).  They are reported and
        // compared against the frame's own measured union; idle shares can be
        // borrowed by anyone, which is why the frame-level budget is the real
        // gate and a share overrun is recorded as information.
        public const int PhaseReceive = 0;
        public const int PhaseAdmission = 1;
        public const int PhaseControl = 2;
        public const int PhaseBusiness = 3;
        public const int PhaseCreate = 4;
        public const int PhaseState = 5;
        public const int PhaseMesh = 6;
        public const int PhaseIndex = 7;
        public const int PhaseRetirement = 8;
        public const int PhaseOther = 9;
        public const int PhaseCount = 10;

        private static readonly string[] PhaseNames = new string[]
        {
            "receive", "admission", "control", "business", "create", "state", "mesh", "index", "retirement", "other"
        };
        private static readonly double[] PhaseSharesMs = new double[]
        {
            0.30, 0.30, 0.45, 0.45, 0.55, 0.55, 0.55, 0.55, 0.15, 0.30
        };

        private struct Interval
        {
            public int phase;
            public double start;
            public double childUnion;
        }

        private readonly Interval[] stack = new Interval[64];
        private int depth;
        private readonly int[] phaseDepth = new int[PhaseCount];
        private readonly double[] phaseUnionMs = new double[PhaseCount];
        private readonly double[] phaseExclusiveMs = new double[PhaseCount];
        private readonly double[] phaseMaxFrameMs = new double[PhaseCount];
        private readonly long[] phaseOverBudget = new long[PhaseCount];
        private readonly double[] framePhaseUnion = new double[PhaseCount];
        private readonly double[] framePhaseExclusive = new double[PhaseCount];

        private uint frameId;
        private double frameTopUnionMs;
        private double frameNestedTotalMs;
        private double frameRealMs;
        private bool frameOpen;

        private long frames;
        private long overBudgetFrames;
        private long burstFrames;
        private long explainedOverFrames;
        private long stackOverflows;
        private long deferredCount;
        private long unschedulableCount;
        private double lastUnionMs;
        private double maxUnionMs;
        private double lastUnknownMs;
        private double maxUnknownMs;
        private double maxFrameMs;
        private double totalUnionMs;
        private double totalUnknownMs;
        private string lastOverBudgetPhase = "";
        private double lastOverBudgetMs;

        // Enemy creation is limited to one queued birth per frame. Projectile bursts use measured
        // frame headroom; this count is only the zero-cost/faulty-clock guard.
        // g73's fixed eight replicas/frame delayed a 512-shot wave by one second.
        public const int CreateClassEnemy = 0;
        public const int CreateClassProjectile = 1;
        public const int ProjectileCreateMinimumPerFrame = 12;
        public const int CreateClassCount = 2;
        private static readonly int[] CreateQuota = new int[] { 1, 128 };
        private readonly int[] createUsed = new int[CreateClassCount];
        private readonly int[] createPeakPerFrame = new int[CreateClassCount];
        private readonly long[] createGranted = new long[CreateClassCount];
        private readonly long[] createDeferredItems = new long[CreateClassCount];
        private double projectileCreateEstimateMs = 0.10;

        // R6-P03 (plan 9.3 "Control/terminal fence" + "Bulk baseline", 9.4 step
        // 2/4/5): the reserve shares above were published but nothing could
        // reserve against them, so a bulk transfer (descriptor catalog, goop
        // baseline) could take a whole frame and defer control work with it.
        // Two classes, deliberately small:
        //   * control work fits inside its own share and is exempt from the
        //     frame budget, so an ACK or a terminal answer is never deferred
        //     because a baseline is in flight;
        //   * bulk work may only spend what is left AFTER the control share is
        //     kept aside, and is guaranteed service at least once per
        //     BulkServiceWindowFrames, so a long transfer is pushed back but
        //     never stalled (step 4's credit rule in its first measurable form).
        // A consumer reserves with an estimate and settles with the measured
        // cost; the estimate adapts to the measurements (step 5) instead of
        // trusting a constant.
        public const int WorkClassControl = 0;
        public const int WorkClassBulk = 1;
        // R6-P12 (plan 9.3 "Bulk baseline": credit flow control BELOW live critical
        // but with a minimum service share): the goop cell baseline is floor state a
        // receiver cannot work without, and as anonymous bulk it was refused 3975
        // times in one T06 case (207 parts sent, 5 delivered, install never
        // happened).  It gets its own reserved share instead: the drain may spend the
        // baseline share even when bulk and the frame budget are exhausted, which is
        // exactly "a minimum service share" made mechanical.
        public const int WorkClassBaseline = 2;
        public const int WorkClassCount = 3;
        public const int BulkServiceWindowFrames = 20;
        // Measured calibration (plan 9.4 step 2: the numbers are measured, not
        // assumed).  One chunk datagram (build + wrap + send) costs 0.02-0.03ms, so
        // the starting points were ineffective: 0.60ms never refused anything
        // (55 chunks, 0 deferrals) and 0.10ms still allowed a whole 3-chunk table in
        // one frame.  0.05ms ships 1-2 chunks per frame, which is progress, and is
        // the first value at which a multi-chunk transfer really meets the class
        // limit.  The plan's byte-window (4MiB) is the eventual bulk gate; this is
        // the credit rule's measured first form.
        public const double BulkSoftShareMs = 0.05;
        // Measured starting point like the other shares (9.4 step 2): one baseline
        // datagram costs 0.02-0.03ms, so 0.10ms ships 3-5 datagrams per frame and an
        // 11-datagram baseline completes in ~3 frames instead of never.
        public const double BaselineSoftShareMs = 0.10;
        private static readonly string[] WorkClassNames = new string[] { "control", "bulk", "baseline" };
        // Control's share is the plan's control/business reserve; bulk has no plan
        // number yet, so its soft share is a measured starting point like the
        // creation quotas (9.4 step 2: measure, do not assume).
        private static readonly double[] WorkClassShareMs = new double[] { 0.45, BulkSoftShareMs, BaselineSoftShareMs };
        private const double WorkEstimateFloorMs = 0.01;
        private readonly double[] workUsedMs = new double[WorkClassCount];
        private readonly long[] workGranted = new long[WorkClassCount];
        private readonly double[] workGrantedMs = new double[WorkClassCount];
        private readonly long[] workDeferred = new long[WorkClassCount];
        private readonly long[] workOverdueGrants = new long[WorkClassCount];
        private readonly double[] workEstimateMs = new double[WorkClassCount];
        private readonly long[] workEstimateOutliers = new long[WorkClassCount];
        private readonly double[] workSettleAbsMs = new double[WorkClassCount];
        private long bulkDeferredThisFrame;
        private long bulkLastServedFrame;
        private long bulkStarvedFrames;
        private long controlServedWhileBulkDeferred;

        // R6-P10 (plan 9.4 step 4 and step 8): per-(class, peer) streams.
        // A per-peer consumer (the descriptor catalog is unicast per peer) has a
        // queue whose head is the only schedulable item - a stream's transaction
        // order may never be crossed - so fairness has to be decided *between*
        // streams, not inside one.  Each stream carries a finite deficit credit
        // (accrued while it was deferred, spent when it is served, capped) and the
        // earliest time its head started waiting; the age drives two escalation
        // thresholds, and an urgent stream may spend beyond the class's soft share
        // (never beyond the frame headroom), so "the slow peer eventually wins a
        // frame slot" is a mechanism instead of an emergent property.  The arrival
        // time is preserved across re-registration (step 8): requeueing a head must
        // not make a backlog look younger than it is.
        public const int WorkStreamPeers = 8;
        public const double StreamElevateWaitMs = 50.0;
        public const double StreamUrgentWaitMs = 150.0;
        // A stream that stops being refreshed (the peer stopped asking, its transfer
        // died) must stop outranking live streams: beyond this age it no longer
        // blocks anyone, and its wait is no longer reported as a live wait.
        public const double StreamStaleMs = 2000.0;
        public const int MaxStreamCredit = 8;
        private const int StreamCount = WorkClassCount * WorkStreamPeers;
        private readonly bool[] streamReady = new bool[StreamCount];
        private readonly double[] streamWaitSince = new double[StreamCount];
        private readonly double[] streamLastSeenMs = new double[StreamCount];
        private readonly int[] streamCredit = new int[StreamCount];
        private readonly long[] streamGrants = new long[StreamCount];
        private readonly long[] streamDeferred = new long[StreamCount];
        private readonly long[] streamElevatedGrants = new long[StreamCount];
        private readonly long[] streamUrgentGrants = new long[StreamCount];
        private readonly long[] streamRefusals = new long[StreamCount];
        private readonly double[] streamMaxWaitMs = new double[StreamCount];
        private long workBaselineUrgentOverShare;
        private long streamStarvedWaits;
        private long streamUrgentGrantsTotal;

        // R6-P11 (plan 9.3 "Bulk baseline"): the plan asks for a global 4MiB window
        // as the starting point, plus an explicit total cap per transfer.  Before
        // this, the class share bounded what left *per frame* but nothing bounded
        // what could be *queued*: a producer could pile a whole transfer into its
        // own queue and no counter said how big it had become.  The window is
        // enforced at the producer's begin point (a transfer that cannot fit is
        // refused and retried by the requester) and the peak is published, so the
        // starting value is checked against real traffic instead of assumed.
        public const long BulkWindowBytes = 4L * 1024 * 1024;
        public const long MaxBulkTransferBytes = 4L * 1024 * 1024;
        private long bulkPendingBytes;
        private long bulkPendingPeak;
        private long bulkTransferRejects;
        private long bulkWindowViolations;
        private long bulkTransfersDone;
        private long bulkTransfersStarted;

        // P4 §10.2（三条约束里的第一条）：**每 peer** 的本地待提交字节账。这份
        // vendored SDK 没有 `m_cbSendBufferSize`（查不到发送缓冲大小），所以"这条连接还有
        // 多少字节没交给运行时"只能在这里记。索引与 stream 表同源（业务侧的分片编号 =
        // assignedSlot），这样慢客户端的积压只压它自己，不牵连别人的 Control/State。
        //   * 128KiB 暂停线、64KiB 恢复线：带滞后，否则判定会在阈值上来回抖；
        //   * 256KiB 硬上限：调用方**不再接收**新字节（数据留在它自己的游标上重试）——
        //     "到上限就停止加 bulk"因此是机制而不是愿望；先收下再丢是方案明令禁止的那一种。
        public const long PeerPendingPauseBytes = 131072;
        public const long PeerPendingResumeBytes = 65536;
        public const long PeerPendingHardCapBytes = 262144;
        private readonly long[] peerPendingBytes = new long[WorkStreamPeers];
        private readonly double[] peerPendingSinceSeconds = new double[WorkStreamPeers];
        private readonly bool[] peerPendingPaused = new bool[WorkStreamPeers];
        private readonly long[] peerPendingPeakBytes = new long[WorkStreamPeers];
        private readonly long[] peerPendingRefusals = new long[WorkStreamPeers];
        private readonly long[] peerPendingReleases = new long[WorkStreamPeers];
        private long peerPendingIndexViolations;
        private long peerPendingReleaseViolations;

        public bool Enabled = true;

        public uint FrameId { get { return frameId; } }
        public long Frames { get { return frames; } }
        public long OverBudgetFrames { get { return overBudgetFrames; } }
        public long BurstFrames { get { return burstFrames; } }
        public long ExplainedOverFrames { get { return explainedOverFrames; } }
        public long DeferredCount { get { return deferredCount; } }
        public long UnschedulableCount { get { return unschedulableCount; } }
        public long StackOverflows { get { return stackOverflows; } }
        public double LastUnionMs { get { return lastUnionMs; } }
        public double MaxUnionMs { get { return maxUnionMs; } }
        public double LastUnknownMs { get { return lastUnknownMs; } }
        public double MaxUnknownMs { get { return maxUnknownMs; } }
        public double MaxFrameMs { get { return maxFrameMs; } }
        public double NestedTotalMs { get { return frameNestedTotalMs; } }
        public string LastOverBudgetPhase { get { return lastOverBudgetPhase; } }

        // Budget left in this frame, charged by measured union (never re-armed
        // inside a frame).  A consumer that cannot fit its next step must defer
        // it rather than start and be clipped.  The caller supplies the same
        // clock it passes to Enter/Exit.
        public double RemainingMsAt(double now)
        {
            double used = frameTopUnionMs;
            if (frameOpen && depth > 0)
            {
                double open = now - stack[0].start;
                if (open > 0.0) used += open;
            }
            double left = BurstBudgetMs - used;
            return left < 0.0 ? 0.0 : left;
        }

        public void Reset()
        {
            depth = 0;
            frameOpen = false;
            frameTopUnionMs = 0.0;
            frameNestedTotalMs = 0.0;
            projectileCreateEstimateMs = 0.10;
            frameRealMs = 0.0;
            frames = 0;
            overBudgetFrames = 0;
            burstFrames = 0;
            explainedOverFrames = 0;
            stackOverflows = 0;
            deferredCount = 0;
            unschedulableCount = 0;
            lastUnionMs = 0.0;
            maxUnionMs = 0.0;
            lastUnknownMs = 0.0;
            maxUnknownMs = 0.0;
            maxFrameMs = 0.0;
            totalUnionMs = 0.0;
            totalUnknownMs = 0.0;
            lastOverBudgetPhase = "";
            lastOverBudgetMs = 0.0;
            for (int i = 0; i < CreateClassCount; i++)
            {
                createUsed[i] = 0;
                createPeakPerFrame[i] = 0;
                createGranted[i] = 0;
                createDeferredItems[i] = 0;
            }
            for (int i = 0; i < WorkClassCount; i++)
            {
                workUsedMs[i] = 0.0;
                workGranted[i] = 0;
                workGrantedMs[i] = 0.0;
                workDeferred[i] = 0;
                workOverdueGrants[i] = 0;
                workEstimateMs[i] = 0.0;
                workSettleAbsMs[i] = 0.0;
                workEstimateOutliers[i] = 0;
            }
            bulkDeferredThisFrame = 0;
            bulkLastServedFrame = 0;
            bulkStarvedFrames = 0;
            controlServedWhileBulkDeferred = 0;
            for (int i = 0; i < StreamCount; i++)
            {
                streamReady[i] = false;
                streamWaitSince[i] = 0.0;
                streamLastSeenMs[i] = 0.0;
                streamCredit[i] = 0;
                streamGrants[i] = 0;
                streamDeferred[i] = 0;
                streamElevatedGrants[i] = 0;
                streamUrgentGrants[i] = 0;
                streamRefusals[i] = 0;
                streamMaxWaitMs[i] = 0.0;
            }
            workBaselineUrgentOverShare = 0;
            streamStarvedWaits = 0;
            streamUrgentGrantsTotal = 0;
            bulkPendingBytes = 0;
            bulkPendingPeak = 0;
            bulkTransferRejects = 0;
            bulkWindowViolations = 0;
            bulkTransfersDone = 0;
            bulkTransfersStarted = 0;
            for (int i = 0; i < PhaseCount; i++)
            {
                phaseDepth[i] = 0;
                phaseUnionMs[i] = 0.0;
                phaseExclusiveMs[i] = 0.0;
                phaseMaxFrameMs[i] = 0.0;
                phaseOverBudget[i] = 0;
                framePhaseUnion[i] = 0.0;
                framePhaseExclusive[i] = 0.0;
            }
        }

        public void BeginFrame(double now)
        {
            if (!Enabled) return;
            frameId++;
            frameOpen = true;
            depth = 0;
            frameTopUnionMs = 0.0;
            frameNestedTotalMs = 0.0;
            frameRealMs = 0.0;
            bulkDeferredThisFrame = 0;
            for (int i = 0; i < WorkClassCount; i++) workUsedMs[i] = 0.0;
            for (int i = 0; i < PhaseCount; i++)
            {
                framePhaseUnion[i] = 0.0;
                framePhaseExclusive[i] = 0.0;
                phaseDepth[i] = 0;
            }
            // Re-arm the per-frame creation quota here, not only in EndFrame: the
            // Update() frame in src/EtgMultiplayerMod.cs is not fenced, so a frame
            // that ends early never reaches EndFrame, and its spent quota would be
            // charged to the next frame.  See
            // docs/current/issue8-dsh-clock-budget-review-20261013.md.
            PublishCreatePeakAndRearm();
        }

        // Publishes the frame's creation peak and re-arms the quota.  EndFrame (the
        // normal close) and BeginFrame (a frame that ended early) both call it.
        private void PublishCreatePeakAndRearm()
        {
            for (int i = 0; i < CreateClassCount; i++)
            {
                if (createUsed[i] > createPeakPerFrame[i]) createPeakPerFrame[i] = createUsed[i];
                createUsed[i] = 0;
            }
        }

        public void Enter(int phase, double now)
        {
            if (!Enabled || !frameOpen) return;
            if (depth >= stack.Length) { stackOverflows++; return; }
            Interval interval = new Interval();
            interval.phase = phase;
            interval.start = now;
            interval.childUnion = 0.0;
            stack[depth++] = interval;
            phaseDepth[phase]++;
        }

        public void Exit(double now)
        {
            if (!Enabled || !frameOpen || depth == 0) return;
            Interval interval = stack[--depth];
            double duration = now - interval.start;
            if (duration < 0.0) duration = 0.0;
            double self = duration - interval.childUnion;
            if (self < 0.0) self = 0.0;
            phaseExclusiveMs[interval.phase] += self;
            framePhaseExclusive[interval.phase] += self;
            phaseDepth[interval.phase]--;
            if (phaseDepth[interval.phase] == 0)
            {
                // First interval of this phase in this frame: its whole duration is
                // union time for the phase; same-phase nesting adds only self time.
                phaseUnionMs[interval.phase] += duration;
                framePhaseUnion[interval.phase] += duration;
            }
            frameNestedTotalMs += duration;
            if (depth == 0) frameTopUnionMs += duration;
            else stack[depth - 1].childUnion += duration;
        }

        // Ends the frame.  realFrameMs is the real frame interval (not the
        // plugin's Update duration): the difference to the measured union is the
        // frame's unknown time and is published, never billed to the mod.
        public void EndFrame(double now, double realFrameMs)
        {
            if (!Enabled || !frameOpen) return;
            while (depth > 0) Exit(now);
            frameOpen = false;
            frameRealMs = realFrameMs > 0.0 ? realFrameMs : 0.0;
            frames++;
            lastUnionMs = frameTopUnionMs;
            totalUnionMs += frameTopUnionMs;
            if (frameTopUnionMs > maxUnionMs) maxUnionMs = frameTopUnionMs;
            if (frameRealMs > maxFrameMs) maxFrameMs = frameRealMs;
            double unknown = frameRealMs - frameTopUnionMs;
            if (unknown < 0.0) unknown = 0.0;
            lastUnknownMs = unknown;
            totalUnknownMs += unknown;
            if (unknown > maxUnknownMs) maxUnknownMs = unknown;
            int worst = -1;
            double worstMs = 0.0;
            for (int i = 0; i < PhaseCount; i++)
            {
                if (framePhaseUnion[i] > phaseMaxFrameMs[i]) phaseMaxFrameMs[i] = framePhaseUnion[i];
                if (framePhaseUnion[i] > PhaseSharesMs[i]) phaseOverBudget[i]++;
                if (framePhaseUnion[i] > worstMs) { worstMs = framePhaseUnion[i]; worst = i; }
            }
            // The frame's creation usage is final here: publish the peak before the
            // counters are cleared for the next frame.
            PublishCreatePeakAndRearm();
            // Bulk that was deferred and has now missed a whole service window is
            // starvation; the overdue rule inside TryReserveWork exists so this
            // counter stays at zero.
            if (bulkDeferredThisFrame > 0 && frameId - bulkLastServedFrame >= BulkServiceWindowFrames)
                bulkStarvedFrames++;
            if (frameTopUnionMs > BurstBudgetMs)
            {
                burstFrames++;
                // A frame above the burst budget is only explained when one phase
                // dominates it: that is the plan's recorded single-item overrun.
                if (worst >= 0 && worstMs >= frameTopUnionMs * 0.75) explainedOverFrames++;
                else
                {
                    overBudgetFrames++;
                    if (worst >= 0)
                    {
                        lastOverBudgetPhase = PhaseNames[worst];
                        lastOverBudgetMs = worstMs;
                    }
                }
            }
        }

        public double PhaseUnionMs(int phase)
        {
            return phase >= 0 && phase < PhaseCount ? phaseUnionMs[phase] : 0.0;
        }

        public double PhaseExclusiveMs(int phase)
        {
            return phase >= 0 && phase < PhaseCount ? phaseExclusiveMs[phase] : 0.0;
        }

        public double PhaseMaxFrameMs(int phase)
        {
            return phase >= 0 && phase < PhaseCount ? phaseMaxFrameMs[phase] : 0.0;
        }

        public long PhaseOverBudgetFrames(int phase)
        {
            return phase >= 0 && phase < PhaseCount ? phaseOverBudget[phase] : 0L;
        }

        public double PhaseShareMs(int phase)
        {
            return phase >= 0 && phase < PhaseCount ? PhaseSharesMs[phase] : 0.0;
        }

        public string PhaseName(int phase)
        {
            return phase >= 0 && phase < PhaseCount ? PhaseNames[phase] : "?";
        }

        // A consumer that had to leave work for a later frame because this frame
        // had no budget left.  The work is retryable and still tracked.
        public void NoteDeferred()
        {
            deferredCount++;
        }

        // Per-class deferral (see the work-class block above): the caller could
        // not reserve, so the step stays in its own pending path for a later
        // frame.  Bulk deferrals feed the starvation check in EndFrame.
        public void NoteWorkDeferred(int workClass)
        {
            if (workClass < 0 || workClass >= WorkClassCount) return;
            workDeferred[workClass]++;
            deferredCount++;
            if (workClass == WorkClassBulk) bulkDeferredThisFrame++;
        }

        public double WorkEstimateMs(int workClass)
        {
            if (workClass < 0 || workClass >= WorkClassCount) return WorkEstimateFloorMs;
            double estimate = workEstimateMs[workClass];
            return estimate < WorkEstimateFloorMs ? WorkEstimateFloorMs : estimate;
        }

        // Samples that were too large to be a step of this class (a stall, a
        // deschedule, one unschedulable native read) and were clamped out of the
        // estimate.  Reported so "the estimate stopped following reality" is visible.
        public long WorkEstimateOutliers(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? workEstimateOutliers[workClass] : 0L;
        }

        public double WorkClassShareMsOf(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? WorkClassShareMs[workClass] : 0.0;
        }

        public string WorkClassName(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? WorkClassNames[workClass] : "?";
        }

        private static int StreamIndexOf(int workClass, int peer)
        {
            if (workClass < 0 || workClass >= WorkClassCount) return -1;
            if (peer < 0 || peer >= WorkStreamPeers) return -1;
            return workClass * WorkStreamPeers + peer;
        }

        // The head of this (class, peer) stream is dependency-satisfied and ready
        // to be scheduled.  The *earliest* arrival is kept: re-registering a head
        // that is still the same head must not reset its age (plan 9.4 step 8).
        public void NoteStreamWaiting(int workClass, int peer, double arrivedMs)
        {
            int i = StreamIndexOf(workClass, peer);
            if (i < 0) return;
            if (streamReady[i] && streamWaitSince[i] <= arrivedMs)
            {
                // Same or older head: keep the original age, only mark it live.
                streamLastSeenMs[i] = arrivedMs;
                return;
            }
            streamReady[i] = true;
            streamWaitSince[i] = arrivedMs;
            streamLastSeenMs[i] = arrivedMs;
        }

        private bool StreamLive(int i, double now)
        {
            return streamReady[i] && now - streamLastSeenMs[i] <= StreamStaleMs;
        }

        // The stream's queue is empty (transfer complete, or nothing pending).
        public void ClearStreamWaiting(int workClass, int peer)
        {
            int i = StreamIndexOf(workClass, peer);
            if (i < 0) return;
            streamReady[i] = false;
            streamWaitSince[i] = 0.0;
        }

        public double StreamWaitMs(int workClass, int peer, double now)
        {
            int i = StreamIndexOf(workClass, peer);
            if (i < 0 || !StreamLive(i, now)) return 0.0;
            return now - streamWaitSince[i];
        }

        public long StreamGrants(int workClass, int peer)
        {
            int i = StreamIndexOf(workClass, peer);
            return i < 0 ? 0L : streamGrants[i];
        }

        public long StreamDeferred(int workClass, int peer)
        {
            int i = StreamIndexOf(workClass, peer);
            return i < 0 ? 0L : streamDeferred[i];
        }

        public int StreamCredit(int workClass, int peer)
        {
            int i = StreamIndexOf(workClass, peer);
            return i < 0 ? 0 : streamCredit[i];
        }

        // Worst head wait seen on any stream of this class, and how often a stream
        // was ready but had to keep waiting while another stream was served (the
        // fairness/aging evidence, plan 9.4 step 4).
        public double StreamMaxWaitMs(int workClass)
        {
            double worst = 0.0;
            for (int peer = 0; peer < WorkStreamPeers; peer++)
            {
                int i = StreamIndexOf(workClass, peer);
                if (i >= 0 && streamReady[i] && streamMaxWaitMs[i] > worst) worst = streamMaxWaitMs[i];
            }
            return worst;
        }

        public long StreamRefusals(int workClass)
        {
            long total = 0;
            for (int peer = 0; peer < WorkStreamPeers; peer++)
            {
                int i = StreamIndexOf(workClass, peer);
                if (i >= 0) total += streamRefusals[i];
            }
            return total;
        }

        public long StreamUrgentGrants(int workClass)
        {
            long total = 0;
            for (int peer = 0; peer < WorkStreamPeers; peer++)
            {
                int i = StreamIndexOf(workClass, peer);
                if (i >= 0) total += streamUrgentGrants[i];
            }
            return total;
        }

        public long StreamElevatedGrants(int workClass)
        {
            long total = 0;
            for (int peer = 0; peer < WorkStreamPeers; peer++)
            {
                int i = StreamIndexOf(workClass, peer);
                if (i >= 0) total += streamElevatedGrants[i];
            }
            return total;
        }

        // An urgent stream (waiting past StreamUrgentWaitMs) that was still refused.
        // This is the counter the fairness rule is supposed to keep at zero: a stream
        // that old must only be refused when the frame has no headroom at all.
        public long StreamStarvedWaits { get { return streamStarvedWaits; } }

        public long StreamUrgentGrantsTotal { get { return streamUrgentGrantsTotal; } }

        // Baseline grants that had to exceed the reserved baseline share because the
        // stream was urgent: the counter that shows the minimum share was not enough
        // for that frame (still bounded by the frame headroom).
        public long BaselineUrgentOverShare { get { return workBaselineUrgentOverShare; } }

        // A ready stream of this class that has passed the elevation threshold and
        // is not the caller: the ordering rule below lets it go first.
        private bool StreamAhead(int workClass, int callerPeer, double now)
        {
            for (int peer = 0; peer < WorkStreamPeers; peer++)
            {
                if (peer == callerPeer) continue;
                int i = StreamIndexOf(workClass, peer);
                if (i < 0 || !StreamLive(i, now)) continue;
                if (now - streamWaitSince[i] >= StreamElevateWaitMs) return true;
            }
            return false;
        }

        // Reserves one step of the named class for one (class, peer) stream.
        // Ordering: a stream that has NOT reached the elevation threshold must not
        // jump one that has.  Escalation: at 50ms the stream outranks younger
        // streams, at 150ms it may also spend beyond the class's soft share (the
        // frame headroom is still the hard bound, so this is bounded service, not
        // an exemption).  Credit accrues on deferral, is spent on service and is
        // capped, so a stream that has been quiet cannot hoard an unbounded claim.
        public bool TryReserveWorkFor(int workClass, int peer, double estimateMs, double now)
        {
            if (!Enabled || workClass < 0 || workClass >= WorkClassCount) return false;
            if (!frameOpen) return false;
            int i = StreamIndexOf(workClass, peer);
            if (i < 0) return false;
            if (estimateMs < 0.0) estimateMs = 0.0;
            double wait = streamReady[i] ? now - streamWaitSince[i] : 0.0;
            bool elevated = wait >= StreamElevateWaitMs;
            bool urgent = wait >= StreamUrgentWaitMs;
            if (workClass == WorkClassControl || workClass == WorkClassBaseline)
            {
                // Both reserved classes fit inside their own share even when the
                // frame budget is spent: control so an ACK is never deferred behind
                // bulk, baseline so floor state a receiver needs cannot be starved by
                // other bulk work (plan 9.3: minimum service share).
                if (workUsedMs[workClass] + estimateMs > WorkClassShareMs[workClass])
                {
                    if (!urgent || RemainingMsAt(now) < estimateMs) { streamRefusals[i]++; return false; }
                    workBaselineUrgentOverShare++;
                }
                workUsedMs[workClass] += estimateMs;
                workGranted[workClass]++;
                workGrantedMs[workClass] += estimateMs;
                if (workClass == WorkClassControl && bulkDeferredThisFrame > 0) controlServedWhileBulkDeferred++;
            }
            else
            {
                if (!elevated && StreamAhead(workClass, peer, now))
                {
                    // Another ready stream has been waiting past the elevation
                    // threshold: it goes first, and this refusal is what accrues the
                    // caller's own credit for its next attempt.
                    streamRefusals[i]++;
                    if (urgent) streamStarvedWaits++;
                    return false;
                }
                bool overdue = frameId - bulkLastServedFrame >= BulkServiceWindowFrames;
                double headroom = RemainingMsAt(now);
                if (!overdue)
                {
                    // Keep the control share aside: bulk only spends the remainder.
                    double controlReserve = WorkClassShareMs[WorkClassControl] - workUsedMs[WorkClassControl];
                    if (controlReserve < 0.0) controlReserve = 0.0;
                    if (headroom - controlReserve < estimateMs)
                    {
                        streamRefusals[i]++;
                        if (urgent) streamStarvedWaits++;
                        return false;
                    }
                    if (workUsedMs[WorkClassBulk] + estimateMs > WorkClassShareMs[WorkClassBulk]
                        && (!urgent || headroom < estimateMs))
                    {
                        // Urgent bulk may exceed the class's soft share, but never
                        // the frame's headroom: bounded service, not an exemption.
                        streamRefusals[i]++;
                        if (urgent) streamStarvedWaits++;
                        return false;
                    }
                }
                else
                {
                    if (headroom <= 0.0)
                    {
                        streamRefusals[i]++;
                        if (urgent) streamStarvedWaits++;
                        return false;
                    }
                    workOverdueGrants[WorkClassBulk]++;
                }
                workUsedMs[workClass] += estimateMs;
                workGranted[workClass]++;
                workGrantedMs[workClass] += estimateMs;
                bulkLastServedFrame = frameId;
                bulkDeferredThisFrame = 0;
            }
            streamGrants[i]++;
            if (elevated) streamElevatedGrants[i]++;
            if (urgent)
            {
                streamUrgentGrants[i]++;
                streamUrgentGrantsTotal++;
            }
            if (wait > streamMaxWaitMs[i]) streamMaxWaitMs[i] = wait;
            if (streamCredit[i] > 0) streamCredit[i]--;
            // The head that waited is now served: the next head's age starts here,
            // otherwise a stream served every frame would stay permanently "urgent"
            // on the strength of its first request.
            if (streamReady[i])
            {
                streamWaitSince[i] = now;
                streamLastSeenMs[i] = now;
            }
            return true;
        }

        // A stream that could not be served this frame: its credit grows (bounded)
        // and its wait keeps running from the original arrival time.  The deferral is
        // counted against the class as well, so a class total always includes the
        // per-stream work (the two ledgers describe the same frames).
        public void NoteStreamDeferred(int workClass, int peer, double now)
        {
            int i = StreamIndexOf(workClass, peer);
            if (i < 0) return;
            streamDeferred[i]++;
            if (streamCredit[i] < MaxStreamCredit) streamCredit[i]++;
            if (workClass >= 0 && workClass < WorkClassCount) workDeferred[workClass]++;
            deferredCount++;
            if (workClass == WorkClassBulk) bulkDeferredThisFrame++;
            // The worst head wait is the wait observed at the moment the stream is
            // refused - the number the aging rule exists to bound - not only the
            // wait a grant happened to measure.
            double waited = streamReady[i] ? (now - streamWaitSince[i]) : 0.0;
            if (waited > streamMaxWaitMs[i]) streamMaxWaitMs[i] = waited;
        }

        // Declares a whole bulk transfer before its datagrams are queued.  False
        // means the transfer must not be queued at all this time: it is beyond the
        // per-transfer cap, or it would push the global pending window past 4MiB.
        // The caller keeps its own retry path (the catalog/goop requesters re-ask).
        public bool TryBeginBulkTransfer(long bytes)
        {
            if (bytes < 0L) bytes = 0L;
            if (bytes > MaxBulkTransferBytes)
            {
                bulkTransferRejects++;
                return false;
            }
            if (bulkPendingBytes + bytes > BulkWindowBytes)
            {
                bulkTransferRejects++;
                return false;
            }
            bulkPendingBytes += bytes;
            bulkTransfersStarted++;
            if (bulkPendingBytes > bulkPendingPeak) bulkPendingPeak = bulkPendingBytes;
            if (bulkPendingBytes > BulkWindowBytes) bulkWindowViolations++;
            return true;
        }

        // The transfer's datagrams are all handed to the wire: the window is free
        // again.  Draining is unconditional (a completed transfer must always
        // release its bytes, even if the producer changed its mind).
        public void EndBulkTransfer(long bytes)
        {
            if (bytes < 0L) bytes = 0L;
            bulkPendingBytes -= bytes;
            if (bulkPendingBytes < 0L) bulkPendingBytes = 0L;
            bulkTransfersDone++;
        }

        public long BulkPendingBytes { get { return bulkPendingBytes; } }
        public long BulkPendingPeak { get { return bulkPendingPeak; } }
        public long BulkTransferRejects { get { return bulkTransferRejects; } }
        public long BulkWindowViolations { get { return bulkWindowViolations; } }
        public long BulkTransfersDone { get { return bulkTransfersDone; } }
        public long BulkTransfersStarted { get { return bulkTransfersStarted; } }

        // P4 §10.2（每 peer 本地待提交字节）：把这批字节记到该 peer 名下。False = 已经
        // 到 256KiB 硬上限，调用方**不要收下**这批字节（留在自己的游标上稍后重试）。
        // 拒绝是方案要的机制（"硬上限时停止加 bulk"）；先收下再丢正是它禁止的那一种。
        public bool TryNotePeerPendingBytes(int peer, int bytes, double nowSeconds)
        {
            if (peer < 0 || peer >= WorkStreamPeers)
            {
                peerPendingIndexViolations++;
                return false;
            }
            if (bytes <= 0) return true;
            if (peerPendingBytes[peer] + bytes > PeerPendingHardCapBytes)
            {
                peerPendingRefusals[peer]++;
                return false;
            }
            if (peerPendingBytes[peer] == 0L) peerPendingSinceSeconds[peer] = nowSeconds;
            peerPendingBytes[peer] += bytes;
            if (peerPendingBytes[peer] > peerPendingPeakBytes[peer]) peerPendingPeakBytes[peer] = peerPendingBytes[peer];
            UpdatePeerPendingLatch(peer);
            return true;
        }

        // 这批字节离开了本地待提交状态（交给 SDK 了，或生产者放弃）。与
        // EndBulkTransfer 一样是无条件释放：生产者丢了积压必须能把它还回来。
        public void ReleasePeerPendingBytes(int peer, int bytes)
        {
            if (peer < 0 || peer >= WorkStreamPeers)
            {
                peerPendingIndexViolations++;
                return;
            }
            if (bytes <= 0) return;
            peerPendingBytes[peer] -= bytes;
            if (peerPendingBytes[peer] < 0L)
            {
                // 多还了说明账本身错了，不是这个 peer 欠我们字节：夹到 0、计数，别让
                // 负数把滞后判定骗过去。
                peerPendingBytes[peer] = 0L;
                peerPendingReleaseViolations++;
            }
            peerPendingReleases[peer]++;
            if (peerPendingBytes[peer] == 0L) peerPendingSinceSeconds[peer] = 0.0;
            UpdatePeerPendingLatch(peer);
        }

        private void UpdatePeerPendingLatch(int peer)
        {
            if (peerPendingBytes[peer] > PeerPendingPauseBytes) peerPendingPaused[peer] = true;
            else if (peerPendingBytes[peer] < PeerPendingResumeBytes) peerPendingPaused[peer] = false;
        }

        public long PeerPendingBytes(int peer)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return 0L;
            return peerPendingBytes[peer];
        }

        // 最老待提交字节的年龄（秒 → 毫秒）；没有待提交时返回 0，而不是从进程启动算起。
        public double PeerPendingAgeMs(int peer, double nowSeconds)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return 0.0;
            if (peerPendingBytes[peer] == 0L) return 0.0;
            double age = (nowSeconds - peerPendingSinceSeconds[peer]) * 1000.0;
            return age < 0.0 ? 0.0 : age;
        }

        public bool PeerPendingPaused(int peer)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return false;
            return peerPendingPaused[peer];
        }

        public bool PeerPendingAtHardCap(int peer)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return false;
            return peerPendingBytes[peer] >= PeerPendingHardCapBytes;
        }

        public long PeerPendingPeakBytes(int peer)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return 0L;
            return peerPendingPeakBytes[peer];
        }

        public long PeerPendingRefusals(int peer)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return 0L;
            return peerPendingRefusals[peer];
        }

        public long PeerPendingReleases(int peer)
        {
            if (peer < 0 || peer >= WorkStreamPeers) return 0L;
            return peerPendingReleases[peer];
        }

        public long PeerPendingIndexViolations { get { return peerPendingIndexViolations; } }
        public long PeerPendingReleaseViolations { get { return peerPendingReleaseViolations; } }

        // Reserves one step of the named class for this frame.  False means the
        // caller must defer (NoteWorkDeferred) and keep its own pending state.
        public bool TryReserveWork(int workClass, double estimateMs, double now)
        {
            if (!Enabled || workClass < 0 || workClass >= WorkClassCount) return false;
            if (!frameOpen) return false;
            if (estimateMs < 0.0) estimateMs = 0.0;
            if (workClass == WorkClassControl)
            {
                // Reserved: control fits inside its own share even when the frame
                // budget is spent, which is what makes "control is not starved by
                // bulk" a mechanism instead of a hope.
                if (workUsedMs[WorkClassControl] + estimateMs > WorkClassShareMs[WorkClassControl]) return false;
                workUsedMs[WorkClassControl] += estimateMs;
                workGranted[WorkClassControl]++;
                workGrantedMs[WorkClassControl] += estimateMs;
                if (bulkDeferredThisFrame > 0) controlServedWhileBulkDeferred++;
                return true;
            }
            bool overdue = frameId - bulkLastServedFrame >= BulkServiceWindowFrames;
            double headroom = RemainingMsAt(now);
            if (!overdue)
            {
                // Keep the control share aside: bulk only spends the remainder.
                double controlReserve = WorkClassShareMs[WorkClassControl] - workUsedMs[WorkClassControl];
                if (controlReserve < 0.0) controlReserve = 0.0;
                if (headroom - controlReserve < estimateMs) return false;
                if (workUsedMs[WorkClassBulk] + estimateMs > WorkClassShareMs[WorkClassBulk]) return false;
            }
            else
            {
                // Overdue service guarantee: this frame gives bulk at least one
                // step as long as any frame budget is left at all.
                if (headroom <= 0.0) return false;
                workOverdueGrants[WorkClassBulk]++;
            }
            workUsedMs[workClass] += estimateMs;
            workGranted[workClass]++;
            workGrantedMs[workClass] += estimateMs;
            bulkLastServedFrame = frameId;
            bulkDeferredThisFrame = 0;
            return true;
        }

        // Settles a reserved step with its measured cost and adapts the estimate
        // for the next reservation (plan 9.4 step 5: charge the actual time, let
        // the cost estimate follow the measurement).
        //
        // R6-P12: the measurement must not be allowed to make a class *unservable*.
        // A single sample can contain a stall that has nothing to do with the work
        // (process deschedule, GC, or one unschedulable native read): measured on the
        // T06 baseline path, a "send one datagram" sample of 86-99ms drove the
        // estimate to ~21ms, and from then on every reservation for that class was
        // refused (estimate > share) - the transfer drained 4 datagrams out of 207
        // and the receiver never installed a baseline.  Outliers are therefore
        // counted, the sample is clamped, and the estimate can never exceed the
        // class's own share, so one step is always admissible while the share is
        // fresh.  The stall itself still reaches the frame data through the phase
        // timing and the unschedulable counter - it is recorded, not hidden.
        public void SettleWork(int workClass, double estimateMs, double actualMs)
        {
            if (workClass < 0 || workClass >= WorkClassCount) return;
            if (actualMs < 0.0) actualMs = 0.0;
            double share = WorkClassShareMs[workClass];
            if (actualMs > share * 4.0) workEstimateOutliers[workClass]++;
            if (actualMs > share) actualMs = share;
            double delta = actualMs - estimateMs;
            workUsedMs[workClass] += delta;
            if (workUsedMs[workClass] < 0.0) workUsedMs[workClass] = 0.0;
            double budgetMs = 2.0 * share;
            if (delta > budgetMs) workSettleAbsMs[workClass] += delta - budgetMs;
            double next = workEstimateMs[workClass] * 0.75 + actualMs * 0.25;
            if (next > share) next = share;
            workEstimateMs[workClass] = next < WorkEstimateFloorMs ? WorkEstimateFloorMs : next;
        }

        public long WorkGranted(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? workGranted[workClass] : 0L;
        }

        public double WorkGrantedMs(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? workGrantedMs[workClass] : 0.0;
        }

        public long WorkDeferredCount(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? workDeferred[workClass] : 0L;
        }

        public long WorkOverdueGrants(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? workOverdueGrants[workClass] : 0L;
        }

        public double WorkSettleAbsMs(int workClass)
        {
            return workClass >= 0 && workClass < WorkClassCount ? workSettleAbsMs[workClass] : 0.0;
        }

        // Frames in which bulk had deferred work and had not been served for a
        // whole service window: the zero this must stay on is the R6-P03
        // "bulk keeps progressing" evidence.
        public long BulkStarvedFrames { get { return bulkStarvedFrames; } }

        // Control grants that happened in a frame where bulk had already been
        // deferred: the direct "control was served while bulk was pushed back"
        // evidence the R6-P03 stage reads.
        public long ControlServedWhileBulkDeferred { get { return controlServedWhileBulkDeferred; } }

        // A native call whose cost cannot be split across frames: it is recorded
        // against its phase instead of being hidden in an untimed coroutine.
        public void NoteUnschedulable()
        {
            unschedulableCount++;
        }

        // Consumes one creation slot for this frame.  False means the quota is
        // spent: the caller must leave the work in its pending path and report it
        // through NoteCreateDeferred, never start and be clipped.
        public bool TryConsumeCreate(int createClass)
        {
            if (!Enabled || createClass < 0 || createClass >= CreateClassCount) return false;
            if (!frameOpen) return false;
            if (createUsed[createClass] >= CreateQuota[createClass]) return false;
            createUsed[createClass]++;
            createGranted[createClass]++;
            return true;
        }

        public bool TryConsumeCreate(int createClass, double now)
        {
            if (double.IsNaN(now) || double.IsInfinity(now)) return false;
            if (createClass == CreateClassProjectile && createUsed[createClass] >= ProjectileCreateMinimumPerFrame &&
                RemainingMsAt(now) < projectileCreateEstimateMs) return false;
            return TryConsumeCreate(createClass);
        }

        public void SettleProjectileCreate(double elapsedMs)
        {
            if (double.IsNaN(elapsedMs) || double.IsInfinity(elapsedMs) || elapsedMs < 0.0) return;
            // A cold native call cannot be interrupted. Charge its full duration
            // through PhaseCreate, but do not let one stall poison future estimates.
            double sample = Math.Max(WorkEstimateFloorMs, Math.Min(BurstBudgetMs, elapsedMs));
            projectileCreateEstimateMs += (sample - projectileCreateEstimateMs) * 0.25;
        }

        public void NoteCreateDeferred(int createClass)
        {
            if (createClass < 0 || createClass >= CreateClassCount) return;
            createDeferredItems[createClass]++;
            deferredCount++;
        }

        public int CreateQuotaFor(int createClass)
        {
            return createClass >= 0 && createClass < CreateClassCount ? CreateQuota[createClass] : 0;
        }

        public long CreateGranted(int createClass)
        {
            return createClass >= 0 && createClass < CreateClassCount ? createGranted[createClass] : 0L;
        }

        public long CreateDeferredItems(int createClass)
        {
            return createClass >= 0 && createClass < CreateClassCount ? createDeferredItems[createClass] : 0L;
        }

        public int CreatePeakPerFrame(int createClass)
        {
            return createClass >= 0 && createClass < CreateClassCount ? createPeakPerFrame[createClass] : 0;
        }

        public string ReportLine()
        {
            StringBuilder text = new StringBuilder(220);
            text.Append("FRAMEBUDGET frames=").Append(frames)
                .Append(" over=").Append(overBudgetFrames)
                .Append(" burst=").Append(burstFrames)
                .Append(" explained=").Append(explainedOverFrames)
                .Append(" deferred=").Append(deferredCount)
                .Append(" unschedulable=").Append(unschedulableCount)
                .Append(" stackOverflow=").Append(stackOverflows)
                .Append(" unionMax=").Append(maxUnionMs.ToString("0.00"))
                .Append(" unknownMax=").Append(maxUnknownMs.ToString("0.00"))
                .Append(" frameMax=").Append(maxFrameMs.ToString("0.0"));
            for (int i = 0; i < PhaseCount; i++)
            {
                text.Append(" ").Append(PhaseNames[i]).Append("Union=").Append(phaseUnionMs[i].ToString("0.00"))
                    .Append("/x=").Append(phaseExclusiveMs[i].ToString("0.00"))
                    .Append("/max=").Append(phaseMaxFrameMs[i].ToString("0.00"))
                    .Append("/over=").Append(phaseOverBudget[i]);
            }
            text.Append(" createEnemy=").Append(createGranted[CreateClassEnemy])
                .Append("/defer=").Append(createDeferredItems[CreateClassEnemy])
                .Append("/peak=").Append(createPeakPerFrame[CreateClassEnemy])
                .Append("/quota=").Append(CreateQuota[CreateClassEnemy])
                .Append(" createProj=").Append(createGranted[CreateClassProjectile])
                .Append("/defer=").Append(createDeferredItems[CreateClassProjectile])
                .Append("/peak=").Append(createPeakPerFrame[CreateClassProjectile]);
            for (int i = 0; i < WorkClassCount; i++)
            {
                text.Append(" ").Append(WorkClassNames[i]).Append("Granted=").Append(workGranted[i])
                    .Append("/defer=").Append(workDeferred[i])
                    .Append("/ms=").Append(workGrantedMs[i].ToString("0.00"))
                    .Append("/est=").Append(WorkEstimateMs(i).ToString("0.000"));
                if (i == WorkClassBulk)
                    text.Append("/overdue=").Append(workOverdueGrants[i])
                        .Append("/starvedFrames=").Append(bulkStarvedFrames);
                if (i == WorkClassBaseline)
                    text.Append("/urgentOverShare=").Append(workBaselineUrgentOverShare);
                text.Append("/outliers=").Append(workEstimateOutliers[i]);
            }
            text.Append(" controlWhileBulkDeferred=").Append(controlServedWhileBulkDeferred);
            // R6-P10: the per-stream fairness ledger.  grants/defer per stream are
            // reported as totals over the class, plus the worst head wait, how many
            // grants were escalated (>=50ms) or urgent (>=150ms), and the counter
            // that must stay zero: an urgent stream refused for anything but a frame
            // with no headroom left at all.
            for (int i = 0; i < WorkClassCount; i++)
            {
                long grants = 0, deferred = 0;
                for (int peer = 0; peer < WorkStreamPeers; peer++)
                {
                    int s = StreamIndexOf(i, peer);
                    if (s < 0) continue;
                    grants += streamGrants[s];
                    deferred += streamDeferred[s];
                }
                text.Append(" stream.").Append(WorkClassNames[i]).Append("=").Append(grants)
                    .Append("/defer=").Append(deferred)
                    .Append("/elev=").Append(StreamElevatedGrants(i))
                    .Append("/urgent=").Append(StreamUrgentGrants(i))
                    .Append("/waitMaxMs=").Append(StreamMaxWaitMs(i).ToString("0.0"))
                    .Append("/refused=").Append(StreamRefusals(i));
            }
            text.Append(" streamStarvedWaits=").Append(streamStarvedWaits);
            // R6-P11: the bulk byte window - pending bytes, its measured peak, the
            // refusals (over the per-transfer cap or over the window) and the
            // violations, which must stay zero because the window is enforced before
            // anything is queued.
            text.Append(" bulkWindow=pending=").Append(bulkPendingBytes)
                .Append("/peak=").Append(bulkPendingPeak)
                .Append("/cap=").Append(BulkWindowBytes)
                .Append("/transferCap=").Append(MaxBulkTransferBytes)
                .Append("/refused=").Append(bulkTransferRejects)
                .Append("/over=").Append(bulkWindowViolations)
                .Append("/started=").Append(bulkTransfersStarted)
                .Append("/done=").Append(bulkTransfersDone);
            return text.ToString();
        }
    }
}
