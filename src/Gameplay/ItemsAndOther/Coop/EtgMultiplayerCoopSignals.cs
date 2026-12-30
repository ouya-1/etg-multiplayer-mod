using System;
using Peer = EtgMultiplayer.EtgMultiplayerPlugin.Peer;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.CoopSignalPort;

namespace EtgMultiplayer
{
    internal static class CoopSignalRouting
    {
        internal static void Ping(Port p, float x, float y)
        {
            if (CoopSignalWire.Finite(x) && CoopSignalWire.Finite(y))
                Send(p, new CoopSignal { Kind = CoopSignalKind.Ping, X = x, Y = y });
        }

        internal static void Phrase(Port p, byte id)
        {
            if (id < CoopSignalWire.PhraseCount)
                Send(p, new CoopSignal { Kind = CoopSignalKind.Phrase, PhraseId = id });
        }

        internal static bool Chat(Port p, string rawText)
        {
            string clean = CoopSignalWire.SanitizeChatText(rawText);
            if (string.IsNullOrEmpty(clean)) return false;
            if (!p.SessionActive && p.LobbyChatActive)
                return SendLobbyChat(p, clean);
            return Send(p, new CoopSignal { Kind = CoopSignalKind.Chat, Text = clean });
        }

        private static bool SendLobbyChat(Port p, string clean)
        {
            if (p.IsClient && (p.Slot == 0 || !p.Connected)) return false;
            if (!p.IsClient && !p.Hosting) return false;
            CoopSignal signal = new CoopSignal
            {
                Kind = CoopSignalKind.Chat,
                Slot = p.IsClient ? p.Slot : (byte)0,
                Sequence = p.State.NextSequence(),
                Text = clean
            };
            if (!p.State.Store(signal, 0, p.Now, true)) return false;
            byte[] packet = CoopSignalWire.Build(signal);
            if (p.IsClient) p.SendLobbyUp(packet);
            else RelayLobbyChat(p, packet);
            return true;
        }

        internal static void LobbyChatDownlink(Port p, byte[] packet)
        {
            if (p.SessionActive || !p.LobbyChatActive || !p.IsClient) return;
            if (packet == null || !CoopSignalWire.ValidPayload(packet)
                || (CoopSignalKind)packet[6] != CoopSignalKind.Chat) return;
            if (packet[5] == p.Slot) return;
            p.State.Store(CoopSignalWire.ReadValidated(packet), 0, p.Now, false);
        }

        internal static void LobbyChatUplink(Port p, byte[] packet, Peer connection)
        {
            if (p.SessionActive || p.IsClient || !p.Hosting || connection == null) return;
            if (packet == null || !CoopSignalWire.ValidPayload(packet)
                || (CoopSignalKind)packet[6] != CoopSignalKind.Chat) return;
            if (connection.assignedSlot == 0 || connection.lastRx >= p.Timeout
                || packet[5] != connection.assignedSlot) return;
            if (p.State.Store(CoopSignalWire.ReadValidated(packet), 0, p.Now, true))
                RelayLobbyChat(p, packet);
        }

        private static void RelayLobbyChat(Port p, byte[] packet)
        {
            foreach (Peer recipient in p.Recipients)
                if (recipient.assignedSlot > 0 && recipient.assignedSlot != packet[5]
                    && recipient.lastRx < p.Timeout)
                    p.Send(packet, recipient);
        }

        internal static int Floor(Port p)
        {
            if (!p.SessionActive) return -1;
            return p.IsClient ? (p.Slot > 0 && p.Connected ? p.ClientFloor : -1)
                : p.Hosting ? p.HostFloor : -1;
        }

        private static bool Send(Port p, CoopSignal signal)
        {
            int floor = Floor(p);
            if (floor <= 0 || p.Epoch == 0 || p.SessionId == Guid.Empty) return false;
            if (p.IsClient ? p.LocalBinding == 0 || !p.ClientReady : !p.HostReady) return false;
            signal.Slot = p.IsClient ? p.Slot : (byte)0;
            signal.Sequence = p.State.NextSequence();
            if (!p.State.Store(signal, floor, p.Now, true)) return false;
            byte[] packet = CoopSignalWire.Build(signal);
            if (p.IsClient) p.SendUp(packet);
            else Relay(p, packet, p.Origin());
            return true;
        }

        internal static void Downlink(Port p, byte[] packet)
        {
            Peer author;
            byte slot = packet[5];
            if (slot == p.Slot || !p.ClientReady || !p.TryAdmit(slot, p.Binding, out author)) return;
            p.State.Store(CoopSignalWire.ReadValidated(packet), p.ClientFloor, p.Now, false);
        }

        private static bool OnFloor(Port p, Peer peer)
        {
            // A fullscreen map may suppress input without changing the admitted pose.
            Peer player;
            return peer.assignedSlot > 0 && peer.lastRx < p.Timeout
                && p.TryAdmit(peer.assignedSlot, peer.originBinding, out player)
                && player.hasPos && player.floor == p.HostFloor;
        }

        internal static void Uplink(Port p, byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || p.Binding != connection.originBinding
                || p.Loading || !OnFloor(p, connection)) return;
            if (p.State.Store(CoopSignalWire.ReadValidated(packet), p.HostFloor, p.Now, true))
                Relay(p, packet, connection.originBinding);
        }

        internal static void Relay(Port p, byte[] packet, uint authorBinding)
        {
            byte[] wrapped = EnvelopeCodec.RentForSend(packet, WireProtocol.ScopeFloor, (ushort)p.HostFloor,
                p.Epoch, p.SessionId, authorBinding);
            try
            {
                foreach (Peer recipient in p.Recipients)
                    if (recipient.assignedSlot != packet[5] && OnFloor(p, recipient))
                        p.Send(wrapped, recipient);
            }
            finally { EnvelopeCodec.ReturnAfterSend(wrapped); }
        }
    }
}
