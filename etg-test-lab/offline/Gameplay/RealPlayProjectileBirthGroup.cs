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

// #248 出生组 0x30 两阶段呈现：原生观测驱动（方案 B：独立 CSV，不改 RealPlayProbe 既有列/文件）。
// 数据源=产品 ETGM_BIRTH_GROUP_TRACE ring（4096 行，stage 0..4）+ ProjectileBirthGroupCounters() 桥。
// 仅在 ETGM_BIRTH_GROUP_TRACE=1 时安装一个 postfix 并写 birth-group.csv；未设置时零行为、零分配。
// 只读反射产品内部状态，不修改产品行为；本文件不判定 PASS/FAIL（判定在 etg-test-lab/offline/Gameplay/analyze_birth_group.ps1）。
public sealed partial class RealPlayProbe
{
    private const int BirthGroupMaximumRows = 200000;
    private const float BirthGroupMaximumSeconds = 120f;
    private const float BirthGroupFlushSeconds = 1f;
    private static readonly string[] BirthGroupColumns = {
        "frame","stage","groupKey","id","ordinal","total","chunkIndex","time",
        "px","py","sourceMillis","displayTime",
        "drainFrame","sameFrame","liveX","liveY","livePosSource","liveEnabled","liveRenderers","inPrepared"
    };
    // stage 0..4 与产品 BirthGroupTraceRow.Stage* 对齐；visible=commit（first-visible 帧）。
    private static readonly string[] BirthGroupStageNames = { "capture", "send", "receive", "prepare", "commit" };

    private StreamWriter birthGroupWriter;
    private StringBuilder birthGroupLine;
    private string birthGroupCsvPath, birthGroupError, birthGroupStopReason;
    private bool birthGroupInstalled, birthGroupStopped, birthGroupExportComplete;
    private int birthGroupRows, birthGroupLastHead;
    private float birthGroupStart = -1f, birthGroupLastFlush;
    private readonly Dictionary<string, FieldInfo> birthGroupFieldCache = new Dictionary<string, FieldInfo>();
    private readonly Dictionary<string, object> birthGroupStateCache = new Dictionary<string, object>();
    private StreamWriter birthGroupCounterWriter;
    private string birthGroupCounterPath;
    private float birthGroupCounterLastAt;
    private int birthGroupCounterRows, birthGroupDropped;
    // #248c D1b：封口采样（postfix，只读）+ T3 的独立 close 收据。
    private const string BirthGroupSealColumns = "frame,seconds,role,groupKey,sealTotal,sealLength,decoded,accepted,sourceMillisHeader";
    private StreamWriter birthGroupSealWriter;
    private string birthGroupSealPath, birthGroupSealError;
    private int birthGroupSealRows, birthGroupSealRejectedSeen;
    private bool birthGroupCloseWritten;
    private bool birthGroupLiveFailureLogged;

