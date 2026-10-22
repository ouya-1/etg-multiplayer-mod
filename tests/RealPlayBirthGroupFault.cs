using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

// #248c T4：出生组定向注入（test-only，产品 DLL 不变）。
// #248d：选组状态机整体搬进 tests/BirthGroupFaultSelection.cs（纯核心，离线可编译断言）；
//         本文件只保留 Harmony plumbing：门/缝定位/自检/CSV 落盘/反射投递/close。
// 门：ETGM_BIRTH_GROUP_FAULT 未设 ⇒ 零安装/零分配/零文件；ETGM_BIRTH_GROUP_FAULT_ROLE 缺省 B（只注入接收端）。
// 变体 rank 按 groupKey 升序：第 1 个=clean(w0)，第 2..5 个=w1 drop / w2 dup / w3 reorder-late / w4 reorder-beyond。
// 判据不在本文件：analyzer 读 birth-group-inject.csv。
public sealed partial class RealPlayProbe
{
    private const string FaultModeEnvironmentVariable = "ETGM_BIRTH_GROUP_FAULT";
    private const string FaultRoleEnvironmentVariable = "ETGM_BIRTH_GROUP_FAULT_ROLE";
    private const float FaultLateReleaseSeconds = 0.50f;
    private const float FaultMaximumSeconds = 120f;
    private const float FaultFlushSeconds = 1f;
    private const int FaultMaximumRows = 20000;

    private bool faultInstalled, faultStopped, faultSelfCheckWritten;
    private string faultMode, faultRoleTarget, faultError, faultCsvPath;
    private float faultStart, faultLastFlush;
    private int faultRows, faultRowCursor, faultInFlight, faultSelfCheckPass, faultSelfCheckFail;
    private StreamWriter faultWriter;
    private MethodInfo faultSnapshotMethod, faultSealMethod;
    private FieldInfo faultInstanceField;
    private object faultPluginInstance;
    private BirthGroupFaultCore faultCore;
    private readonly List<string> faultSelfCheckDetail = new List<string>();

