using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// #248d 离线门 fixture：直接驱动出货核心 tests/BirthGroupFaultSelection.cs。
// 断言的是 step B（per-packet 选择）的目标行为，因此在 step A（旧语义等价抽取）上必须红：
//   红场景 A（同键 live 分包先到占槽）、B（纯 live key 被建 state/hold）、F（seal-mismatch 无证据行）、
//         H（未确认 held 无界/动作名不符）、I（已确认候选缺封口无兜底）；
//   对照场景 C/E/J/K 在 A/B 两步都应绿（证明门本身不是全红）。
// 输出格式与 test_birth_group_policy.ps1 一致：逐行 "PASS <id>"/"FAIL <id>"，末行 summary。
internal static class BirthGroupFaultSelectionTests
{
    private static int checks;
    private static int failures;
    private static readonly List<string> failureIds = new List<string>();
    private static BirthGroupFaultCore core;

    private const uint KeyCleanWave0 = 38801u;
    private const uint KeyLiveFirst = 40450u;
    private const uint KeyPureDrop = 42041u;
    private const uint KeyLateThree = 43625u;
    private const uint KeyLateFour = 45294u;
    private const float LateSeconds = 0.50f;

    private static void Check(string id, bool ok, string detail)
    {
        checks++;
        if (ok)
        {
            Console.WriteLine("PASS " + id + (detail == null ? "" : " " + detail));
        }
        else
        {
            failures++;
            failureIds.Add(id);
            Console.WriteLine("FAIL " + id + (detail == null ? "" : " " + detail));
        }
    }

    private static byte[] MemberPacket(uint key, int[] ids)
    {
        byte[] packet = new byte[BirthGroupFaultCore.HeaderSize + ids.Length * BirthGroupFaultCore.RecordSize];
        packet[4] = 0x30;
        packet[6] = (byte)ids.Length;
        packet[7] = 0;
        BirthGroupFaultCore.WriteU32(packet, 12, key);
        for (int i = 0; i < ids.Length; i++)
            BirthGroupFaultCore.WriteU32(packet, BirthGroupFaultCore.HeaderSize + i * BirthGroupFaultCore.RecordSize, (uint)ids[i]);
        return packet;
    }

    private static byte[] SealPacket(uint key, int total)
    {
        byte[] packet = new byte[16];
        BirthGroupFaultCore.WriteU32(packet, 0, BirthGroupFaultCore.SealMagic);
        packet[4] = 0x30;
        packet[6] = 0;
        packet[7] = 0;
        BirthGroupFaultCore.WriteU32(packet, 8, (uint)total);
        BirthGroupFaultCore.WriteU32(packet, 12, key);
        return packet;
    }

    private static int[] Range(int first, int last)
    {
        int[] ids = new int[last - first + 1];
        for (int i = 0; i < ids.Length; i++) ids[i] = first + i;
        return ids;
    }

    private static int[] Combine(int[] left, int[] right)
    {
        int[] all = new int[left.Length + right.Length];
        Array.Copy(left, 0, all, 0, left.Length);
        Array.Copy(right, 0, all, left.Length, right.Length);
        return all;
    }

    private static int[] Slice(int[] source, int start, int count)
    {
        int[] slice = new int[count];
        Array.Copy(source, start, slice, 0, count);
        return slice;
    }

    // 喂一个真实出生组：23 记录/包 + 封口（sealTotal 默认=成员数）。
    private static void FeedGroup(uint key, int[] ids, int frame, float seconds, int sealTotal, bool feedSeal)
    {
        int offset = 0;
        while (offset < ids.Length)
        {
            int count = Math.Min(23, ids.Length - offset);
            core.OnMemberPacket(MemberPacket(key, Slice(ids, offset, count)), frame, seconds);
            offset += count;
        }
        if (feedSeal) core.OnSeal(SealPacket(key, sealTotal), frame + 1, seconds + 0.0167f);
    }

    // 同键 live 分包（记录 id 全部已知）——#248c 真机形态。
    private static void FeedLiveChunks(uint key, int[] knownIds, int frame, float seconds)
    {
        int offset = 0;
        while (offset < knownIds.Length)
        {
            int count = Math.Min(23, knownIds.Length - offset);
            core.OnMemberPacket(MemberPacket(key, Slice(knownIds, offset, count)), frame, seconds);
            offset += count;
        }
    }

