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
// 门：ETGM_BIRTH_GROUP_FAULT 未设 ⇒ 零安装/零分配/零文件；ETGM_BIRTH_GROUP_FAULT_ROLE 缺省 B（只注入接收端）。
// 谓词（momus R1）：同一 batchKey 的 count>0 的 0x30 包，若其全部 record id 均为本 probe 首见、且该 key 包数 >=3，
// 则视为出生组候选；第 2 包先扣留（prefix 返回 false），第 3 包到达即确认；确认后按变体动作。
// 选组：按确认序，第 1 个=clean(w0)，第 2..5 个=w1 drop / w2 dup / w3 reorder-late(SealAt+0) / w4 reorder-beyond(SealAt+350ms)。
// 判据不在本文件：analyzer 读 birth-group-inject.csv。
public sealed partial class RealPlayProbe
{
    // 纯静态选择谓词（install 自检直接调用；Unity-free、可离线断言）。
    internal static class BirthGroupFaultSelection
    {
        internal static bool IsCandidate(bool allIdsNew, int packetCount)
        {
            return allIdsNew && packetCount >= 3;
        }
    }

    private const string FaultModeEnvironmentVariable = "ETGM_BIRTH_GROUP_FAULT";
    private const string FaultRoleEnvironmentVariable = "ETGM_BIRTH_GROUP_FAULT_ROLE";
    private const int FaultHeaderSize = 16;
    private const int FaultRecordSize = 48;
    private const int FaultMaximumRecordCount = 512;
    private const int FaultVariantClean = 0;
    private const int FaultVariantDrop = 1;
    private const int FaultVariantDuplicate = 2;
    private const int FaultVariantSealRelease = 3;
    private const int FaultVariantLate = 4;
    private const float FaultLateReleaseSeconds = 0.35f;
    private const float FaultMaximumSeconds = 120f;
    private const float FaultFlushSeconds = 1f;
    private const int FaultMaximumRows = 20000;
    private const uint FaultSealMagic = 0x4D475445u;

    private static readonly string[] FaultColumns = {
        "role","mode","frame","seconds","action","groupKey","variant","packetSeq","recordCount",
        "delayMs","dueSeconds","sealSeen","releaseFrame","releaseSeconds","delivered","applied","error","ids"
    };

    private bool faultInstalled, faultStopped, faultSelfCheckWritten;
    private string faultMode, faultRoleTarget, faultError, faultCsvPath;
    private float faultStart, faultLastFlush;
    private int faultRows, faultConfirmOrder, faultInFlight, faultSelfCheckPass, faultSelfCheckFail;
    private bool faultOrderAnomaly;
    private readonly List<uint> faultConfirmedKeys = new List<uint>();
    private StreamWriter faultWriter;
    private StringBuilder faultLine;
    private MethodInfo faultSnapshotMethod, faultSealMethod;
    private FieldInfo faultInstanceField;
    private object faultPluginInstance;
    private readonly Dictionary<uint, FaultGroupState> faultGroupsByKey = new Dictionary<uint, FaultGroupState>();
    private readonly List<uint> faultGroupOrder = new List<uint>();
    private readonly HashSet<uint> faultSeenIds = new HashSet<uint>();
    private readonly List<string> faultSelfCheckDetail = new List<string>();

