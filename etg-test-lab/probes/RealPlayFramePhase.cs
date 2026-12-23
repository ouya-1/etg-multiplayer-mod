// tests/RealPlayFramePhase.cs
// #302 in-mod 仪表化短窗：长帧主线程阶段归因（tests-only，Unity-free）。
//
// 默认关闭：ETGM_PHASE_TRACE 不是 "1" 时 Install 首行返回，On=false；探针侧只有 3 个
// 静态 bool 判断（Install/MarkLateStart/MarkLateEnd），不装 Harmony、不建文件、不读
// GC.CollectionCount。开启后只做轻量 marks（每帧约 7 个 Stopwatch.GetTimestamp）。
//
// 行模型（与 frame-times.tsv 同口径：本帧 LateUpdate 入口与上一帧 LateUpdate 入口之间）：
//   区间 [lateStart(N-1), lateStart(N)) 归到 frame N：
//   lateTail(N-1) + preRender(N-1) + renderCpu(N-1) + postRenderGap(N-1)
//   + update(N) + otherUpdate(N) + unaccounted = totalMs
//   frameGapWaitMs 固定 -1（不可分离，status 记 UNCOVERED(frame-gap-not-separable)）；
//   postRenderGapMs 是唯一真实“渲染后→本帧 Update 前”桶（present/GPU 等待候选）。
// 缺 mark 一律写 -1；unaccounted 如实 = total − Σ(已知非重叠阶段)，不用 otherUpdate 填平。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using HarmonyLib;

public static class RealPlayFramePhase
{
    internal const string HarmonyId = "com.local.etg.realplay.phase";
    internal const string TsvHeader = "frame\trealSeconds\ttotalMs\tupdateMs\tmodHookMs\tmodOverlapMs\totherUpdateMs\tprobeLateMs\tpreRenderMs\trenderCpuMs\tframeGapWaitMs\tpostRenderGapMs\tunaccountedMs\tphasesSumMs\tgc0Delta\tgcInPhase\tgc1Delta\theapBytes\tdeltaTimeMs\tloading\tlongFrame\tmaxPhase\tclassify\trenderPresentMs\tframeEndGapMs\tcpuUserMs\tcpuKernelMs\twallMinusCpuMs\tpageFaults\tmainCpuUserMs\tmainCpuKernelMs\tenemyProjectiles\tplayerProjectiles\totherProjectiles\tmodAllocKb\tioReadKb\tioWriteKb\tworkingSetMb\tnearestEnemyProjDistPx\tenemyProjWithin64px\tscenarioActive\tscenarioTick\tarmId\thitDamageCalls\thitEnemyDieInAir\thitEnemyDieInAirNear64\thitPostEvents";
    // #308/#307：42 → 47，尾部追加 armId + 三类命中计数；既有列名与顺序不变。
    internal const int ColumnCount = 47;
    internal const double LongFrameMs = 100.0;

    private static bool installed;
    private static bool on;
    private static bool closed;
    private static bool faulted;
    private static string outputDirectory;
    private static string roleName = "-";
    private static string statusPath;
    private static Action<string> logSink;
    private static StreamWriter writer;
    private static Harmony harmony;
    private static readonly List<string> uncovered = new List<string>();
    private static readonly StringBuilder row = new StringBuilder(512);
    private static readonly StringBuilder status = new StringBuilder(4096);

    // 行/环境状态。
    private static int rows;
    private static int dropped;
    private static int firstFrame = -1;
    private static int lastFrame = -1;
    private static int framesSeen;
    private static int negativeUnaccounted;
    private static int strideSkipped;
    private static long stride = 1;
    private static long rowLimit = 200000;
    private static double flushSeconds = 2.0;
    private static double lastFlushSeconds = -1.0;
    private static int patchesInstalled;
    private static int patchFailures;
    private static double nsPerMark;
    private static double cpuSampleNs;
    private static double pageSampleNs;
    private static double mainSampleNs;
    private static double estimatedAddUsPerFrame;
    private static long markCalls;
    private static long gcReads;

    // 目标解析。
    private static MethodInfo updateTarget;
    private static MethodInfo pluginUpdateTarget;
    private static MethodInfo fixedTarget;
    private static string updateTargetText = "unresolved";
    private static string pluginTargetText = "unresolved";
    private static string fixedTargetText = "unresolved";

    // 上一帧 marks（ticks；-1 缺失）。
    private static long prevLateStart = -1;
    private static long prevLateEnd = -1;
    private static long prevPreRender = -1;
    private static long prevPostRender = -1;
    private static int prevGc0Late = -1;
    private static int prevGc1Late = -1;

    // 本帧 marks。
    private static long lateStart = -1;
    private static long lateEnd = -1;
    private static long updateStart = -1;
    private static long updateEnd = -1;
    private static long modStart = -1;
    private static long modEnd = -1;
    // mod 分配归因：产品 mod Update 前后各取一次 GC.GetTotalMemory(false)，差值/1024（可负，保留符号）。
    private static long modAllocStartBytes = -1L;
    private static long modAllocEndBytes = -1L;
    private static bool modAllocStartValid;
    private static bool modAllocEndValid;
    // IO/内存证据（B 群页错误风暴）：GetProcessIoCounters 差分 + 缓存 Process.WorkingSet64。
    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public long ReadOperationCount;
        public long WriteOperationCount;
        public long OtherOperationCount;
        public long ReadTransferCount;
        public long WriteTransferCount;
        public long OtherTransferCount;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
    private static long ioReadPrev = -1L;
    private static long ioWritePrev = -1L;
    private static bool ioPrevValid;
    private static bool ioForceUnavailable;
    private static bool testIoSampleValid;
    private static long testIoRead;
    private static long testIoWrite;
    private static bool workingSetForceUnavailable;
    private static bool testWorkingSetValid;
    private static long testWorkingSetBytes;

    private static bool TrySampleIo(out long readBytes, out long writeBytes)
    {
        readBytes = 0L;
        writeBytes = 0L;
        if (ioForceUnavailable) return false;
        if (testIoSampleValid)
        {
            readBytes = testIoRead;
            writeBytes = testIoWrite;
            return true;
        }
        try
        {
            if (processHandle == IntPtr.Zero) processHandle = GetCurrentProcess();
            IoCounters counters;
            if (!GetProcessIoCounters(processHandle, out counters))
            {
                cpuSampleError = Marshal.GetLastWin32Error();
                return false;
            }
            readBytes = counters.ReadTransferCount;
            writeBytes = counters.WriteTransferCount;
            return true;
        }
        catch (Exception e)
        {
            cpuSampleError = Marshal.GetHRForException(e);
            return false;
        }
    }

