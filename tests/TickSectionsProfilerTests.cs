using System;
using System.Collections.Generic;
using System.Globalization;

// 逐 tick 归因埋点（src/EtgMultiplayerTickSections.cs）的离线用例。
// 编译方式与 tests/CombatProfileTests.cs 相同：只把**被测产品文件**和本文件交给 csc
// （-langversion:5），本文件给 partial class 补上 profiler 的最小桩件
// （Clock / profileEnabled / profileTotals / profileFrames / ProfileSeconds / LogBoth / IsClient），
// 因此不需要 Unity、BepInEx、Assembly-CSharp，也不启动游戏。
//
// 口径约定：桩里 1 个 Stopwatch tick == 1ms（ProfileSeconds(t) = t/1000 秒），
// 这样 `TickSectionMs()` 的返回值就等于 tick 数，期望值可以写成整数。
namespace EtgMultiplayer
{
    internal static class GC
    {
        internal static long used;
        internal static int reads;
        internal static long GetTotalMemory(bool force) { reads++; return used; }
    }

    internal static class Time
    {
        internal static int frameCount;
        internal static float realtimeSinceStartup;
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class Clock
        {
            public long ticks;
            public int reads;
            public long ElapsedTicks { get { reads++; return ticks; } }
        }
        private readonly Clock profileClock = new Clock();
        private bool profileEnabled;
        private readonly Dictionary<string, double> profileTotals = new Dictionary<string, double>();
        private int profileFrames;
        private bool IsClient;
        private readonly List<string> lines = new List<string>();
        private double ProfileSeconds(long ticks) { return ticks / 1000.0; }
        private void LogBoth(string text) { lines.Add(text); }

        private static int checks, failures;
        private static void Check(bool pass, string name)
        {
            checks++;
            if (!pass) { failures++; Console.WriteLine("FAIL " + name); }
        }

        // 一次 Begin/End 配对，delta 精确等于 `ms`（桩时钟按 1 tick = 1ms 走）。
        private void Mark(int slot, long ms)
        {
            long start = TickSectionBegin();
            profileClock.ticks += ms;
            TickSectionEnd(slot, start);
        }

        private const string HeaderA =
            "TICKS window=10.0s role=client frames=300 detail=on sessTick=48.0ms tailTick=80.0ms"
            + " sessPhase=60.0ms tailPhase=100.0ms residual=32.0ms active=2/36"
            + " worst=tail:TickCurrency avg=8.000ms share=62.5%";
        private const string EmptyHeader =
            "TICKS window=10.0s role=host frames=0 detail=on sessTick=0.0ms tailTick=0.0ms"
            + " sessPhase=0.0ms tailPhase=0.0ms residual=0.0ms active=0/36";

