using System;
using System.IO;
using System.Threading;
using HarmonyLib;
using UnityEngine;

public static class RealPlayTickSpans
{
    private struct TickSpan
    {
        public int frame, group, gc0Start, gc0End;
        public long startTicks, endTicks, usedStart, usedEnd;
    }

    private static TickSpan[] spans;
    private static string[] names;
    private static string directory;
    private static int firstFrame, frameCount, spanCount, dropped, mainThread, offThread;
    private static TickSpan worldStart, tailStart;
    private static Harmony hooks;

    public static void Begin(int first, int frames, string output, Type pluginType)
    {
        if (Environment.GetEnvironmentVariable("ETGM_NATIVE_TICK_SPANS") != "1") return;
        firstFrame = first;
        frameCount = frames;
        directory = output;
        spans = new TickSpan[frames * 39];
        spanCount = dropped = offThread = 0;
        mainThread = Thread.CurrentThread.ManagedThreadId;
        names = new string[39];
        string[] worldNames = (string[])AccessTools.Field(pluginType, "worldSlotNames").GetValue(null);
        string[] tickNames = (string[])AccessTools.Field(pluginType, "tickSectionNames").GetValue(null);
        Array.Copy(worldNames, 0, names, 0, 18);
        Array.Copy(tickNames, 14, names, 18, 21);
        hooks = new Harmony("com.local.etg.realplay.tickspans");
        hooks.Patch(AccessTools.Method(pluginType, "WorldTickSectionBegin", Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(RealPlayTickSpans), "WorldBegin"));
        hooks.Patch(AccessTools.Method(pluginType, "WorldTickSectionEnd", new Type[] { typeof(int), typeof(long) }),
            postfix: new HarmonyMethod(typeof(RealPlayTickSpans), "WorldEnd"));
        hooks.Patch(AccessTools.Method(pluginType, "TickSectionBegin", new Type[] { typeof(long).MakeByRefType() }),
            postfix: new HarmonyMethod(typeof(RealPlayTickSpans), "TailBegin"));
        hooks.Patch(AccessTools.Method(pluginType, "TickSectionEnd", new Type[] { typeof(int), typeof(long), typeof(long) }),
            postfix: new HarmonyMethod(typeof(RealPlayTickSpans), "TailEnd"));
    }

    private static TickSpan Start()
    {
        TickSpan point = new TickSpan();
        if (Thread.CurrentThread.ManagedThreadId != mainThread)
        {
            offThread++;
            return point;
        }
        point.frame = Time.frameCount;
        point.usedStart = GC.GetTotalMemory(false);
        point.gc0Start = GC.CollectionCount(0);
        point.startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        return point;
    }

    private static void WorldBegin() { worldStart = Start(); }
    private static void TailBegin() { tailStart = Start(); }
    private static void WorldEnd(int slot) { End(worldStart, slot); }
    private static void TailEnd(int slot)
    {
        if (slot >= 14 && slot < 35) End(tailStart, slot + 4);
    }

    private static void End(TickSpan span, int group)
    {
        long endTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        if (span.startTicks == 0 || span.frame < firstFrame || span.frame >= firstFrame + frameCount) return;
        span.endTicks = endTicks;
        span.usedEnd = GC.GetTotalMemory(false);
        span.gc0End = GC.CollectionCount(0);
        span.group = group;
        if (spanCount == spans.Length) dropped++;
        else spans[spanCount++] = span;
    }

    public static void Close()
    {
        if (spans == null) return;
        hooks.UnpatchSelf();
        using (StreamWriter writer = new StreamWriter(Path.Combine(directory, "tick-spans.tsv")))
        {
            writer.WriteLine("frame\tgroup\tstartTicks\tendTicks\tusedStart\tusedEnd\tgc0Start\tgc0End");
            for (int index = 0; index < spanCount; index++)
            {
                TickSpan span = spans[index];
                writer.WriteLine(span.frame + "\t" + span.group + "\t" + span.startTicks + "\t" + span.endTicks
                    + "\t" + span.usedStart + "\t" + span.usedEnd + "\t" + span.gc0Start + "\t" + span.gc0End);
            }
        }
        File.WriteAllText(Path.Combine(directory, "tick-spans-status.json"), "{\"status\":\"RECORDED\",\"firstFrame\":"
            + firstFrame + ",\"frames\":" + frameCount + ",\"clockFrequency\":" + System.Diagnostics.Stopwatch.Frequency
            + ",\"spans\":" + spanCount + ",\"dropped\":" + dropped + ",\"offThread\":" + offThread
            + ",\"groups\":[\"" + string.Join("\",\"", names) + "\"],\"scope\":\"wrapper-inclusive-QPC-global-net-used-not-allocated\"}");
        spans = null;
    }
}
