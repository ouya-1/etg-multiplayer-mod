// tests/RealPlayFrameLedger.cs  (#272 M1, tests-only; ETGM_PROBE_FRAME_LEDGER=1, default OFF)
// 帧相位 GC 账本。口径见 build/lane-272-a1/hephaestus/DRAFT-272-phase4-hephaestus.md 2.1/2.10。
// C1: heap 值只进恒等式（U0h/Ah/U1h/Rh/L0h/P0h/P1h/Bh/L1h），时刻只做顺序断言（tU0/tA/tU1/tR/tL0/tP0/tP1/tB/tL1）。
// C2: 排序后相邻锚点分区；probe 在插件 LateUpdate 之后是合法结果（probeInPostUpd=0）。
// C3: J5a = 块级残差门（<=4KB）；J5b = 方法级残差（由 T2 提供分子）。
// C6: allocMarkD/allocMarkLate 在下一帧 U0 读取并归属上一帧；CSV 行按归属帧写。
// J8: 量化判定需 >=2 个容量台阶；单台阶只记 CONSTANT-STEP。
// off 时：不 AddComponent、不开文件、不装 Harmony、不读产品字段、不打日志。
using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

[DefaultExecutionOrder(-32000)]
public sealed class FrameLedgerFirst : MonoBehaviour
{
    private void FixedUpdate() { RealPlayFrameLedger.MarkFixedFirst(); }
    private void Update() { RealPlayFrameLedger.MarkUpdateFirst(); }
    private void LateUpdate() { RealPlayFrameLedger.MarkLateFirst(); }
}

[DefaultExecutionOrder(32000)]
public sealed class FrameLedgerLast : MonoBehaviour
{
    private void FixedUpdate() { RealPlayFrameLedger.MarkFixedLast(); }
    private void Update() { RealPlayFrameLedger.MarkUpdateLast(); }
    private void LateUpdate() { RealPlayFrameLedger.MarkLateLast(); }
}

public sealed class RealPlayFrameLedger
{
    internal static bool On;
    private const long ShapeUnit = 15360000L;
    private const long ResidualLimit = 4096L;
    private const int FlushEveryMs = 1000;
    private const int MaxRows = 200000;

    // 本帧锚点（heap 与时刻分开命名，C1）
    internal static long U0h, U1h, Rh, L0h, P0h, P1h, L1h;
    internal static double tU0, tU1, tR, tL0, tP0, tP1, tL1;
    internal static double tB;                       // 产品 allocTLate 的时刻（上一帧归属）
    internal static long capAtLateFirst, capU0, capU1, capL1;
    // FixedUpdate 控制块（不进恒等式/分母）
    private static long fxFirstAt, fxFirstUsed, fxConsumedAt, fxSumUsed;
    private static int fxSteps, fxAnomaly;
    private static bool fxFirstSeen;
    // 上一帧待结算（C6）
    private static bool pending;
    private static int pendFrame, pendGc0;
    private static float pendFrameMs;
    private static long pendP0at, pendP0used, pendP0cap, pendP1at, pendP1used, pendP1cap;
    private static long[] pendChunk = new long[10];
    private static long pendU0h, pendU1h, pendRh, pendL0h, pendL1h;
    private static double pendTU0, pendTU1, pendTR, pendTL0, pendTL1;
    private static int pendFxSteps, pendFxAnomaly;
    private static float pendTickSec;
    private static long probeInHeapFlag = -1L;
    private static double clockOffset;
    private static bool clockCalibrated;

    private static StreamWriter writer;
    private static StringBuilder row = new StringBuilder(1200);
    private static string statusPath;
    private static int rows, dropped, orderViolations, negFrames, invalidFrames;
    private static long lastFlushMs;
    private static bool capAvailable = true;
    private static long prevL1h = -1L;
    private static int lastGc0;
    private static float lastTick;
    private static float reportAt = -100f;
    // 2s 窗口累加
    private static long wB1, wB2, wB3a, wB3b, wB4, wB5, wFx, wResidual, wPostUpd;
    private static int wFrames, wInvalid, wNeg, wStale, wOrder, wQuantized;
    private static long wT2Bytes;
    private static readonly long[] capSeen = new long[8];
    private static int capSeenCount;
    private static int reportFrames;

