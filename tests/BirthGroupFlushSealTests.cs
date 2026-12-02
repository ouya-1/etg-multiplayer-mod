using System;
using System.Collections.Generic;

// #1506 离线接线夹具：直接抽取 src/EtgMultiplayerProjectiles.cs 的 FlushBirthGroupBatch、
// BirthBatchMember 与 BirthGroupNowMs，配合产品 EtgMultiplayerBirthGroupPolicy /
// EtgMultiplayerProjectileWire 验证过滤已死成员后的封口 totalMembers 语义。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const uint Magic = 0x4D475445u;
        private const byte MsgProjectileSnapshot = 0x30;
        private const byte ProtocolRevision = 136;
        private const int ProjectileHeaderSize = 16;
        private const int ProjectileSourceOffset = 12;
        private const int ProjectileRecordSize = 52;
        private const int MaxProjectileSnapshotRecords = 22;

        private sealed class Projectile { }

        private sealed class NetworkProjectile
        {
            public uint id;
            public Projectile projectile;
            public bool birthBatchPending;
        }

        private static bool birthGroupOff;
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        private readonly BirthBatchPlan birthBatchPlan = new BirthBatchPlan();
        private readonly List<BirthBatchMember> birthBatchMembers = new List<BirthBatchMember>();
        private readonly List<BirthBatchMember> scratchBirthBatchMembers = new List<BirthBatchMember>();
        private readonly byte[] birthGroupSealScratch = new byte[BirthGroupPolicy.SealPacketSize];
        private readonly byte[][] projectileChunks = new byte[MaxProjectileSnapshotRecords + 1][];
        private bool IsClient { get { return false; } }
        private sealed class ResetFrame { public int phase; }
        private sealed class ResetPlan { public bool worldStarted = true; public readonly ResetFrame frame = new ResetFrame(); }
        private ResetPlan gunSoulReset;
        private uint projectileSequence;
        private long birthGroupBatchesSent, birthGroupMembersSent, birthGroupPacketsSent;
        private long birthGroupSealsSent, birthGroupBytesSent, birthGroupMaxBatch;
        private long birthGroupFlushFailures, birthGroupFlushAbandoned, birthGroupFallbackFlushes;
        private float birthGroupLastBatchMillis;

        private readonly List<byte[]> sentPackets = new List<byte[]>();

        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex) { }

        private bool BroadcastWorldPacket(byte[] packet)
        {
            sentPackets.Add(gunSoulReset == null ? (byte[])packet.Clone() : packet);
            return true;
        }

        private void ResetHarness()
        {
            birthGroupOff = false;
            gunSoulReset = null;
            hostProjectiles.Clear();
            birthBatchPlan.Reset();
            birthBatchMembers.Clear();
            scratchBirthBatchMembers.Clear();
            Array.Clear(birthGroupSealScratch, 0, birthGroupSealScratch.Length);
            projectileSequence = 0u;
            birthGroupBatchesSent = birthGroupMembersSent = birthGroupPacketsSent = 0;
            birthGroupSealsSent = birthGroupBytesSent = birthGroupMaxBatch = 0;
            birthGroupFlushFailures = birthGroupFlushAbandoned = birthGroupFallbackFlushes = 0;
            birthGroupLastBatchMillis = 0f;
            sentPackets.Clear();
        }

        private void AddBatchMember(uint id, uint captureMillis)
        {
            NetworkProjectile state = new NetworkProjectile
            {
                id = id,
                projectile = new Projectile(),
                birthBatchPending = true
            };
            hostProjectiles[id] = state;
            if (!birthBatchPlan.TryAdd(id, captureMillis, true))
                throw new InvalidOperationException("TryAdd rejected id=" + id);
            byte[] record = new byte[ProjectileRecordSize];
            ProjectileWire.WriteUInt32(record, 0, id);
            BirthBatchMember member = new BirthBatchMember
            {
                id = id,
                ordinal = birthBatchMembers.Count,
                captureFrame = 1,
                captureMillis = captureMillis,
                record = record
            };
            birthBatchMembers.Add(member);
        }

        private static int checks;
        private static int failures;

        private delegate bool CaseBody();

        private static void Case(string name, CaseBody body)
        {
            checks++;
            bool passed;
            try { passed = body(); }
            catch (Exception error)
            {
                Console.WriteLine("CASE_ERROR " + name + " " + error);
                passed = false;
            }
            if (!passed) failures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
        }

        public static int Main(string[] args)
        {
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();

            // 正例 1：N=4 条入批，flush 前从 hostProjectiles 移除 1 条，封口 totalMembers 必须 == 3 (N-1)，
            // 且接收端同帧 CommitSameFrame、MissingMembers == 0。
            Case("F1-filtered-seal-total", delegate
            {
                host.ResetHarness();
                host.AddBatchMember(101u, 1000u);
                host.AddBatchMember(102u, 1000u);
                host.AddBatchMember(103u, 1000u);
                host.AddBatchMember(104u, 1000u);
                if (host.birthBatchPlan.Count != 4 || host.birthBatchMembers.Count != 4) return false;

                // flush 前移除 1 条（模拟同帧死亡）
                host.hostProjectiles.Remove(103u);

                if (!host.FlushBirthGroupBatch(false)) return false;
                if (host.sentPackets.Count != 2) return false;

                byte[] dataPacket = host.sentPackets[0];
                byte[] sealPacket = host.sentPackets[1];
                if (dataPacket[4] != MsgProjectileSnapshot || dataPacket[6] != 3) return false;
                if (dataPacket.Length != ProjectileHeaderSize + 3 * ProjectileRecordSize) return false;

                uint sealKey;
                int sealTotal;
                if (!BirthGroupPolicy.TryDecodeSeal(sealPacket, ProtocolRevision, out sealKey, out sealTotal)) return false;
                if (sealKey != 1000u || sealTotal != 3) return false;
                if (host.birthGroupMembersSent != 3 || host.birthGroupSealsSent != 1) return false;

                // 接收端同帧提交且无虚假 MissingMembers
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(sealKey, sealTotal, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (int i = 0; i < dataPacket[6]; i++)
                {
                    uint id = BirthGroupPolicy.ReadU32(dataPacket, ProjectileHeaderSize + i * ProjectileRecordSize);
                    if (ledger.NoteMember(sealKey, id, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                    ledger.NotePrepared(sealKey, id, 0f);
                }
                if (ledger.DecideGroup(sealKey, 0.016f) != BirthGroupLedger.GroupDecision.CommitSameFrame) return false;
                for (int i = 0; i < dataPacket[6]; i++)
                {
                    uint id = BirthGroupPolicy.ReadU32(dataPacket, ProjectileHeaderSize + i * ProjectileRecordSize);
                    ledger.NoteCommitted(sealKey, id, 0.016f);
                }
                ledger.NoteGroupFinished(sealKey);
                if (ledger.CommittedGroups != 1 || ledger.CommittedMembers != 3 || ledger.MissingMembers != 0) return false;
                return true;
            });

            // 正例 2：条目仍在 hostProjectiles 中但 live.projectile == null，同样过滤并封口为 N-1。
            Case("F2-null-projectile-filtered", delegate
            {
                host.ResetHarness();
                host.AddBatchMember(201u, 2000u);
                host.AddBatchMember(202u, 2000u);
                host.AddBatchMember(203u, 2000u);
                host.hostProjectiles[202u].projectile = null;

                if (!host.FlushBirthGroupBatch(false)) return false;
                if (host.sentPackets.Count != 2) return false;
                if (host.sentPackets[0][6] != 2) return false;

                uint sealKey;
                int sealTotal;
                if (!BirthGroupPolicy.TryDecodeSeal(host.sentPackets[1], ProtocolRevision, out sealKey, out sealTotal)) return false;
                return sealKey == 2000u && sealTotal == 2;
            });

            // 正例 3：未过滤的完整组行为不变，totalMembers == N，同帧提交。
            Case("F3-unfiltered-intact", delegate
            {
                host.ResetHarness();
                host.AddBatchMember(301u, 3000u);
                host.AddBatchMember(302u, 3000u);
                host.AddBatchMember(303u, 3000u);

                if (!host.FlushBirthGroupBatch(false)) return false;
                if (host.sentPackets.Count != 2) return false;
                if (host.sentPackets[0][6] != 3) return false;

                uint sealKey;
                int sealTotal;
                if (!BirthGroupPolicy.TryDecodeSeal(host.sentPackets[1], ProtocolRevision, out sealKey, out sealTotal)) return false;
                return sealKey == 3000u && sealTotal == 3 && host.birthGroupMembersSent == 3;
            });

            // 正例 4：全部成员在 flush 前死亡（total == 0），跳过发包、不发 totalMembers=0 封口包，且重置批状态。
            Case("F4-all-filtered-no-seal", delegate
            {
                host.ResetHarness();
                host.AddBatchMember(401u, 4000u);
                host.AddBatchMember(402u, 4000u);
                host.hostProjectiles.Remove(401u);
                host.hostProjectiles.Remove(402u);

                if (host.FlushBirthGroupBatch(false)) return false;
                if (host.sentPackets.Count != 0) return false;
                if (host.birthGroupSealsSent != 0 || host.birthGroupBatchesSent != 0) return false;
                if (!host.birthBatchPlan.IsEmpty || host.birthBatchMembers.Count != 0) return false;
                return true;
            });

            // 负控：如果封口包仍按过滤前 N=4 写出而实际只收到 3 条，接收端会被拖到 0.25s 超时并记 MissingMembers=1。
            Case("F5-negative-control-unfiltered-seal", delegate
            {
                BirthGroupLedger ledger = new BirthGroupLedger();
                if (ledger.NoteSeal(5000u, 4, 0f) != BirthGroupLedger.SealAction.Accepted) return false;
                for (uint id = 501u; id <= 503u; id++)
                {
                    if (ledger.NoteMember(5000u, id, 0f) != BirthGroupLedger.MemberAction.Claim) return false;
                    ledger.NotePrepared(5000u, id, 0f);
                }
                if (ledger.DecideGroup(5000u, 0.10f) != BirthGroupLedger.GroupDecision.WaitMissing) return false;
                if (ledger.DecideGroup(5000u, 0.20f) != BirthGroupLedger.GroupDecision.WaitMissing) return false;
                if (ledger.DecideGroup(5000u, 0.26f) != BirthGroupLedger.GroupDecision.CommitPartial) return false;
                for (uint id = 501u; id <= 503u; id++) ledger.NoteCommitted(5000u, id, 0.26f);
                ledger.NoteGroupFinished(5000u);
                return ledger.MissingMembers == 1;
            });

#if PROJECTILE_REUSE
            Case("F6-deferred-chunks-and-seals-own-their-bytes-in-assembly-order", delegate
            {
                host.ResetHarness();
                host.gunSoulReset = new ResetPlan();
                for (uint id = 1; id <= 45; id++) host.AddBatchMember(id, 7000u);
                if (!host.FlushBirthGroupBatch(false)) return false;
                for (uint id = 101; id <= 145; id++) host.AddBatchMember(id, 7100u);
                if (!host.FlushBirthGroupBatch(false) || host.sentPackets.Count != 8) return false;
                for (int group = 0; group < 2; group++)
                {
                    uint id = (uint)(1 + group * 100), key = (uint)(7000 + group * 100);
                    for (int chunk = 0; chunk < 3; chunk++)
                    {
                        byte[] packet = host.sentPackets[group * 4 + chunk];
                        int count = chunk == 2 ? 1 : 22;
                        if (packet.Length != 16 + count * 52 || packet[6] != count
                            || BitConverter.ToUInt32(packet, 8) != 1 + group * 3 + chunk
                            || BitConverter.ToUInt32(packet, 12) != key) return false;
                        for (int row = 0; row < count; row++)
                            if (BitConverter.ToUInt32(packet, 16 + row * 52) != id++) return false;
                    }
                    uint sealKey;
                    int sealTotal;
                    if (!BirthGroupPolicy.TryDecodeSeal(host.sentPackets[group * 4 + 3], ProtocolRevision,
                        out sealKey, out sealTotal) || sealKey != key || sealTotal != 45) return false;
                }
                return true;
            });
#endif

            Console.WriteLine("BIRTH-GROUP-FLUSH-SEAL checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
