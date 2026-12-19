using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// #248d T4 注入器的纯核心（零 Unity / 零 Harmony / 零 I-O，可离线编译断言）。
//
// 为什么单独成文件：注入器的「选组状态机」是轴3 变体能否被应用的唯一决定因素，
// 但它原先与 Harmony plumbing 混在一个 partial class 里，只能靠 native 真机验证。
// 抽成纯核心后，etg-test-lab/offline/Infrastructure/test_birth_group_fault_selection.ps1 可以离线喂合成包序列，
// 对同一份出货逻辑做红→绿断言。
//
// 门：core 只在 ETGM_BIRTH_GROUP_FAULT 非空时被 plumbing 构造；未设时零分配。
//
// step A（本提交）：逐字等价抽取 #248c 已验收语义 —— 任何 0x30 count>0 包推进组状态
// （observe/hold/confirm），confirm 时按 AllIdsNew && Packets>=3 判候选，非候选写
// confirm-skip/not-candidate 并终态。该语义在真机上会被「同键 live 分包先到」吞掉候选
// （#248c 实测 5 组只应用 3 组），由离线门红用例固定。
internal sealed class BirthGroupFaultRow
{
    internal string Role;
    internal string Mode;
    internal int Frame;
    internal double Seconds;
    internal string Action;
    internal uint GroupKey;
    internal string Variant;
    internal int PacketSeq;
    internal int RecordCount;
    internal bool HasDelay;
    internal double DelayMs;
    internal bool HasDue;
    internal double DueSeconds;
    internal bool SealSeen;
    internal int ReleaseFrame;
    internal double ReleaseSeconds;
    internal bool Delivered;
    internal bool Applied;
    internal string Note;
    internal string Ids;
}

internal sealed class BirthGroupFaultDelivery
{
    internal byte[] Payload;
    internal string Action;
    internal uint GroupKey;
}

internal sealed class BirthGroupFaultSelection
{
    internal const int VariantClean = 0;
    internal const int VariantDrop = 1;
    internal const int VariantDuplicate = 2;
    internal const int VariantSealRelease = 3;
    internal const int VariantLate = 4;

    internal const int HeaderSize = 16;
    internal const int RecordSize = 48;
    internal const int MaximumRecordCount = 512;
    internal const uint SealMagic = 0x4D475445u;
    internal const int NoSealFallbackFrames = 3;
    internal const string Columns = "role,mode,frame,seconds,action,groupKey,variant,packetSeq,recordCount,"
        + "delayMs,dueSeconds,sealSeen,releaseFrame,releaseSeconds,delivered,applied,error,ids";

    private sealed class Group
    {
        internal uint Key;
        internal int Packets;
        internal int CandidatePackets;
        internal int CandidateRecords;
        internal int FirstFrame;
        internal int ConfirmFrame;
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
        internal bool Guarded;
        internal bool GuardedNoted;
        internal int ReleaseFrame;
        internal float ReleaseSeconds;
        internal string Note;
        internal string Ids;
        internal string HeldIds;
    }

    private readonly string mode;
    private readonly string role;
    private readonly string roleTarget;
    private readonly float lateReleaseSeconds;
    private readonly Dictionary<uint, Group> groups = new Dictionary<uint, Group>();
    private readonly List<uint> groupOrder = new List<uint>();
    private readonly List<uint> confirmedKeys = new List<uint>();
    private readonly HashSet<uint> seenIds = new HashSet<uint>();
    private readonly List<BirthGroupFaultRow> rows = new List<BirthGroupFaultRow>();
    private readonly List<BirthGroupFaultDelivery> deliveries = new List<BirthGroupFaultDelivery>();
    private int liveSkipped;
    private int candidatePackets;
    private int confirmOrder;
    private int unresolved;
    private bool orderAnomaly;

    internal BirthGroupFaultSelection(string faultMode, string currentRole, string targetRole, float lateSeconds)
    {
        mode = faultMode == null ? "" : faultMode;
        role = currentRole == null ? "" : currentRole;
        roleTarget = targetRole == null ? "" : targetRole;
        lateReleaseSeconds = lateSeconds;
    }

