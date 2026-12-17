using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly CoopSignalState coopSignals = new CoopSignalState();

        internal void SendCoopPing(float x, float y)
        {
            if (CoopSignalWire.Finite(x) && CoopSignalWire.Finite(y))
                SendCoopSignal(new CoopSignal { Kind = CoopSignalKind.Ping, X = x, Y = y });
        }

        internal void SendCoopPhrase(byte id)
        {
            if (id < CoopSignalWire.PhraseCount)
                SendCoopSignal(new CoopSignal { Kind = CoopSignalKind.Phrase, PhraseId = id });
        }

        // During teardown/reconnect there is no displayable floor, even before the
        // delayed native cleanup runs or a replacement host grants this client a seat.
        private int CoopSignalFloor
        {
            get { return !sessionStarted || localSessionLeftNatively ? -1
                : IsClient ? (mySlot > 0 && link == LinkState.Connected ? myFloor : -1)
                : hosting ? hostFloorCounter : -1; }
        }

        internal bool TryGetCoopPing(int slot, out float x, out float y)
        {
            return coopSignals.TryGetPing(slot, CoopSignalFloor, Time.unscaledTime, out x, out y);
        }

        internal bool TryGetCoopPhrase(int slot, out byte id)
        {
            return coopSignals.TryGetPhrase(slot, CoopSignalFloor, Time.unscaledTime, out id);
        }

        private void SendCoopSignal(CoopSignal signal)
        {
            int floor = CoopSignalFloor;
            if (floor <= 0 || sessionEpoch == 0 || wireSessionId == Guid.Empty) return;
            if (IsClient ? localOriginBinding == 0 || ClientRecoveryBlocked || !ClientFloorEstablished()
                : hostFloorLoading || !FloorAlreadyStandsHere(currentFloorDescriptor)) return;
            signal.Slot = IsClient ? mySlot : (byte)0;
            signal.Sequence = coopSignals.NextSequence();
            if (!coopSignals.Store(signal, floor, Time.unscaledTime, true)) return;
            byte[] packet = CoopSignalWire.Build(signal);
            if (IsClient) SendWorldPacket(packet, manualPeer);
            else RelayCoopSignal(packet, LocalOriginBinding());
        }

        private void HandleCoopSignal(byte[] packet)
        {
            Peer author;
            byte slot = packet[5];
            if (slot == mySlot || ClientRecoveryBlocked || !ClientFloorEstablished()
                || !remotePlayers.TryGetValue(slot, out author) || !RemoteIdentityAdmitted(slot, currentEnvelopeBinding, author)) return;
            coopSignals.Store(CoopSignalWire.ReadValidated(packet), myFloor, Time.unscaledTime, false);
        }

        private bool CoopSignalPeerOnFloor(Peer peer)
        {
            // Use the admitted floor-stamped pose, not native input readiness: opening
            // the fullscreen map can lock input without changing the player's floor.
            Peer player;
            return peer.assignedSlot > 0 && peer.lastRx < PeerTimeout && remotePlayers.TryGetValue(peer.assignedSlot, out player)
                && RemoteIdentityAdmitted(peer.assignedSlot, peer.originBinding, player) && player.hasPos && player.floor == hostFloorCounter;
        }

        private void HandleCoopSignalUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding
                || hostFloorLoading || !CoopSignalPeerOnFloor(connection)) return;
            if (coopSignals.Store(CoopSignalWire.ReadValidated(packet), hostFloorCounter, Time.unscaledTime, true))
                RelayCoopSignal(packet, connection.originBinding);
        }

        private void RelayCoopSignal(byte[] packet, uint authorBinding)
        {
            byte[] wrapped = EnvelopeCodec.RentForSend(packet, WireProtocol.ScopeFloor, (ushort)hostFloorCounter,
                sessionEpoch, wireSessionId, authorBinding);
            try
            {
                foreach (Peer recipient in peers.Values)
                    if (recipient.assignedSlot != packet[5] && CoopSignalPeerOnFloor(recipient))
                        SendTo(wrapped, recipient.handle);
            }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }
    }
}
