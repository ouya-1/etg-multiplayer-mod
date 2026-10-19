// #19 原生读数夹具（I19-C2）：在真实游戏进程里反射读取产品的 ID 前缀/会话 tag，不改产品行为。
// 由 tests/test_issue19_native.ps1 编译成 BepInEx 插件并启动：
//   -etgm-issue19-out DIR   输出目录（native-fixture-result.json / 本文件日志）
//
// 固定用例（task-2 metis 计划修订版 §2.B）：唯一用例 I19-ID-PREFIX-NATIVE ——
//   DiagnosticIdPrefix()==角色字母+WireProtocol.Revision、无会话 DiagnosticSessionTag()=="00000000"。
// R1（主菜单/前厅入口）已整段撤掉：本夹具不再做任何 UI/暂停/关卡流程，环境快照与还原由 runner 审计。
//
// 边界（写进结果，不代表通过）：
//   * 只覆盖单机 S 前缀；H/C 角色前缀、真实会话 tag 轮换未覆盖。
//   * 不注入实体键鼠/手柄，不发起上传/取回/撤回（runner 写空 AppSecret；本夹具不点击任何行）。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

[BepInPlugin("com.local.etg.multiplayer.issue19native", "EtG #19 Native Scenario", "1.0.0")]
[BepInDependency(EtgMultiplayerPlugin.PluginGuid)]
public sealed class Issue19NativeScenario : BaseUnityPlugin
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    private sealed class CaseRecord
    {
        public string Id;
        public bool Pass;
        public string Detail;
    }

    private readonly List<CaseRecord> cases = new List<CaseRecord>();
    private readonly List<string> boundaries = new List<string>();
    private StreamWriter report;
    private string outDirectory;
    private string runId;
    private string startedUtc;
    private string fatalError = "";
    private EtgMultiplayerPlugin mod;

    private IEnumerator Start()
    {
        if (Argument("-etgm-issue19-out") == null) yield break;
        outDirectory = Argument("-etgm-issue19-out");
        try { Directory.CreateDirectory(outDirectory); } catch (Exception) { }
        report = new StreamWriter(Path.Combine(outDirectory, "native-fixture-log.txt"), false,
            new UTF8Encoding(false));
        report.AutoFlush = true;
        startedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
        runId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        Note("START runId=" + runId + " out=" + outDirectory);
        boundaries.Add("no UI/pause/level flow: I19-R1-* was cancelled; only reflection reads of ID prefix/session tag.");
        boundaries.Add("physical keyboard/mouse/gamepad hardware is not injected and no UI row is clicked.");
        boundaries.Add("only the solo S role prefix is covered natively; H/C prefixes and real session tag rotation are not.");
        boundaries.Add("no real upload/fetch/recall is attempted: the runner writes [Diagnostic] AppSecret empty.");

        yield return WaitForEnvironment(90f);
        if (mod == null)
        {
            fatalError = "product plugin instance never appeared";
            Note("FATAL " + fatalError);
        }
        else
        {
            RunIdPrefixCase();
        }

        EnsureExpectedCases();
        WriteResult();
        yield return null;
        yield return null;
        try { report.Flush(); report.Dispose(); report = null; } catch (Exception) { }
        Application.Quit();
    }

    private void RunIdPrefixCase()
    {
        string caseId = "I19-ID-PREFIX-NATIVE";
        StringBuilder notes = new StringBuilder();
        bool ok = true;
        string prefix = InvokeString("DiagnosticIdPrefix");
        string tag = InvokeString("DiagnosticSessionTag");
        string revision = WireProtocol.Revision.ToString(CultureInfo.InvariantCulture);
        ok = Require(ok, !string.IsNullOrEmpty(prefix), "prefix=" + (prefix ?? "null"), notes);
        ok = Require(ok, prefix == "S" + revision, "prefix==S+Revision expected=S" + revision, notes);
        ok = Require(ok, tag == "00000000", "sessionTag=00000000 actual=" + (tag ?? "null"), notes);
        ok = Require(ok, prefix != null && prefix.Length >= 2 && prefix[0] == 'S', "soloRoleLetter=S", notes);
        Case(caseId, ok, notes.ToString());
    }

    private IEnumerator WaitForEnvironment(float seconds)
    {
        float deadline = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < deadline)
        {
            mod = EtgMultiplayerPlugin.Instance;
            if (mod != null && GameManager.Instance != null && !GameManager.Instance.IsLoadingLevel)
            {
                Note("ENV plugin instance ready");
                yield break;
            }
            yield return null;
        }
        mod = EtgMultiplayerPlugin.Instance;
        Note("ENV wait timed out mod=" + (mod != null));
    }

    private string InvokeString(string method)
    {
        try
        {
            MethodInfo info = typeof(EtgMultiplayerPlugin).GetMethod(method, Hidden);
            if (info == null) return null;
            object value = info.Invoke(mod, null);
            return value == null ? null : value.ToString();
        }
        catch (Exception e) { Note("INVOKE-FAIL " + method + ": " + Flatten(e)); return null; }
    }

    private void Case(string id, bool pass, string detail)
    {
        cases.Add(new CaseRecord { Id = id, Pass = pass, Detail = detail });
        Note((pass ? "PASS " : "FAIL ") + id + " " + detail);
    }

    private static bool Require(bool current, bool condition, string label, StringBuilder notes)
    {
        if (!condition)
        {
            if (notes.Length > 0) notes.Append("; ");
            notes.Append(label);
        }
        return current && condition;
    }

    private void EnsureExpectedCases()
    {
        string[] expected = new string[] { "I19-ID-PREFIX-NATIVE" };
        foreach (string id in expected)
        {
            bool present = false;
            foreach (CaseRecord record in cases) if (record.Id == id) { present = true; break; }
            if (!present)
                Case(id, false, "case not executed in this run" + (fatalError.Length > 0 ? "; " + fatalError : ""));
        }
    }

    private void WriteResult()
    {
        try
        {
            StringBuilder json = new StringBuilder();
            json.Append("{\"schema\":1,\"caseSet\":\"I19-NATIVE\"");
            json.Append(",\"runId\":\"").Append(Json(runId)).Append('"');
            json.Append(",\"started\":\"").Append(Json(startedUtc)).Append('"');
            json.Append(",\"completed\":\"").Append(Json(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture))).Append('"');
            json.Append(",\"unityVersion\":\"").Append(Json(Application.unityVersion)).Append('"');
            json.Append(",\"screen\":\"").Append(Json(Screen.width + "x" + Screen.height)).Append('"');
            json.Append(",\"fatalError\":\"").Append(Json(fatalError)).Append('"');
            json.Append(",\"cases\":[");
            for (int i = 0; i < cases.Count; i++)
            {
                if (i > 0) json.Append(',');
                CaseRecord record = cases[i];
                json.Append("{\"id\":\"").Append(Json(record.Id)).Append('"');
                json.Append(",\"status\":\"").Append(record.Pass ? "PASS" : "FAIL").Append('"');
                json.Append(",\"detail\":\"").Append(Json(record.Detail)).Append("\"}");
            }
            json.Append(']');
            json.Append(",\"facts\":{");
            json.Append("\"modInstance\":").Append(mod != null ? "true" : "false");
            json.Append(",\"protocolRevision\":").Append(WireProtocol.Revision.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"idPrefix\":\"").Append(Json(InvokeString("DiagnosticIdPrefix"))).Append('"');
            json.Append(",\"sessionTag\":\"").Append(Json(InvokeString("DiagnosticSessionTag"))).Append('"');
            json.Append('}');
            json.Append(",\"boundaries\":[");
            for (int i = 0; i < boundaries.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"').Append(Json(boundaries[i])).Append('"');
            }
            json.Append("]}");
            string path = Path.Combine(outDirectory, "native-fixture-result.json");
            File.WriteAllText(path, json.ToString(), new UTF8Encoding(false));
            Note("RESULT written " + path);
        }
        catch (Exception e)
        {
            Note("RESULT-WRITE-FAIL " + Flatten(e));
        }
    }

    private static string Json(string value)
    {
        if (value == null) return "";
        StringBuilder text = new StringBuilder(value.Length + 16);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                default:
                    if (c < ' ') text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else text.Append(c);
                    break;
            }
        }
        return text.ToString();
    }

    private static string Flatten(Exception e)
    {
        if (e == null) return "unknown";
        StringBuilder text = new StringBuilder();
        Exception current = e;
        int depth = 0;
        while (current != null && depth < 4)
        {
            if (depth > 0) text.Append(" <- ");
            text.Append(current.GetType().Name).Append(": ").Append(current.Message);
            current = current.InnerException;
            depth++;
        }
        return text.ToString();
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length; i++)
        {
            if (!string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) continue;
            return i + 1 < args.Length ? args[i + 1] : "";
        }
        return null;
    }

    private void Note(string message)
    {
        if (report == null) return;
        try
        {
            report.WriteLine("[i19] t=" + Time.realtimeSinceStartup.ToString("F1", CultureInfo.InvariantCulture)
                + " " + message);
        }
        catch (Exception) { }
    }
}
