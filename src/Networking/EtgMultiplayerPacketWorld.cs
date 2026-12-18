using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Entry is a caller decision: even an exact array can arrive through Slice.
        internal enum PacketEntry { Whole, Slice, Shape }

        internal static class PacketInputAccess
        {
            internal static byte[] CopyOwned(byte[] data, int offset, int length)
            {
                return CopyPacket(data, offset, length);
            }

            internal static byte[] CopyScratch(byte[] data, int offset, int length)
            {
                return CompletePacketScratch.Copy(data, offset, length);
            }
        }

        internal static class PacketWorld
        {
            // Inputs already passed the entry's packet/range guards. A false return
            // means no ownership, including special control/envelope Shape paths.
            internal static bool TryValidate(byte[] data, int offset, int length, byte opcode, PacketEntry entry,
                out bool valid)
            {
                valid = false;
                bool whole = entry == PacketEntry.Whole;
                PacketSlice packet = PacketInput.Slice(data, offset, length);
                byte count = packet[6], revision = packet[7];
                switch (opcode)
                {
                    case MsgFloorDescriptor:
                        if (entry == PacketEntry.Shape) return false;
                        valid = IsFloorDescriptorPacket(whole ? data : PacketInput.Exact(data, offset, length));
                        return true;
                    case MsgWorldEnvelope:
                        if (entry == PacketEntry.Shape) return false;
                        valid = IsCompleteWorldEnvelopeRange(data, offset, length);
                        return true;
                    case MsgFloorReady:
                    case MsgRoomSeal:
                        valid = length >= PacketSize;
                        return true;
                    case MsgGoopOps:
                        if (whole)
                        {
                            valid = GoopWire.ValidateShape(data, ProtocolRevision);
                            return true;
                        }
                        GoopWireError opsError;
                        byte failedKind;
                        ulong failedOpId;
                        float failedAx, failedAy;
                        valid = GoopWire.ValidateOpsRange(data, offset, length, ProtocolRevision, null,
                            out opsError, out failedKind, out failedOpId, out failedAx, out failedAy);
                        if (!valid && opsError == GoopWireError.AreaOutOfRange)
                            LogGoopOpsAreaOutOfRange("wire-range", failedKind, failedOpId, failedAx, failedAy, length);
                        return true;
                    case MsgGoopRequest:
                        GoopWireError requestError;
                        valid = length == GoopWire.RequestSize
                            ? GoopWire.ValidateRequestRange(data, offset, length, ProtocolRevision, out requestError)
                            : GoopWire.GunRequestValid(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgGoopDefinitions:
                        valid = GoopWire.ValidateDefinitionsShape(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgGoopBaselineBegin:
                        uint baseline, tick;
                        int chunks;
                        GoopWireError beginError;
                        valid = GoopWire.ValidateBaselineBeginRange(data, offset, length, ProtocolRevision,
                            out baseline, out tick, out chunks, out beginError);
                        return true;
                    case MsgGoopChunk:
                        valid = GoopWire.ValidateChunkShape(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgGoopBaselineEnd:
                        GoopWireError endError;
                        valid = length == GoopWire.BaselineEndSize && GoopWire.ValidateBaselineEndRange(data, offset, length,
                            ProtocolRevision, packet.ReadUInt32(6), packet.ReadUInt32(10), out endError);
                        return true;
                    case CrestOfferingWire.Message:
                        valid = length >= CrestOfferingWire.Header && length <= CrestOfferingWire.Header + 128;
                        return true;
                    case MsgRoomState:
                        valid = IsCompleteRoomStatePacket(length, count, revision);
                        return true;
                    case MsgTableFlip:
                        valid = IsCompleteTableFlipSlice(packet);
                        return true;
                    case MsgEnvironmentState:
                        valid = IsCompleteEnvironmentStateSlice(packet);
                        return true;
                    case MovingHazardWire.Message:
                        valid = MovingHazardWire.ValidSlice(packet, ProtocolRevision);
                        return true;
                    case MsgEnvironmentAck:
                        valid = length == 40 && revision == ProtocolRevision && count <= EnvironmentAckBusy;
                        return true;
                    case MsgGoopBaselineApplied:
                        uint baselineId, aggregate;
                        ushort floor;
                        int cells;
                        GoopWireError error;
                        valid = GoopWire.ValidateBaselineAppliedRange(data, offset, length, ProtocolRevision,
                            out baselineId, out floor, out cells, out aggregate, out error);
                        return true;
                    case MsgCorpseState:
                        valid = count <= CorpseMaxRecordsPerPacket && revision == ProtocolRevision
                            && length == 8 + count * CorpseRecordSize;
                        return true;
                    case MsgCorpseRemove:
                        valid = count <= CorpseRemovalMaxPerPacket && revision == ProtocolRevision && length == 8 + count * 2;
                        return true;
                    case MsgCorpseKick:
                        valid = count <= 30 && revision == ProtocolRevision && length == 8 + count * CorpseKickRecordSize;
                        return true;
                    case MsgCorpseBlastFx:
                        valid = length >= CorpseBlastFxHeader && count <= CorpseBlastFxMaxPoints
                            && revision == ProtocolRevision && length == CorpseBlastFxHeader + count * CorpseBlastFxPointSize;
                        return true;
                    case MsgMineCartRequest:
                        valid = length == MineCartPacketSize && revision == ProtocolRevision
                            && count >= MineCartOpBoard && count <= MineCartOpPose;
                        return true;
                    case MsgMineCartState:
                        valid = length == MineCartPacketSize && revision == ProtocolRevision && count == MineCartKindState
                            && packet[MineCartRiderCountOffset] <= MineCartCapacity
                            && (packet[MineCartDriverOffset] == MineCartNoDriver || packet[MineCartDriverOffset] <= MaxPeers);
                        return true;
                    case DoorLockWire.MsgDoorLockRequest:
                        valid = length == SharedKeyWire.Size ? SharedKeyWire.IsSharedKeyPacket(data, offset, length)
                            : DoorLockWire.ValidateRequestRange(data, offset, length);
                        return true;
                    case DoorLockWire.MsgDoorLockState:
                        valid = length == SharedKeyWire.Size ? SharedKeyWire.IsSharedKeyPacket(data, offset, length)
                            : DoorLockWire.ValidateStateRange(data, offset, length);
                        return true;
                    case MapTeleportWire.MsgMapTeleportRequest:
                        valid = MapTeleportWire.IsRequestSlice(packet, ProtocolRevision);
                        return true;
                    case MapTeleportWire.MsgMapTeleportVerdict:
                        valid = MapTeleportWire.IsVerdictSlice(packet, ProtocolRevision);
                        return true;
                    case MsgGenAuthority:
                        valid = IsCompleteGenAuthorityPacketRange(data, offset, length);
                        return true;
                    case RoomLightingWire.Message:
                        valid = RoomLightingWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case KickableKickAudioWire.Message:
                        valid = KickableKickAudioWire.ValidateRange(data, offset, length, ProtocolRevision);
                        return true;
                    case ForgeHammerWire.Message:
                        valid = length >= ForgeHammerWire.Size && packet[37] <= ForgeHammerWire.MaxImpactProjectiles
                            && length == ForgeHammerWire.Size + packet[37] * 4;
                        return true;
                    case ChallengeRoomWire.Message:
                        valid = packet[5] == ChallengePlaceableWire.Kind
                            ? ChallengePlaceableWire.ValidSlice(packet, ProtocolRevision) : ChallengeRoomWire.IsValidSlice(packet);
                        return true;
                    case AdrenalineWire.Message:
                        valid = AdrenalineWire.ValidSlice(packet, ProtocolRevision);
                        return true;
                    case ChallengeCircleWire.Message:
                        valid = whole ? ChallengeCircleWire.IsShapeValid(data, ProtocolRevision)
                            : ChallengeCircleWire.IsShapeValidSlice(packet);
                        return true;
                    case PastSceneWire.Message:
                    case PastSceneWire.MsgPastSceneControl:
                        valid = PastSceneWire.ValidPacketRange(data, offset, length, ProtocolRevision);
                        return true;
                    case DrillRoomWire.Message:
                        valid = DrillRoomWire.Valid(data, offset, length, ProtocolRevision);
                        return true;
                    case MinigameAuthorityWire.Message: // Whole-table alias: MsgMinigameAuthority (0xF9).
                        valid = MinigameAuthorityWire.ValidSlice(packet, ProtocolRevision);
                        return true;
                    case CoopPastDuelWire.Message:
                        valid = CoopPastDuelWire.IsCompleteSlice(packet, ProtocolRevision);
                        return true;
                    default:
                        return false;
                }
            }

            private static bool IsCompleteTableFlipSlice(PacketSlice data)
            {
                return data.Length == 32 && data[7] == ProtocolRevision && data[6] <= 1
                    && (data[6] == 1 || (data[27] == 255
                        ? data.ReadUInt32(28) == 0
                        : data[27] <= MaxPeers && data.ReadUInt32(28) != 0));
            }

            private static bool IsCompleteEnvironmentStateSlice(PacketSlice data)
            {
                if (data.Length >= 26 && (data[25] == 22 || data[25] == 23))
                    return IsCompleteCustomChestSlice(data);
                if (data.Length >= RatTrapdoorWire.Header && data[25] == RatTrapdoorWire.EnvironmentKind)
                    return RatTrapdoorWire.ValidSlice(data, ProtocolRevision);
                if (data.Length == RatBossRoomWire.Size && data[25] == RatBossRoomWire.EnvironmentKind)
                    return RatBossRoomWire.ValidSlice(data, Magic, ProtocolRevision);
                return IsNpcPersonalVariantPacketSlice(data) ? ValidNpcPersonalVariantPacketSlice(data)
                    : (data.Length == 40 || data.Length == BossRewardChestPacketSize
                        && data[25] == EnvironmentChest && (data[27] & 8) != 0) && data[7] == ProtocolRevision
                    && (data[25] != TorchWire.EnvironmentKind || TorchWire.ValidSlice(data, ProtocolRevision))
                    && (data[25] != DemonFaceWaterWire.EnvironmentKind || DemonFaceWaterWire.ValidSlice(data, ProtocolRevision))
                    && (data[25] != NpcBlocknerWire.EnvironmentKind || NpcBlocknerWire.ValidSlice(data, ProtocolRevision))
                    && (data[25] != BigShotgunEnvironmentKind || ValidBigShotgunRequestSlice(data, ProtocolRevision))
                    && (data[25] != CrestDoorWire.EnvironmentKind
                        || CrestDoorWire.IsCompletePacketSlice(data, Magic, ProtocolRevision));
            }

            private static bool IsCompleteCustomChestSlice(PacketSlice data)
            {
                bool reconnect = data[25] == CompatChestReconnectWire.EnvironmentKind;
                int header = reconnect ? CompatChestReconnectWire.Header : CompatCustomChestWire.Header;
                if (data.Length < header + 3 || data.ReadUInt32(0) != Magic || data[4] != MsgEnvironmentState
                    || data[5] != 0 || data[6] != 0 || data[7] != ProtocolRevision || data[24] != 1)
                    return false;
                int keyLength = data[26];
                if (keyLength < 3 || keyLength > CompatCustomChestWire.MaxKeyBytes
                    || data.Length != header + keyLength || (data[27] & ~1) != 0)
                    return false;
                for (int index = reconnect ? 40 : 28; index < header; index++)
                    if (data[index] != 0) return false;
                float coordinateX = data.ReadSingle(16), coordinateY = data.ReadSingle(20);
                if (data.ReadInt32(8) <= 0 || data.ReadUInt32(12) == 0
                    || float.IsNaN(coordinateX) || float.IsInfinity(coordinateX)
                    || float.IsNaN(coordinateY) || float.IsInfinity(coordinateY))
                    return false;
                if (reconnect && (data.ReadUInt32(28) == 0 || data.ReadInt32(32) <= 0 || data.ReadInt32(36) == 0))
                    return false;
                if (keyLength >= 8 && data[header] == 'j' && data[header + 1] == 'o'
                    && data[header + 2] == 'u' && data[header + 3] == 'r' && data[header + 4] == 'n'
                    && data[header + 5] == 'a' && data[header + 6] == 'l' && data[header + 7] == ':')
                    return false;
                int colon = -1;
                for (int index = 0; index < keyLength; index++)
                {
                    byte value = data[header + index];
                    if (value == ':' && colon < 0) colon = index;
                    else if (!(value >= 'a' && value <= 'z') && !(value >= 'A' && value <= 'Z')
                        && !(value >= '0' && value <= '9') && value != '.' && value != '-' && value != '_')
                        return false;
                }
                return colon > 0 && colon < keyLength - 1;
            }
        }
    }
}
