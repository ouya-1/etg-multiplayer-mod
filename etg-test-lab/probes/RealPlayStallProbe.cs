using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using UnityEngine;

// task-55 (#266)：逐帧弹丸位置采样探针（test-only；产品 DLL 不变）。
// 仅 ETGM_STALL_PROBE=1 时安装并写 output/stall-probe.csv；未设置时零行为、零分配、零文件。
// host 源 = plugin hostProjectiles（与 client 同一 id 空间）；client 源 = remote/prepared/pending 三表并集。
// 与 frame-times.tsv 同帧对齐（同一 LateUpdate、同一 Time.realtimeSinceStartup 口径）。
// 判定不在本探针：analysis 见 tests/analyze_stall_probe.py（只报告，不判 PASS/FAIL）。
public sealed partial class RealPlayProbe
{
    private const int StallProbeDefaultStride = 2;
    private const int StallProbeDefaultMaxRows = 1000000;
    private const float StallProbeMaxSeconds = 120f;
    private const float StallProbeFlushSeconds = 1f;
    private const int StallProbeRendererCacheLimit = 1024;
    private static readonly string[] StallProbeColumns = {
        "role","seconds","frame","gameSeconds","timeScale","loading","id","owner","kind","sourceMillis",
        "x","y","vx","vy","enabled","rendererCount","posSource",
        "inHost","inRemote","inPending","inPrepared","preparedHidden"
    };

    private StreamWriter stallProbeWriter;
    private StringBuilder stallProbeLine;
    private string stallProbeCsvPath, stallProbeError, stallProbeStopReason, stallProbeRole;
    private bool stallProbeInstalled, stallProbeStopped, stallProbeRender;
    private int stallProbeRows, stallProbeStride, stallProbeMaxRows, stallProbeDistinctIds, stallProbeReadFailures;
    private float stallProbeStart = -1f, stallProbeLastFlush, stallProbeFirstSecond = -1f, stallProbeLastSecond = -1f;
    private float stallProbeGameSeconds;
    private readonly HashSet<uint> stallProbeIds = new HashSet<uint>();
    private readonly HashSet<uint> stallProbeFrameSeen = new HashSet<uint>();
    private FieldInfo stallProbeHostField, stallProbeRemoteField, stallProbePendingField, stallProbePreparedField, stallProbeHideField;
    private FieldInfo stallProbeNpId, stallProbeNpProjectile, stallProbeNpOwner, stallProbeNpKind, stallProbeNpSourceMillis, stallProbeNpPosition, stallProbeNpVelocity;

    private sealed class StallProbeRendererEntry
    {
        public int count;
        public float nextAt;
    }
    private readonly Dictionary<Projectile, StallProbeRendererEntry> stallProbeRenderers =
        new Dictionary<Projectile, StallProbeRendererEntry>();

