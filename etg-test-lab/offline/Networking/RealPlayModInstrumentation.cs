// etg-test-lab/offline/Networking/RealPlayModInstrumentation.cs
// #302 Phase 0：tests-only「影子计数」采集臂。默认关闭（ETGM_MOD_INSTR=1 才安装）。
// 口径：build/lane-stutter/PLAN-MOD-INSTR-PHASE0.md §2/§3.2/§3.3。
// - 只包主线程外围 SendTo / TrySendTo / PumpReceive，按 span self 计 netMs；不碰产品 src。
// - allocBytes 只复用既有 ETGM_ALLOC_* / FrameLedger / frame-times.tsv 输出（本文件不做任何分配探针）。
// - 目标解析 fail-closed：精确匹配 (byte[], PeerHandle)->SendResult / ()->void；0 或 >1 即
//   UNCOVERED(instrument-target-missing)，不装 patch、不写 TSV。
// - 热路径零分配：固定数组栈、无 LINQ、无字符串、无装箱；异常只记 fault，并在下次 Tick 自动关闭，
//   绝不向产品抛。
// - 第一段 OFF、偶数段 OFF/奇数段 ON；段切换只在 Tick（探针 LateUpdate）执行；stride 降采样。
// - 本文件不引用 UnityEngine（帧号/秒数由探针传入），因此可离线编译单测。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;

public static class RealPlayModInstrumentation
{
    internal const string HarmonyId = "com.local.etg.realplay.modinstr";
    internal const int BucketSend = 0;
    internal const int BucketTrySend = 1;
    internal const int BucketRecv = 2;
    internal const int MaxDepth = 8;
    internal const int DefaultSegmentSeconds = 30;
    internal const int DefaultStride = 1;
    internal const int DefaultMaxRows = 200000;
    // 17 列，逐字对齐计划 §3.3（tab 分隔；ASCII）。
    internal const string TsvHeader = "frame\tseconds\tgameplaySeconds\trole\tsegment\tinstrOn\tsampled\tsendCalls\tsendSelfUs\ttrySendCalls\ttrySendSelfUs\trecvCalls\trecvSelfUs\tnestedSendInRecvUs\toffThreadCalls\tskippedCalls\tboundary";

    private static bool installed;
    private static bool on;
    private static bool closed;
    private static bool enabledEver;
    private static bool instrumentedFlag;
    private static int patchesInstalledCount;
    private static bool uninstalledAtClose = true;
    private static bool processExitHooked;
    private static string roleName = "B";
    private static string outputDirectory;
    private static string statusPath;
    private static Action<string> logSink;
    private static int segmentSeconds = DefaultSegmentSeconds;
    private static int stride = DefaultStride;
    private static int maxRows = DefaultMaxRows;
    private static bool sampled = true;
    private static Thread mainThread;
    private static Harmony harmony;
    private static StreamWriter writer;
    private static readonly StringBuilder rowBuilder = new StringBuilder(256);
    private static readonly StringBuilder statusBuilder = new StringBuilder(4096);
    private static readonly List<Segment> segments = new List<Segment>();
    private static readonly List<string> patchFailures = new List<string>();
    private static Segment currentSegment;
    private static long lastFlushMs;
    private static double usPerTick = 1000000.0 / System.Diagnostics.Stopwatch.Frequency;

    // 目标解析结果（三个固定目标；顺序 SendTo / TrySendTo / PumpReceive）。
    private static readonly string[] targetNames = new string[] { "SendTo", "TrySendTo", "PumpReceive" };
    private static readonly MethodInfo[] targetMethods = new MethodInfo[3];
    private static readonly bool[] targetFound = new bool[3];
    private static readonly string[] targetSignatures = new string[3];
    private static readonly string[] targetDetail = new string[3];
    private static Type pluginType;

    // 固定深度 span 栈（只由主线程读写；离线测试用 TestEnter/TestExit 注入合成 ticks）。
    private static readonly long[] spanEntry = new long[MaxDepth];
    private static readonly long[] spanNested = new long[MaxDepth];
    private static readonly byte[] spanBucket = new byte[MaxDepth];
    private static int depth;
    private static int suppressed;
    private static int depthOverflow;
    private static int unbalancedSpans;

    // 帧内累计（Tick 写行后清零）。
    private static long fSendCalls, fSendSelf, fTryCalls, fTrySelf, fRecvCalls, fRecvSelf, fNestedSendInRecv, fSkipped, fNet;
    private static int fOffThread;

    // 全会话累计（status.calls 与离线断言）。
    private static long cSendCalls, cTryCalls, cRecvCalls, cDirectTrySend, cSkipped, cNestedSendInRecv, cNet;
    private static long cSendSelf, cTrySelf, cRecvSelf;
    private static int cOffThread;

    // 行/段状态。
    private static int rows, dropped, firstFrame = -1, lastFrame = -1, onFrames, offFrames, boundaryFrames;
    private static int frameSeq;
    private static int segmentIndex;
    private static double activeSeconds, prevTickSeconds = -1.0, firstReadySeconds = -1.0;
    private static bool prevTickReady;
    private static bool lastBoundary;