    // 安装链唯一入口（RealPlayProbe.cs:173 后 +1 行）。默认零行为。
    private void InstallBirthGroupTrace(Harmony observation)
    {
        if (Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE") != "1") return;
        try
        {
            birthGroupStart = Time.realtimeSinceStartup;
            birthGroupLastFlush = birthGroupStart;
            birthGroupLine = new StringBuilder(256);
            birthGroupCsvPath = Path.Combine(output, "birth-group.csv");
            birthGroupWriter = new StreamWriter(birthGroupCsvPath, false, new UTF8Encoding(false), 65536);
            birthGroupWriter.WriteLine(String.Join(",", BirthGroupColumns));
            birthGroupCounterPath = Path.Combine(output, "birth-group-counters.csv");
            birthGroupCounterWriter = new StreamWriter(birthGroupCounterPath, false, new UTF8Encoding(false), 8192);
            birthGroupCounterWriter.WriteLine("seconds,role,counters,rows,droppedEstimate");
            birthGroupCounterLastAt = birthGroupStart;
            MethodInfo tick = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TickProjectileSync");
            if (tick == null) throw new MissingMethodException("birth-group trace: TickProjectileSync");
            observation.Patch(tick, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BirthGroupDrain"));
            // #248c D1b：接收端封口 postfix（只读；同一 TRACE 门内），用于 per-group seal total 证据。
            MethodInfo seal = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleBirthGroupSeal", new Type[] { typeof(byte[]) });
            if (seal == null) throw new MissingMethodException("birth-group trace: HandleBirthGroupSeal");
            observation.Patch(seal, postfix: new HarmonyMethod(typeof(RealPlayProbe), "BirthGroupSealPostfix"));
            birthGroupSealPath = Path.Combine(output, "birth-group-seal.csv");
            birthGroupSealWriter = new StreamWriter(birthGroupSealPath, false, new UTF8Encoding(false), 4096);
            birthGroupSealWriter.WriteLine(BirthGroupSealColumns);
            birthGroupSealRejectedSeen = -1;
            birthGroupInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += delegate { CloseBirthGroupTrace("process-exit"); };
            Log("BIRTH-GROUP-TRACE enabled rows=" + BirthGroupMaximumRows + " seconds="
                + BirthGroupMaximumSeconds.ToString(CultureInfo.InvariantCulture) + " csv=" + birthGroupCsvPath);
        }
        catch (Exception error)
        {
            birthGroupError = error.ToString();
            birthGroupStopped = true;
            Log("BIRTH-GROUP-TRACE FAILED " + error);
        }
    }

    private static void BirthGroupDrain()
    {
        RealPlayProbe probe = instance;
        if (probe != null) probe.DrainBirthGroupRing();
    }

    private FieldInfo BirthGroupField(Type type, string name)
    {
        string key = type.FullName + "." + name;
        FieldInfo field;
        if (!birthGroupFieldCache.TryGetValue(key, out field))
        {
            field = AccessTools.Field(type, name);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            birthGroupFieldCache[key] = field;
        }
        return field;
    }

    private object BirthGroupPlugin()
    {
        FieldInfo instanceField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "Instance");
        return instanceField == null ? null : instanceField.GetValue(null);
    }

    // 读一次 ring 的新行（环形 head/count；上一轮 head 之后新增，最坏 cap 行），写 CSV 并有界刷盘。
    private void DrainBirthGroupRing()
    {
        if (birthGroupStopped || !birthGroupInstalled || birthGroupWriter == null) return;
        try
        {
            object plugin = BirthGroupPlugin();
            if (plugin == null) return;
            Type pluginType = plugin.GetType();
            Array rows = (Array)BirthGroupField(pluginType, "birthGroupTraceRows").GetValue(plugin);
            int head = (int)BirthGroupField(pluginType, "birthGroupTraceHead").GetValue(plugin);
            int count = (int)BirthGroupField(pluginType, "birthGroupTraceCount").GetValue(plugin);
            int capacity = rows.Length;
            int delta = (head - birthGroupLastHead + capacity) % capacity;
            if (delta > count) { birthGroupDropped += delta - count; delta = count; }
            Type rowType = rows.GetType().GetElementType();
            int start = (head - delta + capacity) % capacity;
            for (int i = 0; i < delta; i++)
            {
                object row = rows.GetValue((start + i) % capacity);
                WriteBirthGroupRow(rowType, row, pluginType, plugin);
                birthGroupRows++;
                if (birthGroupRows >= BirthGroupMaximumRows) { CloseBirthGroupTrace("row-limit"); return; }
            }
            birthGroupLastHead = head;
            float now = Time.realtimeSinceStartup;
            if (now - birthGroupStart > BirthGroupMaximumSeconds) { CloseBirthGroupTrace("time-limit"); return; }
            if (now - birthGroupLastFlush >= BirthGroupFlushSeconds)
            {
                birthGroupLastFlush = now;
                birthGroupWriter.Flush();
            }
            if (birthGroupCounterWriter != null && now - birthGroupCounterLastAt >= 1f && birthGroupCounterRows < 120)
            {
                birthGroupCounterLastAt = now;
                birthGroupCounterRows++;
                WriteBirthGroupCounters(now);
            }
        }
        catch (Exception error)
        {
            birthGroupError = error.ToString();
            CloseBirthGroupTrace("observer-error");
        }
    }

    private void WriteBirthGroupRow(Type rowType, object row, Type pluginType, object plugin)
    {
        byte stage = (byte)BirthGroupField(rowType, "stage").GetValue(row);
        int frame = (int)BirthGroupField(rowType, "frame").GetValue(row);
        uint id = (uint)BirthGroupField(rowType, "id").GetValue(row);
        uint groupKey = (uint)BirthGroupField(rowType, "groupKey").GetValue(row);
        int ordinal = (int)BirthGroupField(rowType, "ordinal").GetValue(row);
        int total = (int)BirthGroupField(rowType, "total").GetValue(row);
        int chunkIndex = (int)BirthGroupField(rowType, "chunkIndex").GetValue(row);
        float time = (float)BirthGroupField(rowType, "time").GetValue(row);
        birthGroupLine.Length = 0;
        BirthGroupAdd(frame);
        BirthGroupAdd(stage < BirthGroupStageNames.Length ? BirthGroupStageNames[stage] : stage.ToString(CultureInfo.InvariantCulture));
        BirthGroupAdd(groupKey);
        BirthGroupAdd(id);
        BirthGroupAdd(ordinal);
        BirthGroupAdd(total);
        BirthGroupAdd(chunkIndex);
        BirthGroupAdd(time);
        string stateTable;
        object state = BirthGroupState(pluginType, plugin, id, out stateTable);
        if (state == null) { BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd(""); }
        else
        {
            object position = BirthGroupField(state.GetType(), "position").GetValue(state);
            Type positionType = position.GetType();
            BirthGroupAdd(((float)BirthGroupField(positionType, "x").GetValue(position)).ToString("R", CultureInfo.InvariantCulture));
            BirthGroupAdd(((float)BirthGroupField(positionType, "y").GetValue(position)).ToString("R", CultureInfo.InvariantCulture));
            BirthGroupAdd((uint)BirthGroupField(state.GetType(), "sourceMillis").GetValue(state));
            object clock = BirthGroupField(state.GetType(), "clock").GetValue(state);
            PropertyInfo display = AccessTools.Property(clock.GetType(), "DisplayTime");
            BirthGroupAdd(display == null ? "" : ((float)display.GetValue(clock, null)).ToString("R", CultureInfo.InvariantCulture));
        }
        // 追加列（旧 12 列不动）：drainFrame,sameFrame,liveX,liveY,livePosSource,liveEnabled,liveRenderers,inPrepared。
        int drainFrame = Time.frameCount;
        BirthGroupAdd(drainFrame);
        BirthGroupAdd(frame == drainFrame ? 1 : 0);
        try
        {
            if (state == null)
            {
                BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd("");
                BirthGroupAdd(0);
            }
            else
            {
                object projectileObject = BirthGroupField(state.GetType(), "projectile").GetValue(state);
                Projectile projectile = projectileObject as Projectile;
                if (projectile != null)
                {
                    Vector3 live = projectile.transform.position;
                    BirthGroupAdd(live.x);
                    BirthGroupAdd(live.y);
                    BirthGroupAdd(0);
                    BirthGroupAdd(projectile.enabled ? 1 : 0);
                    int activeRenderers = 0;
                    Renderer[] renderers = projectile.gameObject.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < renderers.Length && r < 32; r++) if (renderers[r].enabled) activeRenderers++;
                    BirthGroupAdd(activeRenderers);
                }
                else
                {
                    object position = BirthGroupField(state.GetType(), "position").GetValue(state);
                    Type positionType = position.GetType();
                    BirthGroupAdd(((float)BirthGroupField(positionType, "x").GetValue(position)).ToString("R", CultureInfo.InvariantCulture));
                    BirthGroupAdd(((float)BirthGroupField(positionType, "y").GetValue(position)).ToString("R", CultureInfo.InvariantCulture));
                    BirthGroupAdd(1);
                    BirthGroupAdd("");
                    BirthGroupAdd("");
                }
                BirthGroupAdd(stateTable == "preparedProjectiles" ? 1 : 0);
            }
        }
        catch (Exception liveError)
        {
            BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd(""); BirthGroupAdd("");
            BirthGroupAdd(0);
            if (!birthGroupLiveFailureLogged)
            {
                birthGroupLiveFailureLogged = true;
                Log("BIRTH-GROUP-TRACE live read failed " + liveError.GetType().Name + ": " + liveError.Message);
            }
        }
        birthGroupWriter.WriteLine(birthGroupLine.ToString());
    }

