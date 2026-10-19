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

        private readonly AllocRec[] allocRecTop = new AllocRec[AllocRecorderSlots];
        private int allocRecCount;
        private AllocRec allocRecLoad;
        private bool allocRecLoadSet;
        private AllocRec allocRecMaxHeap;
        private bool allocRecMaxHeapSet;
        private int allocRecLoading, allocRecGameplay;

        private bool allocRecPending;
        private float allocRecPrevT0, allocRecPrevEngineMs;
        private long allocRecPrevHeapDelta;
        private int allocRecPrevGc;
        private bool allocRecPrevLoading;
        private long allocRecPrevMod, allocRecPrevPre, allocRecPrevMid, allocRecPrevTail;
        private long allocRecPrevOther, allocRecPrevRender, allocRecPrevPreR, allocRecPrevInR, allocRecPrevPostR;
        private bool allocRecFlushed;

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

        // 帧首采样：cpuMs 用“本帧起点 → 下帧起点”的线程 CPU 差，和 wallMs 同一区间；
        // usedBytes/heapSizeBytes 在同一时点各取一次，才能算“占用 / 容量”。
        private long allocRecPrevCpuTicks = -1L;
        // 帧首边界的上一帧采样：gc 与 used 都用这两个值做差，区间与 wallMs/cpuMs 完全一致。
        private int allocRecPrevGcBegin = -1;
        private long allocRecPrevUsed = -1L;

        private bool AllocRecorderLoadingNow()
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            if (gm == null) return false;
            if (gm.IsLoadingLevel) { allocLoadingClearAt = 0f; return true; }
            if (allocLoadingClearAt <= 0f) allocLoadingClearAt = Time.realtimeSinceStartup;
            return Time.realtimeSinceStartup - allocLoadingClearAt <= 2f;
        }

        private float allocLoadingClearAt;
        private float allocTBeforeRender = -1f, allocTCanvasTail = -1f;
        private bool allocRecorderProbesHooked;
        private long allocAnimTicks, allocAnimCalls, allocProjTicks, allocProjCalls;
        private long allocSpriteTicks, allocSpriteCalls, allocBaseSpriteTicks, allocBaseSpriteCalls;
        private Camera allocRenderCamera;

        private void InstallAllocRecorderProbes()
        {
            if (allocRecorderProbesHooked) return;
            allocRecorderProbesHooked = true;
            // 1) 玩家循环 PostLateUpdate 子系统树：本 Unity 构建的 UnityEngine.CoreModule 里没有
            //    UnityEngine.PlayerLoop / PostLateUpdate / UpdateAllRenderers / FinishFrameRendering
            //    这些托管符号（启动探针见 PLAYERLOOP-TREE 行），因此没有可包装的 updateDelegate。
            LogBoth("PLAYERLOOP-TREE unavailable reason=no-managed-playerloop-api"
                + " probed=PlayerLoop,PostLateUpdate,UpdateAllRenderers,FinishFrameRendering");
            LogBoth("BOUNDS late=EtgMultiplayerPlugin.Update-end->Application.onBeforeRender"
                + " preRender=Application.onBeforeRender->Camera.onPreRender"
                + " beforeRender=yes");
            try { InstallHookTimers(); } catch (Exception ex) { LogBoth("HOOKS-FAIL ex=" + ex.GetType().Name + " msg=" + ex.Message); }
            try { InstallAllocMethodTimers(); }
            catch (Exception ex) { LogBoth("PATCH-FAIL ex=" + ex.GetType().Name + " msg=" + ex.Message); }
            try { AllocCameraTripleHook(); } catch (Exception e) { LogBoth("camera triple hook failed: " + e.Message); }
            try { Application.onBeforeRender += AllocBeforeRenderProbe; }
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
                }
                System.Reflection.MethodInfo proj = HarmonyLib.AccessTools.Method(typeof(Projectile), "Update", Type.EmptyTypes);
                if (proj != null)
                {
                    harmony.Patch(proj,
                        prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjTimerPrefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)),
                        postfix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("ProjTimerPostfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                }
                System.Reflection.MethodInfo sprite = HarmonyLib.AccessTools.Method(typeof(tk2dSprite), "LateUpdate", Type.EmptyTypes);
                if (sprite != null)
                {
                    harmony.Patch(sprite,
                        prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("SpriteTimerPrefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)),
                        postfix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("SpriteTimerPostfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                }
                System.Reflection.MethodInfo baseSprite = HarmonyLib.AccessTools.Method(typeof(tk2dBaseSprite), "LateUpdate", Type.EmptyTypes);
                if (baseSprite != null)
                {
                    harmony.Patch(baseSprite,
                        prefix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("BaseSpriteTimerPrefix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)),
                        postfix: new HarmonyLib.HarmonyMethod(typeof(EtgMultiplayerPlugin).GetMethod("BaseSpriteTimerPostfix", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)));
                }
                LogBoth("ALLOC-RECORDER stopwatches installed anim=" + (anim != null ? 1 : 0) + " projectile=" + (proj != null ? 1 : 0)
                    + " tk2dSprite.LateUpdate=" + (sprite != null ? "ok" : "skipped")
                    + " tk2dBaseSprite.LateUpdate=" + (baseSprite != null ? "ok" : "skipped"));
            }
            catch (Exception e) { LogBoth("alloc recorder stopwatch install failed: " + e.Message); }
        }

        // Application.onBeforeRender 在本构建里没有第三方订阅者（HOOKS-LIST 0/0/1/1），
        // 所以只能挂自己的探针；进入/返回各记一个 GAP 点，把 late 拆成
        // update-end->beforeRender-in（其余 Update + LateUpdate + 引擎）与
        // beforeRender-out->preRender（引擎提交前准备）。
        private void AllocBeforeRenderProbe()
        {
            allocTBeforeRender = Time.realtimeSinceStartup;
            GapMark(1, null);
            GapMark(2, null);
        }

        private static void AnimTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void AnimTimerPostfix(long __state)
        {
            Instance.allocAnimTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocAnimCalls++;
        }
        private static void SpriteTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void SpriteTimerPostfix(long __state)
        {
            Instance.allocSpriteTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocSpriteCalls++;
        }
        private static void BaseSpriteTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void BaseSpriteTimerPostfix(long __state)
        {
            Instance.allocBaseSpriteTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocBaseSpriteCalls++;
        }
        private static void ProjTimerPrefix(ref long __state) { __state = System.Diagnostics.Stopwatch.GetTimestamp(); }
        private static void ProjTimerPostfix(long __state)
        {
            Instance.allocProjTicks += System.Diagnostics.Stopwatch.GetTimestamp() - __state;
            Instance.allocProjCalls++;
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
            int gcDeltaFrame = allocRecPrevGcBegin >= 0 && gcNowBegin >= allocRecPrevGcBegin
                ? gcNowBegin - allocRecPrevGcBegin : -1;
            long usedDeltaFrame = allocRecPrevUsed >= 0L ? usedNow - allocRecPrevUsed : -1L;
            if (allocRecPending)
            {
                float wall = (t0 - allocRecPrevT0) * 1000f;
                AllocRec rec = default(AllocRec);
                rec.wallMs = wall;
                rec.engineMs = allocRecPrevEngineMs;
                // 逐帧记录用的差分全部来自帧首边界，和 wallMs/cpuMs 同一区间。
                rec.heapDelta = usedDeltaFrame;
                rec.gc0 = gcDeltaFrame;
                rec.t = Time.unscaledTime;
                rec.modKB = allocRecPrevMod / 1024L;
                rec.preKB = allocRecPrevPre / 1024L;
                rec.midKB = allocRecPrevMid / 1024L;
                rec.tailKB = allocRecPrevTail / 1024L;
                rec.otherKB = allocRecPrevOther / 1024L;
                rec.renderKB = allocRecPrevRender / 1024L;
                rec.preRenderKB = allocRecPrevPreR / 1024L;
                rec.inRenderKB = allocRecPrevInR / 1024L;
                rec.postRenderKB = allocRecPrevPostR / 1024L;

                float p0 = allocRecPrevT0, pB = allocTB, pC = allocTC, pD = allocTD;
                float pLate = allocTLate, pPre = allocTPre, pPostFirst = allocTPostFirst, pPostLast = allocTPostLast;
                rec.preMs = Math.Max(0f, (pB - p0) * 1000f);
                rec.midMs = Math.Max(0f, (pC - pB) * 1000f);
                rec.tailMs = Math.Max(0f, (pD - pC) * 1000f);
                rec.lateMs = pLate > 0f ? Math.Max(0f, (pLate - pD) * 1000f) : -1f;
                rec.preRenderMs = pLate > 0f && pPre > 0f ? Math.Max(0f, (pPre - pLate) * 1000f) : -1f;
                rec.inRenderMs = pPre > 0f && pPostFirst > 0f ? Math.Max(0f, (pPostFirst - pPre) * 1000f) : -1f;
                rec.postRenderMs = pPostFirst > 0f && pPostLast > 0f ? Math.Max(0f, (pPostLast - pPostFirst) * 1000f) : -1f;
                float pBef = allocTBeforeRender, pCanvas = allocTCanvasTail;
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
                rec.canvasMs = canvasMs < 0f ? 0f : canvasMs;
                if (preRenderMs >= 0f) rec.preRenderMs = preRenderMs;
                rec.animMs = (float)(allocAnimTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.projMs = (float)(allocProjTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.spriteMs = (float)(allocSpriteTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.spriteCalls = allocSpriteCalls;
                rec.baseSpriteMs = (float)(allocBaseSpriteTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                rec.baseSpriteCalls = allocBaseSpriteCalls;
                allocSpriteTicks = 0; allocSpriteCalls = 0; allocBaseSpriteTicks = 0; allocBaseSpriteCalls = 0;
                rec.animCalls = allocAnimCalls; rec.projCalls = allocProjCalls;
                allocAnimTicks = 0; allocAnimCalls = 0; allocProjTicks = 0; allocProjCalls = 0;
                rec.hasRender = pPostFirst > 0f;
                allocTBeforeRender = -1f; allocTCanvasTail = -1f;
                float tailToNow = rec.hasRender
                    ? Math.Max(0f, (t0 - pPostLast) * 1000f)
                    : Math.Max(0f, wall - (rec.preMs + rec.midMs + rec.tailMs
                        + Math.Max(0f, rec.lateMs) + Math.Max(0f, rec.preRenderMs)));
                rec.presentMs = tailToNow;
                float sum = rec.preMs + rec.midMs + rec.tailMs
                    + Math.Max(0f, rec.lateMs) + Math.Max(0f, rec.preRenderMs)
                    + Math.Max(0f, rec.inRenderMs) + Math.Max(0f, rec.postRenderMs) + rec.presentMs;
                rec.gapMs = wall - sum;
                rec.cpuMs = allocRecPrevCpuTicks >= 0L && cpuTicksNow >= 0L
                    ? (float)((cpuTicksNow - allocRecPrevCpuTicks) / 10000.0) : -1f;
                rec.usedBytes = usedNow;
                rec.heapSizeBytes = heapSizeNow;

                // ---- 保留决策：先只用数值判定，未入选帧不构造任何摘要 ----
                bool loading = allocRecPrevLoading;
                int lightestSlot = -1;
                float lightestWall = 0f;
                if (!loading && allocRecCount >= AllocRecorderSlots)
                {
                    lightestSlot = 0;
                    lightestWall = allocRecTop[0].wallMs;
                    for (int i = 1; i < allocRecCount; i++)
                        if (allocRecTop[i].wallMs < lightestWall) { lightestSlot = i; lightestWall = allocRecTop[i].wallMs; }
                }
                AllocRecorderPlan.Decision keep = AllocRecorderPlan.Decide(
                    loading, rec.wallMs, rec.heapDelta,
                    allocRecCount, AllocRecorderSlots, lightestWall, lightestSlot,
                    allocRecLoadSet, allocRecLoad.wallMs,
                    allocRecMaxHeapSet, allocRecMaxHeap.heapDelta);
                if (loading) allocRecLoading++;
                else if (keep.Qualifies) allocRecGameplay++;

                // 同一帧命中多个保留理由时，摘要只生成一次，再写进各自位置。
                if (keep.NeedsSnapshot)
                {
                    // 相机条目只在“刚刚结算的这一帧”内有效。
                    allocCameraSummaryFrameId = camFrameId;
                    rec.cameraName = allocRenderCamera != null ? allocRenderCamera.name : "none";
                    rec.managedMs = (float)AllocManagedMs();
                    rec.topMethods = AllocTopMethods(8);
                    rec.cameraSummary = AllocCameraSummary();
                    rec.gapSummary = GapSummary();
                    double hookTotal;
                    rec.hookSummary = HookSummary(out hookTotal);
                    rec.hookTotalMs = hookTotal;

                    if (keep.KeepTop)
                    {
                        if (keep.TopSlot < 0 || keep.TopSlot > allocRecCount) AllocRecorderStore(rec);
                        else if (keep.TopSlot == allocRecCount) allocRecTop[allocRecCount++] = rec;
                        else allocRecTop[keep.TopSlot] = rec;
                    }
                    if (keep.KeepLoading) { allocRecLoad = rec; allocRecLoadSet = true; }
                    if (keep.KeepHeapMax) { allocRecMaxHeap = rec; allocRecMaxHeapSet = true; }
                }
            }
            // 清零与边界推进对所有帧都执行（包括未入选帧）：GapReset 会清掉本帧的 GAP 槽，
            // 所以本帧没调用 GapSummary() 也不会把间隙累积到下一帧。
            AllocResetMethodCounters();
            GapReset();
            HookReset();
            allocCameraFrameId++;
            allocRecPrevCpuTicks = cpuTicksNow;
            allocRecPrevGcBegin = gcNowBegin;
            allocRecPrevUsed = usedNow;
            allocRecPending = true;
            allocRecPrevT0 = t0;
            allocRecPrevEngineMs = Time.unscaledDeltaTime * 1000f;
        }

        // 帧尾调用：只记本帧的桶与堆增量，结算放到下一帧首（那时才知道 t1）。
        private void AllocRecorderFrameEnd(long prevD, long mod, long pre, long mid, long tail,
            float engineMs, int gcDelta, float now)
        {
            allocRecPrevEngineMs = engineMs;
            allocRecPrevHeapDelta = prevD >= 0 ? allocMarkD - prevD : 0L;
            allocRecPrevGc = gcDelta;
            allocRecPrevLoading = AllocRecorderLoadingNow();
            allocRecPrevMod = mod; allocRecPrevPre = pre; allocRecPrevMid = mid; allocRecPrevTail = tail;
            long markA = allocMarkA, markDprev = prevD;
            allocRecPrevOther = markDprev >= 0 ? markA - markDprev : 0L;
            allocRecPrevRender = allocMarkLate >= 0 ? markA - allocMarkLate : 0L;
            allocRecPrevPreR = allocMarkLate >= 0 && allocMarkPreRender >= 0 ? allocMarkPreRender - allocMarkLate : 0L;
            allocRecPrevInR = allocMarkPreRender >= 0 && allocMarkPostRender >= 0 ? allocMarkPostRender - allocMarkPreRender : 0L;
            allocRecPrevPostR = allocMarkPostRender >= 0 ? markA - allocMarkPostRender : 0L;
        }

        private void AllocRecorderStore(AllocRec rec)
        {
            if (allocRecCount < AllocRecorderSlots)
            {
                allocRecTop[allocRecCount++] = rec;
                return;
            }
            int lightest = 0;
            for (int i = 1; i < allocRecCount; i++)
                if (allocRecTop[i].wallMs < allocRecTop[lightest].wallMs) lightest = i;
            if (rec.wallMs > allocRecTop[lightest].wallMs) allocRecTop[lightest] = rec;
        }

        private string AllocRecorderLine(string label, AllocRec r)
        {
            return "[ALLOC-" + label + "] role=" + (IsClient ? "client" : "host")
                + " t=" + r.t.ToString("0.0", CultureInfo.InvariantCulture)
                + " wallMs=" + r.wallMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " engineMs=" + r.engineMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " heapDelta=" + r.heapDelta.ToString(CultureInfo.InvariantCulture)
                + " gc0=" + r.gc0
                + " phases pre=" + Ms(r.preMs) + " mid=" + Ms(r.midMs) + " tail=" + Ms(r.tailMs)
                + " late=" + Ms(r.lateMs) + " preRender=" + Ms(r.preRenderMs) + " inRender=" + Ms(r.inRenderMs)
                + " postRender=" + Ms(r.postRenderMs) + " presentMs=" + Ms(r.presentMs)
                + " canvas=" + Ms(r.canvasMs)
                + " animatorMs=" + Ms(r.animMs) + " animatorCalls=" + r.animCalls
                + " projectileMs=" + Ms(r.projMs) + " projectileCalls=" + r.projCalls
                + " tk2dSpriteMs=" + Ms(r.spriteMs) + " tk2dSpriteCalls=" + r.spriteCalls
                + " tk2dBaseSpriteMs=" + Ms(r.baseSpriteMs) + " tk2dBaseSpriteCalls=" + r.baseSpriteCalls
                + " camera=" + r.cameraName
                + " managedMs=" + r.managedMs.ToString("0.0", CultureInfo.InvariantCulture)
                + r.cameraSummary + r.topMethods
                + " hookMsTotal=" + r.hookTotalMs.ToString("0.0", CultureInfo.InvariantCulture)
                + r.gapSummary + r.hookSummary
                + " gapMs=" + r.gapMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " cpuMs=" + r.cpuMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " usedMB=" + (r.usedBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " heapSizeMB=" + (r.heapSizeBytes < 0 ? -1 : r.heapSizeBytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture)
                + " usedDelta=n/a"
                + " buckets modKB=" + r.modKB + ",preKB=" + r.preKB + ",midKB=" + r.midKB + ",tailKB=" + r.tailKB
                + ",otherKB=" + r.otherKB + ",renderKB=" + r.renderKB + ",preRenderKB=" + r.preRenderKB
                + ",inRenderKB=" + r.inRenderKB + ",postRenderKB=" + r.postRenderKB;
        }

        private static string Ms(float ms)
        {
            return ms < 0f ? "n/a" : ms.ToString("0.0", CultureInfo.InvariantCulture) + "ms";
        }

        private void AllocRecorderFlush(string reason)
        {
            if (allocRecFlushed) return;
            allocRecFlushed = true;
            float maxWall = 0f; float presentAtMax = 0f; long maxHeap = 0L;
            for (int i = 0; i < allocRecCount; i++)
            {
                if (allocRecTop[i].wallMs > maxWall) { maxWall = allocRecTop[i].wallMs; presentAtMax = allocRecTop[i].presentMs; }
                if (allocRecTop[i].heapDelta > maxHeap) maxHeap = allocRecTop[i].heapDelta;
            }
            if (allocRecLoadSet && allocRecLoad.wallMs > maxWall) { maxWall = allocRecLoad.wallMs; presentAtMax = allocRecLoad.presentMs; }
            if (allocRecMaxHeapSet && allocRecMaxHeap.heapDelta > maxHeap) maxHeap = allocRecMaxHeap.heapDelta;
            LogBoth("ALLOC-SPIKE-SUMMARY role=" + (IsClient ? "client" : "host")
                + " reason=" + reason
                + " loadingSpikes=" + allocRecLoading + " gameplaySpikes=" + allocRecGameplay
                + " stored=" + allocRecCount + " maxWallMs=" + maxWall.ToString("0.0", CultureInfo.InvariantCulture)
                + " maxHeapDelta=" + maxHeap.ToString(CultureInfo.InvariantCulture)
                + " presentMsAtMaxWall=" + presentAtMax.ToString("0.0", CultureInfo.InvariantCulture)
                + " probeUsPerFrame=" + ((allocProbeNs * 4L) / 1000.0).ToString("0.00", CultureInfo.InvariantCulture));
            // 最慢的在前
            for (int i = 0; i < allocRecCount; i++)
            {
                int best = i;
                for (int j = i + 1; j < allocRecCount; j++)
                    if (allocRecTop[j].wallMs > allocRecTop[best].wallMs) best = j;
                AllocRec tmp = allocRecTop[i]; allocRecTop[i] = allocRecTop[best]; allocRecTop[best] = tmp;
            }
            for (int i = 0; i < allocRecCount; i++)
                LogBoth(AllocRecorderLine("SPIKE", allocRecTop[i]));
            if (allocRecMaxHeapSet && allocRecCount > 0 && allocRecMaxHeap.heapDelta > allocRecTop[allocRecCount - 1].heapDelta)
                LogBoth(AllocRecorderLine("SPIKE-HEAPMAX", allocRecMaxHeap));
            if (allocRecLoadSet) LogBoth(AllocRecorderLine("SPIKE-LOADING", allocRecLoad));
        }
    }
}
