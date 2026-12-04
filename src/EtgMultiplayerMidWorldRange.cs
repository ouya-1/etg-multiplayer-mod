namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TryValidateMidWorldRange(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            PacketSlice packet = new PacketSlice(data, offset, length);
            switch (opcode)
            {
                case MsgRocketState:
                case MsgRocketEnd:
                    valid = IsCompleteRocketPacketSlice(packet);
                    return true;
                case MsgPlayerMesh:
                    valid = IsCompletePlayerMeshSlice(packet);
                    return true;
                case MsgPlayerViewport:
                    valid = IsCompletePlayerViewportSlice(packet);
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
                case MsgPlayerName:
                    valid = Instance != null && IsCompletePlayerNamePacketSlice(packet);
                    return true;
                case MsgGoopBaselineApplied:
                    uint baselineId, aggregate;
                    ushort floor;
                    int cells;
                    GoopWireError error;
                    valid = GoopWire.ValidateBaselineAppliedRange(data, offset, length, ProtocolRevision,
                        out baselineId, out floor, out cells, out aggregate, out error);
                    return true;
                case MsgEnemyStatus:
                    valid = ValidEnemyStatusPacketSlice(packet);
                    return true;
                case MsgJammedAssign:
                    valid = JammedRules.IsAssignShapeSlice(packet, ProtocolRevision);
                    return true;
                case MsgJammedState:
                    valid = JammedRules.IsStateShapeSlice(packet, ProtocolRevision);
                    return true;
                case MsgLotJState:
                    valid = LordOfTheJammedRules.IsStateShapeSlice(packet, ProtocolRevision);
                    return true;
                case MsgLotJPulse:
                    valid = LordOfTheJammedRules.IsPulseShapeSlice(packet, ProtocolRevision);
                    return true;
                case ShrineRules.MsgUse:
                    valid = ShrineRules.IsUseShapeSlice(packet, ProtocolRevision);
                    return true;
                case ShrineRules.MsgState:
                    valid = ShrineRules.IsStateShapeSlice(packet, ProtocolRevision);
                    return true;
                case ChestCarryWire.MsgChestCarry:
                    valid = ChestCarryWire.ValidateCarrySlice(packet);
                    return true;
                case ChestCarryWire.MsgChestCarryAck:
                    valid = ChestCarryWire.ValidateCarryAckSlice(packet);
                    return true;
                case ChestCarryWire.MsgChestCarryRemove:
                    valid = ChestCarryWire.ValidateCarryRemoveSlice(packet);
                    return true;
                case CompanionsWire.MsgState:
                    valid = CompanionsWire.IsStateShapeSlice(packet, ProtocolRevision);
                    return true;
                case CompanionsWire.MsgEnds:
                    valid = CompanionsWire.IsEndsShapeSlice(packet, ProtocolRevision);
                    return true;
                default:
                    valid = false;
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
