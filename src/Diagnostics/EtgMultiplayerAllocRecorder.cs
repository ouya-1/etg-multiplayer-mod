using System;
using System.Globalization;
using UnityEngine;

namespace EtgMultiplayer
{
    // #23 分配飞行记录仪（2026-10-19 用户设计）。目标：不预估时刻，也能在会话结束时回答
    // “这轮最慢的几帧，时间花在哪一段、堆涨了多少”。
    //
    // 口径：
    //   * 整帧 wallMs 用**自己的探针时间戳**重算：本帧第一个探针 t0，下一帧第一个探针 t1，wall = t1 - t0；
    //     不再用 Time.unscaledDeltaTime 减本帧 phases（engineMs 只作对照）。
    //   * 段互不重叠、首尾相接：pre / mid / tail / late / preRender / inRender / postRender / presentMs。
    //     各段相加与 wallMs 相差 >= 1 ms 时记 gapMs 并写出落在哪两个探针之间。
    //   * 门槛：wallMs >= 100ms 或 heapDelta >= 8MB。
    //   * 名额：加载帧（IsLoadingLevel 及其后 2 s）不占游戏内名额，只保留最慢的 1 条；游戏内按 wallMs
    //     保留最慢 20 条，后来的更慢帧替换最轻的一条；堆增量最大的那条若不在 20 条内，额外保留 1 条。
    //   * 输出在会话结束时一次性写出（OnApplicationQuit / OnDestroy），平时不写日志。
    public partial class EtgMultiplayerPlugin
    {
        private const int AllocRecorderSlots = 20;

        private struct AllocRec
        {
            public float wallMs, engineMs, presentMs, gapMs;
            public float preMs, midMs, tailMs, lateMs, preRenderMs, inRenderMs, postRenderMs;
            public float canvasMs, animMs, projMs, spriteMs, baseSpriteMs;
            public long spriteCalls, baseSpriteCalls;
            public string cameraName, topMethods, cameraSummary, gapSummary, hookSummary;
            public double hookTotalMs;
            public float managedMs;
            public long animCalls, projCalls;
            public long heapDelta;
            // GC.GetTotalMemory(false) 是 used-size 估计（heap_size − free_bytes 下界），
            // 不能当活跃集；heapSizeBytes 是同一时刻 GC 分配器报告的总容量，
            // 两个值一起才能区分“容量扩张”和“占用增长”。cpuMs 是主线程 CPU 时间，
            // 用来把“CPU 忙”与“等待/停转”分开。
            public long heapSizeBytes, usedBytes;
            public float cpuMs;
            public int gc0;
            public long modKB, preKB, midKB, tailKB, otherKB, renderKB, preRenderKB, inRenderKB, postRenderKB;
            public double t;
            public bool hasRender;
            public bool extraHeap;
        }

        private sealed class AllocRecorderState
        {
            internal readonly AllocRec[] allocRecTop = new AllocRec[AllocRecorderSlots];
            internal int allocRecCount;
            internal AllocRec allocRecLoad;
            internal bool allocRecLoadSet;
            internal AllocRec allocRecMaxHeap;
            internal bool allocRecMaxHeapSet;
            internal int allocRecLoading, allocRecGameplay;
            internal bool allocRecPending;
            internal float allocRecPrevT0, allocRecPrevEngineMs;
            internal long allocRecPrevHeapDelta;
            internal int allocRecPrevGc;
            internal bool allocRecPrevLoading;
            internal long allocRecPrevMod, allocRecPrevPre, allocRecPrevMid, allocRecPrevTail;
            internal long allocRecPrevOther, allocRecPrevRender, allocRecPrevPreR, allocRecPrevInR, allocRecPrevPostR;
            internal bool allocRecFlushed;

            // 帧首采样：cpuMs 用“本帧起点 → 下帧起点”的线程 CPU 差，和 wallMs 同一区间；
            // usedBytes/heapSizeBytes 在同一时点各取一次，才能算“占用 / 容量”。
            internal long allocRecPrevCpuTicks = -1L;

            // 帧首边界的上一帧采样：gc 与 used 都用这两个值做差，区间与 wallMs/cpuMs 完全一致。
            internal int allocRecPrevGcBegin = -1;
            internal long allocRecPrevUsed = -1L;
            internal float allocLoadingClearAt;
            internal float allocTBeforeRender = -1f, allocTCanvasTail = -1f;
            internal bool allocRecorderProbesHooked;
            internal int hookCount;
            internal long allocAnimTicks, allocAnimCalls, allocProjTicks, allocProjCalls;
            internal long allocSpriteTicks, allocSpriteCalls, allocBaseSpriteTicks, allocBaseSpriteCalls;
        }

