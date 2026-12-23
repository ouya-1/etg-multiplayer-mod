using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class KickableAudioPendingDeliveryCore
    {
        // 宿主判断 Peer 是否有效并执行传输；队列只保留待重试的句柄。
        internal interface IHost
        {
            void CountBuildFailure(int count);
            bool Buffer(byte[] packet, int count);
            List<PeerHandle> CollectTargets();
            bool IsTargetGone(PeerHandle target);
            bool TrySend(byte[] packet, PeerHandle target, int count);
        }

        private readonly Queue<KickableKickAudioWire.Record> kickableKickAudioQueue
            = new Queue<KickableKickAudioWire.Record>();
        private sealed class KickableKickAudioPending
        {
            public KickableKickAudioWire.Record[] records;
            public int start, count;
            public byte[] packet;
            public readonly List<PeerHandle> targets;

            public KickableKickAudioPending(List<PeerHandle> targets) { this.targets = targets; }
        }
        private KickableKickAudioPending kickableKickAudioPending;
        private long kickableKickAudioSendNotConnected;

        internal bool HasWork()
        {
            return kickableKickAudioQueue.Count != 0 || kickableKickAudioPending != null;
        }

        internal void RetireUndelivered()
        {
            kickableKickAudioSendNotConnected += kickableKickAudioQueue.Count
                + (kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count);
            kickableKickAudioQueue.Clear();
            kickableKickAudioPending = null;
        }

        internal bool MakeRoomForCapture(int limit)
        {
            int pendingCount = kickableKickAudioPending == null ? 0 : kickableKickAudioPending.count;
            if (kickableKickAudioQueue.Count + pendingCount < limit) return false;
            // 容量溢出时淘汰最旧事件；已接受此批的目标不回退。
            if (pendingCount > 0)
            {
                KickableKickAudioPending pending = kickableKickAudioPending;
                pending.start++;
                pending.count--;
                if (pending.count == 0) kickableKickAudioPending = null;
                else pending.packet = KickableKickAudioWire.Build(0, pending.records,
                    pending.start, pending.count, WireProtocol.Revision);
            }
            else kickableKickAudioQueue.Dequeue();
            return true;
        }

        internal void Enqueue(KickableKickAudioWire.Record record)
        {
            kickableKickAudioQueue.Enqueue(record);
        }

        // 一个 tick 只处理一批；SDK 接受过的目标不会因其他目标重试而重发。
        internal void Deliver(IHost host, bool buffering)
        {
            // 不能直发越过 GunSoul 屏障，也不能将部分已接受的旧批次交给全体广播重发。
            if (buffering && kickableKickAudioPending != null) return;
            if (kickableKickAudioPending == null)
            {
                int count = kickableKickAudioQueue.Count < KickableKickAudioWire.MaxRecords
                    ? kickableKickAudioQueue.Count : KickableKickAudioWire.MaxRecords;
                KickableKickAudioWire.Record[] records = new KickableKickAudioWire.Record[count];
                for (int i = 0; i < count; i++) records[i] = kickableKickAudioQueue.Dequeue();
                byte[] packet = KickableKickAudioWire.Build(0, records, 0, count, WireProtocol.Revision);
                if (packet == null)
                {
                    host.CountBuildFailure(count);
                    return;
                }
                if (buffering)
                {
                    // 保持既有 reset 暂存/phase3 flush 语义；暂存成功不是 SDK 接受。
                    if (!host.Buffer(packet, count)) kickableKickAudioSendNotConnected += count;
                    return;
                }
                List<PeerHandle> targets = host.CollectTargets();
                if (targets.Count == 0)
                {
                    kickableKickAudioSendNotConnected += count;
                    return;
                }
                kickableKickAudioPending = new KickableKickAudioPending(targets) {
                    records = records, count = count, packet = packet };
            }
            KickableKickAudioPending batch = kickableKickAudioPending;
            for (int i = batch.targets.Count - 1; i >= 0; i--)
            {
                PeerHandle target = batch.targets[i];
                if (host.IsTargetGone(target))
                {
                    kickableKickAudioSendNotConnected += batch.count;
                    batch.targets.RemoveAt(i);
                    continue;
                }
                if (host.TrySend(batch.packet, target, batch.count)) batch.targets.RemoveAt(i);
            }
            if (batch.targets.Count == 0) kickableKickAudioPending = null;
        }
    }
}