    private object BirthGroupState(Type pluginType, object plugin, uint id, out string tableName)
    {
        foreach (string name in new string[] { "remoteProjectiles", "pendingProjectiles", "preparedProjectiles", "hostProjectiles" })
        {
            IDictionary table = (IDictionary)BirthGroupField(pluginType, name).GetValue(plugin);
            if (table != null && table.Contains(id)) { tableName = name; return table[id]; }
        }
        tableName = "";
        return null;
    }

    private void BirthGroupAdd(string value)
    {
        if (birthGroupLine.Length > 0) birthGroupLine.Append(',');
        birthGroupLine.Append(value);
    }
    private void BirthGroupAdd(int value) { BirthGroupAdd(value.ToString(CultureInfo.InvariantCulture)); }
    private void BirthGroupAdd(uint value) { BirthGroupAdd(value.ToString(CultureInfo.InvariantCulture)); }
    private void BirthGroupAdd(float value) { BirthGroupAdd(value.ToString("R", CultureInfo.InvariantCulture)); }

    // 计数器 1s 有界采样：seconds,role,counters,rows,droppedEstimate（5 列，不含 env）。
    private void WriteBirthGroupCounters(float now)
    {
        try
        {
            if (birthGroupCounterWriter == null) return;
            string counters = BirthGroupCounters();
            if (counters == null) counters = "";
            counters = counters.Replace(",", ";").Replace("\r", " ").Replace("\n", " ");
            birthGroupCounterWriter.WriteLine(
                now.ToString("F3", CultureInfo.InvariantCulture) + "," + (role == null ? "" : role) + ","
                + counters + "," + birthGroupRows + "," + birthGroupDropped);
            birthGroupCounterWriter.Flush();
        }
        catch (Exception error)
        {
            birthGroupError = error.ToString();
        }
    }

