using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using HarmonyLib;
using UnityEngine;

public static class RealPlayRecoveryTrace
{
    internal const string HarmonyId = "com.local.etg.realplay.recoverytrace";
    internal const string FrameHeader = "frame\tpreviousFrame\tstartTicks\tendTicks\tloadingStart\tloadingEnd\theapStart\theapEnd\tgc0Start\tgc0End\tgc1Start\tgc1End\tgc2Start\tgc2End\tobserverTicks\tobserverNetHeap\tobserverGc0\tobserverGc1\tobserverGc2\tdroppedSpans\tclientStart\tclientEnd";
    internal const string SpanHeader = "span\tparent\tmethod\tframe\tstartTicks\tendTicks\theapStart\theapEnd\tgc0Start\tgc0End\tgc1Start\tgc1End\tgc2Start\tgc2End\tfault\tisClient\tresult";
    private const int MaxPendingSpans = 1024;
    private const int MaxFrameRows = 200000;
    private const int MaxSpanRows = 1000000;
    public static bool On { get; private set; }

    private struct Point
    {
        internal long Ticks, Heap;
        internal int Gc0, Gc1, Gc2;
    }

    private struct SpanState
    {
        internal bool Sampled, IsClient;
        internal long Id, Parent;
        internal int Method, Frame;
        internal Point Start;
        internal int ChallengeInstanceBefore;
    }

    private struct SpanSample
    {
        internal SpanState State;
        internal Point End;
        internal bool Fault;
        internal int Result;
        internal int ChallengeInstanceAfter;
    }

    private static string output, roleName;
    private static Action<string> logSink;
    private static Harmony harmony;
    private static Func<bool> clientState;
    private static StreamWriter frames, spans;
    private static Dictionary<MethodBase, int> targets;
    private static SpanSample[] pending;
    private static int pendingCount, mainThread, frameRows, spanRows, droppedFrames;
    private static bool captureDetail, challengeDetail, instanceAnchor;
    private static FieldInfo challengeInstanceField;
    private static long nextSpan, activeSpan, droppedSpans, droppedAtLastMark, offThreadCalls;
    private static Point previous, previousOutputEnd;
    private static int previousFrame;
    private static bool hasPrevious, previousLoading, previousClient;
    private static long lastFlush;
    private static readonly CultureInfo Format = CultureInfo.InvariantCulture;