    internal string Mode { get { return mode; } }
    internal string RoleTarget { get { return roleTarget; } }
    internal float LateReleaseSeconds { get { return lateReleaseSeconds; } }
    internal int LiveSkipped { get { return liveSkipped; } }
    internal int CandidatePackets { get { return candidatePackets; } }
    internal int ConfirmOrder { get { return confirmOrder; } }
    internal int Unresolved { get { return unresolved; } }
    internal bool OrderAnomaly { get { return orderAnomaly; } }
    internal int RowCount { get { return rows.Count; } }
    internal int DeliveryCount { get { return deliveries.Count; } }

    internal BirthGroupFaultRow RowAt(int index)
    {
        return index < 0 || index >= rows.Count ? null : rows[index];
    }

    internal BirthGroupFaultDelivery DeliveryAt(int index)
    {
        return index < 0 || index >= deliveries.Count ? null : deliveries[index];
    }

    internal void ClearDeliveries()
    {
        deliveries.Clear();
    }

    // 返回 true = 原样放行；false = 该包被扣留（调用方不得把本包交给产品）。
    internal bool OnMemberPacket(byte[] packet, int frame, float seconds)
    {
        if (!IsMemberPacket(packet)) return true;
        uint key = ReadU32(packet, 12);
        if (key == 0u) return true;
        int count = packet[6];
        // D1：先算 allNew（本包自身），再把本包 ids 记入 seenIds（任何本 probe 处理过的包都记，
        // 防「同一批 id 换 key 重放」系统性假阳）；只有 all-new 包才推进组状态。
        bool allNew = IdsAllNew(packet, count);
        MarkIds(packet, count);
        if (!IsCandidatePacket(allNew))
        {
            // 普通 live 分包（含已知 id）：零状态、零扣留、零行。
            liveSkipped++;
            return true;
        }
        Group existing;
        if (groups.TryGetValue(key, out existing) && (existing.Confirmed || existing.Guarded))
        {
            // K3/M-D8：**计数前**先判 Confirmed/Guarded —— 已确认组的后续成员包只写证据
            // （extra-member），guarded 组的只写 ignore-guarded；两者都不 ++/不 confirm/不 rank/不扣留。
            if (!existing.GuardedNoted)
            {
                existing.GuardedNoted = true;
                // K4：证据行必须 variant=clean（否则 analyzer :1536 取到 reorder-late/beyond，
                // 把未应用的组当注入组从 G0 缺员判据里排除，掩盖真实缺员）。
                AddRow(existing, frame, seconds, existing.Confirmed ? "extra-member" : "ignore-guarded",
                    0, count, false, 0.0, false, 0.0, false, false,
                    existing.Confirmed ? "already-confirmed" : "guarded-after-fallback", null, "clean");
            }
            return true;
        }
        Group state = GetOrCreate(key);
        state.Ids = IdList(packet, count);
        state.Packets++;
        state.CandidatePackets++;
        state.CandidateRecords += count;
        candidatePackets++;
        if (state.CandidatePackets == 1)
        {
            state.FirstFrame = frame;
            state.FirstSeconds = seconds;
            AddRow(state, frame, seconds, "observe", 1, count, false, 0.0, false, 0.0, false, false, null, null, null);
            return true;
        }
        if (state.CandidatePackets == 2)
        {
            state.Held = (byte[])packet.Clone();
            state.HeldRecords = count;
            state.HeldIds = state.Ids;
            state.HeldPacketSeq = 2;
            AddRow(state, frame, seconds, "hold", 2, count, false, 0.0, false, 0.0, false, false, null, null, null);
            return false;
        }
        if (ConfirmsCandidate(state.CandidatePackets) && !state.Confirmed)
        {
            Confirm(state, count, frame, seconds);
            return true;
        }
        return true;
    }