    private string BirthGroupCounters()
    {
        try
        {
            MethodInfo bridge = AccessTools.Method(typeof(EtgMultiplayerPlugin), "ProjectileBirthGroupCounters");
            if (bridge == null) return null;
            return (string)bridge.Invoke(null, null);
        }
        catch (Exception) { return null; }
    }

    private void CloseBirthGroupTrace(string reason)
    {
        // #248c T3：显式 close 是主路径（#259 D3 先例）；未安装时绝不写 birth-group-run.json。
        if (!birthGroupInstalled || birthGroupStopped) return;
        birthGroupStopped = true;
        birthGroupStopReason = reason;
        try
        {
            if (birthGroupCounterWriter != null)
            {
                WriteBirthGroupCounters(Time.realtimeSinceStartup);
                birthGroupCounterWriter.Flush();
                birthGroupCounterWriter.Dispose();
                birthGroupCounterWriter = null;
            }
            if (birthGroupSealWriter != null)
            {
                birthGroupSealWriter.Flush();
                birthGroupSealWriter.Dispose();
                birthGroupSealWriter = null;
            }
            if (birthGroupWriter != null)
            {
                birthGroupWriter.Flush();
                birthGroupWriter.Dispose();
                birthGroupWriter = null;
                birthGroupExportComplete = true;
            }
            string counters = BirthGroupCounters();
            long bytes = 0L;
            if (File.Exists(birthGroupCsvPath)) bytes = new FileInfo(birthGroupCsvPath).Length;
            StringBuilder json = new StringBuilder(512);
            json.Append("{\"schema\":1,\"case\":\"").Append(projectileCaseName == null ? "" : projectileCaseName)
                .Append("\",\"role\":\"").Append(role == null ? "" : role)
                .Append("\",\"rows\":").Append(birthGroupRows).Append(",\"csvBytes\":").Append(bytes)
                .Append(",\"stop\":\"").Append(reason == null ? "" : reason.Replace("\\", "/").Replace("\"", "'"))
                .Append("\",\"error\":\"").Append(birthGroupError == null ? "" : "see-log")
                .Append("\",\"counters\":\"").Append(counters == null ? "" : counters.Replace("\"", "'"))
                .Append("\",\"traceEnabled\":true,\"offControl\":")
                .Append(Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_OFF") == "1" ? "true" : "false")
                .Append(",\"installed\":").Append(birthGroupInstalled ? "true" : "false")
                .Append(",\"captureProfile\":\"").Append(captureProfile == null ? "" : captureProfile).Append('"')
                .Append(",\"sealRows\":").Append(birthGroupSealRows.ToString(CultureInfo.InvariantCulture))
                .Append(",\"dropped\":").Append(birthGroupDropped.ToString(CultureInfo.InvariantCulture))
                .Append(",\"fault\":\"").Append((BirthGroupFaultSummary() ?? "").Replace("\"", "'")).Append('"')
                .Append(",\"selectedGroupKeys\":\"").Append((BirthGroupFaultSelectedKeyText() ?? "").Replace("\"", "'")).Append('"')
                .Append(",\"selectedGroupVariants\":\"").Append((BirthGroupFaultVariantText() ?? "").Replace("\"", "'")).Append('"')
                .Append("}");
            File.WriteAllText(Path.Combine(output, "birth-group-run.json"), json.ToString());
            Log("BIRTH-GROUP-TRACE closed " + reason + " rows=" + birthGroupRows + " dropped=" + birthGroupDropped + " counters=" + (birthGroupCounterPath == null ? "" : birthGroupCounterPath));
        }
        catch (Exception error)
        {
            birthGroupError = error.ToString();
            Log("BIRTH-GROUP-TRACE close failure " + error);
        }
    }

    // ---- #248c D1b：封口采样（只读 postfix） ----

    private static void BirthGroupSealPostfix(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe != null) probe.WriteBirthGroupSealRow(packet);
    }

