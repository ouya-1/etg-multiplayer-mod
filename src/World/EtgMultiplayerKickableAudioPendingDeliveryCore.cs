using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class KickableAudioPendingDeliveryCore
        {
            private readonly Queue<KickableKickAudioWire.Record> kickableKickAudioQueue
                = new Queue<KickableKickAudioWire.Record>();
            private sealed class KickableKickAudioPending
            {
                public KickableKickAudioWire.Record[] records;
                public int start, count;
                public byte[] packet;
                public readonly List<PeerHandle> targets = new List<PeerHandle>();
            }
            private KickableKickAudioPending kickableKickAudioPending;
            private long kickableKickAudioSendNotConnected;

            public void RetireUndelivered()
            {
                kickableKickAudioSendNotConnected += kickableKickAudioQueue.Count
                    + (kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count);
                kickableKickAudioQueue.Clear();
                kickableKickAudioPending = null;
            }

            public bool MakeRoomForCapture()
            {
                int pendingCount = kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count;
                if (kickableKickAudioQueue.Count + pendingCount < KickableKickAudioQueueLimit) return false;
                // 容量溢出时淘汰最旧事件；已接受此批的目标不回退。
                if (pendingCount > 0)
                {
                    KickableKickAudioPending pending = kickableKickAudioPending;
                    pending.start++;
                    pending.count--;
                    if (pending.count == 0) kickableKickAudioPending = null;
                    else pending.packet = KickableKickAudioWire.Build(0, pending.records,
                        pending.start, pending.count, ProtocolRevision);
                }
                else kickableKickAudioQueue.Dequeue();
                return true;
            }

            public void Enqueue(KickableKickAudioWire.Record record)
            {
                kickableKickAudioQueue.Enqueue(record);
            }

            // 一个 tick 只处理一批；SDK 接受过的目标不会因其他目标重试而重发。
            public void Deliver(EtgMultiplayerPlugin owner)
            {
                if (kickableKickAudioQueue.Count == 0 && kickableKickAudioPending == null) return;
                if (!owner.hosting || owner.IsClient || !owner.sessionStarted || owner.sessionEpoch == 0
                    || owner.wireSessionId == Guid.Empty)
                {
                    RetireUndelivered();
                    return;
                }
                bool buffering = owner.gunSoulReset != null && owner.gunSoulReset.worldStarted && owner.gunSoulReset.frame.phase < 3;
                // 不能直发越过 GunSoul 屏障，也不能将部分已接受的旧批次交给全体广播重发。
                if (buffering && kickableKickAudioPending != null) return;
                if (kickableKickAudioPending == null)
                {
                    int count = kickableKickAudioQueue.Count < KickableKickAudioWire.MaxRecords
                        ? kickableKickAudioQueue.Count : KickableKickAudioWire.MaxRecords;
                    KickableKickAudioWire.Record[] records = new KickableKickAudioWire.Record[count];
                    for (int i = 0; i < count; i++) records[i] = kickableKickAudioQueue.Dequeue();
                    byte[] packet = KickableKickAudioWire.Build(0, records, 0, count, ProtocolRevision);
                    if (packet == null)
                    {
                        owner.kickAudio.kickableKickAudioSendFailed += count;
                        return;
                    }
                    if (buffering)
                    {
                        // 保持既有 reset 暂存/phase3 flush 语义；暂存成功不是 SDK 接受。
                        if (owner.BroadcastWorldPacket(packet)) owner.kickAudio.kickableKickAudioBuffered += count;
                        else kickableKickAudioSendNotConnected += count;
                        return;
                    }
                    KickableKickAudioPending pending = new KickableKickAudioPending {
                        records = records, count = count, packet = packet };
                    if (owner.TransportReady)
                        foreach (KeyValuePair<PeerHandle, Peer> pair in owner.peers)
                            if (pair.Value.assignedSlot > 0 && pair.Value.lastRx < PeerTimeout && owner.PeerSendable(pair.Key))
                                pending.targets.Add(pair.Key);
                    if (pending.targets.Count == 0)
                    {
                        kickableKickAudioSendNotConnected += count;
                        return;
                    }
                    kickableKickAudioPending = pending;
                }
                KickableKickAudioPending batch = kickableKickAudioPending;
                for (int i = batch.targets.Count - 1; i >= 0; i--)
                {
                    PeerHandle target = batch.targets[i];
                    Peer peer;
                    if (!owner.peers.TryGetValue(target, out peer) || peer.assignedSlot <= 0 || peer.lastRx >= PeerTimeout)
                    {
                        kickableKickAudioSendNotConnected += batch.count;
                        batch.targets.RemoveAt(i);
                        continue;
                    }
                    if (!owner.TransportReady || !owner.PeerSendable(target)) continue;
                    owner.kickAudio.kickableKickAudioSendAttempts += batch.count;
                    SendResult result = owner.TrySendWorldPacketToPeer(batch.packet, target);
                    if (result == SendResult.Sent || result == SendResult.BufferConsumed)
                    {
                        owner.kickAudio.kickableKickAudioSent += batch.count;
                        batch.targets.RemoveAt(i);
                    }
                    else if (result != SendResult.WouldBlock && result != SendResult.NotConnected)
                        owner.kickAudio.kickableKickAudioSendFailed += batch.count;
                }
                if (batch.targets.Count == 0) kickableKickAudioPending = null;
            }
        }
    }
}
