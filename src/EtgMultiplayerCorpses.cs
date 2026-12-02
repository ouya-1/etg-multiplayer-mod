using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    // R10（计划 13.5「延迟销毁/交互尸体」，§13 属 R10）：尸体的**运动**归权威端。
    //
    // 反例（§11.67 实测，`r1-20260917-185721-756`）：现场造一次死亡、四端同刻都持有尸体，
    // 权威端对自己那一具施加 `ApplyVelocity(20,0)`，0.4 秒后读数为 A `moved=4.20`、
    // B/C/D `moved=0.00` —— 冲量根本没有跨端，四端位置各走各的。
    //
    // 本模块把权威端的尸体运动广播出去：
    //   * 权威端在发布 `CorpseAuthoritative` 死亡时记下一条认领（实体 id + 死亡位置 + 期限），
    //     随后在自己的原生注册表里把**那一具**尸体绑到该实体 id 上（按位置近邻认领，一具只绑一次）；
    //   * 每 0.1 秒把"在动"（相对上次采样位移 > 2cm）的尸体打包成
    //     `(ushort entityId, short x, short y)`（位置按 0.1 单位量化）广播；
    //   * 客户端收到就按实体 id 找到自己那具副本**硬跟随**（同时清零它自己的速度，
    //     不让两套物理互相打架）；不再收到更新时停在最后一个权威位置。
    //
    // 不做的事（写清楚，不假装）：尸体的**移除**（被吃/掉坑/延迟销毁）不在本模块内，
    // 那是同一行"延迟销毁"的另一半，单独一批做。
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgCorpseState = 0x87;
        // R11（同批续）：尸体的**移除**也要同步——权威端那具被原生销毁/被移出注册表之后，
        // 其余端必须跟着移除（反例 `r1-20260917-192558-684`：A `referenced=0 inRegistry=0`，
        // 而 B/C/D 仍 `referenced=1 inRegistry=1`，客户端那具还能被尸体玩法看到）。
        private const byte MsgCorpseRemove = 0x88;
        // R10（同批续）：客户端本地踢动要**上行**。反例（`r1-20260917-210438-400`，T06-01 四端）：
        // 客户端在权威端安静时踢自己那具（本地真被推走，读数 `velocityMoved` 12.61~20.14），
        // 四端坐标 spread=1.503——权威端那份一动没动，客户端这一脚既不会回正也不会被别人看到。
        // 处理：客户端发现"本地那具偏离最后一次权威位置超过阈值、且权威端最近没发采样"就上报
        // 一次速度；权威端把同一个原生冲量施加到自己那一份上，之后由既有的运动广播带回四端。
        // 上报重复无害（幂等的位置对齐 + 每次上报都是同一个原生入口），丢了下一轮还会再报，
        // 所以不需要额外的重传队列。
        private const byte MsgCorpseKick = 0x89;
        private const int CorpseKickRecordSize = 6;
        private const float CorpseKickReportEpsilon = 0.35f;  // 本地偏离权威位置多少才上报（慢速推动的兜底）
        private const float CorpseKickQuietSeconds = 0.35f;   // 权威端最近有采样时不上报（那是它在动）
        private const float CorpseKickRepeatSeconds = 0.5f;   // 同一具相邻两次上报的最小间隔
        // 踢发生在几帧之内：等它停下再按"偏离/时间"反推只剩 0.75 u/s（实测 `r1-20260917-211228-778`：
        // 权威端照这个速度复现，自己那具只挪了 0.06 单位，四端 spread 还是 1.532）。所以按**逐帧速度**
        // 检测这一脚、峰值保持一个短窗口，窗口关上时把峰值上报出去。
        private const float CorpseKickDetectSpeed = 1.5f;     // 逐帧速度超过它才认为"本地在推这具尸体"
        private const float CorpseKickPeakSeconds = 0.25f;    // 峰值保持窗口
        private const float CorpseKickMaxSpeed = 60f;         // 权威端接受的输入速度上限（真实踢动远低于它）
        private const float CorpseVelocityScale = 10f;        // 速度量化：0.1 单位/秒
        private const int CorpseRecordSize = 6;
        private const int CorpseMaxRecordsPerPacket = 60;
        private const int CorpseRemovalMaxPerPacket = 120;
        private const float CorpseSendInterval = 0.1f;
        private const float CorpsePositionScale = 10f;   // 0.1 单位分辨率
        private const float CorpseMotionEpsilon = 0.02f; // 位移 > 2cm 才算"在动"
        private const float CorpseClaimSeconds = 8f;     // 权威端认领自己的尸体所用的期限
        // 移除是**一次性**的消息，断流中的那一端收不到就永远留着那具尸体（计划 13.5 该行的
        // 特殊反例："演出中换层/断连/重启"）。所以移除要在窗口内重发：墓碑保留 45 秒、
        // 每 2 秒重播一次，覆盖一次自动重连（原生传输超时 8 秒 + 重新入场的握手）。
        // 接收端对同一个 id 的重复移除是幂等的（找不到就跳过），重播不会造成二次销毁。
        private const float CorpseRemovalTombstoneSeconds = 45f;
        private const float CorpseRemovalResendPeriod = 2f;

        private sealed class CorpseRemoval
        {
            public ushort entityId;
            public float firstSentAt;
        }

        private sealed class CorpseClaim
        {
            public ushort entityId;
            public Vector2 at;
            public float expireAt;
        }

        // 权威端：尸体实例 -> 实体 id
        private readonly Dictionary<int, ushort> corpseEntityByInstance = new Dictionary<int, ushort>();
        private readonly List<CorpseClaim> corpseClaims = new List<CorpseClaim>();
        private readonly Dictionary<int, GameObject> corpseBoundObjects = new Dictionary<int, GameObject>();
        private readonly List<ushort> corpseRemovals = new List<ushort>();
        private readonly List<int> corpseRemoveScratch = new List<int>();
        private readonly List<CorpseRemoval> corpseRemovalJournal = new List<CorpseRemoval>();
        private readonly List<ushort> corpseRemoveIdScratch = new List<ushort>();
        private readonly Dictionary<int, Vector2> corpseLastSample = new Dictionary<int, Vector2>();
        private readonly List<GameObject> corpseScan = new List<GameObject>();
        private readonly HashSet<int> corpseScanInstances = new HashSet<int>();
        private static readonly FieldInfo CorpseDebrisPosition = typeof(DebrisObject).GetField(
            "m_currentPosition", BindingFlags.Instance | BindingFlags.NonPublic);
        // 客户端：实体 id -> 本端那具副本
        private readonly Dictionary<int, GameObject> corpseFollowers = new Dictionary<int, GameObject>();
        // 权威端：实体 id -> 已绑定的那一具（踢动输入要按实体 id 找回对象）
        private readonly Dictionary<int, GameObject> corpseObjectByEntity = new Dictionary<int, GameObject>();
        // 客户端上行：跟随体最后一次被权威端对齐到的位置/时刻，以及最近一次上报的时刻
        private readonly Dictionary<int, Vector2> corpseFollowerAligned = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseFollowerAlignedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> corpseFollowerReportedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, Vector2> corpseFollowerLastPos = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, Vector2> corpseKickPeak = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseKickPeakUntil = new Dictionary<int, float>();
        private readonly List<int> corpseKickScratch = new List<int>();
        // 权威端：实体 id -> 最近一次施加的输入（同一个速度在重报间隔内的重复上报只施加一次；
        // 实测 `r1-20260917-210842-264`：三个客户端各报 2 次 = 6 次，全部照施加就是两次冲量）
        private readonly Dictionary<int, Vector2> corpseKickLastApplied = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseKickLastAppliedAt = new Dictionary<int, float>();
        // #412：`CorpseObject == null` 的敌人在死亡演出期的位置采样（按线上实体 id，不是实例）。
        private readonly Dictionary<ushort, Vector2> corpseDyingLastSample = new Dictionary<ushort, Vector2>();

        private float corpseSendTimer;
        private float corpseRemovalResendTimer;
        private long corpseClaimsBound, corpseSamplesSent, corpseRecordsSent, corpseRecordsReceived,
            corpseFollowersMoved, corpseFollowMissing, corpseSamplesSkipped,
            corpseRemovalsSent, corpseRemovalsReceived, corpseFollowersRemoved, corpseRemovalsResent,
            corpseKicksReported, corpseKicksReceived, corpseKicksApplied, corpseKicksDeduped,
            corpseDyingSamplesSent, corpseDyingSamplesApplied;

        // 权威端在装配死亡描述时调用（策略为 CorpseAuthoritative 的那一具）。
        private void NoteCorpseClaim(ushort entityId, Vector2 at)
        {
            if (corpseObjectByEntity.ContainsKey(entityId)) return;
            RememberNativeCorpseOwner(entityId);
            for (int i = corpseClaims.Count - 1; i >= 0; i--)
                if (corpseClaims[i].entityId == entityId) corpseClaims.RemoveAt(i);
            CorpseClaim claim = new CorpseClaim();
            claim.entityId = entityId;
            claim.at = at;
            claim.expireAt = Time.unscaledTime + CorpseClaimSeconds;
            corpseClaims.Add(claim);
        }

        // 客户端建出真尸体时调用（`BuildNativeCorpse`），按死亡描述里的实体 id 登记。
        private void RegisterCorpseFollower(int entityId, GameObject corpse)
        {
            if (corpse == null || entityId < 0 || entityId > ushort.MaxValue) return;
            corpseFollowers[entityId] = corpse;
            // 上报的基准是"权威端对齐到的位置"：注册时先拿建出来的位置当基准（它本来就照权威端的
            // 死亡位置建）。否则**从未收到过采样的那具**（权威端一直静止、一条运动采样都没发过）
            // 会因为没有基准而永远不上报——实测 `r1-20260917-211040-786` 正是这么红的：
            // A 停在 125.906，客户端被自己踢到 127.38，四端 spread=1.494，一条上报都没有。
            corpseFollowerAligned[entityId] = corpse.transform.position;
            corpseFollowerAlignedAt[entityId] = Time.unscaledTime;
            RegisterGullOutroReplica(entityId, corpse);
        }

        private void ReleaseCorpseFollowers()
        {
            corpseFollowers.Clear();
            corpseLastSample.Clear();
            corpseFollowerAligned.Clear();
            corpseFollowerAlignedAt.Clear();
            corpseFollowerReportedAt.Clear();
            corpseFollowerLastPos.Clear();
            corpseKickPeak.Clear();
            corpseKickPeakUntil.Clear();
        }

        // 楼层/会话级清理：换层、断连、重开之后，本端的尸体同步状态（权威端的认领与绑定、
        // 待发/墓碑的移除、客户端的跟随者）都不该跟着进新楼层。计划 13.5 该行的特殊反例
        // （"演出中换层/断连/重启"）要的就是这里没有残留。
        private void ResetCorpseState(string reason)
        {
            ResetNativeCorpseCapture();
            ClearGullOutro();
            corpseClaims.Clear();
            corpseEntityByInstance.Clear();
            corpseBoundObjects.Clear();
            corpseObjectByEntity.Clear();
            corpseKickLastApplied.Clear();
            corpseKickLastAppliedAt.Clear();
            corpseRemovals.Clear();
            corpseRemovalJournal.Clear();
            corpseRemovalResendTimer = 0f;
            // 扫描缓存也是本模块自己的状态：换层之后旧层的引用不该留在里面（实测 `r1-20260917-202836-153`：
            // A 端的扫描缓存里还留着一个已销毁的尸体引用，六个容器里只有它没被清）。
            corpseScan.Clear();
            corpseScanInstances.Clear();
            corpseDyingLastSample.Clear();
            ReleaseCorpseFollowers();
            LogBoth("corpse sync state reset (" + reason + ")");
        }

        private void TickCorpseSync(float dt)
        {
            PruneNativeCorpseOwners();
            if (!sessionStarted)
            {
                if (corpseClaims.Count > 0 || corpseEntityByInstance.Count > 0 || corpseBoundObjects.Count > 0
                    || corpseFollowers.Count > 0 || corpseRemovals.Count > 0 || corpseRemovalJournal.Count > 0)
                    ResetCorpseState("session not started");
                return;
            }
            if (!hosting)
            {
                // 客户端：把本地被踢动的那些跟随体上报给权威端（见 `MsgCorpseKick` 的说明）。
                TickCorpseKickReports(dt);
                return;
            }
            corpseSendTimer += dt;
            bool corpseDue = corpseSendTimer >= CorpseSendInterval;
            // #412：正在演死亡剪辑的本体每帧都在被击退推动（实测 die 帧之间单帧位移约 1 单位），
            // 而尸体通道是 10 Hz —— 那样每一帧都会有最多一个采样间隔的残差。这一路单独每帧发，
            // 仍复用同一条记录格式与同一条包，只是不受 `CorpseSendInterval` 节流。
            if (!corpseDue)
            {
                SendDyingBodyPositions();
                return;
            }
            corpseSendTimer = 0f;
            if (corpseClaims.Count > 0 || corpseBoundObjects.Count > 0) FillCorpseScan();
            // 认领：把刚出现的、位置对得上的那一具绑到实体 id 上（一具只绑一次）。
            if (corpseClaims.Count > 0)
            {
                for (int c = corpseClaims.Count - 1; c >= 0; c--)
                {
                    CorpseClaim claim = corpseClaims[c];
                    if (Time.unscaledTime > claim.expireAt) { corpseClaims.RemoveAt(c); continue; }
                    if (nativeCorpseOwners.ContainsKey(claim.entityId)) continue;
                    for (int i = 0; i < corpseScan.Count; i++)
                    {
                        GameObject go = corpseScan[i];
                        int instance = go.GetInstanceID();
                        if (corpseEntityByInstance.ContainsKey(instance)) continue;
                        DebrisObject debris = go.GetComponent<DebrisObject>();
                        if (debris == null || !debris.IsCorpse) continue;
                        if (((Vector2)go.transform.position - claim.at).sqrMagnitude > 1f) continue;
                        corpseEntityByInstance[instance] = claim.entityId;
                        corpseBoundObjects[instance] = go;
                        corpseObjectByEntity[claim.entityId] = go;
                        RegisterGullOutroSource(claim.entityId, go);
                        corpseClaims.RemoveAt(c);
                        corpseClaimsBound++;
                        break;
                    }
                }
            }
            // 移除：绑定的那一具"没了"（被销毁，或被移出注册表）就排队一条移除发给其余端。
            if (corpseBoundObjects.Count > 0)
            {
                corpseRemoveScratch.Clear();
                foreach (KeyValuePair<int, GameObject> kv in corpseBoundObjects)
                {
                    bool gone = kv.Value == null || !corpseScanInstances.Contains(kv.Key);
                    if (gone) corpseRemoveScratch.Add(kv.Key);
                }
                for (int i = 0; i < corpseRemoveScratch.Count; i++)
                {
                    int instance = corpseRemoveScratch[i];
                    ushort entityId;
                    if (corpseEntityByInstance.TryGetValue(instance, out entityId))
                    {
                        corpseRemovals.Add(entityId);
                        corpseObjectByEntity.Remove(entityId);
                        bool known = false;
                        for (int j = 0; j < corpseRemovalJournal.Count; j++)
                            if (corpseRemovalJournal[j].entityId == entityId) { known = true; break; }
                        if (!known)
                        {
                            CorpseRemoval tombstone = new CorpseRemoval();
                            tombstone.entityId = entityId;
                            tombstone.firstSentAt = Time.unscaledTime;
                            corpseRemovalJournal.Add(tombstone);
                        }
                        corpseEntityByInstance.Remove(instance);
                    }
                    corpseBoundObjects.Remove(instance);
                    corpseLastSample.Remove(instance);
                }
            }
            SendDyingBodyPositions();
            SendCorpseRemovals();
            corpseRemovalResendTimer += CorpseSendInterval;
            if (corpseRemovalResendTimer >= CorpseRemovalResendPeriod)
            {
                corpseRemovalResendTimer = 0f;
                ResendCorpseRemovals();
            }

            // 受接收端上限（CorpseMaxRecordsPerPacket = 60）与负载预算共同约束，(byte)count 恒 <= 60。
            int maxRecords = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / CorpseRecordSize), CorpseMaxRecordsPerPacket);
            byte[] packet = null;
            int count = 0;
            try
            {
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject go = corpses[i];
                    if (go == null) continue;
                    int instance = go.GetInstanceID();
                    ushort entityId;
                    if (!corpseEntityByInstance.TryGetValue(instance, out entityId)) continue;
                    Vector2 at = go.transform.position;
                    Vector2 last;
                    bool moved = !corpseLastSample.TryGetValue(instance, out last)
                        || (at - last).sqrMagnitude > CorpseMotionEpsilon * CorpseMotionEpsilon;
                    if (!moved) { corpseSamplesSkipped++; continue; }
                    if (packet == null) packet = NewCorpseStatePacket();
                    if (count >= maxRecords)
                    {
                        packet[6] = (byte)count;
                        if (BroadcastWorldPacket(ResizeCorpsePacket(packet, count))) corpseRecordsSent += count;
                        maxRecords = -1; // 标记：本 tick 已满一包，剩下的下个 tick 继续
                        packet = null;
                        count = 0;
                        break;
                    }
                    int off = 8 + count * CorpseRecordSize;
                    Array.Copy(BitConverter.GetBytes(entityId), 0, packet, off, 2);
                    Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(at.x)), 0, packet, off + 2, 2);
                    Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(at.y)), 0, packet, off + 4, 2);
                    corpseLastSample[instance] = at;
                    count++;
                    corpseSamplesSent++;
                }
            }
            catch (Exception) { }
            if (packet != null && count > 0)
            {
                packet[6] = (byte)count;
                if (BroadcastWorldPacket(ResizeCorpsePacket(packet, count))) corpseRecordsSent += count;
            }
        }

        // #412：`CorpseObject == null` 的敌人（bundle 里 261 具中有 113 具）原生根本不建尸体，
        // 可见的那具就是**正在演死亡剪辑的 AIActor 本体**，而主机在 `IsDead` 之后仍继续写它的
        // 击退位移（实测 die 帧 0→7 走 x +2.187 / y +4.875）。客机那具副本在移除包之后已离开
        // `enemyStates`，0x10 被墓碑丢弃，这条位移没有任何通道。
        // 复用尸体通道的位置记录（按实体 id 跟随权威端那一具），记录格式与包头都不变；
        // 只发没有尸体认领的那些，有真尸体的仍由 `TickCorpseSync` 那段负责。
        // 单独每帧调用：这一路的速度远高于尸体（单帧约 1 单位），10 Hz 不够。
        // #412：`CorpseObject == null` 的敌人（bundle 里 261 具中有 113 具）原生根本不建尸体，
        // 可见的那具就是**正在演死亡剪辑的 AIActor 本体**，而主机在 `IsDead` 之后仍继续写它的
        // 击退位移（实测 die 帧 0→7 走 x +2.187 / y +4.875）。客机那具副本在移除包之后已离开
        // `enemyStates`，0x10 被墓碑丢弃，这条位移没有任何通道。
        // 复用尸体通道的位置记录（按实体 id 跟随权威端那一具），记录格式与包头都不变；
        // 只发没有尸体认领的那些，有真尸体的仍由 `TickCorpseSync` 那段负责。
        // 单独每帧调用：这一路的速度远高于尸体（单帧约 1 单位），10 Hz 不够。
        private void SendDyingBodyPositions()
        {
            byte[] packet = null;
            int count = 0;
            // 受接收端上限（CorpseMaxRecordsPerPacket = 60）与负载预算共同约束，(byte)count 恒 <= 60。
            int maxRecords = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / CorpseRecordSize), CorpseMaxRecordsPerPacket);
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
            {
                AIActor dying = pair.Value != null ? pair.Value.actor : null;
                if (dying == null || dying.transform == null) continue;
                if (corpseObjectByEntity.ContainsKey(pair.Key)) continue;
                ushort dyingId = pair.Key;
                Vector2 at = dying.transform.position;
                Vector2 last;
                bool moved = !corpseDyingLastSample.TryGetValue(dyingId, out last)
                    || (at - last).sqrMagnitude > CorpseMotionEpsilon * CorpseMotionEpsilon;
                if (!moved) continue;
                if (packet == null || count >= maxRecords)
                {
                    if (packet != null && count > 0)
                    {
                        packet[6] = (byte)count;
                        if (BroadcastWorldPacket(ResizeCorpsePacket(packet, count))) corpseRecordsSent += count;
                    }
                    packet = NewCorpseStatePacket();
                    count = 0;
                }
                int off = 8 + count * CorpseRecordSize;
                Array.Copy(BitConverter.GetBytes(dyingId), 0, packet, off, 2);
                Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(at.x)), 0, packet, off + 2, 2);
                Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(at.y)), 0, packet, off + 4, 2);
                corpseDyingLastSample[dyingId] = at;
                count++;
                corpseDyingSamplesSent++;
            }
            if (packet != null && count > 0)
            {
                packet[6] = (byte)count;
                if (BroadcastWorldPacket(ResizeCorpsePacket(packet, count))) corpseRecordsSent += count;
            }
        }

        private void FillCorpseScan()
        {
            corpseScan.Clear();
            corpseScanInstances.Clear();
            try
            {
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                for (int i = 0; i < corpses.Count; i++)
                    if (corpses[i] != null)
                    {
                        corpseScan.Add(corpses[i]);
                        corpseScanInstances.Add(corpses[i].GetInstanceID());
                    }
            }
            catch (Exception) { }
        }

        // 移除是一张小包：count 个 2 字节的实体 id。
        private void SendCorpseRemovals()
        {
            if (corpseRemovals.Count == 0) return;
            corpseRemovalsSent += SendCorpseRemovalIds(corpseRemovals);
            corpseRemovals.Clear();
        }

        // 墓碑窗口内的重播：断流中漏掉移除的那一端，恢复之后靠这里补上（幂等，重复无害）。
        private void ResendCorpseRemovals()
        {
            if (corpseRemovalJournal.Count == 0) return;
            float now = Time.unscaledTime;
            corpseRemoveIdScratch.Clear();
            for (int i = corpseRemovalJournal.Count - 1; i >= 0; i--)
            {
                if (now - corpseRemovalJournal[i].firstSentAt > CorpseRemovalTombstoneSeconds)
                {
                    corpseRemovalJournal.RemoveAt(i);
                    continue;
                }
                corpseRemoveIdScratch.Add(corpseRemovalJournal[i].entityId);
            }
            if (corpseRemoveIdScratch.Count == 0) return;
            corpseRemovalsResent += SendCorpseRemovalIds(corpseRemoveIdScratch);
        }

        private int SendCorpseRemovalIds(List<ushort> ids)
        {
            // 受接收端上限（CorpseRemovalMaxPerPacket = 120）与负载预算共同约束，(byte)count 恒 <= 120（不会发生 byte 截断）。
            int maxRecords = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / 2), CorpseRemovalMaxPerPacket);
            int start = 0;
            int total = 0;
            while (start < ids.Count)
            {
                int count = Math.Min(maxRecords, ids.Count - start);
                byte[] packet = new byte[8 + 2 * count];
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
                packet[4] = MsgCorpseRemove;
                packet[6] = (byte)count;
                packet[7] = ProtocolRevision;
                for (int i = 0; i < count; i++)
                    Array.Copy(BitConverter.GetBytes(ids[start + i]), 0, packet, 8 + 2 * i, 2);
                BroadcastWorldPacket(packet);
                total += count;
                start += count;
            }
            return total;
        }

        private void HandleCorpseRemove(byte[] data)        {
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                int off = 8 + 2 * i;
                if (off + 2 > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                corpseRemovalsReceived++;
                GameObject corpse;
                if (!corpseFollowers.TryGetValue(entityId, out corpse)) continue;
                corpseFollowers.Remove(entityId);
                if (corpse == null) continue;
                try
                {
                    StaticReferenceManager.AllCorpses.Remove(corpse);
                    if (!SpawnManager.Despawn(corpse)) UnityEngine.Object.Destroy(corpse);
                    corpseFollowersRemoved++;
                }
                catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
        }

        private static byte[] NewCorpseStatePacket()
        {
            int capacity = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / CorpseRecordSize), CorpseMaxRecordsPerPacket);
            byte[] packet = new byte[8 + capacity * CorpseRecordSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = MsgCorpseState;
            packet[7] = ProtocolRevision;
            return packet;
        }

        private static byte[] ResizeCorpsePacket(byte[] packet, int count)
        {
            if (packet.Length == 8 + count * CorpseRecordSize) return packet;
            byte[] exact = new byte[8 + count * CorpseRecordSize];
            Array.Copy(packet, 0, exact, 0, exact.Length);
            return exact;
        }

        // 补射方向：0.01 单位一档（方向向量本身是单位级，±320 足够覆盖一屏内的敌人）。
        private static short QuantiseCorpseDirection(float value)
        {
            int scaled = Mathf.RoundToInt(value * 100f);
            return (short)Mathf.Clamp(scaled, -32000, 32000);
        }

        private static short QuantiseCorpsePosition(float value)
        {
            int scaled = Mathf.RoundToInt(value * CorpsePositionScale);
            return (short)Mathf.Clamp(scaled, -32000, 32000);
        }

        // 接收端：把这一具硬跟随到权威位置，并清零它自己的速度（本地物理不许和权威打架）。
        private void HandleCorpseState(byte[] data)
        {
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                int off = 8 + i * CorpseRecordSize;
                if (off + CorpseRecordSize > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                float x = BitConverter.ToInt16(data, off + 2) / CorpsePositionScale;
                float y = BitConverter.ToInt16(data, off + 4) / CorpsePositionScale;
                corpseRecordsReceived++;
                GameObject corpse;
                if (!corpseFollowers.TryGetValue(entityId, out corpse) || corpse == null)
                {
                    // #412：没有尸体对象的敌人在死亡演出期也发这条记录，落点是那具还在演 `die`
                    // 的副本本体（客机 `NoteEnemyVfxDying` 已把它登记在 `enemyVfxDying`）。
                    AIActor dying = EnemyVfxDyingBodyFor((ushort)entityId);
                    if (dying != null && dying.transform != null)
                    {
                        try
                        {
                            dying.transform.position = new Vector3(x, y, dying.transform.position.z);
                            corpseDyingSamplesApplied++;
                        }
                        catch (Exception) { }
                    }
                    else corpseFollowMissing++;
                    continue;
                }
                try
                {
                    Vector3 target = new Vector3(x, y, corpse.transform.position.z);
                    if ((corpse.transform.position - target).sqrMagnitude > 1e-6f)
                    {
                        corpse.transform.position = target;
                        corpseFollowersMoved++;
                    }
                    DebrisObject debris = corpse.GetComponent<DebrisObject>();
                    if (debris != null)
                    {
                        Vector3 current = debris.UnadjustedDebrisPosition;
                        CorpseDebrisPosition.SetValue(debris, new Vector3(x, y - current.z, current.z));
                        debris.ClearVelocity();
                        if (debris.specRigidbody != null) debris.specRigidbody.Reinitialize();
                    }
                }
                catch (Exception) { }
                // 记下"权威端对齐到的位置/时刻"：客户端踢动上报就是拿本地位置和这里比
                // （权威端在动的时候会持续发采样，本地偏差会被这里的对齐不断清掉）。
                corpseFollowerAligned[entityId] = new Vector2(x, y);
                corpseFollowerAlignedAt[entityId] = Time.unscaledTime;
            }
        }

        // 客户端：跟随体被本地推动（踢/吃/爆都是一次原生冲量）时把速度上报权威端。
        // 只在"权威端最近没发采样"（说明权威那份是静止的，本地这一脚才是真实交互）且
        // 本地偏离最后一次对齐位置超过阈值时上报；同一具两次上报之间有最小间隔。
        private void TickCorpseKickReports(float dt)
        {
            if (corpseFollowers.Count == 0 || !HasManualPeer) return;
            float now = Time.unscaledTime;
            float step = Mathf.Max(dt, 1e-4f);
            corpseKickScratch.Clear();
            foreach (KeyValuePair<int, GameObject> kv in corpseFollowers)
            {
                if (kv.Value == null) { corpseKickScratch.Add(kv.Key); continue; }
                Vector2 at = kv.Value.transform.position;
                Vector2 lastPos;
                bool had = corpseFollowerLastPos.TryGetValue(kv.Key, out lastPos);
                corpseFollowerLastPos[kv.Key] = at;
                if (!had) continue;
                float alignedAt;
                if (!corpseFollowerAlignedAt.TryGetValue(kv.Key, out alignedAt)) continue;
                bool quiet = now - alignedAt >= CorpseKickQuietSeconds;
                Vector2 live = (at - lastPos) / step;
                if (quiet && live.magnitude >= CorpseKickDetectSpeed)
                {
                    // 峰值保持：这一脚真正发生的那几帧里取最大的速度（同一窗口内不重复更新更小的值）。
                    Vector2 peak;
                    float until;
                    corpseKickPeak.TryGetValue(kv.Key, out peak);
                    corpseKickPeakUntil.TryGetValue(kv.Key, out until);
                    if (now >= until || live.sqrMagnitude > peak.sqrMagnitude)
                    {
                        corpseKickPeak[kv.Key] = live;
                        corpseKickPeakUntil[kv.Key] = now + CorpseKickPeakSeconds;
                    }
                    continue;
                }
                Vector2 held;
                float heldUntil;
                corpseKickPeak.TryGetValue(kv.Key, out held);
                corpseKickPeakUntil.TryGetValue(kv.Key, out heldUntil);
                if (held.sqrMagnitude > 0f && now >= heldUntil)
                {
                    corpseKickPeak.Remove(kv.Key);
                    corpseKickPeakUntil.Remove(kv.Key);
                    corpseFollowerReportedAt[kv.Key] = now;
                    if (SendCorpseKick(kv.Key, held)) corpseKicksReported++;
                    continue;
                }
                // 慢速/持续推动的兜底：本地偏离基准超过阈值且权威端安静时，按等效速度上报一次；
                // 同一具在 `CorpseKickRepeatSeconds` 内不重复（权威端那边还有一层同样的去重）。
                Vector2 aligned;
                if (!quiet || !corpseFollowerAligned.TryGetValue(kv.Key, out aligned)) continue;
                if ((at - aligned).sqrMagnitude < CorpseKickReportEpsilon * CorpseKickReportEpsilon) continue;
                float lastReport;
                if (corpseFollowerReportedAt.TryGetValue(kv.Key, out lastReport)
                    && now - lastReport < CorpseKickRepeatSeconds) continue;
                corpseFollowerReportedAt[kv.Key] = now;
                if (SendCorpseKick(kv.Key, (at - aligned) * (1f / Mathf.Max(0.05f, now - alignedAt))))
                    corpseKicksReported++;
            }
            for (int i = 0; i < corpseKickScratch.Count; i++)
            {
                int dead = corpseKickScratch[i];
                corpseFollowers.Remove(dead);
                corpseFollowerAligned.Remove(dead);
                corpseFollowerAlignedAt.Remove(dead);
                corpseFollowerReportedAt.Remove(dead);
                corpseFollowerLastPos.Remove(dead);
                corpseKickPeak.Remove(dead);
                corpseKickPeakUntil.Remove(dead);
            }
        }

        private bool SendCorpseKick(int entityId, Vector2 velocity)
        {
            float speed = velocity.magnitude;
            if (speed < 0.05f) return false;
            if (speed > CorpseKickMaxSpeed) velocity = velocity * (CorpseKickMaxSpeed / speed);
            byte[] packet = new byte[8 + CorpseKickRecordSize];
            try
            {
                Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
                packet[4] = MsgCorpseKick;
                packet[5] = mySlot;
                packet[6] = 1;
                packet[7] = ProtocolRevision;
                Array.Copy(BitConverter.GetBytes((ushort)entityId), 0, packet, 8, 2);
                Array.Copy(BitConverter.GetBytes(QuantiseCorpseVelocity(velocity.x)), 0, packet, 10, 2);
                Array.Copy(BitConverter.GetBytes(QuantiseCorpseVelocity(velocity.y)), 0, packet, 12, 2);
                byte[] wrapped = WrapWorldPacket(packet);
                if (wrapped == null) return false;
                SendTo(wrapped, manualPeer);
                return true;
            }
            catch (Exception) { return false; }
        }

        // 权威端：把客户端上报的那一脚用**同一个原生入口**施加到自己那一份尸体上；之后
        // 既有的运动采样（`MsgCorpseState`）会把结果带回所有端，四端因此收敛到同一位置。
        private void HandleCorpseKick(byte[] data)
        {
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                int off = 8 + i * CorpseKickRecordSize;
                if (off + CorpseKickRecordSize > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                Vector2 velocity = new Vector2(
                    BitConverter.ToInt16(data, off + 2) / CorpseVelocityScale,
                    BitConverter.ToInt16(data, off + 4) / CorpseVelocityScale);
                corpseKicksReceived++;
                if (!IsFinite(velocity.x) || !IsFinite(velocity.y) || velocity.sqrMagnitude < 0.0025f) continue;
                float speed = velocity.magnitude;
                if (speed > CorpseKickMaxSpeed) velocity = velocity * (CorpseKickMaxSpeed / speed);
                GameObject corpse;
                if (!corpseObjectByEntity.TryGetValue(entityId, out corpse) || corpse == null) continue;
                Vector2 lastVelocity;
                float lastAt;
                if (corpseKickLastApplied.TryGetValue(entityId, out lastVelocity)
                    && corpseKickLastAppliedAt.TryGetValue(entityId, out lastAt)
                    && Time.unscaledTime - lastAt < CorpseKickRepeatSeconds
                    && (lastVelocity - velocity).sqrMagnitude < 0.25f)
                {
                    corpseKicksDeduped++;
                    continue;
                }
                DebrisObject debris = corpse.GetComponent<DebrisObject>();
                if (debris == null) continue;
                try
                {
                    debris.ApplyVelocity(velocity);
                    corpseKickLastApplied[entityId] = velocity;
                    corpseKickLastAppliedAt[entityId] = Time.unscaledTime;
                    corpseKicksApplied++;
                }
                catch (Exception) { }
            }
        }

        private static short QuantiseCorpseVelocity(float value)
        {
            int scaled = Mathf.RoundToInt(value * CorpseVelocityScale);
            return (short)Mathf.Clamp(scaled, -32000, 32000);
        }

        private string DescribeCorpseSync()
        {
            return "corpse[claims=" + corpseClaimsBound + ":samples=" + corpseSamplesSent
                + ":sent=" + corpseRecordsSent + ":got=" + corpseRecordsReceived
                + ":moved=" + corpseFollowersMoved + ":missing=" + corpseFollowMissing
                + ":still=" + corpseSamplesSkipped + ":rmSent=" + corpseRemovalsSent
                + ":rmGot=" + corpseRemovalsReceived + ":rmDone=" + corpseFollowersRemoved
                + ":rmResent=" + corpseRemovalsResent + ":rmOpen=" + corpseRemovalJournal.Count
                + ":kickSent=" + corpseKicksReported + ":kickGot=" + corpseKicksReceived
                + ":kickDone=" + corpseKicksApplied + ":kickDup=" + corpseKicksDeduped + "]";
        }
    }
}
