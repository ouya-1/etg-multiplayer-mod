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
    }
}
