using System;
using System.Collections.Generic;

// #248 出生组纯逻辑离线断言（B1-B21 + B28/B29 纯逻辑部分 + #248-b1 的 B35-B41 收齐 deadline）。
// #266：B30/F1 提交记账、B32/F2 三态记账与 F1c 反证、B34a/B34b/B34c = F1b 公式/F1d held 不变式；
// B34b 是 200/50/150/128 反例守卫（把 50 改 tombstone 必须红）。
// 不依赖 UnityEngine/Harmony；与 src/EtgMultiplayerBirthGroupPolicy.cs 同程序集编译，
// 直接断言产品策略类（不是 fixture 复制品）。B22-B27 是 handler 接线级断言，
// 由 plan §19.9 的 F18 hunk（tests/test_hybrid_source_clock.ps1 + HybridSourceClockTests.cs）覆盖；
// 本入口按 UNCOVERED 列出，不冒充 PASS。
namespace EtgMultiplayer
{
    internal static class BirthGroupPolicyTests
    {
        // 只作为封口 [5] 的受测字节值；产品用 ProtocolRevision 符号（此处不复制产品常量语义）。
        private const byte Revision = 136;

        private static int checks;
        private static int failures;

        private delegate bool CaseBody();

        private static void Emit(string line)
        {
            Console.WriteLine(line);
        }

        private static void Case(string name, CaseBody body)
        {
            checks++;
            bool passed;
            try { passed = body(); }
            catch (Exception error) { Emit("CASE_ERROR " + name + " " + error); passed = false; }
            if (!passed) failures++;
            Emit((passed ? "PASS " : "FAIL ") + name);
        }

        private static bool Approx(float a, float b, float tolerance)
        {
            float diff = a - b;
            if (diff < 0f) diff = -diff;
            return diff <= tolerance;
        }

        public static int Main(string[] args)
        {
            Case("B1", delegate
            {
                BirthBatchPlan plan = new BirthBatchPlan();
                plan.Reset();
                if (plan.ChunkCount != 0 || !plan.IsEmpty) return false;
                int[] sizes = new int[] { 1, 23, 24, 48 };
                for (int index = 0; index < sizes.Length; index++)
                {
                    plan.Reset();
                    int members = sizes[index];
                    for (int i = 0; i < members; i++) plan.TryAdd((uint)(1000 + i), 1000u, true);
                    if (plan.Count != members) return false;
                    int chunks = plan.ChunkCount;
                    int expectedChunks = (members + 22) / 23;
                    if (chunks != expectedChunks) return false;
                    for (int c = 0; c < chunks; c++)
                    {
                        int size = plan.ChunkSize(c);
                        int expected = c == chunks - 1 ? members - c * 23 : 23;
                        if (size != expected) return false;
                    }
                }
                if (plan.ChunkSize(-1) != 0 || plan.ChunkSize(99) != 0) return false;
                if (BirthGroupPolicy.RecordsPerPacket != 23) return false;
                return true;
            });

            Case("B2", delegate
            {
                BirthBatchPlan plan = new BirthBatchPlan();
                plan.Reset();
                if (!plan.TryAdd(1u, 1000u, true)) return false;
                if (plan.BatchKey != 1000u) return false;
                if (!plan.TryAdd(2u, 1004u, true)) return false;
                if (plan.BatchKey != 1000u) return false;
                byte[] seal = new byte[16];
                if (plan.WriteSealPacket(seal, Revision) != 16) return false;
                if (BirthGroupPolicy.ReadU32(seal, 0) != BirthGroupPolicy.SealMagic) return false;
                if (seal[4] != 0x30 || seal[5] != Revision || seal[6] != 0 || seal[7] != 0) return false;
                if (BirthGroupPolicy.ReadU32(seal, 8) != 2u) return false;
                if (BirthGroupPolicy.ReadU32(seal, 12) != 1000u) return false;
                plan.ResetBatch();
                if (!plan.TryAdd(3u, 1000u, true)) return false;
                if (plan.BatchKey != 1001u) return false;
                plan.ResetBatch();
                if (!plan.TryAdd(4u, 5000u, true)) return false;
                if (plan.BatchKey != 5000u) return false;
                return true;
            });

            Case("B3", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(10u, 0, 0f) != BirthGroupLedger.SealAction.RejectedTotal) return false;
                if (ledger.NoteSeal(10u, 513, 0f) != BirthGroupLedger.SealAction.RejectedTotal) return false;
                if (ledger.SealsRejected != 2) return false;
                if (ledger.NoteSeal(100u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteSeal(100u, 2, 0f) != BirthGroupLedger.SealAction.DuplicateIgnored) return false;
                if (ledger.DuplicateSeals != 1) return false;
                if (ledger.NoteSeal(50u, 2, 0f) != BirthGroupLedger.SealAction.RejectedStale) return false;
                int received, prepared, total;
                bool hasSeal;
                if (!ledger.TryDescribeGroup(100u, out received, out prepared, out total, out hasSeal)) return false;
                if (received != 0 || !hasSeal || total != 2) return false;
                return true;
            });

