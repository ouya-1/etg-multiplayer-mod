using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RecoveryReceiveWork
        {
            public byte[] packet;
            public PeerHandle source;
            public Peer peer;
            public Guid wire;
            public uint epoch, binding;
            public int floor;
            public bool client;
        }

        private readonly Queue<RecoveryReceiveWork> recoveryReceiveQueue = new Queue<RecoveryReceiveWork>();

        private void QueueRecoveryReceive(byte[] packet, PeerHandle source)
        {
            Peer peer;
            if (!peers.TryGetValue(source, out peer)) return;
            recoveryReceiveQueue.Enqueue(new RecoveryReceiveWork {
                packet = packet, source = source, peer = peer, wire = wireSessionId,
                epoch = sessionEpoch, binding = currentEnvelopeBinding,
                floor = IsClient ? myFloor : hostFloorCounter, client = IsClient });
        }

        private void TickRecoveryReceive()
        {
            int budget = recoveryReceiveQueue.Count;
            while (budget-- > 0 && recoveryReceiveQueue.Count > 0)
            {
                RecoveryReceiveWork work = recoveryReceiveQueue.Dequeue();
                Peer peer;
                if (!sessionStarted || work.client != IsClient || work.wire != wireSessionId || work.epoch != sessionEpoch
                    || !peers.TryGetValue(work.source, out peer) || !ReferenceEquals(peer, work.peer)
                    || (!IsClient && peer.originBinding != work.binding)
                    || (IsClient && !manualPeer.Equals(work.source))
                    || (WireProtocol.ScopeOf(work.packet[4]) == WireProtocol.ScopeFloor
                        && work.floor != (IsClient ? myFloor : hostFloorCounter))) continue;
                uint previousBinding = currentEnvelopeBinding;
                worldReplayOrigin.EnterRecoveryEnvelope(work.binding);
                try
                {
                    switch (work.packet[4])
                    {
                        case MsgNpcTradeRequest: ProcessReceivedNpcTradeRequest(work.packet, work.source); break;
                        case MsgNpcTradeReply: ProcessReceivedNpcTradeReply(work.packet); break;
                        case CrestOfferingWire.Message: ProcessReceivedCrestOffering(work.packet, work.source); break;
                        case NpcOxSourceWire.Message: ProcessReceivedNpcOxSource(work.packet); break;
                    }
                }
                finally { worldReplayOrigin.RestoreRecoveryEnvelope(previousBinding); }
            }
        }
    }
}