    // 故障状态。
    private static bool faulted;
    private static int faultCount;
    private static string faultMessage;
    private static string faultReason;

    // 离线测试开关（产品运行路径永远为 false）。
    internal static bool TestSuspendSegments;
    internal static bool TestThrowOnEnter;

    private sealed class Segment
    {
        internal int index;
        internal string state;
        internal double fromSeconds;
        internal double toSeconds;
        internal int frames;
    }

    public static bool Installed { get { return installed; } }

    // ---------------------------------------------------------------- install

    // 探针调用点（etg-test-lab/offline/Infrastructure/RealPlayProbe.cs:235 之后）。默认关闭：env 不是 "1" 时完全零行为。
    public static void Install(Type pluginTypeArg, string directory, string role, Action<string> log)
    {
        if (Environment.GetEnvironmentVariable("ETGM_MOD_INSTR") != "1") return;
        if (enabledEver || installed) return;
        pluginType = pluginTypeArg;
        outputDirectory = directory;
        statusPath = Path.Combine(directory, "mod-instr-status.json");
        roleName = role == null ? "-" : role;
        logSink = log;

        string requestedRole = Environment.GetEnvironmentVariable("ETGM_MOD_INSTR_ROLE");
        if (string.IsNullOrEmpty(requestedRole)) requestedRole = "B";
        if (!string.Equals(requestedRole, roleName, StringComparison.OrdinalIgnoreCase))
        {
            // 角色不匹配：只写一份 SKIPPED 状态（便于审计），零 patch、零 TSV。
            WriteStatus("SKIPPED", "SKIPPED(role-mismatch)", "role-mismatch", "install");
            closed = true;
            return;
        }

        int segmentValue;
        int strideValue;
        if (!TryParseEnvInt("ETGM_MOD_INSTR_SEGMENT_SECONDS", DefaultSegmentSeconds, 10, 120, out segmentValue)
            || !TryParseEnvInt("ETGM_MOD_INSTR_STRIDE", DefaultStride, 1, 16, out strideValue))
        {
            // 非法 env：零 patch、零 TSV，只写 status。
            WriteStatus("UNCOVERED", "UNCOVERED(invalid-env)", "invalid-env", "install");
            closed = true;
            return;
        }
        segmentSeconds = segmentValue;
        stride = strideValue;
        Enable();
        if (installed && !processExitHooked)
        {
            AppDomain.CurrentDomain.ProcessExit += ProcessExitHandler;
            processExitHooked = true;
        }
    }

    // 共享启用路径：解析目标 -> 建 writer -> 试装并核验 3 patch -> 立即卸下（第一段 OFF）。
    private static void Enable()
    {
        ResolveTargets(pluginType);
        if (!targetFound[0] || !targetFound[1] || !targetFound[2])
        {
            WriteStatus("UNCOVERED", "UNCOVERED(instrument-target-missing)", "instrument-target-missing", "install");
            closed = true;
            return;
        }
        try
        {
            writer = new StreamWriter(Path.Combine(outputDirectory, "mod-instr-frames.tsv"), false,
                new UTF8Encoding(false), 65536);
            writer.AutoFlush = false;
            writer.WriteLine(TsvHeader);
            lastFlushMs = NowMs();
            harmony = new Harmony(HarmonyId);
            mainThread = Thread.CurrentThread;
            string failure;
            if (!PatchAll(out failure))
            {
                WriteStatus("UNCOVERED", "UNCOVERED(instrument-install-failed)", "instrument-install-failed", "install");
                CloseWriter();
                closed = true;
                return;
            }
            // 安装核验成功后立刻卸下：第一段是 OFF 段，off 段必须零 dispatch。
            if (!UnpatchAll(out failure))
            {
                uninstalledAtClose = false;
                WriteStatus("UNCOVERED", "UNCOVERED(instrument-unpatch-failed)", "instrument-unpatch-failed", "install");
                CloseWriter();
                closed = true;
                return;
            }
            on = false;
            installed = true;
            enabledEver = true;
            instrumentedFlag = true;
            SegmentOpen(0, "off", 0.0);
            Log("MOD-INSTR installed role=" + roleName + " segment=" + segmentSeconds + " stride=" + stride
                + " targets=3/3 patches=3");
        }
        catch (Exception e)
        {
            MarkFaultText("instrument-install-failed", Describe(e));
            WriteStatus("UNCOVERED", "UNCOVERED(instrument-install-failed)", "instrument-install-failed", "install");
            CloseWriter();
            closed = true;
        }
    }

    private static void ProcessExitHandler(object sender, EventArgs e)
    {
        try { Close("process-exit"); }
        catch (Exception) { }
    }

    // ------------------------------------------------------------ target resolve

    private static void ResolveTargets(Type type)
    {
        for (int i = 0; i < 3; i++)
        {
            targetMethods[i] = null;
            targetFound[i] = false;
            targetSignatures[i] = null;
            targetDetail[i] = null;
        }
        if (type == null)
        {
            for (int i = 0; i < 3; i++) targetDetail[i] = "plugin-type-missing";
            return;
        }
        ResolveOne(type, 0, true);
        ResolveOne(type, 1, true);
        ResolveOne(type, 2, false);
    }