    // 安装链唯一入口（RealPlayProbe.cs: InstallBirthGroupTrace 之后 +1 行）。默认零行为。
    private void InstallStallProbe()
    {
        if (Environment.GetEnvironmentVariable("ETGM_STALL_PROBE") != "1") return;
        try
        {
            stallProbeStride = StallProbeIntEnv("ETGM_STALL_PROBE_STRIDE", StallProbeDefaultStride, 1, 5);
            stallProbeMaxRows = StallProbeIntEnv("ETGM_STALL_PROBE_MAX_ROWS", StallProbeDefaultMaxRows, 1000, 4000000);
            stallProbeRender = Environment.GetEnvironmentVariable("ETGM_STALL_PROBE_RENDER") == "1";
            stallProbeRole = string.IsNullOrEmpty(role) ? "?" : role;
            Type plugin = typeof(EtgMultiplayerPlugin);
            Type np = plugin.GetNestedType("NetworkProjectile", BindingFlags.NonPublic);
            if (np == null) throw new MissingMemberException(plugin.FullName, "NetworkProjectile");
            stallProbeHostField = StallProbeField(plugin, "hostProjectiles");
            stallProbeRemoteField = StallProbeField(plugin, "remoteProjectiles");
            stallProbePendingField = StallProbeField(plugin, "pendingProjectiles");
            stallProbePreparedField = StallProbeField(plugin, "preparedProjectiles");
            stallProbeHideField = StallProbeField(plugin, "preparedHideStates");
            stallProbeNpId = StallProbeField(np, "id");
            stallProbeNpProjectile = StallProbeField(np, "projectile");
            stallProbeNpOwner = StallProbeField(np, "owner");
            stallProbeNpKind = StallProbeField(np, "kind");
            stallProbeNpSourceMillis = StallProbeField(np, "sourceMillis");
            stallProbeNpPosition = StallProbeField(np, "position");
            stallProbeNpVelocity = StallProbeField(np, "velocity");
            stallProbeLine = new StringBuilder(320);
            stallProbeCsvPath = Path.Combine(output, "stall-probe.csv");
            stallProbeWriter = new StreamWriter(stallProbeCsvPath, false, new UTF8Encoding(false), 65536);
            stallProbeWriter.WriteLine(string.Join(",", StallProbeColumns));
            stallProbeStart = Time.realtimeSinceStartup;
            stallProbeLastFlush = stallProbeStart;
            stallProbeInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += delegate { CloseStallProbe("process-exit"); };
            Log("STALL-PROBE enabled role=" + stallProbeRole + " stride=" + stallProbeStride
                + " maxRows=" + stallProbeMaxRows + " render=" + (stallProbeRender ? 1 : 0)
                + " csv=" + stallProbeCsvPath);
        }
        catch (Exception error)
        {
            stallProbeError = error.ToString();
            stallProbeStopped = true;
            try { File.WriteAllText(Path.Combine(output, "stall-probe-error.txt"), stallProbeError); }
            catch (Exception) { }
            Log("STALL-PROBE FAILED " + error);
        }
    }