    private void Confirm(Group state, int count, int frame, float seconds)
    {
        state.Confirmed = true;
        state.ConfirmFrame = frame;
        state.Variant = AssignVariant(state.Key);
        if (state.Variant == VariantClean)
        {
            state.Note = "clean-w0";
            AddRow(state, frame, seconds, "confirm-clean", 3, count, false, 0.0, false, 0.0, false, false, null, null, null);
            Deliver(state, "release-clean", frame, seconds, null, state.Applied);
            return;
        }
        if (state.Variant == VariantDrop)
        {
            state.Applied = true;
            state.Released = true;
            state.Note = "drop-member";
            AddRow(state, frame, seconds, "drop", state.HeldPacketSeq, state.HeldRecords, false, 0.0, false, 0.0,
                false, true, null, state.HeldIds, null);
            return;
        }
        if (state.Variant == VariantDuplicate)
        {
            state.Applied = true;
            state.Note = "dup-member";
            AddRow(state, frame, seconds, "confirm-dup", 3, count, false, 0.0, false, 0.0, false, true,
                null, state.HeldIds, null);
            if (state.Held != null)
            {
                Deliver(state, "release-dup", frame, seconds, null, true);
                Deliver(state, "release-dup-replay", frame, seconds, null, true);
            }
            return;
        }
        // w3/w4（D3）：confirm 只写「非 acted」的 confirm-hold（variant=clean / applied=0 / delivered=0）；
        // 真正的释放由封口 postfix（w3）或延迟 drain（w4）写 release-seal / release-late（delivered=1）。
        // 不得再写 confirm-seal-release / confirm-late —— analyzer :1556 的 acted 列表会把它们当已应用。
        state.Note = state.Variant == VariantSealRelease ? "hold-for-seal" : "hold-until-late";
        AddRow(state, frame, seconds, "confirm-hold", 3, count, false, 0.0, false, 0.0, false, false,
            state.Note, null, "clean");
    }

    // 纯函数：逐包候选判定（D1：只看本包自身，不得使用跨包 latched 状态）。
    internal static bool IsCandidatePacket(bool allIdsNewThisPacket)
    {
        return allIdsNewThisPacket;
    }

    // 纯函数：组内确认点（D2：第 3 个候选包确认；第 4+ 个不改变体）。
    internal static bool ConfirmsCandidate(int candidatePackets)
    {
        return candidatePackets >= 3;
    }

    private int AssignVariant(uint key)
    {
        int rank = 0;
        for (int i = 0; i < confirmedKeys.Count; i++)
        {
            if (confirmedKeys[i] < key) rank++;
            else orderAnomaly = true;
        }
        confirmedKeys.Add(key);
        confirmOrder++;
        if (rank == 0) return VariantClean;
        int index = rank - 1;
        if (index > 3) return VariantClean;
        if (mode == "waves")
        {
            if (index == 0) return VariantDrop;
            if (index == 1) return VariantDuplicate;
            if (index == 2) return VariantSealRelease;
            return VariantLate;
        }
        if (mode == "drop-member") return VariantDrop;
        if (mode == "dup-member") return VariantDuplicate;
        if (mode == "reorder-late") return VariantSealRelease;
        if (mode == "reorder-beyond") return VariantLate;
        return VariantClean;
    }

    internal bool OnSeal(byte[] packet, int frame, float seconds)
    {
        if (packet == null || packet.Length != 16) return false;
        if (ReadU32(packet, 0) != SealMagic) return false;
        if (packet[4] != 0x30) return false;
        if (packet[6] != 0 || packet[7] != 0) return false;
        uint total = ReadU32(packet, 8);
        if (total < 1u || total > (uint)MaximumRecordCount) return false;
        uint key = ReadU32(packet, 12);
        Group state;
        if (!groups.TryGetValue(key, out state))
        {
            // 封口先于该 key 的任何成员包 ⇒ 无组状态，只落一条证据行（不建组、不 rank）。
            Group evidence = new Group();
            evidence.Key = key;
            AddRow(evidence, frame, seconds, "seal", 0, (int)total, false, 0.0, false, 0.0, true,
                false, "no-state", null, "clean");
            return false;
        }
        state.SealSeen = true;
        state.SealAt = seconds;
        state.SealFrame = frame;
        // Impl-1/K4：seal 行固定 variant=clean —— 实际变体只由 release-seal/release-late/drop/confirm-dup
        // 行携带。否则 w4 走兜底/close 时会经 seal 行先把 entry.Variant 置成 reorder-beyond，
        // analyzer 的 G0 injectedPartialKeys 会把该组当"计划内被抑制"，把真实收到的 48 颗判成假 FAIL。
        AddRow(state, frame, seconds, "seal", 0, (int)total, false, 0.0, false, 0.0, true,
            false, null, null, "clean");
        if (state.Guarded) return false; // M-D8：guarded 之后封口只写证据
        bool confirmAtSeal = false;
        if (!state.Confirmed)
        {
            // M-D5：封口先到且第 2 个候选包已扣留 ⇒ 当场补 confirm（不等第 3 包，避免落到 unresolved）。
            if (state.Held != null && state.CandidatePackets >= 2)
            {
                Confirm(state, state.HeldRecords, frame, seconds);
                confirmAtSeal = true;
            }
            else
            {
                // K2：封口时 MemberPackets<2 或没有 hold ⇒ 不可附着：置 Guarded，后续同 key all-new 包
                // 不得建 state/confirm/rank；有 held 则同帧有界放行（applied=0 → G6 记 UNCOVERED）。
                state.Guarded = true;
                AddRow(state, frame, seconds, "confirm-guard", 0, (int)total, false, 0.0, false, 0.0, true,
                    false, "seal-before-two-candidates", null, "clean");
                if (state.Held != null && !state.Released)
                    Deliver(state, "release-not-candidate", frame, seconds, "clean", false);
                return false;
            }
        }
        // D5：sum(候选包 records) 与 sealTotal 不一致只作 evidence（成员包只含 flush 存活成员，
        // sum<total 合法），不改变已定动作、不置 applied=0。
        if (state.CandidateRecords != (int)total)
        {
            AddRow(state, frame, seconds, "seal-mismatch", 0, (int)total, false, 0.0, false, 0.0, true,
                state.Applied, "candidateRecords=" + state.CandidateRecords.ToString(CultureInfo.InvariantCulture),
                null, "clean");
        }
        if (state.Variant == VariantSealRelease && state.Held != null && !state.Released)
        {
            state.Applied = true;
            Deliver(state, "release-seal", frame, seconds, null, true);
        }
        // VariantLate：只记 due（SealAt 已记），由 drain 在 +lateReleaseSeconds 释放。
        return confirmAtSeal;
    }

