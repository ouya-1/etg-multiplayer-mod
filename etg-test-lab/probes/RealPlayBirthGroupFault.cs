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
    private BirthGroupFaultSelection faultCore;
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
            faultCore = new BirthGroupFaultSelection(mode, role, faultRoleTarget, FaultLateReleaseSeconds);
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
            faultWriter.WriteLine(BirthGroupFaultSelection.Columns);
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

    // D9：安装自检驱动**同一个 core**跑合成序列（含 live-collision 红用例），失败则不安装。
    private void RunFaultSelectionSelfCheck()
    {
        faultSelfCheckPass = 0;
        faultSelfCheckFail = 0;
        faultSelfCheckDetail.Clear();
        BirthGroupFaultSelection self = new BirthGroupFaultSelection("waves", "B", "B", FaultLateReleaseSeconds);
        int[] wave0 = FaultSelfCheckRange(19, 67);
        int[] wave1 = FaultSelfCheckRange(68, 115);
        // ① 干净出生组（3 个成员包 + 封口）⇒ 确认且 = clean(w0)
        FaultSelfCheckFeed(self, 38801u, wave0, 100, 1.0f);
        FaultSelfCheckCase("fresh-group-confirmed", self.ConfirmOrder == 1, true);
        // ② 同键 3 个 live 分包（id 全已知）先到 + 3 个成员包 + 封口 ⇒ 仍必须确认该组
        FaultSelfCheckLive(self, 40450u, wave0, 200, 2.0f);
        FaultSelfCheckFeed(self, 40450u, wave1, 200, 2.0f);
        FaultSelfCheckCase("live-collision-group-confirmed", self.ConfirmOrder == 2, true);
        FaultSelfCheckCase("live-collision-not-swallowed",
            self.VariantText() == "38801=clean/40450=drop-member", true);
        FaultSelfCheckCase("live-packets-skipped", self.LiveSkipped == 3, true);
        int confirmSkip = 0;
        for (int i = 0; i < self.RowCount; i++)
        {
            BirthGroupFaultRow row = self.RowAt(i);
            if (row != null && row.Action == "confirm-skip") confirmSkip++;
        }
        FaultSelfCheckCase("no-confirm-skip-rows", confirmSkip == 0, true);
        FaultSelfCheckCase("per-packet-formula",
            BirthGroupFaultSelection.IsCandidatePacket(true) && !BirthGroupFaultSelection.IsCandidatePacket(false)
            && BirthGroupFaultSelection.ConfirmsCandidate(3) && !BirthGroupFaultSelection.ConfirmsCandidate(2), true);
    }

    private static int[] FaultSelfCheckRange(int first, int last)
    {
        int[] ids = new int[last - first + 1];
        for (int i = 0; i < ids.Length; i++) ids[i] = first + i;
        return ids;
    }

    private static byte[] FaultSelfCheckPacket(uint key, int[] ids, int start, int count)
    {
        byte[] packet = new byte[BirthGroupFaultSelection.HeaderSize + count * BirthGroupFaultSelection.RecordSize];
        packet[4] = 0x30;
        packet[6] = (byte)count;
        packet[7] = 0;
        BirthGroupFaultSelection.WriteU32(packet, 12, key);
        for (int i = 0; i < count; i++)
            BirthGroupFaultSelection.WriteU32(packet, BirthGroupFaultSelection.HeaderSize + i * BirthGroupFaultSelection.RecordSize,
                (uint)ids[start + i]);
        return packet;
    }

    private static byte[] FaultSelfCheckSeal(uint key, int total)
    {
        byte[] packet = new byte[16];
        BirthGroupFaultSelection.WriteU32(packet, 0, BirthGroupFaultSelection.SealMagic);
        packet[4] = 0x30;
        packet[6] = 0;
        packet[7] = 0;
        BirthGroupFaultSelection.WriteU32(packet, 8, (uint)total);
        BirthGroupFaultSelection.WriteU32(packet, 12, key);
        return packet;
    }

    private static void FaultSelfCheckFeed(BirthGroupFaultSelection target, uint key, int[] ids, int frame, float seconds)
    {
        int offset = 0;
        while (offset < ids.Length)
        {
            int count = Math.Min(23, ids.Length - offset);
            target.OnMemberPacket(FaultSelfCheckPacket(key, ids, offset, count), frame, seconds);
            offset += count;
        }
        target.OnSeal(FaultSelfCheckSeal(key, ids.Length), frame + 1, seconds + 0.0167f);
    }

    private static void FaultSelfCheckLive(BirthGroupFaultSelection target, uint key, int[] knownIds, int frame, float seconds)
    {
        int offset = 0;
        while (offset < knownIds.Length)
        {
            int count = Math.Min(23, knownIds.Length - offset);
            target.OnMemberPacket(FaultSelfCheckPacket(key, knownIds, offset, count), frame, seconds);
            offset += count;
        }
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
