// #77 客机侧可复用观察器 —— 矩阵骨架（纯逻辑：不引用 UnityEngine / 游戏类型 / 任何 boss 名）。
//
// 设计约束（PREREG §7.29 / §7.29.1 / §7.29.2 / §7.29.3）：
//   * 行 = N1..N5，列 = 6 个固定观察面；探针类型是封闭 7 种 —— boss 只能填参数，不能改骨架；
//   * 参数包 schema 校验：未知键 ⇒ 红；默认值只写在骨架的 ParamDefaults 表里，参数包不得自带默认；
//   * 每格机器字段 {cell, probe, state, values, samples, reason}，state ∈ observed|phase-absent|gauge-pending|missing|not-required；
//   * 冻结记号只允许一处定义：ClientGaugeTokens.N1FieldsRetargeted（第二份字面量 ⇒ 门必红）；
//   * 命名：bossId（网络 Boss id）与 playerSlot（玩家槽位）是两个字段，README 见 PREREG §7.29.2，本文件不出现裸 slot 键。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public static class ClientGaugeTokens
{
    // 唯一一份字面量（#317 与本骨架共用；改名必须改这里，否则观察器会静默变成「能力永远缺失」）。
    public const string N1FieldsRetargeted = "gauge-pending:n1-client-fields-retargeted";
}

public sealed class ClientObservationCell
{
    public string Row;      // N1..N5
    public string Column;   // body|attachment|particles|lights|camera|audio
    public string Probe;    // 封闭 7 种
    public bool Must;       // must|nice
    public string Phase;    // intro|fight|death|wall|any
    public string Source;   // mirror|scene|product
    public string Cell { get { return Row + "." + Column; } }
}

public sealed class ClientCellSample
{
    public int Samples;
    public string Values = "-";
    public string Reason = "-";       // 缺席原因（phase-absent 的具体原因）
    public bool CapabilityMissing;    // mirror 列专用：产品未声明该能力
}

public sealed class ClientObservationParamPack
{
    public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
    public readonly List<string> UnknownKeys = new List<string>();
    public string Get(string key)
    {
        string value;
        if (Values.TryGetValue(key, out value)) return value;
        string fallback;
        return ClientObservationMatrix.ParamDefaults.TryGetValue(key, out fallback) ? fallback : null;
    }
}

public static class ClientObservationMatrix
{
    public static readonly string[] Rows = { "N1", "N2", "N3", "N4", "N5" };
    public static readonly string[] Columns = { "body", "attachment", "particles", "lights", "camera", "audio" };

