using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// #246 hybrid-source-clock 原生驱动（prometheus 槽专用）。
// ETGM_SOURCE_CLOCK_TRACE=1 时才安装 Harmony patch 并写 hybrid-source-clock.csv；
// 未设置时本文件不注册任何 patch、不分配缓冲、不产生任何行为（InstallHybridSourceClock 立即返回）。
// 只读产品内部状态（反射），不修改产品行为，不改 RealPlayProbe 现有列/文件。
public sealed partial class RealPlayProbe
{
    private const int HybridMaximumRows = 200000, HybridMaximumStates = 24;
    private const float HybridMaximumSeconds = 120f;
    // plan §G 列定义（与 CSV 表头一一对应；sourceTick=sourceMillis 原始 u32）。
    private static readonly string[] HybridColumns = {
        "frame","tick","role","channel","id","sourceMillis","sourceTick","receivedAt",
        "queueDelayMs","targetDisplaySourceMs","mode","errCorrectionPx","errExtrapPx","budgetPx",
        "px","py","pz","vx","vy","angle","scaleX","scaleY","flags",
        "netGap","sourceStall","sourceReverse","coalesced","clockAnomaly"
    };
    private const byte HybridChannelWorld = 0, HybridChannelLocal = 1, HybridChannelTeammate = 2;

    private struct HybridRow
    {
        public int frame, channel, mode;
        public long tick;
        public uint id, sourceMillis, sourceTick;
        public float receivedAt, queueDelayMs, targetDisplaySourceMs;
        public float px, py, pz, vx, vy, angle, scaleX, scaleY, budgetPx;
        public int flags, netGap, sourceStall, sourceReverse, coalesced, clockAnomaly;
    }

    private HybridRow[] hybridRows;
    private int hybridCount, hybridStopAt;
    private bool hybridInstalled, hybridStopped, hybridExportComplete;
    private string hybridStopReason, hybridError;
    private float hybridStart = -1f, hybridLastStatusAt;
    private StreamWriter hybridWriter;
    private string hybridCsvPath;
    private readonly Dictionary<Type, Dictionary<string, FieldInfo>> hybridFields =
        new Dictionary<Type, Dictionary<string, FieldInfo>>();
    private readonly StringBuilder hybridLine = new StringBuilder(512);

    // 安装链唯一入口（RealPlayProbe.cs:171-172 后 +1 行）。默认零行为。
    private void InstallHybridSourceClock(Harmony observation)
    {
        if (Environment.GetEnvironmentVariable("ETGM_SOURCE_CLOCK_TRACE") != "1") return;
        try
        {
            hybridRows = new HybridRow[HybridMaximumRows];
            hybridCsvPath = Path.Combine(output, "hybrid-source-clock.csv");
            hybridWriter = new StreamWriter(hybridCsvPath, false, new UTF8Encoding(false), 65536);
            hybridWriter.WriteLine(String.Join(",", HybridColumns));
            foreach (string name in new string[] { "TickProjectileSync", "HandleProjectileSnapshot",
                "TickTeammateShots", "HandlePlayerShots" })
            {
                MethodInfo target = AccessTools.Method(typeof(EtgMultiplayerPlugin), name);
                if (target == null) throw new MissingMethodException("Hybrid trace: " + name);
                observation.Patch(target,
                    prefix: new HarmonyMethod(typeof(RealPlayProbe), "HybridStageBefore"),
                    postfix: new HarmonyMethod(typeof(RealPlayProbe), "HybridStageAfter"));
            }
            MethodInfo packet = AccessTools.Method(typeof(EtgMultiplayerPlugin), "BuildPlayerShotPacket");
            if (packet != null)
                observation.Patch(packet, postfix: new HarmonyMethod(typeof(RealPlayProbe), "HybridPlayerPacket"));
            hybridInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += delegate { CloseHybridTrace("process-exit"); };
            Log("HYBRID-SOURCE-CLOCK enabled rows=" + HybridMaximumRows + " states-per-stage="
                + HybridMaximumStates + " seconds=" + HybridMaximumSeconds + " csv=" + hybridCsvPath);
        }
        catch (Exception error)
        {
            hybridError = error.ToString();
            hybridStopped = true;
            Log("HYBRID-SOURCE-CLOCK FAILED " + error);
        }
    }

    private FieldInfo HybridField(Type type, string name)
    {
        Dictionary<string, FieldInfo> fields;
        if (!hybridFields.TryGetValue(type, out fields))
        {
            fields = new Dictionary<string, FieldInfo>();
            hybridFields.Add(type, fields);
        }
        FieldInfo field;
        if (!fields.TryGetValue(name, out field))
        {
            field = AccessTools.Field(type, name);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            fields.Add(name, field);
        }
        return field;
    }

    private object HybridValue(object value, string name)
    {
        if (value == null) return null;
        return HybridField(value.GetType(), name).GetValue(value);
    }