        private readonly AllocRecorderState allocRecorderState = new AllocRecorderState();

        // #271 记录仪诊断模式：默认 light（只保留帧耗时/GC/loading/桶/保留判定），
        // ETGM_RECORDER_MODE=heavy 显式启用全方法计时/Hook/GAP/相机摘要/stopwatch 等重型诊断。
        // 启动读一次，不热切换；未启用/不可用字段在日志里输出 disabled/n/a，不伪报 0。
        private static readonly AllocRecorderMode.Parsed allocRecMode =
            AllocRecorderMode.ParseValue(Environment.GetEnvironmentVariable(AllocRecorderMode.EnvName));
        private static bool AllocRecHeavy { get { return allocRecMode.Heavy; } }
        private static bool allocRecMethodTimersReady, allocRecHookTimersReady, allocRecCameraTripleReady;
        private static bool allocRecSwAnimReady, allocRecSwProjReady, allocRecSwSpriteReady, allocRecSwBaseSpriteReady;
        private static int allocRecStopwatchInstalled;

        // mono.dll 导出的 Boehm 计数：mono_gc_get_heap_size() 就是 Unity 旧 Mono 里
        // GC.GetTotalMemory(false) 的减数里的被减数，单独读它不经过 managed 层。
        [System.Runtime.InteropServices.DllImport("mono", EntryPoint = "mono_gc_get_heap_size")]
        private static extern long MonoGcHeapSize();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentThread();

        // FILETIME 是 8 字节，直接用 long 承接；kernel + user 即线程累计 CPU 时间（100 ns）。
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit,
            out long kernel, out long user);

        // 主线程 CPU 时间（100 ns 单位）。失败返回 -1，绝不抛异常进热路径。
        private static long ThreadCpuTicks()
        {
            try
            {
                long creation, exit, kernel, user;
                if (!GetThreadTimes(GetCurrentThread(), out creation, out exit, out kernel, out user)) return -1L;
                return kernel + user;
            }
            catch (Exception) { return -1L; }
        }