        public static int Main()
        {
            if (tickSectionAllocEnabled) return RunHeap();
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();

            // ---- 0. 结构体一次性预分配（记录路径零分配的前提） ----
            Check(p.tickSectionSamples.Length == TickSectionSlotCount
                && p.tickSectionTicks.Length == TickSectionSlotCount
                && p.tickSectionMaxTicks.Length == TickSectionSlotCount
                && p.tickSectionHistogram.Length == TickSectionSlotCount * TickSectionBuckets,
                "structures preallocated for every slot and bucket");
            Check(TickSlotCount == 36 && TickSlotSessionCount == 14, "36 slots, first 14 are session");

            // ---- 1. 关闭时：不读时钟、不记账、不出行 ----
            long disabledStart = p.TickSectionBegin();
            p.profileClock.ticks = 50;
            p.TickSectionEnd(TickSlotCurrency, disabledStart);
            Check(disabledStart == 0L && p.profileClock.reads == 0, "disabled begin reads no clock and returns 0");
            Check(GC.reads == 0, "disabled heap option reads no heap");
            Check(p.tickSectionSamples[TickSlotCurrency] == 0L, "disabled end records nothing");
            p.lines.Clear();
            p.ReportTickSections(10.0);
            Check(p.lines.Count == 0, "disabled window emits nothing");

            // ---- 2. 打开时：一次读时钟拿到原始 ticks ----
            p.profileEnabled = true;
            long s0 = p.TickSectionBegin();
            Check(s0 == 50L && p.profileClock.reads == 1, "enabled begin is a single clock read");

            // ---- 3. 累加与分位数 ----
            p.ResetTickSectionWindow();
            for (int i = 0; i < 9; i++) p.Mark(TickSlotSession, 4);
            p.Mark(TickSlotSession, 12);
            for (int i = 0; i < 10; i++) p.Mark(TickSlotCurrency, 8);
            Check(p.tickSectionSamples[TickSlotSession] == 10L && p.tickSectionTicks[TickSlotSession] == 48L,
                "sample count and accumulated ticks");
            Check(p.tickSectionMaxTicks[TickSlotSession] == 12L, "max keeps the exact worst sample");
            Check(p.TickSectionQuantile(TickSlotSession, 0.5) == 4.0, "p50 resolved on 0.25ms buckets");
            Check(p.TickSectionQuantile(TickSlotSession, 0.95) == 12.0, "p95 lands on the outlier bucket");
            Check(p.TickSectionQuantile(TickSlotCurrency, 0.5) == 8.0, "p50 of the tail slot");
            Check(p.TickSectionQuantile(TickSlotFoyerGate, 0.5) == 0.0, "unmeasured slot quantile is 0");

            // ---- 4. 汇总行：可归因总和 vs 既有聚合相位 vs residual ----
            p.profileFrames = 300;
            p.profileTotals["session"] = 0.060;
            p.profileTotals["tail"] = 0.100;
            p.IsClient = true;
            p.lines.Clear();
            p.ReportTickSections(10.0);
            Check(p.lines.Count == TickSlotCount + 1, "one header plus exactly one line per slot");
            if (p.lines.Count != TickSlotCount + 1)
            {
                Console.WriteLine("TICK-SECTIONS checks=" + checks + " failures=" + failures);
                return 1;
            }
            Check(p.lines[0] == HeaderA, "header: role, per-chain sums, phase totals and residual");
            Check(p.tickSectionTicks[TickSlotSession] == 48L, "report is read-only over the accumulators");
            Check(p.profileTotals.Count == 2 && p.profileTotals["session"] == 0.060,
                "report never touches the existing phase totals");

            // ---- 5. 明细行格式（固定顺序、零样本也打、share 相对两条链的总和） ----
            Check(p.lines[1] == "TICKS   sess:TickNativeSessionExit n=0 p50=0.00ms p95=0.00ms"
                + " max=0.00ms avg=0.000ms share=0.0%", "n=0 slot still occupies its own line");
            Check(p.lines[1 + TickSlotSession] == "TICKS   sess:TickSession n=10 p50=4.00ms p95=12.00ms"
                + " max=12.00ms avg=4.800ms share=37.5%", "session slot line: n/p50/p95/max/avg/share");
            Check(p.lines[1 + TickSlotCurrency] == "TICKS   tail:TickCurrency n=10 p50=8.00ms p95=8.00ms"
                + " max=8.00ms avg=8.000ms share=62.5%", "tail slot line: n/p50/p95/max/avg/share");
            Check((p.lines[1 + TickSlotSession].IndexOf("share=37.5%", StringComparison.Ordinal) > 0)
                && (p.lines[1 + TickSlotCurrency].IndexOf("share=62.5%", StringComparison.Ordinal) > 0)
                && (Math.Abs(37.5 + 62.5 - 100.0) < 0.0001), "shares add up to 100% of the attributable time");

            // ---- 6. 小数点与千分位必须与运行环境 culture 无关 ----
            CultureInfo prior = CultureInfo.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                p.lines.Clear();
                p.ReportTickSections(10.0);
                Check(p.lines[0] == HeaderA, "header is culture invariant");
                Check(p.lines[1 + TickSlotCurrency] == "TICKS   tail:TickCurrency n=10 p50=8.00ms p95=8.00ms"
                    + " max=8.00ms avg=8.000ms share=62.5%", "slot line is culture invariant");
            }
            finally { System.Threading.Thread.CurrentThread.CurrentCulture = prior; }