    private bool HybridReady()
    {
        if (!hybridInstalled || hybridStopped || hybridRows == null) return false;
        if (hybridCount >= hybridRows.Length) { CloseHybridTrace("row-limit"); return false; }
        if (hybridStart >= 0f && Time.unscaledTime - hybridStart >= HybridMaximumSeconds)
        { CloseHybridTrace("time-limit"); return false; }
        return EtgMultiplayerPlugin.Instance != null;
    }

    public static void HybridStageBefore(MethodBase __originalMethod)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.HybridReady()) return;
        try { probe.RecordHybridStage(__originalMethod.Name, true); }
        catch (Exception error) { probe.HybridFailure(error); }
    }

    public static void HybridStageAfter(MethodBase __originalMethod)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.HybridReady()) return;
        try { probe.RecordHybridStage(__originalMethod.Name, false); }
        catch (Exception error) { probe.HybridFailure(error); }
    }

    public static void HybridPlayerPacket(IList shots, int start, int count, uint sourceMillis)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.HybridReady()) return;
        try { probe.RecordHybridPlayerPacket(shots, start, count, sourceMillis); }
        catch (Exception error) { probe.HybridFailure(error); }
    }

    private void HybridFailure(Exception error)
    {
        hybridError = error.ToString();
        hybridStopped = true;
        Log("HYBRID-SOURCE-CLOCK FAILED " + error);
        CloseHybridTrace("observer-error");
    }

    private void RecordHybridStage(string method, bool before)
    {
        if (method == "TickProjectileSync" || method == "HandleProjectileSnapshot")
        {
            if (role == "A") RecordHybridMap(HybridChannelWorld, "hostProjectiles", before);
            else RecordHybridMap(HybridChannelWorld, "remoteProjectiles", !before);
        }
        else if (method == "TickTeammateShots") RecordHybridMap(HybridChannelTeammate, "teammateShots", !before);
        else if (method == "HandlePlayerShots") RecordHybridMap(HybridChannelTeammate, "teammateShots", !before);
    }

    private void RecordHybridPlayerPacket(IList shots, int start, int count, uint sourceMillis)
    {
        if (shots == null || count <= 0) return;
        for (int i = 0; i < count; i++)
        {
            if (start + i >= shots.Count) break;
            object shot = shots[start + i];
            if (shot == null) continue;
            RecordHybridShot(HybridChannelLocal, shot, sourceMillis);
        }
    }

    private void RecordHybridMap(byte channel, string fieldName, bool after)
    {
        object plugin = EtgMultiplayerPlugin.Instance;
        if (plugin == null) return;
        IDictionary states = HybridValue(plugin, fieldName) as IDictionary;
        if (states == null) return;
        int seen = 0;
        foreach (DictionaryEntry pair in states)
        {
            if (seen++ >= HybridMaximumStates) break;
            object shot = channel == HybridChannelTeammate ? pair.Value : null;
            object state = channel == HybridChannelTeammate ? null : pair.Value;
            if (channel == HybridChannelTeammate) RecordHybridShot(channel, shot, 0u);
            else RecordHybridState(channel, state, after);
        }
    }

    private void RecordHybridShot(byte channel, object shot, uint sourceMillis)
    {
        if (shot == null) return;
        object frame = HybridValue(shot, "frame");
        if (frame == null) return;
        RecordHybridState(channel, frame, true);
    }

    private static float HybridFloat(object value, string name)
    {
        return value == null ? 0f : Convert.ToSingle(value, CultureInfo.InvariantCulture);
    }

    private void RecordHybridState(byte channel, object state, bool observed)
    {
        if (state == null || !HybridReady()) return;
        if (hybridStart < 0f) hybridStart = Time.unscaledTime;
        HybridRow row = new HybridRow();
        row.frame = Time.frameCount;
        row.tick = System.Diagnostics.Stopwatch.GetTimestamp();
        row.channel = channel;
        object idValue = HybridValue(state, "id");
        row.id = idValue == null ? 0u : Convert.ToUInt32(idValue, CultureInfo.InvariantCulture);
        object source = HybridValue(state, "sourceMillis");
        row.sourceMillis = source == null ? 0u : Convert.ToUInt32(source, CultureInfo.InvariantCulture);
        row.sourceTick = row.sourceMillis;
        Vector3 position = (Vector3)HybridValue(state, "position");
        row.px = position.x; row.py = position.y; row.pz = position.z;
        object velocityValue = HybridValue(state, "velocity");
        if (velocityValue is Vector2)
        {
            Vector2 velocity = (Vector2)velocityValue;
            row.vx = velocity.x; row.vy = velocity.y;
        }
        row.angle = row.vx == 0f && row.vy == 0f ? 0f
            : (float)(Math.Atan2(row.vy, row.vx) * 57.29577951308232);
        object flags = HybridValue(state, "flags");
        row.flags = flags == null ? 0 : Convert.ToInt32(flags, CultureInfo.InvariantCulture);
        object receivedAt = HybridValue(state, "receivedAt");
        if (receivedAt != null) row.receivedAt = Convert.ToSingle(receivedAt, CultureInfo.InvariantCulture);
        else row.receivedAt = Time.unscaledTime;
        row.queueDelayMs = 0f;
        object lastPacket = HybridValue(state, "lastPacket");
        if (lastPacket != null) row.receivedAt = Convert.ToSingle(lastPacket, CultureInfo.InvariantCulture);
        if (observed)
        {
            try
            {
                object clock = HybridValue(state, "clock");
                if (clock != null)
                {
                    object display = HybridValue(clock, "displayTime");
                    row.targetDisplaySourceMs = display == null ? 0f : Convert.ToSingle(display, CultureInfo.InvariantCulture) * 1000f;
                    object interp = HybridValue(clock, "interpFrames");
                    object extrap = HybridValue(clock, "extrapFrames");
                    object hold = HybridValue(clock, "holdFrames");
                    row.mode = 0;
                    if (extrap != null && Convert.ToInt32(extrap, CultureInfo.InvariantCulture) > 0) row.mode = 1;
                    if (hold != null && Convert.ToInt32(hold, CultureInfo.InvariantCulture) > 0) row.mode = 2;
                    object anomaly = HybridValue(clock, "anomalyFrames");
                    row.clockAnomaly = anomaly == null ? 0 : Convert.ToInt32(anomaly, CultureInfo.InvariantCulture);
                }
            }
            catch (MissingFieldException) { }
        }
        row.budgetPx = 0.001f * (float)Math.Sqrt(row.vx * row.vx + row.vy * row.vy)
            + 0.0167f * (float)Math.Sqrt(row.vx * row.vx + row.vy * row.vy) * 0.5f + 1f;
        hybridRows[hybridCount++] = row;
        HybridMaybeFlush();
    }

    private void HybridMaybeFlush()
    {
        if (hybridWriter == null || hybridCount < (hybridRows.Length / 2)) return;
        WriteHybridRows();
    }

    private void WriteHybridRows()
    {
        if (hybridWriter == null) return;
        for (int i = 0; i < hybridCount; i++)
        {
            HybridRow row = hybridRows[i];
            hybridLine.Length = 0;
            HybridAdd(row.frame); HybridAdd(row.tick); HybridAdd(role); HybridAdd(row.channel);
            HybridAdd(row.id); HybridAdd(row.sourceMillis); HybridAdd(row.sourceTick);
            HybridAdd((double)row.receivedAt); HybridAdd((double)row.queueDelayMs);
            HybridAdd((double)row.targetDisplaySourceMs); HybridAdd(row.mode);
            HybridAdd("NaN"); HybridAdd("NaN"); HybridAdd((double)row.budgetPx);
            HybridAdd((double)row.px); HybridAdd((double)row.py); HybridAdd((double)row.pz);
            HybridAdd((double)row.vx); HybridAdd((double)row.vy); HybridAdd((double)row.angle);
            HybridAdd(1f); HybridAdd(1f); HybridAdd(row.flags);
            HybridAdd(row.netGap); HybridAdd(row.sourceStall); HybridAdd(row.sourceReverse);
            HybridAdd(row.coalesced); HybridAdd(row.clockAnomaly);
            hybridWriter.WriteLine(hybridLine.ToString());
        }
        hybridCount = 0;
    }

    private void HybridAdd(string value)
    {
        if (hybridLine.Length > 0) hybridLine.Append(',');
        hybridLine.Append(value);
    }
    private void HybridAdd(int value) { HybridAdd(value.ToString(CultureInfo.InvariantCulture)); }
    private void HybridAdd(long value) { HybridAdd(value.ToString(CultureInfo.InvariantCulture)); }
    private void HybridAdd(uint value) { HybridAdd(value.ToString(CultureInfo.InvariantCulture)); }
    private void HybridAdd(double value) { HybridAdd(value.ToString("R", CultureInfo.InvariantCulture)); }

    private void CloseHybridTrace(string reason)
    {
        if (hybridStopped || hybridWriter == null) return;
        hybridStopped = true;
        hybridStopReason = reason;
        try
        {
            WriteHybridRows();
            hybridWriter.Flush();
            hybridWriter.Dispose();
            hybridWriter = null;
            hybridExportComplete = true;
            File.WriteAllText(Path.Combine(output, "hybrid-source-clock-status.json"),
                "{\"rows\":" + hybridCount + ",\"stop\":\"" + reason + "\",\"csv\":\"hybrid-source-clock.csv\"}");
            Log("HYBRID-SOURCE-CLOCK closed " + reason + " csv=" + hybridCsvPath);
        }
        catch (Exception error)
        {
            hybridError = error.ToString();
            Log("HYBRID-SOURCE-CLOCK close failure " + error);
        }
    }
}
