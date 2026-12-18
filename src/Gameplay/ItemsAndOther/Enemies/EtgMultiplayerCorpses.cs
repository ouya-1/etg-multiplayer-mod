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
    internal sealed class CorpseReplication
    {
        private readonly EtgMultiplayerPlugin.CorpsePort port;
        internal CorpseReplication(EtgMultiplayerPlugin.CorpsePort port) { this.port = port; }

        internal void AddDying(ushort id, AIActor dying)
        {
            if (dying == null || dying.transform == null || port.corpseObjectByEntity.ContainsKey(id)) return;
            port.corpsePositions.Add(new EtgMultiplayerPlugin.CorpseSample(id, dying.transform.position, true));
        }

        // 权威端在装配死亡描述时调用（策略为 CorpseAuthoritative 的那一具）。
        internal void NoteCorpseClaim(ushort entityId, Vector2 at)
        {
            if (port.corpseObjectByEntity.ContainsKey(entityId)) return;
            port.RememberNativeCorpseOwner(entityId);
            for (int i = port.corpseClaims.Count - 1; i >= 0; i--)
                if (port.corpseClaims[i].entityId == entityId) port.corpseClaims.RemoveAt(i);
            EtgMultiplayerPlugin.CorpseClaim claim = new EtgMultiplayerPlugin.CorpseClaim();
            claim.entityId = entityId;
            claim.at = at;
            claim.expireAt = Time.unscaledTime + EtgMultiplayerPlugin.CorpseClaimSeconds;
            port.corpseClaims.Add(claim);
        }

        // 客户端建出真尸体时调用（`BuildNativeCorpse`），按死亡描述里的实体 id 登记。
        internal void RegisterCorpseFollower(int entityId, GameObject corpse)
        {
            if (corpse == null || entityId < 0 || entityId > ushort.MaxValue) return;
            EtgMultiplayerPlugin.CorpseFollower follower = new EtgMultiplayerPlugin.CorpseFollower { body = corpse, debris = corpse.GetComponent<DebrisObject>() };
            port.corpseFollowers[entityId] = follower;
            port.corpseFollowerReportedAt.Remove(entityId);
            port.corpseRefreshAt.Remove(entityId);
            EtgMultiplayerPlugin.PendingCorpsePosition pending;
            if (ReadPendingCorpsePosition(entityId, out pending))
            {
                port.pendingCorpsePositions.Remove(entityId);
                AlignCorpseFollower(entityId, follower, pending.at);
            }
            else SetCorpseKickBaseline(entityId, corpse.transform.position);
            port.RegisterGullOutroReplica(entityId, corpse);
        }

        internal void ReleaseCorpseFollowers()
        {
            port.corpseFollowers.Clear();
            port.pendingCorpsePositions.Clear();
            port.corpseStamps.Clear();
            port.corpseRefreshAt.Clear();
            port.corpsesState.corpseOffersLeft = 1;
            port.corpsesState.corpseOfferAt = 0f;
            port.corpsesState.corpseLegacySeen = port.corpsesState.corpseCanEcho = false;
            port.corpsesState.corpseKickScratch.Clear();
            port.corpseKickOrigin.Clear();
            port.corpseFollowerAlignedAt.Clear();
            port.corpseFollowerReportedAt.Clear();
            port.corpseFollowerLastPos.Clear();
            port.corpseKickPeak.Clear();
            port.corpseKickPeakUntil.Clear();
        }

        // 楼层/会话级清理：换层、断连、重开之后，本端的尸体同步状态（权威端的认领与绑定、
        // 待发/墓碑的移除、客户端的跟随者）都不该跟着进新楼层。计划 13.5 该行的特殊反例
        // （"演出中换层/断连/重启"）要的就是这里没有残留。
        internal void ResetCorpseState(string reason)
        {
            port.ResetNativeCorpseCapture();
            port.ClearGullOutro();
            port.corpseClaims.Clear();
            port.corpseEntityByInstance.Clear();
            port.corpseBoundObjects.Clear();
            port.corpseObjectByEntity.Clear();
            port.corpseBuckets.Clear();
            port.corpsesState.corpseRemovals.Clear();
            port.corpsesState.corpseRemovalJournal.Clear();
            port.corpsesState.corpseRemovalResendTimer = 0f;
            // 扫描缓存也是本模块自己的状态：换层之后旧层的引用不该留在里面（实测 `r1-20260917-202836-153`：
            // A 端的扫描缓存里还留着一个已销毁的尸体引用，六个容器里只有它没被清）。
            port.corpseScan.Clear();
            port.corpsesState.corpseScanInstances.Clear();
            port.corpsePositions.Clear();
            port.corpsesState.corpseSendTimer = 0f;
            for (int slot = 1; slot < port.corpseDeliveries.Length; slot++)
            {
                EtgMultiplayerPlugin.CorpseDelivery delivery = port.corpseDeliveries[slot];
                if (delivery != null) delivery.Reset();
            }
            ReleaseCorpseFollowers();
            port.LogBoth("corpse sync state reset (" + reason + ")");
        }

        internal void TickCorpseSync(float dt)
        {
            port.PruneNativeCorpseOwners();
            if (!port.sessionStarted)
            {
                if (port.corpseClaims.Count > 0 || port.corpseEntityByInstance.Count > 0 || port.corpseBoundObjects.Count > 0
                    || port.corpseFollowers.Count > 0 || port.pendingCorpsePositions.Count > 0 || port.corpsePositions.Count > 0
                    || port.corpsesState.corpseRemovals.Count > 0 || port.corpsesState.corpseRemovalJournal.Count > 0 || port.corpseStamps.Count > 0
                    || port.corpsesState.corpseLegacySeen || port.corpsesState.corpseOffersLeft != 1)
                    ResetCorpseState("session not started");
                return;
            }
            if (!port.hosting)
            {
                // 首次声明可能被恢复闸门挡住或在途中丢失。见到旧格式时再有限补发，旧主机不常驻轮询。
                if (port.corpsesState.corpseOffersLeft > 0 && Time.unscaledTime >= port.corpsesState.corpseOfferAt && port.HasManualPeer
                    && port.mySlot != 0 && port.LocalOriginBinding() != 0u)
                {
                    port.corpsesState.corpseOfferAt = Time.unscaledTime + EtgMultiplayerPlugin.CorpseKickRepeatSeconds;
                    if (SendCorpseInput(port.corpsesState.corpseOfferPacket, 0, 0, 0))
                    {
                        port.corpsesState.corpseOffersLeft--;
                        SendCorpseInput(port.corpsesState.corpseOfferPacket, 0, 0, 0, true);
                    }
                }
                // 手动演出和等待描述符的身体不一定经过普通的死亡剪辑入口。
                if (port.pendingCorpsePositions.Count != 0)
                {
                    port.corpsesState.corpseKickScratch.Clear();
                    foreach (KeyValuePair<int, EtgMultiplayerPlugin.PendingCorpsePosition> pair in port.pendingCorpsePositions)
                        if (!pair.Value.dyingAligned || Time.unscaledTime >= pair.Value.until
                            || pair.Value.floor != port.CurrentWorldFloor()) port.corpsesState.corpseKickScratch.Add(pair.Key);
                    for (int i = 0; i < port.corpsesState.corpseKickScratch.Count; i++)
                        ReplayPendingDyingPosition(port.corpsesState.corpseKickScratch[i]);
                }
                TickCorpseKickReports(dt);
                return;
            }
            port.corpsesState.corpseSendTimer += dt;
            bool corpseDue = port.corpsesState.corpseSendTimer >= EtgMultiplayerPlugin.CorpseSendInterval;
            // #412：演死亡剪辑的身体每帧采样，真正的尸体与静止补发维持 10 Hz。
            if (!corpseDue)
            {
                SendCorpsePositions(false);
                return;
            }
            port.corpsesState.corpseSendTimer = 0f;
            if (port.corpseClaims.Count > 0 || port.corpseBoundObjects.Count > 0) FillCorpseScan();
            // 认领：把刚出现的、位置对得上的那一具绑到实体 id 上（一具只绑一次）。
            if (port.corpseClaims.Count > 0)
            {
                for (int c = port.corpseClaims.Count - 1; c >= 0; c--)
                {
                    EtgMultiplayerPlugin.CorpseClaim claim = port.corpseClaims[c];
                    if (Time.unscaledTime > claim.expireAt) { port.corpseClaims.RemoveAt(c); continue; }
                    if (port.HasNativeOwner(claim.entityId)) continue;
                    int index = TakeCorpseCandidate(claim.at);
                    if (index < 0) continue;
                    EtgMultiplayerPlugin.CorpseCandidate match = port.corpseScan[index];
                    port.corpseEntityByInstance[match.instance] = claim.entityId;
                    port.corpseBoundObjects[match.instance] = match.body;
                    port.corpseObjectByEntity[claim.entityId] = match.body;
                    port.RegisterGullOutroSource(claim.entityId, match.body);
                    port.corpseClaims.RemoveAt(c);
                    port.corpseClaimBindingCounter.RecordSuccessfulBinding();
                }
            }
            // 移除：绑定的那一具"没了"（被销毁，或被移出注册表）就排队一条移除发给其余端。
            if (port.corpseBoundObjects.Count > 0)
            {
                port.corpsesState.corpseRemoveScratch.Clear();
                foreach (KeyValuePair<int, GameObject> kv in port.corpseBoundObjects)
                {
                    bool gone = kv.Value == null || !port.corpsesState.corpseScanInstances.Contains(kv.Key);
                    if (gone) port.corpsesState.corpseRemoveScratch.Add(kv.Key);
                }
                for (int i = 0; i < port.corpsesState.corpseRemoveScratch.Count; i++)
                {
                    int instance = port.corpsesState.corpseRemoveScratch[i];
                    ushort entityId;
                    if (port.corpseEntityByInstance.TryGetValue(instance, out entityId))
                    {
                        port.corpsesState.corpseRemovals.Add(entityId);
                        port.corpseObjectByEntity.Remove(entityId);
                        for (int slot = 1; slot < port.corpseDeliveries.Length; slot++)
                        {
                            var delivery = port.corpseDeliveries[slot];
                            if (delivery == null) continue;
                            delivery.last.Remove(entityId);
                            delivery.queries.Remove(entityId);
                            for (int k = delivery.kicks.Count - 1; k >= 0; k--)
                                if (delivery.kicks[k].id == entityId) delivery.kicks.RemoveAt(k);
                        }
                        bool known = false;
                        for (int j = 0; j < port.corpsesState.corpseRemovalJournal.Count; j++)
                            if (port.corpsesState.corpseRemovalJournal[j].entityId == entityId) { known = true; break; }
                        if (!known)
                        {
                            EtgMultiplayerPlugin.CorpseRemoval tombstone = new EtgMultiplayerPlugin.CorpseRemoval();
                            tombstone.entityId = entityId;
                            tombstone.firstSentAt = Time.unscaledTime;
                            port.corpsesState.corpseRemovalJournal.Add(tombstone);
                        }
                        port.corpseEntityByInstance.Remove(instance);
                    }
                    port.corpseBoundObjects.Remove(instance);
                }
            }
            SendCorpseRemovals();
            port.corpsesState.corpseRemovalResendTimer += EtgMultiplayerPlugin.CorpseSendInterval;
            if (port.corpsesState.corpseRemovalResendTimer >= EtgMultiplayerPlugin.CorpseRemovalResendPeriod)
            {
                port.corpsesState.corpseRemovalResendTimer = 0f;
                ResendCorpseRemovals();
            }

            SendCorpsePositions(true);
        }

        internal EtgMultiplayerPlugin.CorpseDelivery CorpseDeliveryFor(EtgMultiplayerPlugin.Peer peer)
        {
            int slot = peer.assignedSlot;
            EtgMultiplayerPlugin.CorpseDelivery delivery = port.corpseDeliveries[slot];
            if (delivery == null) delivery = port.corpseDeliveries[slot] = new EtgMultiplayerPlugin.CorpseDelivery();
            if (delivery.binding != peer.originBinding || delivery.generation != peer.connectionGeneration)
            {
                delivery.Reset();
                delivery.binding = peer.originBinding;
                delivery.generation = peer.connectionGeneration;
            }
            return delivery;
        }

        internal void SendCorpsePositions(bool corpseDue)
        {
            if ((port.DyingEmpty && (!corpseDue || port.corpseBoundObjects.Count == 0))
                || !port.TransportReady || port.WaitingForWorld) return;

            // 同一帧只读一次原生位置。已交给真尸体的 id 不再从死亡剪辑取样。
            port.corpsePositions.Clear();
            port.CollectDying(this);
            if (corpseDue && port.corpseBoundObjects.Count != 0)
            {
                for (int i = 0; i < port.corpseScan.Count; i++)
                {
                    EtgMultiplayerPlugin.CorpseCandidate sample = port.corpseScan[i];
                    ushort id;
                    if (sample.body != null && port.corpseEntityByInstance.TryGetValue(sample.instance, out id))
                        port.corpsePositions.Add(new EtgMultiplayerPlugin.CorpseSample(id, sample.at, false));
                }
            }
            if (port.corpsePositions.Count == 0) return;
            unchecked { port.corpsesState.corpseSampleSequence++; }

            // BroadcastWorldPacket 的 true 也可能只是进了合批队列。按实际投递结果提交，
            // 使慢端可以单独重试，不让已停稳的其它端反复被对齐、无法上报本地踢动。
            foreach (KeyValuePair<PeerHandle, EtgMultiplayerPlugin.Peer> pair in port.peers)
            {
                EtgMultiplayerPlugin.Peer peer = pair.Value;
                int slot = peer.assignedSlot;
                if (slot <= 0 || slot > EtgMultiplayerPlugin.MaxPeers || peer.lastRx >= EtgMultiplayerPlugin.CorpsePort.Timeout || !port.PeerSendable(pair.Key)) continue;
                EtgMultiplayerPlugin.CorpseDelivery delivery = CorpseDeliveryFor(peer);
                int limit = delivery.sequenced ? EtgMultiplayerPlugin.CorpseStateSendLimit - 1 : EtgMultiplayerPlugin.CorpseStateSendLimit;
                int count = 0;
                for (int i = 0; i < port.corpsePositions.Count; i++)
                {
                    EtgMultiplayerPlugin.CorpseSample sample = port.corpsePositions[i];
                    // Sample on the normal authority tick, not from the cached pre-query value.
                    uint query;
                    if (delivery.queries.TryGetValue(sample.id, out query))
                    {
                        if (count != 0) SendCorpseStatePacket(count, pair.Key, delivery);
                        count = 0;
                        port.corpsesState.corpseBatch[0] = sample;
                        SendCorpseStatePacket(1, pair.Key, delivery, query);
                        continue;
                    }
                    EtgMultiplayerPlugin.CorpseSample last;
                    if (delivery.last.TryGetValue(sample.id, out last) && last.dying == sample.dying
                        && last.x == sample.x && last.y == sample.y
                        && (sample.at - last.at).sqrMagnitude <= EtgMultiplayerPlugin.CorpseMotionEpsilon * EtgMultiplayerPlugin.CorpseMotionEpsilon)
                    {
                        if (!corpseDue || last.repeats == 0) { port.corpsesState.corpseSamplesSkipped++; continue; }
                        sample.repeats = last.repeats - 1;
                    }
                    port.corpsesState.corpseBatch[count++] = sample;
                    if (count == limit)
                    {
                        SendCorpseStatePacket(count, pair.Key, delivery);
                        count = 0;
                    }
                }
                if (count != 0) SendCorpseStatePacket(count, pair.Key, delivery);
            }
        }

        internal static long CorpseCell(int x, int y)
        {
            // Int64 hashes its halves with XOR. Mix one axis so diagonal cells
            // do not all collide; odd multiplication keeps the packed key unique.
            return ((long)unchecked(x * 397) << 32) | unchecked((uint)y);
        }

        internal void FillCorpseScan()
        {
            port.corpseScan.Clear();
            port.corpsesState.corpseScanInstances.Clear();
            port.corpseBuckets.Clear();
            try
            {
                List<GameObject> corpses = StaticReferenceManager.AllCorpses;
                for (int i = 0; i < corpses.Count; i++)
                {
                    GameObject go = corpses[i];
                    if (go == null) continue;
                    int instance = go.GetInstanceID();
                    if (!port.corpsesState.corpseScanInstances.Add(instance)) continue;
                    try
                    {
                        if (!port.corpseEntityByInstance.ContainsKey(instance))
                        {
                            if (port.corpseClaims.Count == 0) continue;
                            DebrisObject debris = go.GetComponent<DebrisObject>();
                            if (debris == null || !debris.IsCorpse) continue;
                        }
                        port.corpseScan.Add(new EtgMultiplayerPlugin.CorpseCandidate { body = go, instance = instance, at = go.transform.position });
                    }
                    catch (Exception) { } // An invalid component must not truncate the removal scan.
                }
            }
            catch (Exception) { }
            if (port.corpseClaims.Count == 0) return;
            // Prepend in reverse so each bucket retains native registry order.
            for (int i = port.corpseScan.Count - 1; i >= 0; i--)
            {
                EtgMultiplayerPlugin.CorpseCandidate item = port.corpseScan[i];
                if (port.corpseEntityByInstance.ContainsKey(item.instance)) continue;
                long key = CorpseCell((int)Math.Floor(item.at.x), (int)Math.Floor(item.at.y));
                if (!port.corpseBuckets.TryGetValue(key, out item.next)) item.next = -1;
                port.corpseScan[i] = item;
                port.corpseBuckets[key] = i;
            }
        }

        internal int TakeCorpseCandidate(Vector2 at)
        {
            int x = (int)Math.Floor(at.x), y = (int)Math.Floor(at.y);
            int best = port.corpseScan.Count, previous = -1;
            long cell = 0;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    long key = CorpseCell(x + dx, y + dy);
                    int i, prev = -1;
                    if (!port.corpseBuckets.TryGetValue(key, out i)) continue;
                    while (i >= 0 && i < best)
                    {
                        EtgMultiplayerPlugin.CorpseCandidate item = port.corpseScan[i];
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
            if (best == port.corpseScan.Count) return -1;
            // Unlink immediately, even for a pile of bodies in one cell.
            if (previous < 0) port.corpseBuckets[cell] = port.corpseScan[best].next;
            else
            {
                EtgMultiplayerPlugin.CorpseCandidate prev = port.corpseScan[previous];
                prev.next = port.corpseScan[best].next;
                port.corpseScan[previous] = prev;
            }
            return best;
        }

        // 移除是一张小包：count 个 2 字节的实体 id。
        internal void SendCorpseRemovals()
        {
            if (port.corpsesState.corpseRemovals.Count == 0) return;
            port.corpsesState.corpseRemovalsSent += SendCorpseRemovalIds(port.corpsesState.corpseRemovals);
            port.corpsesState.corpseRemovals.Clear();
        }

        // 墓碑窗口内的重播：断流中漏掉移除的那一端，恢复之后靠这里补上（幂等，重复无害）。
        internal void ResendCorpseRemovals()
        {
            if (port.corpsesState.corpseRemovalJournal.Count == 0) return;
            float now = Time.unscaledTime;
            port.corpsesState.corpseRemoveIdScratch.Clear();
            for (int i = port.corpsesState.corpseRemovalJournal.Count - 1; i >= 0; i--)
            {
                if (now - port.corpsesState.corpseRemovalJournal[i].firstSentAt > EtgMultiplayerPlugin.CorpseRemovalTombstoneSeconds)
                {
                    port.corpsesState.corpseRemovalJournal.RemoveAt(i);
                    continue;
                }
                port.corpsesState.corpseRemoveIdScratch.Add(port.corpsesState.corpseRemovalJournal[i].entityId);
            }
            if (port.corpsesState.corpseRemoveIdScratch.Count == 0) return;
            port.corpsesState.corpseRemovalsResent += SendCorpseRemovalIds(port.corpsesState.corpseRemoveIdScratch);
        }

        internal int SendCorpseRemovalIds(List<ushort> ids)
        {
            // 受接收端上限（CorpseRemovalMaxPerPacket = 120）与负载预算共同约束，(byte)count 恒 <= 120（不会发生 byte 截断）。
            int start = 0;
            int total = 0;
            while (start < ids.Count)
            {
                int count = Math.Min(EtgMultiplayerPlugin.CorpseRemovalSendLimit, ids.Count - start);
                byte[] packet = port.corpsesState.corpseRemovalPacketScratch[count];
                if (packet == null)
                {
                    packet = port.corpsesState.corpseRemovalPacketScratch[count] = new byte[8 + 2 * count];
                    ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                    packet[4] = EtgMultiplayerPlugin.MsgCorpseRemove;
                    packet[6] = (byte)count;
                    packet[7] = EtgMultiplayerPlugin.CorpsePort.Revision;
                }
                for (int i = 0; i < count; i++)
                    ProjectileWire.WriteUInt16(packet, 8 + 2 * i, ids[start + i]);
                port.BroadcastWorldPacket(packet);
                total += count;
                start += count;
            }
            return total;
        }

        internal void HandleCorpseRemove(byte[] data)        {
            int count = data[6];
            for (int i = 0; i < count; i++)
            {
                int off = 8 + 2 * i;
                if (off + 2 > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                port.corpsesState.corpseRemovalsReceived++;
                port.pendingCorpsePositions.Remove(entityId);
                EtgMultiplayerPlugin.CorpseFollower follower;
                if (!port.corpseFollowers.TryGetValue(entityId, out follower)) continue;
                GameObject corpse = follower.body;
                ForgetCorpseFollower(entityId);
                if (corpse == null) continue;
                try
                {
                    StaticReferenceManager.AllCorpses.Remove(corpse);
                    if (!SpawnManager.Despawn(corpse)) UnityEngine.Object.Destroy(corpse);
                    port.corpsesState.corpseFollowersRemoved++;
                }
                catch (Exception) { UnityEngine.Object.Destroy(corpse); }
            }
        }

        internal void SendCorpseStatePacket(int count, PeerHandle target, EtgMultiplayerPlugin.CorpseDelivery delivery, uint query = 0)
        {
            int records = query != 0 ? 3 : delivery.sequenced ? count + 1 : count;
            byte[] packet = port.corpsesState.corpseStatePacketScratch[records];
            if (packet == null)
            {
                packet = port.corpsesState.corpseStatePacketScratch[records] = new byte[8 + records * EtgMultiplayerPlugin.CorpseRecordSize];
                ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                packet[4] = EtgMultiplayerPlugin.MsgCorpseState;
                packet[6] = (byte)records;
                packet[7] = EtgMultiplayerPlugin.CorpsePort.Revision;
            }
            packet[5] = query != 0 ? EtgMultiplayerPlugin.CorpseQueryAnswer : delivery.echo ? EtgMultiplayerPlugin.CorpseEchoState
                : delivery.sequenced ? EtgMultiplayerPlugin.CorpseSequencedState : (byte)0;
            int start = 8;
            if (delivery.sequenced)
            {
                ProjectileWire.WriteUInt16(packet, start, port.CurrentWorldFloor());
                ProjectileWire.WriteUInt32(packet, start + 2, port.corpsesState.corpseSampleSequence);
                start += EtgMultiplayerPlugin.CorpseRecordSize;
                if (query != 0)
                {
                    ProjectileWire.WriteUInt16(packet, start, port.corpsesState.corpseBatch[0].id);
                    ProjectileWire.WriteUInt32(packet, start + 2, query);
                    start += EtgMultiplayerPlugin.CorpseRecordSize;
                }
            }
            for (int i = 0; i < count; i++)
            {
                int off = start + i * EtgMultiplayerPlugin.CorpseRecordSize;
                EtgMultiplayerPlugin.CorpseSample sample = port.corpsesState.corpseBatch[i];
                ProjectileWire.WriteUInt16(packet, off, sample.id);
                ProjectileWire.WriteUInt16(packet, off + 2, unchecked((ushort)sample.x));
                ProjectileWire.WriteUInt16(packet, off + 4, unchecked((ushort)sample.y));
            }
            SendResult result = port.TrySendWorldPacketToPeer(packet, target);
            if (result != SendResult.Sent && result != SendResult.BufferConsumed) return;
            if (query != 0) delivery.queries.Remove(port.corpsesState.corpseBatch[0].id);
            for (int i = 0; i < count; i++)
            {
                EtgMultiplayerPlugin.CorpseSample sample = port.corpsesState.corpseBatch[i];
                delivery.last[sample.id] = sample;
                if (sample.dying) port.corpsesState.corpseDyingSamplesSent++;
                else port.corpsesState.corpseSamplesSent++;
            }
            port.corpsesState.corpseRecordsSent += count;
        }

        // 补射方向：0.01 单位一档（方向向量本身是单位级，±320 足够覆盖一屏内的敌人）。
        internal static short QuantiseCorpseDirection(float value)
        {
            int scaled = Mathf.RoundToInt(value * 100f);
            return (short)Mathf.Clamp(scaled, -32000, 32000);
        }

        internal static short QuantiseCorpsePosition(float value)
        {
            int scaled = Mathf.RoundToInt(value * EtgMultiplayerPlugin.CorpsePositionScale);
            return (short)Mathf.Clamp(scaled, -32000, 32000);
        }

        // 接收端：把这一具硬跟随到权威位置，并清零它自己的速度（本地物理不许和权威打架）。
        internal void HandleCorpseState(byte[] data)
        {
            int count = data[6];
            ushort floor = port.CurrentWorldFloor();
            bool answer = data[5] == EtgMultiplayerPlugin.CorpseQueryAnswer;
            bool sequenced = data[5] == EtgMultiplayerPlugin.CorpseSequencedState || data[5] == EtgMultiplayerPlugin.CorpseEchoState || answer;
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
                if (answer || data[5] == EtgMultiplayerPlugin.CorpseEchoState) port.corpsesState.corpseCanEcho = true;
                port.corpsesState.corpseOffersLeft = 0;
                port.corpsesState.corpseLegacySeen = false;
            }
            else
            {
                if (data[5] != 0 || count == 0) return;
                if (!port.corpsesState.corpseLegacySeen) port.corpsesState.corpseOffersLeft = 3;
                port.corpsesState.corpseLegacySeen = true;
            }
            for (int i = answer ? 2 : sequenced ? 1 : 0; i < count; i++)
            {
                int off = 8 + i * EtgMultiplayerPlugin.CorpseRecordSize;
                if (off + EtgMultiplayerPlugin.CorpseRecordSize > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                EtgMultiplayerPlugin.CorpseStamp last;
                if (port.corpseStamps.TryGetValue(entityId, out last) && last.floor == floor
                    && (!sequenced || unchecked((int)(sequence - last.sequence)) <= 0)) continue;
                if (sequenced) port.corpseStamps[entityId] = new EtgMultiplayerPlugin.CorpseStamp { floor = floor, sequence = sequence };
                float x = BitConverter.ToInt16(data, off + 2) / EtgMultiplayerPlugin.CorpsePositionScale;
                float y = BitConverter.ToInt16(data, off + 4) / EtgMultiplayerPlugin.CorpsePositionScale;
                port.corpsesState.corpseRecordsReceived++;
                Vector2 at = new Vector2(x, y);
                EtgMultiplayerPlugin.CorpseFollower follower;
                if (port.corpseFollowers.TryGetValue(entityId, out follower) && follower.body != null)
                {
                    AlignCorpseFollower(entityId, follower, at, query);
                    continue;
                }
                // 只留位置值，不留借来的包。
                // 死亡中本体已经对齐也要保留到建尸体：原生 Trigger 会再赋初速。
                bool applied = AlignDyingCorpse(entityId, at);
                if (!applied) port.corpsesState.corpseFollowMissing++;
                port.pendingCorpsePositions[entityId] = new EtgMultiplayerPlugin.PendingCorpsePosition {
                    floor = floor, at = at, until = Time.unscaledTime + EtgMultiplayerPlugin.PendingCorpseSeconds,
                    dyingAligned = applied };
            }
        }

        internal bool ReadPendingCorpsePosition(int id, out EtgMultiplayerPlugin.PendingCorpsePosition pending)
        {
            if (!port.pendingCorpsePositions.TryGetValue(id, out pending)) return false;
            if (pending.floor == port.CurrentWorldFloor() && Time.unscaledTime < pending.until) return true;
            port.pendingCorpsePositions.Remove(id);
            return false;
        }

        internal void ReplayPendingDyingPosition(int id)
        {
            EtgMultiplayerPlugin.PendingCorpsePosition pending;
            if (!ReadPendingCorpsePosition(id, out pending) || pending.dyingAligned) return;
            if (AlignDyingCorpse(id, pending.at))
            {
                pending.dyingAligned = true;
                port.pendingCorpsePositions[id] = pending;
            }
        }

        internal bool AlignDyingCorpse(int id, Vector2 at)
        {
            AIActor dying = port.EnemyVfxDyingBodyFor((ushort)id);
            if (dying == null || dying.transform == null) return false;
            try
            {
                dying.transform.position = new Vector3(at.x, at.y, dying.transform.position.z);
                port.corpseDyingSamplesApplied++;
                return true;
            }
            catch (Exception) { return false; }
        }

        internal void AlignCorpseFollower(int entityId, EtgMultiplayerPlugin.CorpseFollower follower, Vector2 at, uint query = 0)
        {
            try
            {
                GameObject corpse = follower.body;
                Vector3 target = new Vector3(at.x, at.y, corpse.transform.position.z);
                if ((corpse.transform.position - target).sqrMagnitude > 1e-6f)
                {
                    corpse.transform.position = target;
                    port.corpsesState.corpseFollowersMoved++;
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
            EtgMultiplayerPlugin.CorpseRefresh refresh;
            if (port.corpseRefreshAt.TryGetValue(entityId, out refresh))
            {
                if (refresh.at.x != at.x || refresh.at.y != at.y)
                    port.corpseRefreshAt[entityId] = new EtgMultiplayerPlugin.CorpseRefresh(at);
                // A pre-echo 402 peer only understands the old zero-velocity request.
                // Preserve its quiet-position heuristic, never use it after opt-in.
                else if (port.corpsesState.corpseCanEcho ? query != 0 && refresh.query == query : refresh.legacyQueried)
                    port.corpseRefreshAt.Remove(entityId);
            }
            SetCorpseKickBaseline(entityId, at);
        }

        internal void SetCorpseKickBaseline(int id, Vector2 at)
        {
            port.corpseKickOrigin[id] = at;
            port.corpseFollowerAlignedAt[id] = Time.unscaledTime;
            port.corpseFollowerLastPos[id] = at;
            port.corpseKickPeak.Remove(id);
            port.corpseKickPeakUntil.Remove(id);
        }

        internal void ForgetCorpseFollower(int id)
        {
            port.corpseFollowers.Remove(id);
            port.corpseRefreshAt.Remove(id);
            port.corpseKickOrigin.Remove(id);
            port.corpseFollowerAlignedAt.Remove(id);
            port.corpseFollowerReportedAt.Remove(id);
            port.corpseFollowerLastPos.Remove(id);
            port.corpseKickPeak.Remove(id);
            port.corpseKickPeakUntil.Remove(id);
        }

        // 客户端：跟随体被本地推动（踢/吃/爆都是一次原生冲量）时把速度上报权威端。
        // 只在权威端安静时上报；同一具两次上报之间有最小间隔。
        internal void TickCorpseKickReports(float dt)
        {
            if (port.corpseFollowers.Count == 0 || !port.HasManualPeer) return;
            float now = Time.unscaledTime;
            float step = Mathf.Max(dt, 1e-4f);
            port.corpsesState.corpseKickScratch.Clear();
            foreach (KeyValuePair<int, EtgMultiplayerPlugin.CorpseFollower> kv in port.corpseFollowers)
            {
                if (kv.Value.body == null) { port.corpsesState.corpseKickScratch.Add(kv.Key); continue; }
                // Sent 不是回执。只问当前位置，不重放已经可能施加的冲量。
                EtgMultiplayerPlugin.CorpseRefresh refresh;
                bool refreshing = port.corpseRefreshAt.TryGetValue(kv.Key, out refresh);
                if (refreshing && now >= refresh.due)
                {
                    // 即使长帧跨过整个重试窗口，恢复时也至少发出这次查询。
                    if (port.corpsesState.corpseCanEcho)
                    {
                        unchecked { if (++port.corpsesState.corpseQuerySequence == 0) port.corpsesState.corpseQuerySequence++; }
                        // Carry the nonce in two extra entity fields. Every velocity stays
                        // zero, so even a pre-extension receiver cannot replay an impulse.
                        ProjectileWire.WriteUInt16(port.corpsesState.corpseQueryPacket, 14, unchecked((ushort)port.corpsesState.corpseQuerySequence));
                        ProjectileWire.WriteUInt16(port.corpsesState.corpseQueryPacket, 20, (ushort)(port.corpsesState.corpseQuerySequence >> 16));
                        if (SendCorpseInput(port.corpsesState.corpseQueryPacket, kv.Key, 0, 0, true))
                            refresh.query = port.corpsesState.corpseQuerySequence;
                    }
                    else
                    {
                        // Retry a lost upgrade alongside the original 402 query.
                        SendCorpseInput(port.corpsesState.corpseOfferPacket, 0, 0, 0, true);
                        refresh.legacyQueried |= SendCorpseInput(port.corpsesState.corpseKickPacketScratch, kv.Key, 0, 0);
                    }
                    if (now - port.corpseFollowerReportedAt[kv.Key] >= EtgMultiplayerPlugin.PendingCorpseSeconds)
                        port.corpseRefreshAt.Remove(kv.Key);
                    else
                    {
                        refresh.due = now + EtgMultiplayerPlugin.CorpseKickRepeatSeconds;
                        port.corpseRefreshAt[kv.Key] = refresh;
                    }
                }
                Vector2 at = kv.Value.body.transform.position;
                Vector2 lastPos;
                bool had = port.corpseFollowerLastPos.TryGetValue(kv.Key, out lastPos);
                port.corpseFollowerLastPos[kv.Key] = at;
                if (!had) continue;
                float alignedAt;
                if (!port.corpseFollowerAlignedAt.TryGetValue(kv.Key, out alignedAt)) continue;
                if (now - alignedAt < EtgMultiplayerPlugin.CorpseKickQuietSeconds) continue;
                Vector2 live = (at - lastPos) / step;
                if (live.magnitude >= EtgMultiplayerPlugin.CorpseKickDetectSpeed)
                {
                    // 峰值保持：这一脚真正发生的那几帧里取最大的速度（同一窗口内不重复更新更小的值）。
                    Vector2 peak;
                    float until;
                    port.corpseKickPeak.TryGetValue(kv.Key, out peak);
                    port.corpseKickPeakUntil.TryGetValue(kv.Key, out until);
                    if (now >= until || live.sqrMagnitude > peak.sqrMagnitude)
                    {
                        port.corpseKickPeak[kv.Key] = live;
                        port.corpseKickPeakUntil[kv.Key] = now + EtgMultiplayerPlugin.CorpseKickPeakSeconds;
                    }
                    continue;
                }
                // 同一脚只有一个出口。持峰期间不走慢速兜底，两条路径共用静默和重报闸门。
                Vector2 report;
                bool hasPeak = port.corpseKickPeak.TryGetValue(kv.Key, out report);
                if (hasPeak && now < port.corpseKickPeakUntil[kv.Key]) continue;
                float lastReport;
                if (port.corpseFollowerReportedAt.TryGetValue(kv.Key, out lastReport)
                    && now - lastReport < EtgMultiplayerPlugin.CorpseKickRepeatSeconds) continue;
                if (!hasPeak)
                {
                    Vector2 origin;
                    if (!port.corpseKickOrigin.TryGetValue(kv.Key, out origin)
                        || (at - origin).sqrMagnitude < EtgMultiplayerPlugin.CorpseKickReportEpsilon * EtgMultiplayerPlugin.CorpseKickReportEpsilon) continue;
                    report = (at - origin) * (1f / Mathf.Max(0.05f, now - Mathf.Max(alignedAt, lastReport)));
                }
                port.corpseFollowerReportedAt[kv.Key] = now;
                if (SendCorpseKick(kv.Key, report))
                {
                    port.corpseKicksReported++;
                    port.corpseRefreshAt[kv.Key] = new EtgMultiplayerPlugin.CorpseRefresh(refreshing ? refresh.at : port.corpseKickOrigin[kv.Key]);
                    // 即使回程对齐迟到，已经上报过的同一段位移也不能再折成第二脚。
                    port.corpseKickOrigin[kv.Key] = at;
                    if (hasPeak)
                    {
                        port.corpseKickPeak.Remove(kv.Key);
                        port.corpseKickPeakUntil.Remove(kv.Key);
                    }
                }
            }
            for (int i = 0; i < port.corpsesState.corpseKickScratch.Count; i++)
                ForgetCorpseFollower(port.corpsesState.corpseKickScratch[i]);
        }

        internal bool SendCorpseKick(int entityId, Vector2 velocity)
        {
            float speed = velocity.magnitude;
            if (speed < 0.05f) return false;
            if (speed > EtgMultiplayerPlugin.CorpseKickMaxSpeed) velocity = velocity * (EtgMultiplayerPlugin.CorpseKickMaxSpeed / speed);
            return SendCorpseInput(port.corpsesState.corpseKickPacketScratch, entityId,
                QuantiseCorpseVelocity(velocity.x), QuantiseCorpseVelocity(velocity.y));
        }

        internal bool SendCorpseInput(byte[] packet, int entityId, short vx, short vy, bool echo = false)
        {
            try
            {
                ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                packet[4] = EtgMultiplayerPlugin.MsgCorpseKick;
                packet[5] = echo ? (byte)(port.mySlot | EtgMultiplayerPlugin.CorpseEchoOffer) : port.mySlot;
                packet[6] = (byte)((packet.Length - 8) / EtgMultiplayerPlugin.CorpseKickRecordSize);
                packet[7] = EtgMultiplayerPlugin.CorpsePort.Revision;
                if (packet[6] != 0)
                {
                    ProjectileWire.WriteUInt16(packet, 8, (ushort)entityId);
                    ProjectileWire.WriteUInt16(packet, 10, unchecked((ushort)vx));
                    ProjectileWire.WriteUInt16(packet, 12, unchecked((ushort)vy));
                }
                SendResult result = port.TrySendWorldPacketToPeer(packet, port.manualPeer);
                return result == SendResult.Sent || result == SendResult.BufferConsumed;
            }
            catch (Exception) { return false; }
        }

        // 权威端：把客户端上报的那一脚用**同一个原生入口**施加到自己那一份尸体上；之后
        // 既有的运动采样（`MsgCorpseState`）会把结果带回所有端，四端因此收敛到同一位置。
        internal void HandleCorpseKick(byte[] data, EtgMultiplayerPlugin.Peer sender = null)
        {
            // The client-only dispatcher's one-argument route has no authenticated source.
            if (!port.hosting || sender == null || data == null || data.Length < 8
                || sender.assignedSlot <= 0 || sender.assignedSlot > EtgMultiplayerPlugin.MaxPeers
                || (data[5] & ~EtgMultiplayerPlugin.CorpseEchoOffer) != sender.assignedSlot
                || port.currentEnvelopeBinding == 0u || port.currentEnvelopeBinding != sender.originBinding
                || data.Length != 8 + data[6] * EtgMultiplayerPlugin.CorpseKickRecordSize) return;
            int count = data[6];
            EtgMultiplayerPlugin.CorpseDelivery delivery = CorpseDeliveryFor(sender);
            // 只给该连接补发。零速度在旧主机上也没有原生副作用，不能当作能力声明。
            bool echo = (data[5] & EtgMultiplayerPlugin.CorpseEchoOffer) != 0;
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
                    if (port.corpseObjectByEntity.ContainsKey(id)) delivery.queries[id] = query;
                }
                else if (count == 1) delivery.last.Remove(BitConverter.ToUInt16(data, 8));
                return;
            }
            for (int i = 0; i < count; i++)
            {
                int off = 8 + i * EtgMultiplayerPlugin.CorpseKickRecordSize;
                if (off + EtgMultiplayerPlugin.CorpseKickRecordSize > data.Length) break;
                int entityId = BitConverter.ToUInt16(data, off);
                Vector2 velocity = new Vector2(
                    BitConverter.ToInt16(data, off + 2) / EtgMultiplayerPlugin.CorpseVelocityScale,
                    BitConverter.ToInt16(data, off + 4) / EtgMultiplayerPlugin.CorpseVelocityScale);
                port.corpseKicksReceived++;
                if (!EtgMultiplayerPlugin.CorpsePort.Finite(velocity.x) || !EtgMultiplayerPlugin.CorpsePort.Finite(velocity.y) || velocity.sqrMagnitude < 0.0025f) continue;
                float speed = velocity.magnitude;
                if (speed > EtgMultiplayerPlugin.CorpseKickMaxSpeed) velocity = velocity * (EtgMultiplayerPlugin.CorpseKickMaxSpeed / speed);
                GameObject corpse;
                if (!port.corpseObjectByEntity.TryGetValue(entityId, out corpse) || corpse == null) continue;
                uint motion = BitConverter.ToUInt32(data, off + 2);
                if (delivery.DuplicateKick((ushort)entityId, motion, Time.unscaledTime))
                {
                    port.corpseKicksDeduped++;
                    continue;
                }
                DebrisObject debris = corpse.GetComponent<DebrisObject>();
                if (debris == null) continue;
                try
                {
                    debris.ApplyVelocity(velocity);
                    delivery.kicks.Add(new EtgMultiplayerPlugin.CorpseKickEvent { id = (ushort)entityId, motion = motion, at = Time.unscaledTime });
                    port.corpseKicksApplied++;
                }
                catch (Exception) { }
            }
        }

        internal static short QuantiseCorpseVelocity(float value)
        {
            int scaled = Mathf.RoundToInt(value * EtgMultiplayerPlugin.CorpseVelocityScale);
            return (short)Mathf.Clamp(scaled, -32000, 32000);
        }

        internal string DescribeCorpseSync()
        {
            return "corpse[claims=" + port.corpseClaimsBound + ":samples=" + port.corpsesState.corpseSamplesSent
                + ":sent=" + port.corpsesState.corpseRecordsSent + ":got=" + port.corpsesState.corpseRecordsReceived
                + ":moved=" + port.corpsesState.corpseFollowersMoved + ":missing=" + port.corpsesState.corpseFollowMissing
                + ":still=" + port.corpsesState.corpseSamplesSkipped + ":rmSent=" + port.corpsesState.corpseRemovalsSent
                + ":rmGot=" + port.corpsesState.corpseRemovalsReceived + ":rmDone=" + port.corpsesState.corpseFollowersRemoved
                + ":rmResent=" + port.corpsesState.corpseRemovalsResent + ":rmOpen=" + port.corpsesState.corpseRemovalJournal.Count
                + ":kickSent=" + port.corpseKicksReported + ":kickGot=" + port.corpseKicksReceived
                + ":kickDone=" + port.corpseKicksApplied + ":kickDup=" + port.corpseKicksDeduped + "]";
        }
    }
}