    private void InstallBirthGroupFault(Harmony observation)
    {
        string mode = NormalizeFaultMode(Environment.GetEnvironmentVariable(FaultModeEnvironmentVariable));
        if (string.IsNullOrEmpty(mode)) return;
        faultMode = mode;
        faultRoleTarget = Environment.GetEnvironmentVariable(FaultRoleEnvironmentVariable);
        if (string.IsNullOrEmpty(faultRoleTarget)) faultRoleTarget = "B";
        try
        {
            if (!FaultRoleMatches()) { WriteFaultSelfCheckFile("role-gate"); return; }
            faultSnapshotMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleProjectileSnapshot",
                new Type[] { typeof(byte[]) });
            faultSealMethod = AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleBirthGroupSeal",
                new Type[] { typeof(byte[]) });
            MethodInfo drain = AccessTools.Method(typeof(EtgMultiplayerPlugin), "TickProjectileSync");
            faultInstanceField = AccessTools.Field(typeof(EtgMultiplayerPlugin), "Instance");
            if (faultSnapshotMethod == null || faultSealMethod == null || drain == null || faultInstanceField == null)
                throw new MissingMethodException("birth-group-fault: product seams missing");
            faultPluginInstance = faultInstanceField.GetValue(null);
            if (faultPluginInstance == null) throw new InvalidOperationException("birth-group-fault: plugin instance missing");
            faultCore = new BirthGroupFaultCore(mode, role, faultRoleTarget, FaultLateReleaseSeconds);
            RunFaultSelectionSelfCheck();
            if (faultSelfCheckFail > 0)
            {
                faultStopped = true;
                WriteFaultSelfCheckFile("selfcheck-failed");
                Log("BIRTH-GROUP-FAULT selfcheck FAILED detail=" + string.Join(";", faultSelfCheckDetail.ToArray()));
                return;
            }
            faultCsvPath = Path.Combine(output, "birth-group-inject.csv");
            faultWriter = new StreamWriter(faultCsvPath, false, new UTF8Encoding(false), 8192);
            faultWriter.WriteLine(BirthGroupFaultCore.Columns);
            faultStart = Time.realtimeSinceStartup;
            faultLastFlush = faultStart;
            observation.Patch(faultSnapshotMethod,
                prefix: new HarmonyMethod(typeof(RealPlayProbe), "BirthGroupFaultBefore") { priority = Priority.First });
            observation.Patch(faultSealMethod,
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "BirthGroupFaultSeal"));
            observation.Patch(drain,
                postfix: new HarmonyMethod(typeof(RealPlayProbe), "BirthGroupFaultDrain"));
            faultInstalled = true;
            AppDomain.CurrentDomain.ProcessExit += delegate { CloseBirthGroupFault("process-exit"); };
            WriteFaultSelfCheckFile("installed");
            Log("BIRTH-GROUP-FAULT enabled mode=" + faultMode + " role=" + (role == null ? "?" : role)
                + " roleTarget=" + faultRoleTarget + " csv=" + faultCsvPath);
        }
        catch (Exception error)
        {
            faultError = error.ToString();
            faultStopped = true;
            WriteFaultSelfCheckFile("install-failed");
            Log("BIRTH-GROUP-FAULT FAILED " + error);
        }
    }

    private static string NormalizeFaultMode(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        string value = raw.Trim().ToLowerInvariant();
        if (value.Length == 0) return null;
        if (value == "waves" || value == "all" || value == "all4") return "waves";
        if (value == "drop-member" || value == "drop") return "drop-member";
        if (value == "dup-member" || value == "dup" || value == "duplicate") return "dup-member";
        if (value == "reorder-late" || value == "late") return "reorder-late";
        if (value == "reorder-beyond" || value == "beyond") return "reorder-beyond";
        return null;
    }

    private bool FaultRoleMatches()
    {
        string current = role == null ? "" : role;
        return string.Equals(current, faultRoleTarget == null ? "B" : faultRoleTarget, StringComparison.OrdinalIgnoreCase);
    }

    private void RunFaultSelectionSelfCheck()
    {
        faultSelfCheckPass = 0;
        faultSelfCheckFail = 0;
        faultSelfCheckDetail.Clear();
        // ① 普通 live 包：id 已知 ⇒ 不入选
        FaultSelfCheckCase("live-known-id", BirthGroupFaultCore.IsCandidateGroup(false, 3), false);
        // ② 成员包：全新生 id、3 包 ⇒ 入选
        FaultSelfCheckCase("member-new-ids-3-packets", BirthGroupFaultCore.IsCandidateGroup(true, 3), true);
        // ③ 全新生 id 但仅 2 包 ⇒ 不入选（原样放行）
        FaultSelfCheckCase("member-new-ids-2-packets", BirthGroupFaultCore.IsCandidateGroup(true, 2), false);
        // ④ 重放 id 复入 ⇒ 不二次分类
        HashSet<uint> seen = new HashSet<uint>();
        seen.Add(7u);
        bool allNew = !seen.Contains(7u);
        FaultSelfCheckCase("replay-id-reentry", BirthGroupFaultCore.IsCandidateGroup(allNew, 4), false);
    }

    private void FaultSelfCheckCase(string name, bool actual, bool expected)
    {
        if (actual == expected)
        {
            faultSelfCheckPass++;
            faultSelfCheckDetail.Add(name + "=ok");
        }
        else
        {
            faultSelfCheckFail++;
            faultSelfCheckDetail.Add(name + "=expected:" + (expected ? "1" : "0") + ",actual:" + (actual ? "1" : "0"));
        }
    }

    private void WriteFaultSelfCheckFile(string reason)
    {
        if (faultSelfCheckWritten) return;
        faultSelfCheckWritten = true;
        if (output == null) return;
        try
        {
            StringBuilder json = new StringBuilder(768);
            json.Append("{\"schema\":1,\"reason\":\"").Append(FaultJsonText(reason)).Append('"');
            json.Append(",\"role\":\"").Append(FaultJsonText(role)).Append('"');
            json.Append(",\"mode\":\"").Append(FaultJsonText(faultMode)).Append('"');
            json.Append(",\"roleTarget\":\"").Append(FaultJsonText(faultRoleTarget)).Append('"');
            json.Append(",\"traceEnv\":\"").Append(FaultJsonText(Environment.GetEnvironmentVariable("ETGM_BIRTH_GROUP_TRACE"))).Append('"');
            json.Append(",\"installed\":").Append(faultInstalled ? "true" : "false");
            json.Append(",\"cases\":").Append((faultSelfCheckPass + faultSelfCheckFail).ToString(CultureInfo.InvariantCulture));
            json.Append(",\"pass\":").Append(faultSelfCheckPass.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"fail\":").Append(faultSelfCheckFail.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"lateReleaseSeconds\":").Append(FaultLateReleaseSeconds.ToString("R", CultureInfo.InvariantCulture));
            json.Append(",\"detail\":[");
            for (int i = 0; i < faultSelfCheckDetail.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"').Append(FaultJsonText(faultSelfCheckDetail[i])).Append('"');
            }
            json.Append("],\"error\":\"").Append(FaultJsonText(faultError)).Append("\"}");
            File.WriteAllText(Path.Combine(output, "birth-group-fault-selfcheck.json"), json.ToString());
        }
        catch (Exception) { }
    }

    private static string FaultJsonText(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        return value.Replace("\\", "/").Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");
    }

    // ---- Harmony handlers（全部 static；失败不向产品线程抛异常） ----

    private static bool BirthGroupFaultBefore(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.faultInstalled || probe.faultStopped) return true;
        if (probe.faultInFlight > 0) return true;
        try
        {
            bool forward = probe.faultCore.OnMemberPacket(packet, Time.frameCount, Time.unscaledTime);
            probe.FlushFaultRows();
            probe.RunFaultDeliveries();
            return forward;
        }
        catch (Exception error) { probe.FaultRecordError(error); return true; }
    }

    private static void BirthGroupFaultSeal(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.faultInstalled || probe.faultStopped) return;
        if (probe.faultInFlight > 0) return;
        try
        {
            probe.faultCore.OnSeal(packet, Time.frameCount, Time.unscaledTime);
            probe.FlushFaultRows();
            probe.RunFaultDeliveries();
        }
        catch (Exception error) { probe.FaultRecordError(error); }
    }

    private static void BirthGroupFaultDrain()
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.faultInstalled || probe.faultStopped) return;
        try
        {
            float now = Time.unscaledTime;
            probe.faultCore.OnDrain(Time.frameCount, now);
            probe.FlushFaultRows();
            probe.RunFaultDeliveries();
            if (probe.faultWriter != null && now - probe.faultLastFlush >= FaultFlushSeconds)
            {
                probe.faultLastFlush = now;
                probe.faultWriter.Flush();
            }
            if (now - probe.faultStart > FaultMaximumSeconds) probe.FaultClose("time-limit");
            else if (probe.faultRows >= FaultMaximumRows) probe.FaultClose("row-limit");
        }
        catch (Exception error) { probe.FaultRecordError(error); }
    }

    // 核心产出的行按序落盘（每钩子调用后排空，保持与 #248c 相同的行序）。
    private void FlushFaultRows()
    {
        if (faultCore == null) return;
        while (faultRowCursor < faultCore.RowCount)
        {
            BirthGroupFaultRow row = faultCore.RowAt(faultRowCursor);
            faultRowCursor++;
            if (row == null || faultWriter == null) continue;
            try
            {
                faultWriter.WriteLine(faultCore.FormatRow(row));
                faultRows++;
            }
            catch (Exception error) { faultError = error.GetType().Name + ": " + error.Message; }
        }
    }

    // 核心只排队；真正的产品投递（含重入 guard）留在 plumbing。
    private void RunFaultDeliveries()
    {
        if (faultCore == null) return;
        int count = faultCore.DeliveryCount;
        for (int i = 0; i < count; i++)
        {
            BirthGroupFaultDelivery delivery = faultCore.DeliveryAt(i);
            if (delivery == null || delivery.Payload == null) continue;
            try
            {
                faultInFlight++;
                if (faultPluginInstance == null) faultPluginInstance = faultInstanceField.GetValue(null);
                faultSnapshotMethod.Invoke(faultPluginInstance, new object[] { delivery.Payload });
            }
            finally
            {
                faultInFlight--;
            }
        }
        faultCore.ClearDeliveries();
    }

    private void FaultRecordError(Exception error)
    {
        faultError = error.GetType().Name + ": " + error.Message;
        if (faultCore != null)
        {
            faultCore.NewErrorRow(Time.frameCount, Time.unscaledTime, faultError);
            FlushFaultRows();
        }
        Log("BIRTH-GROUP-FAULT error " + error.GetType().Name + ": " + error.Message);
    }

    // B2：probe-close 钩子（幂等；未安装时零副作用）。放在 W1 close 之前，保证 run.json 读到终态摘要。
    internal void CloseBirthGroupFault(string reason)
    {
        if (!faultInstalled) return;
        FaultClose(reason);
    }

    private void FaultClose(string reason)
    {
        if (faultStopped) return;
        faultStopped = true;
        try
        {
            if (faultCore != null)
            {
                faultCore.Close(Time.frameCount, Time.unscaledTime);
                FlushFaultRows();
            }
            if (faultWriter != null) { faultWriter.Flush(); faultWriter.Dispose(); faultWriter = null; }
            Log("BIRTH-GROUP-FAULT closed " + reason + " rows=" + faultRows + " confirmed="
                + (faultCore == null ? 0 : faultCore.ConfirmOrder));
        }
        catch (Exception error) { faultError = error.GetType().Name + ": " + error.Message; }
    }

    // run.json / close receipt 用的稳定摘要。
    internal string BirthGroupFaultSummary()
    {
        if (string.IsNullOrEmpty(faultMode)) return "";
        if (faultCore == null) return "mode=" + faultMode + ";roleTarget=" + faultRoleTarget + ";installed=0";
        return faultCore.Summary(faultInstalled);
    }

    internal List<uint> BirthGroupFaultSelectedKeys()
    {
        if (faultCore == null) return new List<uint>();
        return faultCore.ConfirmedKeys();
    }

    internal string BirthGroupFaultVariantText()
    {
        return faultCore == null ? "" : faultCore.VariantText();
    }

    internal string BirthGroupFaultSelectedKeyText()
    {
        return faultCore == null ? "" : faultCore.KeyText();
    }
}