    // 探针按 (行, 列) 固定；boss 不可改。
    private static readonly Dictionary<string, string> Probes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "N1.body", "clipSet" }, { "N1.attachment", "objectSet" }, { "N1.particles", "idSet" },
        { "N1.lights", "flagSet" }, { "N1.camera", "rectSet" }, { "N1.audio", "handleSet" },
        { "N2.body", "clipSet" }, { "N2.attachment", "objectSet" }, { "N2.particles", "idSet" },
        { "N2.lights", "flagSet" }, { "N2.camera", "rectSet" }, { "N2.audio", "handleSet" },
        { "N3.body", "clipSet" }, { "N3.attachment", "objectSet" }, { "N3.particles", "eventCount" },
        { "N3.lights", "flagSet" }, { "N3.camera", "rectSet" }, { "N3.audio", "handleSet" },
        { "N4.body", "clipSet" }, { "N4.attachment", "objectSet" }, { "N4.particles", "idSet" },
        { "N4.lights", "idSet" }, { "N4.camera", "rectSet" }, { "N4.audio", "handleSet" },
        { "N5.body", "clipSet" }, { "N5.attachment", "objectSet" }, { "N5.particles", "idSet" },
        { "N5.lights", "flagSet" }, { "N5.camera", "rectSet" }, { "N5.audio", "handleSet" }
    };

    // 相位按行固定。
    private static readonly Dictionary<string, string> Phases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "N1", "intro" }, { "N2", "fight" }, { "N3", "fight" }, { "N4", "death" }, { "N5", "wall" }
    };

    // 默认值只在这里写一次；参数包不得自带默认（出现 "default" 类键 ⇒ 红）。
    public static readonly Dictionary<string, string> ParamDefaults = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        { "bossGuid", "-" }, { "bossName", "-" },
        { "n1.rootClip", "-" }, { "n1.subPartNames", "-" },
        { "n2.rootClip", "-" }, { "n2.todieName", "-" }, { "n2.scepterClip", "-" },
        { "n4.lightTriple", "-" }, { "n5.wallColliders", "-" },
        { "mustRows", "N2,N4" }, { "mirrorColumn", "body" }
    };

    public static bool IsKnownParamKey(string key)
    {
        // "slot" 是禁止键：命名必须是 bossId 或 playerSlot（PREREG §7.29.2）。
        if (string.Equals(key, "slot", StringComparison.Ordinal)) return false;
        if (key.StartsWith("default", StringComparison.Ordinal)) return false;
        return ParamDefaults.ContainsKey(key);
    }

    public static ClientObservationCell[] Cells()
    {
        List<ClientObservationCell> cells = new List<ClientObservationCell>();
        foreach (string row in Rows)
            foreach (string column in Columns)
                cells.Add(new ClientObservationCell
                {
                    Row = row,
                    Column = column,
                    Probe = Probes[row + "." + column],
                    Must = string.Equals(column, "body", StringComparison.Ordinal),
                    Phase = Phases[row],
                    Source = string.Equals(column, "lights", StringComparison.Ordinal) ? "scene" : "mirror"
                });
        return cells.ToArray();
    }

    // 极简 JSON 解析：只接受 {"key":"value",…}（参数包本来就只允许字符串键值）。
    public static bool TryLoadParamPack(string json, out ClientObservationParamPack pack, out string error)
    {
        pack = new ClientObservationParamPack();
        error = "-";
        if (json == null) { error = "null-json"; return false; }
        int index = 0;
        while (index < json.Length)
        {
            int keyStart = json.IndexOf((char)34, index);
            if (keyStart < 0) break;
            int keyEnd = json.IndexOf((char)34, keyStart + 1);
            if (keyEnd < 0) { error = "unterminated-key"; return false; }
            string key = json.Substring(keyStart + 1, keyEnd - keyStart - 1);
            int colon = json.IndexOf(':', keyEnd);
            if (colon < 0) { error = "missing-colon:" + key; return false; }
            int valueStart = json.IndexOf((char)34, colon);
            int valueEnd = valueStart < 0 ? -1 : json.IndexOf((char)34, valueStart + 1);
            if (valueStart < 0 || valueEnd < 0) { error = "missing-value:" + key; return false; }
            string value = json.Substring(valueStart + 1, valueEnd - valueStart - 1);
            if (!IsKnownParamKey(key)) pack.UnknownKeys.Add(key);
            else pack.Values[key] = value;
            index = valueEnd + 1;
        }
        if (pack.UnknownKeys.Count > 0) { error = "unknown-keys:" + string.Join(",", pack.UnknownKeys.ToArray()); return false; }
        return true;
    }

    public static string StateOf(ClientObservationCell cell, ClientCellSample sample)
    {
        if (cell == null || sample == null) return "missing";
        if (!cell.Must && sample.Samples <= 0) return "not-required";
        if (string.Equals(cell.Source, "mirror", StringComparison.Ordinal) && sample.CapabilityMissing
            && sample.Samples <= 0) return ClientGaugeTokens.N1FieldsRetargeted;
        if (sample.Samples <= 0) return "phase-absent";
        return sample.Values == null || sample.Values == "-" ? "missing" : "observed";
    }

    public static bool IsObserved(string state)
    {
        return string.Equals(state, "observed", StringComparison.Ordinal);
    }

    // 行汇总：must 格里有 observed ⇒ 该行 observed；否则取该行非 not-required 原因去重并集。
    public static string RowVerdict(string row, ClientObservationCell[] cells, Dictionary<string, ClientCellSample> samples,
        out string reason)
    {
        reason = "-";
        List<string> reasons = new List<string>();
        bool observed = false;
        foreach (ClientObservationCell cell in cells)
        {
            if (!string.Equals(cell.Row, row, StringComparison.Ordinal)) continue;
            ClientCellSample sample;
            if (!samples.TryGetValue(cell.Cell, out sample)) sample = new ClientCellSample();
            string state = StateOf(cell, sample);
            if (!cell.Must) continue;
            if (IsObserved(state)) observed = true;
            else reasons.Add(state + ":" + (sample.Samples <= 0 ? sample.Reason : "no-values"));
        }
        if (observed) return "observed";
        reason = string.Join(";", reasons.ToArray());
        return reasons.Count == 0 ? "phase-absent:no-must-cells" : "unobserved";
    }

    public static string Json(string cell, string probe, string state, string values, int samples, string reason)
    {
        StringBuilder text = new StringBuilder();
        text.Append("{\"cell\":\"").Append(Escape(cell)).Append("\",\"probe\":\"").Append(Escape(probe))
            .Append("\",\"state\":\"").Append(Escape(state)).Append("\",\"values\":\"").Append(Escape(values))
            .Append("\",\"samples\":").Append(samples.ToString(CultureInfo.InvariantCulture))
            .Append(",\"reason\":\"").Append(Escape(reason)).Append("\"}");
        return text.ToString();
    }

    public static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value)) return "-";
        return value.Replace("\\", "\\\\").Replace("\u0022", "\\\u0022").Replace("\n", " ").Replace("\r", " ");
    }
}
