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
    internal static class PlayerStatsReplication
    {
        private const int PlayerStatsMaxRecordsPerPacket = 4;              // 4 人拓扑：槽位 0..3
        private const float StatsMinSendInterval = 0.25f;            // 有界频率（上行）
        private const float StatsSnapshotInterval = 0.2f;            // 主机快照（与 vitals 同拍）
        private const float StatsDiagInterval = 5f;                  // 诊断行（夹具抓取用）

        // 本端"自己那一槽"：主机是 0，客户端是 port.mySlot。
        internal static int LocalStatsSlot(EtgMultiplayerPlugin.StatsPort port)
        {
            return port.IsClient ? port.mySlot : 0;
        }

        // 原生重算 = 属性刚变了的离散事件（`StatRecalcPostfix` 调用；只标记，不在这里发包——
        // 发包要过 `port.LocalVitalsReady` 的闸门，而且要被 0.25s 的下界夹住）。
        internal static void NoteLocalStatDirty(EtgMultiplayerPlugin.StatsPort port)
        {
            port.statsLocalState.statsDirty = true;
        }

        // 采集本机自己那名玩家的 21 项有效值。`GetStatValue` 就是重算后的终值
        // （`decompiled/PlayerStats.cs:63,145-148`）；stat23 仅除去已安装的原生 Turbo 乘数。
        internal static bool CollectLocalStatValues(EtgMultiplayerPlugin.StatsPort port, float[] into)
        {
            if (into == null || into.Length < PlayerStatsWire.StatIndexCount) return false;
            try
            {
                GameManager gm = GameManager.Instance;
                PlayerController player = gm == null ? null : gm.PrimaryPlayer;
                PlayerStats stats = player == null ? null : player.stats;
                if (stats == null) { port.statsLocalState.statsCollectFailed++; return false; }
                int clamped = 0;
                for (int i = 0; i < PlayerStatsWire.StatIndexCount; i++)
                {
                    int index = PlayerStatsWire.StatIndexAt(i);
                    float value = stats.GetStatValue((PlayerStats.StatType)index);
                    if (i == PlayerStatsWire.EnemyProjectileSpeedPosition)
                    {
                        StatModifier turboModifier = (StatModifier)port.TurboModifier(player);
                        if (turboModifier != null) value /= turboModifier.amount;
                    }
                    if (!PlayerStatsWire.IsFinite(value)) clamped++;
                    into[i] = PlayerStatsWire.Sanitize(value);
                }
                port.statsLocalState.statsNonFinite += clamped;
                port.statsLocalState.statsCollected++;
                return true;
            }
            catch (Exception)
            {
                port.statsLocalState.statsCollectFailed++;
                return false;
            }
        }

        // 每帧（挂在 `TickPlayerVitals` 里，不新增 tick 入口）。上行与主机快照都在这儿。
        internal static void TickPlayerStats(EtgMultiplayerPlugin.StatsPort port, float dt)
        {
            if (!port.sessionStarted) return;
            RefreshPlayerStatsFloor(port);
            float now = Time.unscaledTime;
            port.statsLocalState.statsDiagTimer -= dt;
            if (port.IsClient)
            {
                if (!port.LocalVitalsReady()) return;
                port.statsLocalState.statsSendTimer -= dt;
                if (port.statsLocalState.statsSendTimer > 0f) return;
                // 基线：会话/换层后的第一份必须发（一名从不重算的玩家否则永远不上报）。
                bool baseline = !port.statsLocalState.statsBaselineSent;
                if (!port.statsLocalState.statsDirty && !baseline) { port.statsLocalState.statsSendSkipped++; return; }
                if (!CollectLocalStatValues(port, port.statsLocalState.statsScratch)) return;
                port.statsLocalState.statsSendTimer = StatsMinSendInterval;
                if (!baseline && SameStatistics(port.statsLocalState.statsLastSent, port.statsLocalState.statsScratch))
                {
                    port.statsLocalState.statsDirty = false;
                    port.statsLocalState.statsDedupSkipped++;
                    return;
                }
                SendResult result = port.SendReport(BuildPlayerStatsPacket(port, port.mySlot, port.statsLocalState.statsScratch));
                if (result != SendResult.Sent && result != SendResult.BufferConsumed) return;
                Array.Copy(port.statsLocalState.statsScratch, port.statsLocalState.statsLastSent, port.statsLocalState.statsScratch.Length);
                port.statsLocalState.statsBaselineSent = true;
                port.statsLocalState.statsDirty = false;
                // 本机自己那一槽也进镜像表：客户端用它做"主机对我的看法"的对账（见快照路径）。
                port.statsTable.Apply(LocalStatsSlot(port), port.statsLocalState.statsScratch);
                port.statsLocalState.statsReportsSent++;
            }
            else if (port.hosting)
            {
                // 主机自己那一槽没人会替它上报：本地采集，直接进权威表。基线同样要发（一名
                // 从不重算的主机否则在表里永远是空的）。
                if (port.LocalVitalsReady() && (port.statsLocalState.statsDirty || !port.statsLocalState.statsBaselineSent))
                {
                    if (CollectLocalStatValues(port, port.statsLocalState.statsScratch))
                    {
                        port.statsLocalState.statsBaselineSent = true;
                        port.statsLocalState.statsDirty = false;
                        if (port.statsTable.Apply(0, port.statsLocalState.statsScratch)) port.statsLocalState.statsSnapshotTimer = 0f;
                    }
                }
                port.statsLocalState.statsSnapshotTimer -= dt;
                if (port.statsLocalState.statsSnapshotTimer <= 0f)
                {
                    port.statsLocalState.statsSnapshotTimer = StatsSnapshotInterval;
                    BroadcastPlayerStats(port);
                }
            }
            if (port.statsLocalState.statsDiagTimer <= 0f)
            {
                port.statsLocalState.statsDiagTimer = StatsDiagInterval;
                LogPlayerStatsWindow(port, now);
            }
        }

        internal static void LogPlayerStatsWindow(EtgMultiplayerPlugin.StatsPort port, float now)
        {
            long faults = port.statsTable.Rejections + port.statsLocalState.statsRejected + port.statsLocalState.statsSlotMismatch + port.statsLocalState.statsSnapshotRejected
                + port.statsLocalState.statsSelfDrift + port.statsLocalState.statsCollectFailed + port.statsLocalState.statsNonFinite + port.statsLocalState.statsResendsQueued;
            long meterFaults;
            int stealthSlots;
            int meterRevision = port.MeterDiagnosticState(out meterFaults, out stealthSlots);
            if (!port.verboseLogs && !port.perfReportAlways && now < port.statsLocalState.statsDiagRepeatAt
                && port.statsLocalState.statsDiagRevision == port.statsTable.Revision && port.statsLocalState.statsDiagMeterRevision == meterRevision
                && port.statsLocalState.statsDiagFaults == faults && port.statsLocalState.statsDiagMeterFaults == meterFaults && port.statsLocalState.statsDiagStealthSlots == stealthSlots)
                return;
            port.statsLocalState.statsDiagRepeatAt = now + 60f;
            port.statsLocalState.statsDiagRevision = port.statsTable.Revision;
            port.statsLocalState.statsDiagMeterRevision = meterRevision;
            port.statsLocalState.statsDiagFaults = faults;
            port.statsLocalState.statsDiagMeterFaults = meterFaults;
            port.statsLocalState.statsDiagStealthSlots = stealthSlots;
            port.LogBoth("stats " + DescribePlayerStatsAuthority(port) + " meters " + port.DescribeMeterAuthority());
        }

        private static bool SameStatistics(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // 上行包的唯一组包点：`TickPlayerStats` 发的那一条与离线自检（`StatsReportForTest`）走的是
        // 同一段代码 ⇒ 探针逐字节读到的就是线上发出去的，布局不存在第二份拷贝。
        internal static byte[] BuildPlayerStatsPacket(EtgMultiplayerPlugin.StatsPort port, int slot, float[] values)
        {
            return PlayerStatsWire.Build(port.Magic, slot, values, port.ProtocolRevision);
        }

        // 主机侧：收下一条上报。槽位取**这一条连接的分配结果**，不信包内自称（[5] 只用来对账）。
        internal static void AcceptPlayerStats(EtgMultiplayerPlugin.StatsPort port, int slot, byte[] packet)
        {
            int declaredSlot;
            float[] values;
            if (!PlayerStatsWire.Read(packet, port.ProtocolRevision, out declaredSlot, out values))
            {
                port.statsLocalState.statsRejected++;
                return;
            }
            if (declaredSlot != slot) port.statsLocalState.statsSlotMismatch++;
            RefreshPlayerStatsFloor(port);
            port.RememberOwner(slot);
            if (!port.statsTable.Apply(slot, values)) return;      // 值没变 / 槽位越界（表内已计数）
            port.statsLocalState.statsAccepted++;
            port.statsLocalState.statsSnapshotTimer = 0f;                          // 变化立刻广播，不等下一拍
        }

        // 主机全量快照：允许重复 revision；接收端只拒旧版本，同版本仍用于 self drift 对账。
        internal static byte[] BuildPlayerStatsSnapshot(EtgMultiplayerPlugin.StatsPort port)
        {
            byte[] slots = port.statsTable.Slots();
            int count = Math.Min(slots.Length, PlayerStatsMaxRecordsPerPacket);
            if (port.statsLocalState.statsSnapshotSlots.Length < count) port.statsLocalState.statsSnapshotSlots = new int[count];
            if (port.statsLocalState.statsSnapshotValues.Length < count) port.statsLocalState.statsSnapshotValues = new float[count][];
            for (int i = 0; i < count; i++)
            {
                port.statsLocalState.statsSnapshotSlots[i] = slots[i];
                port.statsLocalState.statsSnapshotValues[i] = port.statsTable.ValuesFor(slots[i]);
            }
            return PlayerStatsWire.BuildSnapshot(port.Magic, (uint)port.statsTable.Revision, port.ProtocolRevision,
                port.statsLocalState.statsSnapshotSlots, port.statsLocalState.statsSnapshotValues, count);
        }

        internal static void BroadcastPlayerStats(EtgMultiplayerPlugin.StatsPort port)
        {
            byte[] packet = BuildPlayerStatsSnapshot(port);
            if (packet == null) return;
            port.statsLocalState.statsSnapshotRevision = (uint)port.statsTable.Revision;
            port.BroadcastWorldPacket(packet);
            port.statsLocalState.playerStatsSnapshotsSent++;
        }

        // 客户端侧：主机的逐槽位镜像。终值**原样**落地（不重算、不解释语义）；自己那一槽只对账。
        internal static void HandlePlayerStatsSnapshot(EtgMultiplayerPlugin.StatsPort port, byte[] data)
        {
            RefreshPlayerStatsFloor(port);
            uint revision;
            if (!PlayerStatsWire.ReadSnapshot(data, port.ProtocolRevision, out revision, port.statsLocalState.statsSnapshotRows))
            {
                port.statsLocalState.statsSnapshotRejected++;
                return;
            }
            if (port.statsLocalState.hasStatsSnapshot && unchecked((int)(revision - port.statsLocalState.statsSnapshotRevision)) < 0) return;
            bool newer = !port.statsLocalState.hasStatsSnapshot || revision != port.statsLocalState.statsSnapshotRevision;
            port.statsLocalState.hasStatsSnapshot = true;
            port.statsLocalState.statsSnapshotRevision = revision;
            if (newer) port.statsLocalState.statsSnapshotsApplied++;
            int mine = LocalStatsSlot(port);
            if (!port.statsLocalState.statsSnapshotRows.ContainsKey(mine))
            {
                port.statsLocalState.statsBaselineSent = false;
                port.statsLocalState.statsDirty = true;
                port.statsLocalState.statsResendsQueued++;
            }
            port.statsLocalState.statsMirrorScratch.Clear();
            foreach (KeyValuePair<int, float[]> pair in port.statsLocalState.statsSnapshotRows) port.statsLocalState.statsMirrorScratch.Add(pair.Key);
            port.statsLocalState.statsMirrorScratch.Sort();
            for (int i = 0; i < port.statsLocalState.statsMirrorScratch.Count; i++)
            {
                int slot = port.statsLocalState.statsMirrorScratch[i];
                float[] row = port.statsLocalState.statsSnapshotRows[slot];
                if (slot != mine)
                {
                    port.statsTable.Apply(slot, row);
                    continue;
                }
                // 自己那一槽：属性所属端才是权威。主机那份与我的终值不一致时**只对账**，
                // 并把本地值重新推一次（下一拍），绝不把主机那份写进我的原生 PlayerStats。
                float[] own = port.statsTable.ValuesFor(mine);
                if (own != null && SameStatistics(own, row)) continue;   // 正常情形：主机那份 == 我发的那份
                // 还没有本地基线（刚换层/刚重连）：先按主机那份建镜像，再推我自己的真值。
                if (own == null) port.statsTable.Apply(mine, row);
                port.statsLocalState.statsSelfDrift++;
                port.statsLocalState.statsBaselineSent = false;                       // 强制补发，不能被本地同值去重吞掉
                port.statsLocalState.statsDirty = true;
                port.statsLocalState.statsResendsQueued++;
            }
        }

        // 诊断行（夹具抓取）：权威表的逐槽位哈希 + 收/发/拒/漂移计数。哈希只覆盖 21 个值的
        // 位型，所以"只更新自己那一槽"这类断言不需要比浮点文本。
        internal static string DescribePlayerStatsAuthority(EtgMultiplayerPlugin.StatsPort port)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(port.statsTable.Describe());
            sb.Append(":tx").Append(port.statsLocalState.statsReportsSent).Append(":skip").Append(port.statsLocalState.statsSendSkipped)
                .Append(":dedup").Append(port.statsLocalState.statsDedupSkipped).Append(":rx").Append(port.statsLocalState.statsAccepted)
                .Append(":pktrej").Append(port.statsLocalState.statsRejected).Append(":mismatch").Append(port.statsLocalState.statsSlotMismatch)
                .Append(":snap").Append(port.statsLocalState.playerStatsSnapshotsSent).Append(":snaprx").Append(port.statsLocalState.statsSnapshotsApplied)
                .Append(":snaprej").Append(port.statsLocalState.statsSnapshotRejected).Append(":drift").Append(port.statsLocalState.statsSelfDrift)
                .Append(":collect").Append(port.statsLocalState.statsCollected).Append(":collectFail").Append(port.statsLocalState.statsCollectFailed)
                .Append(":nonFinite").Append(port.statsLocalState.statsNonFinite).Append(":resend").Append(port.statsLocalState.statsResendsQueued);
            return sb.ToString();
        }

        internal static void RefreshPlayerStatsFloor(EtgMultiplayerPlugin.StatsPort port)
        {
            if (port.statsLocalState.statsFloor != (port.IsClient ? port.myFloor : port.hostFloorCounter)) ResetPlayerStatsSession(port);
        }

        internal static void ResetPlayerStatsSession(EtgMultiplayerPlugin.StatsPort port)
        {
            port.statsTable.Clear();
            port.ClearOwners();
            port.statsLocalState.statsFloor = port.IsClient ? port.myFloor : port.hostFloorCounter;
            port.statsLocalState.statsDirty = false;
            port.statsLocalState.statsBaselineSent = false;
            port.statsLocalState.hasStatsSnapshot = false;
            port.statsLocalState.statsSnapshotRevision = 0u;
            port.statsLocalState.statsSendTimer = port.statsLocalState.statsSnapshotTimer = 0f;
            port.statsLocalState.statsDiagRepeatAt = 0f;
            port.statsLocalState.statsSnapshotRows.Clear();
        }

        // ---------------------------------------------------------------------------------------
        // 离线自检入口（`build/probe-stats-*` 反射驱动；**产品行为零改动**）。
        // 名字与既有 `VitalsReportForTest` 不同，是为了不改变那个入口的反射签名（老探针仍在用）。
        // ---------------------------------------------------------------------------------------

        // "客户端下一次会发出去的那串字节"：与线上同一条组包路径。
        internal static byte[] StatsReportForTest(EtgMultiplayerPlugin.StatsPort port, int slot, float[] values)
        {
            return BuildPlayerStatsPacket(port, slot, values);
        }

        // 主机快照的字节（离线断言快照与上报同源）。
        internal static byte[] StatsSnapshotForTest(EtgMultiplayerPlugin.StatsPort port)
        {
            return BuildPlayerStatsSnapshot(port);
        }

        // 权威表的一行（夹具比对哈希/计数用）。
        internal static string StatsAuthorityForTest(EtgMultiplayerPlugin.StatsPort port)
        {
            return DescribePlayerStatsAuthority(port);
        }

        // 单槽位终值的十六进制位型（逐项位等价的断言用，不受浮点文本格式影响）。
        internal static string StatsValuesForTest(EtgMultiplayerPlugin.StatsPort port, int slot)
        {
            float[] row = port.statsTable.ValuesFor(slot);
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