            p.Mark(TickSlotMasteryAndHiddenFloor, 6);
            p.lines.Clear();
            p.ReportTickSections(10.0);
            Check(p.lines[0].Contains("sessTick=48.0ms tailTick=86.0ms") && p.lines[0].Contains("residual=26.0ms active=3/36"),
                "Mastery and hidden floor is charged to tail rather than residual");
            Check(p.lines[1 + TickSlotMasteryAndHiddenFloor] == "TICKS   tail:TickMasteryAndHiddenFloor n=1 p50=6.00ms p95=6.00ms"
                + " max=6.00ms avg=6.000ms share=4.5%", "Mastery and hidden floor has its own named timing row");

            // ---- 7. 空窗口（主机侧那种"全部都早退"的形态） ----
            p.ResetTickSectionWindow();
            p.profileTotals.Clear();
            p.profileFrames = 0;
            p.IsClient = false;
            p.lines.Clear();
            p.ReportTickSections(10.0);
            Check(p.lines[0] == EmptyHeader, "empty window: no worst field, role=host, all zeros");
            Check(p.lines.Count == TickSlotCount + 1, "empty window still lists every slot (host/client diffable)");

            // ---- 8. 时钟回退夹 0、越界 slot 忽略 ----
            p.ResetTickSectionWindow();
            p.profileClock.ticks = 1000;
            long back = p.TickSectionBegin();
            p.profileClock.ticks = 990;
            p.TickSectionEnd(TickSlotGoop, back);
            Check(p.tickSectionSamples[TickSlotGoop] == 1L && p.tickSectionTicks[TickSlotGoop] == 0L
                && p.tickSectionMaxTicks[TickSlotGoop] == 0L, "backwards clock clamps to zero instead of wrapping");
            p.TickSectionEnd(-1, 0L);
            p.TickSectionEnd(TickSectionSlotCount, 0L);
            Check(p.tickSectionSamples[TickSlotGoop] == 1L, "out of range slot is ignored");
            p.TickSectionEnd(TickAllocSlotPumpReceive, 0L);
            Check(p.tickSectionSamples[TickAllocSlotPumpReceive] == 0L, "pre slot disabled without heap option");

            // ---- 9. 超 24ms 落末桶，max 仍精确 ----
            p.ResetTickSectionWindow();
            p.Mark(TickSlotSettlement, 100);
            Check(p.TickSectionQuantile(TickSlotSettlement, 0.5) == 23.75
                && p.tickSectionMaxTicks[TickSlotSettlement] == 100L,
                "over-24ms sample clamps into the last bucket while max stays exact");

            // ---- 10. 重置清空每一个 slot 与直方图 ----
            p.ResetTickSectionWindow();
            long histogramSum = 0L;
            for (int i = 0; i < p.tickSectionHistogram.Length; i++) histogramSum += p.tickSectionHistogram[i];
            Check(p.tickSectionSamples[TickSlotSettlement] == 0L && p.tickSectionTicks[TickSlotSettlement] == 0L
                && p.tickSectionMaxTicks[TickSlotSettlement] == 0L && histogramSum == 0L,
                "window reset clears samples, totals, maxima and histogram");

            // ---- 11. 输出行数硬上限：明细预算用尽后只剩每窗口 1 行 ----
            p.tickSectionDetailLines = 0L;
            int detailWindows = TickSectionDetailLineBudget / (TickSlotCount + 1);
            Check(detailWindows == 10, "400 line budget fits 10 detailed windows of 37 lines");
            bool allDetailed = true;
            for (int i = 0; i < detailWindows; i++)
            {
                p.lines.Clear();
                p.ReportTickSections(10.0);
                if (p.lines.Count != TickSlotCount + 1
                    || p.lines[0].IndexOf("detail=on", StringComparison.Ordinal) < 0) allDetailed = false;
            }
            Check(allDetailed, "detailed windows stay within one line per slot");
            p.lines.Clear();
            p.ReportTickSections(10.0);
            Check(p.lines.Count == 1 && p.lines[0].IndexOf("detail=off", StringComparison.Ordinal) > 0,
                "exhausted budget collapses to a single summary line per window");
            Check(p.tickSectionDetailLines == detailWindows * (TickSlotCount + 1),
                "budget counts detail lines only, never the summary line");