        private bool AllocRecorderLoadingNow()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null) return false;
            if (gm.IsLoadingLevel) { allocRecorderState.allocLoadingClearAt = 0f; return true; }
            if (allocRecorderState.allocLoadingClearAt <= 0f) allocRecorderState.allocLoadingClearAt = Time.realtimeSinceStartup;
            return Time.realtimeSinceStartup - allocRecorderState.allocLoadingClearAt <= 2f;
        }

        private Camera allocRenderCamera;

        private void InstallAllocRecorderProbes()
        {
            if (allocRecorderState.allocRecorderProbesHooked) return;
            allocRecorderState.allocRecorderProbesHooked = true;
            AllocRecorderMode.InstallCounts counts = new AllocRecorderMode.InstallCounts();
            counts.FrameProbes = 4;
            counts.LateProbes = 1;
            counts.CameraRenderAvailable = allocCameraHooked;
            counts.CameraRender = allocCameraHooked ? 2 : 0;
            counts.StopwatchesAttempted = 4;
            if (AllocRecHeavy)
            {
                // 1) 玩家循环 PostLateUpdate 子系统树：本 Unity 构建的 UnityEngine.CoreModule 里没有
                //    UnityEngine.PlayerLoop / PostLateUpdate / UpdateAllRenderers / FinishFrameRendering
                //    这些托管符号（启动探针见 PLAYERLOOP-TREE 行），因此没有可包装的 updateDelegate。
                LogBoth("PLAYERLOOP-TREE unavailable reason=no-managed-playerloop-api"
                    + " probed=PlayerLoop,PostLateUpdate,UpdateAllRenderers,FinishFrameRendering");
                LogBoth("BOUNDS late=EtgMultiplayerPlugin.Update-end->Application.onBeforeRender"
                    + " preRender=Application.onBeforeRender->Camera.onPreRender"
                    + " beforeRender=yes");
                try { counts.HookTimersAvailable = EtgMultiplayerGapHooks.InstallHookTimers(this, ref allocRecorderState.hookCount); }
                catch (Exception ex) { LogBoth("HOOKS-FAIL ex=" + ex.GetType().Name + " msg=" + ex.Message); }
                allocRecHookTimersReady = counts.HookTimersAvailable;
                counts.HookTimers = allocRecorderState.hookCount;
                try { InstallAllocMethodTimers(); }
                catch (Exception ex) { LogBoth("PATCH-FAIL ex=" + ex.GetType().Name + " msg=" + ex.Message); }
                counts.MethodTimersAvailable = allocTimedIndex != null;
                allocRecMethodTimersReady = counts.MethodTimersAvailable;
                if (counts.MethodTimersAvailable)
                {
                    counts.MethodTimers = allocMethodsUpdate + allocMethodsLate;
                    counts.MethodTimersFailed = allocMethodPatchFailed;
                }
                try { AllocCameraTripleHook(); counts.CameraTripleAvailable = true; counts.CameraTriple = 3; }
                catch (Exception e) { LogBoth("camera triple hook failed: " + e.Message); }
                allocRecCameraTripleReady = counts.CameraTripleAvailable;
                try { Application.onBeforeRender += AllocBeforeRenderProbe; counts.BeforeRenderAvailable = true; counts.BeforeRender = 1; }
                catch (Exception e) { LogBoth("alloc recorder beforeRender probe failed: " + e.Message); }
                // Canvas.willRenderCanvases 在 UnityEngine.UIModule 里，本工程的编译引用没有该程序集；
                // 按用户规则“没有对应子系统就跳过”，不自己造回调，canvas 段输出 n/a。
                try
                {
                    HarmonyLib.Harmony harmony = new HarmonyLib.Harmony("etgm.alloc.stopwatch");
                    System.Reflection.MethodInfo anim = HarmonyLib.AccessTools.Method(typeof(tk2dSpriteAnimator), "LateUpdate", Type.EmptyTypes);
                    if (anim != null)
                    {
                        harmony.Patch(anim,
                            prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("AnimTimerPrefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)),
                            postfix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("AnimTimerPostfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                        allocRecSwAnimReady = true;
                        allocRecStopwatchInstalled++;
                    }
                    System.Reflection.MethodInfo proj = HarmonyLib.AccessTools.Method(typeof(Projectile), "Update", Type.EmptyTypes);
                    if (proj != null)
                    {
                        harmony.Patch(proj,
                            prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjTimerPrefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)),
                            postfix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjTimerPostfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                        allocRecSwProjReady = true;
                        allocRecStopwatchInstalled++;
                    }
                    LogBoth("ALLOC-RECORDER stopwatches installed anim=" + (anim != null ? 1 : 0) + " projectile=" + (proj != null ? 1 : 0));
                }
                catch (Exception e) { LogBoth("alloc recorder stopwatch install failed: " + e.Message); }
                counts.Stopwatches = allocRecStopwatchInstalled;
                counts.GapRingAvailable = counts.HookTimersAvailable;
            }
            else
            {
                LogBoth("BOUNDS late=EtgMultiplayerPlugin.Update-end->Application.onBeforeRender"
                    + " preRender=Application.onBeforeRender->Camera.onPreRender"
                    + " beforeRender=disabled");
            }
            LogBoth(AllocRecorderMode.BuildReceipt(IsClient ? "client" : "host", allocRecMode, counts));
            if (allocRecMode.UnknownValue)
                LogBoth("ALLOC-RECORDER-WARN unknown " + AllocRecorderMode.EnvName + "=" + allocRecMode.RawValue
                    + " -> mode=light (only explicit heavy enables heavy diagnostics)");
        }

        // Application.onBeforeRender 在本构建里没有第三方订阅者（HOOKS-LIST 0/0/1/1），
        // 所以只能挂自己的探针；进入/返回各记一个 GAP 点，把 late 拆成
        // update-end->beforeRender-in（其余 Update + LateUpdate + 引擎）与
        // beforeRender-out->preRender（引擎提交前准备）。
        private void AllocBeforeRenderProbe()
        {
            allocRecorderState.allocTBeforeRender = Time.realtimeSinceStartup;
            EtgMultiplayerGapHooks.GapMark(1, null);
            EtgMultiplayerGapHooks.GapMark(2, null);
        }

        private static void AnimTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void AnimTimerPostfix(long __state)
        {
            Instance.allocRecorderState.allocAnimTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocRecorderState.allocAnimCalls++;
        }
        private static void SpriteTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void SpriteTimerPostfix(long __state)
        {
            Instance.allocRecorderState.allocSpriteTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocRecorderState.allocSpriteCalls++;
        }
        private static void BaseSpriteTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void BaseSpriteTimerPostfix(long __state)
        {
            Instance.allocRecorderState.allocBaseSpriteTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocRecorderState.allocBaseSpriteCalls++;
        }
        private static void ProjTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void ProjTimerPostfix(long __state)
        {
            Instance.allocRecorderState.allocProjTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocRecorderState.allocProjCalls++;
        }

        // 帧首调用：先用 t1（= 本帧 t0）结算上一帧，再记录本帧起点。
        private void AllocRecorderFrameBegin(float t0)
        {
            InstallAllocRecorderProbes();
            // 结算顺序：先读上一帧的累加器（managedMs/hook/GAP 都从这里取），再清零。
            // 之前清零写在函数开头、读取写在后面，读到的永远是 0/空环——managedMs=0.0 与
            // 没有 GAP 行都是这个顺序造成的，不是“没有数据”。
            long cpuTicksNow = ThreadCpuTicks();
            long heapSizeNow = -1L;
            try { heapSizeNow = MonoGcHeapSize(); } catch (Exception) { heapSizeNow = -1L; }
            long usedNow = AllocNow();
            int camFrameId = allocCameraFrameId;
            int gcNowBegin = GC.CollectionCount(0);
            int gcDeltaFrame = allocRecorderState.allocRecPrevGcBegin >= 0 && gcNowBegin >= allocRecorderState.allocRecPrevGcBegin
                ? gcNowBegin - allocRecorderState.allocRecPrevGcBegin : -1;
            long usedDeltaFrame = allocRecorderState.allocRecPrevUsed >= 0L ? usedNow - allocRecorderState.allocRecPrevUsed : -1L;
            if (allocRecorderState.allocRecPending)
            {
                float wall = (t0 - allocRecorderState.allocRecPrevT0) * 1000f;
                AllocRec rec = default(AllocRec);
                rec.wallMs = wall;
                rec.engineMs = allocRecorderState.allocRecPrevEngineMs;
                // 逐帧记录用的差分全部来自帧首边界，和 wallMs/cpuMs 同一区间。
                rec.heapDelta = usedDeltaFrame;
                rec.gc0 = gcDeltaFrame;
                rec.t = Time.unscaledTime;
                rec.modKB = KbValue(allocRecorderState.allocRecPrevMod);
                rec.preKB = KbValue(allocRecorderState.allocRecPrevPre);
                rec.midKB = KbValue(allocRecorderState.allocRecPrevMid);
                rec.tailKB = KbValue(allocRecorderState.allocRecPrevTail);
                rec.otherKB = KbValue(allocRecorderState.allocRecPrevOther);
                rec.renderKB = KbValue(allocRecorderState.allocRecPrevRender);
                rec.preRenderKB = KbValue(allocRecorderState.allocRecPrevPreR);
                rec.inRenderKB = KbValue(allocRecorderState.allocRecPrevInR);
                rec.postRenderKB = KbValue(allocRecorderState.allocRecPrevPostR);

                float p0 = allocRecorderState.allocRecPrevT0, pB = allocTB, pC = allocTC, pD = allocTD;
                float pLate = allocTLate, pPre = allocTPre, pPostFirst = allocTPostFirst, pPostLast = allocTPostLast;
                rec.preMs = Math.Max(0f, (pB - p0) * 1000f);
                rec.midMs = Math.Max(0f, (pC - pB) * 1000f);
                rec.tailMs = Math.Max(0f, (pD - pC) * 1000f);
                rec.lateMs = pLate > 0f ? Math.Max(0f, (pLate - pD) * 1000f) : -1f;
                rec.preRenderMs = pLate > 0f && pPre > 0f ? Math.Max(0f, (pPre - pLate) * 1000f) : -1f;
                rec.inRenderMs = pPre > 0f && pPostFirst > 0f ? Math.Max(0f, (pPostFirst - pPre) * 1000f) : -1f;
                rec.postRenderMs = pPostFirst > 0f && pPostLast > 0f ? Math.Max(0f, (pPostLast - pPostFirst) * 1000f) : -1f;
                float pBef = allocRecorderState.allocTBeforeRender, pCanvas = allocRecorderState.allocTCanvasTail;
                if (pBef > 0f) rec.lateMs = Math.Max(0f, (pBef - pD) * 1000f);
                float canvasMs = -1f, preRenderMs = -1f;
                if (pBef > 0f && pCanvas > 0f && pPostFirst > 0f)
                {
                    canvasMs = Math.Max(0f, (pCanvas - pBef) * 1000f);
                    preRenderMs = Math.Max(0f, (pPostFirst - pCanvas) * 1000f);
                }
                else if (pBef > 0f && pPre > 0f)
                {
                    // 没有 canvas 探针时，preRender = beforeRender → 相机 onPreRender（渲染提交仍归 inRender）
                    preRenderMs = Math.Max(0f, (pPre - pBef) * 1000f);
                }
                rec.canvasMs = canvasMs;
                if (preRenderMs >= 0f) rec.preRenderMs = preRenderMs;
                rec.animMs = (float)(allocRecorderState.allocAnimTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.projMs = (float)(allocRecorderState.allocProjTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.spriteMs = (float)(allocRecorderState.allocSpriteTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.spriteCalls = allocRecorderState.allocSpriteCalls;
                rec.baseSpriteMs = (float)(allocRecorderState.allocBaseSpriteTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.baseSpriteCalls = allocRecorderState.allocBaseSpriteCalls;
                allocRecorderState.allocSpriteTicks = 0; allocRecorderState.allocSpriteCalls = 0; allocRecorderState.allocBaseSpriteTicks = 0; allocRecorderState.allocBaseSpriteCalls = 0;
                rec.animCalls = allocRecorderState.allocAnimCalls; rec.projCalls = allocRecorderState.allocProjCalls;
                allocRecorderState.allocAnimTicks = 0; allocRecorderState.allocAnimCalls = 0; allocRecorderState.allocProjTicks = 0; allocRecorderState.allocProjCalls = 0;
                rec.hasRender = pPostFirst > 0f;
                allocRecorderState.allocTBeforeRender = -1f; allocRecorderState.allocTCanvasTail = -1f;
                float tailToNow = rec.hasRender
                    ? Math.Max(0f, (t0 - pPostLast) * 1000f)
                    : Math.Max(0f, wall - (rec.preMs + rec.midMs + rec.tailMs
                        + Math.Max(0f, rec.lateMs) + Math.Max(0f, rec.preRenderMs)));
                rec.presentMs = tailToNow;
                float sum = rec.preMs + rec.midMs + rec.tailMs
                    + Math.Max(0f, rec.lateMs) + Math.Max(0f, rec.preRenderMs)
                    + Math.Max(0f, rec.inRenderMs) + Math.Max(0f, rec.postRenderMs) + rec.presentMs;
                rec.gapMs = wall - sum;
                rec.cpuMs = allocRecorderState.allocRecPrevCpuTicks >= 0L && cpuTicksNow >= 0L
                    ? (float)((cpuTicksNow - allocRecorderState.allocRecPrevCpuTicks) / 10000.0) : -1f;
                rec.usedBytes = usedNow;
                rec.heapSizeBytes = heapSizeNow;

                // ---- 保留决策：先只用数值判定，未入选帧不构造任何摘要 ----
                bool loading = allocRecorderState.allocRecPrevLoading;
                int lightestSlot = -1;
                float lightestWall = 0f;
                if (!loading && allocRecorderState.allocRecCount >= AllocRecorderSlots)
                {
                    lightestSlot = 0;
                    lightestWall = allocRecorderState.allocRecTop[0].wallMs;
                    for (int i = 1; i < allocRecorderState.allocRecCount; i++)
                        if (allocRecorderState.allocRecTop[i].wallMs < lightestWall) { lightestSlot = i; lightestWall = allocRecorderState.allocRecTop[i].wallMs; }
                }
                AllocRecorderPlan.Decision keep = AllocRecorderPlan.Decide(
                    loading, rec.wallMs, rec.heapDelta,
                    allocRecorderState.allocRecCount, AllocRecorderSlots, lightestWall, lightestSlot,
                    allocRecorderState.allocRecLoadSet, allocRecorderState.allocRecLoad.wallMs,
                    allocRecorderState.allocRecMaxHeapSet, allocRecorderState.allocRecMaxHeap.heapDelta);
                if (loading) allocRecorderState.allocRecLoading++;
                else if (keep.Qualifies) allocRecorderState.allocRecGameplay++;

                // 同一帧命中多个保留理由时，摘要只生成一次，再写进各自位置。
                if (keep.NeedsSnapshot)
                {
                    // 相机名字来自轻量层（Attribution 自有 Camera.onPostRender，两模式都保留）；
                    // 重型摘要只在 heavy 且对应安装就绪时构造，未启用/不可用字段由输出层标 disabled/n/a。
                    allocCameraSummaryFrameId = camFrameId;
                    rec.cameraName = allocRenderCamera != null ? allocRenderCamera.name : "none";
                    if (AllocRecHeavy)
                    {
                        if (allocRecMethodTimersReady)
                        {
                            rec.managedMs = (float)AllocManagedMs();
                            rec.topMethods = AllocTopMethods(8);
                        }
                        else
                        {
                            rec.managedMs = -1f;
                            rec.topMethods = "";
                        }
                        if (allocRecCameraTripleReady) rec.cameraSummary = AllocCameraSummary();
                        else rec.cameraSummary = "";
                        if (allocRecHookTimersReady)
                        {
                            rec.gapSummary = EtgMultiplayerGapHooks.GapSummary();
                            double hookTotal;
                            rec.hookSummary = EtgMultiplayerGapHooks.HookSummary(out hookTotal);
                            rec.hookTotalMs = hookTotal;
                        }
                        else
                        {
                            rec.gapSummary = "";
                            rec.hookSummary = "";
                            rec.hookTotalMs = -1.0;
                        }
                    }
                    else
                    {
                        rec.managedMs = -1f;
                        rec.topMethods = "";
                        rec.cameraSummary = "";
                        rec.gapSummary = "";
                        rec.hookSummary = "";
                        rec.hookTotalMs = -1.0;
                    }

                    if (keep.KeepTop)
                    {
                        if (keep.TopSlot < 0 || keep.TopSlot > allocRecorderState.allocRecCount) AllocRecorderStore(rec);
                        else if (keep.TopSlot == allocRecorderState.allocRecCount) allocRecorderState.allocRecTop[allocRecorderState.allocRecCount++] = rec;
                        else allocRecorderState.allocRecTop[keep.TopSlot] = rec;
                    }
                    if (keep.KeepLoading) { allocRecorderState.allocRecLoad = rec; allocRecorderState.allocRecLoadSet = true; }
                    if (keep.KeepHeapMax) { allocRecorderState.allocRecMaxHeap = rec; allocRecorderState.allocRecMaxHeapSet = true; }
                }
            }
            // 清零与边界推进对所有帧都执行（包括未入选帧）：GapReset 会清掉本帧的 GAP 槽，
            // 所以本帧没调用 GapSummary() 也不会把间隙累积到下一帧。
            if (AllocRecHeavy)
            {
                AllocResetMethodCounters();
                EtgMultiplayerGapHooks.GapReset();
                EtgMultiplayerGapHooks.HookReset();
            }
            allocCameraFrameId++;
            allocRecorderState.allocRecPrevCpuTicks = cpuTicksNow;
            allocRecorderState.allocRecPrevGcBegin = gcNowBegin;
            allocRecorderState.allocRecPrevUsed = usedNow;
            allocRecorderState.allocRecPending = true;
            allocRecorderState.allocRecPrevT0 = t0;
            allocRecorderState.allocRecPrevEngineMs = Time.unscaledDeltaTime * 1000f;
        }

        // 帧尾调用：只记本帧的桶与堆增量，结算放到下一帧首（那时才知道 t1）。
        private void AllocRecorderFrameEnd(long prevD, long mod, long pre, long mid, long tail,
            float engineMs, int gcDelta, float now)
        {
            allocRecorderState.allocRecPrevEngineMs = engineMs;
            allocRecorderState.allocRecPrevHeapDelta = prevD >= 0 ? allocMarkD - prevD : 0L;
            allocRecorderState.allocRecPrevGc = gcDelta;
            allocRecorderState.allocRecPrevLoading = AllocRecorderLoadingNow();
            allocRecorderState.allocRecPrevMod = mod; allocRecorderState.allocRecPrevPre = pre; allocRecorderState.allocRecPrevMid = mid; allocRecorderState.allocRecPrevTail = tail;
            long markA = allocMarkA, markDprev = prevD;
            allocRecorderState.allocRecPrevOther = markDprev >= 0 ? markA - markDprev : -1L;
            allocRecorderState.allocRecPrevRender = allocMarkLate >= 0 ? markA - allocMarkLate : -1L;
            allocRecorderState.allocRecPrevPreR = allocMarkLate >= 0 && allocMarkPreRender >= 0 ? allocMarkPreRender - allocMarkLate : -1L;
            allocRecorderState.allocRecPrevInR = allocMarkPreRender >= 0 && allocMarkPostRender >= 0 ? allocMarkPostRender - allocMarkPreRender : -1L;
            allocRecorderState.allocRecPrevPostR = allocMarkPostRender >= 0 ? markA - allocMarkPostRender : -1L;
        }

        private void AllocRecorderStore(AllocRec rec)
        {
            if (allocRecorderState.allocRecCount < AllocRecorderSlots)
            {
                allocRecorderState.allocRecTop[allocRecorderState.allocRecCount++] = rec;
                return;
            }
            int lightest = 0;
            for (int i = 1; i < allocRecorderState.allocRecCount; i++)
                if (allocRecorderState.allocRecTop[i].wallMs < allocRecorderState.allocRecTop[lightest].wallMs) lightest = i;
            if (rec.wallMs > allocRecorderState.allocRecTop[lightest].wallMs) allocRecorderState.allocRecTop[lightest] = rec;
        }

        private string AllocRecorderLine(string label, AllocRec r)
        {
            string cameraName = r.cameraName == null ? "none" : r.cameraName;
            string diagFields;
            if (AllocRecHeavy)
            {
                diagFields = " animatorMs=" + AllocRecorderMode.FieldText(true, allocRecSwAnimReady, Ms(r.animMs))
                    + " animatorCalls=" + AllocRecorderMode.FieldText(true, allocRecSwAnimReady, r.animCalls.ToString(CultureInfo.InvariantCulture))
                    + " projectileMs=" + AllocRecorderMode.FieldText(true, allocRecSwProjReady, Ms(r.projMs))
                    + " projectileCalls=" + AllocRecorderMode.FieldText(true, allocRecSwProjReady, r.projCalls.ToString(CultureInfo.InvariantCulture))
                    + " tk2dSpriteMs=" + AllocRecorderMode.FieldText(true, allocRecSwSpriteReady, Ms(r.spriteMs))
                    + " tk2dSpriteCalls=" + AllocRecorderMode.FieldText(true, allocRecSwSpriteReady, r.spriteCalls.ToString(CultureInfo.InvariantCulture))
                    + " tk2dBaseSpriteMs=" + AllocRecorderMode.FieldText(true, allocRecSwBaseSpriteReady, Ms(r.baseSpriteMs))
                    + " tk2dBaseSpriteCalls=" + AllocRecorderMode.FieldText(true, allocRecSwBaseSpriteReady, r.baseSpriteCalls.ToString(CultureInfo.InvariantCulture))
                    + " camera=" + cameraName
                    + " managedMs=" + AllocRecorderMode.FieldText(true, allocRecMethodTimersReady, r.managedMs.ToString("0.0", CultureInfo.InvariantCulture))
                    + (allocRecCameraTripleReady ? r.cameraSummary : "")
                    + (allocRecMethodTimersReady ? r.topMethods : "")
                    + " hookMsTotal=" + AllocRecorderMode.FieldText(true, allocRecHookTimersReady, r.hookTotalMs.ToString("0.0", CultureInfo.InvariantCulture))
                    + (allocRecHookTimersReady ? r.gapSummary + r.hookSummary : "");
            }
            else
            {
                // 轻量：重型字段显式 disabled（不是 0ms/0 calls）；camera 名字来自轻量层。
                diagFields = " animatorMs=disabled animatorCalls=disabled"
                    + " projectileMs=disabled projectileCalls=disabled"
                    + " tk2dSpriteMs=disabled tk2dSpriteCalls=disabled"
                    + " tk2dBaseSpriteMs=disabled tk2dBaseSpriteCalls=disabled"
                    + " camera=" + cameraName
                    + " managedMs=disabled hookMsTotal=disabled";
            }
            return "[ALLOC-" + label + "] role=" + (IsClient ? "client" : "host")
                + " t=" + r.t.ToString("0.0", CultureInfo.InvariantCulture)
                + " wallMs=" + r.wallMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " engineMs=" + r.engineMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " heapDelta=" + r.heapDelta.ToString(CultureInfo.InvariantCulture)
                + " gc0=" + r.gc0
                + " phases pre=" + Ms(r.preMs) + " mid=" + Ms(r.midMs) + " tail=" + Ms(r.tailMs)
                + " late=" + Ms(r.lateMs) + " preRender=" + Ms(r.preRenderMs) + " inRender=" + Ms(r.inRenderMs)
                + " postRender=" + Ms(r.postRenderMs) + " presentMs=" + Ms(r.presentMs)
                + " canvas=n/a"
                + diagFields
                + " gapMs=" + r.gapMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " cpuMs=" + r.cpuMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " usedMB=" + (r.usedBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " heapSizeMB=" + (r.heapSizeBytes < 0 ? "n/a" : (r.heapSizeBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture))
                + " usedDelta=n/a"
                + " buckets modKB=" + AllocRecorderMode.KbText(r.modKB) + ",preKB=" + AllocRecorderMode.KbText(r.preKB)
                + ",midKB=" + AllocRecorderMode.KbText(r.midKB) + ",tailKB=" + AllocRecorderMode.KbText(r.tailKB)
                + ",otherKB=" + AllocRecorderMode.KbText(r.otherKB) + ",renderKB=" + AllocRecorderMode.KbText(r.renderKB)
                + ",preRenderKB=" + AllocRecorderMode.KbText(r.preRenderKB) + ",inRenderKB=" + AllocRecorderMode.KbText(r.inRenderKB)
                + ",postRenderKB=" + AllocRecorderMode.KbText(r.postRenderKB)
                + AllocRecorderMode.SummaryPlaceholders(AllocRecHeavy, allocRecMethodTimersReady, allocRecCameraTripleReady, allocRecHookTimersReady);
        }

        private static string Ms(float ms)
        {
            return ms < 0f ? "n/a" : ms.ToString("0.0", CultureInfo.InvariantCulture) + "ms";
        }

        // 缺 mark 的桶由 FrameEnd 写 -1；这里保留负值，输出层 KbText 再显示 n/a（正常帧仍整数 KB）。
        private static long KbValue(long bytes)
        {
            return bytes < 0L ? -1L : bytes / 1024L;
        }

        private void AllocRecorderFlush(string reason)
        {
            if (allocRecorderState.allocRecFlushed) return;
            allocRecorderState.allocRecFlushed = true;
            float maxWall = 0f; float presentAtMax = 0f; long maxHeap = 0L;
            for (int i = 0; i < allocRecorderState.allocRecCount; i++)
            {
                if (allocRecorderState.allocRecTop[i].wallMs > maxWall) { maxWall = allocRecorderState.allocRecTop[i].wallMs; presentAtMax = allocRecorderState.allocRecTop[i].presentMs; }
                if (allocRecorderState.allocRecTop[i].heapDelta > maxHeap) maxHeap = allocRecorderState.allocRecTop[i].heapDelta;
            }
            if (allocRecorderState.allocRecLoadSet && allocRecorderState.allocRecLoad.wallMs > maxWall) { maxWall = allocRecorderState.allocRecLoad.wallMs; presentAtMax = allocRecorderState.allocRecLoad.presentMs; }
            if (allocRecorderState.allocRecMaxHeapSet && allocRecorderState.allocRecMaxHeap.heapDelta > maxHeap) maxHeap = allocRecorderState.allocRecMaxHeap.heapDelta;
            LogBoth("ALLOC-SPIKE-SUMMARY role=" + (IsClient ? "client" : "host")
                + " reason=" + reason
                + " loadingSpikes=" + allocRecorderState.allocRecLoading + " gameplaySpikes=" + allocRecorderState.allocRecGameplay
                + " stored=" + allocRecorderState.allocRecCount + " maxWallMs=" + maxWall.ToString("0.0", CultureInfo.InvariantCulture)
                + " maxHeapDelta=" + maxHeap.ToString(CultureInfo.InvariantCulture)
                + " presentMsAtMaxWall=" + presentAtMax.ToString("0.0", CultureInfo.InvariantCulture)
                + " probeUsPerFrame=" + ((allocProbeNs * 4L) / 1000.0).ToString("0.00", CultureInfo.InvariantCulture)
                + AllocRecorderMode.SummarySuffix(AllocRecHeavy));
            // 最慢的在前
            for (int i = 0; i < allocRecorderState.allocRecCount; i++)
            {
                int best = i;
                for (int j = i + 1; j < allocRecorderState.allocRecCount; j++)
                    if (allocRecorderState.allocRecTop[j].wallMs > allocRecorderState.allocRecTop[best].wallMs) best = j;
                AllocRec tmp = allocRecorderState.allocRecTop[i]; allocRecorderState.allocRecTop[i] = allocRecorderState.allocRecTop[best]; allocRecorderState.allocRecTop[best] = tmp;
            }
            for (int i = 0; i < allocRecorderState.allocRecCount; i++)
                LogBoth(AllocRecorderLine("SPIKE", allocRecorderState.allocRecTop[i]));
            if (allocRecorderState.allocRecMaxHeapSet && allocRecorderState.allocRecCount > 0 && allocRecorderState.allocRecMaxHeap.heapDelta > allocRecorderState.allocRecTop[allocRecorderState.allocRecCount - 1].heapDelta)
                LogBoth(AllocRecorderLine("SPIKE-HEAPMAX", allocRecorderState.allocRecMaxHeap));
            if (allocRecorderState.allocRecLoadSet) LogBoth(AllocRecorderLine("SPIKE-LOADING", allocRecorderState.allocRecLoad));
        }
    }
}
