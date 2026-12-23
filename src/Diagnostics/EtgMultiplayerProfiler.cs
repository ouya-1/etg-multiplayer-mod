using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Real-time self-profiler for host-side main-thread stalls.
        //
        // The reporting window is measured with Stopwatch, not with the sum of
        // the plugin's own Update times: the previous version printed "10s"
        // windows that were really ~24s apart because a laggy frame contributes
        // its whole duration, so the numbers were not a rate.  Per-phase totals
        // answer "where did the main thread go"; per-message-type counters
        // answer "which datagram storm caused it".  Counts are kept per
        // internal message type, not per outer datagram, because a single
        // world envelope can carry very different work.
        private readonly Stopwatch profileClock = Stopwatch.StartNew();
        private readonly Dictionary<string, double> profileTotals = new Dictionary<string, double>();
        private sealed class ProfilerState
        {
            internal readonly Dictionary<byte, long> profileRecvCount = new Dictionary<byte, long>();
            internal readonly Dictionary<byte, long> profileRecvBytes = new Dictionary<byte, long>();
            internal readonly Dictionary<byte, long> profileRecvInvalid = new Dictionary<byte, long>();
            internal readonly Dictionary<byte, long> profileHandlerTicks = new Dictionary<byte, long>();
            internal readonly Dictionary<byte, long> profileHandlerMaxTicks = new Dictionary<byte, long>();
            internal readonly CoalescedChildProfile[] profileCoalescedChildren = new CoalescedChildProfile[256];
            internal long profileRecvTotal;
            internal long profileRecvInvalidTotal;
            internal long profileEntityRecords;
            internal long profileQueueDepthTotal;
            internal long profileQueueSamples;
            internal long profileRetries;
            internal long profileDeferred;
            internal long profileMerged;
            internal long profileSends;
            internal long profileSendBytes;
            internal long profileSpawns;
            internal long profileLookups;
            internal long profileLogs;
            internal readonly long[] profileQueueHistogram = new long[QueueBuckets];
            internal long frameSeriesDumps;
            internal int[] frameEventFrames;
            internal string[] frameEventTags;
            internal long frameEventTotal;
            internal double perfDeferredTotalMs;
            internal double perfDeferredWorstMs;

            // P1-1: the `combat` phase was one bucket that mixed the native damage call with
            // all the index/decision work around it, so "combat ~15ms" could not be attributed.
            // Every host-side hit land (inline or deferred) now reports its two halves
            // separately: the `ApplyDamage` native call, and the index/query/Ack work around it.
            // The pair is what turns "combat" into a number that names its own cause.
            internal long perfCombatHitSamples;
            internal double perfCombatHitApplyMs;
            internal double perfCombatHitApplyMaxMs;
            internal double perfCombatHitIndexMs;
            internal double perfCombatHitIndexMaxMs;
            internal double perfDangerSpawnMaxMs;
            internal double perfDangerTerminalMaxMs;
            internal Process perfProcess;
            internal TimeSpan perfLastCpu;
            internal bool perfCpuBaselineValid;
            internal bool perfGcBaselineValid;
            internal long runFramesOver100;
            internal double profileMarkTicks;
            internal bool profileFramePending;
            internal bool profileFrameLoading;
            internal double profilePendingSeconds;
            internal readonly long[] ghostProfileCount = new long[5];
            internal readonly double[] ghostProfileTotalMs = new double[5];
            internal readonly double[] ghostProfileMaxMs = new double[5];
            internal readonly int[] ghostProfilePeakFrame = new int[5];
        }

        private readonly ProfilerState profilerState = new ProfilerState();
        private struct CoalescedChildProfile
        {
            public long count, totalTicks, maxTicks;
        }
        private double profileWindowStart = -1.0;
        private double profileFrameMaxMs;
        private int profileFrames;
        private long profileQueueDepthMax;
        // B1: enemy samples dropped because their per-entity sequence was not
        // newer than the last one applied.  A nonzero count with no stall is
        // healthy reordering, so it is reported separately from merges.
        private long profileStaleSamples;
        private int profileLoadFrames;
        private double profileLoadMs;
        private long profileInBytes;
        private long profileInPackets;
        // Bounded histogram instead of a sample list: queue depth in buckets of
        // 16 datagrams, so percentiles cost no per-packet allocation.
        private const int QueueBuckets = 16;
        private bool profileEnabled = true;

        // V-1 遗留①（非主机卡顿归档）：直方图回答不了两个问题 —— **绝对 fps** 与
        // **停顿后是否回落**，因为 1ms 桶把顺序和真实时长都揉掉了，而且进程里从来没有
        // 全帧序列可查。这个开关（默认关，`Debug/ProfileFrameSeries`）打开后，在定长
        // **环形缓冲**里逐帧记 ms（无每帧分配；数组只在首次开启时分配一次），并在
        // 会话离开与插件卸载时落成 CSV（一行一帧，顺序即真实帧序）：
        //   绝对 fps = 行数 / 时间跨度；长停顿 = 单行尖峰；回落 = 尖峰后的行。
        private const int FrameSeriesCapacity = 32768;      // 60fps 下约 9 分钟
        private float[] frameSeries;
        private int frameSeriesWrite;
        private long frameSeriesTotal;
        private float frameSeriesLastDump;
        private bool frameSeriesEnabled;
        public bool FrameSeriesEnabled
        {
            get { return frameSeriesEnabled; }
            set { frameSeriesEnabled = value; if (value && frameSeries == null) frameSeries = new float[FrameSeriesCapacity]; }
        }
        public long FrameSeriesFrames { get { return frameSeriesTotal; } }

        // V-1 遗留③（清场/换层对齐）：帧序列本身没有**事件时间戳**，所以"清场/换层后帧耗是否回落"
        // 只能靠肉眼猜第几帧。这里在**同一个环形缓冲口径**下另记一条事件环：每笔事件记
        // （写入时的绝对帧号, 标签），与帧序列同一次落盘、同一条时间轴，落成
        // `frame-events-<pid>-<n>.csv`（`frame,event`，frame 与帧序列 CSV 的 frame 列同基准）。
        // 只在帧序列开关打开时记录（关采样时 `MarkFrameEvent` 立即返回，零成本；数组首次记录才分配）。
        private const int FrameEventCapacity = 2048;
        private const int FrameEventDebounceFrames = 60;      // 同一标签 60 帧（≈1s）内只记一次
        public long FrameEventCount { get { return profilerState.frameEventTotal; } }

        private void MarkFrameEvent(string tag)
        {
            if (!frameSeriesEnabled) return;
            if (profilerState.frameEventTags == null || profilerState.frameEventFrames == null)
            {
                profilerState.frameEventTags = new string[FrameEventCapacity];
                profilerState.frameEventFrames = new int[FrameEventCapacity];
            }
            // 去抖：同一标签在 FrameEventDebounceFrames 帧内重复出现只记一次。清场标记的挂点
            // （`TickRemoteRoomEvents`）是**每帧重试**的，不去抖会把"同一间房已清"写成 5 行，
            // 让"清场后是否回落"的对齐反而看不清。不同房/不同层标签互不影响。
            long back = Math.Min(profilerState.frameEventTotal, FrameEventDebounceFrames);
            for (long k = 1; k <= back; k++)
            {
                long previous = profilerState.frameEventTotal - k;
                int slot = (int)(previous % FrameEventCapacity);
                if (profilerState.frameEventTags[slot] == tag
                    && Math.Min(frameSeriesTotal, int.MaxValue) - profilerState.frameEventFrames[slot] < FrameEventDebounceFrames)
                    return;
            }
            int writeSlot = (int)(profilerState.frameEventTotal % FrameEventCapacity);
            profilerState.frameEventFrames[writeSlot] = (int)Math.Min(frameSeriesTotal, int.MaxValue);
            profilerState.frameEventTags[writeSlot] = tag;
            profilerState.frameEventTotal++;
        }

        // ---- acceptance metrics (plan section 11.4) -------------------------
        // Whole-session (not per-window) distributions.  These answer the
        // release gates directly instead of leaving "no stutter" to a handful
        // of 10s window maxima:
        //   frame time      : p95/p99 + count of >50ms / >100ms stalls
        //   receive处理耗时 : wall time of the whole PumpReceive per frame
        //   message queue   : receivedAt -> appliedAt delay per datagram
        // 1ms buckets to 96ms (last bucket = "96ms or worse"), which is finer
        // than any threshold the plan states.
        private const int PerfBuckets = 96;
        private const double PerfFrameBucketMs = 1.0;
        private const double PerfReceiveBucketMs = 0.25;
        private const double PerfDelayBucketMs = 1.0;
        private readonly long[] perfFrameHistogram = new long[PerfBuckets];
        private readonly long[] perfReceiveHistogram = new long[PerfBuckets];
        private readonly long[] perfDelayHistogram = new long[PerfBuckets];
        private readonly long[] perfPluginHistogram = new long[PerfBuckets];
        private long perfFrameSamples;
        private long perfFrameOver50;
        private long perfFrameOver100;
        private double perfFrameMaxMs;
        private long perfReceiveSamples;
        private double perfReceiveMaxMs;
        private double perfReceiveTotalMs;
        // ---- deferred network business and real peak load (review P1-06/P2-10) ----
        // The pump only validates and queues the expensive business (blank
        // replay, environment damage/break, deferred hit application, parked
        // environment replays).  The plan's receive budget is a per-frame
        // budget, so the pump and every deferred application accumulate into
        // the per-frame total classified in PerfFrame; each transaction's own
        // received->applied latency is recorded here separately, so an actual
        // business wait can never be reported as zero.
        private readonly long[] perfAppliedDelayHistogram = new long[PerfBuckets];
        private long perfAppliedSamples;
        private double perfAppliedMaxMs;
        // R6 (plan 9.2.2): the applied-age maximum carried a phase argument that was
        // discarded, so a 2.4s outlier present in every soak could not be attributed.
        // The phase is recorded with the maximum, like the work-duration worst case.
        private string perfAppliedWorstPhase = "";
        private double perfAppliedWorstMs;
        // R6-P02 (plan 9.4/9.6): the session maximum above cannot assert the
        // plan's per-class commit-age target inside one window, because it also
        // carries everything that happened before the window started.  The
        // window pair is reset by the fixture when the flood begins and is what
        // "max local commit age <= 150ms" is measured against.
        private string perfAppliedWindowWorstPhase = "";
        private double perfAppliedWindowMaxMs;
        private readonly long[] perfDeferredHistogram = new long[PerfBuckets];
        private long perfDeferredSamples;
        private double perfDeferredMaxMs;
        private string perfDeferredWorstPhase = "";

        // R6-P04: per-class single-item accounting (see PerfDeferredWork).
        private sealed class PerfItemClass
        {
            public string name;
            public long samples;
            public double totalMs;
            public double maxMs;
            public long overBudget;
            public long unschedulable;
        }

        private readonly Dictionary<string, PerfItemClass> perfItemClasses =
            new Dictionary<string, PerfItemClass>();
        private const int PerfItemClassCap = 32;
        private long perfItemClassOverflow;

        private void ProfileCombatHit(double applyMs, double indexMs)
        {
            if (!profileEnabled) return;
            profilerState.perfCombatHitSamples++;
            if (applyMs < 0.0) applyMs = 0.0;
            if (indexMs < 0.0) indexMs = 0.0;
            profilerState.perfCombatHitApplyMs += applyMs;
            profilerState.perfCombatHitIndexMs += indexMs;
            if (applyMs > profilerState.perfCombatHitApplyMaxMs) profilerState.perfCombatHitApplyMaxMs = applyMs;
            if (indexMs > profilerState.perfCombatHitIndexMaxMs) profilerState.perfCombatHitIndexMaxMs = indexMs;
        }

        private PerfItemClass PerfItemClassFor(string phase)
        {
            string name = string.IsNullOrEmpty(phase) ? "unknown" : phase;
            PerfItemClass stat;
            if (perfItemClasses.TryGetValue(name, out stat)) return stat;
            if (perfItemClasses.Count >= PerfItemClassCap)
            {
                // The names come from a fixed set in the source; the cap only
                // guards against a future caller inventing one per packet.
                perfItemClassOverflow++;
                name = "overflow";
                if (perfItemClasses.TryGetValue(name, out stat)) return stat;
            }
            stat = new PerfItemClass();
            stat.name = name;
            perfItemClasses.Add(name, stat);
            return stat;
        }

        // Fixture/analysis accessors: the per-class matrix the R6-P04 gate reads.
        internal int PerfItemClassCount { get { return perfItemClasses.Count; } }

        internal long PerfItemClassSamples(string name)
        {
            PerfItemClass stat;
            return perfItemClasses.TryGetValue(name ?? "", out stat) ? stat.samples : 0L;
        }

        internal double PerfItemClassMaxMs(string name)
        {
            PerfItemClass stat;
            return perfItemClasses.TryGetValue(name ?? "", out stat) ? stat.maxMs : 0.0;
        }

        internal long PerfItemClassOverBudget(string name)
        {
            PerfItemClass stat;
            return perfItemClasses.TryGetValue(name ?? "", out stat) ? stat.overBudget : 0L;
        }

        // The class with the largest real single-item duration in this session.
        internal string PerfItemWorstClassName()
        {
            string worst = "";
            double max = 0.0;
            foreach (KeyValuePair<string, PerfItemClass> pair in perfItemClasses)
                if (pair.Value.maxMs > max) { max = pair.Value.maxMs; worst = pair.Key; }
            return worst;
        }

        internal long PerfItemClassOverBudgetTotal()
        {
            long total = 0L;
            foreach (KeyValuePair<string, PerfItemClass> pair in perfItemClasses) total += pair.Value.overBudget;
            return total;
        }

        internal long PerfItemClassSamplesTotal()
        {
            long total = 0L;
            foreach (KeyValuePair<string, PerfItemClass> pair in perfItemClasses) total += pair.Value.samples;
            return total;
        }

        internal long PerfItemClassOverflow { get { return perfItemClassOverflow; } }
        // Per-frame receive-path total (pump + deferred business) and its
        // classification against the plan's 2ms/4ms frame budget.  A frame over
        // budget is allowed when the excess is fully covered by measured
        // deferred items (the plan's "record the single-item overrun" rule);
        // an over-budget frame with unexplained work is accumulation and is
        // gated.
        private const double PerfFrameWorkBurstMs = 4.0;
        private readonly long[] perfFrameWorkHistogram = new long[PerfBuckets];
        private long perfFrameWorkSamples;
        private double perfFrameWorkMaxMs;
        private double perfFrameWorkMs;
        private double perfFrameWorstItemMs;
        private double perfFrameItemsMs;
        private int perfFrameItems;
        private int perfFrameItemsPeak;
        private long perfFrameOverBudgetFrames;
        private long perfFrameGcOver;
        private double perfFrameOverBudgetMaxMs;
        private long perfFrameExplainedOver;
        private double perfSingleItemMaxMs;
        // Dangerous-projectile (enemy bullet replica) creation and terminal
        // latency: the plan requires them reported on their own, not buried in
        // a queue average.
        private readonly long[] perfDangerSpawnHistogram = new long[PerfBuckets];
        private readonly long[] perfDangerTerminalHistogram = new long[PerfBuckets];
        private long perfDangerSpawnSamples;
        private long perfDangerTerminalSamples;
        // Real per-frame spawn peaks and receive bytes (the old load report
        // only had estimates).
        private long perfFrameProjectileSpawns;
        private long perfFrameEnemySpawns;
        private long perfSpawnPeakPerFrame;
        private long perfEnemySpawnPeakPerFrame;
        private long perfGcWithWorkStalls;
        // Diagnostic for the receive-budget gate: how many frames spent more
        // than 2.5ms in the pump, and the single most expensive datagram
        // handler seen.  The plan allows individual overruns "with clear
        // attribution", so the tail of the receive distribution must be
        // explainable rather than mysterious.
        private readonly ReceiveLatencyCore receiveLatencyCore = new ReceiveLatencyCore();
        private long perfDelaySamples;
        private double perfDelayMaxMs;
        private long perfPluginSamples;
        private double perfPluginMaxMs;
        // Stalls the network path actually caused: a frame over 50ms whose
        // dominant cost is this plugin's own work.  A slow frame caused by
        // four game processes sharing one CPU must not be reported as a
        // network stutter, and vice versa.
        private long perfStallsAttributed;
        // Wall time alone cannot tell "our code burned 80ms" from "the OS
        // descheduled us for 80ms while three other game instances ran".
        // Process CPU time per frame is the independent cross-check, and it is
        // only sampled when a soak explicitly asks for continuous reporting.
        private readonly long[] perfCpuHistogram = new long[PerfBuckets];
        private long perfCpuSamples;
        private double perfCpuMaxMs;
        private long perfDescheduledStalls;
        private bool perfLastFrameCpuValid;
        // A managed GC pause inside the receive loop is attributed to "net" by
        // wall-clock accounting and looks exactly like a slow handler.  Gen0
        // collection counts per frame separate the two.
        private int perfLastGc0;
        private long perfGcStalls;
        private long perfStallsOther;
        private long perfGc0Total;
        private double perfLastFrameCpuMs;
        private int perfLastFrameGc0;
        private double perfFramePluginMs;
        private float perfStallLogAt;
        private float perfBurstLogAt;
        private bool perfReportAlways;
        private double perfWindowStart = -1.0;
        private const double PerfReportSeconds = 30.0;

        private static int PerfBucket(double value, double bucketMs)
        {
            if (value <= 0.0) return 0;
            int bucket = (int)(value / bucketMs);
            return bucket >= PerfBuckets ? PerfBuckets - 1 : bucket;
        }

        private static double PerfQuantile(long[] histogram, double bucketMs, long total, double quantile)
        {
            if (total <= 0) return 0.0;
            long target = (long)Math.Ceiling(total * quantile);
            long seen = 0;
            for (int i = 0; i < histogram.Length; i++)
            {
                seen += histogram[i];
                if (seen >= target) return i * bucketMs;
            }
            return (histogram.Length - 1) * bucketMs;
        }

        // V-1 遗留①：把环形缓冲里的**真实帧序**落成 CSV（一行一帧）。缓冲满时会自动落一次，
        // 会话离开与插件卸载时也各落一次；文件名带 pid 与落盘序号，同一进程多次落盘不覆盖。
        private void DumpFrameSeries()
        {
            if (!frameSeriesEnabled || frameSeries == null || frameSeriesTotal <= 0L) return;
            int count = (int)Math.Min(frameSeriesTotal, (long)FrameSeriesCapacity);
            int start = frameSeriesTotal <= (long)FrameSeriesCapacity ? 0 : frameSeriesWrite;
            try
            {
                string dir = Path.Combine(Paths.PluginPath, "etgm_logs");
                Directory.CreateDirectory(dir);
                // 每跑必看卡顿（用户重申 2026-09-20）：同时落一份**带角色标签**的文件，
                // runner 才能稳定地按角色取数做 p95/max 统计（pid 文件名无法直接对到角色）。
                string tag = Instance != null && !string.IsNullOrEmpty(Instance.tag) ? Instance.tag : "";
                string suffix;
                if (tag.Length > 0) suffix = tag + "-";
                else
                {
                    using (Process current = Process.GetCurrentProcess())
                        suffix = current.Id + "-";
                }
                string path = Path.Combine(dir, "frame-series-" + suffix + profilerState.frameSeriesDumps + ".csv");
                using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
                {
                    writer.WriteLine("frame,ms");
                    for (int i = 0; i < count; i++)
                    {
                        int index = start + i;
                        if (index >= FrameSeriesCapacity) index -= FrameSeriesCapacity;
                        writer.WriteLine(i.ToString(CultureInfo.InvariantCulture) + ","
                            + frameSeries[index].ToString("0.###", CultureInfo.InvariantCulture));
                    }
                }
                profilerState.frameSeriesDumps++;
                LogBoth("FRAMESERIES dumped frames=" + count + " path=" + path);
                DumpFrameEvents(path, count);
            }
            catch (Exception e)
            {
                LogBoth("FRAMESERIES dump failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        // V-1 遗留③：事件环与帧序列**同一次落盘**，并把绝对帧号换算成帧序列 CSV 的 frame 列
        // （0 对应该 CSV 的第一行）。早于本次缓冲窗口起点的事件丢弃 —— 它们对齐不到任何行。
        private void DumpFrameEvents(string seriesPath, int seriesCount)
        {
            if (profilerState.frameEventTags == null || profilerState.frameEventTotal <= 0L) return;
            try
            {
                long firstAbsolute = frameSeriesTotal - seriesCount;
                string path = seriesPath.Substring(0, seriesPath.Length - 4) + "-events.csv";
                long kept = 0;
                using (StreamWriter writer = new StreamWriter(path, false, Encoding.UTF8))
                {
                    writer.WriteLine("frame,event");
                    long from = Math.Max(0L, profilerState.frameEventTotal - FrameEventCapacity);
                    for (long i = from; i < profilerState.frameEventTotal; i++)
                    {
                        int slot = (int)(i % FrameEventCapacity);
                        string tag = profilerState.frameEventTags[slot];
                        if (tag == null) continue;
                        long relative = profilerState.frameEventFrames[slot] - firstAbsolute;
                        if (relative < 0L) continue;
                        writer.WriteLine(relative.ToString(CultureInfo.InvariantCulture) + "," + tag);
                        kept++;
                    }
                }
                LogBoth("FRAMEEVENTS dumped events=" + kept + " path=" + path);
            }
            catch (Exception e)
            {
                LogBoth("FRAMEEVENTS dump failed: " + e.GetType().Name + " " + e.Message);
            }
        }

        private void PerfReset()
        {
            ResetPerfCpuSample();
            profilerState.profileFramePending = false;
            for (int i = 0; i < PerfBuckets; i++)
            {
                perfFrameHistogram[i] = 0;
                perfReceiveHistogram[i] = 0;
                perfDelayHistogram[i] = 0;
            }
            perfFrameSamples = 0;
            perfFrameOver50 = 0;
            perfFrameOver100 = 0;
            perfFrameMaxMs = 0.0;
            perfReceiveSamples = 0;
            perfReceiveMaxMs = 0.0;
            perfReceiveTotalMs = 0.0;
            receiveLatencyCore.Reset();
            slowHandlerSamples.Clear();
            perfDelaySamples = 0;
            perfDelayMaxMs = 0.0;
            perfPluginSamples = 0;
            perfPluginMaxMs = 0.0;
            perfStallsAttributed = 0;
            perfCpuSamples = 0;
            perfCpuMaxMs = 0.0;
            perfGcStalls = 0;
            perfStallsOther = 0;
            perfGc0Total = 0;
            perfLastGc0 = GC.CollectionCount(0);
            perfDescheduledStalls = 0;
            perfFrameWorkSamples = 0;
            perfFrameWorkMaxMs = 0.0;
            perfFrameWorkMs = 0.0;
            perfFrameWorstItemMs = 0.0;
            perfFrameItemsMs = 0.0;
            perfFrameItems = 0;
            perfFrameItemsPeak = 0;
            perfFrameOverBudgetFrames = 0;
            perfFrameGcOver = 0;
            perfFrameOverBudgetMaxMs = 0.0;
            perfFrameExplainedOver = 0;
            perfSingleItemMaxMs = 0.0;
            perfItemClasses.Clear();
            perfItemClassOverflow = 0;
            for (int i = 0; i < PerfBuckets; i++) perfFrameWorkHistogram[i] = 0;
            for (int i = 0; i < PerfBuckets; i++) perfCpuHistogram[i] = 0;
            perfFramePluginMs = 0.0;
            for (int i = 0; i < PerfBuckets; i++) perfPluginHistogram[i] = 0;
            perfWindowStart = -1.0;
        }

        // One gameplay frame.  Scene-load frames never reach here (the caller
        // filters them), so the distribution describes combat, not loading.
        // This is also where the per-frame receive-path budget is classified:
        // the pump and every deferred item accumulated since the previous frame
        // were the work the plan budgets at 2ms/frame (4ms while a short
        // critical backlog drains, plan 7.1).  A frame that exceeded the burst
        // budget because of ONE long native call is an acknowledged single-item
        // overrun (plan 7.1: a 20ms native call cannot be pre-empted, it must be
        // recorded, not hidden); a frame over budget where no single item
        // dominates is accumulation and is counted as a violation.
        // 每跑必看卡顿（用户重申 2026-09-20）：与 CSV 特性解耦的最小环形缓冲 ——
        // 无论 `-etgm-frame-series` 是否开，都会周期性往日志里写一行 `FRAME-STATS`，
        // 这样 runner **不必依赖任何落盘文件名**就能拿到逐端 p95/max。
        private readonly float[] runFrameRing = new float[4096];
        private readonly float[] sortedFrameTimes = new float[4096];
        private long runOver100WithGc, runOver100PluginMajority, runOver100GcAndPlugin;
        private long guiHeapGrowth, guiFrameGrowth, guiFrameTicks;
        private long guiSampleFrames;
        private int runFrameWrite;
        private long runFrameTotal;
        private float runFrameNextLog;

        private void LogRunFrameStats()
        {
            int count = (int)Math.Min(runFrameTotal, (long)runFrameRing.Length);
            if (count <= 0) return;
            float[] copy = sortedFrameTimes;
            Array.Copy(runFrameRing, copy, count);
            Array.Sort(copy, 0, count);
            float sum = 0f;
            for (int i = 0; i < count; i++) sum += copy[i];
            float avg = sum / count;
            float p95 = copy[Math.Min(count - 1, (int)(count * 0.95f))];
            // #242 验收要的是 p99 与 >100ms 帧数。此前只有 p95/max，两个不同长度的窗口无法比较
            // "p99=86.8 / >100ms=46" 这类基线；这里在已经排好序的窗口副本上直接数，零额外分配。
            float p99 = copy[Math.Min(count - 1, (int)(count * 0.99f))];
            int over50 = 0, over100 = 0;
            for (int i = 0; i < count; i++)
            {
                if (copy[i] > 50f) over50++;
                if (copy[i] > 100f) over100++;
            }
            float max = copy[count - 1];
            LogBoth("FRAME-STATS tag=" + (Instance != null && !string.IsNullOrEmpty(Instance.tag) ? Instance.tag : "-")
                // 时间戳让"同窗口"可以跨 run 对齐：没有它只能按 15s 行号猜窗口。
                + " t=" + Time.unscaledTime.ToString("0.00", CultureInfo.InvariantCulture)
                + " frames=" + runFrameTotal + " window=" + count
                + " over100Total=" + profilerState.runFramesOver100.ToString(CultureInfo.InvariantCulture)
                + " avgMs=" + avg.ToString("0.##", CultureInfo.InvariantCulture)
                + " p95Ms=" + p95.ToString("0.##", CultureInfo.InvariantCulture)
                + " p99Ms=" + p99.ToString("0.##", CultureInfo.InvariantCulture)
                + " over50=" + over50.ToString(CultureInfo.InvariantCulture)
                + " over100=" + over100.ToString(CultureInfo.InvariantCulture)
                + " maxMs=" + max.ToString("0.##", CultureInfo.InvariantCulture)
                + " over100WithGcTotal=" + runOver100WithGc + " over100PluginMajorityTotal=" + runOver100PluginMajority
                + " over100BothTotal=" + runOver100GcAndPlugin
                + " guiKBPerFrame=" + (guiHeapGrowth / (1024.0 * Math.Max(1L, guiSampleFrames))).ToString("0.##", CultureInfo.InvariantCulture));
            guiHeapGrowth = guiSampleFrames = 0;
        }

        private void PerfFrame(double frameMs)
        {
            if (!profileEnabled) return;
            runFrameRing[runFrameWrite] = (float)frameMs;
            runFrameWrite = (runFrameWrite + 1) % runFrameRing.Length;
            runFrameTotal++;
            if (frameMs > 100.0) profilerState.runFramesOver100++;
            if (runFrameNextLog <= 0f) runFrameNextLog = Time.unscaledTime + 15f;
            else if (Time.unscaledTime >= runFrameNextLog)
            {
                runFrameNextLog = Time.unscaledTime + 15f;
                LogRunFrameStats();
            }
            // V-1 遗留①：全帧序列（默认关）。环形写入，回绕即覆盖最旧的一帧。
            if (frameSeriesEnabled)
            {
                if (frameSeries == null) frameSeries = new float[FrameSeriesCapacity];
                frameSeries[frameSeriesWrite] = (float)frameMs;
                frameSeriesWrite++;
                frameSeriesTotal++;
                if (frameSeriesWrite >= FrameSeriesCapacity)
                {
                    // 缓冲满 = 一段完整的真实帧序，先落盘再继续覆盖最旧的一帧。
                    frameSeriesWrite = 0;
                    DumpFrameSeries();
                }
                // 每跑必看卡顿（用户重申 2026-09-20）：夹具进程通常被 harness 直接结束，
                // 等"环形缓冲写满"才落盘的话短跑什么都留不下 —— 这里每 15 秒落一段。
                if (frameSeriesLastDump <= 0f) frameSeriesLastDump = Time.unscaledTime;
                else if (Time.unscaledTime - frameSeriesLastDump >= 15f)
                {
                    frameSeriesLastDump = Time.unscaledTime;
                    DumpFrameSeries();
                }
            }
            perfFrameSamples++;
            perfFrameHistogram[PerfBucket(frameMs, PerfFrameBucketMs)]++;
            if (frameMs > perfFrameMaxMs) perfFrameMaxMs = frameMs;
            if (frameMs > 50.0) perfFrameOver50++;
            if (frameMs > 100.0) perfFrameOver100++;
            perfFrameWorkSamples++;
            perfFrameWorkHistogram[PerfBucket(perfFrameWorkMs, PerfReceiveBucketMs)]++;
            if (perfFrameWorkMs > perfFrameWorkMaxMs) perfFrameWorkMaxMs = perfFrameWorkMs;
            if (perfFrameWorkMs > PerfFrameWorkBurstMs)
            {
                // The plan's frame budget is a scheduling budget with recorded
                // single-item overruns, not a pre-emptible hard real-time cap
                // (plan 7.1): the part of this frame above the burst budget has
                // to be explained by measured deferred items.  Whatever is left
                // unexplained is accumulation and fails.
                double excess = perfFrameWorkMs - PerfFrameWorkBurstMs;
                if (perfFrameItemsMs >= excess - 0.01)
                {
                    perfFrameExplainedOver++;
                    if (perfFrameWorstItemMs > perfSingleItemMaxMs) perfSingleItemMaxMs = perfFrameWorstItemMs;
                }
                else if (perfLastFrameGc0 > 0)
                {
                    // A gen0 collection inside the receive path inflates the
                    // frame without any measured item: the same independent
                    // evidence the stall classification uses (GC count per
                    // frame) separates it from unexplained accumulation.  It is
                    // recorded, never hidden.
                    perfFrameGcOver++;
                }
                else
                {
                    perfFrameOverBudgetFrames++;
                    if (perfFrameWorkMs > perfFrameOverBudgetMaxMs) perfFrameOverBudgetMaxMs = perfFrameWorkMs;
                }
            }
            if (perfFrameItems > perfFrameItemsPeak) perfFrameItemsPeak = perfFrameItems;
            perfFrameWorkMs = 0.0;
            perfFrameWorstItemMs = 0.0;
            perfFrameItemsMs = 0.0;
            perfFrameItems = 0;
            double now = profileClock.Elapsed.TotalSeconds;
            if (perfWindowStart < 0.0) perfWindowStart = now;
            if (!perfReportAlways || now - perfWindowStart < PerfReportSeconds) return;
            perfWindowStart = now;
            LogBoth(PerfLine("PERF"));
        }

        // Wall time of one whole PumpReceive call: read + validate + handle.
        private void PerfReceive(double ms)
        {
            if (!profileEnabled) return;
            perfReceiveSamples++;
            perfReceiveHistogram[PerfBucket(ms, PerfReceiveBucketMs)]++;
            perfReceiveTotalMs += ms;
            if (ms > perfReceiveMaxMs) perfReceiveMaxMs = ms;
            perfFrameWorkMs += ms;
        }

        // One measured piece of receive-path work inside this frame (a single
        // datagram handler, or a deferred application): the per-frame budget
        // classification uses these to tell an acknowledged single-item
        // overrun from unexplained accumulation.
        private void PerfFrameItem(double ms)
        {
            if (!profileEnabled) return;
            perfFrameItems++;
            perfFrameItemsMs += ms;
            if (ms > perfFrameWorstItemMs) perfFrameWorstItemMs = ms;
        }

        // A deferred network application (blank replay, environment break,
        // deferred hit, parked replay) measured with the same Stopwatch class
        // as the pump.  It is *not* folded into the per-datagram receive
        // percentile: that percentile is the plan's per-packet pump budget
        // (2ms/4ms), whose sample population would otherwise be whatever mix of
        // packets and deferred items the session happened to produce.  It feeds
        // the per-frame receive-path total above instead, so the pump cannot
        // look fast while the same frame's real work moved elsewhere (review
        // P1-06), and its own duration distribution is reported separately.
        private void PerfDeferredWork(double ms, string phase)
        {
            if (!profileEnabled) return;
            perfDeferredSamples++;
            perfDeferredHistogram[PerfBucket(ms, PerfReceiveBucketMs)]++;
            profilerState.perfDeferredTotalMs += ms;
            if (ms > perfDeferredMaxMs) perfDeferredMaxMs = ms;
            if (ms > profilerState.perfDeferredWorstMs)
            {
                profilerState.perfDeferredWorstMs = ms;
                perfDeferredWorstPhase = phase;
            }
            // R6-P04 (plan 9.4 step 7): a deferred item is a native call this mod
            // runs as one unit - TickDeferredBlanks, an environment replay, a
            // terminal answer - so it can neither be split across frames nor be
            // moved outside the timed region without lying about the frame.  Every
            // class therefore publishes its own sample count, worst real duration
            // and over-budget count, and an item above the frame burst budget marks
            // itself unschedulable in the governor instead of disappearing.
            PerfItemClass stat = PerfItemClassFor(phase);
            stat.samples++;
            stat.totalMs += ms;
            if (ms > stat.maxMs) stat.maxMs = ms;
            if (ms > FrameWorkGovernor.BurstBudgetMs)
            {
                stat.overBudget++;
                stat.unschedulable++;
                workGovernor.NoteUnschedulable();
            }
            perfFrameWorkMs += ms;
            PerfFrameItem(ms);
        }

        // receivedAt -> appliedAt for one transaction, in milliseconds.  The
        // queueing rule in the plan is about the local message queue, so the
        // deferred business queues report into the same family as the packet
        // delay histogram instead of staying invisible.
        private void PerfBusinessApplied(float receivedAt, string phase)
        {
            if (!profileEnabled) return;
            double ms = (Time.unscaledTime - receivedAt) * 1000.0;
            if (ms < 0.0) ms = 0.0;
            perfAppliedSamples++;
            perfAppliedDelayHistogram[PerfBucket(ms, PerfDelayBucketMs)]++;
            if (ms > perfAppliedMaxMs) perfAppliedMaxMs = ms;
            if (ms > perfAppliedWorstMs)
            {
                perfAppliedWorstMs = ms;
                perfAppliedWorstPhase = phase == null ? "" : phase;
            }
            if (ms > perfAppliedWindowMaxMs)
            {
                perfAppliedWindowMaxMs = ms;
                perfAppliedWindowWorstPhase = phase == null ? "" : phase;
            }
        }

        // Fixture entry (four-player R6-P02): open a fresh commit-age window so
        // the flood tier measures its own interval instead of the whole session.
        internal void PerfResetAppliedWindow()
        {
            perfAppliedWindowMaxMs = 0.0;
            perfAppliedWindowWorstPhase = "";
        }

        private void PerfDangerSpawn(double ms)
        {
            if (!profileEnabled) return;
            if (ms < 0.0) ms = 0.0;
            perfDangerSpawnSamples++;
            perfDangerSpawnHistogram[PerfBucket(ms, PerfDelayBucketMs)]++;
            if (ms > profilerState.perfDangerSpawnMaxMs) profilerState.perfDangerSpawnMaxMs = ms;
        }

        private void PerfDangerTerminal(double ms)
        {
            if (!profileEnabled) return;
            if (ms < 0.0) ms = 0.0;
            perfDangerTerminalSamples++;
            perfDangerTerminalHistogram[PerfBucket(ms, PerfDelayBucketMs)]++;
            if (ms > profilerState.perfDangerTerminalMaxMs) profilerState.perfDangerTerminalMaxMs = ms;
        }

        private void PerfReceiveBytes(int bytes)
        {
            if (!profileEnabled) return;
            profileInPackets++;
            profileInBytes += bytes;
        }

        // Per-frame spawn peaks: counted where the replica is really created.
        private void PerfRemoteProjectileSpawn()
        {
            perfFrameProjectileSpawns++;
        }

        private void PerfEnemyReplicaSpawn()
        {
            perfFrameEnemySpawns++;
        }

        // Total plugin work in one frame (all phases), so a slow frame can be
        // attributed to this mod or to the machine/native game.
        private void PerfPlugin(double ms)
        {
            if (!profileEnabled) return;
            perfPluginSamples++;
            perfPluginHistogram[PerfBucket(ms, PerfReceiveBucketMs)]++;
            if (ms > perfPluginMaxMs) perfPluginMaxMs = ms;
        }

        private void ResetPerfCpuSample()
        {
            profilerState.perfCpuBaselineValid = false;
            profilerState.perfGcBaselineValid = false;
            perfLastFrameCpuValid = false;
            perfLastFrameCpuMs = 0.0;
            perfLastFrameGc0 = 0;
        }

        private string PerfCpuLabel()
        {
            return perfLastFrameCpuValid
                ? perfLastFrameCpuMs.ToString("0.0", CultureInfo.InvariantCulture) + "ms"
                : "unknown";
        }

        private void PerfCpu(double frameMs)
        {
            perfLastFrameCpuValid = false;
            perfLastFrameCpuMs = 0.0;
            perfLastFrameGc0 = 0;
            if (!profileEnabled)
            {
                profilerState.perfCpuBaselineValid = false;
                profilerState.perfGcBaselineValid = false;
                return;
            }
            // #E4: Sample GC.CollectionCount(0) unconditionally when profiling is enabled,
            // decoupled from perfReportAlways, so Boehm STW GC pauses are not misattributed as STALL-OURS.
            int gc0 = GC.CollectionCount(0);
            if (!profilerState.perfGcBaselineValid)
            {
                perfLastGc0 = gc0;
                profilerState.perfGcBaselineValid = true;
            }
            else
            {
                int gcDelta = gc0 - perfLastGc0;
                perfLastGc0 = gc0;
                if (gcDelta > 0)
                {
                    perfLastFrameGc0 = gcDelta;
                    perfGc0Total += gcDelta;
                }
            }
            if (!perfReportAlways)
            {
                profilerState.perfCpuBaselineValid = false;
                return;
            }
            TimeSpan cpu;
            try
            {
                if (profilerState.perfProcess == null) profilerState.perfProcess = Process.GetCurrentProcess();
                cpu = profilerState.perfProcess.TotalProcessorTime;
            }
            catch (Exception) { profilerState.perfProcess = null; profilerState.perfCpuBaselineValid = false; return; }
            if (!profilerState.perfCpuBaselineValid)
            {
                profilerState.perfLastCpu = cpu;
                profilerState.perfCpuBaselineValid = true;
                return;
            }
            double cpuMs = (cpu - profilerState.perfLastCpu).TotalMilliseconds;
            profilerState.perfLastCpu = cpu;
            if (cpuMs < 0.0) return;
            perfLastFrameCpuValid = true;
            perfCpuSamples++;
            perfCpuHistogram[PerfBucket(cpuMs, PerfFrameBucketMs)]++;
            if (cpuMs > perfCpuMaxMs) perfCpuMaxMs = cpuMs;
            perfLastFrameCpuMs = cpuMs;
        }

        // receivedAt -> appliedAt for one datagram, including any time spent in
        // the deferred queue.  This is the plan's "本机消息排队" metric.
        private void PerfDelay(double ms)
        {
            if (!profileEnabled) return;
            perfDelaySamples++;
            perfDelayHistogram[PerfBucket(ms, PerfDelayBucketMs)]++;
            if (ms > perfDelayMaxMs) perfDelayMaxMs = ms;
        }

        private readonly List<KeyValuePair<string, double>> sortedPhases = new List<KeyValuePair<string, double>>(32);

        private void SortProfilePhases(Dictionary<string, double> source)
        {
            sortedPhases.Clear();
            foreach (var phase in source) sortedPhases.Add(phase);
            sortedPhases.Sort(delegate(KeyValuePair<string, double> a, KeyValuePair<string, double> b)
                { return b.Value.CompareTo(a.Value); });
        }

        private string TopFramePhases(int count)
        {
            SortProfilePhases(profileFramePhases);
            List<KeyValuePair<string, double>> phases = sortedPhases;
            StringBuilder text = new StringBuilder();
            for (int i = 0; i < Math.Min(count, phases.Count); i++)
                if (phases[i].Value > 0.0005)
                    text.Append(' ').Append(phases[i].Key).Append('=')
                        .Append((phases[i].Value * 1000.0).ToString("0.0")).Append("ms");
            return text.ToString();
        }

        private double PerfFrameMedian()
        {
            return PerfQuantile(perfFrameHistogram, PerfFrameBucketMs, perfFrameSamples, 0.5);
        }

        // R6-P12: the per-type invalid-packet tally, so a wrapped datagram rejected by
        // the completeness check can be told apart from one that never arrived.
        internal long PerfInvalidCount(byte type)
        {
            long count;
            return profilerState.profileRecvInvalid.TryGetValue(type, out count) ? count : 0L;
        }

        private string PerfLine(string tag)
        {
            double frameP50 = PerfQuantile(perfFrameHistogram, PerfFrameBucketMs, perfFrameSamples, 0.5);
            double frameP95 = PerfQuantile(perfFrameHistogram, PerfFrameBucketMs, perfFrameSamples, 0.95);
            double frameP99 = PerfQuantile(perfFrameHistogram, PerfFrameBucketMs, perfFrameSamples, 0.99);
            double rxP50 = PerfQuantile(perfReceiveHistogram, PerfReceiveBucketMs, perfReceiveSamples, 0.5);
            double rxP95 = PerfQuantile(perfReceiveHistogram, PerfReceiveBucketMs, perfReceiveSamples, 0.95);
            double rxP99 = PerfQuantile(perfReceiveHistogram, PerfReceiveBucketMs, perfReceiveSamples, 0.99);
            double delayP50 = PerfQuantile(perfDelayHistogram, PerfDelayBucketMs, perfDelaySamples, 0.5);
            double delayP95 = PerfQuantile(perfDelayHistogram, PerfDelayBucketMs, perfDelaySamples, 0.95);
            double delayP99 = PerfQuantile(perfDelayHistogram, PerfDelayBucketMs, perfDelaySamples, 0.99);
            StringBuilder line = new StringBuilder();
            line.Append(tag).Append(" frames=").Append(perfFrameSamples)
                .Append(" frameP50=").Append(frameP50.ToString("0.0"))
                .Append(" frameP95=").Append(frameP95.ToString("0.0"))
                .Append(" frameP99=").Append(frameP99.ToString("0.0"))
                .Append(" frameMax=").Append(perfFrameMaxMs.ToString("0.0"))
                .Append(" stalls50=").Append(perfFrameOver50)
                .Append(" stalls100=").Append(perfFrameOver100)
                .Append(" | rx p50=").Append(rxP50.ToString("0.00"))
                .Append(" p95=").Append(rxP95.ToString("0.00"))
                .Append(" p99=").Append(rxP99.ToString("0.00"))
                .Append(" avg=").Append((perfReceiveSamples > 0 ? perfReceiveTotalMs / perfReceiveSamples : 0.0).ToString("0.00"))
                .Append(" max=").Append(perfReceiveMaxMs.ToString("0.00"))
                .Append(" | delay p50=").Append(delayP50.ToString("0.0"))
                .Append(" p95=").Append(delayP95.ToString("0.0"))
                .Append(" p99=").Append(delayP99.ToString("0.0"))
                .Append(" max=").Append(perfDelayMaxMs.ToString("0.0"))
                .Append(" | plugin p50=").Append(PerfQuantile(perfPluginHistogram, PerfReceiveBucketMs, perfPluginSamples, 0.5).ToString("0.00"))
                .Append(" p95=").Append(PerfQuantile(perfPluginHistogram, PerfReceiveBucketMs, perfPluginSamples, 0.95).ToString("0.00"))
                .Append(" p99=").Append(PerfQuantile(perfPluginHistogram, PerfReceiveBucketMs, perfPluginSamples, 0.99).ToString("0.00"))
                .Append(" max=").Append(perfPluginMaxMs.ToString("0.00"))
                .Append(" netStalls=").Append(perfStallsAttributed)
                .Append(" | processCpuMs p50=").Append(PerfQuantile(perfCpuHistogram, PerfFrameBucketMs, perfCpuSamples, 0.5).ToString("0.0"))
                .Append(" p95=").Append(PerfQuantile(perfCpuHistogram, PerfFrameBucketMs, perfCpuSamples, 0.95).ToString("0.0"))
                .Append(" max=").Append(perfCpuMaxMs.ToString("0.0"))
                .Append(" descheduled=").Append(perfDescheduledStalls)
                .Append(" gc0=").Append(perfGc0Total).Append(" gcStalls=").Append(perfGcStalls)
                .Append(" otherStalls=").Append(perfStallsOther);
            if (frameP50 > 0.0)
                line.Append(" delayP95Frames=").Append((delayP95 / frameP50).ToString("0.00"));
            line.Append(" appliedMaxPhase=")
                .Append(perfAppliedWorstPhase.Length == 0 ? "none" : perfAppliedWorstPhase)
                .Append("@").Append(perfAppliedWorstMs.ToString("0.0"));
            line.Append(" appliedWindowMaxPhase=")
                .Append(perfAppliedWindowWorstPhase.Length == 0 ? "none" : perfAppliedWindowWorstPhase)
                .Append("@").Append(perfAppliedWindowMaxMs.ToString("0.0"));
            // R6-P04: the per-class native-item matrix, worst class first, so a
            // frame whose overshoot is one real native call can be read off the
            // same line as its budget classification.
            line.Append(" itemClasses=").Append(perfItemClasses.Count)
                .Append(" items=").Append(PerfItemClassSamplesTotal())
                .Append(" itemOver=").Append(PerfItemClassOverBudgetTotal())
                .Append(" itemWorst=").Append(PerfItemWorstClassName().Length == 0
                    ? "none" : PerfItemWorstClassName())
                .Append("@").Append(PerfItemClassMaxMs(PerfItemWorstClassName()).ToString("0.00"))
                .Append(" itemOverflow=").Append(perfItemClassOverflow);
            foreach (KeyValuePair<string, PerfItemClass> pair in perfItemClasses)
                line.Append(" item.").Append(pair.Key).Append("=").Append(pair.Value.samples)
                    .Append("/").Append(pair.Value.maxMs.ToString("0.00"))
                    .Append("/").Append(pair.Value.overBudget);
            // R6-P09: the mesh sender's own accounting rides the PERF line so the
            // real (four native beam weapons) mesh load can be calibrated from any
            // -etgm-perf run, not only from the synthetic three-way stage.  Every
            // field is this process's own counter; "dirtyMsMax" is the worst time
            // from a mesh's state first differing to its frame committing.
            line.Append(" | mesh local=").Append(localPlayerMeshes.Count)
                .Append(" bytes=").Append(playerMeshBytesSent)
                .Append(" skipped=").Append(meshSkippedUnchanged)
                .Append(" superseded=").Append(meshSupersededFrames)
                .Append(" chunks=").Append(meshChunksSent)
                .Append(" deferrals=").Append(meshBudgetDeferrals)
                .Append(" windowRejects=").Append(meshWindowRejects)
                .Append(" queuedFrames=").Append(meshQueuedFrames)
                .Append(" queuedBytes=").Append(meshQueuedSendBytes)
                .Append(" sendMsMax=").Append(meshFrameSendMsMax)
                .Append(" overWindow=").Append(meshFramesOverWindow)
                .Append(" dirtyMsMax=").Append(meshDirtyLatencyMsMax)
                .Append(" frameBytesMax=").Append(meshFrameBytesMax)
                .Append(" tickBytesMax=").Append(meshTickBytesMax)
                .Append(" tickFramesMax=").Append(meshTickFramesMax)
                .Append(" budgetBytes=").Append(MeshSendBytesPerTick)
                .Append(" budgetFrames=").Append(MeshSendFramesPerTick);
            line.Append(" | ").Append(workGovernor.ReportLine());
            return line.ToString();
        }

        private double profileRealFrameMs;
        // R6 (plan 9.1/9.2): the governor owns the one per-frame work budget and
        // the phase interval accounting; the profiler only publishes its line.
        internal readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private uint perfFrameId;
        private uint loadingBeginFrame, loadingEndFrame;
        private long loadingPhases;
        private double loadingSpanMs;
        private bool loadingActive;
        // Per-frame phase breakdown, only kept so a stall can name the phase
        // that caused it instead of reporting a whole-window total.
        private readonly Dictionary<string, double> profileFramePhases = new Dictionary<string, double>();
        private const int GhostProfilePlayers = 0;
        private const int GhostProfileCompanions = 1;
        private const int GhostProfileEnemies = 2;
        private const int GhostProfileEnemyStatus = 3;
        private const int GhostProfileCorpseAndMisc = 4;
        private static readonly string[] GhostProfileNames = { "players", "companions", "enemies", "enemyStatus", "corpseMisc" };

        private readonly CombatProfile combatProfile = new CombatProfile();
        // Read Unity's frame number only on a new peak, without allocating at each mark.
        private static readonly Func<int> CombatProfileFrameNumber = delegate { return Time.frameCount; };

        private void ProfileCombatBegin()
        {
            if (profileEnabled) combatProfile.Begin(profileClock.ElapsedTicks);
        }

        private void ProfileCombatMark(CombatProfilePart part)
        {
            if (profileEnabled)
                combatProfile.Mark(part, profileClock.ElapsedTicks, Stopwatch.Frequency, CombatProfileFrameNumber);
        }

        private void ClearCombatProfileFrame() { combatProfile.ClearFrame(); }
        private string CombatProfileFrameDetails() { return combatProfile.FrameDetails(); }
        private void ReportCombatProfile() { combatProfile.Report(verboseLogs || perfReportAlways, this); }
        private void ResetCombatProfileWindow() { combatProfile.ResetWindow(); }

        private long ProfileGhostBegin()
        {
            return profileEnabled ? profileClock.ElapsedTicks : 0L;
        }

        private void ProfileGhostPart(int part, long startTicks)
        {
            if (!profileEnabled) return;
            double milliseconds = ProfileSeconds(profileClock.ElapsedTicks - startTicks) * 1000.0;
            profilerState.ghostProfileCount[part]++;
            profilerState.ghostProfileTotalMs[part] += milliseconds;
            if (milliseconds > profilerState.ghostProfileMaxMs[part])
            {
                profilerState.ghostProfileMaxMs[part] = milliseconds;
                profilerState.ghostProfilePeakFrame[part] = Time.frameCount;
            }
        }

        private void ReportGhostProfile()
        {
            if (!profileEnabled) return;
            StringBuilder line = new StringBuilder("PROFILE   ghostParts:");
            for (int part = 0; part < GhostProfileNames.Length; part++)
                line.Append(' ').Append(GhostProfileNames[part])
                    .Append("[n=").Append(profilerState.ghostProfileCount[part])
                    .Append(" total=").Append(profilerState.ghostProfileTotalMs[part].ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms max=").Append(profilerState.ghostProfileMaxMs[part].ToString("0.000", CultureInfo.InvariantCulture))
                    .Append("ms peakFrame=").Append(profilerState.ghostProfilePeakFrame[part]).Append(']');
            LogBoth(line.ToString());
        }

        private double ProfileSeconds(long ticks)
        {
            return (double)ticks / Stopwatch.Frequency;
        }

        private void ProfileBegin()
        {
            profilerState.profileMarkTicks = profileClock.ElapsedTicks;
        }

        // Real frame delta, kept apart from the plugin's own Update duration:
        // feeding the plugin duration into the frame distribution made every
        // healthy frame look like 0ms and hid the actual pacing.
        private void ProfileBeginFrame(float unscaledDeltaSeconds)
        {
            profileRealFrameMs = unscaledDeltaSeconds * 1000.0;
            if (!profileEnabled) ResetPerfCpuSample();
            else if (profilerState.profileFramePending) CompleteProfileFrame(profilerState.profilePendingSeconds);
            else
            {
                ResetPerfCpuSample();
                PerfCpu(0.0);
            }
            profilerState.profileFramePending = false;
            perfFramePluginMs = 0.0;
            profileFramePhases.Clear();
            perfFrameWorkMs = 0.0;
            perfFrameWorstItemMs = 0.0;
            perfFrameItemsMs = 0.0;
            perfFrameItems = 0;
            perfFrameProjectileSpawns = 0;
            perfFrameEnemySpawns = 0;
            ClearCombatProfileFrame();
        }

        private void ProfileMark(string phase)
        {
            long now = profileClock.ElapsedTicks;
            double delta = ProfileSeconds(now - (long)profilerState.profileMarkTicks);
            profilerState.profileMarkTicks = now;
            if (!profileEnabled) return;
            double total;
            profileTotals.TryGetValue(phase, out total);
            profileTotals[phase] = total + delta;
            double framePhase;
            profileFramePhases.TryGetValue(phase, out framePhase);
            profileFramePhases[phase] = framePhase + delta;
            perfFramePluginMs += delta * 1000.0;
        }

        // One datagram: classify by inner message type, record its size and
        // how long its handler took.  The stopwatch read is the only cost.
        private void ProfileDatagram(byte[] data, int offset, int count, long startTicks, long receivedTicks)
        {
            if (!profileEnabled) return;
            byte type = InnerMessageType(data, offset, count);
            long nowTicks = profileClock.ElapsedTicks;
            long ticks = nowTicks - startTicks;
            // receivedAt -> appliedAt, including any time this datagram spent
            // in our own deferred queue.
            PerfDelay(ProfileSeconds(nowTicks - receivedTicks) * 1000.0);
            Bump(profilerState.profileRecvCount, type, 1L);
            Bump(profilerState.profileRecvBytes, type, count);
            Bump(profilerState.profileHandlerTicks, type, ticks);
            long previousMax;
            if (!profilerState.profileHandlerMaxTicks.TryGetValue(type, out previousMax) || ticks > previousMax)
                profilerState.profileHandlerMaxTicks[type] = ticks;
            profilerState.profileRecvTotal++;
        }

        private void ProfileCoalescedChild(byte type, long ticks)
        {
            profilerState.profileCoalescedChildren[type].count++;
            profilerState.profileCoalescedChildren[type].totalTicks += ticks;
            if (ticks > profilerState.profileCoalescedChildren[type].maxTicks) profilerState.profileCoalescedChildren[type].maxTicks = ticks;
        }

        private void ProfileInvalidPacket(byte type)
        {
            if (!profileEnabled) return;
            profilerState.profileRecvInvalidTotal++;
            Bump(profilerState.profileRecvInvalid, type, 1L);
        }

        // Packets carry entity records: 24 bullets in one datagram is not one
        // unit of work, so the two counts are reported separately.
        private void ProfileEntityRecords(int count)
        {
            if (profileEnabled) profilerState.profileEntityRecords += count;
        }

        // R6 (plan 9.2.3): raw kernel receive bytes, named for what it is.
        private void ProfileKernelPendingBytes(int depth)
        {
            if (!profileEnabled) return;
            profilerState.profileQueueSamples++;
            profilerState.profileQueueDepthTotal += depth;
            if (depth > profileQueueDepthMax) profileQueueDepthMax = depth;
            int bucket = depth / 16;
            if (bucket >= QueueBuckets) bucket = QueueBuckets - 1;
            profilerState.profileQueueHistogram[bucket]++;
        }

        // A newer sample for an entity that already had one pending: the older
        // one is dropped, so the queue stays bounded instead of banking work.
        private void ProfileMergedSample()
        {
            if (profileEnabled) profilerState.profileMerged++;
        }

        // B1: enemy samples discarded because their per-entity sequence was not
        // newer than the last one applied.  Visible side of the ordering rule.
        private void ProfileStaleSample(long count)
        {
            if (profileEnabled) profileStaleSamples += count;
        }

        private void ProfileSend(int bytes)
        {
            if (!profileEnabled) return;
            profilerState.profileSends++;
            profilerState.profileSendBytes += bytes;
        }

        private void ProfileSpawn()
        {
            if (profileEnabled) profilerState.profileSpawns++;
        }

        private void ProfileLookup()
        {
            if (profileEnabled) profilerState.profileLookups++;
        }

        private void ProfileLog()
        {
            if (profileEnabled) profilerState.profileLogs++;
        }

        private void ProfileRetry()
        {
            if (profileEnabled) profilerState.profileRetries++;
        }

        private void ProfileDeferred()
        {
            if (profileEnabled) profilerState.profileDeferred++;
        }

        // Value at the given quantile from the bucket histogram; the bucket
        // width bounds the error at 16 datagrams.
        private int ProfileQueueQuantile(double quantile)
        {
            if (profilerState.profileQueueSamples <= 0) return 0;
            long target = (long)(profilerState.profileQueueSamples * quantile);
            long seen = 0;
            for (int i = 0; i < QueueBuckets; i++)
            {
                seen += profilerState.profileQueueHistogram[i];
                if (seen >= target) return i * 16;
            }
            return profileQueueDepthMax > 0 ? (int)profileQueueDepthMax : 0;
        }

        private void ProfileFrame(double frameSeconds)
        {
            profilerState.profileFramePending = profileEnabled;
            if (!profileEnabled) { ResetPerfCpuSample(); return; }
            profilerState.profilePendingSeconds = frameSeconds;
            profilerState.profileFrameLoading = false;
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                profilerState.profileFrameLoading = gm != null && gm.IsLoadingLevel;
            }
            catch (Exception) { }
        }

        private void ProfileLateUpdate(long startTicks)
        {
            if (!profileEnabled || !profilerState.profileFramePending) return;
            double seconds = ProfileSeconds(profileClock.ElapsedTicks - startTicks);
            double total;
            profileTotals.TryGetValue("late", out total);
            profileTotals["late"] = total + seconds;
            double framePhase;
            profileFramePhases.TryGetValue("late", out framePhase);
            profileFramePhases["late"] = framePhase + seconds;
            perfFramePluginMs += seconds * 1000.0;
            profilerState.profilePendingSeconds += seconds;
            try
            {
                GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
                profilerState.profileFrameLoading |= gm != null && gm.IsLoadingLevel;
            }
            catch (Exception) { }
        }

        private void CompleteProfileFrame(double frameSeconds)
        {
            if (!profileEnabled) { ResetPerfCpuSample(); return; }
            double now;
            try { now = profileClock.Elapsed.TotalSeconds; }
            catch (Exception) { profileEnabled = false; return; }
            if (profileWindowStart < 0.0) profileWindowStart = now;
            perfFrameId++;
            double frameMs = frameSeconds * 1000.0;
            // The load filter must use the REAL frame interval: the plugin's
            // own Update duration stays small during a floor load, so keying
            // the filter on it let 1.5s load frames into the distribution.
            double realFrameMs = profileRealFrameMs > 0.0 ? profileRealFrameMs : frameMs;
            // A native scene load is counted separately, as the plan requires
            // ("level loads are counted on their own"): a floor load runs our
            // one-off work - ghost, enemy and mesh construction - inside frames
            // whose length is native, so leaving them in the plugin/CPU
            // distributions reports load cost as combat cost.  The long-frame
            // classification below already refuses to attribute such frames to
            // this mod, so the two views agree.
            bool loading = profilerState.profileFrameLoading;
            // Only a real load marker excludes a frame: the old "any frame over
            // 500ms is a load" rule silently removed genuine freezes from the
            // distribution (review P1-06).  A long non-load frame is counted
            // and classified like any other.
            if (loading)
            {
                ResetPerfCpuSample();
                PerfCpu(0.0);
                // R6 (plan 9.2.6): the real loading interval is marked where the
                // native flag flips, never inferred from a long-frame threshold.
                if (!loadingActive)
                {
                    loadingActive = true;
                    loadingBeginFrame = perfFrameId;
                    loadingEndFrame = 0;
                    loadingPhases++;
                }
                loadingSpanMs += realFrameMs;
                profileLoadFrames++;
                profileLoadMs += realFrameMs;
                guiFrameGrowth = guiFrameTicks = 0;
                perfFramePluginMs = 0.0;
                profileFramePhases.Clear();
                return;
            }
            if (loadingActive)
            {
                loadingActive = false;
                loadingEndFrame = perfFrameId;
                LogBoth("PROFILE load end frame=" + loadingEndFrame + " phases=" + loadingPhases
                    + " spanMs=" + loadingSpanMs.ToString("0"));
            }
            // Acceptance distribution: combat frames only, so a load cannot
            // hide (or fake) the p95/p99 the release gates talk about.
            // CPU and GC are sampled first so the stall line below can report
            // the same frame's numbers instead of the previous frame's.
            PerfCpu(realFrameMs);
            double guiMs = ProfileSeconds(guiFrameTicks) * 1000.0;
            guiFrameTicks = 0;
            perfFramePluginMs += guiMs;
            double guiTotal;
            profileTotals.TryGetValue("gui", out guiTotal);
            profileTotals["gui"] = guiTotal + guiMs / 1000.0;
            profileFramePhases["gui"] = guiMs / 1000.0;
            PerfPlugin(perfFramePluginMs);
            guiHeapGrowth += guiFrameGrowth;
            guiFrameGrowth = 0;
            guiSampleFrames++;
            if (realFrameMs > 100.0)
            {
                if (perfLastFrameGc0 > 0) runOver100WithGc++;
                if (perfFramePluginMs > realFrameMs * 0.5)
                {
                    runOver100PluginMajority++;
                    if (perfLastFrameGc0 > 0) runOver100GcAndPlugin++;
                }
            }
            if (realFrameMs > 50.0)
            {
                // Classify the stall by independent evidence, not by which
                // section the wall clock happened to be inside: a GC pause or
                // a scheduler preemption lands wherever the main thread was.
                if (perfLastFrameGc0 > 0)
                {
                    perfGcStalls++;
                    // GC-first classification must not hide mod work: a frame
                    // that collected *and* spent most of its time inside this
                    // plugin is counted separately (review P1-06: GC can be
                    // induced by our allocations).
                    if (perfFramePluginMs > realFrameMs * 0.5) perfGcWithWorkStalls++;
                }
                else if (perfLastFrameCpuValid && perfLastFrameCpuMs < realFrameMs * 0.25) perfDescheduledStalls++;
                else if (perfFramePluginMs > realFrameMs * 0.5)
                {
                    perfStallsAttributed++;
                    if (Time.unscaledTime - perfStallLogAt > 0.2f)
                    {
                        perfStallLogAt = Time.unscaledTime;
                        LogBoth("STALL-OURS frame=" + realFrameMs.ToString("0") + "ms plugin="
                            + perfFramePluginMs.ToString("0.0") + "ms cpu=" + PerfCpuLabel()
                            + " phases:" + TopFramePhases(4) + " combatParts:" + CombatProfileFrameDetails());
                    }
                }
                else perfStallsOther++;
            }
            // A burst that is heavy for this mod but still inside a normal frame
            // does not count as a stall, yet it is what the plugin p99 talks
            // about.  Name it while the phase breakdown is still available, at a
            // rate that cannot itself become the load.
            else if (perfFramePluginMs > 8.0 && Time.unscaledTime - perfBurstLogAt > (verboseLogs || perfReportAlways ? 1f : 10f))
            {
                perfBurstLogAt = Time.unscaledTime;
                LogBoth("BURST-PLUGIN frame=" + realFrameMs.ToString("0.0") + "ms plugin="
                    + perfFramePluginMs.ToString("0.0") + "ms cpu=" + PerfCpuLabel()
                    + " phases:" + TopFramePhases(4) + " combatParts:" + CombatProfileFrameDetails());
            }
            if (perfFrameProjectileSpawns > perfSpawnPeakPerFrame)
                perfSpawnPeakPerFrame = perfFrameProjectileSpawns;
            if (perfFrameEnemySpawns > perfEnemySpawnPeakPerFrame)
                perfEnemySpawnPeakPerFrame = perfFrameEnemySpawns;
            perfFrameProjectileSpawns = 0;
            perfFrameEnemySpawns = 0;
            perfFramePluginMs = 0.0;
            profileFramePhases.Clear();
            PerfFrame(realFrameMs);
            if (realFrameMs > profileFrameMaxMs) profileFrameMaxMs = realFrameMs;
            profileFrames++;
            double window = now - profileWindowStart;
            if (window < 10.0) return;
            profileWindowStart = now;
            if (profileFrames > 0 && profileFrameMaxMs > 22.0) Report(window);
            // 逐 tick 归因（纯加法，见 EtgMultiplayerTickSections.cs）：走**同一个**
            // 10s 窗口边界，但不受上面 `profileFrameMaxMs > 22.0` 的打印门控 ——
            // 主机侧 0.2/0.1ms 的窗口通常没有 >22ms 的帧，需要它照样出 TICKS 行，
            // 才能和客机逐行 diff。调用点在 `Reset()` 之前，读的正是本窗口的累计值。
            // world 段（#272m / C2-c，`ETGM_TICK_WORLD=1` 才启用）先出独立的 `TICKSW` 行族，
            // 再由既有 `TICKS` 行与 `Reset()` 收尾：插在 `ReportTickSections` **之前**是为了
            // 保持 `ReportTickSections(window);` 与 `Reset();` 的相邻关系（离线接线检查断言）。
            ReportWorldTickSection(window);
            ReportTickSections(window);
            Reset();
        }

        private void Report(double window)
        {
            double pluginMs = 0.0;
            SortProfilePhases(profileTotals);
            List<KeyValuePair<string, double>> phases = sortedPhases;
            for (int i = 0; i < phases.Count; i++) pluginMs += phases[i].Value * 1000.0;

            int readyPads = 0;
            foreach (MapPadBinding binding in mapPadBindings.Values)
                if (binding.pad != null && binding.refreshedIcon != null) readyPads++;
            StringBuilder head = new StringBuilder();
            head.Append("PROFILE window=").Append(window.ToString("0.0")).Append("s frames=").Append(profileFrames)
                .Append(" worst=").Append(profileFrameMaxMs.ToString("0")).Append("ms plugin=").Append(pluginMs.ToString("0")).Append("ms")
                .Append(" recv=").Append(profilerState.profileRecvTotal).Append(" invalid=").Append(profilerState.profileRecvInvalidTotal)
                .Append(" retries=").Append(profilerState.profileRetries).Append(" deferred=").Append(profilerState.profileDeferred)
                .Append(" merged=").Append(profilerState.profileMerged).Append(" records=").Append(profilerState.profileEntityRecords)
                .Append(" stale=").Append(profileStaleSamples)
                .Append(" roomStates=").Append(networkRooms.Count).Append(" readyPads=").Append(readyPads)
                .Append(" padLookups=").Append(mapPadLookups).Append(" padSceneScans=").Append(mapPadSceneScans)
                .Append(" padLookupMs=").Append((1000.0 * mapPadLookupTicks / System.Diagnostics.Stopwatch.Frequency).ToString("0.000"));
            // R6 (plan 9.2.3): udp.Available is the kernel receive buffer, so it is
            // labelled as bytes pending in the kernel, never as this mod's own
            // queue depth (the two were conflated under one "queueDepth" name).
            if (profilerState.profileQueueSamples > 0)
                head.Append(" kernelPendingBytesAvg=").Append((profilerState.profileQueueDepthTotal / profilerState.profileQueueSamples))
                    .Append(" kernelPendingBytesP95=").Append(ProfileQueueQuantile(0.95))
                    .Append(" kernelPendingBytesMax=").Append(profileQueueDepthMax);
            // P0-2: the counters that are actually DROPS, labelled as such and kept apart
            // from the kernel-pending bytes above.  pumpOverflow is the application-level
            // demotion loss (bounded backlog full), pumpHardStop is the frame budget
            // running out (datagrams left in the kernel, not necessarily lost), and the
            // dropped byte volume makes the two families impossible to conflate.
            head.Append(" pumpOverflow=").Append(pumpOverflow)
                .Append(" pumpOverflowBytes=").Append(pumpOverflowBytes)
                .Append(" pumpHardStop=").Append(pumpHardStop)
                .Append(" pumpLeftoverPeak=").Append(pumpLeftoverPeak)
                .Append(" recvBufferBytes=").Append(receiveBufferBytes)
                // §8.3：Sockets 的批量读是"一次读好几条、逐条交付"——物理读与 staging 残留分开报，
                // 二者相加才是这一帧真正读进本进程的总量（UDP 路径不产生这两个读数，恒为 0）。
                .Append(" recvPhys=").Append(receivePhys)
                .Append(" recvStaged=").Append(receiveStaged)
                .Append(" recvStagedFrames=").Append(receiveStagedFrames);
            // P1-1: the combat-hit split.  Average and max are per hit, so a run can tell
            // "the native damage call is the cost" from "the index/query work is the cost".
            if (profilerState.perfCombatHitSamples > 0)
                head.Append(" combatHitN=").Append(profilerState.perfCombatHitSamples)
                    .Append(" combatHitApplyAvg=").Append((profilerState.perfCombatHitApplyMs / profilerState.perfCombatHitSamples).ToString("0.###"))
                    .Append(" combatHitApplyMax=").Append(profilerState.perfCombatHitApplyMaxMs.ToString("0.###"))
                    .Append(" combatHitIndexAvg=").Append((profilerState.perfCombatHitIndexMs / profilerState.perfCombatHitSamples).ToString("0.###"))
                    .Append(" combatHitIndexMax=").Append(profilerState.perfCombatHitIndexMaxMs.ToString("0.###"));
            head.Append(" tx=").Append(profilerState.profileSends).Append(" txBytes=").Append(profilerState.profileSendBytes)
                .Append(" spawns=").Append(profilerState.profileSpawns).Append(" lookups=").Append(profilerState.profileLookups)
                .Append(" logs=").Append(profilerState.profileLogs);
            head.Append(" pendingEnemyShots=").Append(projectilesState.pendingProjectiles.Count)
                .Append(" activeEnemyShots=").Append(projectilesState.remoteProjectiles.Count)
                .Append(" active77=").Append(teammateShots.Count);
            PlayerShot oldest = null;
            foreach (PlayerShot shot in teammateShots.Values)
                if (shot.firstSeen > 0f && (oldest == null || shot.firstSeen < oldest.firstSeen)) oldest = shot;
            if (oldest != null)
                head.Append(" oldest77Slot=").Append(oldest.frame.owner).Append(" oldest77Id=").Append(oldest.frame.id)
                    .Append(" oldest77Template=").Append(oldest.frame.template).Append(" oldest77Kind=").Append(oldest.frame.kind)
                    .Append(" oldest77AgeMs=").Append(Mathf.RoundToInt((Time.unscaledTime - oldest.firstSeen) * 1000f));
            if (profileLoadFrames > 0)
                head.Append(" loadFrames=").Append(profileLoadFrames)
                    .Append(" loadMs=").Append(profileLoadMs.ToString("0"))
                    .Append(" loadPhases=").Append(loadingPhases)
                    .Append(" loadBeginFrame=").Append(loadingBeginFrame)
                    .Append(" loadEndFrame=").Append(loadingEndFrame)
                    .Append(" loadSpanMs=").Append(loadingSpanMs.ToString("0"));
            LogBoth(head.ToString());

            StringBuilder phasesLine = new StringBuilder("PROFILE   phases:");
            for (int i = 0; i < Math.Min(8, phases.Count); i++)
                if (phases[i].Value > 0.0005)
                    phasesLine.Append(' ').Append(phases[i].Key).Append('=')
                        .Append((phases[i].Value * 1000.0).ToString("0")).Append("ms");
            LogBoth(phasesLine.ToString());
            ReportCombatProfile();
            ReportGhostProfile();

            // Top types by accumulated handler time, with packet and entity
            // sizes side by side so a small number of huge packets is visible.
            List<byte> types = new List<byte>(profilerState.profileHandlerTicks.Keys);
            types.Sort(delegate(byte a, byte b)
            {
                long ta, tb;
                profilerState.profileHandlerTicks.TryGetValue(a, out ta);
                profilerState.profileHandlerTicks.TryGetValue(b, out tb);
                return tb.CompareTo(ta);
            });
            for (int i = 0; i < Math.Min(6, types.Count); i++)
            {
                byte type = types[i];
                long count, ticks, maxTicks, bytes, invalid;
                profilerState.profileRecvCount.TryGetValue(type, out count);
                profilerState.profileHandlerTicks.TryGetValue(type, out ticks);
                profilerState.profileHandlerMaxTicks.TryGetValue(type, out maxTicks);
                profilerState.profileRecvBytes.TryGetValue(type, out bytes);
                profilerState.profileRecvInvalid.TryGetValue(type, out invalid);
                if (ticks <= 0) continue;
                LogBoth("PROFILE   type=0x" + type.ToString("X2")
                    + " n=" + count + " bytes=" + bytes + " total=" + (ProfileSeconds(ticks) * 1000.0).ToString("0") + "ms"
                    // P6-3：这里原为 `ToString("1")` —— `"1"` 不是合法数值格式串，.NET 按**自定义格式**
                    // 处理，数字 `1` 不含占位符 ⇒ 输出恒为字面量 "1"。于是 `max=` 永远是 `1ms`，
                    // `type=… n=212 total=3693ms max=1ms` 这类"自相矛盾"的行全部是**打印 bug**，
                    // 不是累加器口径问题（`total = Σticks`、`max = max(ticks)`，数学上必满足 total ≤ n×max）。
                    // 实测佐证：归档日志 `真实联机日志输出/` 里 **6502** 行 type 统计的 max **全部**是 `1`。
                    // 精度取 3 位：`total` 是整数毫秒（向上取整），若 `max` 只印 1 位小数，
                    // "max=0.0ms 而 total=3ms" 会**看起来**又自相矛盾（真值只是 < 0.05ms）。
                    // 印到微秒级，`total ≤ n × max` 在**打印值**上也成立。
                    + " max=" + (ProfileSeconds(maxTicks) * 1000.0).ToString("0.000") + "ms"
                    + (invalid > 0 ? " invalid=" + invalid : ""));
            }
            ReportCoalescedChildren();
        }

        private void ReportCoalescedChildren()
        {
            StringBuilder line = null;
            int slowest = 0;
            long slowestTicks = -1;
            for (int type = 0; type < profilerState.profileCoalescedChildren.Length; type++)
            {
                CoalescedChildProfile child = profilerState.profileCoalescedChildren[type];
                if (child.count == 0) continue;
                if (line == null) line = new StringBuilder("PROFILE   coalesced-children(opcode,n,totalMs,maxMs):");
                line.Append(" 0x").Append(type.ToString("X2")).Append(',').Append(child.count)
                    .Append(',').Append((ProfileSeconds(child.totalTicks) * 1000.0).ToString("0.000"))
                    .Append(',').Append((ProfileSeconds(child.maxTicks) * 1000.0).ToString("0.000"));
                if (child.maxTicks <= slowestTicks) continue;
                slowest = type;
                slowestTicks = child.maxTicks;
            }
            if (line != null)
                LogBoth(line.Append(" slowest=0x").Append(slowest.ToString("X2"))
                    .Append(" max=").Append((ProfileSeconds(slowestTicks) * 1000.0).ToString("0.000")).Append("ms").ToString());
        }

        private void Reset()
        {
            ResetCombatProfileWindow();
            Array.Clear(profilerState.ghostProfileCount, 0, profilerState.ghostProfileCount.Length);
            Array.Clear(profilerState.ghostProfileTotalMs, 0, profilerState.ghostProfileTotalMs.Length);
            Array.Clear(profilerState.ghostProfileMaxMs, 0, profilerState.ghostProfileMaxMs.Length);
            Array.Clear(profilerState.ghostProfilePeakFrame, 0, profilerState.ghostProfilePeakFrame.Length);
            profileTotals.Clear();
            profilerState.profileRecvCount.Clear();
            profilerState.profileRecvBytes.Clear();
            profilerState.profileRecvInvalid.Clear();
            profilerState.profileHandlerTicks.Clear();
            profilerState.profileHandlerMaxTicks.Clear();
            Array.Clear(profilerState.profileCoalescedChildren, 0, profilerState.profileCoalescedChildren.Length);
            profileFrameMaxMs = 0.0;
            profileFrames = 0;
            profilerState.profileRecvTotal = 0;
            profilerState.profileRecvInvalidTotal = 0;
            profilerState.profileEntityRecords = 0;
            profileQueueDepthMax = 0;
            profilerState.profileQueueDepthTotal = 0;
            profilerState.profileQueueSamples = 0;
            mapPadLookupMetrics.ResetWindow();
            profilerState.profileRetries = 0;
            profilerState.profileDeferred = 0;
            profilerState.profileMerged = 0;
            profileStaleSamples = 0;
            profilerState.profileSends = 0;
            profilerState.profileSendBytes = 0;
            profilerState.profileSpawns = 0;
            profilerState.profileLookups = 0;
            profilerState.profileLogs = 0;
            profileLoadFrames = 0;
            profileLoadMs = 0.0;
            for (int i = 0; i < QueueBuckets; i++) profilerState.profileQueueHistogram[i] = 0;
            ResetTickSectionWindow();
        }

        private static void Bump(Dictionary<byte, long> table, byte key, long amount)
        {
            long value;
            table.TryGetValue(key, out value);
            table[key] = value + amount;
        }

        // The outer datagram may be a world envelope; the interesting type is
        // the inner message the report can attribute work to.
        private static byte InnerMessageType(byte[] data)
        {
            return data == null ? (byte)0 : InnerMessageType(data, 0, data.Length);
        }

        private static byte InnerMessageType(byte[] data, int offset, int count)
        {
            if (count < 8) return 0;
            byte type = data[offset + 4];
            if (type == MsgWorldEnvelope && count >= WorldEnvelopeSize + 8) return data[offset + WorldEnvelopeSize + 4];
            return type;
        }
    }
}
