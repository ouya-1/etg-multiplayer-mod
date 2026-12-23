using System;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.WorldPacketAccess;

    internal static class WorldPacketShapePolicy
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
                case Port.MsgFloorDescriptor:
                    if (entry == PacketEntry.Shape) return false;
                    valid = CompatCustomFloorWire.IsCompletePacket(whole ? data : PacketInput.Exact(data, offset, length));
                    return true;
                case WireProtocol.MsgWorldEnvelope:
                    if (entry == PacketEntry.Shape) return false;
                    valid = WorldEnvelopeReceiver.IsComplete(data, offset, length);
                    return true;
                case Port.MsgFloorReady:
                case Port.MsgRoomSeal:
                    valid = length >= Port.PacketSize;
                    return true;
                case GoopWire.MsgGoopOps:
                    if (whole)
                    {
                        valid = GoopWire.ValidateShape(data, WireProtocol.Revision);
                        return true;
                    }
                    GoopWireError opsError;
                    byte failedKind;
                    ulong failedOpId;
                    float failedAx, failedAy;
                    valid = GoopWire.ValidateOpsRange(data, offset, length, WireProtocol.Revision, null,
                        out opsError, out failedKind, out failedOpId, out failedAx, out failedAy);
                    if (!valid && opsError == GoopWireError.AreaOutOfRange)
                        Port.LogGoopOpsAreaOutOfRange("wire-range", failedKind, failedOpId, failedAx, failedAy, length);
                    return true;
                case GoopWire.MsgGoopRequest:
                    GoopWireError requestError;
                    valid = length == GoopWire.RequestSize
                        ? GoopWire.ValidateRequestRange(data, offset, length, WireProtocol.Revision, out requestError)
                        : GoopWire.GunRequestValid(data, offset, length, WireProtocol.Revision);
                    return true;
                case GoopWire.MsgGoopDefinitions:
                    valid = GoopWire.ValidateDefinitionsShape(data, offset, length, WireProtocol.Revision);
                    return true;
                case GoopWire.MsgGoopBaselineBegin:
                    uint baseline, tick;
                    int chunks;
                    GoopWireError beginError;
                    valid = GoopWire.ValidateBaselineBeginRange(data, offset, length, WireProtocol.Revision,
                        out baseline, out tick, out chunks, out beginError);
                    return true;
                case GoopWire.MsgGoopChunk:
                    valid = GoopWire.ValidateChunkShape(data, offset, length, WireProtocol.Revision);
                    return true;
                case GoopWire.MsgGoopBaselineEnd:
                    GoopWireError endError;
                    valid = length == GoopWire.BaselineEndSize && GoopWire.ValidateBaselineEndRange(data, offset, length,
                        WireProtocol.Revision, packet.ReadUInt32(6), packet.ReadUInt32(10), out endError);
                    return true;
                case CrestOfferingWire.Message:
                    valid = length >= CrestOfferingWire.Header && length <= CrestOfferingWire.Header + 128;
                    return true;
                case Port.MsgRoomState:
                    valid = IsCompleteRoomStatePacket(length, count, revision);
                    return true;
                case Port.MsgTableFlip:
                    valid = IsCompleteTableFlipSlice(packet);
                    return true;
                case Port.MsgEnvironmentState:
                    valid = IsCompleteEnvironmentStateSlice(packet);
                    return true;
                case MovingHazardWire.Message:
                    valid = MovingHazardWire.ValidSlice(packet, WireProtocol.Revision);
                    return true;
                case Port.MsgEnvironmentAck:
                    valid = length == 40 && revision == WireProtocol.Revision && count <= Port.EnvironmentAckBusy;
                    return true;
                case GoopWire.MsgGoopBaselineApplied:
                    uint baselineId, aggregate;
                    ushort floor;
                    int cells;
                    GoopWireError error;
                    valid = GoopWire.ValidateBaselineAppliedRange(data, offset, length, WireProtocol.Revision,
                        out baselineId, out floor, out cells, out aggregate, out error);
                    return true;
                case Port.MsgCorpseState:
                    valid = count <= Port.CorpseMaxRecordsPerPacket && revision == WireProtocol.Revision
                        && length == 8 + count * Port.CorpseRecordSize;
                    return true;
                case Port.MsgCorpseRemove:
                    valid = count <= Port.CorpseRemovalMaxPerPacket && revision == WireProtocol.Revision && length == 8 + count * 2;
                    return true;
                case Port.MsgCorpseKick:
                    valid = count <= 30 && revision == WireProtocol.Revision && length == 8 + count * Port.CorpseKickRecordSize;
                    return true;
                case Port.MsgCorpseBlastFx:
                    valid = length >= Port.CorpseBlastFxHeader && count <= Port.CorpseBlastFxMaxPoints
                        && revision == WireProtocol.Revision && length == Port.CorpseBlastFxHeader + count * Port.CorpseBlastFxPointSize;
                    return true;
                case Port.MsgMineCartRequest:
                    valid = length == Port.MineCartPacketSize && revision == WireProtocol.Revision
                        && count >= Port.MineCartOpBoard && count <= Port.MineCartOpPose;
                    return true;
                case Port.MsgMineCartState:
                    valid = length == Port.MineCartPacketSize && revision == WireProtocol.Revision && count == Port.MineCartKindState
                        && packet[Port.MineCartRiderCountOffset] <= Port.MineCartCapacity
                        && (packet[Port.MineCartDriverOffset] == Port.MineCartNoDriver || packet[Port.MineCartDriverOffset] <= Port.MaxPeers);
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
                    valid = MapTeleportWire.IsRequestSlice(packet, WireProtocol.Revision);
                    return true;
                case MapTeleportWire.MsgMapTeleportVerdict:
                    valid = MapTeleportWire.IsVerdictSlice(packet, WireProtocol.Revision);
                    return true;
                case GenerationAuthorityWire.MsgGenAuthority:
                    GenerationAuthorityWire.Header generation;
                    valid = GenerationAuthorityWire.TryReadHeaderRange(data, offset, length, out generation);
                    return true;
                case RoomLightingWire.Message:
                    valid = RoomLightingWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case KickableKickAudioWire.Message:
                    valid = KickableKickAudioWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case ForgeHammerWire.Message:
                    valid = length >= ForgeHammerWire.Size && packet[37] <= ForgeHammerWire.MaxImpactProjectiles
                        && length == ForgeHammerWire.Size + packet[37] * 4;
                    return true;
                case ChallengeRoomWire.Message:
                    valid = packet[5] == ChallengePlaceableWire.Kind
                        ? ChallengePlaceableWire.ValidSlice(packet, WireProtocol.Revision) : ChallengeRoomWire.IsValidSlice(packet);
                    return true;
                case AdrenalineWire.Message:
                    valid = AdrenalineWire.ValidSlice(packet, WireProtocol.Revision);
                    return true;
                case ChallengeCircleWire.Message:
                    valid = whole ? ChallengeCircleWire.IsShapeValid(data, WireProtocol.Revision)
                        : ChallengeCircleWire.IsShapeValidSlice(packet);
                    return true;
                case PastSceneWire.Message:
                case PastSceneWire.MsgPastSceneControl:
                    valid = PastSceneWire.ValidPacketRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case DrillRoomWire.Message:
                    valid = DrillRoomWire.Valid(data, offset, length, WireProtocol.Revision);
                    return true;
                case MinigameAuthorityWire.Message: // Whole-table alias: MsgMinigameAuthority (0xF9).
                    valid = MinigameAuthorityWire.ValidSlice(packet, WireProtocol.Revision);
                    return true;
                case CoopPastDuelWire.Message:
                    valid = CoopPastDuelWire.IsCompleteSlice(packet, WireProtocol.Revision);
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsCompleteRoomStatePacket(int length, byte roomCount, byte revision)
        {
            return revision == WireProtocol.Revision && roomCount <= 128
                && length == 12 + roomCount * Port.RoomRecordSize;
        }

        private static bool IsCompleteTableFlipSlice(PacketSlice data)
        {
            return data.Length == 32 && data[7] == WireProtocol.Revision && data[6] <= 1
                && (data[6] == 1 || (data[27] == 255
                    ? data.ReadUInt32(28) == 0
                    : data[27] <= Port.MaxPeers && data.ReadUInt32(28) != 0));
        }

        private static bool IsCompleteEnvironmentStateSlice(PacketSlice data)
        {
            if (data.Length >= 26 && (data[25] == 22 || data[25] == 23))
                return IsCompleteCustomChestSlice(data);
            if (data.Length >= RatTrapdoorWire.Header && data[25] == RatTrapdoorWire.EnvironmentKind)
                return RatTrapdoorWire.ValidSlice(data, WireProtocol.Revision);
            if (data.Length == RatBossRoomWire.Size && data[25] == RatBossRoomWire.EnvironmentKind)
                return RatBossRoomWire.ValidSlice(data, WireProtocol.Magic, WireProtocol.Revision);
            return NpcPersonalVariantWire.Recognizes(data) ? NpcPersonalVariantWire.IsValid(data)
                : (data.Length == 40 || data.Length == Port.BossRewardChestPacketSize
                    && data[25] == Port.EnvironmentChest && (data[27] & 8) != 0) && data[7] == WireProtocol.Revision
                && (data[25] != TorchWire.EnvironmentKind || TorchWire.ValidSlice(data, WireProtocol.Revision))
                && (data[25] != DemonFaceWaterWire.EnvironmentKind || DemonFaceWaterWire.ValidSlice(data, WireProtocol.Revision))
                && (data[25] != NpcBlocknerWire.EnvironmentKind || NpcBlocknerWire.ValidSlice(data, WireProtocol.Revision))
                && (data[25] != Port.BigShotgunEnvironmentKind || BigShotgunWire.ValidRequestSlice(data, WireProtocol.Revision))
                && (data[25] != CrestDoorWire.EnvironmentKind
                    || CrestDoorWire.IsCompletePacketSlice(data, WireProtocol.Magic, WireProtocol.Revision));
        }

        private static bool IsCompleteCustomChestSlice(PacketSlice data)
        {
            bool reconnect = data[25] == CompatChestReconnectWire.EnvironmentKind;
            int header = reconnect ? CompatChestReconnectWire.Header : CompatCustomChestWire.Header;
            if (data.Length < header + 3 || data.ReadUInt32(0) != WireProtocol.Magic || data[4] != Port.MsgEnvironmentState
                || data[5] != 0 || data[6] != 0 || data[7] != WireProtocol.Revision || data[24] != 1)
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
