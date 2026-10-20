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

// #247 hybrid-player-linear 原生驱动（0x77 逐帧采样 trace；RF-1）。
// ETGM_PLAYER_SHOT_MODEL_TRACE=1 时才安装（env 门、rows 数组、CSV writer、ProcessExit 关闭）；
// 未设置时本文件不分配缓冲、不产生任何行为。采样走 RealPlayProbe.Update() 轮询
// （Harmony postfix 在实机反馈 rows=0，弃用），只读产品内部状态（反射），不改产品行为/列。
public sealed partial class RealPlayProbe
{
    private const int ShotModelMaximumRows = 200000, ShotModelMaximumStates = 24;
    private const float ShotModelMaximumSeconds = 120f;
    // plan §6 列定义（与 CSV 表头一一对应；sourceTick=sourceMillis 原始 u32）。
    private static readonly string[] ShotModelColumns = {
        "frame","tick","role","channel","id","sourceMillis","sourceTick","receivedAt",
        "displayTime","model","decision","mode","anchorT","px","py","pz","ax","ay",
        "errPx","budgetPx","intervalMs"
    };
    private const byte ShotModelChannelLocal = 0, ShotModelChannelTeammate = 1;

    private struct ShotModelRow
    {
        public int frame, channel, model, decision, mode;
        public long tick;
        public uint id, sourceMillis, sourceTick;
        public float receivedAt, displayTime, anchorT;
        public float px, py, pz, ax, ay, errPx, budgetPx, intervalMs;
    }

    private ShotModelRow[] shotModelRows;
    private int shotModelCount;
    private bool shotModelInstalled, shotModelStopped, shotModelFirstRowLogged;
    private string shotModelError;
    private float shotModelStart = -1f;
    private StreamWriter shotModelWriter;
    private string shotModelCsvPath;
    private readonly Dictionary<Type, Dictionary<string, FieldInfo>> shotModelFields =
        new Dictionary<Type, Dictionary<string, FieldInfo>>();
    private readonly Dictionary<ulong, uint> shotModelLastSource =
        new Dictionary<ulong, uint>();
    private readonly StringBuilder shotModelLine = new StringBuilder(512);

    // 安装链唯一入口（RealPlayProbe.cs 安装区 +1 行）。observation 参数保留以少改 RealPlayProbe；
    // 采样改由 Update() 轮询，不再注册任何 Harmony patch（实机 rows=0 的根因是 postfix 路径不可靠）。
    private void InstallPlayerShotModelTrace(Harmony observation)
    {
        if (Environment.GetEnvironmentVariable("ETGM_PLAYER_SHOT_MODEL_TRACE") != "1") return;
        try
        {
            shotModelRows = new ShotModelRow[ShotModelMaximumRows];
            shotModelCsvPath = Path.Combine(output, "player-shot-model.csv");
            shotModelWriter = new StreamWriter(shotModelCsvPath, false, new UTF8Encoding(false), 65536);
            shotModelWriter.AutoFlush = true;
            shotModelWriter.WriteLine(String.Join(",", ShotModelColumns));
            shotModelInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += delegate { CloseShotModelTrace("process-exit"); };
            Log("PLAYER-SHOT-MODEL-TRACE enabled mode=update-sample rows=" + ShotModelMaximumRows
                + " states-per-stage=" + ShotModelMaximumStates + " seconds=" + ShotModelMaximumSeconds
                + " csv=" + shotModelCsvPath);
        }
        catch (Exception error)
        {
            shotModelError = error.ToString();
            shotModelStopped = true;
            Log("PLAYER-SHOT-MODEL-TRACE FAILED " + error);
        }
    }

    // RealPlayProbe 本体每帧调用（partial 内无同名方法，已核）。
    private void Update()
    {
        if (!shotModelInstalled || shotModelStopped) return;
        try { ShotModelSampleFrame(); }
        catch (Exception error) { ShotModelFailure(error); }
    }

