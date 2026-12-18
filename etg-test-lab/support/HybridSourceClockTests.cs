using System;
using System.Collections.Generic;

// 0x30 handler / relay batch 夹具的最小 Vector/Time 声明（global namespace：
// 生成 Product.cs 不引用 Unity 程序集，抽取成员按非限定名解析到这些类型）。
public struct Vector2
{
    public float x, y;
    public Vector2(float x, float y) { this.x = x; this.y = y; }
    public float sqrMagnitude { get { return x * x + y * y; } }
}
public struct Vector3
{
    public float x, y, z;
    public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
}
public static class Time { public static float unscaledTime; }

// #246 离线 smoke：F1/F2（0x77 24B 头 roundtrip/版本拒绝）+ F3（会话/楼层/绑定门）
// + F5（中继批 BuildPlayerShotProductionBatch 头/记录字节保真）
// + F7（0x30 16B handler 版本/长度门 134/135）。
// Unity-free；正例走产品抽取成员，fixture 只提供状态机/owner 链最小声明，不复制产品逻辑。
// F4（收端同 seq/旧 seq 去重）是 HandlePlayerShots 内联规则，需完整收端夹具 → UNCOVERED；
// F6b/F8-F17（拆包/时钟语义）同样 UNCOVERED，不冒充 PASS。
// fixture：产品 BuildPlayerShotHeader/IsCompletePlayerShotPacket/HandleProjectileSnapshot/
// BuildPlayerShotProductionBatch 抽取成员，其余为编译所需最小声明。
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 4;
        private const uint Magic = 0x47544d50;
        // 产品 PlayerShotOwnerLease 引用这两个类型；smoke 只判断头字段，给最小声明。
        private sealed class Peer { }
        private struct PeerHandle { }
        private const byte MsgPlayerShots = 0x77, MsgPlayerShotEnds = 0x78;
        private const byte ProtocolRevision = /* REVISION */135;

        // ---- 0x30 handler smoke 夹具（F7）：产品 HandleProjectileSnapshot 的编译所需最小面 ----
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles =
            new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly Dictionary<uint, bool> lateCreateProjectileIds = new Dictionary<uint, bool>();
        private long projectileSnapshotShapeRejected, projectileSnapshotsReceived, projectileLateCreateAttempted, projectileTombstoneSkips;
        private long sourceClockNetGaps, sourceClockSourceStalls, sourceClockAnomalies, sourceClockRelocations;
        private SourceOffsetEstimator projectileSourceOffset;
        private sealed class Projectile { }
        private enum CoreDamageTypes { None }
        private sealed class NetworkProjectile
        {
            public uint id, sequence, sourceMillis;
            public ushort owner, template, spriteId;
            public byte kind, flags, module, variant;
            public Vector3 position;
            public Vector2 velocity, scale;
            public float damage, angle, lastPacket, receivedAt;
            public CoreDamageTypes damageTypes;
            public Projectile projectile;
            public SourceSampleClock clock;
            public bool relocateFrame;
            public ProjectileMotionHistory motion;
            // #248 F18 hunk：产品 handler/网络状态新增字段的最小声明（不复制产品逻辑）。
            public uint birthGroupKey;
            public bool birthBatchPending;
        }
        private void ProfileEntityRecords(int count) { }
        // #248 F18 hunk：抽取的 handler 只调用这两个新成员；本测不提取产品实现（native 环由 M3/native 覆盖）。
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunkIndex) { }
        private void PruneLateCreateProjectiles() { }
        private float SampleArrivalTime() { return /* ARRIVAL */10f; }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private static bool IsProjectileSampleNewer(uint incoming, uint previous)
        { return unchecked((int)(incoming - previous)) > 0; }

        // ---- F5 relay 批夹具：产品 BuildPlayerShotProductionBatch 的 relay 分支（local=null）----
        private sealed class PlayerShot { }
        private sealed class PlayerShotProductionEntry
        {
            public byte[] record;
            public uint id, sampleMillis, relaySequence, endSequence, endSampleMillis;
            public PlayerShot local;
            public PlayerShotOwnerLease owner;
        }
        private readonly List<uint> playerShotEndScratch = new List<uint>();
        private readonly List<PlayerShot> playerShotLocalScratch = new List<PlayerShot>();
        private byte[] BuildPlayerShotEndsPacket(List<uint> ends, PlayerShotOwnerLease expected, byte[] packet) { return null; }
        private byte[] BuildPlayerShotPacket(List<PlayerShot> shots, int start, int count, uint sourceMillis, bool acceptsShell, byte[] packet) { return null; }

        // 产品 BuildPlayerShotHeader 只调用本引导填写 localPlayerShotOwner（真实实现依赖 Peer/会话链）。
        private bool PrepareLocalPlayerShotOwner()
        {
            if (localPlayerShotOwner == null)
                localPlayerShotOwner = new PlayerShotOwnerLease { slot = 1, floor = 2, binding = 0xAABBCCDDu };
            return true;
        }

        // 产品抽取成员是实例成员；fixture 用单实例 Host 驱动（Main 必须 static）。
        private static readonly EtgMultiplayerPlugin Host = new EtgMultiplayerPlugin();
        private static int checks, failures;
        private static void Case(string name, Func<bool> body)
        {
            checks++;
            bool passed;
            try { passed = body(); }
            catch (Exception error) { Console.WriteLine("CASE_ERROR " + name + " " + error); passed = false; }
            if (!passed) failures++;
            Console.WriteLine((passed ? "PASS " : "FAIL ") + name);
        }

        private static bool SameHeader(byte[] packet, byte type, byte slot, byte count, uint sequence,
            int floor, uint binding, uint sourceMillis)
        {
            return packet != null && packet.Length == PlayerShotHeaderSize + count * PlayerShotRecordSize
                && BitConverter.ToUInt32(packet, 0) == Magic && packet[4] == type && packet[5] == slot
                && packet[6] == count && packet[7] == ProtocolRevision
                && BitConverter.ToUInt32(packet, 8) == sequence
                && BitConverter.ToInt32(packet, 12) == floor
                && BitConverter.ToUInt32(packet, 16) == binding
                && BitConverter.ToUInt32(packet, PlayerShotSourceOffset) == sourceMillis;
        }

        // #248 F18 hunk 夹具：封口/成员包构造与账本复位；正例仍走产品抽取的 HandleProjectileSnapshot。
        private static void ResetBirthGroupHarness()
        {
            Host.birthGroupLedger.Reset();
            Host.remoteProjectiles.Clear();
            Host.pendingProjectiles.Clear();
            Host.removedProjectileIds.Clear();
            Host.projectileSnapshotShapeRejected = 0;
            Host.projectileSnapshotsReceived = 0;
            Host.birthGroupSealsReceived = 0;
            Host.birthGroupSealLateIgnored = 0;
            Host.projectileSourceOffset.Reset();
        }

        private static byte[] BuildSealPacket(uint key, int total)
        {
            byte[] packet = new byte[ProjectileHeaderSize];
            Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
            packet[4] = 0x30;
            packet[5] = ProtocolRevision;
            packet[6] = 0;
            packet[7] = 0;
            Array.Copy(BitConverter.GetBytes((uint)total), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(key), 0, packet, ProjectileSourceOffset, 4);
            return packet;
        }

        private static byte[] BuildMemberPacket(uint id, uint sourceMillis, uint sequence)
        {
            byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize];
            Array.Copy(BitConverter.GetBytes(0x4D475445u), 0, packet, 0, 4);
            packet[4] = 0x30;
            packet[5] = ProtocolRevision;
            packet[6] = 1;
            packet[7] = 0;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(sourceMillis), 0, packet, ProjectileSourceOffset, 4);
            int offset = ProjectileHeaderSize;
            Array.Copy(BitConverter.GetBytes(id), 0, packet, offset, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, offset + 12, 4);
            Array.Copy(BitConverter.GetBytes(2f), 0, packet, offset + 16, 4);
            Array.Copy(BitConverter.GetBytes(0.5f), 0, packet, offset + 20, 4);
            Array.Copy(BitConverter.GetBytes(0f), 0, packet, offset + 28, 4);
            Array.Copy(BitConverter.GetBytes(0f), 0, packet, offset + 40, 4);
            Array.Copy(BitConverter.GetBytes(1f), 0, packet, offset + 44, 4);
            return packet;
        }

        public static int Main(string[] args)
        {
            Case("F1", delegate
            {
                byte[] packet = Host.BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 123456u);
                return SameHeader(packet, MsgPlayerShots, 1, 1, 1u, 2, 0xAABBCCDDu, 123456u)
                    && IsCompletePlayerShotPacket(packet, false);
            });
            Case("F2", delegate
            {
                byte[] packet = Host.BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 123456u);
                packet[7] = 134;
                bool rejectLow = !IsCompletePlayerShotPacket(packet, false);
                packet[7] = 136;
                bool rejectHigh = !IsCompletePlayerShotPacket(packet, false);
                packet[7] = ProtocolRevision;
                byte[] shortPacket = new byte[PlayerShotHeaderSize + PlayerShotRecordSize - 1];
                Array.Copy(packet, shortPacket, shortPacket.Length);
                return rejectLow && rejectHigh && !IsCompletePlayerShotPacket(shortPacket, false)
                    && IsCompletePlayerShotPacket(packet, false);
            });
            Case("F3", delegate
            {
                byte[] packet = Host.BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 1u);
                byte[] sequenceZero = (byte[])packet.Clone();
                sequenceZero[8] = sequenceZero[9] = sequenceZero[10] = sequenceZero[11] = 0;
                byte[] floorNegative = (byte[])packet.Clone();
                BitConverter.GetBytes(-1).CopyTo(floorNegative, 12);
                byte[] bindingZero = (byte[])packet.Clone();
                BitConverter.GetBytes(0u).CopyTo(bindingZero, 16);
                byte[] slotOutOfRange = (byte[])packet.Clone();
                slotOutOfRange[5] = (byte)(MaxPeers + 1);
                bool reject = !IsCompletePlayerShotPacket(sequenceZero, false)
                    && !IsCompletePlayerShotPacket(floorNegative, false)
                    && !IsCompletePlayerShotPacket(bindingZero, false)
                    && !IsCompletePlayerShotPacket(slotOutOfRange, false);
                // F3 的 host 归属路径（TryPlayerShotOwner/PlayerShotOwnerContextCurrent）依赖 Peer 会话链，本 smoke 不覆盖。
                return reject;
            });
            // F4 收端同 seq/旧 seq 去重在 HandlePlayerShots 内联（需 Peer/owner/lease/casing 全状态机），
            // 且产品没有独立可抽取的 freshness helper → 本 smoke 不覆盖，result.uncovered 明确列 F4。
            Case("F5", delegate
            {
                byte[] source = Host.BuildPlayerShotHeader(MsgPlayerShots, 1, PlayerShotRecordSize, 777u);
                for (int i = 0; i < PlayerShotRecordSize; i++) source[PlayerShotHeaderSize + i] = (byte)(i * 7 + 1);
                PlayerShotProductionEntry entry = new PlayerShotProductionEntry
                {
                    relaySequence = BitConverter.ToUInt32(source, 8),
                    sampleMillis = BitConverter.ToUInt32(source, PlayerShotSourceOffset),
                    record = new byte[PlayerShotRecordSize],
                    id = 9u,
                    local = null,
                    owner = Host.localPlayerShotOwner
                };
                Array.Copy(source, PlayerShotHeaderSize, entry.record, 0, PlayerShotRecordSize);
                List<PlayerShotProductionEntry> entries = new List<PlayerShotProductionEntry> { entry };
                byte[] relayed = Host.BuildPlayerShotProductionBatch(entries, false, true, new byte[source.Length]);
                if (relayed == null || relayed.Length != PlayerShotHeaderSize + PlayerShotRecordSize) return false;
                bool mustEqual = relayed[4] == MsgPlayerShots && relayed[6] == 1
                    && BitConverter.ToUInt32(relayed, 0) == BitConverter.ToUInt32(source, 0)
                    && relayed[7] == source[7]
                    && BitConverter.ToUInt32(relayed, 8) == BitConverter.ToUInt32(source, 8)
                    && BitConverter.ToInt32(relayed, 12) == BitConverter.ToInt32(source, 12)
                    && BitConverter.ToUInt32(relayed, 16) == BitConverter.ToUInt32(source, 16)
                    && BitConverter.ToUInt32(relayed, PlayerShotSourceOffset) == 777u;
                for (int i = 0; i < PlayerShotRecordSize; i++)
                    if (relayed[PlayerShotHeaderSize + i] != source[PlayerShotHeaderSize + i]) mustEqual = false;
                // 重复 flush 不重打：同一 entry 再构一次，头时间字段/记录仍逐字节一致。
                byte[] again = Host.BuildPlayerShotProductionBatch(entries, false, true, new byte[source.Length]);
                bool stable = again != null && again.Length == relayed.Length;
                if (stable) for (int i = 0; i < relayed.Length; i++) if (again[i] != relayed[i]) stable = false;
                return mustEqual && stable;
            });
            Case("F7", delegate
            {
                // #248 F18 语义更新：count=0 现走封口分支（不进记录循环/Profile/Observe/Classify，
                // 不计 projectileSnapshotsReceived）；精确门仍拒 134/版本+1/[7]!=0/count>23/旧 12B。
                // 基线 #226 版本债：high[5]=136 等于当前 Revision 时会被接受 ⇒ #247 137 同步前 F7 保持红
                //（夹具债不计数、不顺手修 #246 fixture；rebase 后复跑定论）。
                ResetBirthGroupHarness();
                Time.unscaledTime = 10f;
                byte[] valid = BuildSealPacket(1000u, 1);
                long received = Host.projectileSnapshotsReceived;
                long rejected = Host.projectileSnapshotShapeRejected;
                long seals = Host.birthGroupSealsReceived;
                int offsetSamples = Host.projectileSourceOffset.Samples;
                Host.HandleProjectileSnapshot(valid);
                bool acceptedSeal = Host.birthGroupSealsReceived == seals + 1
                    && Host.projectileSnapshotsReceived == received
                    && Host.projectileSnapshotShapeRejected == rejected
                    && Host.projectileSourceOffset.Samples == offsetSamples;
                byte[] low = BuildSealPacket(1000u, 1); low[5] = 134;
                byte[] high = BuildSealPacket(1000u, 1); high[5] = 136;
                byte[] reserved = BuildSealPacket(1000u, 1); reserved[7] = 1;
                byte[] tooMany = new byte[ProjectileHeaderSize + 25 * ProjectileRecordSize];
                Array.Copy(valid, tooMany, ProjectileHeaderSize); tooMany[6] = 25;
                byte[] oldLayout = new byte[12];
                int before = 0;
                foreach (byte[] bad in new[] { low, high, reserved, tooMany, oldLayout }) { Host.HandleProjectileSnapshot(bad); before++; }
                return acceptedSeal && Host.projectileSnapshotShapeRejected == rejected + before
                    && Host.projectileSnapshotsReceived == received;
            });
            Case("B22", delegate
            {
                // 接线级：count=0 包只走封口分支（不进记录循环/Profile/Observe/Classify/不产生 pending）。
                ResetBirthGroupHarness();
                Time.unscaledTime = 12f;
                long received = Host.projectileSnapshotsReceived;
                long rejected = Host.projectileSnapshotShapeRejected;
                int offsetSamples = Host.projectileSourceOffset.Samples;
                long seals = Host.birthGroupSealsReceived;
                Host.HandleProjectileSnapshot(BuildSealPacket(5000u, 2));
                return Host.birthGroupSealsReceived == seals + 1
                    && Host.projectileSnapshotsReceived == received
                    && Host.projectileSnapshotShapeRejected == rejected
                    && Host.projectileSourceOffset.Samples == offsetSamples
                    && Host.birthGroupLedger.OpenGroupCount == 1
                    && Host.remoteProjectiles.Count == 0
                    && Host.pendingProjectiles.Count == 0;
            });
            Case("B23", delegate
            {
                // 接线级：首见 id 命中已知组 ⇒ 账本认领（不立即普通创建）；已见 id 更新不重复入 pending。
                ResetBirthGroupHarness();
                Time.unscaledTime = 13f;
                Host.HandleProjectileSnapshot(BuildSealPacket(6000u, 1));
                Host.HandleProjectileSnapshot(BuildMemberPacket(1u, 6000u, 1u));
                bool claimed = Host.pendingProjectiles.ContainsKey(1u)
                    && !Host.remoteProjectiles.ContainsKey(1u)
                    && Host.birthGroupLedger.GroupReceivedCount(6000u) == 1;
                Host.HandleProjectileSnapshot(BuildMemberPacket(1u, 6000u, 2u));
                bool updated = Host.pendingProjectiles.Count == 1
                    && Host.birthGroupLedger.GroupReceivedCount(6000u) == 1;
                return claimed && updated;
            });
            Case("B24", delegate
            {
                // 接线级：无封口且未支持 ⇒ 立即普通创建（零等待）；sealSupported 后候选组到期 CommitUnsealed。
                ResetBirthGroupHarness();
                Time.unscaledTime = 14f;
                Host.HandleProjectileSnapshot(BuildMemberPacket(2u, 7000u, 1u));
                bool passthrough = Host.pendingProjectiles.ContainsKey(2u)
                    && Host.birthGroupLedger.OpenGroupCount == 0;
                Host.HandleProjectileSnapshot(BuildSealPacket(8000u, 1));
                Host.HandleProjectileSnapshot(BuildMemberPacket(3u, 9000u, 2u));
                bool candidate = Host.birthGroupLedger.GroupReceivedCount(9000u) == 1
                    && Host.birthGroupLedger.CandidateGroupsOpened == 1;
                bool unsealed = Host.birthGroupLedger.DecideGroup(9000u, 14.30f)
                    == BirthGroupLedger.GroupDecision.CommitUnsealed;
                return passthrough && candidate && unsealed;
            });
            Case("B25", delegate
            {
                // 接线级：重复封口忽略、旧键封口拒绝、封口先到/成员后到可认领。
                ResetBirthGroupHarness();
                Time.unscaledTime = 15f;
                Host.HandleProjectileSnapshot(BuildSealPacket(10000u, 1));
                Host.HandleProjectileSnapshot(BuildSealPacket(10000u, 1));
                bool duplicate = Host.birthGroupLedger.DuplicateSeals == 1;
                Host.HandleProjectileSnapshot(BuildSealPacket(9999u, 1));
                bool stale = Host.birthGroupLedger.SealsRejected == 1;
                Host.HandleProjectileSnapshot(BuildMemberPacket(5u, 10000u, 3u));
                int received; int prepared; int total; bool hasSeal;
                Host.birthGroupLedger.TryDescribeGroup(10000u, out received, out prepared, out total, out hasSeal);
                return duplicate && stale && Host.pendingProjectiles.ContainsKey(5u)
                    && received == 1 && total == 1 && hasSeal;
            });
            Case("F8", delegate
            {
                // 内层预算边界（#246 native 回归修复）：0x30 16B 头后 count=23 ⇒ 16+23*48=1120 ≤ MaxInnerPayload(1164)，
                // count=24 ⇒ 1168 超 datagram 预算，收端形状门必须拒绝（发送端只发 ≤23 记录/包）。
                Time.unscaledTime = 10f;
                byte[] p23 = new byte[ProjectileHeaderSize + 23 * ProjectileRecordSize];
                BitConverter.GetBytes(0x4D475445u).CopyTo(p23, 0);
                p23[4] = 0x30; p23[5] = ProtocolRevision; p23[6] = 23; p23[7] = 0;
                BitConverter.GetBytes(2u).CopyTo(p23, 8);
                BitConverter.GetBytes(2000u).CopyTo(p23, ProjectileSourceOffset);
                long received = Host.projectileSnapshotsReceived;
                long rejected = Host.projectileSnapshotShapeRejected;
                Host.HandleProjectileSnapshot(p23);
                bool accepted23 = Host.projectileSnapshotsReceived == received + 1
                    && Host.projectileSnapshotShapeRejected == rejected;
                byte[] p24 = new byte[ProjectileHeaderSize + 24 * ProjectileRecordSize];
                Array.Copy(p23, p24, ProjectileHeaderSize); p24[6] = 24;
                Host.HandleProjectileSnapshot(p24);
                bool rejected24 = Host.projectileSnapshotShapeRejected == rejected + 1
                    && Host.projectileSnapshotsReceived == received + 1;
                return accepted23 && rejected24
                    && ProjectileHeaderSize + 23 * ProjectileRecordSize == 1120
                    && 1120 <= 1164;
            });
            Console.WriteLine("HYBRID-SOURCE-CLOCK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
