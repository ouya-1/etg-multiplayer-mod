using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    // #248 出生组策略（Unity-free / C#5，产品与离线 fixture 共用）。
    // 纯逻辑：发送端帧批分组/分包/封口字节；接收端组账本（封口校验、成员认领、有界 deadline、
    // 组容量/提交窗口、计数分账）。Projectiles.cs 只做"解码 -> 账本 -> 创建/隐藏/提交"接线。
    internal static class BirthGroupPolicy
    {
        internal const byte MessageTypeProjectile = 0x30;
        internal const uint SealMagic = 0x4D475445u;
        internal const int SealPacketSize = 16;
        internal const int RecordsPerPacket = 22;
        internal const int ProjectileRecordSize = 52;
        internal const int MaxGroupMembers = 512;
        internal const int MaxGroups = 16;
        internal const int CommitWindowPerFrame = 128;
        internal const float SealDeadline = 0.25f;
        internal const float PreparationDeadline = 0.50f;

        // Admit the entire ready set before enabling anything. One large group
        // can own an empty frame, never share its exception with another group.
        internal static bool CanCommitWholeGroup(int used, int ready)
        {
            if (used < 0 || used > MaxGroupMembers || ready < 0 || ready > MaxGroupMembers) return false;
            return ready == 0 || used == 0 || ready <= CommitWindowPerFrame - used;
        }
        internal const string OffEnvironmentVariable = "ETGM_BIRTH_GROUP_OFF";

        // OFF 开关只认逐字 "1"（与现有 env 开关语义一致）。纯函数便于离线断言。
        internal static bool IsOff(string rawValue)
        {
            return rawValue == "1";
        }

        // wrap-safe：a 是否严格新于 b（与 #246 IsProjectileSampleNewer 同口径）。
        internal static bool IsNewer(uint incoming, uint previous)
        {
            return unchecked((int)(incoming - previous)) > 0;
        }

        internal static void WriteU32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)value;
            dst[offset + 1] = (byte)(value >> 8);
            dst[offset + 2] = (byte)(value >> 16);
            dst[offset + 3] = (byte)(value >> 24);
        }

        internal static uint ReadU32(byte[] src, int offset)
        {
            return (uint)(src[offset] | (src[offset + 1] << 8) | (src[offset + 2] << 16) | (src[offset + 3] << 24));
        }

        // 封口包=16B 普通 0x30 布局：[0..3]=magic、[4]=0x30、[5]=ProtocolRevision、[6]=0、
        // [7]=0（仅成员包置位）、[8..11]=totalMembers、[12..15]=组键（批源时刻）。
        // 旧端精确形状门（Projectiles.cs:1222-1227）通过后按 count=0 走空记录循环：无状态变更，
        // [12..15] 是合法 sourceMillis ⇒ 旧端 offset 只受合法样本影响（量化见 B18）。
        internal static int WriteSealPacket(byte[] packet, byte protocolRevision, uint groupKey, int totalMembers)
        {
            if (packet == null || packet.Length < SealPacketSize) return 0;
            if (groupKey == 0u || totalMembers < 1 || totalMembers > MaxGroupMembers) return 0;
            WriteU32(packet, 0, SealMagic);
            packet[4] = MessageTypeProjectile;
            packet[5] = protocolRevision;
            packet[6] = 0;
            packet[7] = 0;
            WriteU32(packet, 8, (uint)totalMembers);
            WriteU32(packet, 12, groupKey);
            return SealPacketSize;
        }

        // 接收端封口解码/复核。handler 精确门已挡住长度/版本/[7]，这里仍逐项复核（决策纯函数，
        // 便于离线断言；失败只计数丢弃，不抛异常）。
        internal static bool TryDecodeSeal(byte[] packet, byte protocolRevision, out uint groupKey, out int totalMembers)
        {
            groupKey = 0u;
            totalMembers = 0;
            if (packet == null || packet.Length != SealPacketSize) return false;
            if (ReadU32(packet, 0) != SealMagic) return false;
            if (packet[4] != MessageTypeProjectile) return false;
            if (packet[5] != protocolRevision) return false;
            if (packet[6] != 0 || packet[7] != 0) return false;
            uint total = ReadU32(packet, 8);
            if (total < 1u || total > (uint)MaxGroupMembers) return false;
            groupKey = ReadU32(packet, 12);
            if (groupKey == 0u) return false;
            totalMembers = (int)total;
            return true;
        }
    }

    // 发送端一帧出生批的纯逻辑计划。Projectiles.cs 每帧收集"hook 同步捕获"的成员快照后交给本类：
    // 组键=首成员 captureMillis（单调唯一），成员按捕获序、22 记录/包分块，批尾封口 total=成员数。
    internal sealed class BirthBatchPlan
    {
        private int count;
        private uint batchKey;
        private uint lastBatchKey;
        // CaptureBirthGroupMember appends to birthBatchMembers in capture order; never
        // enumerate this set for sending. Mono's HashSet has no capacity constructor.
        private readonly HashSet<uint> memberIds = new HashSet<uint>();

        internal BirthBatchPlan()
        {
            for (uint i = 0; i < BirthGroupPolicy.MaxGroupMembers; i++) memberIds.Add(i);
            memberIds.Clear();
        }

        internal int Count { get { return count; } }
        internal uint BatchKey { get { return batchKey; } }
        internal uint LastBatchKey { get { return lastBatchKey; } }
        internal bool IsEmpty { get { return count == 0; } }
        internal bool IsFull { get { return count >= BirthGroupPolicy.MaxGroupMembers; } }
        internal int SkippedNotFrameCertain { get; private set; }
        internal int DuplicateMembers { get; private set; }

        // 会话复位/回退通道：清成员与单调键基线（整会话从头开始）。
        internal void Reset()
        {
            count = 0;
            batchKey = 0u;
            lastBatchKey = 0u;
            memberIds.Clear();
            SkippedNotFrameCertain = 0;
            DuplicateMembers = 0;
        }

        // 一次 flush 后清成员；保留 lastBatchKey 让跨帧组键继续单调唯一。
        internal void ResetBatch()
        {
            count = 0;
            batchKey = 0u;
            memberIds.Clear();
        }

        // frameCertain=false（50ms 扫描补捕获，帧不可证）不入组：调用方走旧逐弹路径。
        internal bool TryAdd(uint id, uint captureMillis, bool frameCertain)
        {
            if (!frameCertain) { SkippedNotFrameCertain++; return false; }
            if (count >= BirthGroupPolicy.MaxGroupMembers) return false;
            if (!memberIds.Add(id)) { DuplicateMembers++; return false; }
            if (count == 0)
            {
                uint key = captureMillis;
                if (lastBatchKey != 0u && !BirthGroupPolicy.IsNewer(key, lastBatchKey)) key = unchecked(lastBatchKey + 1u);
                if (key == 0u) key = 1u; // 0 始终表示未入组，包括时钟和单调键回绕。
                batchKey = key;
                lastBatchKey = key;
            }
            count++;
            return true;
        }

        internal int ChunkCount
        {
            get { return count == 0 ? 0 : (count + BirthGroupPolicy.RecordsPerPacket - 1) / BirthGroupPolicy.RecordsPerPacket; }
        }

        internal int ChunkSize(int index)
        {
            int chunks = ChunkCount;
            if (index < 0 || index >= chunks) return 0;
            int start = index * BirthGroupPolicy.RecordsPerPacket;
            int remain = count - start;
            return remain > BirthGroupPolicy.RecordsPerPacket ? BirthGroupPolicy.RecordsPerPacket : remain;
        }

        internal int WriteSealPacket(byte[] packet, byte protocolRevision, int totalMembers)
        {
            if (count <= 0 || totalMembers > count) return 0;
            return BirthGroupPolicy.WriteSealPacket(packet, protocolRevision, batchKey, totalMembers);
        }
    }

    // 提交帧采样计划（纯决策，B19）：commit 必须按当前 displayTime/最新样本重新取样，
    // 不允许沿用 prepare 时的采样；时钟未 seed 时 Align 到本帧目标，已 seed 时走 Advance。
    internal static class BirthCommitSample
    {
        internal const byte ModeResampleLatest = 1;
        internal const byte ModeSeedAlign = 2;
        internal const byte ModeAdvance = 3;

        internal static byte Plan(bool clockSeeded, float displayTime, float newestSampleTime)
        {
            if (!clockSeeded) return ModeSeedAlign;
            if (displayTime > newestSampleTime) return ModeResampleLatest;
            return ModeAdvance;
        }

        internal static bool RequiresResample(byte mode)
        {
            // 三种模式都在提交帧重新取样（B19：不允许沿用 prepare 时采样）。
            return mode == ModeResampleLatest || mode == ModeSeedAlign || mode == ModeAdvance;
        }
    }

    // #248 有界 TRACE 行（产品环由 Projectiles.cs 持有；结构放在 Unity-free 文件里便于离线编译/
    // 驱动按字段名反射读取）。stage 见 BirthGroupTraceRow.Stage*。
    internal struct BirthGroupTraceRow
    {
        internal const byte StageCapture = 0;   // 发送端捕获快照
        internal const byte StageSend = 1;      // 发送端成员包/子批发送
        internal const byte StageReceive = 2;   // 接收端首见成员
        internal const byte StagePrepare = 3;   // 接收端 prepare 成功
        internal const byte StageCommit = 4;    // 接收端 commit（first-visible 帧）
        internal byte stage;
        internal int frame;
        internal uint id;
        internal uint groupKey;
        internal int ordinal;
        internal int total;
        internal int chunkIndex;
        internal float time;
    }

    // 接收端组账本：封口校验、成员认领/候选、组容量、提交窗口、deadline、有界降级与计数分账。
    // 只存 id/键/计数；GameObject/组件状态留在 Projectiles.cs。返回决策由调用方执行。
    internal sealed class BirthGroupLedger
    {
        internal enum MemberAction
        {
            Passthrough = 0, // 旧发端/首封口前/OFF：立即普通创建，零等待
            Claim = 1,       // 命中已知未完成组（封口先到或成员先到）：持有等封口/等齐
            Candidate = 2,   // 显式组片或已支持封口的新键：建候选组，等封口 ≤deadline
            Late = 3         // 已提交组的迟到成员/已释放：普通创建，不复活组
        }

        internal enum SealAction
        {
            Accepted = 0,
            RejectedTotal = 1,
            RejectedStale = 2,
            DuplicateIgnored = 3,
            LateIgnored = 4,
            RejectedInconsistent = 5
        }

        internal enum GroupDecision
        {
            Absent = 0,
            Passthrough = 1,
            CommitSameFrame = 2,
            ContinuePrepare = 3,
            WaitMissing = 4,
            WaitSeal = 5,
            CommitPartial = 6,
            CommitUnsealed = 7,
            OverflowEvict = 8,
            WaitOlder = 9
        }

        private enum MemberStage : byte { Pending, Prepared, Failed, Released, Committed }

        private sealed class Group
        {
            internal readonly Dictionary<uint, MemberStage> MemberStages = new Dictionary<uint, MemberStage>();
            internal uint Key;
            internal int Total;
            internal bool HasSeal;
            internal bool Done;
            internal bool Frozen;
            internal float OpenedAt;
            internal float CollectedAt;
            internal bool Split;
            internal int Received;
            internal int Prepared;
            internal int Failed;
            internal int Released;
            internal int Committed;
            internal bool PartialCounted;
            internal bool UnsealedCounted;
            internal float LastCommitAt;
            internal readonly List<uint> MemberIds = new List<uint>();
        }

        private readonly Dictionary<uint, Group> groups = new Dictionary<uint, Group>();
        private readonly Dictionary<uint, uint> memberGroup = new Dictionary<uint, uint>();
        private readonly List<uint> openOrder = new List<uint>();
        private readonly List<uint> recentPassthroughKeys = new List<uint>();
        private readonly List<uint> recentFinishedKeys = new List<uint>();
        // Only pending IDs detach. Keep prepared groups in the ledger until
        // whole-group admission so terminal transitions and split accounting still work.
        private readonly List<uint> evictedOrder = new List<uint>();
        private readonly List<uint> evictedMemberIds = new List<uint>();
        private bool enabled = true;
        private bool sealSupported;
        private uint lastSealKey;
        private int heldInPending;
        private uint pendingEvictionKey;

        internal BirthGroupLedger() { }

        internal BirthGroupLedger(bool enabled) { this.enabled = enabled; }

        internal bool Enabled { get { return enabled; } }
        internal bool SealSupported { get { return sealSupported; } }
        internal uint LastSealKey { get { return lastSealKey; } }
        internal int HeldInPendingCount { get { return heldInPending; } }
        internal int OpenGroupCount { get { return openOrder.Count; } }

        // ---- 计数（产品 [diag]/native 证据用；与 missing 分账，禁止合并）----
        internal int SealsAccepted { get; private set; }
        internal int SealsRejected { get; private set; }
        internal int DuplicateSeals { get; private set; }
        internal int LateSeals { get; private set; }
        internal int GroupsOpened { get; private set; }
        internal int CandidateGroupsOpened { get; private set; }
        internal int PassthroughMembers { get; private set; }
        internal int UnmatchedSourceMembers { get; private set; }
        internal int LateGroupMembers { get; private set; }
        internal int CommittedGroups { get; private set; }
        internal int CommittedMembers { get; private set; }
        internal int MissingMembers { get; private set; }
        internal int UnsealedGroups { get; private set; }
        internal int UnpreparedAtDeadline { get; private set; }
        internal int PrepareFailed { get; private set; }
        internal int ReleasedAfterDeadline { get; private set; }
        internal int TemplateDeferred { get; private set; }
        internal int CommitTombstoned { get; private set; }
        internal int SplitMembers { get; private set; }
        internal int SplitFrames { get; private set; }
        internal int ReorderedHolds { get; private set; }
        internal int ReorderedGroups { get; private set; }
        internal int OverflowEvictedGroups { get; private set; }
        internal int OverflowEvictedMembers { get; private set; }
        internal int ReleaseDuplicates { get; private set; }
        internal int OffModeMembers { get; private set; }

        internal void SetEnabled(bool value)
        {
            enabled = value;
            if (!value) ClearGroups();
        }

        internal void Reset()
        {
            ClearGroups();
            enabled = true;
            sealSupported = false;
            lastSealKey = 0u;
            heldInPending = 0;
            pendingEvictionKey = 0u;
            recentPassthroughKeys.Clear();
            recentFinishedKeys.Clear();
            SealsAccepted = 0;
            SealsRejected = 0;
            DuplicateSeals = 0;
            LateSeals = 0;
            GroupsOpened = 0;
            CandidateGroupsOpened = 0;
            PassthroughMembers = 0;
            UnmatchedSourceMembers = 0;
            LateGroupMembers = 0;
            CommittedGroups = 0;
            CommittedMembers = 0;
            MissingMembers = 0;
            UnsealedGroups = 0;
            UnpreparedAtDeadline = 0;
            PrepareFailed = 0;
            ReleasedAfterDeadline = 0;
            TemplateDeferred = 0;
            CommitTombstoned = 0;
            SplitMembers = 0;
            SplitFrames = 0;
            ReorderedHolds = 0;
            ReorderedGroups = 0;
            OverflowEvictedGroups = 0;
            OverflowEvictedMembers = 0;
            ReleaseDuplicates = 0;
            OffModeMembers = 0;
        }

        private void ClearGroups()
        {
            groups.Clear();
            memberGroup.Clear();
            openOrder.Clear();
            evictedOrder.Clear();
            evictedMemberIds.Clear();
            heldInPending = 0;
            pendingEvictionKey = 0u;
        }

        private static void RememberKey(List<uint> keys, uint key)
        {
            for (int i = 0; i < keys.Count; i++) if (keys[i] == key) return;
            keys.Add(key);
            while (keys.Count > 16) keys.RemoveAt(0);
        }

        private static bool ContainsKey(List<uint> keys, uint key)
        {
            for (int i = 0; i < keys.Count; i++) if (keys[i] == key) return true;
            return false;
        }

        // Bound both backlogs even if a burst arrives before another tick.
        // If full, bypass the incoming group rather than lose a hidden ready set.
        private bool EnsureGroupCapacity(uint incomingKey)
        {
            if (openOrder.Count < BirthGroupPolicy.MaxGroups) return true;
            uint oldestKey = openOrder[0];
            Group oldest = groups[oldestKey];
            int pending = oldest.Received - oldest.Prepared - oldest.Failed - oldest.Released - oldest.Committed;
            if ((oldest.Prepared > 0 && evictedOrder.Count >= BirthGroupPolicy.MaxGroups)
                || evictedMemberIds.Count + pending > BirthGroupPolicy.MaxGroups * BirthGroupPolicy.MaxGroupMembers)
            {
                RememberKey(recentFinishedKeys, incomingKey);
                return false;
            }

            openOrder.RemoveAt(0);
            oldest.Frozen = true;
            for (int i = 0; i < oldest.MemberIds.Count; i++)
            {
                uint id = oldest.MemberIds[i];
                if (oldest.MemberStages[id] == MemberStage.Pending)
                {
                    oldest.MemberStages[id] = MemberStage.Released;
                    oldest.Released++;
                    evictedMemberIds.Add(id);
                    heldInPending--;
                }
                if (oldest.Prepared == 0) memberGroup.Remove(id);
            }
            if (oldest.Prepared > 0) evictedOrder.Add(oldestKey);
            else
            {
                groups.Remove(oldestKey);
                RememberKey(recentFinishedKeys, oldestKey);
            }
            OverflowEvictedGroups++;
            OverflowEvictedMembers += oldest.Received;
            pendingEvictionKey = oldestKey;
            return true;
        }

        internal void CopyEvictedGroupKeys(List<uint> destination)
        {
            destination.AddRange(evictedOrder);
        }

        internal uint TakeEvictedGroupKey()
        {
            uint key = pendingEvictionKey;
            pendingEvictionKey = 0u;
            return key;
        }

        // Detached pending IDs only. Never use the flat list for presentation.
        internal void CopyEvictedMemberIds(List<uint> destination)
        {
            for (int i = 0; i < evictedMemberIds.Count; i++) destination.Add(evictedMemberIds[i]);
        }

        internal void ClearEvictedMemberIds()
        {
            evictedMemberIds.Clear();
        }

        // Legacy pending-list operations; neither can dequeue a prepared group.
        internal void DropEvictedMemberIds(int count)
        {
            if (count <= 0) return;
            if (count >= evictedMemberIds.Count) { evictedMemberIds.Clear(); return; }
            evictedMemberIds.RemoveRange(0, count);
        }

        internal void ReplaceEvictedMemberIds(List<uint> source)
        {
            evictedMemberIds.Clear();
            evictedMemberIds.AddRange(source);
        }

        // 首见 id：返回调用方动作。key 是包 sourceMillis（=发送端组键）。
        internal MemberAction NoteMember(uint key, uint id, float now)
        {
            return NoteMember(key, id, now, false);
        }

        internal MemberAction NoteMember(uint key, uint id, float now, bool explicitBirth)
        {
            if (!enabled) { OffModeMembers++; return MemberAction.Passthrough; }
            if (key == 0u || id == 0u) return MemberAction.Passthrough;

            uint knownKey;
            if (memberGroup.TryGetValue(id, out knownKey))
            {
                Group known;
                if (!groups.TryGetValue(knownKey, out known)) return MemberAction.Late;
                return !known.Done && knownKey == key && !FreezeIfExpired(known, now) && IsPending(key, id)
                    ? MemberAction.Claim : MemberAction.Late;
            }

            Group group;
            if (groups.TryGetValue(key, out group))
            {
                if (group.Done || FreezeIfExpired(group, now) || (group.HasSeal && group.Received >= group.Total)
                    || group.Received >= BirthGroupPolicy.MaxGroupMembers)
                {
                    LateGroupMembers++;
                    return MemberAction.Late;
                }
                group.MemberIds.Add(id);
                group.MemberStages.Add(id, MemberStage.Pending);
                group.Received++;
                if (group.HasSeal && group.Received == group.Total) group.CollectedAt = now;
                memberGroup[id] = key;
                heldInPending++;
                return MemberAction.Claim;
            }

            if (ContainsKey(recentFinishedKeys, key))
            {
                LateGroupMembers++;
                return MemberAction.Late;
            }
            if (!explicitBirth && !sealSupported)
            {
                RememberKey(recentPassthroughKeys, key);
                PassthroughMembers++;
                return MemberAction.Passthrough;
            }
            if (lastSealKey != 0u && !BirthGroupPolicy.IsNewer(key, lastSealKey))
            {
                UnmatchedSourceMembers++;
                return MemberAction.Passthrough;
            }

            if (!EnsureGroupCapacity(key)) { PassthroughMembers++; return MemberAction.Passthrough; }
            Group created = new Group();
            created.Key = key;
            created.Total = 0;
            created.OpenedAt = now;
            created.MemberIds.Add(id);
            created.MemberStages.Add(id, MemberStage.Pending);
            created.Received = 1;
            groups[key] = created;
            memberGroup[id] = key;
            openOrder.Add(key);
            heldInPending++;
            GroupsOpened++;
            CandidateGroupsOpened++;
            return MemberAction.Candidate;
        }

        // 可靠移除先于首个快照到达：成员已收且终态失败，不占 pending 名额。
        internal void NoteTombstonedMember(uint key, uint id, float now)
        {
            NoteTombstonedMember(key, id, now, false);
        }

        internal void NoteTombstonedMember(uint key, uint id, float now, bool explicitBirth)
        {
            if (!enabled || key == 0u || id == 0u || memberGroup.ContainsKey(id)) return;

            Group group;
            if (groups.TryGetValue(key, out group))
            {
                if (group.Done || FreezeIfExpired(group, now) || (group.HasSeal && group.Received >= group.Total)
                    || group.Received >= BirthGroupPolicy.MaxGroupMembers) return;
            }
            else
            {
                if ((!explicitBirth && !sealSupported) || ContainsKey(recentFinishedKeys, key)
                    || (lastSealKey != 0u && !BirthGroupPolicy.IsNewer(key, lastSealKey))) return;
                if (!EnsureGroupCapacity(key)) return;
                group = new Group();
                group.Key = key;
                group.OpenedAt = now;
                groups[key] = group;
                openOrder.Add(key);
                GroupsOpened++;
                CandidateGroupsOpened++;
            }
            group.MemberIds.Add(id);
            group.MemberStages[id] = MemberStage.Failed;
            group.Received++;
            if (group.HasSeal && group.Received == group.Total) group.CollectedAt = now;
            group.Failed++;
            memberGroup[id] = key;
        }

        // 封口：totalMembers ∈ [1,512]；重复封口忽略；未打开的旧键拒绝；已 passthrough 键只记账不撤销。
        internal SealAction NoteSeal(uint key, int total, float now)
        {
            if (!enabled || key == 0u) { SealsRejected++; return SealAction.RejectedTotal; }

            if (ContainsKey(recentPassthroughKeys, key))
            {
                LateSeals++;
                sealSupported = true;
                if (BirthGroupPolicy.IsNewer(key, lastSealKey)) lastSealKey = key;
                return SealAction.LateIgnored;
            }
            if (ContainsKey(recentFinishedKeys, key))
            {
                DuplicateSeals++;
                return SealAction.DuplicateIgnored;
            }
            if (total < 1 || total > BirthGroupPolicy.MaxGroupMembers)
            {
                SealsRejected++;
                return SealAction.RejectedTotal;
            }

            Group group;
            bool hasGroup = groups.TryGetValue(key, out group);
            if (hasGroup && group.HasSeal) { DuplicateSeals++; return SealAction.DuplicateIgnored; }
            if (hasGroup && FreezeIfExpired(group, now)) { LateSeals++; return SealAction.LateIgnored; }
            if (!hasGroup && lastSealKey != 0u && !BirthGroupPolicy.IsNewer(key, lastSealKey))
            {
                SealsRejected++;
                return SealAction.RejectedStale;
            }
            if (hasGroup)
            {
                if (total < group.Received)
                {
                    SealsRejected++;
                    return SealAction.RejectedInconsistent;
                }
                group.HasSeal = true;
                group.Total = total;
                if (group.Received == total) group.CollectedAt = now;
            }
            else
            {
                if (!EnsureGroupCapacity(key)) { LateSeals++; return SealAction.LateIgnored; }
                Group created = new Group();
                created.Key = key;
                created.Total = total;
                created.HasSeal = true;
                created.OpenedAt = now;
                groups[key] = created;
                openOrder.Add(key);
                GroupsOpened++;
            }
            if (lastSealKey == 0u || BirthGroupPolicy.IsNewer(key, lastSealKey)) lastSealKey = key;
            sealSupported = true;
            SealsAccepted++;
            return SealAction.Accepted;
        }

        // Start once, on the last member or the seal, whichever arrives last.
        // Neither retries nor out-of-order holds can refresh this deadline.
        private static bool DeadlineReached(Group group, float now)
        {
            if (group.HasSeal && group.Received == group.Total)
                return now - group.CollectedAt + 0.0001f >= BirthGroupPolicy.PreparationDeadline;
            return now - group.OpenedAt + 0.0001f >= BirthGroupPolicy.SealDeadline;
        }

        // Check on ingress too: a late final packet can precede the next tick.
        // Once expired, no member, tombstone or seal may restart collection.
        private static bool FreezeIfExpired(Group group, float now)
        {
            if (!group.Frozen && DeadlineReached(group, now)) group.Frozen = true;
            return group.Frozen;
        }

        // 组决策（每帧对每个打开组调用；调用方按返回值 prepare/commit）。
        internal GroupDecision DecideGroup(uint key, float now)
        {
            Group group;
            if (!groups.TryGetValue(key, out group)) return GroupDecision.Absent;
            if (group.Done) return GroupDecision.Absent;

            bool expired = FreezeIfExpired(group, now);

            // 跨批顺序（B20）：较旧组尚未定案且未到 deadline 时，较新组 hold（不无限：至旧组 deadline）。
            foreach (KeyValuePair<uint, Group> entry in groups)
            {
                Group older = entry.Value;
                if (older.Done || ReferenceEquals(older, group)) continue;
                if (!BirthGroupPolicy.IsNewer(group.Key, older.Key)) continue;
                float olderAge = now - older.OpenedAt;
                if (!expired && olderAge < BirthGroupPolicy.SealDeadline)
                {
                    ReorderedHolds++;
                    return GroupDecision.WaitOlder;
                }
            }

            int settled = group.Prepared + group.Failed + group.Released;
            if (!group.HasSeal)
            {
                if (expired) return GroupDecision.CommitUnsealed;
                return GroupDecision.WaitSeal;
            }
            if (group.Received >= group.Total)
            {
                if (settled + group.Committed < group.Received)
                    return expired ? GroupDecision.CommitPartial : GroupDecision.ContinuePrepare;
                return GroupDecision.CommitSameFrame;
            }
            if (expired) return GroupDecision.CommitPartial;
            return GroupDecision.WaitMissing;
        }

        internal bool IsPending(uint key, uint id)
        {
            Group group;
            MemberStage stage;
            return groups.TryGetValue(key, out group) && !group.Done
                && group.MemberStages.TryGetValue(id, out stage) && stage == MemberStage.Pending;
        }

        // 只允许离开 Pending/Prepared 一次；终态不可逆，重复通知不再改变成员计数。
        private bool Transition(uint key, uint id, MemberStage next, out Group group)
        {
            MemberStage stage;
            if (!groups.TryGetValue(key, out group) || group.Done
                || !group.MemberStages.TryGetValue(id, out stage)) return false;
            if (stage == MemberStage.Pending)
            {
                if (next == MemberStage.Committed) return false;
                heldInPending--;
            }
            else if (stage == MemberStage.Prepared)
            {
                if (next == MemberStage.Prepared) return false;
                group.Prepared--;
            }
            else return false;

            group.MemberStages[id] = next;
            if (next == MemberStage.Prepared) group.Prepared++;
            else if (next == MemberStage.Failed) group.Failed++;
            else if (next == MemberStage.Released) group.Released++;
            else group.Committed++;
            return true;
        }

        internal void NotePrepared(uint key, uint id, float now)
        {
            Group group;
            Transition(key, id, MemberStage.Prepared, out group);
        }

        internal bool IsMemberPrepared(uint key, uint id)
        {
            Group group;
            MemberStage stage;
            return groups.TryGetValue(key, out group) && !group.Done
                && group.MemberStages.TryGetValue(id, out stage) && stage == MemberStage.Prepared;
        }

        internal void NotePrepareFailed(uint key, uint id, float now)
        {
            Group group;
            if (Transition(key, id, MemberStage.Failed, out group)) PrepareFailed++;
        }

        internal void NoteCommitTombstoned(uint key, uint id, float now)
        {
            Group group;
            if (Transition(key, id, MemberStage.Failed, out group)) CommitTombstoned++;
        }

        // 已收未 prepare 成员到 deadline/溢出时释放回普通 pending（不重复生成，不计 missing）。
        internal void NoteReleased(uint key, uint id, float now)
        {
            Group group;
            if (Transition(key, id, MemberStage.Released, out group))
            {
                ReleasedAfterDeadline++;
                if (DeadlineReached(group, now)) UnpreparedAtDeadline++;
            }
            else ReleaseDuplicates++;
        }

        internal void NoteTemplateDeferred(uint key, uint id, float now)
        {
            Group group;
            if (Transition(key, id, MemberStage.Released, out group)) TemplateDeferred++;
            else ReleaseDuplicates++;
        }

        internal void NoteCommitted(uint key, uint id, float now)
        {
            Group group;
            if (!Transition(key, id, MemberStage.Committed, out group)) return;
            // TickBirthGroups supplies a single unscaled timestamp for the frame.
            // Count only members presented AFTER the first frame, not ordinal > 128.
            if (group.Committed > 1 && now != group.LastCommitAt)
            {
                group.Split = true;
                SplitFrames++;
            }
            if (group.Split) SplitMembers++;
            group.LastCommitAt = now;
            CommittedMembers++;
        }

        // 组定案（调用方提交/释放完该组后调用）：统计 missing/unsealed，移出打开表。
        internal void NoteGroupFinished(uint key)
        {
            Group group;
            if (!groups.TryGetValue(key, out group)) return;
            if (group.Done) return;
            group.Done = true;
            groups.Remove(key);
            openOrder.Remove(key);
            evictedOrder.Remove(key);
            for (int i = 0; i < group.MemberIds.Count; i++) memberGroup.Remove(group.MemberIds[i]);
            if (!group.HasSeal)
            {
                if (!group.UnsealedCounted) { group.UnsealedCounted = true; UnsealedGroups++; }
            }
            else
            {
                int missing = group.Total - group.Received;
                if (missing > 0 && !group.PartialCounted)
                {
                    group.PartialCounted = true;
                    MissingMembers += missing;
                }
            }
            int unprepared = group.Received - group.Prepared - group.Failed - group.Released - group.Committed;
            if (unprepared > 0)
            {
                UnpreparedAtDeadline += unprepared;
                heldInPending -= unprepared;
            }
            CommittedGroups++;
            // 较旧组仍未定案却先完成较新组：有界乱序提交计数（B20）。
            foreach (KeyValuePair<uint, Group> entry in groups)
            {
                Group older = entry.Value;
                if (older.Done) continue;
                if (!BirthGroupPolicy.IsNewer(key, older.Key)) continue;
                ReorderedGroups++;
                break;
            }
            RememberKey(recentFinishedKeys, key);
        }

        // 组是否已到 deadline 且有未 prepare 成员（调用方释放回普通 pending）。
        internal bool HasUnpreparedAtDeadline(uint key, float now, out int unpreparedCount)
        {
            unpreparedCount = 0;
            Group group;
            if (!groups.TryGetValue(key, out group)) return false;
            if (!DeadlineReached(group, now)) return false;
            unpreparedCount = group.Received - group.Prepared - group.Failed - group.Released - group.Committed;
            return unpreparedCount > 0;
        }

        internal bool TryDescribeGroup(uint key, out int received, out int prepared, out int total, out bool hasSeal)
        {
            Group group;
            if (!groups.TryGetValue(key, out group))
            {
                received = 0; prepared = 0; total = 0; hasSeal = false;
                return false;
            }
            received = group.Received;
            prepared = group.Prepared;
            total = group.Total;
            hasSeal = group.HasSeal;
            return true;
        }

        // 已 prepare 但未提交的成员数（commit 分帧/结束判定用）。
        internal int GroupPreparedOutstanding(uint key)
        {
            Group group;
            if (!groups.TryGetValue(key, out group)) return 0;
            return group.Prepared;
        }

        // 组成员是否已收齐（有封口且 received>=total）。
        internal bool GroupReceivedComplete(uint key)
        {
            Group group;
            if (!groups.TryGetValue(key, out group)) return false;
            return group.HasSeal && group.Received >= group.Total;
        }

        internal int GroupReceivedCount(uint key)
        {
            Group group;
            return groups.TryGetValue(key, out group) ? group.Received : 0;
        }

        // 产品按组遍历成员（prepare/commit）；返回已收成员 id，不改变账本状态。
        internal void CopyGroupMemberIds(uint key, List<uint> destination)
        {
            Group group;
            if (!groups.TryGetValue(key, out group)) return;
            for (int i = 0; i < group.MemberIds.Count; i++) destination.Add(group.MemberIds[i]);
        }

        internal int GroupPreparedCount(uint key)
        {
            Group group;
            return groups.TryGetValue(key, out group) ? group.Prepared : 0;
        }

        internal int GroupCommittedCount(uint key)
        {
            Group group;
            return groups.TryGetValue(key, out group) ? group.Committed : 0;
        }

        // 产品遍历打开组（按打开序；组键升序由调用方按需排序）。
        internal void CopyOpenGroupKeys(List<uint> destination)
        {
            for (int i = 0; i < openOrder.Count; i++)
            {
                Group group;
                if (groups.TryGetValue(openOrder[i], out group) && !group.Done) destination.Add(openOrder[i]);
            }
        }
    }
}