            Case("B4", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(200u, 3, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 3; id++)
                {
                    if (ledger.NoteMember(200u, id, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                }
                for (uint id = 1; id <= 3; id++) ledger.NotePrepared(200u, id, 0f);
                if (ledger.DecideGroup(200u, 0.016f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteCommitted(200u, id, 0.016f);
                ledger.NoteGroupFinished(200u);
                if (ledger.CommittedGroups != 1 || ledger.CommittedMembers != 3) return false;
                if (ledger.SplitFrames != 0 || ledger.SplitMembers != 0) return false;
                if (ledger.MissingMembers != 0) return false;
                return true;
            });

            Case("B5", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(300u, 5, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteMember(300u, id, 0f);
                for (uint id = 1; id <= 3; id++) ledger.NotePrepared(300u, id, 0f);
                if (ledger.DecideGroup(300u, 0.10f) != BirthGroupLedger.GroupDecision.WaitMissing) return false;
                if (ledger.DecideGroup(300u, 0.20f) != BirthGroupLedger.GroupDecision.WaitMissing) return false;
                if (ledger.DecideGroup(300u, 0.30f) != BirthGroupLedger.GroupDecision.CommitPartial) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteCommitted(300u, id, 0.30f);
                ledger.NoteGroupFinished(300u);
                if (ledger.MissingMembers != 2) return false;
                return true;
            });

            Case("B6", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(10u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(10u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(10u, 1u, 0f);
                ledger.NoteCommitted(10u, 1u, 0f);
                ledger.NoteGroupFinished(10u);
                if (!ledger.SealSupported) return false;
                if (ledger.NoteMember(400u, 2u, 0.01f) != BirthGroupLedger.MemberAction.Candidate) return false;
                if (ledger.DecideGroup(400u, 0.10f) != BirthGroupLedger.GroupDecision.WaitSeal) return false;
                if (ledger.DecideGroup(400u, 0.26f) != BirthGroupLedger.GroupDecision.CommitUnsealed) return false;
                ledger.NoteGroupFinished(400u);
                if (ledger.UnsealedGroups != 1) return false;
                return true;
            });

            Case("B7", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteMember(500u, 1u, 0f) != BirthGroupLedger.MemberAction.Passthrough) return false;
                if (ledger.NoteMember(500u, 2u, 0.1f) != BirthGroupLedger.MemberAction.Passthrough) return false;
                if (ledger.OpenGroupCount != 0 || ledger.HeldInPendingCount != 0) return false;
                if (ledger.PassthroughMembers != 2) return false;
                return true;
            });

            Case("B8", delegate
            {
                // 封口先到：成员后到可认领，到齐后同帧提交。
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(600u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(600u, 1u, 0.01f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.NoteMember(600u, 2u, 0.01f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(600u, 1u, 0.01f);
                ledger.NotePrepared(600u, 2u, 0.01f);
                if (ledger.DecideGroup(600u, 0.02f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteCommitted(600u, 1u, 0.02f);
                ledger.NoteCommitted(600u, 2u, 0.02f);
                ledger.NoteGroupFinished(600u);
                // 封口迟到（成员已 passthrough）：只记账不撤销、不回开组。
                BirthGroupLedger late = new BirthGroupLedger();
                if (late.NoteMember(700u, 9u, 0f) != BirthGroupLedger.MemberAction.Passthrough) return false;
                if (late.NoteSeal(700u, 1, 0f) != BirthGroupLedger.SealAction.LateIgnored) return false;
                if (late.LateSeals != 1 || late.OpenGroupCount != 0 || late.PassthroughMembers != 1) return false;
                if (!late.SealSupported) return false;
                return true;
            });

            Case("B9", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(800u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(800u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.NoteMember(800u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                int received, prepared, total;
                bool hasSeal;
                ledger.TryDescribeGroup(800u, out received, out prepared, out total, out hasSeal);
                if (received != 1) return false;
                if (ledger.NoteSeal(800u, 2, 0f) != BirthGroupLedger.SealAction.DuplicateIgnored) return false;
                if (ledger.NoteMember(800u, 2u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(800u, 1u, 0f);
                ledger.NotePrepared(800u, 2u, 0f);
                if (ledger.DecideGroup(800u, 0.02f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteCommitted(800u, 1u, 0.02f);
                ledger.NoteCommitted(800u, 2u, 0.02f);
                ledger.NoteGroupFinished(800u);
                if (ledger.CommittedMembers != 2) return false;
                if (ledger.DecideGroup(800u, 0.03f) != BirthGroupLedger.GroupDecision.Absent) return false;
                return true;
            });

            Case("B10", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(0xFFFFFFF0u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(0xFFFFFFF0u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(0xFFFFFFF0u, 1u, 0f);
                ledger.NoteCommitted(0xFFFFFFF0u, 1u, 0f);
                ledger.NoteGroupFinished(0xFFFFFFF0u);
                if (ledger.NoteSeal(5u, 1, 0.1f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(5u, 2u, 0.1f) != BirthGroupLedger.MemberAction.Claim) return false;
                return true;
            });

            Case("B11", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(1000u, 300, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 300; id++) ledger.NoteMember(1000u, id, 0f);
                for (uint id = 1; id <= 300; id++) ledger.NotePrepared(1000u, id, 0f);
                if (ledger.DecideGroup(1000u, 0.000f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                uint idn = 1u;
                for (int i = 0; i < 128; i++) { ledger.NoteCommitted(1000u, idn, 0.000f); idn++; }
                if (ledger.DecideGroup(1000u, 0.016f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                for (int i = 0; i < 128; i++) { ledger.NoteCommitted(1000u, idn, 0.016f); idn++; }
                if (ledger.DecideGroup(1000u, 0.032f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                for (int i = 0; i < 44; i++) { ledger.NoteCommitted(1000u, idn, 0.032f); idn++; }
                ledger.NoteGroupFinished(1000u);
                if (ledger.SplitFrames != 2) return false;
                if (ledger.SplitMembers != 172) return false;
                if (ledger.CommittedMembers != 300) return false;
                if (BirthGroupPolicy.CommitWindowPerFrame != 128) return false;
                return true;
            });

            Case("B12", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(1u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(1u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(1u, 1u, 0f);
                ledger.NoteCommitted(1u, 1u, 0f);
                ledger.NoteGroupFinished(1u);
                for (int i = 0; i < 17; i++)
                    ledger.NoteMember((uint)(100 + i), (uint)(1000 + i), 0.01f);
                if (ledger.OpenGroupCount > BirthGroupPolicy.MaxGroups) return false;
                if (ledger.OverflowEvictedGroups < 1) return false;
                uint evicted = ledger.TakeEvictedGroupKey();
                if (evicted != 100u) return false;
                if (ledger.OverflowEvictedMembers < 1) return false;
                return true;
            });

            Case("B13", delegate
            {
                // 旧端常量复算：封口是 16B 普通 0x30 布局；count=0 ⇒ 16+0*48==16 通过精确门；
                // >=12 下界门（World/Mod）也通过；旧发端从不会发 count=0（新语义专用于组封口）。
                if (BirthGroupPolicy.SealPacketSize != 16) return false;
                if (BirthGroupPolicy.SealPacketSize + 0 * BirthGroupPolicy.ProjectileRecordSize != 16) return false;
                if (BirthGroupPolicy.SealPacketSize + 23 * BirthGroupPolicy.ProjectileRecordSize != 1120) return false;
                if (BirthGroupPolicy.SealPacketSize < 12) return false;
                return true;
            });

            Case("B14", delegate
            {
                uint key;
                int total;
                if (BirthGroupPolicy.TryDecodeSeal(null, Revision, out key, out total)) return false;
                if (BirthGroupPolicy.TryDecodeSeal(new byte[7], Revision, out key, out total)) return false;
                byte[] wrongMagic = new byte[16];
                BirthGroupPolicy.WriteSealPacket(wrongMagic, Revision, 7u, 1);
                wrongMagic[0] = 0;
                if (BirthGroupPolicy.TryDecodeSeal(wrongMagic, Revision, out key, out total)) return false;
                byte[] wrongRevision = new byte[16];
                BirthGroupPolicy.WriteSealPacket(wrongRevision, Revision, 7u, 1);
                wrongRevision[5] = (byte)(Revision + 1);
                if (BirthGroupPolicy.TryDecodeSeal(wrongRevision, Revision, out key, out total)) return false;
                byte[] badTotal = new byte[16];
                BirthGroupPolicy.WriteU32(badTotal, 0, BirthGroupPolicy.SealMagic);
                badTotal[4] = 0x30; badTotal[5] = Revision;
                if (BirthGroupPolicy.TryDecodeSeal(badTotal, Revision, out key, out total)) return false;
                BirthGroupPolicy.WriteU32(badTotal, 8, 513u);
                if (BirthGroupPolicy.TryDecodeSeal(badTotal, Revision, out key, out total)) return false;
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9u, int.MinValue, 0f) != BirthGroupLedger.SealAction.RejectedTotal) return false;
                if (ledger.DecideGroup(12345u, 0f) != BirthGroupLedger.GroupDecision.Absent) return false;
                byte[] valid = new byte[16];
                BirthGroupPolicy.WriteSealPacket(valid, Revision, 11u, 2);
                if (!BirthGroupPolicy.TryDecodeSeal(valid, Revision, out key, out total)) return false;
                if (key != 11u || total != 2) return false;
                return true;
            });

            Case("B15", delegate
            {
                if (BirthGroupPolicy.MaxGroupMembers != PendingProjectilePolicy.PendingCapacity) return false;
                if (!(BirthGroupPolicy.SealDeadline >= 2f * 0.05f)) return false;
                if (BirthGroupPolicy.MaxGroupMembers != 512) return false;
                return true;
            });

            Case("B16", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                ledger.NoteSeal(1u, 1, 0f);
                ledger.NoteMember(1u, 1u, 0f);
                ledger.NotePrepared(1u, 1u, 0f);
                ledger.NoteCommitted(1u, 1u, 0f);
                ledger.NoteGroupFinished(1u);
                ledger.Reset();
                if (ledger.OpenGroupCount != 0 || ledger.HeldInPendingCount != 0) return false;
                if (ledger.SealSupported || ledger.LastSealKey != 0u) return false;
                if (ledger.SealsAccepted != 0 || ledger.CommittedGroups != 0 || ledger.CommittedMembers != 0) return false;
                if (ledger.MissingMembers != 0 || ledger.SplitFrames != 0 || ledger.OverflowEvictedGroups != 0) return false;
                if (ledger.TakeEvictedGroupKey() != 0u) return false;
                return true;
            });

            Case("B17", delegate
            {
                BirthBatchPlan plan = new BirthBatchPlan();
                plan.Reset();
                if (plan.TryAdd(1u, 1000u, false)) return false;
                if (plan.Count != 0 || plan.SkippedNotFrameCertain != 1) return false;
                if (!plan.TryAdd(2u, 1000u, true)) return false;
                if (plan.BatchKey != 1000u) return false;
                plan.ResetBatch();
                if (!plan.TryAdd(3u, 1000u, true)) return false;
                if (plan.Count != 1) return false;
                if (plan.BatchKey != 1001u) return false;
                return true;
            });

            Case("B18", delegate
            {
                // 封口对旧端 offset 的量化：封口 sample 用批源时刻（合法 source time），
                // 最早封口比成员首包早 delta ms ⇒ Offset 至多被拉小 delta（不产生虚假跃变）。
                uint key = 1000u;
                SourceOffsetEstimator baseline = new SourceOffsetEstimator();
                float firstArrival = 0.100f;
                for (int i = 0; i < 4; i++) baseline.Observe(key + (uint)(i * 50), firstArrival + i * 0.05f);
                if (!baseline.Has || baseline.Samples != 4) return false;
                int[] deltas = new int[] { 5, 20, 80 };
                for (int index = 0; index < deltas.Length; index++)
                {
                    int delta = deltas[index];
                    SourceOffsetEstimator sealFirst = new SourceOffsetEstimator();
                    sealFirst.Observe(key, firstArrival - delta / 1000f);
                    for (int i = 0; i < 4; i++) sealFirst.Observe(key + (uint)(i * 50), firstArrival + i * 0.05f);
                    if (!sealFirst.Has) return false;
                    float impact = baseline.Offset - sealFirst.Offset;
                    float bound = delta / 1000f;
                    if (impact < -0.0001f || impact > bound + 0.0001f) return false;
                }
                return true;
            });

            Case("B19", delegate
            {
                if (BirthCommitSample.Plan(false, 0.5f, 0.4f) != BirthCommitSample.ModeSeedAlign) return false;
                if (!BirthCommitSample.RequiresResample(BirthCommitSample.ModeSeedAlign)) return false;
                if (BirthCommitSample.Plan(true, 0.5f, 0.4f) != BirthCommitSample.ModeResampleLatest) return false;
                if (!BirthCommitSample.RequiresResample(BirthCommitSample.ModeResampleLatest)) return false;
                if (BirthCommitSample.Plan(true, 0.3f, 0.4f) != BirthCommitSample.ModeAdvance) return false;
                if (!BirthCommitSample.RequiresResample(BirthCommitSample.ModeAdvance)) return false;
                return true;
            });

            Case("B20", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(100u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(100u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(100u, 1u, 0f);
                if (ledger.NoteSeal(200u, 1, 0.01f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(200u, 2u, 0.01f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(200u, 2u, 0.01f);
                if (ledger.DecideGroup(200u, 0.05f) != BirthGroupLedger.GroupDecision.WaitOlder) return false;
                if (ledger.DecideGroup(200u, 0.30f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteCommitted(200u, 2u, 0.30f);
                ledger.NoteGroupFinished(200u);
                if (ledger.ReorderedGroups != 1) return false;
                if (ledger.DecideGroup(100u, 0.30f) != BirthGroupLedger.GroupDecision.CommitPartial) return false;
                ledger.NoteGroupFinished(100u);
                if (ledger.MissingMembers != 1) return false;
                return true;
            });

            Case("B21", delegate
            {
                if (!BirthGroupPolicy.IsOff("1")) return false;
                if (BirthGroupPolicy.IsOff("0")) return false;
                if (BirthGroupPolicy.IsOff(null)) return false;
                BirthGroupLedger ledger = new BirthGroupLedger();
                ledger.SetEnabled(false);
                if (ledger.NoteMember(1u, 1u, 0f) != BirthGroupLedger.MemberAction.Passthrough) return false;
                if (ledger.NoteSeal(1u, 1, 0f) == BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.OpenGroupCount != 0 || ledger.HeldInPendingCount != 0) return false;
                if (ledger.OffModeMembers != 1) return false;
                ledger.SetEnabled(true);
                if (ledger.NoteMember(2u, 2u, 1f) != BirthGroupLedger.MemberAction.Passthrough) return false;
                return true;
            });

            Case("B28", delegate
            {
                // 纯逻辑部分：held 只统计"仍在 pending、未 prepare/未释放"的组成员；
                // 接线级（prepared 不进 live/更新包不写 live）由 F18 hunk 覆盖。
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(6000u, 3, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteMember(6000u, id, 0f);
                if (ledger.HeldInPendingCount != 3) return false;
                ledger.NotePrepared(6000u, 1u, 0f);
                if (ledger.HeldInPendingCount != 2) return false;
                ledger.NoteReleased(6000u, 2u, 0f);
                if (ledger.HeldInPendingCount != 1) return false;
                ledger.NotePrepared(6000u, 3u, 0f);
                if (ledger.HeldInPendingCount != 0) return false;
                return true;
            });

            Case("B29", delegate
            {
                // 释放分账：missing=total-received 只算网络丢失，不把 deadline 释放当 missing；
                // 各计数互斥；同一成员不重复释放。
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(7000u, 5, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteMember(7000u, id, 0f);
                ledger.NotePrepared(7000u, 1u, 0f);
                ledger.NoteReleased(7000u, 2u, 0f);
                ledger.NoteReleased(7000u, 3u, 0f);
                ledger.NoteCommitted(7000u, 1u, 0f);
                ledger.NoteGroupFinished(7000u);
                if (ledger.MissingMembers != 2) return false;
                if (ledger.ReleasedAfterDeadline != 2) return false;
                if (ledger.UnpreparedAtDeadline != 0) return false;
                BirthGroupLedger second = new BirthGroupLedger();
                if (second.NoteSeal(7001u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                second.NoteMember(7001u, 1u, 0f);
                second.NoteMember(7001u, 2u, 0f);
                second.NotePrepared(7001u, 1u, 0f);
                second.NoteTemplateDeferred(7001u, 2u, 0f);
                second.NoteCommitted(7001u, 1u, 0f);
                second.NoteGroupFinished(7001u);
                if (second.TemplateDeferred != 1) return false;
                if (second.MissingMembers != 0) return false;
                return true;
            });

            // #266 B30：F1 提交记账语义——全部 commit 后 outstanding=0、组可结束（产品必须调 NoteCommitted）。
            Case("B30", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9000u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                ledger.NoteMember(9000u, 1u, 0f);
                ledger.NoteMember(9000u, 2u, 0f);
                ledger.NotePrepared(9000u, 1u, 0f);
                ledger.NotePrepared(9000u, 2u, 0f);
                if (ledger.GroupPreparedOutstanding(9000u) != 2) return false;
                ledger.NoteCommitted(9000u, 1u, 0f);
                ledger.NoteCommitted(9000u, 2u, 0f);
                if (ledger.GroupPreparedOutstanding(9000u) != 0) return false;
                if (ledger.DecideGroup(9000u, 0.5f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteGroupFinished(9000u);
                if (ledger.CommittedGroups != 1 || ledger.OpenGroupCount != 0) return false;
                if (ledger.MissingMembers != 0 || ledger.UnpreparedAtDeadline != 0) return false;
                return ledger.HeldInPendingCount == 0;
            });

            // #266 B32：F2 三态记账语义（pending→Released；prepared→Failed；prepared 原生销毁→PrepareFailed），
            // 并反证 F1c：同一未 prepare 成员若被二次结算会重复计数（产品只允许在 0x31 删除点记一次）。
            Case("B32", delegate
            {
                BirthGroupLedger released = new BirthGroupLedger();
                if (released.NoteSeal(9200u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                released.NoteMember(9200u, 1u, 0f);
                released.NoteMember(9200u, 2u, 0f);
                released.NotePrepared(9200u, 1u, 0f);
                released.NoteReleased(9200u, 2u, 0f);
                if (released.DecideGroup(9200u, 0.01f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                released.NoteCommitted(9200u, 1u, 0f);
                if (released.GroupPreparedOutstanding(9200u) != 0) return false;
                released.NoteGroupFinished(9200u);
                if (released.CommittedGroups != 1 || released.MissingMembers != 0) return false;
                if (released.ReleasedAfterDeadline != 1 || released.CommitTombstoned != 0) return false;
                BirthGroupLedger tomb = new BirthGroupLedger();
                if (tomb.NoteSeal(9201u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                tomb.NoteMember(9201u, 1u, 0f);
                tomb.NoteMember(9201u, 2u, 0f);
                tomb.NotePrepared(9201u, 1u, 0f);
                tomb.NotePrepared(9201u, 2u, 0f);
                tomb.NoteCommitTombstoned(9201u, 1u, 0f);
                tomb.NoteCommitted(9201u, 2u, 0f);
                if (tomb.GroupPreparedOutstanding(9201u) != 0) return false;
                if (tomb.DecideGroup(9201u, 0.5f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                tomb.NoteGroupFinished(9201u);
                if (tomb.CommittedGroups != 1 || tomb.CommitTombstoned != 1 || tomb.MissingMembers != 0) return false;
                BirthGroupLedger failed = new BirthGroupLedger();
                if (failed.NoteSeal(9202u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                failed.NoteMember(9202u, 1u, 0f);
                failed.NoteMember(9202u, 2u, 0f);
                failed.NotePrepared(9202u, 1u, 0f);
                failed.NotePrepareFailed(9202u, 1u, 0f);
                failed.NotePrepared(9202u, 2u, 0f);
                failed.NoteCommitted(9202u, 2u, 0f);
                if (failed.GroupPreparedOutstanding(9202u) != 0 || failed.PrepareFailed != 1) return false;
                failed.NoteGroupFinished(9202u);
                if (failed.CommittedGroups != 1 || failed.MissingMembers != 0) return false;
                BirthGroupLedger doubleRelease = new BirthGroupLedger();
                if (doubleRelease.NoteSeal(9203u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                doubleRelease.NoteMember(9203u, 1u, 0f);
                doubleRelease.NoteMember(9203u, 2u, 0f);
                doubleRelease.NoteReleased(9203u, 2u, 0f);
                doubleRelease.NoteReleased(9203u, 2u, 0f);
                if (doubleRelease.ReleasedAfterDeadline != 2) return false;
                return true;
            });

            // #266 B34a：F1b 正例——已 prepared 成员 tombstone 后 outstanding 扣 Failed、组可 finish。
            Case("B34a", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9100u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                ledger.NoteMember(9100u, 1u, 0f);
                ledger.NoteMember(9100u, 2u, 0f);
                ledger.NotePrepared(9100u, 1u, 0f);
                ledger.NotePrepared(9100u, 2u, 0f);
                ledger.NoteCommitTombstoned(9100u, 1u, 0f);
                if (ledger.GroupPreparedOutstanding(9100u) != 1) return false;
                ledger.NoteCommitted(9100u, 2u, 0f);
                if (ledger.GroupPreparedOutstanding(9100u) != 0) return false;
                if (ledger.DecideGroup(9100u, 0.5f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteGroupFinished(9100u);
                if (ledger.CommittedGroups != 1 || ledger.CommitTombstoned != 1) return false;
                if (ledger.MissingMembers != 0 || ledger.UnpreparedAtDeadline != 0) return false;
                return ledger.HeldInPendingCount == 0;
            });

            // #266 B34b（反例守卫）：200/50/150/128——未 prepared 的 50 只能走 Released，不得计入 Failed；
            // 否则 outstanding=150-128-50→0 提前 finish、余 22 个 prepared 永久隐藏。负控=把 50 改 tombstone 必须红。
            Case("B34b", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9300u, 200, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                uint id;
                for (id = 1u; id <= 200u; id++) ledger.NoteMember(9300u, id, 0f);
                for (id = 1u; id <= 150u; id++) ledger.NotePrepared(9300u, id, 0f);
                for (id = 151u; id <= 200u; id++) ledger.NoteReleased(9300u, id, 0f);
                for (id = 1u; id <= 128u; id++) ledger.NoteCommitted(9300u, id, 0f);
                if (ledger.GroupPreparedOutstanding(9300u) != 22) return false;
                for (id = 129u; id <= 150u; id++) ledger.NoteCommitted(9300u, id, 0f);
                if (ledger.GroupPreparedOutstanding(9300u) != 0) return false;
                if (ledger.DecideGroup(9300u, 0.5f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteGroupFinished(9300u);
                if (ledger.CommittedGroups != 1 || ledger.MissingMembers != 0) return false;
                if (ledger.ReleasedAfterDeadline != 50 || ledger.CommitTombstoned != 0) return false;
                return ledger.HeldInPendingCount == 0;
            });

            // #266 B34c：F1d held 不变式——Failed 系列（仅 prepared 调用）不得再扣 held；
            // 任意混合序列后 HeldInPendingCount==pending 中 birthGroupKey!=0 的成员数且≥0。
            Case("B34c", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9400u, 3, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                ledger.NoteMember(9400u, 1u, 0f);
                ledger.NoteMember(9400u, 2u, 0f);
                ledger.NoteMember(9400u, 3u, 0f);
                if (ledger.HeldInPendingCount != 3) return false;
                ledger.NotePrepared(9400u, 1u, 0f);
                if (ledger.HeldInPendingCount != 2) return false;
                ledger.NoteCommitTombstoned(9400u, 1u, 0f);
                if (ledger.HeldInPendingCount != 2) return false;
                ledger.NotePrepared(9400u, 2u, 0f);
                if (ledger.HeldInPendingCount != 1) return false;
                ledger.NotePrepareFailed(9400u, 2u, 0f);
                if (ledger.HeldInPendingCount != 1) return false;
                ledger.NoteReleased(9400u, 3u, 0f);
                return ledger.HeldInPendingCount == 0;
            });
            // #266 B31：F3a 淘汰通道 + RF-F3a-1 扩展——账本在删除组对象前保留 oldest 组全部成员 id，
            // 交还产品后清空；Drop/Replace 前缀、重复 Copy、多批淘汰顺序、Reset 清空与旧单键 API 兼容。
            Case("B31", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                uint nextId = 1u;
                for (uint g = 0u; g < 16u; g++)
                {
                    uint key = 1000u + g;
                    if (ledger.NoteSeal(key, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                    ledger.NoteMember(key, nextId++, 0f);
                    ledger.NoteMember(key, nextId++, 0f);
                }
                if (ledger.OpenGroupCount != 16) return false;
                if (ledger.HeldInPendingCount != 32) return false;
                // 第 17 组触发容量淘汰：oldest = key 1000，成员 id 1,2
                if (ledger.NoteSeal(1016u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.OpenGroupCount != 16) return false;
                if (ledger.OverflowEvictedGroups != 1 || ledger.OverflowEvictedMembers != 2) return false;
                if (ledger.HeldInPendingCount != 30) return false;
                // ① 重复 Copy 为叠加语义（不 Clear 不会清空）
                List<uint> repeated = new List<uint>();
                ledger.CopyEvictedMemberIds(repeated);
                ledger.CopyEvictedMemberIds(repeated);
                if (repeated.Count != 4 || repeated[0] != 1u || repeated[1] != 2u
                    || repeated[2] != 1u || repeated[3] != 2u) return false;
                // ② Drop 前缀：count<=0 无操作；drop 1 后剩 [2]；drop >= Count 清空
                ledger.DropEvictedMemberIds(0);
                ledger.DropEvictedMemberIds(-3);
                List<uint> beforeDrop = new List<uint>();
                ledger.CopyEvictedMemberIds(beforeDrop);
                if (beforeDrop.Count != 2) return false;
                ledger.DropEvictedMemberIds(1);
                List<uint> afterDrop = new List<uint>();
                ledger.CopyEvictedMemberIds(afterDrop);
                if (afterDrop.Count != 1 || afterDrop[0] != 2u) return false;
                ledger.DropEvictedMemberIds(5);
                List<uint> afterDropAll = new List<uint>();
                ledger.CopyEvictedMemberIds(afterDropAll);
                if (afterDropAll.Count != 0) return false;
                // ③ Replace：整体写回剩余 prepared ids（Clear + AddRange）
                List<uint> remaining = new List<uint>();
                remaining.Add(2u);
                ledger.ReplaceEvictedMemberIds(remaining);
                List<uint> afterReplace = new List<uint>();
                ledger.CopyEvictedMemberIds(afterReplace);
                if (afterReplace.Count != 1 || afterReplace[0] != 2u) return false;
                ledger.ClearEvictedMemberIds();
                // ④ 多批淘汰：第 18 组淘汰 key 1001（ids 3,4），顺序保留；旧 API 仍返回 oldest key
                if (ledger.TakeEvictedGroupKey() != 1000u) return false;
                if (ledger.TakeEvictedGroupKey() != 0u) return false;
                if (ledger.NoteSeal(1017u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.OverflowEvictedGroups != 2 || ledger.OverflowEvictedMembers != 4) return false;
                if (ledger.HeldInPendingCount != 28) return false;
                List<uint> second = new List<uint>();
                ledger.CopyEvictedMemberIds(second);
                if (second.Count != 2 || second[0] != 3u || second[1] != 4u) return false;
                if (ledger.TakeEvictedGroupKey() != 1001u) return false;
                // ⑤ Reset 清空残留：未 Clear 的 [3,4] 与组状态一并清掉
                ledger.Reset();
                List<uint> afterReset = new List<uint>();
                ledger.CopyEvictedMemberIds(afterReset);
                if (afterReset.Count != 0) return false;
                if (ledger.TakeEvictedGroupKey() != 0u) return false;
                if (ledger.OpenGroupCount != 0) return false;
                if (ledger.HeldInPendingCount != 0) return false;
                return true;
            });
            // #248-b1 B35：收齐但尚未到 deadline——CompletedAt 起点 + 有未准备成员 ⇒ ContinuePrepare；
            // 补 prepare 后同一组转 CommitSameFrame（收齐分支不回归）。
            Case("B35", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9500u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(9500u, 1u, 0.10f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.NoteMember(9500u, 2u, 0.10f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.DecideGroup(9500u, 0.11f) != BirthGroupLedger.GroupDecision.ContinuePrepare) return false;
                if (ledger.DecideGroup(9500u, 0.30f) != BirthGroupLedger.GroupDecision.ContinuePrepare) return false;
                ledger.NotePrepared(9500u, 1u, 0.30f);
                ledger.NotePrepared(9500u, 2u, 0.30f);
                if (ledger.DecideGroup(9500u, 0.31f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                return true;
            });


            // #248-b1 B35b（seal-last）：成员先到齐、封口后到 ⇒ NoteSeal 记收齐；普通顺序下一帧
            // 不得因旧 OpenedAt 误判 CommitPartial。
            Case("B35b", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(20000u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(20000u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(20000u, 1u, 0f);
                ledger.NoteCommitted(20000u, 1u, 0f);
                ledger.NoteGroupFinished(20000u);
                if (ledger.NoteMember(20001u, 2u, 0.10f) != BirthGroupLedger.MemberAction.Candidate) return false;
                if (ledger.NoteMember(20001u, 3u, 0.10f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.NoteSeal(20001u, 2, 0.20f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.DecideGroup(20001u, 0.21f) != BirthGroupLedger.GroupDecision.ContinuePrepare) return false;
                ledger.NotePrepared(20001u, 2u, 0.21f);
                ledger.NotePrepared(20001u, 3u, 0.21f);
                if (ledger.DecideGroup(20001u, 0.22f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                return true;
            });

            // #248-b1 B36：收齐后超过 SealDeadline 仍未 prepare ⇒ CommitPartial（复用枚举）；
            // 随后按产品释放路径 NoteReleased 全部未准备成员，NoteGroupFinished 不得记 Unprepared/Missing。
            Case("B36", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9600u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(9600u, 1u, 1.0f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.NoteMember(9600u, 2u, 1.0f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.DecideGroup(9600u, 1.30f) != BirthGroupLedger.GroupDecision.CommitPartial) return false;
                ledger.NoteReleased(9600u, 1u, 1.30f);
                ledger.NoteReleased(9600u, 2u, 1.30f);
                ledger.NoteGroupFinished(9600u);
                if (ledger.ReleasedAfterDeadline != 2) return false;
                if (ledger.UnpreparedAtDeadline != 0) return false;
                if (ledger.MissingMembers != 0) return false;
                if (ledger.CommittedMembers != 0 || ledger.CommittedGroups != 1) return false;
                return ledger.HeldInPendingCount == 0;
            });

            // #248-b1 B37 负控 A（未收齐）：Received<Total 时 deadline 仍按 OpenedAt 原语义走 CommitPartial，
            // 结束后 MissingMembers==Total-Received；新分支不改未收齐语义。
            Case("B37", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9700u, 5, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteMember(9700u, id, 0.10f);
                if (ledger.DecideGroup(9700u, 0.20f) != BirthGroupLedger.GroupDecision.WaitMissing) return false;
                if (ledger.DecideGroup(9700u, 0.40f) != BirthGroupLedger.GroupDecision.CommitPartial) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteCommitted(9700u, id, 0.40f);
                ledger.NoteGroupFinished(9700u);
                if (ledger.MissingMembers != 2) return false;
                if (ledger.ReleasedAfterDeadline != 0 || ledger.UnpreparedAtDeadline != 0) return false;
                return true;
            });

            // #248-b1 B38 负控 B（未封口）：无封口组超过 OpenedAt deadline 仍返回 CommitUnsealed。
            Case("B38", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9800u, 1, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(9800u, 1u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                ledger.NotePrepared(9800u, 1u, 0f);
                ledger.NoteCommitted(9800u, 1u, 0f);
                ledger.NoteGroupFinished(9800u);
                if (ledger.NoteMember(9801u, 2u, 0.10f) != BirthGroupLedger.MemberAction.Candidate) return false;
                if (ledger.DecideGroup(9801u, 0.20f) != BirthGroupLedger.GroupDecision.WaitSeal) return false;
                if (ledger.DecideGroup(9801u, 0.40f) != BirthGroupLedger.GroupDecision.CommitUnsealed) return false;
                ledger.NoteGroupFinished(9801u);
                return ledger.UnsealedGroups == 1;
            });

            // #248-b1 B39 负控 C（正常齐全组）：收齐、全部 prepare、未超时 ⇒ CommitSameFrame 不回归。
            Case("B39", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(9900u, 3, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteMember(9900u, id, 0.02f);
                for (uint id = 1; id <= 3; id++) ledger.NotePrepared(9900u, id, 0.02f);
                if (ledger.DecideGroup(9900u, 0.03f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                for (uint id = 1; id <= 3; id++) ledger.NoteCommitted(9900u, id, 0.03f);
                ledger.NoteGroupFinished(9900u);
                if (ledger.MissingMembers != 0 || ledger.UnpreparedAtDeadline != 0) return false;
                return ledger.CommittedMembers == 3 && ledger.SplitFrames == 0;
            });

            // #248-b1 B40 反证 D：组 Opening 早已超过 deadline，但刚收齐 ⇒ CompletedAt=now，
            // now-CompletedAt<SealDeadline ⇒ ContinuePrepare（若用 OpenedAt 会误判超时）。
            Case("B40", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(10000u, 2, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(10000u, 1u, 0.05f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.DecideGroup(10000u, 0.20f) != BirthGroupLedger.GroupDecision.WaitMissing) return false;
                if (ledger.NoteMember(10000u, 2u, 0.24f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.DecideGroup(10000u, 0.26f) != BirthGroupLedger.GroupDecision.ContinuePrepare) return false;
                return true;
            });


            // #248-b1 B40b（哨兵反证）：now==0f 时收齐也必须生效——OpenedAt=-0.30 早已过阈值时，
            // CompletedRecorded=true 让起点取 CompletedAt=0f ⇒ ContinuePrepare；若用 CompletedAt==0
            // 兼作未收齐会退回 OpenedAt 并误判 CommitPartial。
            Case("B40b", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(21000u, 2, -0.30f) != BirthGroupLedger.SealAction.Accepted) return false;
                if (ledger.NoteMember(21000u, 1u, -0.30f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.NoteMember(21000u, 2u, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                if (ledger.DecideGroup(21000u, 0f) != BirthGroupLedger.GroupDecision.ContinuePrepare) return false;
                if (ledger.DecideGroup(21000u, 0.25f) != BirthGroupLedger.GroupDecision.CommitPartial) return false;
                return true;
            });

            // #248-b1 B41 计数不变量：ReleasedAfterDeadline==释放次数、UnpreparedAtDeadline==0、
            // MissingMembers==0；既有 Seal/Prepare/Commit 计数不回归。
            Case("B41", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(10100u, 4, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 1; id <= 4; id++) ledger.NoteMember(10100u, id, 0.10f);
                ledger.NotePrepared(10100u, 1u, 0.10f);
                ledger.NoteReleased(10100u, 2u, 0.10f);
                ledger.NoteReleased(10100u, 3u, 0.10f);
                ledger.NoteReleased(10100u, 4u, 0.10f);
                if (ledger.ReleasedAfterDeadline != 3) return false;
                if (ledger.DecideGroup(10100u, 0.12f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                ledger.NoteCommitted(10100u, 1u, 0.12f);
                ledger.NoteGroupFinished(10100u);
                if (ledger.ReleasedAfterDeadline != 3) return false;
                if (ledger.UnpreparedAtDeadline != 0) return false;
                if (ledger.MissingMembers != 0) return false;
                if (ledger.SealsAccepted != 1 || ledger.CommittedMembers != 1) return false;
                return ledger.SplitFrames == 0 && ledger.SplitMembers == 0;
            });
            Emit("UNCOVERED B22 wiring: count=0 only seal branch (no record loop/Observe/Classify/pending) — F18 hunk");
            Emit("UNCOVERED B23 wiring: first-sight key hit claims in ledger (no immediate create) / existing id updates unaffected — F18 hunk");
            Emit("UNCOVERED B24 wiring: passthrough zero-wait and candidate CommitUnsealed at deadline — F18 hunk");
            Emit("UNCOVERED B25 wiring: duplicate/stale/first-seal-then-member claim on real handler — F18 hunk");
            Emit("UNCOVERED B26 wiring: prepare/commit failure no tombstone/QueueContact/lease — F18 hunk");
            Emit("UNCOVERED B27 wiring: pool/renderer restore symmetry and recycled borrow state — F18 hunk/native");
            Emit("BIRTH-GROUP-POLICY checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