    private FieldInfo ShotModelField(Type type, string name)
    {
        Dictionary<string, FieldInfo> fields;
        if (!shotModelFields.TryGetValue(type, out fields))
        {
            fields = new Dictionary<string, FieldInfo>();
            shotModelFields.Add(type, fields);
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

    private object ShotModelValue(object value, string name)
    {
        if (value == null) return null;
        return ShotModelField(value.GetType(), name).GetValue(value);
    }

    private float ShotModelFloat(object value, string name)
    {
        if (value == null) return 0f;
        object field = ShotModelValue(value, name);
        return field == null ? 0f : Convert.ToSingle(field, CultureInfo.InvariantCulture);
    }

    private bool ShotModelReady()
    {
        if (!shotModelInstalled || shotModelStopped || shotModelRows == null) return false;
        if (shotModelCount >= shotModelRows.Length) { CloseShotModelTrace("row-limit"); return false; }
        if (shotModelStart >= 0f && Time.unscaledTime - shotModelStart >= ShotModelMaximumSeconds)
        { CloseShotModelTrace("time-limit"); return false; }
        return EtgMultiplayerPlugin.Instance != null;
    }

    // 每帧采样：本地源（localPlayerShots）与收端（teammateShots）各限 24 个，避免无界扫描。
    private void ShotModelSampleFrame()
    {
        object plugin = EtgMultiplayerPlugin.Instance;
        if (plugin == null || !ShotModelReady()) return;
        IDictionary localShots = ShotModelValue(plugin, "localPlayerShots") as IDictionary;
        if (localShots != null)
        {
            int seen = 0;
            foreach (DictionaryEntry pair in localShots)
            {
                if (seen++ >= ShotModelMaximumStates) break;
                RecordShotModelShot(ShotModelChannelLocal, pair.Value, 0u, null);
            }
        }
        IDictionary teammateShots = ShotModelValue(plugin, "teammateShots") as IDictionary;
        if (teammateShots != null)
        {
            int seen = 0;
            foreach (DictionaryEntry pair in teammateShots)
            {
                if (seen++ >= ShotModelMaximumStates) break;
                RecordShotModelShot(ShotModelChannelTeammate, pair.Value, 0u, null);
            }
        }
    }

    // Unity 的 Component.transform 是属性（夹具里是字段）：先按属性再按字段取，都不存在返回 null。
    private object ShotModelComponentTransform(object component)
    {
        if (component == null) return null;
        PropertyInfo property = AccessTools.Property(component.GetType(), "transform");
        if (property != null) return property.GetValue(component, null);
        FieldInfo field = AccessTools.Field(component.GetType(), "transform");
        return field == null ? null : field.GetValue(component);
    }

    private void ShotModelFailure(Exception error)
    {
        shotModelError = error.ToString();
        shotModelStopped = true;
        Log("PLAYER-SHOT-MODEL-TRACE FAILED " + error);
        CloseShotModelTrace("observer-error");
    }

    private void RecordShotModelShot(byte channel, object shot, uint sourceMillis, object unused)
    {
        if (shot == null || !ShotModelReady()) return;
        object frame = ShotModelValue(shot, "frame");
        if (frame == null) return;
        if (shotModelStart < 0f) shotModelStart = Time.unscaledTime;
        ShotModelRow row = new ShotModelRow();
        row.channel = channel;
        row.frame = Time.frameCount;
        row.tick = Time.frameCount;
        object idValue = ShotModelValue(frame, "id");
        row.id = idValue == null ? 0u : Convert.ToUInt32(idValue, CultureInfo.InvariantCulture);
        row.sourceTick = sourceMillis;
        object frameSource = ShotModelValue(frame, "sourceMillis");
        row.sourceMillis = sourceMillis != 0u ? sourceMillis
            : (frameSource == null ? 0u : Convert.ToUInt32(frameSource, CultureInfo.InvariantCulture));
        object receivedAt = ShotModelValue(frame, "lastPacket");
        row.receivedAt = receivedAt == null ? Time.unscaledTime : Convert.ToSingle(receivedAt, CultureInfo.InvariantCulture);
        Vector3 position = (Vector3)ShotModelValue(frame, "position");
        row.px = position.x; row.py = position.y; row.pz = position.z;
        object velocityValue = ShotModelValue(frame, "velocity");
        float vx = 0f, vy = 0f;
        if (velocityValue is Vector2)
        {
            Vector2 velocity = (Vector2)velocityValue;
            vx = velocity.x; vy = velocity.y;
        }
        row.budgetPx = 0.001f * (float)Math.Sqrt(vx * vx + vy * vy)
            + 0.0167f * (float)Math.Sqrt(vx * vx + vy * vy) * 0.5f + 1f;
        ulong key = ((ulong)row.id << 8) | channel;
        uint previous;
        if (shotModelLastSource.TryGetValue(key, out previous) && row.sourceMillis >= previous)
            row.intervalMs = (row.sourceMillis - previous);
        shotModelLastSource[key] = row.sourceMillis;
        try
        {
            object model = ShotModelValue(shot, "model");
            object linear = ShotModelValue(shot, "modelLinear");
            row.model = linear != null && Convert.ToBoolean(linear, CultureInfo.InvariantCulture) ? 1 : 0;
            if (model != null)
            {
                row.ax = ShotModelFloat(model, "x");
                row.ay = ShotModelFloat(model, "y");
                row.anchorT = ShotModelFloat(model, "time");
            }
            if (channel == ShotModelChannelLocal)
            {
                row.decision = -1;
                row.mode = 0;
            }
            else
            {
                object clock = ShotModelValue(shot, "clock");
                object newest = null;
                object motion = ShotModelValue(shot, "motion");
                if (motion != null)
                {
                    PropertyInfo newestProperty = AccessTools.Property(motion.GetType(), "NewestTime");
                    if (newestProperty != null) newest = newestProperty.GetValue(motion, null);
                }
                if (clock != null)
                {
                    row.displayTime = ShotModelFloat(clock, "displayTime");
                    float newestTime = newest == null ? 0f : Convert.ToSingle(newest, CultureInfo.InvariantCulture);
                    row.mode = row.displayTime > newestTime ? 1 : 0;
                    if (row.model == 1 && row.displayTime - newestTime >= 0.35f) row.mode = 2;
                }
                object visual = ShotModelValue(shot, "visual");
                object transform = ShotModelComponentTransform(visual);
                if (transform != null)
                {
                    Vector3 shown = (Vector3)ShotModelValue(transform, "position");
                    row.px = shown.x; row.py = shown.y; row.pz = shown.z;
                }
            }
            if (row.model == 1)
            {
                float forward = channel == ShotModelChannelLocal
                    ? (row.sourceMillis / 1000f) - row.anchorT
                    : row.displayTime - row.anchorT;
                float predictedX = row.ax + vx * forward;
                float predictedY = row.ay + vy * forward;
                float dx = row.px - predictedX, dy = row.py - predictedY;
                row.errPx = (float)Math.Sqrt(dx * dx + dy * dy);
            }
        }
        catch (MissingFieldException) { }
        shotModelRows[shotModelCount++] = row;
        if (!shotModelFirstRowLogged)
        {
            shotModelFirstRowLogged = true;
            Log("PLAYER-SHOT-MODEL-TRACE first-row role=" + role + " id=" + row.id
                + " channel=" + channel + " frame=" + row.frame);
        }
        if (shotModelWriter != null) ShotModelWriteRow(row);
    }

    // 把一行按固定 20 列写入 CSV（顺序=ShotModelColumns；浮点 R 保证可 round-trip，整数/uint InvariantCulture）。
    private void ShotModelWriteRow(ShotModelRow row)
    {
        if (shotModelWriter == null) return;
        shotModelLine.Length = 0;
        shotModelLine.Append(row.frame.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.tick.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(role).Append(',')
            .Append(row.channel.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.id.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.sourceMillis.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.sourceTick.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.receivedAt.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.displayTime.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.model.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.decision.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.mode.ToString(CultureInfo.InvariantCulture)).Append(',')
            .Append(row.anchorT.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.px.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.py.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.pz.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.ax.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.ay.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.errPx.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.budgetPx.ToString("R", CultureInfo.InvariantCulture)).Append(',')
            .Append(row.intervalMs.ToString("R", CultureInfo.InvariantCulture));
        shotModelWriter.WriteLine(shotModelLine.ToString());
    }

    private void CloseShotModelTrace(string reason)
    {
        if (shotModelWriter == null) { shotModelStopped = true; return; }
        try
        {
            shotModelLine.Length = 0;
            shotModelLine.Append("PLAYER-SHOT-MODEL-TRACE closed reason=").Append(reason)
                .Append(" role=").Append(role).Append(" rows=").Append(shotModelCount);
            shotModelWriter.Flush();
            shotModelWriter.Dispose();
            Log(shotModelLine.ToString());
        }
        catch (Exception error) { shotModelError = error.ToString(); }
        shotModelWriter = null;
        shotModelStopped = true;
    }
}
