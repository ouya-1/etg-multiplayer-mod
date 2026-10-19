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

        // #23 / 用户 2026-10-19 修订：飞行记录仪。全程只保留**便宜的分桶计数**（就是本文件本来
        // 每帧跑的 4 次探针，逐帧重置），只有当这一帧 ms>=阈值 或 堆涨幅>=阈值 时才打一行明细，
        // 打完清空并计入上限。随机出现的尖峰因此不需要事先知道时刻。
        // 口径：AllocNow() = GC.GetTotalMemory(false)，报的是 Boehm 堆**大小**的变化，不是分配字节。
        private static readonly bool allocSpikeEnabled = ReadAllocSpikeEnabled();
        private static readonly long allocSpikeBytes = ReadAllocSpikeBytes();
        private static readonly float allocSpikeMs = ReadAllocSpikeMs();
        private long allocSpikeCount, allocSpikeOmitted;

        private static bool ReadAllocSpikeEnabled()
        {
            return Environment.GetEnvironmentVariable("ETGM_ALLOC_SPIKE") != "0";
        }

        private static long ReadAllocSpikeBytes()
        {
            string raw = Environment.GetEnvironmentVariable("ETGM_ALLOC_FRAME_MB");
            float mb;
            if (!string.IsNullOrEmpty(raw)
                && float.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out mb) && mb > 0f)
                return (long)(mb * 1048576f);
            return 8L * 1048576L;
        }

        private static float ReadAllocSpikeMs()
        {
            string raw = Environment.GetEnvironmentVariable("ETGM_ALLOC_SPIKE_MS");
            float ms;
            if (!string.IsNullOrEmpty(raw)
                && float.TryParse(raw, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out ms) && ms > 0f)
                return ms;
            return 100f;
        }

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
            long prevD = allocPrevD;
            // 桶直方图要的是“本帧”的标记值，而下面的代码区会把 preRender/postRender 标记复位，
            // 所以在复位之前先把它们抄下来。
            long markA = allocMarkA, markLate = allocMarkLate;
            long markPre = allocMarkPreRender, markPost = allocMarkPostRender;
            bool lateFired = markLate >= 0;
            bool preFired = markPre >= 0;
            bool postFired = markPost >= 0;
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
            int gcDelta = allocGcPrev >= 0 && gcNow > allocGcPrev ? gcNow - allocGcPrev : 0;
            if (gcDelta > 0) allocGcCount += gcDelta;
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
            // #23：飞行记录仪输出。条件满足才写一行，然后计数+1；上限 20 行，超过只累加省略数。
            if (allocSpikeEnabled && prevD >= 0)
            {
                long frameDelta = allocMarkD - prevD;
                // 帧时长要用引擎给的整帧 delta，不是我们 Update 自己的窗口：671 ms 那种卡顿
                // 往往发生在我们的 Update 之外（原生/渲染），只看 Update 时长会漏掉。
                float frameDurationMs = Time.unscaledDeltaTime * 1000f;
                bool heapSpike = frameDelta >= allocSpikeBytes;
                bool timeSpike = frameDurationMs >= allocSpikeMs || frameMs >= allocSpikeMs;
                if (heapSpike || timeSpike)
                {
                    if (allocSpikeCount >= 20) allocSpikeOmitted++;
                    else
                    {
                        allocSpikeCount++;
                        long otherFrame = markA - prevD;
                        long renderFrame = lateFired ? markA - markLate : -1;
                        long preRenderFrame = (lateFired && preFired) ? markPre - markLate : -1;
                        long inRenderFrame = (preFired && postFired) ? markPost - markPre : -1;
                        long postRenderFrame = postFired ? markA - markPost : -1;
                        LogBoth("ALLOC-SPIKE role=" + (IsClient ? "client" : "host")
                            + " t=" + now.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + " ms=" + frameDurationMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + " updateMs=" + frameMs.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + " alloc=" + frameDelta.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " gc0=" + gcDelta
                            + " buckets modKB=" + (mod / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + ",preKB=" + (pre / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + ",midKB=" + (mid / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + ",tailKB=" + (tail / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + ",otherKB=" + (otherFrame / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                            + ",renderKB=" + BucketKb(renderFrame)
                            + ",preRenderKB=" + BucketKb(preRenderFrame)
                            + ",inRenderKB=" + BucketKb(inRenderFrame)
                            + ",postRenderKB=" + BucketKb(postRenderFrame)
                            + " hookMs=" + hookMs.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                            + " hookCalls=" + aaHookCalls
                            + " probes=" + (lateFired ? "late" : "-") + "/" + (preFired ? "pre" : "-") + "/" + (postFired ? "post" : "-")
                            + " largeRing=unavailable types=unavailable stacks=unavailable"
                            + " basis=heapSizeDelta spikes=" + allocSpikeCount);
                    }
                }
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

        private static string BucketKb(long bytes)
        {
            if (bytes < 0) return "na";
            return (bytes / 1024.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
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