    internal void OnDrain(int frame, float seconds)
    {
        for (int i = 0; i < groupOrder.Count; i++)
        {
            Group state = groups[groupOrder[i]];
            if (state.Held == null || state.Released) continue;
            if (!state.Confirmed)
            {
                // D6：未到第 3 个候选包 ⇒ 同帧有界放行（真实投递，不静默丢弃、不算应用）。
                Deliver(state, "release-not-candidate", frame, seconds, "clean", false);
                continue;
            }
            if (state.Variant == VariantSealRelease && state.SealSeen)
            {
                // Impl-3/M-D5 安全网：正常路径不可达（封口 postfix 已在 seal 帧放行）。
                // 真触发时**不得**写 release-seal —— 那会以 releaseFrame>sealFrame 命中 analyzer 的
                // late-release-not-at-seal-frame 假 FAIL；这里用有界兜底（applied=0 → G6 UNCOVERED）。
                Deliver(state, "release-not-candidate", frame, seconds, "clean", false);
                continue;
            }
            if (state.Variant == VariantSealRelease || state.Variant == VariantLate)
            {
                if (!state.SealSeen)
                {
                    // D6：已确认候选但封口 3 帧未到 ⇒ 兜底真实放行（applied=0，G6 记 UNCOVERED）。
                    if (frame - state.ConfirmFrame >= NoSealFallbackFrames)
                        Deliver(state, "release-not-candidate", frame, seconds, "clean", false);
                    continue;
                }
                if (state.Variant == VariantLate && seconds - state.SealAt >= lateReleaseSeconds)
                {
                    state.Applied = true;
                    Deliver(state, "release-late", frame, seconds, null, true);
                }
            }
        }
    }

    private void Deliver(Group state, string action, int frame, float seconds, string variantOverride, bool applied)
    {
        if (state == null || state.Held == null) return;
        bool duplicate = action == "release-dup-replay";
        if (state.Released && !duplicate) return;
        BirthGroupFaultDelivery delivery = new BirthGroupFaultDelivery();
        delivery.Payload = state.Held;
        delivery.Action = action;
        delivery.GroupKey = state.Key;
        deliveries.Add(delivery);
        bool hasDelay = state.SealSeen;
        double delayMs = hasDelay ? ((double)seconds - state.SealAt) * 1000.0 : 0.0;
        double due = state.SealSeen
            ? (double)state.SealAt + (state.Variant == VariantLate ? lateReleaseSeconds : 0f) : 0.0;
        if (!duplicate)
        {
            state.Released = true;
            state.ReleaseFrame = frame;
            state.ReleaseSeconds = seconds;
            state.Note = action;
        }
        if (action == "release-not-candidate") state.Guarded = true; // M-D8
        // 注：hasDue 与 hasDelay 同源（=state.SealSeen），因此封口后触发的兜底行会带
        // dueSeconds=SealAt；该列 analyzer 不读，回执按"未使用字段"说明。
        AddRow(state, frame, seconds, action, state.HeldPacketSeq, state.HeldRecords, hasDelay, delayMs,
            hasDelay, due, true, applied, null, state.HeldIds, variantOverride);
    }