    private static long preRender = -1;
    private static long postRender = -1;
    private static long beforeRender = -1;
    private static long frameEnd = -1;
    // CPU 时间仪表（GetProcessTimes）：对比墙钟，区分外部 Stall 与引擎 CPU 工作。
    private static long cpuUserPrev = -1;
    private static long cpuKernelPrev = -1;
    private static bool cpuPrevValid;
    private static bool cpuForceUnavailable;
    private static bool testCpuSampleValid;
    private static long testCpuUser;
    private static long testCpuKernel;
    // FILETIME 是 8 字节（两个 DWORD）；直接按 long out 接收，与 Windows 布局一致。
    // 句柄必须用 pseudo-handle GetCurrentProcess()（Mono 下 Process.Handle 不可靠/可能被关闭）。
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCounters
    {
        public uint Cb;
        public uint PageFaultCount;
        public UIntPtr PeakWorkingSetSize;
        public UIntPtr WorkingSetSize;
        public UIntPtr QuotaPeakPagedPoolUsage;
        public UIntPtr QuotaPagedPoolUsage;
        public UIntPtr QuotaPeakNonPagedPoolUsage;
        public UIntPtr QuotaNonPagedPoolUsage;
        public UIntPtr PagefileUsage;
        public UIntPtr PeakPagefileUsage;
    }
    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, out ProcessMemoryCounters counters, uint size);
    private static IntPtr processHandle;
    private static int cpuSampleError;
    private static uint pageFaultPrev;
    private static bool pageFaultPrevValid;
    private static bool pageFaultForceUnavailable;
    private static bool testPageSampleValid;
    private static long testPageSample;
    // 主线程 CPU（GetCurrentThread + GetThreadTimes）：区分主线程计算 vs 后台线程(GC/加载/音频)。
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();
    private static long mainCpuUserPrev = -1L;
    private static long mainCpuKernelPrev = -1L;
    private static bool mainCpuPrevValid;
    private static bool mainCpuForceUnavailable;
    private static bool testMainCpuSampleValid;
    private static long testMainCpuUser;
    private static long testMainCpuKernel;
    // 每帧弹丸数（探针只读遍历 StaticReferenceManager.AllProjectiles；-1=失败/不可用）。
    private static int pendingEnemyProjectiles = -1;
    private static int pendingPlayerProjectiles = -1;
    private static int pendingOtherProjectiles = -1;
    private static bool pendingProjectileValid;
    // 弹幕接近度：由探针同一次遍历给出（px 距离与 64px 内计数）；无弹丸时 nearest=-1 且 valid（哨兵）。
    private static float pendingNearestDistPx = -1f;
    private static int pendingWithin64 = -1;
    private static bool pendingProximityValid;
    // 定向逼近场景（ETGM_PROJECTILE_APPROACH）：active 0/1、tick=最近一次成功生成波次（0=尚未生成）。
    private static int pendingScenarioActive = -1;
    private static int pendingScenarioTick = -1;
    private static bool pendingScenarioValid;
    // #308/#307：本帧产品实际 arm（armId）与三类命中计数（探针 Harmony 前缀，默认关）。
    // 0 是有效值（空对照 arm0 / 本帧无命中事件）；缺失/不可读才写 -1 并记 UNCOVERED。
    private static int pendingArmId = -1;
    private static bool pendingArmValid;
    private static int pendingHitDamageCalls = -1;
    private static int pendingHitDieInAir = -1;
    private static int pendingHitDieInAirNear64 = -1;
    private static int pendingHitPostEvents = -1;
    private static bool pendingHitValid;
    // status 证据：最后一行的 arm/命中读数（-1 = 该行不可观测）。
    private static int lastRowArmId = -1;
    private static int lastRowHitDamageCalls = -1;
    private static int lastRowHitDieInAir = -1;
    private static int lastRowHitDieInAirNear64 = -1;
    private static int lastRowHitPostEvents = -1;

    internal static void MarkScenarioFrame(int active, int tick)
    {
        if (!on) return;
        if (active < 0 || tick < 0)
        {
            pendingScenarioActive = -1;
            pendingScenarioTick = -1;
            pendingScenarioValid = false;
            return;
        }
        pendingScenarioActive = active;
        pendingScenarioTick = tick;
        pendingScenarioValid = true;
    }

    // #308 armId：产品 EtgMultiplayer.PerfArms.Current 的当前值（探针经反射读出后传入）。
    // 负值 = 解析失败/产品未提供；该行 armId 写 -1 并记 UNCOVERED(arm-id-not-observable)。
    internal static void MarkArm(int armId)
    {
        if (!on) return;
        if (armId < 0)
        {
            pendingArmId = -1;
            pendingArmValid = false;
            return;
        }
        pendingArmId = armId;
        pendingArmValid = true;
    }

    // #307 命中计数：RealPlayHitTrace.TakeFrame 的逐帧值（命中结算 / 敌弹空中消失 /
    // 近距消失 / Wwise PostEvent）。任一 -1 ⇒ 四列同时 -1 + UNCOVERED(hit-trace-not-observable)，
    // 不用部分值冒充完整观测。
    internal static void MarkHitTrace(int damageCalls, int dieInAir, int dieInAirNear64, int postEvents)
    {
        if (!on) return;
        if (damageCalls < 0 || dieInAir < 0 || dieInAirNear64 < 0 || postEvents < 0)
        {
            pendingHitDamageCalls = -1;
            pendingHitDieInAir = -1;
            pendingHitDieInAirNear64 = -1;
            pendingHitPostEvents = -1;
            pendingHitValid = false;
            return;
        }
        pendingHitDamageCalls = damageCalls;
        pendingHitDieInAir = dieInAir;
        pendingHitDieInAirNear64 = dieInAirNear64;
        pendingHitPostEvents = postEvents;
        pendingHitValid = true;
    }

    internal static void MarkProjectileProximity(float nearestPx, int within64, bool hasTarget)
    {
        if (!on) return;
        if (!hasTarget)
        {
            pendingNearestDistPx = -1f;
            pendingWithin64 = 0;
            pendingProximityValid = true;
            return;
        }
        if (nearestPx < 0f || within64 < 0)
        {
            pendingNearestDistPx = -1f;
            pendingWithin64 = -1;
            pendingProximityValid = false;
            return;
        }
        pendingNearestDistPx = nearestPx;
        pendingWithin64 = within64;
        pendingProximityValid = true;
    }

    internal static void MarkProjectileCounts(int enemy, int player, int other)
    {
        if (!on) return;
        if (enemy < 0 || player < 0 || other < 0)
        {
            pendingEnemyProjectiles = -1;
            pendingPlayerProjectiles = -1;
            pendingOtherProjectiles = -1;
            pendingProjectileValid = false;
            return;
        }
        pendingEnemyProjectiles = enemy;
        pendingPlayerProjectiles = player;
        pendingOtherProjectiles = other;
        pendingProjectileValid = true;
    }

    private static bool TrySampleMainCpu(out long user, out long kernel)
    {
        user = 0L;
        kernel = 0L;
        if (mainCpuForceUnavailable) return false;
        if (testMainCpuSampleValid)
        {
            user = testMainCpuUser;
            kernel = testMainCpuKernel;
            return true;
        }
        try
        {
            IntPtr thread = GetCurrentThread();
            long ignoredCreation, ignoredExit;
            if (!GetThreadTimes(thread, out ignoredCreation, out ignoredExit, out kernel, out user))
            {
                cpuSampleError = Marshal.GetLastWin32Error();
                return false;
            }
            return true;
        }
        catch (Exception e)
        {
            cpuSampleError = Marshal.GetHRForException(e);
            return false;
        }
    }

    // 同一次 psapi 调用同时给出 PageFaultCount 与 WorkingSetSize（Mono 下 Process.WorkingSet64 返回 0，不可用）。
    private static bool TrySamplePageFaults(out uint pageFaults, out long workingSetBytes, out bool workingSetValid)
    {
        pageFaults = 0u;
        workingSetBytes = 0L;
        workingSetValid = false;
        if (pageFaultForceUnavailable) return false;
        if (testPageSampleValid || testWorkingSetValid)
        {
            pageFaults = testPageSampleValid ? (uint)testPageSample : 0u;
            if (!workingSetForceUnavailable && testWorkingSetValid)
            {
                workingSetBytes = testWorkingSetBytes;
                workingSetValid = true;
            }
            return true;
        }
        try
        {
            if (processHandle == IntPtr.Zero) processHandle = GetCurrentProcess();
            ProcessMemoryCounters counters;
            counters.Cb = (uint)Marshal.SizeOf(typeof(ProcessMemoryCounters));
            if (!GetProcessMemoryInfo(processHandle, out counters, counters.Cb))
            {
                cpuSampleError = Marshal.GetLastWin32Error();
                return false;
            }
            pageFaults = counters.PageFaultCount;
            if (!workingSetForceUnavailable)
            {
                workingSetBytes = (long)counters.WorkingSetSize.ToUInt64();
                workingSetValid = workingSetBytes > 0L;
            }
            return true;
        }
        catch (Exception e)
        {
            cpuSampleError = Marshal.GetHRForException(e);
            return false;
        }
    }

    private static bool TrySampleCpu(out long user, out long kernel)
    {
        user = 0L;
        kernel = 0L;
        if (cpuForceUnavailable) return false;
        if (testCpuSampleValid)
        {
            user = testCpuUser;
            kernel = testCpuKernel;
            return true;
        }
        try
        {
            if (processHandle == IntPtr.Zero) processHandle = GetCurrentProcess();
            long ignoredCreation, ignoredExit;
            if (!GetProcessTimes(processHandle, out ignoredCreation, out ignoredExit, out kernel, out user))
            {
                cpuSampleError = Marshal.GetLastWin32Error();
                return false;
            }
            return true;
        }
        catch (Exception e)
        {
            cpuSampleError = Marshal.GetHRForException(e);
            return false;
        }
    }
    private static int gcUpdateStart = -1;
    private static int gcUpdateEnd = -1;
    private static int gcLateStart = -1;
    private static int gcLateEnd = -1;
    private static int gcPreRender = -1;
    private static int gcPostRender = -1;
    private static int gc1Late = -1;
    private static int curFrame;
    private static double curSeconds;
    private static double curDeltaTimeMs;
    private static bool curLoading;
    private static long curHeapBytes;

    // 测试注入（仅 tests/PhaseTraceTests.cs 使用；产品运行路径不读写）。
    internal static bool TestMode;
    internal static long TestGcReads { get { return gcReads; } }
    internal static long TestMarkCalls { get { return markCalls; } }
    internal static int TestRows { get { return rows; } }
    internal static int TestDropped { get { return dropped; } }
    internal static bool TestOn { get { return on; } }
    internal static string TestLastRow;
    internal static int TestPatchesInstalled { get { return patchesInstalled; } }
    internal static List<string> TestUncovered { get { return uncovered; } }

    public static bool Installed { get { return installed; } }
    public static bool On { get { return on; } }

    // ---------------------------------------------------------------- install / close

    public static void Install(Type pluginType, Type gameManagerType, string directory, string role, Action<string> log)
    {
        if (Environment.GetEnvironmentVariable("ETGM_PHASE_TRACE") != "1") return;
        if (installed || closed) return;
        roleName = role == null ? "-" : role;
        outputDirectory = directory;
        logSink = log;
        stride = ReadLongEnv("ETGM_PHASE_STRIDE", 1L, 1L, 10L);
        rowLimit = ReadLongEnv("ETGM_PHASE_ROW_LIMIT", 200000L, 1L, 2000000L);
        flushSeconds = ReadLongEnv("ETGM_PHASE_FLUSH_SECONDS", 2L, 1L, 60L);
        try
        {
            statusPath = Path.Combine(directory, "phase-trace-status.json");
            writer = new StreamWriter(Path.Combine(directory, "phase-trace.tsv"), false, new UTF8Encoding(false));
            writer.WriteLine(TsvHeader);
            writer.Flush();
        }
        catch (Exception e)
        {
            faulted = true;
            Log("PERF-PHASE install-failure " + e.GetType().Name + ": " + e.Message);
            TryCloseWriter();
            return;
        }
        try
        {
            harmony = new Harmony(HarmonyId);
            ResolveTargets(pluginType, gameManagerType);
            PatchTarget(ref updateTarget, "InvariantUpdate", "PhaseUpdateStart", "PhaseUpdateEnd");
            PatchTarget(ref pluginUpdateTarget, "Update", "PhaseModStart", "PhaseModEnd");
        }
        catch (Exception e)
        {
            patchFailures++;
            Log("PERF-PHASE patch-failure " + e.GetType().Name + ": " + e.Message);
        }
        if (updateTarget == null) AddUncovered("UNCOVERED(invariant-update-boundary)");
        // fixed-step remains unresolved in the row model (kept as an explicit gap); the resolution
        // text below proves whether the boundary exists, without fabricating a phase duration.
        AddUncovered("UNCOVERED(fixed-step-boundary)");
        AddUncovered("UNCOVERED(frame-gap-not-separable)");
        nsPerMark = MeasureMarkCost();
        try { processHandle = GetCurrentProcess(); } catch (Exception) { processHandle = IntPtr.Zero; }
        cpuSampleNs = MeasureCpuSampleCost();
        pageSampleNs = MeasurePageSampleCost();
        mainSampleNs = MeasureMainSampleCost();
        estimatedAddUsPerFrame = (9.0 * nsPerMark + 1500.0) / 1000.0;
        installed = true;
        on = true;
        WriteStatus("installed");
        Log("PERF-PHASE installed role=" + roleName + " stride=" + stride.ToString(CultureInfo.InvariantCulture)
            + " patches=" + patchesInstalled.ToString(CultureInfo.InvariantCulture)
            + " targetUpdate=" + updateTargetText + " targetMod=" + pluginTargetText
            + " estAddUsPerFrame=" + estimatedAddUsPerFrame.ToString("F2", CultureInfo.InvariantCulture));
    }

    // Target resolution is a fallback chain, not a single name: games/versions rename the frame
    // entry point (InvariantUpdate -> Update -> DoUpdate/Tick), so a miss must not silently turn
    // the update phase into unaccounted time. Fail-closed: when nothing matches, the text is
    // missing:<list> and Install records UNCOVERED(invariant-update-boundary).
    private static readonly string[] UpdateCandidateNames = { "InvariantUpdate", "Update", "DoUpdate", "Tick" };

    private static void ResolveTargets(Type pluginType, Type gameManagerType)
    {
        updateTarget = FindUpdateBoundary(gameManagerType, out updateTargetText);
        fixedTarget = FindFixedBoundary(gameManagerType, out fixedTargetText);
        if (pluginType != null) pluginUpdateTarget = FindExactOrScan(pluginType, "Update", out pluginTargetText);
    }

    private static MethodInfo FindUpdateBoundary(Type type, out string text)
    {
        if (type == null) { text = "missing:type-null"; return null; }
        for (int i = 0; i < UpdateCandidateNames.Length; i++)
        {
            MethodInfo exact = FindExactNoArg(type, UpdateCandidateNames[i]);
            if (exact != null) { text = Describe(type, exact); return exact; }
        }
        MethodInfo[] methods = SafeMethods(type);
        for (int i = 0; i < UpdateCandidateNames.Length; i++)
        {
            MethodInfo byName = FindByName(methods, UpdateCandidateNames[i]);
            if (byName != null) { text = Describe(type, byName); return byName; }
        }
        // Last resort: frame-entry looking names (contains Update/Tick), excluding render/late/fixed.
        for (int i = 0; i < methods.Length; i++)
        {
            MethodInfo m = methods[i];
            if (m == null || m.IsAbstract || m.IsGenericMethodDefinition || m.ContainsGenericParameters) continue;
            if (!IsFrameEntryCandidate(m.Name)) continue;
            text = Describe(type, m);
            return m;
        }
        text = "missing:" + string.Join(",", UpdateCandidateNames);
        return null;
    }

    private static MethodInfo FindFixedBoundary(Type type, out string text)
    {
        if (type == null) { text = "missing:type-null"; return null; }
        MethodInfo exact = FindExactNoArg(type, "FixedUpdate");
        if (exact != null) { text = Describe(type, exact); return exact; }
        MethodInfo[] methods = SafeMethods(type);
        MethodInfo byName = FindByName(methods, "FixedUpdate");
        if (byName != null) { text = Describe(type, byName); return byName; }
        for (int i = 0; i < methods.Length; i++)
        {
            MethodInfo m = methods[i];
            if (m == null || m.IsAbstract || m.ContainsGenericParameters) continue;
            if (m.Name.IndexOf("FixedUpdate", StringComparison.OrdinalIgnoreCase) < 0) continue;
            text = Describe(type, m);
            return m;
        }
        text = "missing:FixedUpdate";
        return null;
    }

    private static MethodInfo FindExactOrScan(Type type, string name, out string text)
    {
        MethodInfo exact = FindExactNoArg(type, name);
        if (exact != null) { text = Describe(type, exact); return exact; }
        MethodInfo[] methods = SafeMethods(type);
        MethodInfo byName = FindByName(methods, name);
        if (byName != null) { text = Describe(type, byName); return byName; }
        text = "missing:" + name;
        return null;
    }

    private static MethodInfo FindExactNoArg(Type type, string name)
    {
        try
        {
            MethodInfo method = AccessTools.Method(type, name, Type.EmptyTypes);
            if (method == null || method.IsAbstract) return null;
            return method;
        }
        catch (Exception) { return null; }
    }

    private static MethodInfo[] SafeMethods(Type type)
    {
        try
        {
            return type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        }
        catch (Exception) { return new MethodInfo[0]; }
    }

    private static MethodInfo FindByName(MethodInfo[] methods, string name)
    {
        MethodInfo best = null;
        for (int i = 0; i < methods.Length; i++)
        {
            MethodInfo m = methods[i];
            if (m == null || m.IsAbstract || m.IsGenericMethodDefinition || m.ContainsGenericParameters) continue;
            if (!string.Equals(m.Name, name, StringComparison.Ordinal)) continue;
            if (best == null || m.GetParameters().Length < best.GetParameters().Length) best = m;
        }
        return best;
    }

    private static bool IsFrameEntryCandidate(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.IndexOf("LateUpdate", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        if (name.IndexOf("FixedUpdate", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        if (name.IndexOf("PreUpdate", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        if (name.IndexOf("PostUpdate", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        return name.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf("Tick", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string Describe(Type type, MethodInfo method)
    {
        StringBuilder text = new StringBuilder("found:");
        text.Append(type.Name).Append('.').Append(method.Name).Append('(');
        ParameterInfo[] parameters = method.GetParameters();
        for (int i = 0; i < parameters.Length; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(parameters[i].ParameterType.Name);
        }
        text.Append(')');
        return text.ToString();
    }

    private static void PatchTarget(ref MethodInfo target, string label, string prefixName, string postfixName)
    {
        if (target == null) return;
        try
        {
            MethodInfo prefix = typeof(RealPlayFramePhase).GetMethod(prefixName, BindingFlags.Static | BindingFlags.NonPublic);
            MethodInfo postfix = typeof(RealPlayFramePhase).GetMethod(postfixName, BindingFlags.Static | BindingFlags.NonPublic);
            harmony.Patch(target, prefix: new HarmonyMethod(prefix), postfix: new HarmonyMethod(postfix));
            patchesInstalled += 2;
        }
        catch (Exception e)
        {
            patchFailures++;
            Log("PERF-PHASE patch-failed " + label + " " + e.GetType().Name + ": " + e.Message);
        }
    }

    public static void Close(string reason)
    {
        if (!installed && !on) return;
        if (closed) return;
        closed = true;
        on = false;
        try { if (harmony != null) harmony.UnpatchSelf(); } catch (Exception) { }
        TryCloseWriter();
        WriteStatus(reason == null ? "probe-close" : reason);
        Log("PERF-PHASE closed reason=" + (reason ?? "probe-close") + " rows=" + rows.ToString(CultureInfo.InvariantCulture)
            + " dropped=" + dropped.ToString(CultureInfo.InvariantCulture)
            + " firstFrame=" + firstFrame.ToString(CultureInfo.InvariantCulture)
            + " lastFrame=" + lastFrame.ToString(CultureInfo.InvariantCulture)
            + " negativeUnaccounted=" + negativeUnaccounted.ToString(CultureInfo.InvariantCulture));
        installed = false;
    }

    private static void TryCloseWriter()
    {
        try { if (writer != null) { writer.Flush(); writer.Close(); writer = null; } } catch (Exception) { }
    }

    private static long ReadLongEnv(string name, long fallback, long min, long max)
    {
        try
        {
            string raw = Environment.GetEnvironmentVariable(name);
            long value;
            if (string.IsNullOrEmpty(raw) || !long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
                return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
        catch (Exception) { return fallback; }
    }

    private static double MeasureMarkCost()
    {
        try
        {
            const int iterations = 2000;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++)
            {
                long t = System.Diagnostics.Stopwatch.GetTimestamp();
                int g = GC.CollectionCount(0);
                if (t == 0L && g < 0) break;
            }
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            double ns = (1000.0 * (end - start) / System.Diagnostics.Stopwatch.Frequency) * 1000000.0 / iterations / 2.0;
            return ns > 0.0 ? ns : 0.0;
        }
        catch (Exception) { return 0.0; }
    }

    private static double MeasureMainSampleCost()
    {
        try
        {
            const int iterations = 2000;
            long user, kernel;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++) TrySampleMainCpu(out user, out kernel);
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            double ns = (1000.0 * (end - start) / System.Diagnostics.Stopwatch.Frequency) * 1000000.0 / iterations;
            return ns > 0.0 ? ns : 0.0;
        }
        catch (Exception) { return 0.0; }
    }

    private static double MeasurePageSampleCost()
    {
        try
        {
            const int iterations = 2000;
            uint faults;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            long wsBytes;
            bool wsValid;
            for (int i = 0; i < iterations; i++) TrySamplePageFaults(out faults, out wsBytes, out wsValid);
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            double ns = (1000.0 * (end - start) / System.Diagnostics.Stopwatch.Frequency) * 1000000.0 / iterations;
            return ns > 0.0 ? ns : 0.0;
        }
        catch (Exception) { return 0.0; }
    }

    private static double MeasureCpuSampleCost()
    {
        try
        {
            const int iterations = 2000;
            long user, kernel;
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int i = 0; i < iterations; i++) TrySampleCpu(out user, out kernel);
            long end = System.Diagnostics.Stopwatch.GetTimestamp();
            double ns = (1000.0 * (end - start) / System.Diagnostics.Stopwatch.Frequency) * 1000000.0 / iterations;
            return ns > 0.0 ? ns : 0.0;
        }
        catch (Exception) { return 0.0; }
    }

    // ---------------------------------------------------------------- marks

    private static long Now() { markCalls++; return System.Diagnostics.Stopwatch.GetTimestamp(); }
    private static int Gc() { gcReads++; return GC.CollectionCount(0); }

    private static void PhaseUpdateStart()
    {
        if (!on) return;
        updateStart = Now();
        gcUpdateStart = Gc();
    }

    private static void PhaseUpdateEnd()
    {
        if (!on) return;
        updateEnd = Now();
        gcUpdateEnd = Gc();
    }

    private static void PhaseModStart()
    {
        if (!on) return;
        modStart = Now();
        modAllocStartBytes = GC.GetTotalMemory(false);
        modAllocStartValid = true;
    }

    private static void PhaseModEnd()
    {
        if (!on) return;
        modEnd = Now();
        modAllocEndBytes = GC.GetTotalMemory(false);
        modAllocEndValid = true;
    }

    // 探针相机回调只对主相机调用（见 tests/RealPlayProbe.cs 接线）。
    public static void MarkPreRender()
    {
        if (!on) return;
        preRender = Now();
        gcPreRender = Gc();
    }

    public static void MarkPostRender()
    {
        if (!on) return;
        postRender = Now();
        gcPostRender = Gc();
    }

    // Unity Application.onBeforeRender：本帧渲染开始前（LateUpdate/相机回调之后）。
    public static void MarkBeforeRender()
    {
        if (!on) return;
        beforeRender = Now();
    }

    // 常驻协程 WaitForEndOfFrame 恢复点：渲染+Present 之后、下一帧 Update 之前。
    public static void MarkFrameEnd()
    {
        if (!on) return;
        frameEnd = Now();
    }

    // 探针 LateUpdate 入口：闭合上一帧区间并写行（tick 复用探针既有 Stopwatch 值）。
    public static void MarkLateStart(long tick, int frame, float seconds, float deltaTimeMs, bool loading, long heapBytes)
    {
        if (!on) return;
        markCalls++;
        curFrame = frame;
        curSeconds = seconds;
        curDeltaTimeMs = deltaTimeMs;
        curLoading = loading;
        curHeapBytes = heapBytes;
        long cpuUser, cpuKernel;
        bool cpuNow = TrySampleCpu(out cpuUser, out cpuKernel);
        uint pageNow;
        long workingSetNow;
        bool workingSetNowValid;
        bool pageNowValid = TrySamplePageFaults(out pageNow, out workingSetNow, out workingSetNowValid);
        long mainUser, mainKernel;
        bool mainNowValid = TrySampleMainCpu(out mainUser, out mainKernel);
        long ioReadNow, ioWriteNow;
        bool ioNowValid = TrySampleIo(out ioReadNow, out ioWriteNow);
        if (prevLateStart >= 0)
        {
            WriteRow(tick, cpuUser, cpuKernel, cpuNow, pageNow, pageNowValid, mainUser, mainKernel, mainNowValid,
                ioReadNow, ioWriteNow, ioNowValid, workingSetNow, workingSetNowValid);
            framesSeen++;
        }
        cpuPrevValid = cpuNow;
        cpuUserPrev = cpuUser;
        cpuKernelPrev = cpuKernel;
        pageFaultPrevValid = pageNowValid;
        pageFaultPrev = pageNow;
        mainCpuPrevValid = mainNowValid;
        mainCpuUserPrev = mainUser;
        mainCpuKernelPrev = mainKernel;
        ioPrevValid = ioNowValid;
        ioReadPrev = ioReadNow;
        ioWritePrev = ioWriteNow;
        prevLateStart = tick;
        // 本帧弹丸数在 MarkLateStart 之后由探针采样；每行消费一次后重置。
        pendingProjectileValid = false;
        pendingEnemyProjectiles = -1;
        pendingPlayerProjectiles = -1;
        pendingOtherProjectiles = -1;
        pendingNearestDistPx = -1f;
        pendingWithin64 = -1;
        pendingProximityValid = false;
        pendingScenarioActive = -1;
        pendingScenarioTick = -1;
        pendingScenarioValid = false;
        pendingArmId = -1;
        pendingArmValid = false;
        pendingHitDamageCalls = -1;
        pendingHitDieInAir = -1;
        pendingHitDieInAirNear64 = -1;
        pendingHitPostEvents = -1;
        pendingHitValid = false;
        modAllocStartValid = false;
        modAllocEndValid = false;
        // lateEnd/preRender/postRender 在 MarkLateStart 时仍是上一帧的值（MarkLateEnd 与相机回调之后
        // 才被本帧覆盖/清零），所以闭合行直接读它们；不再另存 prev* 快照（否则会把上一帧 lateEnd 丢成 -1）。
        prevGc0Late = gcLateStart;
        prevGc1Late = gc1Late;
        lateStart = tick;
        lateEnd = -1;
        preRender = -1;
        postRender = -1;
        beforeRender = -1;
        frameEnd = -1;
        updateStart = -1;
        updateEnd = -1;
        modStart = -1;
        modEnd = -1;
        gcUpdateStart = -1;
        gcUpdateEnd = -1;
        gcLateStart = -1;
        gcLateEnd = -1;
        gcPreRender = -1;
        gcPostRender = -1;
        gc1Late = -1;
    }

    // 探针 LateUpdate 返回前：记录本帧 late 结束（供下一行使用）。
    public static void MarkLateEnd(long tick)
    {
        if (!on) return;
        markCalls++;
        lateEnd = tick;
        gcLateEnd = Gc();
        gcLateStart = gcLateEnd;
        try { gc1Late = GC.CollectionCount(1); } catch (Exception) { gc1Late = -1; }
    }

    // ---------------------------------------------------------------- row

    private static double Ms(long ticks)
    {
        return 1000.0 * (double)ticks / System.Diagnostics.Stopwatch.Frequency;
    }

    private static double ValidMs(long later, long earlier)
    {
        if (later < 0 || earlier < 0 || later < earlier) return -1.0;
        return Ms(later - earlier);
    }

    private static string MsText(double value)
    {
        return value < 0.0 ? "-1" : value.ToString("F3", CultureInfo.InvariantCulture);
    }

    private static void WriteRow(long nowTick, long cpuUserNow, long cpuKernelNow, bool cpuNowValid, uint pageFaultNow, bool pageNowValid,
        long mainUserNow, long mainKernelNow, bool mainNowValid,
        long ioReadNow, long ioWriteNow, bool ioNowValid, long workingSetNow, bool workingSetNowValid)
    {
        double total = Ms(nowTick - prevLateStart);
        double lateTail = ValidMs(lateEnd, prevLateStart);
        double pre = ValidMs(preRender, lateEnd);
        double render = ValidMs(postRender, preRender);
        double renderGap = ValidMs(updateStart, postRender);
        double update = ValidMs(updateEnd, updateStart);
        double mod = ValidMs(modEnd, modStart);
        bool modInside = update >= 0.0 && modStart >= updateStart && modEnd <= updateEnd && modEnd >= modStart;
        double modOverlap = modInside ? mod : 0.0;
        double otherUpdate = ValidMs(nowTick, updateEnd);
        // MOMUS RULING-2 ②：computeMs = probeLate + preRender + renderCpu + update + otherUpdate；
        // unaccountedMs = totalMs - computeMs（postRenderGap 与残余都在其中，作为「等待」代理，
        // status 明写 proxy；frameGapWait 不再单列，也不二次扣除）。
        double compute = 0.0;
        if (lateTail >= 0.0) compute += lateTail;
        if (pre >= 0.0) compute += pre;
        if (render >= 0.0) compute += render;
        if (update >= 0.0) compute += update;
        if (otherUpdate >= 0.0) compute += otherUpdate;
        double unaccounted = total - compute;
        if (unaccounted < 0.0)
        {
            negativeUnaccounted++;
            unaccounted = 0.0;
        }
        bool renderSeen = pre >= 0.0 && render >= 0.0;
        if (!renderSeen) AddUncovered("UNCOVERED(render-cpu-not-separable)");
        // 帧尾直接测量：renderPresent = frameEnd-beforeRender（渲染+Present 等待）；
        // frameEndGap = 下一帧 updateStart-frameEnd（引擎帧间空档）。不参与 unaccounted/compute 口径。
        // frameEnd 与 beforeRender 必须构成同一帧的合法区间，两列共享该前置条件：任一缺失/乱序，
        // 两列同时 -1（不允许 renderPresent=-1 而 frameEndGap 仍有效或反之）。
        // 两列共享有效性：frameEnd/beforeRender 必须同帧有序，且 frameEnd <= nextUpdateStart；
        // 任一缺失/乱序/负值（含 frameEnd<beforeRender、frameEnd>updateStart）⇒ 两列同时 -1。
        double renderPresent = -1.0;
        double frameEndGap = -1.0;
        bool frameEndUsable = ValidMs(frameEnd, beforeRender) >= 0.0 && ValidMs(updateStart, frameEnd) >= 0.0;
        if (frameEndUsable)
        {
            renderPresent = Ms(frameEnd - beforeRender);
            frameEndGap = Ms(updateStart - frameEnd);
        }
        else AddUncovered("UNCOVERED(render-present-not-separable)");
        // 帧墙钟 vs 进程 CPU：cpua = cpu(N) - cpu(N-1)（100ns 单位 → ms）；wallMinusCpu 大即外部 Stall。
        double cpuUserMs = -1.0;
        double cpuKernelMs = -1.0;
        double wallMinusCpu = -1.0;
        bool cpuSeen = cpuNowValid && cpuPrevValid && cpuUserNow >= cpuUserPrev && cpuKernelNow >= cpuKernelPrev;
        if (cpuSeen)
        {
            cpuUserMs = (cpuUserNow - cpuUserPrev) / 10000.0;
            cpuKernelMs = (cpuKernelNow - cpuKernelPrev) / 10000.0;
            wallMinusCpu = total - (cpuUserMs + cpuKernelMs);
            if (wallMinusCpu < 0.0) wallMinusCpu = 0.0;
        }
        else AddUncovered("UNCOVERED(cpu-time-not-separable)");
        // 本帧缺页次数：硬缺页与长帧同步 ⇒ 内存/IO 侧原因。
        double pageFaults = -1.0;
        bool pageSeen = pageNowValid && pageFaultPrevValid && pageFaultNow >= pageFaultPrev;
        if (pageSeen) pageFaults = pageFaultNow - pageFaultPrev;
        else AddUncovered("UNCOVERED(page-fault-not-separable)");
        // 主线程 CPU（GetThreadTimes）：mainCpu≈total ⇒ 主线程真在算；mainCpu≪total ⇒ 后台线程/GC 抢占。
        double mainCpuUserMs = -1.0;
        double mainCpuKernelMs = -1.0;
        bool mainSeen = mainNowValid && mainCpuPrevValid && mainUserNow >= mainCpuUserPrev && mainKernelNow >= mainCpuKernelPrev;
        if (mainSeen)
        {
            mainCpuUserMs = (mainUserNow - mainCpuUserPrev) / 10000.0;
            mainCpuKernelMs = (mainKernelNow - mainCpuKernelPrev) / 10000.0;
        }
        else AddUncovered("UNCOVERED(main-thread-cpu-not-separable)");
        // 每帧弹丸数：未采样/负值 ⇒ 三列 -1 + uncovered；other = total - enemy - player 兜住 null/其他 owner。
        double enemyProjectiles = -1.0;
        double playerProjectiles = -1.0;
        double otherProjectiles = -1.0;
        bool projectileUsable = pendingProjectileValid && pendingEnemyProjectiles >= 0 && pendingPlayerProjectiles >= 0
            && pendingOtherProjectiles >= 0;
        if (projectileUsable)
        {
            enemyProjectiles = pendingEnemyProjectiles;
            playerProjectiles = pendingPlayerProjectiles;
            otherProjectiles = pendingOtherProjectiles;
        }
        else AddUncovered("UNCOVERED(projectile-count-not-separable)");
        // mod 分配归因：mod Update 前后堆增量/1024（保留符号）；不可用 ⇒ -1 + uncovered。
        // 弹幕接近度：无弹丸 nearest=-1 且 within=0（有效）；失败/未采样 ⇒ 两列 -1 + uncovered。
        double nearestDistPx = -1.0;
        double within64 = -1.0;
        if (pendingProximityValid)
        {
            nearestDistPx = pendingNearestDistPx;
            within64 = pendingWithin64;
        }
        else AddUncovered("UNCOVERED(projectile-proximity-not-separable)");
        // 定向逼近场景：0/1 与波次；未采样 ⇒ -1 + uncovered（默认关时不写行）。
        double scenarioActive = -1.0;
        double scenarioTick = -1.0;
        if (pendingScenarioValid)
        {
            scenarioActive = pendingScenarioActive;
            scenarioTick = pendingScenarioTick;
        }
        else AddUncovered("UNCOVERED(scenario-not-separable)");
        // #308 armId 与 #307 命中计数：不可观测 ⇒ 全 -1 + 各自的 uncovered；0 是有效读数。
        double armId = -1.0;
        if (pendingArmValid) armId = pendingArmId;
        else AddUncovered("UNCOVERED(arm-id-not-observable)");
        double hitDamageCalls = -1.0;
        double hitDieInAir = -1.0;
        double hitDieInAirNear64 = -1.0;
        double hitPostEvents = -1.0;
        if (pendingHitValid)
        {
            hitDamageCalls = pendingHitDamageCalls;
            hitDieInAir = pendingHitDieInAir;
            hitDieInAirNear64 = pendingHitDieInAirNear64;
            hitPostEvents = pendingHitPostEvents;
        }
        else AddUncovered("UNCOVERED(hit-trace-not-observable)");
        lastRowArmId = pendingArmValid ? pendingArmId : -1;
        lastRowHitDamageCalls = pendingHitValid ? pendingHitDamageCalls : -1;
        lastRowHitDieInAir = pendingHitValid ? pendingHitDieInAir : -1;
        lastRowHitDieInAirNear64 = pendingHitValid ? pendingHitDieInAirNear64 : -1;
        lastRowHitPostEvents = pendingHitValid ? pendingHitPostEvents : -1;
        double modAllocKb = -1.0;
        // 真机插件 Update 不嵌在 GameManager.Update 内（modInside 恒 false），因此这里只要求
        // mod marks 自身成对可用；嵌套关系由 modHookMs/modOverlapMs 列另行表达。
        bool modAllocSeen = modAllocStartValid && modAllocEndValid
            && modEnd >= 0 && modEnd >= modStart;
        if (modAllocSeen) modAllocKb = (modAllocEndBytes - modAllocStartBytes) / 1024.0;
        else AddUncovered("UNCOVERED(mod-alloc-not-separable)");
        // IO 差分（保留负值）+ working set：判定 B 群是磁盘读/写还是内存压力换页。
        double ioReadKb = -1.0;
        double ioWriteKb = -1.0;
        bool ioSeen = ioNowValid && ioPrevValid;
        if (ioSeen)
        {
            ioReadKb = (ioReadNow - ioReadPrev) / 1024.0;
            ioWriteKb = (ioWriteNow - ioWritePrev) / 1024.0;
        }
        else AddUncovered("UNCOVERED(io-counters-not-separable)");
        double workingSetMb = -1.0;
        if (workingSetNowValid) workingSetMb = workingSetNow / 1048576.0;
        else AddUncovered("UNCOVERED(working-set-not-separable)");
        double renderSubmit = 0.0;
        if (pre >= 0.0) renderSubmit += pre;
        if (render >= 0.0) renderSubmit += render;
        double largestNonRender = update;
        if (otherUpdate > largestNonRender) largestNonRender = otherUpdate;
        if (lateTail > largestNonRender) largestNonRender = lateTail;
        if (unaccounted > largestNonRender) largestNonRender = unaccounted;
        string classify;
        if (unaccounted >= 0.5 * total) classify = "waiting-suspected";
        else if (compute >= 0.5 * total) classify = "compute-suspected";
        else if (renderSubmit > 0.0 && renderSubmit >= largestNonRender) classify = "render-submit-suspected";
        else classify = "mixed";
        // TOP3/maxPhase 只用互不重叠桶（modHook 是 update 的子集，不参与比较）。
        string maxPhase = "unaccounted";
        double maxValue = unaccounted;
        MaxPhase("update", update, ref maxPhase, ref maxValue);
        MaxPhase("otherUpdate", otherUpdate, ref maxPhase, ref maxValue);
        MaxPhase("probeLate", lateTail, ref maxPhase, ref maxValue);
        MaxPhase("preRender", pre, ref maxPhase, ref maxValue);
        MaxPhase("renderCpu", render, ref maxPhase, ref maxValue);
        int gc0Delta = -1;
        if (gcLateStart >= 0 && prevGc0Late >= 0) gc0Delta = gcLateStart - prevGc0Late;
        int gc1Delta = -1;
        if (gc1Late >= 0 && prevGc1Late >= 0) gc1Delta = gc1Late - prevGc1Late;
        string gcInPhase = GcPhase();
        bool longFrame = total > LongFrameMs;
        row.Length = 0;
        row.Append(curFrame.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(curSeconds.ToString("F3", CultureInfo.InvariantCulture)).Append('\t')
            .Append(MsText(total)).Append('\t')
            .Append(MsText(update)).Append('\t')
            .Append(MsText(mod)).Append('\t')
            .Append(MsText(modOverlap)).Append('\t')
            .Append(MsText(otherUpdate)).Append('\t')
            .Append(MsText(lateTail)).Append('\t')
            .Append(MsText(pre)).Append('\t')
            .Append(MsText(render)).Append('\t')
            .Append(MsText(-1.0)).Append('\t')
            .Append(MsText(renderGap)).Append('\t')
            .Append(MsText(unaccounted)).Append('\t')
            .Append(MsText(compute)).Append('\t')
            .Append(gc0Delta.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(gcInPhase).Append('\t')
            .Append(gc1Delta.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(curHeapBytes.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(curDeltaTimeMs.ToString("F3", CultureInfo.InvariantCulture)).Append('\t')
            .Append(curLoading ? "1" : "0").Append('\t')
            .Append(longFrame ? "1" : "0").Append('\t')
            .Append(maxPhase).Append('\t')
            .Append(classify).Append('\t')
            .Append(MsText(renderPresent)).Append('\t')
            .Append(MsText(frameEndGap)).Append('\t')
            .Append(MsText(cpuUserMs)).Append('\t')
            .Append(MsText(cpuKernelMs)).Append('\t')
            .Append(MsText(wallMinusCpu)).Append('\t')
            .Append(pageFaults.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(MsText(mainCpuUserMs)).Append('\t')
            .Append(MsText(mainCpuKernelMs)).Append('\t')
            .Append(enemyProjectiles.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(playerProjectiles.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(otherProjectiles.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(modAllocSeen ? modAllocKb.ToString("F3", CultureInfo.InvariantCulture) : "-1").Append('\t')
            .Append(ioSeen ? ioReadKb.ToString("F3", CultureInfo.InvariantCulture) : "-1").Append('\t')
            .Append(ioSeen ? ioWriteKb.ToString("F3", CultureInfo.InvariantCulture) : "-1").Append('\t')
            .Append(workingSetNowValid ? workingSetMb.ToString("F3", CultureInfo.InvariantCulture) : "-1").Append('\t')
            .Append(nearestDistPx.ToString("F3", CultureInfo.InvariantCulture)).Append('\t')
            .Append(within64.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(scenarioActive.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(scenarioTick.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(armId.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(hitDamageCalls.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(hitDieInAir.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(hitDieInAirNear64.ToString("F0", CultureInfo.InvariantCulture)).Append('\t')
            .Append(hitPostEvents.ToString("F0", CultureInfo.InvariantCulture));
        string line = row.ToString();
        if (writer == null)
        {
            dropped++;
            return;
        }
        try
        {
            if (stride > 1 && (curFrame % (int)stride) != 0) { strideSkipped++; return; }
            if (rows >= rowLimit) { dropped++; return; }
            writer.WriteLine(line);
            rows++;
            if (firstFrame < 0) firstFrame = curFrame;
            lastFrame = curFrame;
            if (curSeconds - lastFlushSeconds >= flushSeconds)
            {
                writer.Flush();
                lastFlushSeconds = curSeconds;
                WriteStatus("heartbeat");
            }
            if (TestMode) { writer.Flush(); TestLastRow = line; }
        }
        catch (Exception e)
        {
            dropped++;
            faulted = true;
            Log("PERF-PHASE write-failure " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static void MaxPhase(string name, double value, ref string best, ref double bestValue)
    {
        if (value > bestValue) { best = name; bestValue = value; }
    }

    private static string GcPhase()
    {
        if (gcUpdateStart < 0 || gcUpdateEnd < 0) return "";
        StringBuilder parts = new StringBuilder(32);
        GcPart(parts, "update", gcUpdateEnd - gcUpdateStart);
        if (gcLateEnd >= 0 && gcLateStart >= 0) GcPart(parts, "probeLate", gcLateEnd - gcLateStart);
        if (gcPreRender >= 0 && gcPostRender >= 0) GcPart(parts, "renderCpu", gcPostRender - gcPreRender);
        return parts.ToString();
    }

    private static void GcPart(StringBuilder parts, string name, int delta)
    {
        if (delta <= 0) return;
        if (parts.Length > 0) parts.Append(',');
        parts.Append(name);
    }

    // ---------------------------------------------------------------- uncovered / status

    internal static void AddUncovered(string text)
    {
        if (string.IsNullOrEmpty(text) || uncovered.Contains(text)) return;
        uncovered.Add(text);
    }

    private static void Log(string text)
    {
        try { if (logSink != null) logSink(text); } catch (Exception) { }
    }

    private static void WriteStatus(string state)
    {
        if (string.IsNullOrEmpty(statusPath)) return;
        try
        {
            status.Length = 0;
            status.Append("{\"schema\":1,\"ticket\":\"#302\",\"mode\":\"phase-trace\",\"productAcceptance\":false");
            status.Append(",\"state\":\"").Append(Escape(state)).Append('"');
            status.Append(",\"role\":\"").Append(Escape(roleName)).Append('"');
            status.Append(",\"env\":{\"ETGM_PHASE_TRACE\":\"").Append(Escape(Environment.GetEnvironmentVariable("ETGM_PHASE_TRACE"))).Append("\"");
            status.Append(",\"ETGM_PHASE_STRIDE\":\"").Append(Escape(Environment.GetEnvironmentVariable("ETGM_PHASE_STRIDE"))).Append("\"");
            status.Append(",\"ETGM_PHASE_ROW_LIMIT\":\"").Append(Escape(Environment.GetEnvironmentVariable("ETGM_PHASE_ROW_LIMIT"))).Append("\"}");
            status.Append(",\"rows\":").Append(rows.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"dropped\":").Append(dropped.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"strideSkipped\":").Append(strideSkipped.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"framesSeen\":").Append(framesSeen.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"firstFrame\":").Append(firstFrame.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"lastFrame\":").Append(lastFrame.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"negativeUnaccounted\":").Append(negativeUnaccounted.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"markCalls\":").Append(markCalls.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"gcReads\":").Append(gcReads.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"targets\":{\"gameManagerUpdate\":\"").Append(Escape(updateTargetText)).Append('"');
            status.Append(",\"fixedUpdate\":\"").Append(Escape(fixedTargetText)).Append('"');
            status.Append(",\"pluginUpdate\":\"").Append(Escape(pluginTargetText)).Append("\"}");
            status.Append(",\"patches\":{\"installed\":").Append(patchesInstalled.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"failed\":").Append(patchFailures.ToString(CultureInfo.InvariantCulture)).Append('}');
            status.Append(",\"overhead\":{\"nsPerMark\":").Append(nsPerMark.ToString("F1", CultureInfo.InvariantCulture));
            status.Append(",\"marksPerFrame\":9");
            status.Append(",\"cpuSyscallsPerFrame\":3");
            status.Append(",\"pageSampleNs\":").Append(pageSampleNs.ToString("F0", CultureInfo.InvariantCulture));
            status.Append(",\"mainSampleNs\":").Append(mainSampleNs.ToString("F0", CultureInfo.InvariantCulture));
            status.Append(",\"projectileScanPerFrame\":1");
            status.Append(",\"modAllocSamplesPerFrame\":2");
            status.Append(",\"ioSamplesPerFrame\":1");
            status.Append(",\"workingSetReadsPerFrame\":1");
            status.Append(",\"cpuSampleNs\":").Append(cpuSampleNs.ToString("F0", CultureInfo.InvariantCulture));
            status.Append(",\"cpuLastError\":").Append(cpuSampleError.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"estimatedAddUsPerFrame\":").Append(estimatedAddUsPerFrame.ToString("F2", CultureInfo.InvariantCulture)).Append('}');
            status.Append(",\"columns\":").Append(ColumnCount.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"armTrace\":{\"lastRowArmId\":").Append(lastRowArmId.ToString(CultureInfo.InvariantCulture)).Append('}');
            status.Append(",\"hitTrace\":{\"lastRowDamageCalls\":").Append(lastRowHitDamageCalls.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"lastRowDieInAir\":").Append(lastRowHitDieInAir.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"lastRowDieInAirNear64\":").Append(lastRowHitDieInAirNear64.ToString(CultureInfo.InvariantCulture));
            status.Append(",\"lastRowPostEvents\":").Append(lastRowHitPostEvents.ToString(CultureInfo.InvariantCulture)).Append('}');
            status.Append(", \"waitProxy\":\"unaccountedMs\"");
            status.Append(", \"maxPhaseBuckets\":\"update,otherUpdate,probeLate,preRender,renderCpu,unaccounted\"");
            status.Append(",\"faulted\":").Append(faulted ? "true" : "false");
            status.Append(",\"uncovered\":[");
            for (int i = 0; i < uncovered.Count; i++)
            {
                if (i > 0) status.Append(',');
                status.Append('"').Append(Escape(uncovered[i])).Append('"');
            }
            status.Append("]}");
            File.WriteAllText(statusPath, status.ToString(), new UTF8Encoding(false));
        }
        catch (Exception) { }
    }

    private static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
    }

    // ---------------------------------------------------------------- test hooks (offline only)

    internal static void TestReset()
    {
        TestMode = false;
        installed = false;
        on = false;
        closed = false;
        faulted = false;
        writer = null;
        harmony = null;
        outputDirectory = null;
        statusPath = null;
        logSink = null;
        rows = 0;
        dropped = 0;
        firstFrame = -1;
        lastFrame = -1;
        framesSeen = 0;
        negativeUnaccounted = 0;
        strideSkipped = 0;
        patchesInstalled = 0;
        patchFailures = 0;
        markCalls = 0;
        gcReads = 0;
        updateTarget = null;
        pluginUpdateTarget = null;
        fixedTarget = null;
        updateTargetText = "unresolved";
        pluginTargetText = "unresolved";
        fixedTargetText = "unresolved";
        prevLateStart = prevLateEnd = prevPreRender = prevPostRender = -1;
        lateStart = lateEnd = updateStart = updateEnd = modStart = modEnd = preRender = postRender = beforeRender = frameEnd = -1;
        gcUpdateStart = gcUpdateEnd = gcLateStart = gcLateEnd = gcPreRender = gcPostRender = gc1Late = -1;
        prevGc0Late = prevGc1Late = -1;
        curFrame = 0;
        curSeconds = 0.0;
        curDeltaTimeMs = 0.0;
        curLoading = false;
        curHeapBytes = 0L;
        cpuUserPrev = -1L;
        cpuKernelPrev = -1L;
        cpuPrevValid = false;
        cpuForceUnavailable = false;
        cpuSampleError = 0;
        pageFaultPrev = 0u;
        pageFaultPrevValid = false;
        pageFaultForceUnavailable = false;
        testPageSampleValid = false;
        testPageSample = 0L;
        mainCpuUserPrev = -1L;
        mainCpuKernelPrev = -1L;
        mainCpuPrevValid = false;
        mainCpuForceUnavailable = false;
        testMainCpuSampleValid = false;
        testMainCpuUser = 0L;
        testMainCpuKernel = 0L;
        pendingEnemyProjectiles = -1;
        pendingPlayerProjectiles = -1;
        pendingOtherProjectiles = -1;
        pendingProjectileValid = false;
        pendingNearestDistPx = -1f;
        pendingWithin64 = -1;
        pendingProximityValid = false;
        pendingScenarioActive = -1;
        pendingScenarioTick = -1;
        pendingScenarioValid = false;
        pendingArmId = -1;
        pendingArmValid = false;
        pendingHitDamageCalls = -1;
        pendingHitDieInAir = -1;
        pendingHitDieInAirNear64 = -1;
        pendingHitPostEvents = -1;
        pendingHitValid = false;
        lastRowArmId = -1;
        lastRowHitDamageCalls = -1;
        lastRowHitDieInAir = -1;
        lastRowHitDieInAirNear64 = -1;
        lastRowHitPostEvents = -1;
        modAllocStartBytes = -1L;
        modAllocEndBytes = -1L;
        modAllocStartValid = false;
        modAllocEndValid = false;
        ioReadPrev = -1L;
        ioWritePrev = -1L;
        ioPrevValid = false;
        ioForceUnavailable = false;
        testIoSampleValid = false;
        testIoRead = 0L;
        testIoWrite = 0L;
        workingSetForceUnavailable = false;
        testWorkingSetValid = false;
        testWorkingSetBytes = 0L;
        testCpuSampleValid = false;
        testCpuUser = 0L;
        testCpuKernel = 0L;
        uncovered.Clear();
        TestLastRow = null;
    }

    internal static void TestTargets(Type pluginType, Type gameManagerType, out string updateText, out string fixedText, out string pluginText)
    {
        updateTarget = null;
        pluginUpdateTarget = null;
        fixedTarget = null;
        ResolveTargets(pluginType, gameManagerType);
        updateText = updateTargetText;
        fixedText = fixedTargetText;
        pluginText = pluginTargetText;
    }

    internal static void TestOpen(string directory)
    {
        TestMode = true;
        try { processHandle = GetCurrentProcess(); } catch (Exception) { processHandle = IntPtr.Zero; }
        outputDirectory = directory;
        statusPath = Path.Combine(directory, "phase-trace-status.json");
        writer = new StreamWriter(Path.Combine(directory, "phase-trace.tsv"), false, new UTF8Encoding(false));
        writer.WriteLine(TsvHeader);
        writer.Flush();
        installed = true;
        on = true;
        nsPerMark = 20.0;
        estimatedAddUsPerFrame = 1.68;
    }

    internal static void TestSetPreviousFrame(long lateEndTick, long preRenderTick, long postRenderTick)
    {
        lateEnd = lateEndTick;
        preRender = preRenderTick;
        postRender = postRenderTick;
    }

    internal static void TestSetUpdate(long startTick, long endTick) { updateStart = startTick; updateEnd = endTick; }
    internal static void TestSetMod(long startTick, long endTick) { modStart = startTick; modEnd = endTick; }
    internal static void TestSetModAlloc(long startBytes, long endBytes, bool valid) { modAllocStartBytes = startBytes; modAllocEndBytes = endBytes; modAllocStartValid = valid; modAllocEndValid = valid; }
    internal static void TestSetIoPrevious(long readBytes, long writeBytes) { ioReadPrev = readBytes; ioWritePrev = writeBytes; ioPrevValid = true; }
    internal static void TestSetIoSample(long readBytes, long writeBytes, bool valid) { testIoSampleValid = valid; testIoRead = readBytes; testIoWrite = writeBytes; }
    internal static void TestSetIoUnavailable(bool unavailable) { ioForceUnavailable = unavailable; }
    internal static void TestSetWorkingSet(long bytes, bool valid) { testWorkingSetValid = valid; testWorkingSetBytes = bytes; }
    internal static void TestSetWorkingSetUnavailable(bool unavailable) { workingSetForceUnavailable = unavailable; }
    internal static void MarkProjectileProximityTests(float nearestPx, int within64, bool hasTarget) { MarkProjectileProximity(nearestPx, within64, hasTarget); }
    internal static void MarkScenarioFrameTests(int active, int tick) { MarkScenarioFrame(active, tick); }
    internal static void MarkPreRenderTests(long tick) { preRender = tick; }
    internal static void MarkPostRenderTests(long tick) { postRender = tick; }
    internal static void MarkBeforeRenderTests(long tick) { beforeRender = tick; }
    internal static void MarkFrameEndTests(long tick) { frameEnd = tick; }
    internal static void TestSetCpuPrevious(long user, long kernel) { cpuUserPrev = user; cpuKernelPrev = kernel; cpuPrevValid = true; }
    internal static void TestSetCpuSample(long user, long kernel, bool valid) { testCpuSampleValid = valid; testCpuUser = user; testCpuKernel = kernel; }
    internal static void TestSetCpuUnavailable(bool unavailable) { cpuForceUnavailable = unavailable; }
    internal static void TestSetPagePrevious(long pageFaults) { pageFaultPrev = (uint)pageFaults; pageFaultPrevValid = true; }
    internal static void TestSetPageSample(long pageFaults, bool valid) { testPageSampleValid = valid; testPageSample = pageFaults; }
    internal static void TestSetPageUnavailable(bool unavailable) { pageFaultForceUnavailable = unavailable; }
    internal static void TestSetMainCpuPrevious(long user, long kernel) { mainCpuUserPrev = user; mainCpuKernelPrev = kernel; mainCpuPrevValid = true; }
    internal static void TestSetMainCpuSample(long user, long kernel, bool valid) { testMainCpuSampleValid = valid; testMainCpuUser = user; testMainCpuKernel = kernel; }
    internal static void TestSetMainCpuUnavailable(bool unavailable) { mainCpuForceUnavailable = unavailable; }
    internal static void TestSetGc(int updateStartGc, int updateEndGc, int lateStartGc, int lateEndGc)
    {
        gcUpdateStart = updateStartGc;
        gcUpdateEnd = updateEndGc;
        gcLateStart = lateStartGc;
        gcLateEnd = lateEndGc;
        prevGc0Late = lateStartGc;
        gc1Late = 0;
        prevGc1Late = 0;
    }

    internal static void TestForceUncovered(string text) { AddUncovered(text); }

    internal static int TestColumnCount()
    {
        return TsvHeader.Split('\t').Length;
    }
}
