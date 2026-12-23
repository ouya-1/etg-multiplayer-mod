using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // 运行时事实（子代理核实过游戏自带程序集，不是推测）：
    //   * mscorlib 2.0.50727.1433 的 System.GC **没有** GetAllocatedBytesForCurrentThread；
    //   * 唯一可用的每帧信号是 GC.GetTotalMemory(false)（Boehm 堆大小，4KB 页粒度）；
    //   * 因此这里测到的是"净堆增长"，回收帧可能为负 —— 记录时按 0 截断，并单独计回收次数。
    //
    //   A 帧首（我们的 Update 一开始）、B session 组之后、C tail 组之后、D 本帧末尾。
    //   mod   = D − A   （整段插件 Update）
    //   other = A(本帧) − D(上一帧)（其余 MonoBehaviour 与本帧间隙）
    //   pre   = B − A、mid = C − B、tail = D − C（插件内部三段）
    // 记录路径零字符串、零装箱、零容器分配。
    internal sealed class FrameAllocationAttribution
    {
        // The plugin remains the census/log receiver; the sampler owns only this instance's measurements.
        internal interface IHost : CacheCensusReporter.IHost
        {
            bool VerboseLogs { get; }
            bool PerfReportAlways { get; }
            bool HeavyRecorder { get; }
            long AudioHookTicks { get; }
            int AudioHookCalls { get; }
            Camera LastRenderCamera { set; }
            void RecordFrameEnd(long prevD, long mod, long pre, long mid, long tail, float engineMs, int gcDelta, float now);
            string DescribeHooks(double frames);
        }

        // Bound by the first camera subscription, never by a global/current plugin.
        private IHost host;
        internal bool CameraHooked { get { return host != null; } }
        private bool verboseLogs { get { return host.VerboseLogs; } }
        private bool perfReportAlways { get { return host.PerfReportAlways; } }
        private bool IsClient { get { return host.IsClient; } }
        private void LogBoth(string message) { host.LogBoth(message); }

        private long allocMarkB, allocMarkC;
        private long allocLateSum, allocRenderSum;
        private long allocPreRenderSum, allocInRenderSum, allocPostRenderSum;
        private long allocPrevD = -1;
        private long allocModSum, allocOtherSum, allocPreSum, allocMidSum, allocTailSum;
        internal float aaFrameStartRealtime { private get; set; }
        private int allocGcPrev = -1;
        private int allocGcCount;
        private long allocNegativeFrames;
        private float allocReportAt = -100f;
        private bool allocSelfTested;
        internal float allocT0 { private get; set; }
        private float allocTPost, allocTDprev;

        internal long MarkA { get; set; }
        internal long MarkD { get; private set; }
        // "other" (A(now) − D(prev)) is two different things: the rest of the frame after our Update
        // (other MonoBehaviours, physics, coroutines) and the gap to the next Update (rendering, engine
        // workers, transport threads). LateUpdate sits between them, so one more probe splits the bucket
        // the replica audits could not explain.
        internal long MarkLate { get; private set; }
        // The render bucket (LateUpdate -> next Update) is still three different things: what happens
        // before the camera renders, the camera render itself, and what happens after it until our next
        // Update. One pre/post-render probe splits it; the callback body must stay allocation-free.
        internal long MarkPreRender { get; private set; }
        internal long MarkPostRender { get; private set; }
        private long allocFrames;
        private long aaWinCalls, aaWinTicks;
        private float aaWinWorstFrameMs, aaWinWorstHookMs;
        private int aaWinWorstCalls;
        private float aaReportAt = -100f;
        private float aaNextIdleReportAt;
        internal long ProbeNs { get; private set; }

        internal float TB { get; private set; }
        internal float TC { get; private set; }
        internal float TD { get; private set; }
        internal float TLate { get; private set; }
        internal float TPre { get; private set; }
        internal float TPostFirst { get; private set; }
        internal float TPostLast { get; private set; }

        internal FrameAllocationAttribution()
        {
            MarkLate = MarkPreRender = MarkPostRender = -1;
            TPostFirst = TPostLast = -1f;
        }

        internal static float ReadAllocReportInterval()
        {
            string raw = Environment.GetEnvironmentVariable("ETGM_ALLOC_INTERVAL");
            float seconds;
            if (!string.IsNullOrEmpty(raw)
                && float.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out seconds)
                && seconds >= 0.5f && seconds <= 60f)
                return seconds;
            return 10f;
        }

        internal static long AllocNow()
        {
            return GC.GetTotalMemory(false);
        }

        // 启动时量一次单次探针成本：如果 4 次探针合计超过帧预算的 1/10，就说明这条口径不可用。
        internal void SelfTest(IEtgDiagnosticsSink log)
        {
            if (allocSelfTested) return;
            allocSelfTested = true;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            long sink = 0;
            for (int i = 0; i < 200; i++) sink += AllocNow();
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (sink == long.MinValue) AllocNow(); // 防优化，不会发生
            ProbeNs = (t1 - t0) * 1000000000L / System.Diagnostics.Stopwatch.Frequency / 200L;
            log.LogBoth("ALLOC-ATTR probe self-test: nsPerCall=" + ProbeNs
                + " callsPerFrame=4 costUsPerFrame=" + ((ProbeNs * 4L) / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }

        internal void HookCamera(IHost owner)
        {
            if (CameraHooked) return;
            host = owner;
            Camera.onPreRender += AllocCameraPreRender;
            Camera.onPostRender += AllocCameraPostRender;
        }

        private void AllocCameraPreRender(Camera camera)
        {
            if (MarkPreRender < 0) { TPre = Time.realtimeSinceStartup; MarkPreRender = AllocNow(); }
        }

        private void AllocCameraPostRender(Camera camera)
        {
            float renderNow = Time.realtimeSinceStartup;
            host.LastRenderCamera = camera;
            if (TPostFirst < 0f) TPostFirst = renderNow;
            TPostLast = renderNow;
            allocTPost = renderNow;
            MarkPostRender = AllocNow();
        }

        internal void LateProbe()
        {
            TLate = Time.realtimeSinceStartup;
            MarkLate = AllocNow();
            if (MarkD >= 0)
            {
                long after = MarkLate - MarkD;
                if (after > 0) allocLateSum += after;
            }
        }

        internal void MarkSession()
        {
            TB = Time.realtimeSinceStartup;
            allocMarkB = AllocNow();
        }

        internal void MarkTail()
        {
            TC = Time.realtimeSinceStartup;
            allocMarkC = AllocNow();
        }

        internal void EndFrame(float reportIntervalSeconds)
        {
            allocTDprev = TD;
            TD = Time.realtimeSinceStartup;
            long prevD = allocPrevD;
            MarkD = AllocNow();
            long mod = MarkD - MarkA;
            if (allocPrevD >= 0)
            {
                long other = MarkA - allocPrevD;
                if (other < 0) { allocNegativeFrames++; other = 0; }
                allocOtherSum += other;
            }
            if (MarkLate >= 0)
            {
                long render = MarkA - MarkLate;
                if (render > 0) allocRenderSum += render;
            }
            if (MarkLate >= 0 && MarkPreRender >= 0)
            {
                long before = MarkPreRender - MarkLate;
                if (before > 0) allocPreRenderSum += before;
            }
            if (MarkPreRender >= 0 && MarkPostRender >= 0)
            {
                long inRender = MarkPostRender - MarkPreRender;
                if (inRender > 0) allocInRenderSum += inRender;
            }
            if (MarkPostRender >= 0)
            {
                long after = MarkA - MarkPostRender;
                if (after > 0) allocPostRenderSum += after;
            }
            TPostFirst = -1f; TPostLast = -1f;
            allocPrevD = MarkD;
            if (mod < 0) { allocNegativeFrames++; mod = 0; }
            long pre = allocMarkB - MarkA; if (pre < 0) pre = 0;
            long mid = allocMarkC - allocMarkB; if (mid < 0) mid = 0;
            long tail = MarkD - allocMarkC; if (tail < 0) tail = 0;
            allocModSum += mod;
            allocPreSum += pre;
            allocMidSum += mid;
            allocTailSum += tail;
            allocFrames++;
            // 口径统一（2026-10-19 复核）：wallMs/cpuMs 是“帧首到帧首”，所以 gc/used 的差分
            // 也在 FrameBegin 边界取（见 AllocRecorderFrameBegin 的 gcDeltaFrame/usedDeltaFrame）。
            // 这里这个计数只用于 10 s 窗口累计（ALLOC-ATTR 的 gc=），不再写进单帧记录——
            // 之前它来自“Update 结束到结束”，与 wallMs 不同源，曾让 ALLOC-SPIKE 行出现
            // “行首 gc0=0、同行 GAP 却 gc=1” 的矛盾。
            int gcNow = GC.CollectionCount(0);
            int gcDelta = allocGcPrev >= 0 && gcNow > allocGcPrev ? gcNow - allocGcPrev : 0;
            if (gcDelta > 0) allocGcCount += gcDelta;
            allocGcPrev = gcNow;
            float now = Time.unscaledTime;
            float frameMs = (Time.realtimeSinceStartup - aaFrameStartRealtime) * 1000f;
            double hookMs = host.AudioHookTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            aaWinCalls += host.AudioHookCalls;
            aaWinTicks += host.AudioHookTicks;
            if (frameMs > aaWinWorstFrameMs)
            {
                aaWinWorstFrameMs = frameMs;
                aaWinWorstHookMs = (float)hookMs;
                aaWinWorstCalls = host.AudioHookCalls;
            }
            host.RecordFrameEnd(prevD, mod, pre, mid, tail, Time.unscaledDeltaTime * 1000f, gcDelta, now);
            MarkPreRender = -1;
            MarkPostRender = -1;
            if (host.HeavyRecorder) EtgMultiplayerGapHooks.GapMark(0, null);
            if (now - aaReportAt >= 10f) AaReport(now);
            // ETGM_ALLOC_INTERVAL shortens the window for attribution runs: a 60 s fixture needs more
            // than six samples for a regression, and the default 10 s stays for normal play.
            if (now - allocReportAt >= reportIntervalSeconds)
            {
                AllocReport(now);
                try { CacheCensusReporter.LogCacheCensus(host); } catch (Exception e) { LogBoth("cache census failed: " + e.Message); }
            }
        }

        private void AaReport(float now)
        {
            if (verboseLogs || perfReportAlways || aaWinCalls != 0 || now >= aaNextIdleReportAt)
            {
                double frames = allocFrames > 0 ? allocFrames : 1;
                double totalHookMs = aaWinTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                LogBoth("AUDIO-HOOK role=" + (IsClient ? "client" : "host")
                    + " t=" + now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " calls=" + aaWinCalls
                    + " perFrame=" + ((double)aaWinCalls / frames).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " hookMsTotal=" + totalHookMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " worstFrameMs=" + aaWinWorstFrameMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " worstFrameHookMs=" + aaWinWorstHookMs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                    + " worstFrameCalls=" + aaWinWorstCalls);
                aaNextIdleReportAt = aaWinCalls == 0 ? now + 120f : now;
            }
            aaReportAt = now;
            aaWinCalls = 0;
            aaWinTicks = 0;
            aaWinWorstFrameMs = 0f;
            aaWinWorstHookMs = 0f;
            aaWinWorstCalls = 0;
        }

        private void AllocReport(float now)
        {
            if (allocFrames <= 0) { allocReportAt = now; return; }
            double f = allocFrames;
            double kb = 1.0 / 1024.0;
            LogBoth("ALLOC-ATTR role=" + (IsClient ? "client" : "host")
                + " t=" + now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " win=" + (now - allocReportAt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + "s frames=" + allocFrames
                + " modKB/f=" + ((allocModSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " otherKB/f=" + ((allocOtherSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " preKB/f=" + ((allocPreSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " midKB/f=" + ((allocMidSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " tailKB/f=" + ((allocTailSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " postUpdKB/f=" + ((allocLateSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " renderKB/f=" + ((allocRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " preRenderKB/f=" + ((allocPreRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " inRenderKB/f=" + ((allocInRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " postRenderKB/f=" + ((allocPostRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " gc=" + allocGcCount
                + " negFrames=" + allocNegativeFrames
                + " probeNs=" + ProbeNs
                + host.DescribeHooks(f));
            allocReportAt = now;
            allocFrames = 0;
            allocModSum = allocOtherSum = allocPreSum = allocMidSum = allocTailSum = 0;
            allocLateSum = allocRenderSum = 0;
            allocPreRenderSum = allocInRenderSum = allocPostRenderSum = 0;
            allocNegativeFrames = 0;
            allocGcCount = 0;
        }
    }
}