    internal static void Install(string directory)
    {
        On = true;
        statusPath = Path.Combine(directory, "frame-heap-ledger-status.json");
        writer = new StreamWriter(Path.Combine(directory, "frame-heap-ledger.csv"), false, new UTF8Encoding(false), 65536);
        writer.AutoFlush = false;
        writer.WriteLine("frame,frameMs,gc0,fxSteps,fxMB,fxAnomaly,Ah_used,Bh_used,U0h,U1h,Rh,L0h,P0h,P1h,L1h,"
            + "b1MB,b2MB,b3aMB,b3bMB,b4MB,b5MB,probeInPostUpd,j5aKB,j5bKB,residualKB,"
            + "tU0,tA,tU1,tR,tL0,tP0,tP1,tB,tL1,"
            + "capU0,capU1,capL0,capP0,capP1,capL1,k,quant,flags,C1,C2,C3,C4,C5,C6,C7,C8,C9");
        lastFlushMs = NowMs();
        reportAt = Time.unscaledTime;
    }

    private static long NowMs() { return System.Diagnostics.Stopwatch.GetTimestamp() * 1000L / System.Diagnostics.Stopwatch.Frequency; }
    internal static long Tick() { return System.Diagnostics.Stopwatch.GetTimestamp(); }
    private static double Sec(long ticks) { return (double)ticks / System.Diagnostics.Stopwatch.Frequency; }
    private static long Used() { return GC.GetTotalMemory(false); }
    private static long Cap() { try { long c = RealPlayProbe.ProbeHeapSizePublic(); if (c > 0L) return c; } catch (Exception) { } capAvailable = false; return 0L; }

    internal static void MarkUpdateFirst()
    {
        if (!On) return;
        FinalizePrevious();
        pendFrame = Time.frameCount; pendGc0 = GC.CollectionCount(0); pendTickSec = Time.unscaledTime;
        pendChunk = new long[10];
        U0h = Used(); capU0 = Cap(); tU0 = Time.unscaledTime; U1h = 0L; Rh = 0L; L0h = 0L; P0h = 0L; P1h = 0L; L1h = 0L;
        pendU0h = U0h; pendTU0 = tU0;
        pending = true;
    }
    internal static void MarkUpdateLast() { if (!On) return; U1h = Used(); capU1 = Cap(); tU1 = Time.unscaledTime; pendU1h = U1h; pendTU1 = tU1; }
    internal static void MarkCoroBoundary() { if (!On) return; Rh = Used(); tR = Time.unscaledTime; pendRh = Rh; pendTR = tR; }
    internal static void MarkLateFirst() { if (!On) return; L0h = Used(); tL0 = Time.unscaledTime; capAtLateFirst = Cap(); pendL0h = L0h; pendTL0 = tL0; }
    internal static void MarkLateLast() { if (!On) return; L1h = Used(); capL1 = Cap(); tL1 = Time.unscaledTime; pendL1h = L1h; pendTL1 = tL1; }
    internal static void MarkFixedFirst() { if (!On) return; fxFirstAt = Tick(); fxFirstUsed = Used(); fxFirstSeen = true; }
    internal static void MarkFixedLast()
    {
        if (!On) return;
        long at = Tick(), used = Used();
        if (!fxFirstSeen || fxFirstAt <= fxConsumedAt) { fxAnomaly++; fxFirstSeen = false; return; }
        fxConsumedAt = fxFirstAt; long d = used - fxFirstUsed; if (d > 0L) fxSumUsed += d;
        fxSteps++; fxFirstSeen = false;
    }