    private static void ResolveOne(Type type, int index, bool sendSignature)
    {
        string name = targetNames[index];
        MethodInfo found = null;
        int count = 0;
        foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (!string.Equals(method.Name, name, StringComparison.Ordinal)) continue;
            if (sendSignature ? !MatchesSendSignature(method) : !MatchesReceiveSignature(method)) continue;
            count++;
            if (count == 1) found = method;
        }
        if (count == 1)
        {
            targetMethods[index] = found;
            targetFound[index] = true;
            targetSignatures[index] = DescribeSignature(found);
            targetDetail[index] = null;
        }
        else
        {
            targetDetail[index] = count == 0 ? "missing" : "ambiguous";
        }
    }

    private static bool MatchesSendSignature(MethodInfo method)
    {
        if (method.IsGenericMethod || method.IsGenericMethodDefinition) return false;
        if (method.ReturnType == null || method.ReturnType.Name != "SendResult") return false;
        return MatchesTwoBytesAndPeer(method.GetParameters());
    }

    private static bool MatchesReceiveSignature(MethodInfo method)
    {
        if (method.IsGenericMethod || method.IsGenericMethodDefinition) return false;
        if (method.ReturnType != typeof(void)) return false;
        return method.GetParameters().Length == 0;
    }

    private static bool MatchesTwoBytesAndPeer(ParameterInfo[] parameters)
    {
        if (parameters.Length != 2) return false;
        if (parameters[0].ParameterType != typeof(byte[])) return false;
        Type peer = parameters[1].ParameterType;
        if (peer == null || peer.IsArray || peer.Name != "PeerHandle") return false;
        return true;
    }

    private static string DescribeSignature(MethodInfo method)
    {
        ParameterInfo[] parameters = method.GetParameters();
        StringBuilder text = new StringBuilder(64);
        text.Append(method.ReturnType.Name).Append(' ').Append(method.Name).Append('(');
        for (int i = 0; i < parameters.Length; i++)
        {
            if (i > 0) text.Append(", ");
            text.Append(parameters[i].ParameterType.Name);
        }
        text.Append(')');
        return text.ToString();
    }

    // ------------------------------------------------------------------- patches

    private static MethodInfo Handler(string name)
    {
        return typeof(RealPlayModInstrumentation).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
    }

    private static bool PatchAll(out string failure)
    {
        failure = null;
        patchFailures.Clear();
        patchesInstalledCount = 0;
        string[] prefixNames = new string[] { "PrefixSend", "PrefixTrySend", "PrefixPumpReceive" };
        string[] postfixNames = new string[] { "PostfixSend", "PostfixTrySend", "PostfixPumpReceive" };
        for (int i = 0; i < 3; i++)
        {
            try
            {
                MethodInfo target = targetMethods[i];
                MethodInfo prefix = Handler(prefixNames[i]);
                MethodInfo postfix = Handler(postfixNames[i]);
                if (target == null || prefix == null || postfix == null)
                {
                    patchFailures.Add(targetNames[i] + ":handler-missing");
                    failure = targetNames[i] + ":handler-missing";
                    break;
                }
                harmony.Patch(target, new HarmonyMethod(prefix), new HarmonyMethod(postfix));
                if (!VerifyPatch(target, prefix, postfix))
                {
                    patchFailures.Add(targetNames[i] + ":verify-missing");
                    failure = targetNames[i] + ":verify-missing";
                    break;
                }
                patchesInstalledCount++;
            }
            catch (Exception e)
            {
                patchFailures.Add(targetNames[i] + ":" + e.GetType().Name);
                failure = targetNames[i] + ":" + Describe(e);
                break;
            }
        }
        if (failure != null)
        {
            string ignored;
            UnpatchAllInternal(out ignored);
            on = false;
            return false;
        }
        on = true;
        return true;
    }

    private static bool VerifyPatch(MethodBase target, MethodInfo prefix, MethodInfo postfix)
    {
        Patches info = Harmony.GetPatchInfo(target);
        if (info == null) return false;
        return HasPatch(info.Prefixes, prefix) && HasPatch(info.Postfixes, postfix);
    }

    private static bool HasPatch(System.Collections.ObjectModel.ReadOnlyCollection<Patch> patches, MethodInfo handler)
    {
        if (patches == null || handler == null) return false;
        for (int i = 0; i < patches.Count; i++)
        {
            Patch patch = patches[i];
            if (patch != null && string.Equals(patch.owner, HarmonyId, StringComparison.Ordinal)
                && patch.PatchMethod == handler) return true;
        }
        return false;
    }

    private static bool HasOurOwner(MethodBase target)
    {
        Patches info = Harmony.GetPatchInfo(target);
        if (info == null) return false;
        return OwnerPresent(info.Prefixes) || OwnerPresent(info.Postfixes);
    }

    private static bool OwnerPresent(System.Collections.ObjectModel.ReadOnlyCollection<Patch> patches)
    {
        if (patches == null) return false;
        for (int i = 0; i < patches.Count; i++)
        {
            Patch patch = patches[i];
            if (patch != null && string.Equals(patch.owner, HarmonyId, StringComparison.Ordinal)) return true;
        }
        return false;
    }

    private static bool UnpatchAll(out string failure)
    {
        failure = null;
        bool ok = UnpatchAllInternal(out failure);
        on = false;
        return ok;
    }

    private static bool UnpatchAllInternal(out string failure)
    {
        failure = null;
        if (harmony == null) return true;
        for (int i = 0; i < 3; i++)
        {
            MethodInfo target = targetMethods[i];
            if (target == null) continue;
            try
            {
                harmony.Unpatch(target, HarmonyPatchType.All, HarmonyId);
            }
            catch (Exception e)
            {
                failure = targetNames[i] + ":" + Describe(e);
            }
        }
        for (int i = 0; i < 3; i++)
        {
            MethodInfo target = targetMethods[i];
            if (target == null) continue;
            try
            {
                if (HasOurOwner(target)) failure = targetNames[i] + ":owner-still-present";
            }
            catch (Exception e)
            {
                failure = targetNames[i] + ":" + Describe(e);
            }
        }
        return failure == null;
    }

    // --------------------------------------------------------------- hot prefix

    private static void PrefixSend() { SafeEnter(BucketSend); }
    private static void PostfixSend() { SafeExit(); }
    private static void PrefixTrySend() { SafeEnter(BucketTrySend); }
    private static void PostfixTrySend() { SafeExit(); }
    private static void PrefixPumpReceive() { SafeEnter(BucketRecv); }
    private static void PostfixPumpReceive() { SafeExit(); }

    private static void SafeEnter(int bucket)
    {
        try { EnterSpan(bucket, System.Diagnostics.Stopwatch.GetTimestamp()); }
        catch (Exception e) { MarkFaultText("instrument-exception", Describe(e)); }
    }

    private static void SafeExit()
    {
        try { ExitSpan(System.Diagnostics.Stopwatch.GetTimestamp()); }
        catch (Exception e) { MarkFaultText("instrument-exception", Describe(e)); }
    }

    // 热路径：零分配。span 栈只由主线程使用；非主线程样本只计 offThreadCalls。
    private static void EnterSpan(int bucket, long at)
    {
        if (!on) return;
        if (Thread.CurrentThread != mainThread)
        {
            fOffThread++;
            cOffThread++;
            return;
        }
        if (!sampled)
        {
            fSkipped++;
            cSkipped++;
            suppressed++;
            return;
        }
        if (depth >= MaxDepth)
        {
            depthOverflow++;
            suppressed++;
            return;
        }
        if (TestThrowOnEnter)
        {
            TestThrowOnEnter = false;
            throw new InvalidOperationException("injected prefix fault");
        }
        spanEntry[depth] = at;
        spanNested[depth] = 0L;
        spanBucket[depth] = (byte)bucket;
        depth++;
        if (bucket == BucketSend)
        {
            fSendCalls++;
            cSendCalls++;
        }
        else if (bucket == BucketTrySend)
        {
            fTryCalls++;
            cTryCalls++;
            if (depth == 1) cDirectTrySend++;
        }
        else
        {
            fRecvCalls++;
            cRecvCalls++;
        }
    }

    private static void ExitSpan(long at)
    {
        if (!on) return;
        if (Thread.CurrentThread != mainThread) return;
        if (suppressed > 0)
        {
            suppressed--;
            return;
        }
        if (depth <= 0)
        {
            unbalancedSpans++;
            return;
        }
        depth--;
        long inclusive = at - spanEntry[depth];
        if (inclusive < 0L) inclusive = 0L;
        long self = inclusive - spanNested[depth];
        if (self < 0L) self = 0L;
        int bucket = spanBucket[depth];
        fNet += self;
        cNet += self;
        if (depth == 0)
        {
            // 直调口径：根 span 的 self 进各自 bucket；nested TrySendTo 的 self 只进 netTotal
            // （计划 §2.1/§6.1：trySendSelfUs 只统计直接调用）。
            if (bucket == BucketSend) { fSendSelf += self; cSendSelf += self; }
            else if (bucket == BucketTrySend) { fTrySelf += self; cTrySelf += self; }
            else { fRecvSelf += self; cRecvSelf += self; }
        }
        else
        {
            spanNested[depth - 1] += inclusive;
            if (bucket == BucketSend && spanBucket[depth - 1] == BucketRecv)
            {
                fNestedSendInRecv += inclusive;
                cNestedSendInRecv += inclusive;
            }
        }
    }

    // --------------------------------------------------------------------- tick

    // 探针每帧尾调用：写上一帧窗口的行、算分段、在 Tick 内切 patch。
    public static void Tick(int frame, float seconds, bool gameplayReady)
    {
        if (!installed || closed) return;
        try
        {
            if (faulted)
            {
                AutoCloseFaulted();
                return;
            }
            TickCore(frame, seconds, gameplayReady);
        }
        catch (Exception e)
        {
            MarkFaultText("instrument-exception", Describe(e));
            AutoCloseFaulted();
        }
    }

    private static void TickCore(int frame, float seconds, bool gameplayReady)
    {
        // 目标方法自身抛异常会跳过 postfix；帧边界处清理残留栈，只计数，不向产品抛。
        if (depth != 0 || suppressed != 0)
        {
            unbalancedSpans++;
            depth = 0;
            suppressed = 0;
        }
        double delta = prevTickSeconds < 0.0 ? 0.0 : (double)seconds - prevTickSeconds;
        bool wasReady = prevTickReady;
        frameSeq++;
        if (gameplayReady)
        {
            if (firstReadySeconds < 0.0) firstReadySeconds = seconds;
            if (wasReady && delta > 0.0) activeSeconds += delta;
        }

        bool boundary = false;
        int rowSegment = segmentIndex;
        bool rowOn = on;
        bool rowSampled = sampled;
        long sendCalls = fSendCalls, sendSelf = fSendSelf, tryCalls = fTryCalls, trySelf = fTrySelf;
        long recvCalls = fRecvCalls, recvSelf = fRecvSelf, nested = fNestedSendInRecv, skipped = fSkipped;
        int offThread = fOffThread;

        int newSegment = segmentIndex;
        bool wantOn = on;
        if (gameplayReady && !TestSuspendSegments)
        {
            newSegment = (int)(activeSeconds / segmentSeconds);
            if (newSegment < 0) newSegment = 0;
            wantOn = (newSegment % 2) == 1;
            if (newSegment != segmentIndex || wantOn != on) boundary = true;
        }

        if (gameplayReady)
        {
            WriteRow(frame, seconds, activeSeconds, rowSegment, rowOn, rowSampled, boundary,
                sendCalls, sendSelf, tryCalls, trySelf, recvCalls, recvSelf, nested, offThread, skipped);
            if (currentSegment != null) currentSegment.frames++;
        }

        if (gameplayReady && !TestSuspendSegments)
        {
            if (newSegment != segmentIndex)
            {
                SegmentClose(activeSeconds);
                segmentIndex = newSegment;
                SegmentOpen(segmentIndex, (segmentIndex % 2) == 1 ? "on" : "off", activeSeconds);
            }
            if (wantOn != on) SwitchTo(wantOn);
            if (faulted)
            {
                AutoCloseFaulted();
                return;
            }
        }

        lastBoundary = boundary;
        prevTickSeconds = seconds;
        prevTickReady = gameplayReady;
        sampled = (frameSeq % stride) == 0;
        ResetFrameCounters();
        FlushIfDue();
    }

    private static void ResetFrameCounters()
    {
        fSendCalls = 0; fSendSelf = 0; fTryCalls = 0; fTrySelf = 0; fRecvCalls = 0; fRecvSelf = 0;
        fNestedSendInRecv = 0; fSkipped = 0; fNet = 0; fOffThread = 0;
    }

    private static void SwitchTo(bool wantOn)
    {
        if (wantOn == on) return;
        if (wantOn)
        {
            string failure;
            if (!PatchAll(out failure))
            {
                MarkFaultText("instrument-install-failed", failure == null ? "patch failed" : failure);
                return;
            }
            Log("MOD-INSTR segment on at " + activeSeconds.ToString("F3", CultureInfo.InvariantCulture) + "s");
        }
        else
        {
            string failure;
            if (!UnpatchAll(out failure))
            {
                MarkFaultText("instrument-unpatch-failed", failure == null ? "unpatch failed" : failure);
                return;
            }
            Log("MOD-INSTR segment off at " + activeSeconds.ToString("F3", CultureInfo.InvariantCulture) + "s");
        }
    }

    private static void SegmentOpen(int index, string state, double fromSeconds)
    {
        Segment segment = new Segment();
        segment.index = index;
        segment.state = state;
        segment.fromSeconds = fromSeconds;
        segment.toSeconds = -1.0;
        segment.frames = 0;
        segments.Add(segment);
        currentSegment = segment;
    }

    private static void SegmentClose(double toSeconds)
    {
        if (currentSegment == null) return;
        currentSegment.toSeconds = toSeconds;
        currentSegment = null;
    }

    // --------------------------------------------------------------------- rows

    private static void WriteRow(int frame, float seconds, double gameplaySeconds, int segment,
        bool instrOn, bool rowSampled, bool boundary, long sendCalls, long sendSelfTicks, long tryCalls,
        long trySelfTicks, long recvCalls, long recvSelfTicks, long nestedTicks, int offThreadCalls, long skippedCalls)
    {
        if (writer == null) return;
        if (rows >= maxRows)
        {
            dropped++;
            return;
        }
        rowBuilder.Length = 0;
        rowBuilder.Append(frame.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(((double)seconds).ToString("F3", CultureInfo.InvariantCulture)).Append('\t')
            .Append(gameplaySeconds.ToString("F3", CultureInfo.InvariantCulture)).Append('\t')
            .Append(roleName).Append('\t')
            .Append(segment.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(instrOn ? "1" : "0").Append('\t')
            .Append(rowSampled ? "1" : "0").Append('\t')
            .Append(sendCalls.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(Us(sendSelfTicks)).Append('\t')
            .Append(tryCalls.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(Us(trySelfTicks)).Append('\t')
            .Append(recvCalls.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(Us(recvSelfTicks)).Append('\t')
            .Append(Us(nestedTicks)).Append('\t')
            .Append(offThreadCalls.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(skippedCalls.ToString(CultureInfo.InvariantCulture)).Append('\t')
            .Append(boundary ? "1" : "0");
        writer.WriteLine(rowBuilder.ToString());
        rows++;
        if (firstFrame < 0) firstFrame = frame;
        lastFrame = frame;
        if (instrOn) onFrames++; else offFrames++;
        if (boundary) boundaryFrames++;
    }

    private static string Us(long ticks)
    {
        return (ticks * usPerTick).ToString("F3", CultureInfo.InvariantCulture);
    }

    private static void FlushIfDue()
    {
        if (writer == null) return;
        long now = NowMs();
        if (now - lastFlushMs >= 1000L)
        {
            try { writer.Flush(); } catch (Exception) { }
            lastFlushMs = now;
        }
    }

    private static void FlushWriter()
    {
        if (writer == null) return;
        try { writer.Flush(); } catch (Exception) { }
    }

    private static void CloseWriter()
    {
        if (writer == null) return;
        try { writer.Dispose(); } catch (Exception) { }
        writer = null;
    }

    // -------------------------------------------------------------------- close

    // 正常关闭：探针 Finish 调用（etg-test-lab/offline/Infrastructure/RealPlayProbe.cs:1229 之后）。幂等。
    public static void Close(string reason)
    {
        if (!installed || closed) return;
        try
        {
            bool unpatchOk = true;
            if (harmony != null)
            {
                string failure;
                if (!UnpatchAll(out failure)) { unpatchOk = false; uninstalledAtClose = false; }
            }
            on = false;
            SegmentClose(activeSeconds);
            FlushWriter();
            string text;
            string status;
            string why;
            if (!unpatchOk)
            {
                status = "UNCOVERED";
                why = "instrument-unpatch-failed";
                text = "UNCOVERED(instrument-unpatch-failed)";
            }
            else if (faulted)
            {
                status = "UNCOVERED";
                why = faultReason == null ? "instrument-exception" : faultReason;
                text = "UNCOVERED(" + why + ")";
            }
            else
            {
                status = "COLLECTED";
                text = "COLLECTED";
                why = null;
            }
            WriteStatus(status, text, why, reason);
        }
        catch (Exception e)
        {
            MarkFaultText("instrument-exception", Describe(e));
            TryWriteFaultStatus(reason);
        }
        finally
        {
            CloseWriter();
            closed = true;
            installed = false;
        }
    }

    private static void AutoCloseFaulted()
    {
        try
        {
            on = false;
            string failure;
            if (harmony != null && !UnpatchAllInternal(out failure))
            {
                uninstalledAtClose = false;
                faultReason = "instrument-unpatch-failed";
            }
            SegmentClose(activeSeconds);
            FlushWriter();
            string why = faultReason == null ? "instrument-exception" : faultReason;
            WriteStatus("UNCOVERED", "UNCOVERED(" + why + ")", why, "fault-auto-close");
        }
        catch (Exception e)
        {
            faultMessage = Describe(e);
        }
        finally
        {
            CloseWriter();
            closed = true;
            installed = false;
        }
    }

    private static void TryWriteFaultStatus(string closeReason)
    {
        try
        {
            string why = faultReason == null ? "instrument-exception" : faultReason;
            WriteStatus("UNCOVERED", "UNCOVERED(" + why + ")", why, closeReason);
        }
        catch (Exception) { }
    }

    private static void MarkFaultText(string reason, string message)
    {
        faulted = true;
        faultReason = reason;
        faultCount++;
        faultMessage = reason + ": " + (message == null ? "unknown" : message);
    }

    // ------------------------------------------------------------------- status

    private static void WriteStatus(string status, string statusText, string reason, string closeReason)
    {
        if (statusPath == null) return;
        try
        {
            statusBuilder.Length = 0;
            statusBuilder.Append('{');
            statusBuilder.Append("\"schema\":1");
            statusBuilder.Append(",\"instrumented\":").Append(instrumentedFlag ? "true" : "false");
            statusBuilder.Append(",\"productAcceptance\":false");
            statusBuilder.Append(",\"status\":").Append(JsonString(status));
            statusBuilder.Append(",\"statusText\":").Append(JsonString(statusText));
            statusBuilder.Append(",\"reason\":").Append(JsonString(reason));
            statusBuilder.Append(",\"role\":").Append(JsonString(roleName));
            statusBuilder.Append(",\"installAtSeconds\":0.000");
            statusBuilder.Append(",\"firstReadySeconds\":").Append(firstReadySeconds < 0.0 ? "null" : Num(firstReadySeconds));
            statusBuilder.Append(",\"closeReason\":").Append(JsonString(closeReason));
            statusBuilder.Append(",\"env\":{");
            statusBuilder.Append("\"ETGM_MOD_INSTR\":").Append(JsonString(Environment.GetEnvironmentVariable("ETGM_MOD_INSTR")));
            statusBuilder.Append(",\"ETGM_MOD_INSTR_ROLE\":").Append(JsonString(Environment.GetEnvironmentVariable("ETGM_MOD_INSTR_ROLE")));
            statusBuilder.Append(",\"ETGM_MOD_INSTR_SEGMENT_SECONDS\":").Append(JsonString(Environment.GetEnvironmentVariable("ETGM_MOD_INSTR_SEGMENT_SECONDS")));
            statusBuilder.Append(",\"ETGM_MOD_INSTR_STRIDE\":").Append(JsonString(Environment.GetEnvironmentVariable("ETGM_MOD_INSTR_STRIDE")));
            statusBuilder.Append(",\"samplingRate\":").Append(Num(1.0 / stride));
            statusBuilder.Append('}');
            statusBuilder.Append(",\"targets\":{");
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) statusBuilder.Append(',');
                statusBuilder.Append(JsonString(targetNames[i])).Append(":{");
                statusBuilder.Append("\"found\":").Append(targetFound[i] ? "true" : "false");
                statusBuilder.Append(",\"signature\":").Append(JsonString(targetSignatures[i]));
                statusBuilder.Append(",\"detail\":").Append(JsonString(targetDetail[i]));
                statusBuilder.Append('}');
            }
            statusBuilder.Append('}');
            statusBuilder.Append(",\"patches\":{\"installed\":").Append(patchesInstalledCount.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"failed\":[");
            for (int i = 0; i < patchFailures.Count; i++)
            {
                if (i > 0) statusBuilder.Append(',');
                statusBuilder.Append(JsonString(patchFailures[i]));
            }
            statusBuilder.Append("],\"uninstalledAtClose\":").Append(uninstalledAtClose ? "true" : "false");
            statusBuilder.Append('}');
            statusBuilder.Append(",\"segments\":[");
            for (int i = 0; i < segments.Count; i++)
            {
                Segment segment = segments[i];
                if (i > 0) statusBuilder.Append(',');
                statusBuilder.Append("{\"index\":").Append(segment.index.ToString(CultureInfo.InvariantCulture));
                statusBuilder.Append(",\"state\":").Append(JsonString(segment.state));
                statusBuilder.Append(",\"fromSeconds\":").Append(Num(segment.fromSeconds));
                statusBuilder.Append(",\"toSeconds\":").Append(segment.toSeconds < 0.0 ? "null" : Num(segment.toSeconds));
                statusBuilder.Append(",\"frames\":").Append(segment.frames.ToString(CultureInfo.InvariantCulture));
                statusBuilder.Append('}');
            }
            statusBuilder.Append(']');
            statusBuilder.Append(",\"frames\":{\"rows\":").Append(rows.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"firstFrame\":").Append(firstFrame.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"lastFrame\":").Append(lastFrame.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"onFrames\":").Append(onFrames.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"offFrames\":").Append(offFrames.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"boundaryFrames\":").Append(boundaryFrames.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"dropped\":").Append(dropped.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append('}');
            statusBuilder.Append(",\"calls\":{\"send\":").Append(cSendCalls.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"trySend\":").Append(cTryCalls.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"recv\":").Append(cRecvCalls.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"directTrySend\":").Append(cDirectTrySend.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"offThread\":").Append(cOffThread.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"skippedByStride\":").Append(cSkipped.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append('}');
            statusBuilder.Append(",\"faults\":{\"count\":").Append(faultCount.ToString(CultureInfo.InvariantCulture));
            statusBuilder.Append(",\"lastMessage\":").Append(JsonString(faultMessage)).Append('}');
            statusBuilder.Append(",\"coverage\":[");
            statusBuilder.Append("{\"metric\":\"netMs\",\"status\":\"COVERED\"},");
            statusBuilder.Append("{\"metric\":\"allocBytes\",\"status\":\"REUSED-EXISTING\"},");
            statusBuilder.Append("{\"metric\":\"serialization\",\"status\":\"UNCOVERED\",\"reason\":\"out-of-scope-phase0\"},");
            statusBuilder.Append("{\"metric\":\"lockWaitMs\",\"status\":\"UNCOVERED\",\"reason\":\"deferred-by-lead\"}");
            statusBuilder.Append(']');
            statusBuilder.Append('}');
            File.WriteAllText(statusPath, statusBuilder.ToString(), new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Log("MOD-INSTR status-write-failed " + Describe(e));
        }
    }

    private static string Num(double value)
    {
        return value.ToString("0.000", CultureInfo.InvariantCulture);
    }

    private static string JsonString(string value)
    {
        if (value == null) return "null";
        StringBuilder text = new StringBuilder(value.Length + 2);
        text.Append('"');
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\b': text.Append("\\b"); break;
                case '\f': text.Append("\\f"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }
        text.Append('"');
        return text.ToString();
    }

    // ------------------------------------------------------------------ helpers

    private static bool TryParseEnvInt(string name, int fallback, int min, int max, out int value)
    {
        value = fallback;
        string raw = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrEmpty(raw)) return true;
        int parsed;
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return false;
        if (parsed < min || parsed > max) return false;
        value = parsed;
        return true;
    }

    private static long NowMs()
    {
        return System.Diagnostics.Stopwatch.GetTimestamp() * 1000L / System.Diagnostics.Stopwatch.Frequency;
    }

    private static string Describe(Exception e)
    {
        return e.GetType().Name + ": " + e.Message;
    }

    private static void Log(string text)
    {
        if (logSink == null) return;
        try { logSink(text); }
        catch (Exception) { }
    }

    // -------------------------------------------------------- offline test hooks
    // 只供 etg-test-lab/offline/Gameplay/ModInstrumentationTests.cs 使用；产品运行时不调用。

    internal static void TestReset()
    {
        try
        {
            if (installed || writer != null || harmony != null) Close("test-reset");
        }
        catch (Exception) { }
        if (writer != null)
        {
            try { writer.Dispose(); } catch (Exception) { }
            writer = null;
        }
        if (harmony != null)
        {
            try { Harmony.UnpatchID(HarmonyId); } catch (Exception) { }
            harmony = null;
        }
        installed = false; on = false; closed = false; enabledEver = false; instrumentedFlag = false;
        patchesInstalledCount = 0; uninstalledAtClose = true;
        faulted = false; faultCount = 0; faultMessage = null; faultReason = null;
        depth = 0; suppressed = 0; depthOverflow = 0; unbalancedSpans = 0;
        fSendCalls = fSendSelf = fTryCalls = fTrySelf = fRecvCalls = fRecvSelf = 0;
        fNestedSendInRecv = fSkipped = fNet = 0; fOffThread = 0;
        cSendCalls = cTryCalls = cRecvCalls = cDirectTrySend = cSkipped = cNestedSendInRecv = cNet = 0;
        cSendSelf = cTrySelf = cRecvSelf = 0; cOffThread = 0;
        rows = 0; dropped = 0; firstFrame = -1; lastFrame = -1; onFrames = 0; offFrames = 0; boundaryFrames = 0;
        frameSeq = 0; segmentIndex = 0;
        activeSeconds = 0.0; prevTickSeconds = -1.0; firstReadySeconds = -1.0; prevTickReady = false; lastBoundary = false;
        segments.Clear(); currentSegment = null;
        roleName = "B"; segmentSeconds = DefaultSegmentSeconds; stride = DefaultStride; maxRows = DefaultMaxRows;
        sampled = true; TestSuspendSegments = false; TestThrowOnEnter = false;
        outputDirectory = null; statusPath = null; logSink = null; pluginType = null;
        for (int i = 0; i < 3; i++)
        {
            targetMethods[i] = null; targetFound[i] = false; targetSignatures[i] = null; targetDetail[i] = null;
        }
        patchFailures.Clear();
        mainThread = Thread.CurrentThread;
    }

    // 与 Enable 相同，但跳过 env 门（离线用例显式给定 segment/stride）。返回是否启用成功。
    internal static bool TestEnableStub(Type pluginTypeArg, string directory, int segmentValue, int strideValue)
    {
        if (installed || enabledEver) return false;
        pluginType = pluginTypeArg;
        outputDirectory = directory;
        statusPath = Path.Combine(directory, "mod-instr-status.json");
        segmentSeconds = segmentValue;
        stride = strideValue;
        Enable();
        return installed;
    }

    // 合成计数模式：不装 patch、不开文件，只允许 TestEnter/TestExit 注入。
    internal static void TestBeginSynthetic()
    {
        installed = true; on = true; closed = false; enabledEver = true;
        mainThread = Thread.CurrentThread; sampled = true; depth = 0; suppressed = 0;
    }

    internal static bool TestActivatePatches()
    {
        if (harmony == null) return false;
        string failure;
        return PatchAll(out failure);
    }

    internal static void TestEnter(int bucket, long at) { EnterSpan(bucket, at); }
    internal static void TestExit(long at) { ExitSpan(at); }
    internal static void TestSetMaxRows(int value) { maxRows = value; }
    internal static void TestSetSampled(bool value) { sampled = value; }

    internal static bool OnForTest { get { return on; } }
    internal static bool ClosedForTest { get { return closed; } }
    internal static int SegmentIndexForTest { get { return segmentIndex; } }
    internal static double ActiveSecondsForTest { get { return activeSeconds; } }
    internal static int RowsForTest { get { return rows; } }
    internal static int DroppedForTest { get { return dropped; } }
    internal static int BoundaryFramesForTest { get { return boundaryFrames; } }
    internal static int FaultCountForTest { get { return faultCount; } }
    internal static long NetTicksForTest { get { return cNet; } }
    internal static long BucketSelfTicksForTest(int bucket)
    {
        if (bucket == BucketSend) return cSendSelf;
        if (bucket == BucketTrySend) return cTrySelf;
        if (bucket == BucketRecv) return cRecvSelf;
        return 0L;
    }
    internal static int DirectTrySendForTest { get { return (int)cDirectTrySend; } }
    internal static long SendCallsForTest { get { return cSendCalls; } }
    internal static long TrySendCallsForTest { get { return cTryCalls; } }
    internal static long RecvCallsForTest { get { return cRecvCalls; } }
    internal static int OffThreadForTest { get { return cOffThread; } }
    internal static long SkippedForTest { get { return cSkipped; } }
    internal static int DepthOverflowForTest { get { return depthOverflow; } }
    internal static int UnbalancedForTest { get { return unbalancedSpans; } }
    internal static string StatusPathForTest { get { return statusPath; } }
    internal static string TsvHeaderForTest { get { return TsvHeader; } }
}
