using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static class PacketSession
        {
            // The caller has already checked the common header and range.
            internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
                PacketEntry entry, out bool valid)
            {
                valid = false;
                switch (opcode)
                {
                    // Shape does not own the outer control or retired messages.
                    case MsgHeartbeat:
                    case MsgLeaveSession:
                    case MsgRestartFoyer:
                        if (entry == PacketEntry.Shape) return false;
                        // Both the original heartbeat and its extended counter tail are legal.
                        valid = length >= PacketSize;
                        break;
                    case MsgSlotAssign:
                        if (entry == PacketEntry.Shape) return false;
                        valid = TeamEntryWire.Valid(PacketInput.Exact(data, offset, length), ProtocolRevision);
                        break;
                    case MsgSessionStart:
                    case MsgFloorSync:
                        return entry != PacketEntry.Shape;
                    case MsgIdentity:
                        if (entry == PacketEntry.Shape) return false;
                        valid = IsCompleteIdentityPacket(PacketInput.Exact(data, offset, length));
                        break;
                    case MsgRoster:
                        if (entry == PacketEntry.Shape) return false;
                        valid = length == PacketSize + 16 && data[offset + 5] == 0
                            && data[offset + 7] == ProtocolRevision && (data[offset + 6] & 1) != 0
                            && (data[offset + 6] & 0xF0) == 0 && data[offset + 16] <= MaxPeers
                            && ReadParticipantId(data, offset + 24) != Guid.Empty;
                        break;
                    case MsgReject:
                        if (entry == PacketEntry.Shape) return false;
                        valid = data[offset + 6] == RejectReasonRemoved
                            ? length == 40 && data[offset + 7] == ProtocolRevision && data[offset + 5] == 0
                                && ReadParticipantId(data, offset + 24) != Guid.Empty
                            : length == PacketSize;
                        break;
                    case MsgHello:
                        if (entry == PacketEntry.Shape) return false;
                        // Historical layouts still reach the explicit version rejection.
                        valid = length == 40 || length == 44 || length == 60
                            || length == ContentManifest.HelloSize || length == ContentManifest.HelloSize + 16;
                        break;
                    case MsgRecoveryHandshake:
                        if (entry == PacketEntry.Shape) return false;
                        valid = length == RecoveryHandshakeSize && data[offset + 7] == ProtocolRevision
                            && (data[offset + 6] == 1 || data[offset + 6] == 2);
                        break;
                    case MsgCheckpoint:
                        if (entry == PacketEntry.Shape) return false;
                        valid = IsCompleteCheckpointPacket(PacketInput.Exact(data, offset, length));
                        break;
                    case MsgLobbyReady:
                    case MsgLobbyState:
                    case MsgLobbyAck:
                    case MsgLobbyName:
                    case MsgLobbyFoyerReady:
                    case MsgLobbyGameplayBegin:
                    case MsgLobbyKick:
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
                    case MsgSettlement:
                        // Byte 7 is the end reason, not the protocol revision.
                        valid = length == SettlementHeaderSize + 4 * SettlementRecordSize
                            && data[offset + 6] == 4 && data[offset + SettlementProtocolOffset] == ProtocolRevision;
                        break;
                    case MsgSettlementAck:
                        valid = length == SettlementAckSize && data[offset + 7] == ProtocolRevision;
                        break;
                    case MsgFinalStatsReady:
                        valid = length == PacketSize;
                        break;
                    case MsgFoyerShortcutSync:
                        valid = IsCompleteFoyerShortcutPacket(data, offset, length);
                        break;
                    default:
                        return false;
                }
                return true;
            }
        }
    }
}