    private sealed class FaultGroupState
    {
        internal uint Key;
        internal int Packets;
        internal int FirstFrame;
        internal float FirstSeconds;
        internal bool AllIdsNew;
        internal byte[] Held;
        internal int HeldRecords;
        internal int HeldPacketSeq;
        internal bool Confirmed;
        internal bool Released;
        internal bool Applied;
        internal int Variant;
        internal bool SealSeen;
        internal float SealAt;
        internal int SealFrame;
        internal int ReleaseFrame;
        internal float ReleaseSeconds;
        internal string Note;
        internal string Ids;
        internal string HeldIds;
    }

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
            faultWriter.WriteLine(string.Join(",", FaultColumns));
            faultLine = new StringBuilder(320);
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
        FaultSelfCheckCase("live-known-id", BirthGroupFaultSelection.IsCandidate(false, 3), false);
        // ② 成员包：全新生 id、3 包 ⇒ 入选
        FaultSelfCheckCase("member-new-ids-3-packets", BirthGroupFaultSelection.IsCandidate(true, 3), true);
        // ③ 全新生 id 但仅 2 包 ⇒ 不入选（原样放行）
        FaultSelfCheckCase("member-new-ids-2-packets", BirthGroupFaultSelection.IsCandidate(true, 2), false);
        // ④ 重放 id 复入 ⇒ 不二次分类
        HashSet<uint> seen = new HashSet<uint>();
        seen.Add(7u);
        bool allNew = !seen.Contains(7u);
        FaultSelfCheckCase("replay-id-reentry", BirthGroupFaultSelection.IsCandidate(allNew, 4), false);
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
        try { return probe.FaultMemberPrefix(packet); }
        catch (Exception error) { probe.FaultRecordError(error); return true; }
    }

    private static void BirthGroupFaultSeal(byte[] packet)
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.faultInstalled || probe.faultStopped) return;
        if (probe.faultInFlight > 0) return;
        try { probe.FaultSealObserved(packet); }
        catch (Exception error) { probe.FaultRecordError(error); }
    }

    private static void BirthGroupFaultDrain()
    {
        RealPlayProbe probe = instance;
        if (probe == null || !probe.faultInstalled || probe.faultStopped) return;
        try { probe.FaultDrainCore(); }
        catch (Exception error) { probe.FaultRecordError(error); }
    }

    // ---- 注入状态机 ----

    private bool FaultMemberPrefix(byte[] packet)
    {
        if (!FaultIsMemberPacket(packet)) return true;
        if (!FaultRoleMatches()) return true;
        uint key = FaultReadU32(packet, 12);
        if (key == 0u) return true;
        int count = packet[6];
        FaultGroupState state = FaultGroupGetOrCreate(key);
        state.Ids = FaultIdList(packet, count);
        state.Packets++;
        if (state.Packets == 1)
        {
            state.FirstFrame = Time.frameCount;
            state.FirstSeconds = Time.unscaledTime;
        }
        bool allNew = FaultIdsAllNew(packet, count);
        if (!allNew) state.AllIdsNew = false;
        FaultMarkIds(packet, count);
        if (state.Packets == 1) { FaultWriteGroupRow(state, "observe", 1, count, null, null, false, false, null); return true; }
        if (state.Packets == 2)
        {
            state.Held = (byte[])packet.Clone();
            state.HeldRecords = count;
            state.HeldIds = state.Ids;
            state.HeldPacketSeq = 2;
            FaultWriteGroupRow(state, "hold", 2, count, null, null, false, false, null);
            return false;
        }
        if (state.Packets == 3 && !state.Confirmed)
        {
            FaultConfirmGroup(state, count);
            return true;
        }
        return true;
    }

    private void FaultConfirmGroup(FaultGroupState state, int count)
    {
        state.Confirmed = true;
        bool candidate = BirthGroupFaultSelection.IsCandidate(state.AllIdsNew, state.Packets);
        if (!candidate)
        {
            state.Variant = FaultVariantClean;
            state.Note = "not-candidate";
            FaultWriteGroupRow(state, "confirm-skip", 3, count, null, null, false, false, "not-candidate");
            if (state.Held != null && !state.Released) FaultDeliverHeld(state, "release-not-candidate", false);
            return;
        }
        state.Variant = FaultAssignVariant(state.Key);
        if (state.Variant == FaultVariantClean)
        {
            state.Note = "clean-w0";
            FaultWriteGroupRow(state, "confirm-clean", 3, count, null, null, false, false, null);
            FaultDeliverHeld(state, "release-clean", false);
            return;
        }
        if (state.Variant == FaultVariantDrop)
        {
            state.Applied = true;
            state.Released = true;
            state.Note = "drop-member";
            FaultWriteGroupRow(state, "drop", state.HeldPacketSeq, state.HeldRecords, null, null, false, true, null, state.HeldIds);
            return;
        }
        if (state.Variant == FaultVariantDuplicate)
        {
            state.Applied = true;
            state.Note = "dup-member";
            FaultWriteGroupRow(state, "confirm-dup", 3, count, null, null, false, true, null, state.HeldIds);
            if (state.Held != null) { FaultDeliverHeld(state, "release-dup", false); FaultDeliverHeld(state, "release-dup-replay", true); }
            return;
        }
        // w3 / w4 继续扣留，由封口 postfix / drain 放行
        state.Note = state.Variant == FaultVariantSealRelease ? "hold-for-seal" : "hold-until-late";
        FaultWriteGroupRow(state, state.Variant == FaultVariantSealRelease ? "confirm-seal-release" : "confirm-late",
            3, count, null, null, false, true, null);
    }

    private int FaultAssignVariant(uint key)
    {
        // B6：变体按 groupKey 升序排名分配（不是到达/确认序）。键单调时两者等价；
        // 若出现"后来的键更小"，记 orderAnomaly，analyzer 会据此判 UNCOVERED(ax3-wave-mapping)。
        int rank = 0;
        for (int i = 0; i < faultConfirmedKeys.Count; i++) { if (faultConfirmedKeys[i] < key) rank++; else faultOrderAnomaly = true; }
        faultConfirmedKeys.Add(key);
        faultConfirmOrder++;
        if (rank == 0) return FaultVariantClean;
        int index = rank - 1;
        if (index > 3) return FaultVariantClean;
        if (faultMode == "waves")
        {
            if (index == 0) return FaultVariantDrop;
            if (index == 1) return FaultVariantDuplicate;
            if (index == 2) return FaultVariantSealRelease;
            return FaultVariantLate;
        }
        if (faultMode == "drop-member") return FaultVariantDrop;
        if (faultMode == "dup-member") return FaultVariantDuplicate;
        if (faultMode == "reorder-late") return FaultVariantSealRelease;
        if (faultMode == "reorder-beyond") return FaultVariantLate;
        return FaultVariantClean;
    }

    private void FaultSealObserved(byte[] packet)
    {
        if (packet == null || packet.Length != 16) return;
        if (FaultReadU32(packet, 0) != FaultSealMagic) return;
        if (packet[4] != 0x30) return;
        if (packet[6] != 0 || packet[7] != 0) return;
        uint total = FaultReadU32(packet, 8);
        if (total < 1u || total > (uint)FaultMaximumRecordCount) return;
        uint key = FaultReadU32(packet, 12);
        FaultGroupState state;
        if (!faultGroupsByKey.TryGetValue(key, out state)) return;
        state.SealSeen = true;
        state.SealAt = Time.unscaledTime;
        state.SealFrame = Time.frameCount;
        FaultWriteGroupRow(state, "seal", 0, (int)total, null, null, false, state.Applied, null);
        if (state.Confirmed && state.Variant == FaultVariantSealRelease && state.Held != null && !state.Released)
            FaultDeliverHeld(state, "release-seal", false);
    }

    private void FaultDrainCore()
    {
        float now = Time.unscaledTime;
        int frame = Time.frameCount;
        for (int i = 0; i < faultGroupOrder.Count; i++)
        {
            FaultGroupState state = faultGroupsByKey[faultGroupOrder[i]];
            if (state.Held == null || state.Released) continue;
            if (!state.Confirmed)
            {
                // 计划：本帧 drain 仍未确认（第 3 包未到）⇒ 原样放行，applied=0/reason=not-confirmed。
                FaultDeliverHeld(state, "release-window", false);
                continue;
            }
            if (state.Variant == FaultVariantLate && state.SealSeen && now - state.SealAt >= FaultLateReleaseSeconds)
                FaultDeliverHeld(state, "release-late", false);
        }
        if (faultWriter != null && now - faultLastFlush >= FaultFlushSeconds)
        {
            faultLastFlush = now;
            faultWriter.Flush();
        }
        if (now - faultStart > FaultMaximumSeconds) FaultClose("time-limit");
        else if (faultRows >= FaultMaximumRows) FaultClose("row-limit");
    }

    private void FaultDeliverHeld(FaultGroupState state, string action, bool duplicate)
    {
        if (state == null || state.Held == null) return;
        // B1：dup 重放必须在首次放行之后仍可投递一次；其余变体在放行后不再投递。
        if (state.Released && !duplicate) return;
        double delayMs = state.SealSeen ? (Time.unscaledTime - state.SealAt) * 1000.0 : 0.0;
        try
        {
            faultInFlight++;
            if (faultPluginInstance == null) faultPluginInstance = faultInstanceField.GetValue(null);
            faultSnapshotMethod.Invoke(faultPluginInstance, new object[] { state.Held });
        }
        finally
        {
            faultInFlight--;
        }
        if (!duplicate)
        {
            state.Released = true;
            state.ReleaseFrame = Time.frameCount;
            state.ReleaseSeconds = Time.unscaledTime;
            state.Note = action;
        }
        FaultWriteGroupRow(state, action, state.HeldPacketSeq, state.HeldRecords,
            delayMs, state.SealSeen ? (double?)((state.SealAt + (state.Variant == FaultVariantLate ? FaultLateReleaseSeconds : 0f))) : null,
            true, state.Applied, null, state.HeldIds);
    }

    private FaultGroupState FaultGroupGetOrCreate(uint key)
    {
        FaultGroupState state;
        if (faultGroupsByKey.TryGetValue(key, out state)) return state;
        state = new FaultGroupState();
        state.Key = key;
        state.AllIdsNew = true;
        state.Packets = 0;
        state.Variant = FaultVariantClean;
        faultGroupsByKey[key] = state;
        faultGroupOrder.Add(key);
        return state;
    }

    private bool FaultIdsAllNew(byte[] packet, int count)
    {
        for (int i = 0; i < count; i++)
        {
            uint id = FaultReadU32(packet, FaultHeaderSize + i * FaultRecordSize);
            if (faultSeenIds.Contains(id)) return false;
        }
        return true;
    }

    private void FaultMarkIds(byte[] packet, int count)
    {
        for (int i = 0; i < count; i++)
        {
            uint id = FaultReadU32(packet, FaultHeaderSize + i * FaultRecordSize);
            faultSeenIds.Add(id);
        }
    }

    private static string FaultIdList(byte[] packet, int count)
    {
        StringBuilder text = new StringBuilder(count * 6);
        for (int i = 0; i < count; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(FaultReadU32(packet, FaultHeaderSize + i * FaultRecordSize).ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    private static bool FaultIsMemberPacket(byte[] packet)
    {
        if (packet == null || packet.Length < FaultHeaderSize) return false;
        if (packet[4] != 0x30) return false;
        int count = packet[6];
        if (count <= 0 || count > FaultMaximumRecordCount) return false;
        return packet.Length == FaultHeaderSize + count * FaultRecordSize;
    }

    private static uint FaultReadU32(byte[] packet, int offset)
    {
        return (uint)(packet[offset] | (packet[offset + 1] << 8) | (packet[offset + 2] << 16) | (packet[offset + 3] << 24));
    }

    private void FaultRecordError(Exception error)
    {
        faultError = error.GetType().Name + ": " + error.Message;
        FaultWriteGroupRow(null, "error", 0, 0, null, null, false, false, faultError);
        Log("BIRTH-GROUP-FAULT error " + error.GetType().Name + ": " + error.Message);
    }

    // ---- inject CSV ----

    private void FaultWriteGroupRow(FaultGroupState state, string action, int packetSeq, int recordCount,
        double? delayMs, double? dueSeconds, bool delivered, bool applied, string note)
    {
        FaultWriteGroupRow(state, action, packetSeq, recordCount, delayMs, dueSeconds, delivered, applied, note, null);
    }

    private void FaultWriteGroupRow(FaultGroupState state, string action, int packetSeq, int recordCount,
        double? delayMs, double? dueSeconds, bool delivered, bool applied, string note, string idsOverride)
    {
        if (faultWriter == null) return;
        try
        {
            faultLine.Length = 0;
            FaultAddField(role == null ? "" : role);
            FaultAddField(faultMode == null ? "" : faultMode);
            FaultAddField(Time.frameCount.ToString(CultureInfo.InvariantCulture));
            FaultAddField(Time.unscaledTime.ToString("R", CultureInfo.InvariantCulture));
            FaultAddField(action == null ? "" : action);
            FaultAddField(state == null ? "" : state.Key.ToString(CultureInfo.InvariantCulture));
            FaultAddField(state == null ? "" : FaultVariantName(state.Variant));
            FaultAddField(packetSeq.ToString(CultureInfo.InvariantCulture));
            FaultAddField(recordCount.ToString(CultureInfo.InvariantCulture));
            FaultAddField(delayMs.HasValue ? delayMs.Value.ToString("R", CultureInfo.InvariantCulture) : "");
            FaultAddField(dueSeconds.HasValue ? dueSeconds.Value.ToString("R", CultureInfo.InvariantCulture) : "");
            FaultAddField(state != null && state.SealSeen ? "1" : "0");
            FaultAddField(state != null && state.ReleaseFrame > 0 ? state.ReleaseFrame.ToString(CultureInfo.InvariantCulture) : "");
            FaultAddField(state != null && state.ReleaseFrame > 0 ? state.ReleaseSeconds.ToString("R", CultureInfo.InvariantCulture) : "");
            FaultAddField(delivered ? "1" : "0");
            FaultAddField(applied ? "1" : "0");
            FaultAddField(note == null ? "" : note);
            FaultAddField(idsOverride != null ? idsOverride : (state == null ? "" : (state.Ids == null ? "" : state.Ids)));
            faultWriter.WriteLine(faultLine.ToString());
            faultRows++;
        }
        catch (Exception error) { faultError = error.GetType().Name + ": " + error.Message; }
    }

    private void FaultAddField(string value)
    {
        if (faultLine.Length > 0) faultLine.Append(',');
        faultLine.Append(value == null ? "" : value.Replace(",", ";"));
    }

    private static string FaultVariantName(int variant)
    {
        if (variant == FaultVariantDrop) return "drop-member";
        if (variant == FaultVariantDuplicate) return "dup-member";
        if (variant == FaultVariantSealRelease) return "reorder-late";
        if (variant == FaultVariantLate) return "reorder-beyond";
        return "clean";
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
            for (int i = 0; i < faultGroupOrder.Count; i++)
            {
                FaultGroupState state = faultGroupsByKey[faultGroupOrder[i]];
                if (state.Held != null && !state.Released)
                {
                    state.Note = "unresolved";
                    FaultWriteGroupRow(state, "unresolved", state.HeldPacketSeq, state.HeldRecords, null, null, false, state.Applied, "unresolved");
                }
            }
            if (faultWriter != null) { faultWriter.Flush(); faultWriter.Dispose(); faultWriter = null; }
            Log("BIRTH-GROUP-FAULT closed " + reason + " rows=" + faultRows + " confirmed=" + faultConfirmOrder);
        }
        catch (Exception error) { faultError = error.GetType().Name + ": " + error.Message; }
    }

    // run.json / close receipt 用的稳定摘要。
    internal string BirthGroupFaultSummary()
    {
        if (string.IsNullOrEmpty(faultMode)) return "";
        StringBuilder text = new StringBuilder(256);
        text.Append("mode=").Append(faultMode).Append(";roleTarget=").Append(faultRoleTarget == null ? "" : faultRoleTarget)
            .Append(";installed=").Append(faultInstalled ? "1" : "0")
            .Append(";confirmed=").Append(faultConfirmOrder.ToString(CultureInfo.InvariantCulture))
            .Append(";rows=").Append(faultRows.ToString(CultureInfo.InvariantCulture))
            .Append(";selfcheckFail=").Append(faultSelfCheckFail.ToString(CultureInfo.InvariantCulture))
            .Append(";orderAnomaly=").Append(faultOrderAnomaly ? "1" : "0");
        return text.ToString();
    }

    internal List<uint> BirthGroupFaultSelectedKeys()
    {
        List<uint> keys = new List<uint>();
        for (int i = 0; i < faultGroupOrder.Count; i++)
        {
            FaultGroupState state = faultGroupsByKey[faultGroupOrder[i]];
            if (state.Confirmed) keys.Add(state.Key);
        }
        return keys;
    }

    internal string BirthGroupFaultVariantText()
    {
        StringBuilder text = new StringBuilder(160);
        for (int i = 0; i < faultGroupOrder.Count; i++)
        {
            FaultGroupState state = faultGroupsByKey[faultGroupOrder[i]];
            if (!state.Confirmed) continue;
            if (text.Length > 0) text.Append('/');
            text.Append(state.Key.ToString(CultureInfo.InvariantCulture)).Append('=').Append(FaultVariantName(state.Variant));
        }
        return text.ToString();
    }

    internal string BirthGroupFaultSelectedKeyText()
    {
        List<uint> keys = BirthGroupFaultSelectedKeys();
        StringBuilder text = new StringBuilder(128);
        for (int i = 0; i < keys.Count; i++)
        {
            if (i > 0) text.Append('/');
            text.Append(keys[i].ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }
}