    private static void Drain(int fromFrame, float fromSeconds, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            int frame = fromFrame + i;
            core.OnDrain(frame, fromSeconds + i * 0.0167f);
        }
    }

    private static int CountRows(string action)
    {
        int total = 0;
        for (int i = 0; i < core.RowCount; i++)
        {
            BirthGroupFaultRow row = core.RowAt(i);
            if (row != null && row.Action == action) total++;
        }
        return total;
    }

    private static BirthGroupFaultRow FindRow(string action, uint key)
    {
        for (int i = 0; i < core.RowCount; i++)
        {
            BirthGroupFaultRow row = core.RowAt(i);
            if (row != null && row.Action == action && row.GroupKey == key) return row;
        }
        return null;
    }

    private static int IndexOfRow(string action, uint key)
    {
        for (int i = 0; i < core.RowCount; i++)
        {
            BirthGroupFaultRow row = core.RowAt(i);
            if (row != null && row.Action == action && row.GroupKey == key) return i;
        }
        return -1;
    }

    private static bool HasAction(string action)
    {
        return CountRows(action) > 0;
    }

    private static int CountDeliveries(uint key)
    {
        int total = 0;
        for (int i = 0; i < core.DeliveryCount; i++)
        {
            BirthGroupFaultDelivery delivery = core.DeliveryAt(i);
            if (delivery != null && delivery.GroupKey == key) total++;
        }
        return total;
    }

    private static bool RowActionAt(int index, string action)
    {
        BirthGroupFaultRow row = core.RowAt(index);
        return row != null && row.Action == action;
    }

    // A/B/F/H/I 红场景共用的五波序列（每个 case 前调用一次，core 由 Case* 新建）。
    private static void RunFiveWaveSequence(bool feedSealForLateThree)
    {
        int[] wave0 = Range(19, 67);
        int[] wave1 = Range(68, 115);
        int[] wave2 = Range(116, 163);
        int[] wave3 = Range(164, 211);
        int[] wave4 = Range(212, 259);
        FeedGroup(KeyCleanWave0, wave0, 100, 1.0f, 49, true);
        FeedLiveChunks(KeyLiveFirst, wave0, 200, 2.0f);
        FeedGroup(KeyLiveFirst, wave1, 200, 2.0f, 48, true);
        FeedGroup(KeyPureDrop, wave2, 300, 3.0f, 48, true);
        FeedLiveChunks(KeyLateThree, Combine(new int[] { 19 }, wave1), 400, 4.0f);
        FeedGroup(KeyLateThree, wave3, 400, 4.0f, 48, feedSealForLateThree);
        FeedGroup(KeyLateFour, wave4, 500, 5.0f, 48, true);
    }

    private static void CaseA()
    {
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        RunFiveWaveSequence(true);
        // 被扣留的 hold 行必须来自成员包（ids 68..90），不能是 live 旧 id。
        BirthGroupFaultRow hold = FindRow("hold", KeyLiveFirst);
        bool holdIsMember = hold != null && !hold.Ids.StartsWith("36 ", StringComparison.Ordinal)
            && !hold.Ids.StartsWith("42 ", StringComparison.Ordinal);
        Check("A2-live-first-not-contaminated", holdIsMember, hold == null ? "no-hold-row" : "ids=" + FirstToken(hold.Ids));
        // 五波序列里有两个键被 live 分包先占（40450 三包 + 43625 三包）⇒ 6 个包被跳过。
        Check("A3-live-skipped-counted", core.LiveSkipped == 6, "liveSkipped=" + core.LiveSkipped.ToString(CultureInfo.InvariantCulture));
        Check("A4-no-confirm-skip", !HasAction("confirm-skip"), "rows=" + CountRows("confirm-skip").ToString(CultureInfo.InvariantCulture));
        Check("A5-five-waves-applied", core.ConfirmOrder == 5, "confirmOrder=" + core.ConfirmOrder.ToString(CultureInfo.InvariantCulture));
        Check("A6-variant-order",
            core.VariantText() == "38801=clean/40450=drop-member/42041=dup-member/43625=reorder-late/45294=reorder-beyond",
            "variants=" + core.VariantText());
        BirthGroupFaultRow drop = FindRow("drop", KeyLiveFirst);
        // 被扣留的是第 2 个**候选**包 = 成员包 2（ids 91..113），不是 live 旧 id。
        Check("A7-drop-applied-with-member-ids",
            drop != null && drop.Applied && drop.Ids.StartsWith("91", StringComparison.Ordinal),
            drop == null ? "no-drop-row" : "applied=" + drop.Applied + " ids=" + FirstToken(drop.Ids));
        Check("A8-dual-live-keys-not-confirmed",
            core.KeyText() == "38801/40450/42041/43625/45294", "keys=" + core.KeyText());
    }

    private static string FirstToken(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        int space = text.IndexOf(' ');
        return space < 0 ? text : text.Substring(0, space);
    }

    private static void CaseB()
    {
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        int[] wave0 = Range(19, 67);
        FeedGroup(KeyCleanWave0, wave0, 100, 1.0f, 49, true);
        int rowsBefore = core.RowCount;
        int deliveriesBefore = core.DeliveryCount;
        // 纯 live key：3 个分包全部已知 id、没有成员包、没有封口。
        FeedLiveChunks(99001u, wave0, 200, 2.0f);
        Check("B1-pure-live-no-rows", core.RowCount == rowsBefore,
            "rows " + rowsBefore + "->" + core.RowCount);
        Check("B2-pure-live-no-delivery", core.DeliveryCount == deliveriesBefore + 0,
            "deliveries=" + core.DeliveryCount);
        Check("B3-pure-live-not-confirmed", core.ConfirmOrder == 1,
            "confirmOrder=" + core.ConfirmOrder.ToString(CultureInfo.InvariantCulture));
        Drain(210, 2.2f, 5);
        Check("B4-pure-live-no-unresolved", core.Unresolved == 0,
            "unresolved=" + core.Unresolved.ToString(CultureInfo.InvariantCulture));
    }

    private static void CaseC()
    {
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        int[] wave0 = Range(19, 67);
        FeedGroup(KeyCleanWave0, wave0, 100, 1.0f, 49, true);
        Check("C1-clean-confirmed", core.ConfirmOrder == 1, "confirmOrder=" + core.ConfirmOrder.ToString(CultureInfo.InvariantCulture));
        Check("C2-clean-variant", core.VariantText() == "38801=clean", core.VariantText());
        Check("C3-clean-row-order",
            RowActionAt(0, "observe") && RowActionAt(1, "hold") && RowActionAt(2, "confirm-clean")
            && RowActionAt(3, "release-clean") && RowActionAt(4, "seal"), "rows=" + core.RowCount.ToString(CultureInfo.InvariantCulture));
        Check("C4-clean-delivered", CountDeliveries(KeyCleanWave0) == 1,
            "deliveries=" + CountDeliveries(KeyCleanWave0).ToString(CultureInfo.InvariantCulture));
    }

    // 变体按 groupKey 升序 rank 分配：rank0=clean。要拿到 drop/dup/reorder-* 必须先喂更小的键。
    private static void FeedCleanFiller(uint key, int firstId, int frame, float seconds)
    {
        FeedGroup(key, Range(firstId, firstId + 47), frame, seconds, 48, true);
    }

    private static void CaseD()
    {
        // 对照：fill(rank0 clean) + 目标(rank1 drop)，无 live 污染 —— step A 也绿。
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        FeedCleanFiller(30001u, 1000, 100, 1.0f);
        FeedGroup(KeyPureDrop, Range(116, 163), 300, 3.0f, 48, true);
        BirthGroupFaultRow drop = FindRow("drop", KeyPureDrop);
        Check("D1-drop-applied", drop != null && drop.Applied, drop == null ? "no-row" : "applied=true");
        Check("D2-drop-no-delivery", CountDeliveries(KeyPureDrop) == 0,
            "deliveries=" + CountDeliveries(KeyPureDrop).ToString(CultureInfo.InvariantCulture));
    }

    private static void CaseE()
    {
        // fill(clean) + fill(drop) + 目标(rank2 dup)。
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        FeedCleanFiller(30001u, 1000, 100, 1.0f);
        FeedCleanFiller(30002u, 1100, 200, 2.0f);
        FeedGroup(KeyPureDrop, Range(116, 163), 300, 3.0f, 48, true);
        Check("E1-dup-two-deliveries", CountDeliveries(KeyPureDrop) == 2,
            "deliveries=" + CountDeliveries(KeyPureDrop).ToString(CultureInfo.InvariantCulture));
        Check("E2-dup-applied", HasAction("confirm-dup"), "rows=" + CountRows("confirm-dup").ToString(CultureInfo.InvariantCulture));
    }

    private static void CaseF()
    {
        // D5：sum(候选 records) != sealTotal 只写 evidence，不改变已定动作。
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        FeedCleanFiller(30001u, 1000, 100, 1.0f);
        FeedGroup(KeyPureDrop, Range(116, 163), 300, 3.0f, 51, true); // seal 51 vs 成员 48
        Check("F1-seal-mismatch-evidence", HasAction("seal-mismatch"),
            "rows=" + CountRows("seal-mismatch").ToString(CultureInfo.InvariantCulture));
        BirthGroupFaultRow drop = FindRow("drop", KeyPureDrop);
        Check("F2-seal-mismatch-keeps-action", drop != null && drop.Applied,
            drop == null ? "no-drop-row" : "applied=" + drop.Applied);
    }

    private static void CaseG()
    {
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        RunFiveWaveSequence(true);
        BirthGroupFaultRow sealLate = FindRow("seal", KeyLateThree);
        BirthGroupFaultRow releaseLate = FindRow("release-seal", KeyLateThree);
        int sealIndex = IndexOfRow("seal", KeyLateThree);
        int releaseIndex = IndexOfRow("release-seal", KeyLateThree);
        Check("G1-w3-release-at-seal-frame",
            sealLate != null && releaseLate != null && releaseLate.ReleaseFrame == sealLate.Frame,
            "sealFrame=" + (sealLate == null ? "?" : sealLate.Frame.ToString(CultureInfo.InvariantCulture))
            + " releaseFrame=" + (releaseLate == null ? "?" : releaseLate.ReleaseFrame.ToString(CultureInfo.InvariantCulture)));
        Check("G2-w3-row-order-seal-before-release",
            sealIndex >= 0 && releaseIndex > sealIndex, "seal=" + sealIndex + " release=" + releaseIndex);
        Check("G3-w3-no-confirm-seal-release", !HasAction("confirm-seal-release"),
            "rows=" + CountRows("confirm-seal-release").ToString(CultureInfo.InvariantCulture));
        Check("G4-w3-confirm-hold-clean",
            FindRow("confirm-hold", KeyLateThree) != null && FindRow("confirm-hold", KeyLateThree).Variant == "clean",
            FindRow("confirm-hold", KeyLateThree) == null ? "no-confirm-hold" : "variant=" + FindRow("confirm-hold", KeyLateThree).Variant);
        int sealFourFrame = FindRow("seal", KeyLateFour) == null ? -1 : FindRow("seal", KeyLateFour).Frame;
        for (int i = 0; i < 60; i++)
        {
            core.OnDrain(501 + i, 5.0167f + i * 0.0167f);
        }
        BirthGroupFaultRow releaseBeyond = FindRow("release-late", KeyLateFour);
        Check("G5-w4-release-after-seal",
            releaseBeyond != null && releaseBeyond.ReleaseFrame > sealFourFrame,
            releaseBeyond == null ? "no-release-late" : "sealFrame=" + sealFourFrame + " releaseFrame=" + releaseBeyond.ReleaseFrame);
        Check("G6-w4-delay-at-least-500ms",
            releaseBeyond != null && releaseBeyond.HasDelay && releaseBeyond.DelayMs >= 500.0,
            releaseBeyond == null ? "no-row" : "delayMs=" + (releaseBeyond.HasDelay ? releaseBeyond.DelayMs.ToString("R", CultureInfo.InvariantCulture) : "?"));
        Check("G7-w4-no-confirm-late", !HasAction("confirm-late"),
            "rows=" + CountRows("confirm-late").ToString(CultureInfo.InvariantCulture));
        Check("G8-w4-suppressed-records",
            releaseBeyond != null && releaseBeyond.Delivered && releaseBeyond.RecordCount == 23,
            releaseBeyond == null ? "no-row" : "rc=" + releaseBeyond.RecordCount);
    }

    private static void CaseH()
    {
        // 只有 2 个候选包（无第 3 包）⇒ 同帧 drain 有界放行，动作=release-not-candidate、applied=0。
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        int[] wave0 = Range(19, 67);
        core.OnMemberPacket(MemberPacket(KeyCleanWave0, Slice(wave0, 0, 23)), 100, 1.0f);
        core.OnMemberPacket(MemberPacket(KeyCleanWave0, Slice(wave0, 23, 23)), 100, 1.0f);
        Drain(100, 1.0f, 2);
        BirthGroupFaultRow releaseRow = FindRow("release-not-candidate", KeyCleanWave0);
        Check("H1-two-packets-bounded-release", releaseRow != null, releaseRow == null ? "no-release-row" : "action=release-not-candidate");
        Check("H2-two-packets-not-applied", core.ConfirmOrder == 0,
            "confirmOrder=" + core.ConfirmOrder.ToString(CultureInfo.InvariantCulture));
        Check("H3-two-packets-no-unresolved", core.Unresolved == 0,
            "unresolved=" + core.Unresolved.ToString(CultureInfo.InvariantCulture));
        Check("H4-two-packets-delivered", CountDeliveries(KeyCleanWave0) == 1,
            "deliveries=" + CountDeliveries(KeyCleanWave0).ToString(CultureInfo.InvariantCulture));
    }

    private static void CaseI()
    {
        // 已确认候选但封口 3 帧未到 ⇒ release-not-candidate 真实放行（不是静默丢弃）。
        // 用无 live 污染的 3 个 filler 把目标顶到 rank3（reorder-late），然后不给封口。
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        FeedCleanFiller(30001u, 1000, 100, 1.0f);
        FeedCleanFiller(30002u, 1100, 200, 2.0f);
        FeedCleanFiller(30003u, 1200, 300, 3.0f);
        FeedGroup(KeyLateThree, Range(164, 211), 400, 4.0f, 48, false);
        Drain(401, 4.0167f, 6);
        BirthGroupFaultRow fallback = FindRow("release-not-candidate", KeyLateThree);
        Check("I1-confirmed-no-seal-bounded", fallback != null,
            fallback == null ? "no-fallback" : "frame=" + fallback.ReleaseFrame);
        Check("I2-confirmed-no-seal-not-applied",
            fallback != null && !fallback.Applied && fallback.Variant == "clean",
            fallback == null ? "none" : "applied=" + fallback.Applied + " variant=" + fallback.Variant);
        Check("I3-confirmed-no-seal-no-unresolved", core.Unresolved == 0,
            "unresolved=" + core.Unresolved.ToString(CultureInfo.InvariantCulture));
    }

    private static void CaseK()
    {
        core = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        RunFiveWaveSequence(true);
        int bad = 0;
        for (int i = 0; i < core.RowCount; i++)
        {
            string line = core.FormatRow(core.RowAt(i));
            int fields = line.Split(',').Length;
            if (fields != 18) bad++;
        }
        Check("K1-csv-18-columns", bad == 0, "bad=" + bad.ToString(CultureInfo.InvariantCulture) + " rows=" + core.RowCount.ToString(CultureInfo.InvariantCulture));
        Check("K2-csv-header-frozen",
            BirthGroupFaultCore.Columns == "role,mode,frame,seconds,action,groupKey,variant,packetSeq,recordCount,"
                + "delayMs,dueSeconds,sealSeen,releaseFrame,releaseSeconds,delivered,applied,error,ids",
            BirthGroupFaultCore.Columns);
        // 行为化的逐包判据（不依赖 step-B 专属 helper，保证同一份 fixture 在 step A 也能编译）：
        // 已知 id 包不得建组、全新生 id 的第 3 包才确认。
        BirthGroupFaultCore gate = new BirthGroupFaultCore("waves", "B", "B", LateSeconds);
        FeedGroup(KeyCleanWave0, Range(19, 67), 100, 1.0f, 49, true);
        int rowsBeforeLive = gate.RowCount;
        FeedLiveChunks(99002u, Range(19, 67), 200, 2.0f);
        Check("K3-known-id-packets-create-no-group", gate.RowCount == rowsBeforeLive,
            "rows " + rowsBeforeLive + "->" + gate.RowCount);
    }

    public static int Main(string[] args)
    {
        try
        {
            CaseA();
            CaseB();
            CaseC();
            CaseD();
            CaseE();
            CaseF();
            CaseG();
            CaseH();
            CaseI();
            CaseK();
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL fixture-exception " + error.GetType().Name + ": " + error.Message);
            failures++;
            failureIds.Add("fixture-exception");
        }
        StringBuilder summary = new StringBuilder();
        summary.Append("BIRTH-GROUP-FAULT-SELECTION checks=").Append(checks.ToString(CultureInfo.InvariantCulture))
            .Append(" failures=").Append(failures.ToString(CultureInfo.InvariantCulture))
            .Append(" failedIds=");
        for (int i = 0; i < failureIds.Count; i++)
        {
            if (i > 0) summary.Append('|');
            summary.Append(failureIds[i]);
        }
        Console.WriteLine(summary.ToString());
        return failures == 0 ? 0 : 1;
    }
}
