using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    // P5-6（20 项终值 + stat23 去除本端 Turbo 的有效贡献）：通道 + 每槽位权威表 + 离线对账入口。
    //
    // 本表已有消费者：WorldLoot.RoomRewardCoolness 从已连接槽位的 values[4] 读取 Coolness，
    // 用于主机房间奖励；stat23 由主机原生敌弹总倍率消费，不回写个人原生属性。
    //
    // 上行由原生重算标脏，至少间隔 0.25s；普通同值去重，基线与 self drift 强制补发。
    // 只有传输收下包（Sent/BufferConsumed）才更新上次发送值、基线与 dirty；暂拒下一拍再试。
    // 主机沿用 0.2s 计时器广播全快照，即使 revision 不变也发，避免最后一包丢失后永久旧镜像。
    // 稳定四人载荷 448B：每客机约 2.24KB/s、三客机约 6.72KB/s，不含封套/传输开销；不每帧发。
    // 会话/换层后的第一份在 LocalVitalsReady() 成立时发送，不依赖原生恰好重算。
    //
    // 落地：接收端把 20 个终值与 stat23 贡献原样写进每槽位表（`PlayerStatsTable.Apply`），
    // 不重算修饰符分解、不解释反向/取整语义（那是消费者的事）。属性所属端才是权威，所以
    // 客户端收到主机快照里**自己那一槽**时只做对账：不一致就计数并重发自己的终值
    // （`statsSelfDrift`），**不**把别人那份写进自己的原生 `PlayerStats`。
    // 为什么绝不主动调用原生重算：`RecalculateStatsInternal` 会走到 `Dungeon.SpawnCurseReaper`
    // （`decompiled/PlayerStats.cs:525`），由 mod 主动调用等于自己制造 Lord of the Jammed 的
    // 触发点；D19 的纪律是"只观测、不主动调用"（`src/EtgMultiplayerVitals.cs:104-107`）。
    public partial class EtgMultiplayerPlugin
    {
        private const int PlayerStatsMaxRecordsPerPacket = 4;              // 4 人拓扑：槽位 0..3
        private const float StatsMinSendInterval = 0.25f;            // 有界频率（上行）
        private const float StatsSnapshotInterval = 0.2f;            // 主机快照（与 vitals 同拍）
        private const float StatsDiagInterval = 5f;                  // 诊断行（夹具抓取用）

        private readonly PlayerStatsTable statsTable =
            new PlayerStatsTable(MaxPeers, PlayerStatsWire.StatIndexCount);
        // 本机自己那一槽的采集缓冲 / 上一次真正发出去的终值（变化去重的比较对象）。
        private sealed class StatsLocalState
        {
            public readonly float[] statsScratch = new float[PlayerStatsWire.StatIndexCount];
            public readonly float[] statsLastSent = new float[PlayerStatsWire.StatIndexCount];
            public readonly List<int> statsMirrorScratch = new List<int>();
            public readonly Dictionary<int, float[]> statsSnapshotRows = new Dictionary<int, float[]>();
            public int statsFloor = -1;
            public int[] statsSnapshotSlots = new int[0];
            public float[][] statsSnapshotValues = new float[0][];
            public float statsSendTimer;
            public float statsSnapshotTimer;
            public float statsDiagTimer;
            public float statsDiagRepeatAt;
            public int statsDiagRevision, statsDiagMeterRevision, statsDiagStealthSlots;
            public long statsDiagFaults, statsDiagMeterFaults;
            public bool statsDirty;
            public bool statsBaselineSent;
            public bool hasStatsSnapshot;
            public uint statsSnapshotRevision;
            public long statsReportsSent, statsSendSkipped, statsDedupSkipped, statsAccepted, statsRejected;
            public long statsSlotMismatch, playerStatsSnapshotsSent, statsSnapshotRejected, statsSnapshotsApplied;
            public long statsSelfDrift, statsCollected, statsCollectFailed, statsNonFinite, statsResendsQueued;
        }
        private readonly StatsLocalState statsLocalState = new StatsLocalState();
        private readonly Dictionary<int, Peer> statsReportOwners = new Dictionary<int, Peer>();

        // 本端"自己那一槽"：主机是 0，客户端是 mySlot。
        private int LocalStatsSlot()
        {
            return IsClient ? mySlot : 0;
        }

        // 原生重算 = 属性刚变了的离散事件（`StatRecalcPostfix` 调用；只标记，不在这里发包——
        // 发包要过 `LocalVitalsReady` 的闸门，而且要被 0.25s 的下界夹住）。
        private void NoteLocalStatDirty()
        {
            statsLocalState.statsDirty = true;
        }

        // 采集本机自己那名玩家的 21 项有效值。`GetStatValue` 就是重算后的终值
        // （`decompiled/PlayerStats.cs:63,145-148`）；stat23 仅除去已安装的原生 Turbo 乘数。
        private bool CollectLocalStatValues(float[] into)
        {
            if (into == null || into.Length < PlayerStatsWire.StatIndexCount) return false;
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                PlayerStats stats = player == null ? null : player.stats;
                if (stats == null) { statsLocalState.statsCollectFailed++; return false; }
                int clamped = 0;
                for (int i = 0; i < PlayerStatsWire.StatIndexCount; i++)
                {
                    int index = PlayerStatsWire.StatIndexAt(i);
                    float value = stats.GetStatValue((PlayerStats.StatType)index);
                    if (i == PlayerStatsWire.EnemyProjectileSpeedPosition)
                    {
                        StatModifier turboModifier = (StatModifier)EnemyProjectileTurboModifier.GetValue(player);
                        if (turboModifier != null) value /= turboModifier.amount;
                    }
                    if (!PlayerStatsWire.IsFinite(value)) clamped++;
                    into[i] = PlayerStatsWire.Sanitize(value);
                }
                statsLocalState.statsNonFinite += clamped;
                statsLocalState.statsCollected++;
                return true;
            }
            catch (Exception)
            {
                statsLocalState.statsCollectFailed++;
                return false;
            }
        }

        // 每帧（挂在 `TickPlayerVitals` 里，不新增 tick 入口）。上行与主机快照都在这儿。
        private void TickPlayerStats(float dt)
        {
            if (!sessionStarted) return;
            RefreshPlayerStatsFloor();
            float now = Time.unscaledTime;
            statsLocalState.statsDiagTimer -= dt;
            if (IsClient)
            {
                if (!LocalVitalsReady()) return;
                statsLocalState.statsSendTimer -= dt;
                if (statsLocalState.statsSendTimer > 0f) return;
                // 基线：会话/换层后的第一份必须发（一名从不重算的玩家否则永远不上报）。
                bool baseline = !statsLocalState.statsBaselineSent;
                if (!statsLocalState.statsDirty && !baseline) { statsLocalState.statsSendSkipped++; return; }
                if (!CollectLocalStatValues(statsLocalState.statsScratch)) return;
                statsLocalState.statsSendTimer = StatsMinSendInterval;
                if (!baseline && SameStatistics(statsLocalState.statsLastSent, statsLocalState.statsScratch))
                {
                    statsLocalState.statsDirty = false;
                    statsLocalState.statsDedupSkipped++;
                    return;
                }
                SendResult result = TrySendWorldPacketToPeer(BuildPlayerStatsPacket(mySlot, statsLocalState.statsScratch), manualPeer);
                if (result != SendResult.Sent && result != SendResult.BufferConsumed) return;
                Array.Copy(statsLocalState.statsScratch, statsLocalState.statsLastSent, statsLocalState.statsScratch.Length);
                statsLocalState.statsBaselineSent = true;
                statsLocalState.statsDirty = false;
                // 本机自己那一槽也进镜像表：客户端用它做"主机对我的看法"的对账（见快照路径）。
                statsTable.Apply(LocalStatsSlot(), statsLocalState.statsScratch);
                statsLocalState.statsReportsSent++;
            }
            else if (hosting)
            {
                // 主机自己那一槽没人会替它上报：本地采集，直接进权威表。基线同样要发（一名
                // 从不重算的主机否则在表里永远是空的）。
                if (LocalVitalsReady() && (statsLocalState.statsDirty || !statsLocalState.statsBaselineSent))
                {
                    if (CollectLocalStatValues(statsLocalState.statsScratch))
                    {
                        statsLocalState.statsBaselineSent = true;
                        statsLocalState.statsDirty = false;
                        if (statsTable.Apply(0, statsLocalState.statsScratch)) statsLocalState.statsSnapshotTimer = 0f;
                    }
                }
                statsLocalState.statsSnapshotTimer -= dt;
                if (statsLocalState.statsSnapshotTimer <= 0f)
                {
                    statsLocalState.statsSnapshotTimer = StatsSnapshotInterval;
                    BroadcastPlayerStats();
                }
            }
            if (statsLocalState.statsDiagTimer <= 0f)
            {
                statsLocalState.statsDiagTimer = StatsDiagInterval;
                LogPlayerStatsWindow(now);
            }
        }

        private void LogPlayerStatsWindow(float now)
        {
            long faults = statsTable.Rejections + statsLocalState.statsRejected + statsLocalState.statsSlotMismatch + statsLocalState.statsSnapshotRejected
                + statsLocalState.statsSelfDrift + statsLocalState.statsCollectFailed + statsLocalState.statsNonFinite + statsLocalState.statsResendsQueued;
            long meterFaults;
            int stealthSlots;
            int meterRevision = MeterDiagnosticState(out meterFaults, out stealthSlots);
            if (!verboseLogs && !perfReportAlways && now < statsLocalState.statsDiagRepeatAt
                && statsLocalState.statsDiagRevision == statsTable.Revision && statsLocalState.statsDiagMeterRevision == meterRevision
                && statsLocalState.statsDiagFaults == faults && statsLocalState.statsDiagMeterFaults == meterFaults && statsLocalState.statsDiagStealthSlots == stealthSlots)
                return;
            statsLocalState.statsDiagRepeatAt = now + 60f;
            statsLocalState.statsDiagRevision = statsTable.Revision;
            statsLocalState.statsDiagMeterRevision = meterRevision;
            statsLocalState.statsDiagFaults = faults;
            statsLocalState.statsDiagMeterFaults = meterFaults;
            statsLocalState.statsDiagStealthSlots = stealthSlots;
            LogBoth("stats " + DescribePlayerStatsAuthority() + " meters " + DescribeMeterAuthority());
        }

        private static bool SameStatistics(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // 上行包的唯一组包点：`TickPlayerStats` 发的那一条与离线自检（`StatsReportForTest`）走的是
        // 同一段代码 ⇒ 探针逐字节读到的就是线上发出去的，布局不存在第二份拷贝。
        private byte[] BuildPlayerStatsPacket(int slot, float[] values)
        {
            return PlayerStatsWire.Build(Magic, slot, values, ProtocolRevision);
        }

        // 主机侧：收下一条上报。槽位取**这一条连接的分配结果**，不信包内自称（[5] 只用来对账）。
        private void AcceptPlayerStats(int slot, byte[] packet)
        {
            int declaredSlot;
            float[] values;
            if (!PlayerStatsWire.Read(packet, ProtocolRevision, out declaredSlot, out values))
            {
                statsLocalState.statsRejected++;
                return;
            }
            if (declaredSlot != slot) statsLocalState.statsSlotMismatch++;
            RefreshPlayerStatsFloor();
            statsReportOwners[slot] = FindPeerBySlot(slot);
            if (!statsTable.Apply(slot, values)) return;      // 值没变 / 槽位越界（表内已计数）
            statsLocalState.statsAccepted++;
            statsLocalState.statsSnapshotTimer = 0f;                          // 变化立刻广播，不等下一拍
        }

        // 主机全量快照：允许重复 revision；接收端只拒旧版本，同版本仍用于 self drift 对账。
        private byte[] BuildPlayerStatsSnapshot()
        {
            byte[] slots = statsTable.Slots();
            int count = Math.Min(slots.Length, PlayerStatsMaxRecordsPerPacket);
            if (statsLocalState.statsSnapshotSlots.Length < count) statsLocalState.statsSnapshotSlots = new int[count];
            if (statsLocalState.statsSnapshotValues.Length < count) statsLocalState.statsSnapshotValues = new float[count][];
            for (int i = 0; i < count; i++)
            {
                statsLocalState.statsSnapshotSlots[i] = slots[i];
                statsLocalState.statsSnapshotValues[i] = statsTable.ValuesFor(slots[i]);
            }
            return PlayerStatsWire.BuildSnapshot(Magic, (uint)statsTable.Revision, ProtocolRevision,
                statsLocalState.statsSnapshotSlots, statsLocalState.statsSnapshotValues, count);
        }

        private void BroadcastPlayerStats()
        {
            byte[] packet = BuildPlayerStatsSnapshot();
            if (packet == null) return;
            statsLocalState.statsSnapshotRevision = (uint)statsTable.Revision;
            BroadcastWorldPacket(packet);
            statsLocalState.playerStatsSnapshotsSent++;
        }

        // 客户端侧：主机的逐槽位镜像。终值**原样**落地（不重算、不解释语义）；自己那一槽只对账。
        private void HandlePlayerStatsSnapshot(byte[] data)
        {
            RefreshPlayerStatsFloor();
            uint revision;
            if (!PlayerStatsWire.ReadSnapshot(data, ProtocolRevision, out revision, statsLocalState.statsSnapshotRows))
            {
                statsLocalState.statsSnapshotRejected++;
                return;
            }
            if (statsLocalState.hasStatsSnapshot && unchecked((int)(revision - statsLocalState.statsSnapshotRevision)) < 0) return;
            bool newer = !statsLocalState.hasStatsSnapshot || revision != statsLocalState.statsSnapshotRevision;
            statsLocalState.hasStatsSnapshot = true;
            statsLocalState.statsSnapshotRevision = revision;
            if (newer) statsLocalState.statsSnapshotsApplied++;
            int mine = LocalStatsSlot();
            if (!statsLocalState.statsSnapshotRows.ContainsKey(mine))
            {
                statsLocalState.statsBaselineSent = false;
                statsLocalState.statsDirty = true;
                statsLocalState.statsResendsQueued++;
            }
            statsLocalState.statsMirrorScratch.Clear();
            foreach (KeyValuePair<int, float[]> pair in statsLocalState.statsSnapshotRows) statsLocalState.statsMirrorScratch.Add(pair.Key);
            statsLocalState.statsMirrorScratch.Sort();
            for (int i = 0; i < statsLocalState.statsMirrorScratch.Count; i++)
            {
                int slot = statsLocalState.statsMirrorScratch[i];
                float[] row = statsLocalState.statsSnapshotRows[slot];
                if (slot != mine)
                {
                    statsTable.Apply(slot, row);
                    continue;
                }
                // 自己那一槽：属性所属端才是权威。主机那份与我的终值不一致时**只对账**，
                // 并把本地值重新推一次（下一拍），绝不把主机那份写进我的原生 PlayerStats。
                float[] own = statsTable.ValuesFor(mine);
                if (own != null && SameStatistics(own, row)) continue;   // 正常情形：主机那份 == 我发的那份
                // 还没有本地基线（刚换层/刚重连）：先按主机那份建镜像，再推我自己的真值。
                if (own == null) statsTable.Apply(mine, row);
                statsLocalState.statsSelfDrift++;
                statsLocalState.statsBaselineSent = false;                       // 强制补发，不能被本地同值去重吞掉
                statsLocalState.statsDirty = true;
                statsLocalState.statsResendsQueued++;
            }
        }

        // 诊断行（夹具抓取）：权威表的逐槽位哈希 + 收/发/拒/漂移计数。哈希只覆盖 21 个值的
        // 位型，所以"只更新自己那一槽"这类断言不需要比浮点文本。
        private string DescribePlayerStatsAuthority()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(statsTable.Describe());
            sb.Append(":tx").Append(statsLocalState.statsReportsSent).Append(":skip").Append(statsLocalState.statsSendSkipped)
                .Append(":dedup").Append(statsLocalState.statsDedupSkipped).Append(":rx").Append(statsLocalState.statsAccepted)
                .Append(":pktrej").Append(statsLocalState.statsRejected).Append(":mismatch").Append(statsLocalState.statsSlotMismatch)
                .Append(":snap").Append(statsLocalState.playerStatsSnapshotsSent).Append(":snaprx").Append(statsLocalState.statsSnapshotsApplied)
                .Append(":snaprej").Append(statsLocalState.statsSnapshotRejected).Append(":drift").Append(statsLocalState.statsSelfDrift)
                .Append(":collect").Append(statsLocalState.statsCollected).Append(":collectFail").Append(statsLocalState.statsCollectFailed)
                .Append(":nonFinite").Append(statsLocalState.statsNonFinite).Append(":resend").Append(statsLocalState.statsResendsQueued);
            return sb.ToString();
        }

        private void RefreshPlayerStatsFloor()
        {
            if (statsLocalState.statsFloor != (IsClient ? myFloor : hostFloorCounter)) ResetPlayerStatsSession();
        }

        private void ResetPlayerStatsSession()
        {
            statsTable.Clear();
            statsReportOwners.Clear();
            statsLocalState.statsFloor = IsClient ? myFloor : hostFloorCounter;
            statsLocalState.statsDirty = false;
            statsLocalState.statsBaselineSent = false;
            statsLocalState.hasStatsSnapshot = false;
            statsLocalState.statsSnapshotRevision = 0u;
            statsLocalState.statsSendTimer = statsLocalState.statsSnapshotTimer = 0f;
            statsLocalState.statsDiagRepeatAt = 0f;
            statsLocalState.statsSnapshotRows.Clear();
        }

        // ---------------------------------------------------------------------------------------
        // 离线自检入口（`build/probe-stats-*` 反射驱动；**产品行为零改动**）。
        // 名字与既有 `VitalsReportForTest` 不同，是为了不改变那个入口的反射签名（老探针仍在用）。
        // ---------------------------------------------------------------------------------------

        // "客户端下一次会发出去的那串字节"：与线上同一条组包路径。
        public byte[] StatsReportForTest(int slot, float[] values)
        {
            return BuildPlayerStatsPacket(slot, values);
        }

        // 主机快照的字节（离线断言快照与上报同源）。
        public byte[] StatsSnapshotForTest()
        {
            return BuildPlayerStatsSnapshot();
        }

        // 权威表的一行（夹具比对哈希/计数用）。
        public string StatsAuthorityForTest()
        {
            return DescribePlayerStatsAuthority();
        }

        // 单槽位终值的十六进制位型（逐项位等价的断言用，不受浮点文本格式影响）。
        public string StatsValuesForTest(int slot)
        {
            float[] row = statsTable.ValuesFor(slot);
            if (row == null) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < row.Length; i++)
            {
                if (i > 0) sb.Append(',');
                sb.Append(BitConverter.ToInt32(BitConverter.GetBytes(row[i]), 0)
                    .ToString("x8", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
