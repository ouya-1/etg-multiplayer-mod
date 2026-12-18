using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    internal sealed class RecoveryReceiveQueue<TPeer> where TPeer : class
    {
        internal struct Delivery
        {
            internal byte[] packet;
            internal PeerHandle source;
            internal uint binding;
        }

        private sealed class Ticket
        {
            internal Delivery delivery;
            internal TPeer peer;
            internal Guid wire;
            internal uint epoch;
            internal int floor;
            internal bool client;
        }

        private readonly Queue<Ticket> pending = new Queue<Ticket>();
        private readonly Func<TPeer, uint> originBinding;

        internal RecoveryReceiveQueue(Func<TPeer, uint> originBinding)
        {
            this.originBinding = originBinding;
        }

        internal int Count { get { return pending.Count; } }

        internal void Clear()
        {
            pending.Clear();
        }

        internal void Enqueue(byte[] packet, PeerHandle source, TPeer peer, Guid wire, uint epoch,
            uint binding, int floor, bool client)
        {
            pending.Enqueue(new Ticket {
                delivery = new Delivery { packet = packet, source = source, binding = binding },
                peer = peer, wire = wire, epoch = epoch, floor = floor, client = client });
        }

        internal bool TakeCurrent(bool started, bool client, Guid wire, uint epoch,
            Dictionary<PeerHandle, TPeer> peers, PeerHandle manualPeer, int floor, out Delivery delivery)
        {
            Ticket work = pending.Dequeue();
            TPeer peer;
            if (!started || work.client != client || work.wire != wire || work.epoch != epoch
                || !peers.TryGetValue(work.delivery.source, out peer) || !ReferenceEquals(peer, work.peer)
                || (!client && originBinding(peer) != work.delivery.binding)
                || (client && !manualPeer.Equals(work.delivery.source))
                || (WireProtocol.ScopeOf(work.delivery.packet[4]) == WireProtocol.ScopeFloor && work.floor != floor))
            {
                delivery = default(Delivery);
                return false;
            }
            delivery = work.delivery;
            return true;
        }
    }
}