    private void WriteBirthGroupSealRow(byte[] packet)
    {
        if (birthGroupSealWriter == null || birthGroupStopped) return;
        try
        {
            int length = packet == null ? 0 : packet.Length;
            uint magic = 0u, total = 0u, key = 0u;
            int decoded = 0;
            if (packet != null && length == 16)
            {
                magic = (uint)(packet[0] | (packet[1] << 8) | (packet[2] << 16) | (packet[3] << 24));
                total = (uint)(packet[8] | (packet[9] << 8) | (packet[10] << 16) | (packet[11] << 24));
                key = (uint)(packet[12] | (packet[13] << 8) | (packet[14] << 16) | (packet[15] << 24));
                if (magic == 0x4D475445u && packet[4] == 0x30 && packet[6] == 0 && packet[7] == 0
                    && total >= 1u && total <= 512u) decoded = 1;
            }
            int rejectedNow = BirthGroupSealRejectedCount();
            int rejectedDelta = 0;
            if (rejectedNow >= 0 && birthGroupSealRejectedSeen >= 0) rejectedDelta = rejectedNow - birthGroupSealRejectedSeen;
            if (rejectedNow >= 0) birthGroupSealRejectedSeen = rejectedNow;
            // B9：counters 不可用时 accepted=unknown(-1)，不得默认 1。
            int accepted;
            if (decoded != 1) accepted = 0;
            else if (rejectedNow < 0) accepted = -1;
            else accepted = rejectedDelta > 0 ? 0 : 1;
            StringBuilder line = new StringBuilder(96);
            line.Append(Time.frameCount.ToString(CultureInfo.InvariantCulture)).Append(',');
            line.Append(Time.unscaledTime.ToString("R", CultureInfo.InvariantCulture)).Append(',');
            line.Append(role == null ? "" : role).Append(',');
            line.Append(key.ToString(CultureInfo.InvariantCulture)).Append(',');
            line.Append(total.ToString(CultureInfo.InvariantCulture)).Append(',');
            line.Append(length.ToString(CultureInfo.InvariantCulture)).Append(',');
            line.Append(decoded.ToString(CultureInfo.InvariantCulture)).Append(',');
            line.Append(accepted.ToString(CultureInfo.InvariantCulture)).Append(',');
            line.Append(decoded == 1 ? key.ToString(CultureInfo.InvariantCulture) : "");
            birthGroupSealWriter.WriteLine(line.ToString());
            birthGroupSealRows++;
        }
        catch (Exception error)
        {
            birthGroupSealError = error.GetType().Name + ": " + error.Message;
        }
    }