    internal void Close(int frame, float seconds)
    {
        for (int i = 0; i < groupOrder.Count; i++)
        {
            Group state = groups[groupOrder[i]];
            if (state.Held == null || state.Released) continue;
            // K5：close 前仍未释放 ⇒ 兜底真实放行（applied=0、variant=clean）；
            // 不得留下 release-late/confirm-late，也不静默丢弃。
            unresolved++;
            Deliver(state, "release-not-candidate", frame, seconds, "clean", false);
        }
    }

    private Group GetOrCreate(uint key)
    {
        Group state;
        if (groups.TryGetValue(key, out state)) return state;
        state = new Group();
        state.Key = key;
        state.AllIdsNew = true;
        state.Packets = 0;
        state.Variant = VariantClean;
        groups[key] = state;
        groupOrder.Add(key);
        return state;
    }

    private void AddRow(Group state, int frame, float seconds, string action, int packetSeq, int recordCount,
        bool hasDelay, double delayMs, bool hasDue, double dueSeconds, bool sealSeen, bool applied,
        string note, string idsOverride, string variantOverride)
    {
        BirthGroupFaultRow row = new BirthGroupFaultRow();
        row.Role = role;
        row.Mode = mode;
        row.Frame = frame;
        row.Seconds = seconds;
        row.Action = action;
        row.GroupKey = state == null ? 0u : state.Key;
        row.Variant = variantOverride != null
            ? variantOverride
            : VariantName(state == null ? VariantClean : state.Variant);
        row.PacketSeq = packetSeq;
        row.RecordCount = recordCount;
        row.HasDelay = hasDelay;
        row.DelayMs = delayMs;
        row.HasDue = hasDue;
        row.DueSeconds = dueSeconds;
        row.SealSeen = sealSeen;
        row.ReleaseFrame = state == null ? 0 : state.ReleaseFrame;
        row.ReleaseSeconds = state == null ? 0.0 : (double)state.ReleaseSeconds;
        row.Delivered = action == "release-clean" || action == "release-not-candidate"
            || action == "release-dup" || action == "release-dup-replay" || action == "release-seal"
            || action == "release-late" || action == "release-window" || action == "release-guard";
        row.Applied = applied;
        row.Note = note == null ? "" : note;
        row.Ids = idsOverride != null ? idsOverride : (state == null || state.Ids == null ? "" : state.Ids);
        rows.Add(row);
    }

    internal BirthGroupFaultRow NewErrorRow(int frame, float seconds, string text)
    {
        BirthGroupFaultRow row = new BirthGroupFaultRow();
        row.Role = role;
        row.Mode = mode;
        row.Frame = frame;
        row.Seconds = seconds;
        row.Action = "error";
        row.Variant = "clean";
        row.Note = text == null ? "" : text;
        row.Ids = "";
        rows.Add(row);
        return row;
    }

    // 18 列 CSV 行（与 #248c 冻结表头逐列一致；plumbing 只负责写盘）。
    internal string FormatRow(BirthGroupFaultRow row)
    {
        if (row == null) return "";
        StringBuilder text = new StringBuilder(320);
        AddField(text, row.Role);
        AddField(text, row.Mode);
        AddField(text, row.Frame.ToString(CultureInfo.InvariantCulture));
        AddField(text, row.Seconds.ToString("R", CultureInfo.InvariantCulture));
        AddField(text, row.Action);
        AddField(text, row.GroupKey.ToString(CultureInfo.InvariantCulture));
        AddField(text, row.Variant);
        AddField(text, row.PacketSeq.ToString(CultureInfo.InvariantCulture));
        AddField(text, row.RecordCount.ToString(CultureInfo.InvariantCulture));
        AddField(text, row.HasDelay ? row.DelayMs.ToString("R", CultureInfo.InvariantCulture) : "");
        AddField(text, row.HasDue ? row.DueSeconds.ToString("R", CultureInfo.InvariantCulture) : "");
        AddField(text, row.SealSeen ? "1" : "0");
        AddField(text, row.ReleaseFrame > 0 ? row.ReleaseFrame.ToString(CultureInfo.InvariantCulture) : "");
        AddField(text, row.ReleaseFrame > 0 ? row.ReleaseSeconds.ToString("R", CultureInfo.InvariantCulture) : "");
        AddField(text, row.Delivered ? "1" : "0");
        AddField(text, row.Applied ? "1" : "0");
        AddField(text, row.Note);
        AddField(text, row.Ids);
        return text.ToString();
    }