    public static void Install(Type productType, string directory, string role, Action<string> log)
    {
        if (Environment.GetEnvironmentVariable("ETGM_RECOVERY_TRACE") != "1") return;
        output = directory;
        roleName = role;
        logSink = log;
        captureDetail = Environment.GetEnvironmentVariable("ETGM_RECOVERY_CAPTURE_DETAIL") == "1";
        challengeDetail = captureDetail && Environment.GetEnvironmentVariable("ETGM_RECOVERY_CHALLENGE_DETAIL") == "1";
        instanceAnchor = challengeDetail && Environment.GetEnvironmentVariable("ETGM_RECOVERY_INSTANCE_ANCHOR") == "1";
        if (instanceAnchor) challengeInstanceField = typeof(ChallengeManager).GetField("m_instance", BindingFlags.NonPublic | BindingFlags.Static);
        string[] names = { "TickClientRecovery", "PersistClientRecovery", "CaptureClientJournal",
            "EncodeClientJournal", captureDetail ? "CaptureRecoveryInventory" : "WriteRecoveryFile",
            challengeDetail ? "get_ChallengeModeType" : captureDetail ? "CaptureRecoveryEquipment" : "PackRecoveryFile" };
        targets = new Dictionary<MethodBase, int>();
        MethodInfo[] methods = new MethodInfo[names.Length];
        BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        Type journalType = productType.GetNestedType("ClientRecoveryJournal", BindingFlags.NonPublic);
        if (journalType == null) throw new MissingMemberException(productType.FullName, "ClientRecoveryJournal");
        Type inventoryType = captureDetail ? productType.GetNestedType("RecoveryInventory", BindingFlags.NonPublic) : null;
        Type equipmentType = captureDetail ? productType.GetNestedType("RecoveryEquipment", BindingFlags.NonPublic) : null;
        Type[][] signatures = { new Type[] { typeof(float) }, Type.EmptyTypes, Type.EmptyTypes,
            new Type[] { journalType }, captureDetail ? new Type[] { typeof(PlayerController) } : new Type[] { typeof(string), typeof(byte), typeof(byte[]) },
            challengeDetail ? Type.EmptyTypes : captureDetail ? new Type[] { typeof(PickupObject) } : new Type[] { typeof(byte), typeof(byte[]) } };
        Type[] returns = { typeof(void), typeof(bool), journalType, typeof(byte[]),
            captureDetail ? inventoryType : typeof(void), challengeDetail ? typeof(ChallengeModeType) : captureDetail ? equipmentType : typeof(byte[]) };
        for (int index = 0; index < names.Length; index++)
        {
            Type owner = challengeDetail && index == 5 ? typeof(ChallengeManager) : productType;
            methods[index] = owner.GetMethod(names[index], flags, null, signatures[index], null);
            if (methods[index] == null) throw new MissingMethodException(productType.FullName, names[index]);
            if (methods[index].ReturnType != returns[index]) throw new InvalidOperationException("Recovery trace return type: " + names[index]);
            targets.Add(methods[index], index);
        }
        object product = productType.GetField("Instance", flags).GetValue(null);
        MethodInfo clientGetter = productType.GetProperty("IsClient", flags).GetGetMethod(true);
        clientState = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), product, clientGetter);
        pending = new SpanSample[MaxPendingSpans];
        frames = new StreamWriter(new FileStream(Path.Combine(directory, "recovery-frames.tsv"), FileMode.CreateNew), new UTF8Encoding(false), 65536);
        spans = new StreamWriter(new FileStream(Path.Combine(directory, "recovery-spans.tsv"), FileMode.CreateNew), new UTF8Encoding(false), 65536);
        frames.WriteLine(FrameHeader);
        spans.WriteLine(SpanHeader + (instanceAnchor ? "\tchallengeInstanceBefore\tchallengeInstanceAfter" : ""));
        frames.Flush();
        spans.Flush();
        mainThread = Thread.CurrentThread.ManagedThreadId;
        harmony = new Harmony(HarmonyId);
        MethodInfo prefix = typeof(RealPlayRecoveryTrace).GetMethod("Enter", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo finalizer = typeof(RealPlayRecoveryTrace).GetMethod("Leave", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo persistFinalizer = typeof(RealPlayRecoveryTrace).GetMethod("LeavePersist", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo challengeFinalizer = typeof(RealPlayRecoveryTrace).GetMethod("LeaveChallenge", BindingFlags.NonPublic | BindingFlags.Static);
        try
        {
            for (int index = 0; index < methods.Length; index++)
                harmony.Patch(methods[index], prefix: new HarmonyMethod(prefix),
                    finalizer: new HarmonyMethod(index == 1 ? persistFinalizer : challengeDetail && index == 5 ? challengeFinalizer : finalizer));
        }
        catch
        {
            harmony.UnpatchSelf();
            frames.Dispose();
            spans.Dispose();
            throw;
        }
        On = true;
        lastFlush = Stopwatch.GetTimestamp();
        StringBuilder methodMap = new StringBuilder("method\tname\n");
        for (int index = 0; index < names.Length; index++) methodMap.Append(index).Append('\t').Append(names[index]).Append('\n');
        File.WriteAllText(Path.Combine(directory, "recovery-methods.tsv"), methodMap.ToString(), new UTF8Encoding(false));
        WriteStatus("installed");
        logSink("RECOVERY-TRACE installed methods=6 mode=" + (captureDetail ? "capture-detail" : "diagnostic") + " netHeapNotAllocatedBytes=1");
    }

    private static Point Capture()
    {
        Point point;
        point.Heap = GC.GetTotalMemory(false);
        point.Gc0 = GC.CollectionCount(0);
        point.Gc1 = GC.CollectionCount(1);
        point.Gc2 = GC.CollectionCount(2);
        point.Ticks = Stopwatch.GetTimestamp();
        return point;
    }

    private static void Enter(MethodBase __originalMethod, out SpanState __state)
    {
        __state = default(SpanState);
        if (!On) return;
        if (Thread.CurrentThread.ManagedThreadId != mainThread)
        {
            Interlocked.Increment(ref offThreadCalls);
            return;
        }
        __state.Id = ++nextSpan;
        __state.Parent = activeSpan;
        __state.Method = targets[__originalMethod];
        __state.Frame = Time.frameCount;
        __state.IsClient = clientState();
        __state.ChallengeInstanceBefore = instanceAnchor && __state.Method == 5
            ? ((ChallengeManager)challengeInstanceField.GetValue(null) == null ? 0 : 1) : -1;
        __state.Start = Capture();
        __state.Sampled = true;
        activeSpan = __state.Id;
    }

    private static Exception Leave(Exception __exception, SpanState __state)
    {
        if (__state.Sampled) Complete(__state, __exception != null, -1);
        return __exception;
    }

    private static Exception LeavePersist(Exception __exception, SpanState __state, bool __result)
    {
        if (__state.Sampled) Complete(__state, __exception != null, __exception == null ? (__result ? 1 : 0) : -1);
        return __exception;
    }

    private static Exception LeaveChallenge(Exception __exception, SpanState __state, ChallengeModeType __result)
    {
        if (__state.Sampled) Complete(__state, __exception != null, __exception == null ? (int)__result : -1);
        return __exception;
    }

    private static void Complete(SpanState state, bool fault, int result)
    {
        Point end = Capture();
        int instanceAfter = instanceAnchor && state.Method == 5
            ? ((ChallengeManager)challengeInstanceField.GetValue(null) == null ? 0 : 1) : -1;
        activeSpan = state.Parent;
        if (pendingCount == MaxPendingSpans || spanRows + pendingCount == MaxSpanRows) droppedSpans++;
        else
        {
            pending[pendingCount].State = state;
            pending[pendingCount].End = end;
            pending[pendingCount].Fault = fault;
            pending[pendingCount].Result = result;
            pending[pendingCount].ChallengeInstanceAfter = instanceAfter;
            pendingCount++;
        }
    }

    public static void MarkLate(int frame, bool loading)
    {
        if (!On) return;
        bool isClient = clientState();
        Point current = Capture();
        if (hasPrevious)
        {
            if (frameRows == MaxFrameRows) droppedFrames++;
            else
            {
                frames.WriteLine(string.Join("\t", new string[] {
                    frame.ToString(Format), previousFrame.ToString(Format), previous.Ticks.ToString(Format), current.Ticks.ToString(Format),
                    previousLoading ? "1" : "0", loading ? "1" : "0", previous.Heap.ToString(Format), current.Heap.ToString(Format),
                    previous.Gc0.ToString(Format), current.Gc0.ToString(Format), previous.Gc1.ToString(Format), current.Gc1.ToString(Format),
                    previous.Gc2.ToString(Format), current.Gc2.ToString(Format),
                    (previousOutputEnd.Ticks - previous.Ticks).ToString(Format), (previousOutputEnd.Heap - previous.Heap).ToString(Format),
                    (previousOutputEnd.Gc0 - previous.Gc0).ToString(Format), (previousOutputEnd.Gc1 - previous.Gc1).ToString(Format),
                    (previousOutputEnd.Gc2 - previous.Gc2).ToString(Format), (droppedSpans - droppedAtLastMark).ToString(Format),
                    previousClient ? "1" : "0", isClient ? "1" : "0" }));
                frameRows++;
            }
        }
        DrainSpans();
        if (current.Ticks - lastFlush >= 2 * Stopwatch.Frequency)
        {
            frames.Flush();
            spans.Flush();
            lastFlush = current.Ticks;
        }
        previous = current;
        previousFrame = frame;
        previousLoading = loading;
        previousClient = isClient;
        hasPrevious = true;
        droppedAtLastMark = droppedSpans;
        previousOutputEnd = Capture();
    }

    private static void DrainSpans()
    {
        for (int index = 0; index < pendingCount; index++)
        {
            SpanSample sample = pending[index];
            SpanState state = sample.State;
            spans.WriteLine(string.Join("\t", new string[] {
                state.Id.ToString(Format), state.Parent.ToString(Format), state.Method.ToString(Format), state.Frame.ToString(Format),
                state.Start.Ticks.ToString(Format), sample.End.Ticks.ToString(Format), state.Start.Heap.ToString(Format), sample.End.Heap.ToString(Format),
                state.Start.Gc0.ToString(Format), sample.End.Gc0.ToString(Format), state.Start.Gc1.ToString(Format), sample.End.Gc1.ToString(Format),
                state.Start.Gc2.ToString(Format), sample.End.Gc2.ToString(Format), sample.Fault ? "1" : "0",
                state.IsClient ? "1" : "0", sample.Result.ToString(Format) })
                + (instanceAnchor ? "\t" + state.ChallengeInstanceBefore + "\t" + sample.ChallengeInstanceAfter : ""));
            spanRows++;
        }
        pendingCount = 0;
    }

    private static void WriteStatus(string state)
    {
        string text = "{\"state\":\"" + state + "\",\"role\":\"" + roleName
            + "\",\"stopwatchFrequency\":" + Stopwatch.Frequency.ToString(Format)
            + ",\"methods\":" + targets.Count.ToString(Format)
            + ",\"captureDetailRequested\":" + (captureDetail ? "true" : "false")
            + ",\"challengeDetailRequested\":" + (challengeDetail ? "true" : "false")
            + ",\"instanceAnchorRequested\":" + (instanceAnchor ? "true" : "false")
            + ",\"frameRows\":" + frameRows.ToString(Format) + ",\"spanRows\":" + spanRows.ToString(Format)
            + ",\"droppedFrames\":" + droppedFrames.ToString(Format) + ",\"droppedSpans\":" + droppedSpans.ToString(Format)
            + ",\"offThreadCalls\":" + offThreadCalls.ToString(Format)
            + ",\"activeSpan\":" + activeSpan.ToString(Format)
            + ",\"heapMetric\":\"process-net-used-not-allocated-bytes\",\"frameBoundary\":\"adjacent-recovery-Late-mark\"}";
        File.WriteAllText(Path.Combine(output, "recovery-trace-status.json"), text, new UTF8Encoding(false));
    }

    public static void Close()
    {
        if (!On) return;
        On = false;
        harmony.UnpatchSelf();
        DrainSpans();
        frames.Dispose();
        spans.Dispose();
        WriteStatus("closed");
        logSink("RECOVERY-TRACE closed frames=" + frameRows + " spans=" + spanRows
            + " droppedFrames=" + droppedFrames + " droppedSpans=" + droppedSpans + " offThread=" + offThreadCalls);
    }
}