    private static int StallProbeIntEnv(string name, int fallback, int min, int max)
    {
        string text = Environment.GetEnvironmentVariable(name);
        int value;
        if (string.IsNullOrEmpty(text)) return fallback;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return fallback;
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    private static FieldInfo StallProbeField(Type type, string name)
    {
        FieldInfo field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (field == null) throw new MissingFieldException(type.FullName, name);
        return field;
    }

    // 每帧 1 次（LateUpdate，与 frame-times.tsv 同帧同 real seconds 口径）。
    private void StallProbeObserveFrame()
    {
        if (!stallProbeInstalled || stallProbeStopped) return;
        try { StallProbeObserveFrameCore(); }
        catch (Exception error)
        {
            stallProbeError = error.ToString();
            CloseStallProbe("error");
            Log("STALL-PROBE frame failure " + error);
        }
    }

    private void StallProbeObserveFrameCore()
    {
        float now = Time.realtimeSinceStartup;
        stallProbeGameSeconds += Time.deltaTime;
        if (now - stallProbeStart >= StallProbeMaxSeconds) { CloseStallProbe("seconds"); return; }
        if (stallProbeRows >= stallProbeMaxRows) { CloseStallProbe("rows"); return; }
        int frame = Time.frameCount;
        float timeScale = Time.timeScale;
        bool loading = GameManager.HasInstance && GameManager.Instance.IsLoadingLevel;
        stallProbeFrameSeen.Clear();
        if (stallProbeRole == "A")
        {
            StallProbeSampleTable(stallProbeHostField, now, frame, timeScale, loading, 1, 0, 0, 0);
        }
        else
        {
            // 优先级 remote > prepared > pending；同帧同 id 去重（stallProbeFrameSeen）。
            StallProbeSampleTable(stallProbeRemoteField, now, frame, timeScale, loading, 0, 1, 0, 0);
            StallProbeSampleTable(stallProbePreparedField, now, frame, timeScale, loading, 0, 0, 1, 0);
            StallProbeSampleTable(stallProbePendingField, now, frame, timeScale, loading, 0, 0, 0, 1);
        }
        if (now - stallProbeLastFlush >= StallProbeFlushSeconds)
        {
            stallProbeWriter.Flush();
            stallProbeLastFlush = now;
        }
    }

    private void StallProbeSampleTable(FieldInfo field, float now, int frame, float timeScale, bool loading,
        int inHost, int inRemote, int inPrepared, int inPending)
    {
        object table = field.GetValue(mod);
        IDictionary dictionary = table as IDictionary;
        if (dictionary == null) return;
        foreach (DictionaryEntry entry in dictionary)
        {
            if (stallProbeRows >= stallProbeMaxRows) { stallProbeStopReason = "rows"; return; }
            uint id = (uint)entry.Key;
            int stride = stallProbeStride;
            if (stride > 1 && ((int)(id % (uint)stride) != (frame % stride))) continue;
            if (!stallProbeFrameSeen.Add(id)) continue;
            try
            {
                StallProbeWriteRow(entry.Value, id, now, frame, timeScale, loading, inHost, inRemote, inPrepared, inPending);
            }
            catch (Exception error)
            {
                stallProbeReadFailures++;
                if (stallProbeReadFailures == 1) Log("STALL-PROBE read-failure " + error);
            }
        }
    }

    private void StallProbeWriteRow(object state, uint id, float now, int frame, float timeScale, bool loading,
        int inHost, int inRemote, int inPrepared, int inPending)
    {
        Projectile projectile = (Projectile)stallProbeNpProjectile.GetValue(state);
        int owner = (int)stallProbeNpOwner.GetValue(state);
        uint stateId = (uint)stallProbeNpId.GetValue(state);
        byte kind = (byte)stallProbeNpKind.GetValue(state);
        uint sourceMillis = (uint)stallProbeNpSourceMillis.GetValue(state);
        if (stateId != id) return;
        Vector3 statePosition = (Vector3)stallProbeNpPosition.GetValue(state);
        Vector2 stateVelocity = (Vector2)stallProbeNpVelocity.GetValue(state);
        float x, y, vx, vy;
        int enabled = -1;
        int renderers = -1;
        int posSource;
        if (projectile != null)
        {
            Vector3 nativePosition = projectile.transform.position;
            Vector2 nativeVelocity = projectile.specRigidbody.Velocity;
            x = nativePosition.x; y = nativePosition.y;
            vx = nativeVelocity.x; vy = nativeVelocity.y;
            posSource = 0;
            if (inHost == 0) enabled = projectile.enabled ? 1 : 0;
            if (stallProbeRender && inHost == 0 && inRemote == 1)
                renderers = StallProbeCountRenderers(projectile, now);
        }
        else
        {
            x = statePosition.x; y = statePosition.y;
            vx = stateVelocity.x; vy = stateVelocity.y;
            posSource = 1;
        }
        int preparedHidden = -1;
        if (inHost == 0)
        {
            IDictionary hides = stallProbeHideField.GetValue(mod) as IDictionary;
            preparedHidden = (hides != null && hides.Contains(id)) ? 1 : 0;
        }
        stallProbeLine.Length = 0;
        stallProbeLine.Append(stallProbeRole).Append(',')
            .Append(now.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
            .Append(frame).Append(',')
            .Append(stallProbeGameSeconds.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
            .Append(timeScale.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
            .Append(loading ? 1 : 0).Append(',')
            .Append(id).Append(',')
            .Append(owner).Append(',')
            .Append((int)kind).Append(',')
            .Append((long)sourceMillis).Append(',')
            .Append(x.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
            .Append(y.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
            .Append(vx.ToString("F3", CultureInfo.InvariantCulture)).Append(',')
            .Append(vy.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
        if (enabled >= 0) stallProbeLine.Append(enabled);
        stallProbeLine.Append(',');
        if (renderers >= 0) stallProbeLine.Append(renderers);
        stallProbeLine.Append(',')
            .Append(posSource).Append(',')
            .Append(inHost).Append(',')
            .Append(inRemote).Append(',')
            .Append(inPending).Append(',')
            .Append(inPrepared).Append(',');
        if (preparedHidden >= 0) stallProbeLine.Append(preparedHidden);
        stallProbeWriter.WriteLine(stallProbeLine.ToString());
        stallProbeRows++;
        stallProbeIds.Add(id);
        stallProbeDistinctIds = stallProbeIds.Count;
        if (stallProbeFirstSecond < 0f) stallProbeFirstSecond = now;
        stallProbeLastSecond = now;
    }

    private int StallProbeCountRenderers(Projectile projectile, float now)
    {
        StallProbeRendererEntry entry;
        if (stallProbeRenderers.TryGetValue(projectile, out entry) && now < entry.nextAt) return entry.count;
        int count = 0;
        Renderer[] renderers = projectile.GetComponentsInChildren<Renderer>(true);
        if (renderers != null)
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null && renderers[i].enabled) count++;
        if (entry == null)
        {
            if (stallProbeRenderers.Count >= StallProbeRendererCacheLimit) stallProbeRenderers.Clear();
            entry = new StallProbeRendererEntry();
            stallProbeRenderers[projectile] = entry;
        }
        entry.count = count;
        entry.nextAt = now + 1f;
        return count;
    }

    private void CloseStallProbe(string reason)
    {
        if (stallProbeStopped) return;
        if (string.IsNullOrEmpty(reason) && !string.IsNullOrEmpty(stallProbeStopReason)) reason = stallProbeStopReason;
        stallProbeStopped = true;
        try
        {
            int csvBytes = 0;
            if (stallProbeWriter != null)
            {
                stallProbeWriter.Flush();
                stallProbeWriter.Dispose();
                stallProbeWriter = null;
                try { csvBytes = (int)new FileInfo(stallProbeCsvPath).Length; }
                catch (Exception) { }
            }
            float coverage = 0f;
            if (stallProbeFirstSecond >= 0f) coverage = stallProbeLastSecond - stallProbeFirstSecond;
            float rate = coverage > 0.001f ? stallProbeRows / coverage : 0f;
            StringBuilder json = new StringBuilder(768);
            json.Append("{\"role\":\"").Append(stallProbeRole)
                .Append("\",\"rows\":").Append(stallProbeRows)
                .Append(",\"distinctIds\":").Append(stallProbeDistinctIds)
                .Append(",\"firstSecond\":").Append(stallProbeFirstSecond.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"lastSecond\":").Append(stallProbeLastSecond.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"coverageSeconds\":").Append(coverage.ToString("F3", CultureInfo.InvariantCulture))
                .Append(",\"capReason\":\"").Append(string.IsNullOrEmpty(reason) ? "closed" : reason)
                .Append("\",\"stride\":").Append(stallProbeStride)
                .Append(",\"maxRows\":").Append(stallProbeMaxRows)
                .Append(",\"estimatedRowsPerSecond\":").Append(rate.ToString("F1", CultureInfo.InvariantCulture))
                .Append(",\"readFailures\":").Append(stallProbeReadFailures)
                .Append(",\"renderGate\":").Append(stallProbeRender ? "1" : "0")
                .Append(",\"csvBytes\":").Append(csvBytes)
                .Append(",\"csv\":\"").Append(stallProbeCsvPath.Replace("\\", "/").Replace("\"", "'"))
                .Append("\",\"error\":\"").Append(stallProbeError == null ? "" : "see-log")
                .Append("\",\"env\":{\"ETGM_STALL_PROBE\":\"1\",\"ETGM_STALL_PROBE_STRIDE\":\"")
                .Append(stallProbeStride)
                .Append("\",\"ETGM_STALL_PROBE_MAX_ROWS\":\"").Append(stallProbeMaxRows)
                .Append("\",\"ETGM_STALL_PROBE_RENDER\":\"").Append(stallProbeRender ? "1" : "0")
                .Append("\",\"ETGM_BIRTH_GROUP_OFF\":\"").Append((Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_OFF") ?? "").Replace("\"", "'"))
                .Append("\",\"ETGM_BIRTH_GROUP_TRACE\":\"").Append((Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE") ?? "").Replace("\"", "'"))
                .Append("\"}}");
            File.WriteAllText(Path.Combine(output, "stall-probe-run.json"), json.ToString());
            Log("STALL-PROBE closed reason=" + reason + " rows=" + stallProbeRows
                + " ids=" + stallProbeDistinctIds + " csvBytes=" + csvBytes + " csv=" + stallProbeCsvPath);
        }
        catch (Exception error)
        {
            stallProbeError = error.ToString();
            Log("STALL-PROBE close failure " + error);
        }
    }
}
