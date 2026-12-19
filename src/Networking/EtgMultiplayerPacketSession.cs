using System;
// Before PacketInput moves to this namespace, Exact is reached through the host port.
// The compilation-unit alias lets the namespace's PacketInput take over when present.
using PacketInput = EtgMultiplayer.EtgMultiplayerPlugin.SessionPacketAccess;

namespace EtgMultiplayer
{
    using FoyerShortcutWire = EtgMultiplayerPlugin.FoyerShortcutWire;
    using PacketEntry = EtgMultiplayerPlugin.PacketEntry;
    using Port = EtgMultiplayerPlugin.SessionPacketAccess;

    internal static class PacketSession
    {
        private const byte ProtocolRevision = WireProtocol.Revision;

        // The caller has already checked the common header and range.
        internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            valid = false;
            switch (opcode)
            {
                // Shape does not own the outer control or retired messages.
                case Port.MsgHeartbeat:
                case Port.MsgLeaveSession:
                case Port.MsgRestartFoyer:
                    if (entry == PacketEntry.Shape) return false;
                    // Both the original heartbeat and its extended counter tail are legal.
                    valid = length >= Port.PacketSize;
                    break;
                case Port.MsgSlotAssign:
                    if (entry == PacketEntry.Shape) return false;
                    valid = TeamEntryWire.Valid(PacketInput.Exact(data, offset, length), ProtocolRevision);
                    break;
                case Port.MsgSessionStart:
                case Port.MsgFloorSync:
                    return entry != PacketEntry.Shape;
                case Port.MsgIdentity:
                    if (entry == PacketEntry.Shape) return false;
                    valid = Port.Identity(PacketInput.Exact(data, offset, length));
                    break;
                case Port.MsgRoster:
                    if (entry == PacketEntry.Shape) return false;
                    valid = length == Port.PacketSize + 16 && data[offset + 5] == 0
                        && data[offset + 7] == ProtocolRevision && (data[offset + 6] & 1) != 0
                        && (data[offset + 6] & 0xF0) == 0 && data[offset + 16] <= EtgMultiplayerPlugin.MaxPeers
                        && Port.ReadParticipantId(data, offset + 24) != Guid.Empty;
                    break;
                case Port.MsgReject:
                    if (entry == PacketEntry.Shape) return false;
                    valid = data[offset + 6] == Port.RejectReasonRemoved
                        ? length == 40 && data[offset + 7] == ProtocolRevision && data[offset + 5] == 0
                            && Port.ReadParticipantId(data, offset + 24) != Guid.Empty
                        : length == Port.PacketSize;
                    break;
                case Port.MsgHello:
                    if (entry == PacketEntry.Shape) return false;
                    // Historical layouts still reach the explicit version rejection.
                    valid = length == 40 || length == 44 || length == 60
                        || length == ContentManifest.HelloSize || length == ContentManifest.HelloSize + 16;
                    break;
                case Port.MsgRecoveryHandshake:
                    if (entry == PacketEntry.Shape) return false;
                    valid = length == Port.RecoveryHandshakeSize && data[offset + 7] == ProtocolRevision
                        && (data[offset + 6] == 1 || data[offset + 6] == 2);
                    break;
                case Port.MsgCheckpoint:
                    if (entry == PacketEntry.Shape) return false;
                    valid = Port.Checkpoint(PacketInput.Exact(data, offset, length));
                    break;
                case Port.MsgLobbyReady:
                case Port.MsgLobbyState:
                case Port.MsgLobbyAck:
                case Port.MsgLobbyName:
                case Port.MsgLobbyFoyerReady:
                case Port.MsgLobbyGameplayBegin:
                case Port.MsgLobbyKick:
                    if (entry == PacketEntry.Shape) return false;
                    valid = FoyerLobbyRules.ValidateShape(PacketInput.Exact(data, offset, length), ProtocolRevision);
                    break;

                // Structural validity does not admit a bare 0x2C at HandlePacketRange.
                case StateFrameCoalesceWire.Message:
                    valid = StateFrameCoalesceWire.IsValidPacket(data, offset, length);
                    break;
                case CoopSignalWire.Message:
                    valid = CoopSignalWire.ValidPayloadRange(data, offset, length);
                    break;
                case Port.MsgSettlement:
                    // Byte 7 is the end reason, not the protocol revision.
                    valid = length == Port.SettlementHeaderSize + 4 * Port.SettlementRecordSize
                        && data[offset + 6] == 4 && data[offset + Port.SettlementProtocolOffset] == ProtocolRevision;
                    break;
                case Port.MsgSettlementAck:
                    valid = length == Port.SettlementAckSize && data[offset + 7] == ProtocolRevision;
                    break;
                case Port.MsgFinalStatsReady:
                    valid = length == Port.PacketSize;
                    break;
                case Port.MsgFoyerShortcutSync:
                    valid = FoyerShortcutWire.IsComplete(data, offset, length);
                    break;
                default:
                    return false;
            }
            return true;
        }
    }
}
