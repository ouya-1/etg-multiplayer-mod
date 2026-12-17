using System;
using System.Collections.Generic;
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
    //   * 每 0.1 秒把运动采样及停稳后的两次补发打包成
    //     `(ushort entityId, short x, short y)`（位置按 0.1 单位量化），按接收端独立推进；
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
        // 同一次推动只选峰值或慢速兜底之一；收到权威位置后旧峰值作废。
        private const byte MsgCorpseKick = 0x89;
        private const int CorpseKickRecordSize = 6;
        // 402 原有形状不变：空 0x89 是新客户端声明，旧主机会直接忽略。仅对声明过的
        // 连接发 [5]=1 的 0x87：首条为 (floor u16, sample u32)，余下最多 59 条位置。
        private const byte CorpseSequencedState = 1;
        // Extra empty offer: old 402 hosts ignore a slot with the high bit set. Only
        // an opted-in link sees 0x81 (sequenced) or 0x82 (one queried position).
        private const byte CorpseEchoOffer = 0x80;
        private const byte CorpseEchoState = CorpseEchoOffer | CorpseSequencedState;
        private const byte CorpseQueryAnswer = 0x82;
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
        private static readonly int CorpseStateSendLimit = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / CorpseRecordSize), CorpseMaxRecordsPerPacket);
        private static readonly int CorpseRemovalSendLimit = Math.Min(Math.Max(1, (WireProtocol.MaxInnerPayload - 8) / 2), CorpseRemovalMaxPerPacket);
        private const float CorpseSendInterval = 0.1f;
        private const int CorpseSettleRepeats = 2;
        // 跨过死亡描述符宽限期 (1.5s) 和演出上限 (6s)，不跨楼层/会话。
        private const float PendingCorpseSeconds = 8f;
        private const float CorpsePositionScale = 10f;   // 0.1 单位分辨率
        private const float CorpseMotionEpsilon = 0.02f; // 位移 > 2cm 才算"在动"
        private const float CorpseClaimSeconds = 8f;     // 权威端认领自己的尸体所用的期限
        // 移除是**一次性**的消息，断流中的那一端收不到就永远留着那具尸体（计划 13.5 该行的
        // 特殊反例："演出中换层/断连/重启"）。所以移除要在窗口内重发：墓碑保留 45 秒、
        // 每 2 秒重播一次，覆盖一次自动重连（原生传输超时 8 秒 + 重新入场的握手）。
        // 接收端对同一个 id 的重复移除是幂等的（找不到就跳过），重播不会造成二次销毁。
        private const float CorpseRemovalTombstoneSeconds = 45f;
        private const float CorpseRemovalResendPeriod = 2f;

        private sealed class CorpsesState
        {
            internal readonly byte[] corpseOfferPacket = new byte[8];
            internal readonly byte[] corpseQueryPacket = new byte[8 + 3 * CorpseKickRecordSize];
            internal bool corpseCanEcho;
            internal uint corpseQuerySequence;
            internal int corpseOffersLeft = 1;
            internal float corpseOfferAt;
            internal bool corpseLegacySeen;
            internal uint corpseSampleSequence;

            internal readonly List<ushort> corpseRemovals = new List<ushort>();
            internal readonly List<int> corpseRemoveScratch = new List<int>();
            internal readonly List<CorpseRemoval> corpseRemovalJournal = new List<CorpseRemoval>();
            internal readonly List<ushort> corpseRemoveIdScratch = new List<ushort>();
            internal readonly byte[][] corpseStatePacketScratch = new byte[CorpseStateSendLimit + 1][];
            internal readonly byte[][] corpseRemovalPacketScratch = new byte[CorpseRemovalSendLimit + 1][];
            internal readonly byte[] corpseKickPacketScratch = new byte[8 + CorpseKickRecordSize];
            internal readonly CorpseSample[] corpseBatch = new CorpseSample[CorpseStateSendLimit];
            internal readonly HashSet<int> corpseScanInstances = new HashSet<int>();
            internal readonly List<int> corpseKickScratch = new List<int>();

            internal float corpseSendTimer;
            internal float corpseRemovalResendTimer;
            internal long corpseSamplesSent, corpseRecordsSent, corpseRecordsReceived,
                corpseFollowersMoved, corpseFollowMissing, corpseSamplesSkipped,
                corpseRemovalsSent, corpseRemovalsReceived, corpseFollowersRemoved, corpseRemovalsResent,
                corpseDyingSamplesSent;
        }

        private readonly CorpsesState corpsesState = new CorpsesState();

        private sealed class CorpseRemoval
        {
            public ushort entityId;
            public float firstSentAt;
        }

        private struct CorpseClaim
        {
            public ushort entityId;
            public Vector2 at;
            public float expireAt;
        }

        // 权威端：尸体实例 -> 实体 id
        private readonly Dictionary<int, ushort> corpseEntityByInstance = new Dictionary<int, ushort>();
        private readonly List<CorpseClaim> corpseClaims = new List<CorpseClaim>();
        private readonly Dictionary<int, GameObject> corpseBoundObjects = new Dictionary<int, GameObject>();
        private struct CorpseSample
        {
            public readonly ushort id;
            public readonly Vector2 at;
            public readonly short x, y;
            public readonly bool dying;
            public int repeats;

            public CorpseSample(ushort id, Vector2 at, bool dying)
            {
                this.id = id;
                this.at = at;
                x = QuantiseCorpsePosition(at.x);
                y = QuantiseCorpsePosition(at.y);
                this.dying = dying;
                repeats = CorpseSettleRepeats;
            }
        }

        private sealed class CorpseDelivery
        {
            public uint binding, generation;
            public bool sequenced, echo;
            public readonly Dictionary<ushort, CorpseSample> last = new Dictionary<ushort, CorpseSample>();
            public readonly Dictionary<ushort, uint> queries = new Dictionary<ushort, uint>();
            public readonly List<CorpseKickEvent> kicks = new List<CorpseKickEvent>();

            public bool DuplicateKick(ushort id, uint motion, float now)
            {
                bool duplicate = false;
                for (int i = kicks.Count - 1; i >= 0; i--)
                {
                    CorpseKickEvent prior = kicks[i];
                    if (now - prior.at >= CorpseKickRepeatSeconds)
                    {
                        kicks[i] = kicks[kicks.Count - 1];
                        kicks.RemoveAt(kicks.Count - 1);
                    }
                    else if (prior.id == id && prior.motion == motion) duplicate = true;
                }
                return duplicate;
            }

            public void Reset()
            {
                last.Clear();
                queries.Clear();
                kicks.Clear();
                sequenced = echo = false;
            }
        }
        private readonly CorpseDelivery[] corpseDeliveries = new CorpseDelivery[MaxPeers + 1];
        private readonly List<CorpseSample> corpsePositions = new List<CorpseSample>();
        private struct CorpseCandidate
        {
            public GameObject body;
            public Vector2 at;
            public int instance, next;
        }
        private readonly List<CorpseCandidate> corpseScan = new List<CorpseCandidate>();
        private readonly Dictionary<long, int> corpseBuckets = new Dictionary<long, int>();
        private struct CorpseFollower
        {
            public GameObject body;
            public DebrisObject debris;
        }
        // 客户端：实体 id -> 本端那具副本
        private readonly Dictionary<int, CorpseFollower> corpseFollowers = new Dictionary<int, CorpseFollower>();
        private struct PendingCorpsePosition
        {
            public ushort floor;
            public Vector2 at;
            public float until;
            public bool dyingAligned;
        }
        private readonly Dictionary<int, PendingCorpsePosition> pendingCorpsePositions =
            new Dictionary<int, PendingCorpsePosition>();
        // 水位属于本层实体，不跟待用位置一起过期，也不随死亡演出交给真尸体而丢失。
        private struct CorpseStamp
        {
            public ushort floor;
            public uint sequence;
        }
        private readonly Dictionary<int, CorpseStamp> corpseStamps = new Dictionary<int, CorpseStamp>();
        // A matching query echo at the unchanged position is the only confirmation.
        private struct CorpseRefresh
        {
            public Vector2 at;
            public float due;
            public uint query;
            public bool legacyQueried;

            public CorpseRefresh(Vector2 at)
            {
                this.at = at;
                due = Time.unscaledTime + CorpseKickRepeatSeconds;
                query = 0;
                legacyQueried = false;
            }
        }
        private readonly Dictionary<int, CorpseRefresh> corpseRefreshAt = new Dictionary<int, CorpseRefresh>();
        // 权威端：实体 id -> 已绑定的那一具（踢动输入要按实体 id 找回对象）
        private readonly Dictionary<int, GameObject> corpseObjectByEntity = new Dictionary<int, GameObject>();
        // 慢速位移从上次对齐或成功上报的位置起算；静默时间只认权威对齐。
        private readonly Dictionary<int, Vector2> corpseKickOrigin = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseFollowerAlignedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, float> corpseFollowerReportedAt = new Dictionary<int, float>();
        private readonly Dictionary<int, Vector2> corpseFollowerLastPos = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, Vector2> corpseKickPeak = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, float> corpseKickPeakUntil = new Dictionary<int, float>();
        // 402 has no kick nonce. Compare exact wire motion and entity within a single
        // origin's repeat window, not approximate velocity across unrelated players.
        private struct CorpseKickEvent
        {
            public ushort id;
            public uint motion;
            public float at;
        }

        // Lifetime diagnostic: floor/session cleanup retires bindings, not their count.
        private sealed class CorpseClaimBindingCounterCore
        {
            private long completedCorpseClaimBindings;
            public long Bound { get { return completedCorpseClaimBindings; } }
            public void RecordSuccessfulBinding() { completedCorpseClaimBindings++; }
        }

        private readonly CorpseClaimBindingCounterCore corpseClaimBindingCounter = new CorpseClaimBindingCounterCore();
        private long corpseClaimsBound { get { return corpseClaimBindingCounter.Bound; } }
        private long corpseKicksReported, corpseKicksReceived, corpseKicksApplied,
            corpseKicksDeduped, corpseDyingSamplesApplied;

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
            CorpseFollower follower = new CorpseFollower { body = corpse, debris = corpse.GetComponent<DebrisObject>() };
            corpseFollowers[entityId] = follower;
            corpseFollowerReportedAt.Remove(entityId);
            corpseRefreshAt.Remove(entityId);
            PendingCorpsePosition pending;
            if (ReadPendingCorpsePosition(entityId, out pending))
            {
                pendingCorpsePositions.Remove(entityId);
                AlignCorpseFollower(entityId, follower, pending.at);
            }
            else SetCorpseKickBaseline(entityId, corpse.transform.position);
            RegisterGullOutroReplica(entityId, corpse);
        }

        private void ReleaseCorpseFollowers()
        {
            corpseFollowers.Clear();
            pendingCorpsePositions.Clear();
            corpseStamps.Clear();
            corpseRefreshAt.Clear();
            corpsesState.corpseOffersLeft = 1;
            corpsesState.corpseOfferAt = 0f;
            corpsesState.corpseLegacySeen = corpsesState.corpseCanEcho = false;
            corpsesState.corpseKickScratch.Clear();
            corpseKickOrigin.Clear();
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
            corpseBuckets.Clear();
            corpsesState.corpseRemovals.Clear();
            corpsesState.corpseRemovalJournal.Clear();
            corpsesState.corpseRemovalResendTimer = 0f;
            // 扫描缓存也是本模块自己的状态：换层之后旧层的引用不该留在里面（实测 `r1-20260917-202836-153`：
            // A 端的扫描缓存里还留着一个已销毁的尸体引用，六个容器里只有它没被清）。
            corpseScan.Clear();
            corpsesState.corpseScanInstances.Clear();
            corpsePositions.Clear();
            corpsesState.corpseSendTimer = 0f;
            for (int slot = 1; slot < corpseDeliveries.Length; slot++)
            {
                CorpseDelivery delivery = corpseDeliveries[slot];
                if (delivery != null) delivery.Reset();
            }
            ReleaseCorpseFollowers();
            LogBoth("corpse sync state reset (" + reason + ")");
        }

        private void TickCorpseSync(float dt)
        {
            PruneNativeCorpseOwners();
            if (!sessionStarted)
            {
                if (corpseClaims.Count > 0 || corpseEntityByInstance.Count > 0 || corpseBoundObjects.Count > 0
                    || corpseFollowers.Count > 0 || pendingCorpsePositions.Count > 0 || corpsePositions.Count > 0
                    || corpsesState.corpseRemovals.Count > 0 || corpsesState.corpseRemovalJournal.Count > 0 || corpseStamps.Count > 0
                    || corpsesState.corpseLegacySeen || corpsesState.corpseOffersLeft != 1)
                    ResetCorpseState("session not started");
                return;
            }
            if (!hosting)
            {
                // 首次声明可能被恢复闸门挡住或在途中丢失。见到旧格式时再有限补发，旧主机不常驻轮询。
                if (corpsesState.corpseOffersLeft > 0 && Time.unscaledTime >= corpsesState.corpseOfferAt && HasManualPeer
                    && mySlot != 0 && LocalOriginBinding() != 0u)
                {
                    corpsesState.corpseOfferAt = Time.unscaledTime + CorpseKickRepeatSeconds;
                    if (SendCorpseInput(corpsesState.corpseOfferPacket, 0, 0, 0))
                    {
                        corpsesState.corpseOffersLeft--;
                        SendCorpseInput(corpsesState.corpseOfferPacket, 0, 0, 0, true);
                    }
                }
                // 手动演出和等待描述符的身体不一定经过普通的死亡剪辑入口。
                if (pendingCorpsePositions.Count != 0)
                {
                    corpsesState.corpseKickScratch.Clear();
                    foreach (KeyValuePair<int, PendingCorpsePosition> pair in pendingCorpsePositions)
                        if (!pair.Value.dyingAligned || Time.unscaledTime >= pair.Value.until
                            || pair.Value.floor != CurrentWorldFloor()) corpsesState.corpseKickScratch.Add(pair.Key);
                    for (int i = 0; i < corpsesState.corpseKickScratch.Count; i++)
                        ReplayPendingDyingPosition(corpsesState.corpseKickScratch[i]);
                }
                TickCorpseKickReports(dt);
                return;
            }
            corpsesState.corpseSendTimer += dt;
            bool corpseDue = corpsesState.corpseSendTimer >= CorpseSendInterval;
            // #412：演死亡剪辑的身体每帧采样，真正的尸体与静止补发维持 10 Hz。
            if (!corpseDue)
            {
                SendCorpsePositions(false);
                return;
            }
            corpsesState.corpseSendTimer = 0f;
            if (corpseClaims.Count > 0 || corpseBoundObjects.Count > 0) FillCorpseScan();
            // 认领：把刚出现的、位置对得上的那一具绑到实体 id 上（一具只绑一次）。
            if (corpseClaims.Count > 0)
            {
                for (int c = corpseClaims.Count - 1; c >= 0; c--)
                {
                    CorpseClaim claim = corpseClaims[c];
                    if (Time.unscaledTime > claim.expireAt) { corpseClaims.RemoveAt(c); continue; }
                    if (nativeCorpseOwners.ContainsKey(claim.entityId)) continue;
                    int index = TakeCorpseCandidate(claim.at);
                    if (index < 0) continue;
                    CorpseCandidate match = corpseScan[index];
                    corpseEntityByInstance[match.instance] = claim.entityId;
                    corpseBoundObjects[match.instance] = match.body;
                    corpseObjectByEntity[claim.entityId] = match.body;
                    RegisterGullOutroSource(claim.entityId, match.body);
                    corpseClaims.RemoveAt(c);
                    corpseClaimBindingCounter.RecordSuccessfulBinding();
                }
            }
            // 移除：绑定的那一具"没了"（被销毁，或被移出注册表）就排队一条移除发给其余端。
            if (corpseBoundObjects.Count > 0)
            {
                corpsesState.corpseRemoveScratch.Clear();
                foreach (KeyValuePair<int, GameObject> kv in corpseBoundObjects)
                {
                    bool gone = kv.Value == null || !corpsesState.corpseScanInstances.Contains(kv.Key);
                    if (gone) corpsesState.corpseRemoveScratch.Add(kv.Key);
                }
                for (int i = 0; i < corpsesState.corpseRemoveScratch.Count; i++)
                {
                    int instance = corpsesState.corpseRemoveScratch[i];
                    ushort entityId;
                    if (corpseEntityByInstance.TryGetValue(instance, out entityId))
                    {
                        corpsesState.corpseRemovals.Add(entityId);
                        corpseObjectByEntity.Remove(entityId);
                        for (int slot = 1; slot < corpseDeliveries.Length; slot++)
                        {
                            var delivery = corpseDeliveries[slot];
                            if (delivery == null) continue;
                            delivery.last.Remove(entityId);
                            delivery.queries.Remove(entityId);
                            for (int k = delivery.kicks.Count - 1; k >= 0; k--)
                                if (delivery.kicks[k].id == entityId) delivery.kicks.RemoveAt(k);
                        }
                        bool known = false;
                        for (int j = 0; j < corpsesState.corpseRemovalJournal.Count; j++)
                            if (corpsesState.corpseRemovalJournal[j].entityId == entityId) { known = true; break; }
                        if (!known)
                        {
                            CorpseRemoval tombstone = new CorpseRemoval();
                            tombstone.entityId = entityId;
                            tombstone.firstSentAt = Time.unscaledTime;
                            corpsesState.corpseRemovalJournal.Add(tombstone);
                        }
                        corpseEntityByInstance.Remove(instance);
                    }
                    corpseBoundObjects.Remove(instance);
                }
            }
            SendCorpseRemovals();
            corpsesState.corpseRemovalResendTimer += CorpseSendInterval;
            if (corpsesState.corpseRemovalResendTimer >= CorpseRemovalResendPeriod)
            {
                corpsesState.corpseRemovalResendTimer = 0f;
                ResendCorpseRemovals();
            }

            SendCorpsePositions(true);
        }

        private CorpseDelivery CorpseDeliveryFor(Peer peer)
        {
            int slot = peer.assignedSlot;
            CorpseDelivery delivery = corpseDeliveries[slot];
            if (delivery == null) delivery = corpseDeliveries[slot] = new CorpseDelivery();
            if (delivery.binding != peer.originBinding || delivery.generation != peer.connectionGeneration)
            {
                delivery.Reset();
                delivery.binding = peer.originBinding;
                delivery.generation = peer.connectionGeneration;
            }
            return delivery;
        }

        private void SendCorpsePositions(bool corpseDue)
        {
            if ((enemyVfxDying.Count == 0 && (!corpseDue || corpseBoundObjects.Count == 0))
                || !TransportReady || (gunSoulReset != null && gunSoulReset.worldStarted
                    && gunSoulReset.frame.phase < 3)) return;

            // 同一帧只读一次原生位置。已交给真尸体的 id 不再从死亡剪辑取样。
            corpsePositions.Clear();
            foreach (KeyValuePair<ushort, EnemyVfxDyingBody> pair in enemyVfxDying)
            {
                AIActor dying = pair.Value != null ? pair.Value.actor : null;
                if (dying == null || dying.transform == null || corpseObjectByEntity.ContainsKey(pair.Key)) continue;
                corpsePositions.Add(new CorpseSample(pair.Key, dying.transform.position, true));
            }
            if (corpseDue && corpseBoundObjects.Count != 0)
            {
                for (int i = 0; i < corpseScan.Count; i++)
                {
                    CorpseCandidate sample = corpseScan[i];
                    ushort id;
                    if (sample.body != null && corpseEntityByInstance.TryGetValue(sample.instance, out id))
                        corpsePositions.Add(new CorpseSample(id, sample.at, false));
                }
            }
            if (corpsePositions.Count == 0) return;
            unchecked { corpsesState.corpseSampleSequence++; }

            // BroadcastWorldPacket 的 true 也可能只是进了合批队列。按实际投递结果提交，
            // 使慢端可以单独重试，不让已停稳的其它端反复被对齐、无法上报本地踢动。
            foreach (KeyValuePair<PeerHandle, Peer> pair in peers)
            {
                Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot > MaxPeers || peer.lastRx >= PeerTimeout || !PeerSendable(pair.Key)) continue;
                CorpseDelivery delivery = CorpseDeliveryFor(peer);
                int limit = delivery.sequenced ? CorpseStateSendLimit - 1 : CorpseStateSendLimit;
                int count = 0;
                for (int i = 0; i < corpsePositions.Count; i++)
                {
                    CorpseSample sample = corpsePositions[i];
                    // Sample on the normal authority tick, not from the cached pre-query value.
                    uint query;
                    if (delivery.queries.TryGetValue(sample.id, out query))
                    {
                        if (count != 0) SendCorpseStatePacket(count, pair.Key, delivery);
                        count = 0;
                        corpsesState.corpseBatch[0] = sample;
                        SendCorpseStatePacket(1, pair.Key, delivery, query);
                        continue;
                    }
                    CorpseSample last;
                    if (delivery.last.TryGetValue(sample.id, out last) && last.dying == sample.dying
                        && last.x == sample.x && last.y == sample.y
                        && (sample.at - last.at).sqrMagnitude <= CorpseMotionEpsilon * CorpseMotionEpsilon)
                    {
                        if (!corpseDue || last.repeats == 0) { corpsesState.corpseSamplesSkipped++; continue; }
                        sample.repeats = last.repeats - 1;
                    }
                    corpsesState.corpseBatch[count++] = sample;
                    if (count == limit)
                    {
                        SendCorpseStatePacket(count, pair.Key, delivery);
                        count = 0;
                    }
                }
                if (count != 0) SendCorpseStatePacket(count, pair.Key, delivery);
            }
        }

        private static long CorpseCell(int x, int y)
        {
            // Int64 hashes its halves with XOR. Mix one axis so diagonal cells
            // do not all collide; odd multiplication keeps the packed key unique.
            return ((long)unchecked(x * 397) << 32) | unchecked((uint)y);
        }

        private void FillCorpseScan()
        {
            corpseScan.Clear();
            corpsesState.corpseScanInstances.Clear();
            corpseBuckets.Clear();
            try
            {
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject go = corpses[i];
                    if (go == null) continue;
                    int instance = go.GetInstanceID();
                    if (!corpsesState.corpseScanInstances.Add(instance)) continue;
                    try
                    {
                        if (!corpseEntityByInstance.ContainsKey(instance))
                        {
                            if (corpseClaims.Count == 0) continue;
                            DebrisObject debris = go.GetComponent<DebrisObject>();
                            if (debris == null || !debris.IsCorpse) continue;
                        }
                        corpseScan.Add(new CorpseCandidate { body = go, instance = instance, at = go.transform.position });
                    }
                    catch (Exception) { } // An invalid component must not truncate the removal scan.
                }
            }
            catch (Exception) { }
            if (corpseClaims.Count == 0) return;
            // Prepend in reverse so each bucket retains native registry order.
            for (int i = corpseScan.Count - 1; i >= 0; i--)
            {
                CorpseCandidate item = corpseScan[i];
                if (corpseEntityByInstance.ContainsKey(item.instance)) continue;
                long key = CorpseCell((int)Math.Floor(item.at.x), (int)Math.Floor(item.at.y));
                if (!corpseBuckets.TryGetValue(key, out item.next)) item.next = -1;
                corpseScan[i] = item;
                corpseBuckets[key] = i;
            }
        }

        private int TakeCorpseCandidate(Vector2 at)
        {
            int x = (int)Math.Floor(at.x), y = (int)Math.Floor(at.y);
            int best = corpseScan.Count, previous = -1;
            long cell = 0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    long key = CorpseCell(x + dx, y + dy);
                    int i, prev = -1;
                    if (!corpseBuckets.TryGetValue(key, out i)) continue;
                    while (i >= 0 && i < best)
                    {
                        CorpseCandidate item = corpseScan[i];
                        if ((item.at - at).sqrMagnitude <= 1f && item.body != null)
                        {
                            best = i;
                            previous = prev;
                            cell = key;
                            break;
                        }
                        prev = i;
                        i = item.next;
                    }
                }
            if (best == corpseScan.Count) return -1;
            // Unlink immediately, even for a pile of bodies in one cell.
            if (previous < 0) corpseBuckets[cell] = corpseScan[best].next;
            else
            {
                CorpseCandidate prev = corpseScan[previous];
                prev.next = corpseScan[best].next;
                corpseScan[previous] = prev;
            }
            return best;
        }

        // 移除是一张小包：count 个 2 字节的实体 id。
        private void SendCorpseRemovals()
        {
            if (corpsesState.corpseRemovals.Count == 0) return;
            corpsesState.corpseRemovalsSent += SendCorpseRemovalIds(corpsesState.corpseRemovals);
            corpsesState.corpseRemovals.Clear();
        }

        // 墓碑窗口内的重播：断流中漏掉移除的那一端，恢复之后靠这里补上（幂等，重复无害）。
        private void ResendCorpseRemovals()
        {
            if (corpsesState.corpseRemovalJournal.Count == 0) return;
            float now = Time.unscaledTime;
            corpsesState.corpseRemoveIdScratch.Clear();
            for (int i = corpsesState.corpseRemovalJournal.Count - 1; i >= 0; i--)
            {
                if (now - corpsesState.corpseRemovalJournal[i].firstSentAt > CorpseRemovalTombstoneSeconds)
                {
                    corpsesState.corpseRemovalJournal.RemoveAt(i);
                    continue;
                }
                corpsesState.corpseRemoveIdScratch.Add(corpsesState.corpseRemovalJournal[i].entityId);
            }
            if (corpsesState.corpseRemoveIdScratch.Count == 0) return;
            corpsesState.corpseRemovalsResent += SendCorpseRemovalIds(corpsesState.corpseRemoveIdScratch);
        }

        private int SendCorpseRemovalIds(List<ushort> ids)
        {
            // 受接收端上限（CorpseRemovalMaxPerPacket = 120）与负载预算共同约束，(byte)count 恒 <= 120（不会发生 byte 截断）。
            int start = 0;
            int total = 0;
            while (start < ids.Count)
            {
                int count = Math.Min(CorpseRemovalSendLimit, ids.Count - start);
                byte[] packet = corpsesState.corpseRemovalPacketScratch[count];
                if (packet == null)
                {
                    packet = corpsesState.corpseRemovalPacketScratch[count] = new byte[8 + 2 * count];
                    ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                    packet[4] = MsgCorpseRemove;
                    packet[6] = (byte)count;
                    packet[7] = ProtocolRevision;
                }
                for (int i = 0; i < count; i++)
                    ProjectileWire.WriteUInt16(packet, 8 + 2 * i, ids[start + i]);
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
                corpsesState.corpseRemovalsReceived++;
                pendingCorpsePositions.Remove(entityId);
                CorpseFollower follower;
                if (!corpseFollowers.TryGetValue(entityId, out follower)) continue;
                GameObject corpse = follower.body;
                ForgetCorpseFollower(entityId);
                if (corpse == null) continue;
                try
                {
                    StaticReferenceManager.AllCorpses.Remove(corpse);
                    if (!SpawnManager.Despawn(corpse)) UnityEngine.Object.Destroy(corpse);
                    corpsesState.corpseFollowersRemoved++;
                }
                catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
        }

        private void SendCorpseStatePacket(int count, PeerHandle target, CorpseDelivery delivery, uint query = 0)
        {
            int records = query != 0 ? 3 : delivery.sequenced ? count + 1 : count;
            byte[] packet = corpsesState.corpseStatePacketScratch[records];
            if (packet == null)
            {
                packet = corpsesState.corpseStatePacketScratch[records] = new byte[8 + records * CorpseRecordSize];
                ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                packet[4] = MsgCorpseState;
                packet[6] = (byte)records;
                packet[7] = ProtocolRevision;
            }
            packet[5] = query != 0 ? CorpseQueryAnswer : delivery.echo ? CorpseEchoState
                : delivery.sequenced ? CorpseSequencedState : (byte)0;
            int start = 8;
            if (delivery.sequenced)
            {
                ProjectileWire.WriteUInt16(packet, start, CurrentWorldFloor());
                ProjectileWire.WriteUInt32(packet, start + 2, corpsesState.corpseSampleSequence);
                start += CorpseRecordSize;
                if (query != 0)
                {
                    ProjectileWire.WriteUInt16(packet, start, corpsesState.corpseBatch[0].id);
                    ProjectileWire.WriteUInt32(packet, start + 2, query);
                    start += CorpseRecordSize;
                }
            }
            for (int i = 0; i < count; i++)
            {
                int off = start + i * CorpseRecordSize;
                CorpseSample sample = corpsesState.corpseBatch[i];
                ProjectileWire.WriteUInt16(packet, off, sample.id);
                ProjectileWire.WriteUInt16(packet, off + 2, unchecked((ushort)sample.x));
                ProjectileWire.WriteUInt16(packet, off + 4, unchecked((ushort)sample.y));
            }
            SendResult result = TrySendWorldPacketToPeer(packet, target);
            if (result != SendResult.Sent && result != SendResult.BufferConsumed) return;
            if (query != 0) delivery.queries.Remove(corpsesState.corpseBatch[0].id);
            for (int i = 0; i < count; i++)
            {
                CorpseSample sample = corpsesState.corpseBatch[i];
                delivery.last[sample.id] = sample;
                if (sample.dying) corpsesState.corpseDyingSamplesSent++;
                else corpsesState.corpseSamplesSent++;
            }
            corpsesState.corpseRecordsSent += count;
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
            ushort floor = CurrentWorldFloor();
            bool answer = data[5] == CorpseQueryAnswer;
            bool sequenced = data[5] == CorpseSequencedState || data[5] == CorpseEchoState || answer;
            uint sequence = 0, query = 0;
            if (sequenced)
            {
                if (count < 2 || BitConverter.ToUInt16(data, 8) != floor) return;
                sequence = BitConverter.ToUInt32(data, 10);
                if (answer)
                {
                    if (count != 3 || BitConverter.ToUInt16(data, 14) != BitConverter.ToUInt16(data, 20)) return;
                    query = BitConverter.ToUInt32(data, 16);
                    if (query == 0) return;
                }
                if (answer || data[5] == CorpseEchoState) corpsesState.corpseCanEcho = true;
                corpsesState.corpseOffersLeft = 0;
                corpsesState.corpseLegacySeen = false;
            }
            else
            {
                if (data[5] != 0 || count == 0) return;
                if (!corpsesState.corpseLegacySeen) corpsesState.corpseOffersLeft = 3;
                corpsesState.corpseLegacySeen = true;
            }
            for (int i = answer ? 2 : sequenced ? 1 : 0; i < count; i++)
            {
                int off = 8 + i * CorpseRecordSize;
                if (off + CorpseRecordSize > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                CorpseStamp last;
                if (corpseStamps.TryGetValue(entityId, out last) && last.floor == floor
                    && (!sequenced || unchecked((int)(sequence - last.sequence)) <= 0)) continue;
                if (sequenced) corpseStamps[entityId] = new CorpseStamp { floor = floor, sequence = sequence };
                float x = BitConverter.ToInt16(data, off + 2) / CorpsePositionScale;
                float y = BitConverter.ToInt16(data, off + 4) / CorpsePositionScale;
                corpsesState.corpseRecordsReceived++;
                Vector2 at = new Vector2(x, y);
                CorpseFollower follower;
                if (corpseFollowers.TryGetValue(entityId, out follower) && follower.body != null)
                {
                    AlignCorpseFollower(entityId, follower, at, query);
                    continue;
                }
                // 只留位置值，不留借来的包。
                // 死亡中本体已经对齐也要保留到建尸体：原生 Trigger 会再赋初速。
                bool applied = AlignDyingCorpse(entityId, at);
                if (!applied) corpsesState.corpseFollowMissing++;
                pendingCorpsePositions[entityId] = new PendingCorpsePosition {
                    floor = floor, at = at, until = Time.unscaledTime + PendingCorpseSeconds,
                    dyingAligned = applied };
            }
        }

        private bool ReadPendingCorpsePosition(int id, out PendingCorpsePosition pending)
        {
            if (!pendingCorpsePositions.TryGetValue(id, out pending)) return false;
            if (pending.floor == CurrentWorldFloor() && Time.unscaledTime < pending.until) return true;
            pendingCorpsePositions.Remove(id);
            return false;
        }

        private void ReplayPendingDyingPosition(int id)
        {
            PendingCorpsePosition pending;
            if (!ReadPendingCorpsePosition(id, out pending) || pending.dyingAligned) return;
            if (AlignDyingCorpse(id, pending.at))
            {
                pending.dyingAligned = true;
                pendingCorpsePositions[id] = pending;
            }
        }

        private bool AlignDyingCorpse(int id, Vector2 at)
        {
            AIActor dying = EnemyVfxDyingBodyFor((ushort)id);
            if (dying == null || dying.transform == null) return false;
            try
            {
                dying.transform.position = new Vector3(at.x, at.y, dying.transform.position.z);
                corpseDyingSamplesApplied++;
                return true;
            }
            catch (Exception) { return false; }
        }

        private void AlignCorpseFollower(int entityId, CorpseFollower follower, Vector2 at, uint query = 0)
        {
            try
            {
                GameObject corpse = follower.body;
                Vector3 target = new Vector3(at.x, at.y, corpse.transform.position.z);
                if ((corpse.transform.position - target).sqrMagnitude > 1e-6f)
                {
                    corpse.transform.position = target;
                    corpsesState.corpseFollowersMoved++;
                }
                DebrisObject debris = follower.debris;
                if (debris != null)
                {
                    Vector3 current = debris.UnadjustedDebrisPosition;
                    debris.m_currentPosition = new Vector3(at.x, at.y - current.z, current.z);
                    debris.ClearVelocity();
                    if (debris.specRigidbody != null) debris.specRigidbody.Reinitialize();
                }
            }
            catch (Exception) { }
            // 中途样本照常清速、对齐，但位置变化要重新等静默；相同坐标的补发不推迟查询。
            CorpseRefresh refresh;
            if (corpseRefreshAt.TryGetValue(entityId, out refresh))
            {
                if (refresh.at.x != at.x || refresh.at.y != at.y)
                    corpseRefreshAt[entityId] = new CorpseRefresh(at);
                // A pre-echo 402 peer only understands the old zero-velocity request.
                // Preserve its quiet-position heuristic, never use it after opt-in.
                else if (corpsesState.corpseCanEcho ? query != 0 && refresh.query == query : refresh.legacyQueried)
                    corpseRefreshAt.Remove(entityId);
            }
            SetCorpseKickBaseline(entityId, at);
        }

        private void SetCorpseKickBaseline(int id, Vector2 at)
        {
            corpseKickOrigin[id] = at;
            corpseFollowerAlignedAt[id] = Time.unscaledTime;
            corpseFollowerLastPos[id] = at;
            corpseKickPeak.Remove(id);
            corpseKickPeakUntil.Remove(id);
        }

        private void ForgetCorpseFollower(int id)
        {
            corpseFollowers.Remove(id);
            corpseRefreshAt.Remove(id);
            corpseKickOrigin.Remove(id);
            corpseFollowerAlignedAt.Remove(id);
            corpseFollowerReportedAt.Remove(id);
            corpseFollowerLastPos.Remove(id);
            corpseKickPeak.Remove(id);
            corpseKickPeakUntil.Remove(id);
        }

        // 客户端：跟随体被本地推动（踢/吃/爆都是一次原生冲量）时把速度上报权威端。
        // 只在权威端安静时上报；同一具两次上报之间有最小间隔。
        private void TickCorpseKickReports(float dt)
        {
            if (corpseFollowers.Count == 0 || !HasManualPeer) return;
            float now = Time.unscaledTime;
            float step = Mathf.Max(dt, 1e-4f);
            corpsesState.corpseKickScratch.Clear();
            foreach (KeyValuePair<int, CorpseFollower> kv in corpseFollowers)
            {
                if (kv.Value.body == null) { corpsesState.corpseKickScratch.Add(kv.Key); continue; }
                // Sent 不是回执。只问当前位置，不重放已经可能施加的冲量。
                CorpseRefresh refresh;
                bool refreshing = corpseRefreshAt.TryGetValue(kv.Key, out refresh);
                if (refreshing && now >= refresh.due)
                {
                    // 即使长帧跨过整个重试窗口，恢复时也至少发出这次查询。
                    if (corpsesState.corpseCanEcho)
                    {
                        unchecked { if (++corpsesState.corpseQuerySequence == 0) corpsesState.corpseQuerySequence++; }
                        // Carry the nonce in two extra entity fields. Every velocity stays
                        // zero, so even a pre-extension receiver cannot replay an impulse.
                        ProjectileWire.WriteUInt16(corpsesState.corpseQueryPacket, 14, unchecked((ushort)corpsesState.corpseQuerySequence));
                        ProjectileWire.WriteUInt16(corpsesState.corpseQueryPacket, 20, (ushort)(corpsesState.corpseQuerySequence >> 16));
                        if (SendCorpseInput(corpsesState.corpseQueryPacket, kv.Key, 0, 0, true))
                            refresh.query = corpsesState.corpseQuerySequence;
                    }
                    else
                    {
                        // Retry a lost upgrade alongside the original 402 query.
                        SendCorpseInput(corpsesState.corpseOfferPacket, 0, 0, 0, true);
                        refresh.legacyQueried |= SendCorpseInput(corpsesState.corpseKickPacketScratch, kv.Key, 0, 0);
                    }
                    if (now - corpseFollowerReportedAt[kv.Key] >= PendingCorpseSeconds)
                        corpseRefreshAt.Remove(kv.Key);
                    else
                    {
                        refresh.due = now + CorpseKickRepeatSeconds;
                        corpseRefreshAt[kv.Key] = refresh;
                    }
                }
                Vector2 at = kv.Value.body.transform.position;
                Vector2 lastPos;
                bool had = corpseFollowerLastPos.TryGetValue(kv.Key, out lastPos);
                corpseFollowerLastPos[kv.Key] = at;
                if (!had) continue;
                float alignedAt;
                if (!corpseFollowerAlignedAt.TryGetValue(kv.Key, out alignedAt)) continue;
                if (now - alignedAt < CorpseKickQuietSeconds) continue;
                Vector2 live = (at - lastPos) / step;
                if (live.magnitude >= CorpseKickDetectSpeed)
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
                // 同一脚只有一个出口。持峰期间不走慢速兜底，两条路径共用静默和重报闸门。
                Vector2 report;
                bool hasPeak = corpseKickPeak.TryGetValue(kv.Key, out report);
                if (hasPeak && now < corpseKickPeakUntil[kv.Key]) continue;
                float lastReport;
                if (corpseFollowerReportedAt.TryGetValue(kv.Key, out lastReport)
                    && now - lastReport < CorpseKickRepeatSeconds) continue;
                if (!hasPeak)
                {
                    Vector2 origin;
                    if (!corpseKickOrigin.TryGetValue(kv.Key, out origin)
                        || (at - origin).sqrMagnitude < CorpseKickReportEpsilon * CorpseKickReportEpsilon) continue;
                    report = (at - origin) * (1f / Mathf.Max(0.05f, now - Mathf.Max(alignedAt, lastReport)));
                }
                corpseFollowerReportedAt[kv.Key] = now;
                if (SendCorpseKick(kv.Key, report))
                {
                    corpseKicksReported++;
                    corpseRefreshAt[kv.Key] = new CorpseRefresh(refreshing ? refresh.at : corpseKickOrigin[kv.Key]);
                    // 即使回程对齐迟到，已经上报过的同一段位移也不能再折成第二脚。
                    corpseKickOrigin[kv.Key] = at;
                    if (hasPeak)
                    {
                        corpseKickPeak.Remove(kv.Key);
                        corpseKickPeakUntil.Remove(kv.Key);
                    }
                }
            }
            for (int i = 0; i < corpsesState.corpseKickScratch.Count; i++)
                ForgetCorpseFollower(corpsesState.corpseKickScratch[i]);
        }

        private bool SendCorpseKick(int entityId, Vector2 velocity)
        {
            float speed = velocity.magnitude;
            if (speed < 0.05f) return false;
            if (speed > CorpseKickMaxSpeed) velocity = velocity * (CorpseKickMaxSpeed / speed);
            return SendCorpseInput(corpsesState.corpseKickPacketScratch, entityId,
                QuantiseCorpseVelocity(velocity.x), QuantiseCorpseVelocity(velocity.y));
        }

        private bool SendCorpseInput(byte[] packet, int entityId, short vx, short vy, bool echo = false)
        {
            try
            {
                ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                packet[4] = MsgCorpseKick;
                packet[5] = echo ? (byte)(mySlot | CorpseEchoOffer) : mySlot;
                packet[6] = (byte)((packet.Length - 8) / CorpseKickRecordSize);
                packet[7] = ProtocolRevision;
                if (packet[6] != 0)
                {
                    ProjectileWire.WriteUInt16(packet, 8, (ushort)entityId);
                    ProjectileWire.WriteUInt16(packet, 10, unchecked((ushort)vx));
                    ProjectileWire.WriteUInt16(packet, 12, unchecked((ushort)vy));
                }
                SendResult result = TrySendWorldPacketToPeer(packet, manualPeer);
                return result == SendResult.Sent || result == SendResult.BufferConsumed;
            }
            catch (Exception) { return false; }
        }

        // 权威端：把客户端上报的那一脚用**同一个原生入口**施加到自己那一份尸体上；之后
        // 既有的运动采样（`MsgCorpseState`）会把结果带回所有端，四端因此收敛到同一位置。
        private void HandleCorpseKick(byte[] data, Peer sender = null)
        {
            // The client-only dispatcher's one-argument route has no authenticated source.
            if (!hosting || sender == null || data == null || data.Length < 8
                || sender.assignedSlot <= 0 || sender.assignedSlot > MaxPeers
                || (data[5] & ~CorpseEchoOffer) != sender.assignedSlot
                || currentEnvelopeBinding == 0u || currentEnvelopeBinding != sender.originBinding
                || data.Length != 8 + data[6] * CorpseKickRecordSize) return;
            int count = data[6];
            CorpseDelivery delivery = CorpseDeliveryFor(sender);
            // 只给该连接补发。零速度在旧主机上也没有原生副作用，不能当作能力声明。
            bool echo = (data[5] & CorpseEchoOffer) != 0;
            if (echo || count == 0 || (count == 1 && BitConverter.ToUInt32(data, 10) == 0))
            {
                uint query = 0;
                if (echo && count != 0)
                {
                    if (count != 3 || BitConverter.ToUInt32(data, 10) != 0
                        || BitConverter.ToUInt32(data, 16) != 0 || BitConverter.ToUInt32(data, 22) != 0) return;
                    query = (uint)BitConverter.ToUInt16(data, 14) | ((uint)BitConverter.ToUInt16(data, 20) << 16);
                    if (query == 0) return;
                }
                if ((echo && !delivery.echo) || (count == 0 && !delivery.sequenced))
                {
                    delivery.echo |= echo;
                    delivery.sequenced = true;
                    delivery.last.Clear();
                }
                if (query != 0)
                {
                    ushort id = BitConverter.ToUInt16(data, 8);
                    if (corpseObjectByEntity.ContainsKey(id)) delivery.queries[id] = query;
                }
                else if (count == 1) delivery.last.Remove(BitConverter.ToUInt16(data, 8));
                return;
            }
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
                uint motion = BitConverter.ToUInt32(data, off + 2);
                if (delivery.DuplicateKick((ushort)entityId, motion, Time.unscaledTime))
                {
                    corpseKicksDeduped++;
                    continue;
                }
                DebrisObject debris = corpse.GetComponent<DebrisObject>();
                if (debris == null) continue;
                try
                {
                    debris.ApplyVelocity(velocity);
                    delivery.kicks.Add(new CorpseKickEvent { id = (ushort)entityId, motion = motion, at = Time.unscaledTime });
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
            return "corpse[claims=" + corpseClaimsBound + ":samples=" + corpsesState.corpseSamplesSent
                + ":sent=" + corpsesState.corpseRecordsSent + ":got=" + corpsesState.corpseRecordsReceived
                + ":moved=" + corpsesState.corpseFollowersMoved + ":missing=" + corpsesState.corpseFollowMissing
                + ":still=" + corpsesState.corpseSamplesSkipped + ":rmSent=" + corpsesState.corpseRemovalsSent
                + ":rmGot=" + corpsesState.corpseRemovalsReceived + ":rmDone=" + corpsesState.corpseFollowersRemoved
                + ":rmResent=" + corpsesState.corpseRemovalsResent + ":rmOpen=" + corpsesState.corpseRemovalJournal.Count
                + ":kickSent=" + corpseKicksReported + ":kickGot=" + corpseKicksReceived
                + ":kickDone=" + corpseKicksApplied + ":kickDup=" + corpseKicksDeduped + "]";
        }
    }
}