    private static void AddField(StringBuilder text, string value)
    {
        if (text.Length > 0) text.Append(',');
        text.Append(value == null ? "" : value.Replace(",", ";"));
    }

    internal string Summary(bool installed)
    {
        StringBuilder text = new StringBuilder(256);
        text.Append("mode=").Append(mode)
            .Append(";roleTarget=").Append(roleTarget)
            .Append(";installed=").Append(installed ? "1" : "0")
            .Append(";confirmed=").Append(confirmOrder.ToString(CultureInfo.InvariantCulture))
            .Append(";rows=").Append(rows.Count.ToString(CultureInfo.InvariantCulture))
            .Append(";orderAnomaly=").Append(orderAnomaly ? "1" : "0")
            .Append(";liveSkipped=").Append(liveSkipped.ToString(CultureInfo.InvariantCulture))
            .Append(";candidatePackets=").Append(candidatePackets.ToString(CultureInfo.InvariantCulture));
        return text.ToString();
    }

    // confirmed 键（step A 与 #248c 一致：含 confirm-skip 终态的键）。
    internal List<uint> ConfirmedKeys()
    {
        List<uint> keys = new List<uint>();
        for (int i = 0; i < groupOrder.Count; i++)
        {
            Group state = groups[groupOrder[i]];
            if (state.Confirmed) keys.Add(state.Key);
        }
        return keys;
    }

    internal string VariantText()
    {
        StringBuilder text = new StringBuilder(160);
        for (int i = 0; i < groupOrder.Count; i++)
        {
            Group state = groups[groupOrder[i]];
            if (!state.Confirmed) continue;
            if (text.Length > 0) text.Append('/');
            text.Append(state.Key.ToString(CultureInfo.InvariantCulture)).Append('=').Append(VariantName(state.Variant));
        }
        return text.ToString();
    }

    internal string KeyText()
    {
        List<uint> keys = ConfirmedKeys();
        StringBuilder text = new StringBuilder(128);
        for (int i = 0; i < keys.Count; i++)
        {
            if (i > 0) text.Append('/');
            text.Append(keys[i].ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    internal static bool IsMemberPacket(byte[] packet)
    {
        if (packet == null || packet.Length < HeaderSize) return false;
        if (packet[4] != 0x30) return false;
        int count = packet[6];
        if (count <= 0 || count > MaximumRecordCount) return false;
        return packet.Length == HeaderSize + count * RecordSize;
    }

    private bool IdsAllNew(byte[] packet, int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (seenIds.Contains(ReadU32(packet, HeaderSize + i * RecordSize))) return false;
        }
        return true;
    }

    private void MarkIds(byte[] packet, int count)
    {
        for (int i = 0; i < count; i++) seenIds.Add(ReadU32(packet, HeaderSize + i * RecordSize));
    }

    private static string IdList(byte[] packet, int count)
    {
        StringBuilder text = new StringBuilder(count * 6);
        for (int i = 0; i < count; i++)
        {
            if (i > 0) text.Append(' ');
            text.Append(ReadU32(packet, HeaderSize + i * RecordSize).ToString(CultureInfo.InvariantCulture));
        }
        return text.ToString();
    }

    internal static string VariantName(int variant)
    {
        if (variant == VariantDrop) return "drop-member";
        if (variant == VariantDuplicate) return "dup-member";
        if (variant == VariantSealRelease) return "reorder-late";
        if (variant == VariantLate) return "reorder-beyond";
        return "clean";
    }

    internal static uint ReadU32(byte[] packet, int offset)
    {
        return (uint)(packet[offset] | (packet[offset + 1] << 8) | (packet[offset + 2] << 16) | (packet[offset + 3] << 24));
    }

    internal static void WriteU32(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
    }
}
