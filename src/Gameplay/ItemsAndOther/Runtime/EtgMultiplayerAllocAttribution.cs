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
    public partial class EtgMultiplayerPlugin : CacheCensusReporter.IHost
    {
        bool CacheCensusReporter.IHost.IsClient { get { return IsClient; } }

        private sealed class AllocAttributionState
        {
            internal long allocMarkB, allocMarkC;
            internal long allocLateSum, allocRenderSum;
            internal long allocPreRenderSum, allocInRenderSum, allocPostRenderSum;
            internal long allocPrevD = -1;
            internal long allocModSum, allocOtherSum, allocPreSum, allocMidSum, allocTailSum;
            internal float aaFrameStartRealtime;
            internal int allocGcPrev = -1;
            internal int allocGcCount;
            internal long allocNegativeFrames;
            internal float allocReportAt = -100f;
            internal bool allocSelfTested;
            internal float allocT0, allocTPost, allocTDprev;
        }

        private readonly AllocAttributionState allocAttributionState = new AllocAttributionState();
        private long allocMarkA, allocMarkD;
        // "other" (A(now) − D(prev)) is two different things: the rest of the frame after our Update
        // (other MonoBehaviours, physics, coroutines) and the gap to the next Update (rendering, engine
        // workers, transport threads). LateUpdate sits between them, so one more probe splits the bucket
        // the replica audits could not explain.
        private long allocMarkLate = -1;
        // The render bucket (LateUpdate -> next Update) is still three different things: what happens
        // before the camera renders, the camera render itself, and what happens after it until our next
        // Update. One pre/post-render probe splits it; the callback body must stay allocation-free.
        private long allocMarkPreRender = -1, allocMarkPostRender = -1;
        private bool allocCameraHooked;
        private long allocFrames;
        // #23 / 用户 2026-10-19 观察：可破坏物破碎 与 近距离多弹幕命中 会"突然卡一下"。
        // 两件事的共同点是**同帧大量 Wwise PostEvent**，而 `PostAuthoredAudio` 是每个 PostEvent
        // 都要走的 Harmony 钩子（还会沿 transform 父链找 NativeEnemyQuarantine）。
        // 下面把钩子耗时按帧累计，并在长帧里记录"该帧钩子占多少"。
        private sealed class AuthoredAudioHookSampleCore
        {
            private long aaHookTicks;
            private int aaHookCalls;

            internal long Ticks { get { return aaHookTicks; } }
            internal int Calls { get { return aaHookCalls; } }

            internal void BeginFrame()
            {
                aaHookTicks = 0;
                aaHookCalls = 0;
            }

            internal void RecordCall(long elapsedTicks)
            {
                aaHookTicks += elapsedTicks;
                aaHookCalls++;
            }
        }

        private readonly AuthoredAudioHookSampleCore authoredAudioHookSample = new AuthoredAudioHookSampleCore();
        private long aaWinCalls, aaWinTicks;
        private float aaWinWorstFrameMs, aaWinWorstHookMs;
        private int aaWinWorstCalls;
        private float aaReportAt = -100f;
        private float aaNextIdleReportAt;
        private long allocProbeNs;
        private static readonly float allocReportIntervalSeconds = ReadAllocReportInterval();

        // 分段毫秒：每次探针记一次时间，用来回答“671 ms 里有多少被探针盖住”。
        private float allocTB, allocTC, allocTD, allocTLate, allocTPre;
        private float allocTPostFirst = -1f, allocTPostLast = -1f;

        private static float ReadAllocReportInterval()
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

        private static long AllocNow()
        {
            return GC.GetTotalMemory(false);
        }

        // 启动时量一次单次探针成本：如果 4 次探针合计超过帧预算的 1/10，就说明这条口径不可用。
        private void AllocSelfTest()
        {
            if (allocAttributionState.allocSelfTested) return;
            allocAttributionState.allocSelfTested = true;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            long sink = 0;
            for (int i = 0; i < 200; i++) sink += AllocNow();
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (sink == long.MinValue) AllocNow(); // 防优化，不会发生
            allocProbeNs = (t1 - t0) * 1000000000L / System.Diagnostics.Stopwatch.Frequency / 200L;
            LogBoth("ALLOC-ATTR probe self-test: nsPerCall=" + allocProbeNs
                + " callsPerFrame=4 costUsPerFrame=" + ((allocProbeNs * 4L) / 1000.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }

        private void AllocFrameBegin()
        {
            AllocSelfTest();
            AllocHookCamera();
            allocAttributionState.aaFrameStartRealtime = Time.realtimeSinceStartup;
            authoredAudioHookSample.BeginFrame();
            AllocRecorderFrameBegin(Time.realtimeSinceStartup);
            allocAttributionState.allocT0 = Time.realtimeSinceStartup;
            allocMarkA = AllocNow();
        }

        private void AllocHookCamera()
        {
            if (allocCameraHooked) return;
            allocCameraHooked = true;
            Camera.onPreRender += AllocCameraPreRender;
            Camera.onPostRender += AllocCameraPostRender;
        }

        private void AllocCameraPreRender(Camera camera)
        {
            if (allocMarkPreRender < 0) { allocTPre = Time.realtimeSinceStartup; allocMarkPreRender = AllocNow(); }
        }

        private void AllocCameraPostRender(Camera camera)
        {
            float renderNow = Time.realtimeSinceStartup;
            allocRenderCamera = camera;
            if (allocTPostFirst < 0f) allocTPostFirst = renderNow;
            allocTPostLast = renderNow;
            allocAttributionState.allocTPost = renderNow;
            allocMarkPostRender = AllocNow();
        }

        private void AllocLateProbe()
        {
            allocTLate = Time.realtimeSinceStartup;
            allocMarkLate = AllocNow();
            if (allocMarkD >= 0)
            {
                long after = allocMarkLate - allocMarkD;
                if (after > 0) allocAttributionState.allocLateSum += after;
            }
        }

        private void AllocMarkSession()
        {
            allocTB = Time.realtimeSinceStartup;
            allocAttributionState.allocMarkB = AllocNow();
        }

        private void AllocMarkTail()
        {
            allocTC = Time.realtimeSinceStartup;
            allocAttributionState.allocMarkC = AllocNow();
        }

        private void AllocFrameEnd()
        {
            allocAttributionState.allocTDprev = allocTD;
            allocTD = Time.realtimeSinceStartup;
            long prevD = allocAttributionState.allocPrevD;
            // 桶直方图要的是“本帧”的标记值，而下面的代码区会把 preRender/postRender 标记复位，
            // 所以在复位之前先把它们抄下来。
            long markA = allocMarkA, markLate = allocMarkLate;
            long markPre = allocMarkPreRender, markPost = allocMarkPostRender;
            bool lateFired = markLate >= 0;
            bool preFired = markPre >= 0;
            bool postFired = markPost >= 0;
            allocMarkD = AllocNow();
            long mod = allocMarkD - allocMarkA;
            if (allocAttributionState.allocPrevD >= 0)
            {
                long other = allocMarkA - allocAttributionState.allocPrevD;
                if (other < 0) { allocAttributionState.allocNegativeFrames++; other = 0; }
                allocAttributionState.allocOtherSum += other;
            }
            if (allocMarkLate >= 0)
            {
                long render = allocMarkA - allocMarkLate;
                if (render > 0) allocAttributionState.allocRenderSum += render;
            }
            if (allocMarkLate >= 0 && allocMarkPreRender >= 0)
            {
                long before = allocMarkPreRender - allocMarkLate;
                if (before > 0) allocAttributionState.allocPreRenderSum += before;
            }
            if (allocMarkPreRender >= 0 && allocMarkPostRender >= 0)
            {
                long inRender = allocMarkPostRender - allocMarkPreRender;
                if (inRender > 0) allocAttributionState.allocInRenderSum += inRender;
            }
            if (allocMarkPostRender >= 0)
            {
                long after = allocMarkA - allocMarkPostRender;
                if (after > 0) allocAttributionState.allocPostRenderSum += after;
            }
            allocTPostFirst = -1f; allocTPostLast = -1f;
            allocAttributionState.allocPrevD = allocMarkD;
            if (mod < 0) { allocAttributionState.allocNegativeFrames++; mod = 0; }
            long pre = allocAttributionState.allocMarkB - allocMarkA; if (pre < 0) pre = 0;
            long mid = allocAttributionState.allocMarkC - allocAttributionState.allocMarkB; if (mid < 0) mid = 0;
            long tail = allocMarkD - allocAttributionState.allocMarkC; if (tail < 0) tail = 0;
            allocAttributionState.allocModSum += mod;
            allocAttributionState.allocPreSum += pre;
            allocAttributionState.allocMidSum += mid;
            allocAttributionState.allocTailSum += tail;
            allocFrames++;
            // 口径统一（2026-10-19 复核）：wallMs/cpuMs 是“帧首到帧首”，所以 gc/used 的差分
            // 也在 FrameBegin 边界取（见 AllocRecorderFrameBegin 的 gcDeltaFrame/usedDeltaFrame）。
            // 这里这个计数只用于 10 s 窗口累计（ALLOC-ATTR 的 gc=），不再写进单帧记录——
            // 之前它来自“Update 结束到结束”，与 wallMs 不同源，曾让 ALLOC-SPIKE 行出现
            // “行首 gc0=0、同行 GAP 却 gc=1” 的矛盾。
            int gcNow = GC.CollectionCount(0);
            int gcDelta = allocAttributionState.allocGcPrev >= 0 && gcNow > allocAttributionState.allocGcPrev ? gcNow - allocAttributionState.allocGcPrev : 0;
            if (gcDelta > 0) allocAttributionState.allocGcCount += gcDelta;
            allocAttributionState.allocGcPrev = gcNow;
            float now = Time.unscaledTime;
            float frameMs = (Time.realtimeSinceStartup - allocAttributionState.aaFrameStartRealtime) * 1000f;
            double hookMs = authoredAudioHookSample.Ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            aaWinCalls += authoredAudioHookSample.Calls;
            aaWinTicks += authoredAudioHookSample.Ticks;
            if (frameMs > aaWinWorstFrameMs)
            {
                aaWinWorstFrameMs = frameMs;
                aaWinWorstHookMs = (float)hookMs;
                aaWinWorstCalls = authoredAudioHookSample.Calls;
            }
            AllocRecorderFrameEnd(prevD, mod, pre, mid, tail, Time.unscaledDeltaTime * 1000f, gcDelta, now);
            allocMarkPreRender = -1;
            allocMarkPostRender = -1;
            if (AllocRecHeavy) EtgMultiplayerGapHooks.GapMark(0, null);
            if (now - aaReportAt >= 10f) AaReport(now);
            // ETGM_ALLOC_INTERVAL shortens the window for attribution runs: a 60 s fixture needs more
            // than six samples for a regression, and the default 10 s stays for normal play.
            if (now - allocAttributionState.allocReportAt >= allocReportIntervalSeconds)
            {
                AllocReport(now);
                try { CacheCensusReporter.LogCacheCensus(this); } catch (Exception e) { LogBoth("cache census failed: " + e.Message); }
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
            if (allocFrames <= 0) { allocAttributionState.allocReportAt = now; return; }
            double f = allocFrames;
            double kb = 1.0 / 1024.0;
            LogBoth("ALLOC-ATTR role=" + (IsClient ? "client" : "host")
                + " t=" + now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " win=" + (now - allocAttributionState.allocReportAt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + "s frames=" + allocFrames
                + " modKB/f=" + ((allocAttributionState.allocModSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " otherKB/f=" + ((allocAttributionState.allocOtherSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " preKB/f=" + ((allocAttributionState.allocPreSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " midKB/f=" + ((allocAttributionState.allocMidSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " tailKB/f=" + ((allocAttributionState.allocTailSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " postUpdKB/f=" + ((allocAttributionState.allocLateSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " renderKB/f=" + ((allocAttributionState.allocRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " preRenderKB/f=" + ((allocAttributionState.allocPreRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " inRenderKB/f=" + ((allocAttributionState.allocInRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " postRenderKB/f=" + ((allocAttributionState.allocPostRenderSum * kb) / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " gc=" + allocAttributionState.allocGcCount
                + " negFrames=" + allocAttributionState.allocNegativeFrames
                + " probeNs=" + allocProbeNs
                + DescribeAllocHooks(f));
            allocAttributionState.allocReportAt = now;
            allocFrames = 0;
            allocAttributionState.allocModSum = allocAttributionState.allocOtherSum = allocAttributionState.allocPreSum = allocAttributionState.allocMidSum = allocAttributionState.allocTailSum = 0;
            allocAttributionState.allocLateSum = allocAttributionState.allocRenderSum = 0;
            allocAttributionState.allocPreRenderSum = allocAttributionState.allocInRenderSum = allocAttributionState.allocPostRenderSum = 0;
            allocAttributionState.allocNegativeFrames = 0;
            allocAttributionState.allocGcCount = 0;
        }
    }
}