    // probe 每帧把 P0/P1/chunk 交给账本；行在下一帧 U0 落盘（C6）
    internal static void Capture(long inAt, long inUsed, long inCap, long outAt, long outUsed, long outCap, long[] chunks)
    {
        if (!On) return;
        pendP0at = inAt; pendP0used = inUsed; pendP0cap = inCap;
        pendP1at = outAt; pendP1used = outUsed; pendP1cap = outCap;
        double outSec = (double)outAt / System.Diagnostics.Stopwatch.Frequency;
        if (!clockCalibrated) { clockOffset = Time.unscaledTime - outSec; clockCalibrated = true; }
        P0h = inUsed; tP0 = (double)inAt / System.Diagnostics.Stopwatch.Frequency + clockOffset;
        P1h = outUsed; tP1 = outSec + clockOffset;
        if (chunks != null) for (int i = 0; i < 10 && i < chunks.Length; i++) pendChunk[i] = chunks[i];
        pendFxSteps = fxSteps; pendFxAnomaly = fxAnomaly;
        pendFrameMs = lastTick == 0f ? 0f : (pendP0at * 1000f / (float)System.Diagnostics.Stopwatch.Frequency) - lastTick;
        lastTick = (float)(pendP0at * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        lastGc0 = pendGc0;
    }

    private static void FinalizePrevious()
    {
        if (!pending) return;
        pending = false;
        long ah = RealPlayProbe.ReadPluginLong("allocMarkD");
        long bh = RealPlayProbe.ReadPluginLong("allocMarkLate");
        double ta = RealPlayProbe.ReadPluginFloat("allocTD");
        double tb = RealPlayProbe.ReadPluginFloat("allocTLate");
        tB = tb;
        if (prevL1h >= 0L && pendU0h > 0L && pendU0h < prevL1h) orderViolations++;
        prevL1h = pendL1h;
        // 排序后相邻锚点分区（C2）
        long[] hs = new long[] { pendU1h, pendRh, pendL0h, P0h, P1h };
        double[] ts = new double[] { pendTU1, pendTR, pendTL0, tP0, tP1 };
        string[] labels = new string[] { "b1", "b2", "b3a", "b3b", "b4" };
        long[] outp = new long[5];
        bool outside = false;
        long prevH = ah; double prevT = ta;
        int lastIdx = -1;
        for (int k = 0; k < 5; k++)
        {
            int idx = -1; double best = double.MaxValue;
            for (int i = 0; i < 5; i++) if (ts[i] > prevT && ts[i] < best) { best = ts[i]; idx = i; }
            if (idx < 0) break;
            if (best > tb) { outp[idx] = Clamp0(bh - prevH); outside = true; lastIdx = idx; break; }
            outp[idx] = hs[idx] - prevH; prevH = hs[idx]; prevT = best; lastIdx = idx;
        }
        long probeInPostUpd = (tP0 >= ta && tP0 <= tb) ? 1L : 0L;
        long probeInHeap = (P0h >= ah && P1h <= bh) ? 1L : 0L;
        if (probeInHeap != probeInPostUpd) orderViolations++;   // 只记不一致，不改 INVALID 语义
        probeInHeapFlag = probeInHeap;
        long b5 = outside || lastIdx == 4 && tP1 > tb ? -1L : Clamp0(bh - prevH);
        long sumClamped = Clamp0(outp[0]) + Clamp0(outp[1]) + Clamp0(outp[2]) + Clamp0(outp[3]) + Clamp0(outp[4]) + Clamp0(b5);
        long postUpd = bh - ah;
        long residual = postUpd - sumClamped;
        if (residual > ResidualLimit) invalidFrames++;
        if (outp[0] < 0 || outp[1] < 0 || outp[2] < 0 || outp[3] < 0 || outp[4] < 0) negFrames++;
        bool anchorsAlive = pendU1h > 0L || pendL0h > 0L;
        bool orderBad = pendTU0 > pendTU1 && pendU1h > 0L;
        if (!anchorsAlive || orderBad) invalidFrames++;
        long capSamples = capAtLateFirst != 0L ? capAtLateFirst : 0L;
        double ratio = postUpd / (double)ShapeUnit;
        double kk = Math.Round(ratio);
        bool quantFrame = kk >= 1.0 && Math.Abs(ratio - kk) <= 0.02;
        long j5b = -1L;
        WriteRow(ah, bh, outp, b5, probeInPostUpd, residual, postUpd, ta, tb, kk, quantFrame, j5b, capSamples);
        Accumulate(outp, b5, residual, postUpd, probeInPostUpd, quantFrame, anchorsAlive && !orderBad);
    }

    private static void WriteRow(long ah, long bh, long[] outp, long b5, long probeInPostUpd, long residual,
        long postUpd, double ta, double tb, double kk, bool quantFrame, long j5b, long capLate)
    {
        if (rows >= MaxRows) { dropped++; return; }
        row.Length = 0;
        row.Append(pendFrame).Append(',').Append(pendFrameMs.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(lastGc0).Append(',').Append(pendFxSteps).Append(',').Append(MB(fxSumUsed)).Append(',').Append(pendFxAnomaly).Append(',')
           .Append(ah).Append(',').Append(bh).Append(',').Append(pendU0h).Append(',').Append(pendU1h).Append(',')
           .Append(pendRh).Append(',').Append(pendL0h).Append(',').Append(P0h).Append(',').Append(P1h).Append(',').Append(pendL1h).Append(',')
           .Append(MB(outp[0])).Append(',').Append(MB(outp[1])).Append(',').Append(MB(outp[2])).Append(',')
           .Append(MB(outp[3])).Append(',').Append(MB(outp[4])).Append(',').Append(b5 < 0L ? "n/a" : MB(b5)).Append(',')
           .Append(probeInPostUpd).Append(',').Append((residual / 1000.0).ToString("0.1", CultureInfo.InvariantCulture)).Append(',')
           .Append(j5b < 0L ? "n/a" : (j5b / 1024.0).ToString("0.1", CultureInfo.InvariantCulture)).Append(',')
           .Append((residual / 1000.0).ToString("0.1", CultureInfo.InvariantCulture)).Append(',')
           .Append(pendTU0.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(ta.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(pendTU1.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(pendTR.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(pendTL0.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(tP0.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(tP1.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(tb.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(pendTL1.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
           .Append(capU0).Append(',').Append(capU1).Append(',').Append(capAtLateFirst).Append(',').Append(pendP0cap).Append(',')
           .Append(pendP1cap).Append(',').Append(capLate).Append(',')
           .Append(kk.ToString("0.00", CultureInfo.InvariantCulture)).Append(',').Append(quantFrame ? 1 : 0).Append(',')
           .Append("probeInPostUpd=").Append(probeInPostUpd).Append(";probeInHeap=").Append(probeInHeapFlag).Append(";postUpdMB=").Append(MB(postUpd)).Append(';')
           .Append("anchorsAlive=").Append(pendU1h > 0L ? 1 : 0);
        for (int i = 0; i < 9; i++) row.Append(',').Append(pendChunk[i]);
        writer.WriteLine(row.ToString());
        rows++;
        long nowMs = NowMs();
        if (nowMs - lastFlushMs >= FlushEveryMs) { writer.Flush(); lastFlushMs = nowMs; }
    }

    private static void Accumulate(long[] outp, long b5, long residual, long postUpd, long probeInPostUpd, bool quantFrame, bool ok)
    {
        wB1 += Clamp0(outp[0]); wB2 += Clamp0(outp[1]); wB3a += Clamp0(outp[2]); wB3b += Clamp0(outp[3]); wB4 += Clamp0(outp[4]);
        if (b5 > 0L) wB5 += b5;
        wResidual += residual; wPostUpd += Clamp0(postUpd); wFrames++; reportFrames++;
        if (quantFrame) wQuantized++;
        if (!ok) wInvalid++;
        if (capAtLateFirst != 0L)
        {
            bool seen = false;
            for (int i = 0; i < capSeenCount; i++) if (capSeen[i] == capAtLateFirst) { seen = true; break; }
            if (!seen && capSeenCount < capSeen.Length) capSeen[capSeenCount++] = capAtLateFirst;
        }
        wFx += fxSumUsed; fxSumUsed = 0L; fxSteps = 0; fxAnomaly = 0;
        if (Time.unscaledTime - reportAt >= 2f) Report();
    }

    private static void Report()
    {
        double f = wFrames > 0 ? wFrames : 1;
        string quant = capSeenCount >= 2 ? "DUAL-STEP" : "CONSTANT-STEP";
        if (capSeenCount >= 2 && wQuantized >= 0.8 * f) quant = "ACCOUNTING-QUANTIZED";
        RealPlayProbe.LogPublic("PROBE-FRAME-LEDGER role=" + RealPlayProbe.RolePublic
            + " win=" + (Time.unscaledTime - reportAt).ToString("0.0", CultureInfo.InvariantCulture) + "s frames=" + wFrames
            + " b1MB/f=" + MB(wB1 / f) + " b2MB/f=" + MB(wB2 / f) + " b3aMB/f=" + MB(wB3a / f)
            + " b3bMB/f=" + MB(wB3b / f) + " b4MB/f=" + MB(wB4 / f) + " b5MB/f=" + MB(wB5 / f)
            + " fxMB/f=" + MB(wFx / f) + " postUpdMB/f=" + MB(wPostUpd / f)
            + " j5aKB/f=" + (wResidual / 1000.0 / f).ToString("0.1", CultureInfo.InvariantCulture)
            + " j5bPct=" + (wPostUpd > 0 ? (100.0 * Math.Max(0.0, wPostUpd - wT2Bytes) / wPostUpd).ToString("0.0", CultureInfo.InvariantCulture) : "n/a")
            + " invalid=" + wInvalid + " neg=" + wNeg + " stale=" + wStale + " order=" + wOrder
            + " capSteps=" + capSeenCount + " quant=" + quant + " capacity=" + (capAvailable ? 1 : 0)
            + " rows=" + rows + " dropped=" + dropped);
        wB1 = wB2 = wB3a = wB3b = wB4 = wB5 = wFx = wResidual = wPostUpd = 0;
        wFrames = wInvalid = wNeg = wStale = wOrder = wQuantized = 0; wT2Bytes = 0; reportFrames = 0;
        capSeenCount = 0; reportAt = Time.unscaledTime;
    }

    internal static void ReportIfDue() { if (!On) return; if (Time.unscaledTime - reportAt >= 2f) Report(); }
    internal static void NoteT2Bytes(long bytes) { wT2Bytes += bytes; }
    internal static long PostUpdWindowBytes() { return wPostUpd; }

    internal static void Close(string reason)
    {
        if (!On) return;
        try
        {
            if (writer != null) { writer.Flush(); writer.Dispose(); writer = null; }
            File.WriteAllText(statusPath, "{\"rows\":" + rows + ",\"dropped\":" + dropped
                + ",\"closeReason\":\"" + (reason ?? "close") + "\",\"capacityAvailable\":" + (capAvailable ? "true" : "false")
                + ",\"invalidFrames\":" + invalidFrames + ",\"negFrames\":" + negFrames
                + ",\"orderViolations\":" + orderViolations + ",\"staleBoundaries\":" + wStale + "}",
                new UTF8Encoding(false));
        }
        catch (Exception) { }
    }

    private static long Clamp0(long v) { return v > 0L ? v : 0L; }
    private static string MB(double bytes) { return (bytes / 1048576.0).ToString("0.000", CultureInfo.InvariantCulture); }
}