            // ---- 12. 名字表：数量、顺序、唯一性（与 Update 的调用顺序由 runners 交叉校验） ----
            Check(tickSectionNames.Length == TickSlotCount, "names cover every slot");
            Check(tickSectionNames[0] == "sess:TickNativeSessionExit"
                && tickSectionNames[TickSlotSessionCount - 1] == "sess:TickFoyerGate"
                && tickSectionNames[TickSlotSessionCount] == "tail:TickPlayerName"
                && tickSectionNames[TickSlotCount - 1] == "tail:ProcessTransportRecovery",
                "chain order and sess:/tail: naming");
            Check(new HashSet<string>(tickSectionNames).Count == TickSlotCount, "slot names are unique");

            Console.WriteLine("TICK-SECTIONS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }

        private static int RunHeap()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            long disabled = plugin.TickSectionBegin();
            plugin.TickSectionEnd(TickSlotSession, disabled);
            Check(GC.reads == 0 && plugin.profileClock.reads == 0, "profile disabled suppresses heap probes");
            plugin.profileEnabled = true;
            plugin.profileFrames = 100;
            Time.frameCount = 1;
            Time.realtimeSinceStartup = 10f;
            GC.used = 100000L;
            long start = plugin.TickSectionBegin();
            GC.used += 4096L;
            plugin.profileClock.ticks += 2;
            plugin.TickSectionEnd(TickAllocSlotPumpReceive, start);
            start = plugin.TickSectionBegin();
            GC.used += 8192L;
            plugin.profileClock.ticks += 3;
            plugin.TickSectionEnd(TickAllocSlotPumpReceive, start);
            start = plugin.TickSectionBegin();
            GC.used -= 16384L;
            plugin.profileClock.ticks += 7;
            plugin.TickSectionEnd(TickAllocSlotPumpReceive, start);
            Check(plugin.tickSectionSamples[TickAllocSlotPumpReceive] == 3L, "heap divisor is entry calls");
            Check(plugin.tickSectionHeapPositive[TickAllocSlotPumpReceive] == 12288L,
                "positive heap deltas accumulate without negative cancellation");
            Check(plugin.tickSectionHeapSigned[TickAllocSlotPumpReceive] == -4096L
                && plugin.tickSectionHeapNegativeCalls[TickAllocSlotPumpReceive] == 1L,
                "signed net and negative calls remain separate");
            Check(plugin.tickSectionTicks[TickAllocSlotPumpReceive] == 12L
                && GC.reads == 6 && plugin.tickSectionHeapReads == 6L, "two heap reads per measured call");
            plugin.profileTotals["session"] = 0.010;
            plugin.profileTotals["tail"] = 0.020;
            plugin.ReportTickSections(10.0);
            Check(plugin.lines.Count == TickSectionSlotCount + 1, "enabled detail includes pre slots and separate nested hash");
            Check(plugin.lines[0].Contains("sessTick=0.0ms tailTick=0.0ms sessPhase=10.0ms tailPhase=20.0ms residual=30.0ms")
                && !plugin.lines[0].Contains(" worst="), "pre timing stays outside legacy residual and worst");
            Check(plugin.lines[0].Contains("heap=net-used t=10.000 firstFrame=1 frame=1 preTick=12.0ms netPosKB/f=12.000 netKB/f=-4.000 negCalls=1 heapFrames=1 heapCalls=3 nestedCalls=0 heapReads=6")
                && plugin.lines[0].Contains("netWorst=pre:PumpReceive"), "heap header separates net, positive, probes and frames");
            string detail = plugin.lines[1 + TickAllocSlotPumpReceive];
            Check(detail.Contains("n=3") && detail.Contains("netPosKB/call=4.000 netPosKB/f=12.000 netKB/f=-4.000 negCalls=1"),
                "detail call average differs from per-frame share");
            Check(plugin.tickSectionHeapFrames == 1L && plugin.profileFrames == 100,
                "heap frame divisor counts measured frames independently of nonloading profiler frames");
            plugin.tickSectionDetailLines = tickSectionDetailLineBudget;
            plugin.lines.Clear();
            plugin.ReportTickSections(10.0);
            Check(plugin.lines.Count == 1 && plugin.lines[0].Contains("detail=off")
                && plugin.lines[0].Contains("netWorst=pre:PumpReceive"), "heap winner survives exhausted detail budget");
            plugin.ResetTickSectionWindow();
            Check(plugin.tickSectionSamples[TickAllocSlotPumpReceive] == 0L
                && plugin.tickSectionHeapPositive[TickAllocSlotPumpReceive] == 0L
                && plugin.tickSectionHeapSigned[TickAllocSlotPumpReceive] == 0L
                && plugin.tickSectionHeapNegativeCalls[TickAllocSlotPumpReceive] == 0L
                && plugin.tickSectionHeapReads == 0L && plugin.tickSectionHeapFirstFrame == -1
                && plugin.tickSectionHeapFrames == 0L && plugin.tickSectionHeapLastFrame == -1,
                "heap window reset clears all extended counters");
            plugin.tickSectionDetailLines = 0L;
            plugin.lines.Clear();
            GC.used = 100000L;
            start = plugin.TickSectionBegin();
            GC.used += 4096L;
            long hashHeapStart;
            long hashStart = plugin.TickSectionBegin(out hashHeapStart);
            GC.used += 8192L;
            plugin.profileClock.ticks += 7L;
            plugin.TickSectionEnd(TickAllocSlotCheckpointLayoutHash, hashStart, hashHeapStart);
            GC.used += 4096L;
            plugin.TickSectionEnd(TickSlotSession, start);
            Check(plugin.tickSectionHeapPositive[TickSlotSession] == 16384L
                && plugin.tickSectionHeapPositive[TickAllocSlotCheckpointLayoutHash] == 8192L,
                "nested hash keeps the parent heap start intact");
            Check(plugin.tickSectionTicks[TickAllocSlotCheckpointLayoutHash] == 7L
                && plugin.tickSectionTicks[TickSlotSession] == 7L,
                "nested time is observable while remaining inside the parent interval");
            plugin.ReportTickSections(10.0);
            Check(plugin.lines[0].Contains("netPosKB/f=16.000 netKB/f=16.000")
                && plugin.lines[0].Contains("heapCalls=1 nestedCalls=1 heapReads=4")
                && plugin.lines[0].Contains("netWorst=sess:TickSession"),
                "nested hash is excluded from aggregate positive net and calls");
            Check(plugin.lines[TickSectionSlotCount].Contains("nested:CheckpointLayoutHash n=1")
                && plugin.lines[TickSectionSlotCount].Contains("scope=nested parent=sess:TickSession")
                && plugin.lines[TickSectionSlotCount].Contains("netPosKB/call=8.000 netPosKB/f=8.000 netKB/f=8.000 negCalls=0"),
                "nested detail preserves its own calls and common frame denominator");
            Check(plugin.lines[TickSectionSlotCount].Contains("n=1 p50=7.00ms p95=7.00ms max=7.00ms avg=7.000ms scope=nested"),
                "nested detail reports its own time without counting it in the parent chain");
            hashStart = plugin.TickSectionBegin(out hashHeapStart);
            GC.used -= 32768L;
            plugin.TickSectionEnd(TickAllocSlotCheckpointLayoutHash, hashStart, hashHeapStart);
            Check(plugin.tickSectionHeapPositive[TickAllocSlotCheckpointLayoutHash] == 8192L
                && plugin.tickSectionHeapSigned[TickAllocSlotCheckpointLayoutHash] == -24576L
                && plugin.tickSectionHeapNegativeCalls[TickAllocSlotCheckpointLayoutHash] == 1L,
                "nested negative deltas retain signed net without reducing positive sum");
            plugin.ResetTickSectionWindow();
            Check(plugin.tickSectionSamples[TickAllocSlotCheckpointLayoutHash] == 0L
                && plugin.tickSectionHeapSigned[TickAllocSlotCheckpointLayoutHash] == 0L,
                "nested counters reset with the same window");
            Console.WriteLine("TICK-SECTIONS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
