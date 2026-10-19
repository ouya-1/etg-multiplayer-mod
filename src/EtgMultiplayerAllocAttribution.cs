using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // ALLOC-ATTR（#23 主线）：把**每帧真实托管分配**归到阶段，用来回答
    // "客机 2.5~3.0MB/帧 的分配到底是谁产生的"。
    //
    // 运行时事实（子代理核实过游戏自带程序集，不是推测）：
    //   * mscorlib 2.0.50727.1433 的 System.GC **没有** GetAllocatedBytesForCurrentThread；
    //   * 唯一可用的每帧信号是 GC.GetTotalMemory(false)（Boehm 堆大小，4KB 页粒度）；
    //   * 因此这里测到的是"净堆增长"，回收帧可能为负 —— 记录时按 0 截断，并单独计回收次数。
    //
    // 取样点只有 4 个，成本可控，且能把插件自己的 Update 与"其他脚本 + 空闲期分配"分开：
    //   A 帧首（我们的 Update 一开始）、B session 组之后、C tail 组之后、D 本帧末尾。
    //   mod   = D − A   （整段插件 Update）
    //   other = A(本帧) − D(上一帧)（其余 MonoBehaviour 与本帧间隙）
    //   pre   = B − A、mid = C − B、tail = D − C（插件内部三段）
    // 记录路径零字符串、零装箱、零容器分配。
    public partial class EtgMultiplayerPlugin
    {
        private long allocMarkA, allocMarkB, allocMarkC, allocMarkD;
        // "other" (A(now) − D(prev)) is two different things: the rest of the frame after our Update
        // (other MonoBehaviours, physics, coroutines) and the gap to the next Update (rendering, engine
        // workers, transport threads). LateUpdate sits between them, so one more probe splits the bucket
        // the replica audits could not explain.
        private long allocMarkLate = -1;
        private long allocLateSum, allocRenderSum;
        // The render bucket (LateUpdate -> next Update) is still three different things: what happens
        // before the camera renders, the camera render itself, and what happens after it until our next
        // Update. One pre/post-render probe splits it; the callback body must stay allocation-free.
        private long allocMarkPreRender = -1, allocMarkPostRender = -1;
        private long allocPreRenderSum, allocInRenderSum, allocPostRenderSum;
        private bool allocCameraHooked;
        private long allocPrevD = -1;
        private long allocModSum, allocOtherSum, allocPreSum, allocMidSum, allocTailSum;
        private long allocFrames;
        // #23 / 用户 2026-10-19 观察：可破坏物破碎 与 近距离多弹幕命中 会"突然卡一下"。
        // 两件事的共同点是**同帧大量 Wwise PostEvent**，而 `PostAuthoredAudio` 是每个 PostEvent
        // 都要走的 Harmony 钩子（还会沿 transform 父链找 NativeEnemyQuarantine）。
        // 下面把钩子耗时按帧累计，并在长帧里记录"该帧钩子占多少"。
        internal long aaHookTicks;
        internal int aaHookCalls;
        private float aaFrameStartRealtime;
        private long aaWinCalls, aaWinTicks;
        private float aaWinWorstFrameMs, aaWinWorstHookMs;
        private int aaWinWorstCalls;
        private float aaReportAt = -100f;
        private int allocGcPrev = -1;
        private int allocGcCount;
        private long allocNegativeFrames;
        private float allocReportAt = -100f;
        private bool allocSelfTested;
        private long allocProbeNs;
        private static readonly float allocReportIntervalSeconds = ReadAllocReportInterval();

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
            if (allocSelfTested) return;
            allocSelfTested = true;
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
            aaFrameStartRealtime = Time.realtimeSinceStartup;
            aaHookTicks = 0;
            aaHookCalls = 0;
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
            if (allocMarkPreRender < 0) allocMarkPreRender = AllocNow();
        }

        private void AllocCameraPostRender(Camera camera)
        {
            allocMarkPostRender = AllocNow();
        }

        private void AllocLateProbe()
        {
            allocMarkLate = AllocNow();
            if (allocMarkD >= 0)
            {
                long after = allocMarkLate - allocMarkD;
                if (after > 0) allocLateSum += after;
            }
        }

        private void AllocMarkSession()
        {
            allocMarkB = AllocNow();
        }

        private void AllocMarkTail()
        {
            allocMarkC = AllocNow();
        }

        private void AllocFrameEnd()
        {
            allocMarkD = AllocNow();
            long mod = allocMarkD - allocMarkA;
            if (allocPrevD >= 0)
            {
                long other = allocMarkA - allocPrevD;
                if (other < 0) { allocNegativeFrames++; other = 0; }
                allocOtherSum += other;
            }
            if (allocMarkLate >= 0)
            {
                long render = allocMarkA - allocMarkLate;
                if (render > 0) allocRenderSum += render;
            }
            if (allocMarkLate >= 0 && allocMarkPreRender >= 0)
            {
                long before = allocMarkPreRender - allocMarkLate;
                if (before > 0) allocPreRenderSum += before;
            }
            if (allocMarkPreRender >= 0 && allocMarkPostRender >= 0)
            {
                long inRender = allocMarkPostRender - allocMarkPreRender;
                if (inRender > 0) allocInRenderSum += inRender;
            }
            if (allocMarkPostRender >= 0)
            {
                long after = allocMarkA - allocMarkPostRender;
                if (after > 0) allocPostRenderSum += after;
            }
            allocMarkPreRender = -1;
            allocMarkPostRender = -1;
            allocPrevD = allocMarkD;
            if (mod < 0) { allocNegativeFrames++; mod = 0; }
            long pre = allocMarkB - allocMarkA; if (pre < 0) pre = 0;
            long mid = allocMarkC - allocMarkB; if (mid < 0) mid = 0;
            long tail = allocMarkD - allocMarkC; if (tail < 0) tail = 0;
            allocModSum += mod;
            allocPreSum += pre;
            allocMidSum += mid;
            allocTailSum += tail;
            allocFrames++;
            int gcNow = GC.CollectionCount(0);
            if (allocGcPrev >= 0 && gcNow > allocGcPrev) allocGcCount += gcNow - allocGcPrev;
            allocGcPrev = gcNow;
            float now = Time.unscaledTime;
            float frameMs = (Time.realtimeSinceStartup - aaFrameStartRealtime) * 1000f;
            double hookMs = aaHookTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            aaWinCalls += aaHookCalls;
            aaWinTicks += aaHookTicks;
            if (frameMs > aaWinWorstFrameMs)
            {
                aaWinWorstFrameMs = frameMs;
                aaWinWorstHookMs = (float)hookMs;
                aaWinWorstCalls = aaHookCalls;
            }
            if (now - aaReportAt >= 10f) AaReport(now);
            // ETGM_ALLOC_INTERVAL shortens the window for attribution runs: a 60 s fixture needs more
            // than six samples for a regression, and the default 10 s stays for normal play.
            if (now - allocReportAt >= allocReportIntervalSeconds) AllocReport(now);
        }

        private void AaReport(float now)
        {
            double f = allocFrames > 0 ? allocFrames : 1;
            double totalHookMs = aaWinTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            LogBoth("AUDIO-HOOK role=" + (IsClient ? "client" : "host")
                + " t=" + now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " calls=" + aaWinCalls
                + " perFrame=" + ((double)aaWinCalls / f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " hookMsTotal=" + totalHookMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " worstFrameMs=" + aaWinWorstFrameMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " worstFrameHookMs=" + aaWinWorstHookMs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " worstFrameCalls=" + aaWinWorstCalls);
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
                + " probeNs=" + allocProbeNs
                + DescribeAllocHooks(f));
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