    private int BirthGroupSealRejectedCount()
    {
        try
        {
            string counters = BirthGroupCounters();
            if (string.IsNullOrEmpty(counters)) return -1;
            int at = counters.IndexOf("sealsRej=", StringComparison.Ordinal);
            if (at < 0) return -1;
            int start = at + 9;
            int end = start;
            while (end < counters.Length && counters[end] >= '0' && counters[end] <= '9') end++;
            if (end <= start) return -1;
            int value;
            if (int.TryParse(counters.Substring(start, end - start), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value)) return value;
            return -1;
        }
        catch (Exception) { return -1; }
    }

    // ---- #248c T3b：独立于 TRACE 门的 close 收据（Performance 臂也要有） ----

    private void WriteBirthGroupCloseCounters(string reason)
    {
        // B7：先判门再置幂等位，避免"没写却已标记"。
        if (output == null) return;
        if (!ProjectileCaseMode) return;
        if (birthGroupCloseWritten) return;
        birthGroupCloseWritten = true;
        try
        {
            string counters = BirthGroupCounters();
            long bytes = 0L;
            if (birthGroupCsvPath != null && File.Exists(birthGroupCsvPath)) bytes = new FileInfo(birthGroupCsvPath).Length;
            StringBuilder json = new StringBuilder(512);
            json.Append("{\"schema\":1,\"role\":\"").Append(role == null ? "" : role)
                .Append("\",\"reason\":\"").Append((reason == null ? "" : reason).Replace("\"", "'"))
                .Append("\",\"traceInstalled\":").Append(birthGroupInstalled ? "true" : "false")
                .Append(",\"traceEnabledEnv\":\"").Append(Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE") == null ? "" : Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE")).Append('"')
                .Append(",\"off\":\"").Append(Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_OFF") == null ? "" : Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_OFF")).Append('"')
                .Append(",\"fault\":\"").Append((BirthGroupFaultSummary() ?? "").Replace("\"", "'")).Append('"')
                .Append(",\"faultRole\":\"").Append(Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_FAULT_ROLE") == null ? "" : Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_FAULT_ROLE")).Append('"')
                .Append(",\"stallProbeStride\":\"").Append(Environment.GetEnvironmentVariable("ETGM_STALL_PROBE_STRIDE") == null ? "" : Environment.GetEnvironmentVariable("ETGM_STALL_PROBE_STRIDE")).Append('"')
                .Append(",\"stallProbeRender\":\"").Append(Environment.GetEnvironmentVariable("ETGM_STALL_PROBE_RENDER") == null ? "" : Environment.GetEnvironmentVariable("ETGM_STALL_PROBE_RENDER")).Append('"')
                .Append(",\"captureProfile\":\"").Append(captureProfile == null ? "" : captureProfile).Append('"')
                .Append(",\"rows\":").Append(birthGroupRows.ToString(CultureInfo.InvariantCulture))
                .Append(",\"csvBytes\":").Append(bytes.ToString(CultureInfo.InvariantCulture))
                .Append(",\"sealRows\":").Append(birthGroupSealRows.ToString(CultureInfo.InvariantCulture))
                .Append(",\"dropped\":").Append(birthGroupDropped.ToString(CultureInfo.InvariantCulture))
                .Append(",\"counters\":\"").Append(counters == null ? "absent" : counters.Replace("\"", "'")).Append('"')
                .Append('}');
            File.WriteAllText(Path.Combine(output, "birth-group-close.json"), json.ToString());
        }
        catch (Exception error)
        {
            birthGroupError = error.ToString();
        }
    }
}
