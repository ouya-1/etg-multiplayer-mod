namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TryValidateTopWorldRange(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            PacketSlice packet = new PacketSlice(data, offset, length);
            switch (opcode)
            {
                case GripMasterBanishWire.Message:
                    valid = length == GripMasterBanishWire.Size;
                    return true;
                case MsgPlayerArmorDrop:
                    valid = PlayerArmorDropWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                case MsgHuntProgress:
                case MsgHuntProgressAck:
                    valid = HuntProgressPacketValidSlice(packet);
                    return true;
                case MsgEnemyKillProgress:
                case MsgEnemyKillProgressAck:
                    valid = EnemyKillProgressPacketValidSlice(packet);
                    return true;
                case MsgBossFlagProgress:
                case MsgBossFlagProgressAck:
                    valid = BossFlagProgressPacketValidSlice(packet);
                    return true;
                case ChallengeRoomWire.Message:
                    valid = packet[5] == ChallengePlaceableWire.Kind
                        ? ChallengePlaceableWire.ValidSlice(packet, ProtocolRevision) : ChallengeRoomWire.IsValidSlice(packet);
                    return true;
                case AdrenalineWire.Message:
                    valid = AdrenalineWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                case ChallengeCircleWire.Message:
                    valid = ChallengeCircleWire.IsShapeValidSlice(packet);
                    return true;
                case ChallengeFriendlyFireWire.Message:
                    valid = ChallengeFriendlyFireWire.IsCompleteSlice(packet, Magic, ProtocolRevision);
                    return true;
                case GunSoulResetWire.Message:
                    valid = GunSoulResetWire.IsCompleteSlice(packet, ProtocolRevision);
                    return true;
                case FuselierTrapWire.Message:
                    valid = FuselierTrapWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                case BabyDragunWire.Message:
                    valid = BabyDragunWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case PastSceneWire.Message:
                case PastSceneWire.MsgPastSceneControl:
                    valid = PastSceneWire.ValidPacketRange(data, offset, length, ProtocolRevision);
                    return true;
                case DoorLordSceneWire.Message:
                    DoorLordSceneWire.Frame frame;
                    valid = DoorLordSceneWire.TryReadSlice(packet, ProtocolRevision, out frame);
                    return true;
                case HelicopterDeathWire.Message:
                    valid = HelicopterDeathWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                case MinigameAuthorityWire.Message:
                    valid = MinigameAuthorityWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                case CoopPastDuelWire.Message:
                    valid = CoopPastDuelWire.IsCompleteSlice(packet, ProtocolRevision);
                    return true;
                case LichCosmicWire.Message:
                    valid = LichCosmicWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                case ReinforcementVfxWire.Message:
                    valid = ReinforcementVfxWire.ValidSlice(packet, ProtocolRevision);
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }
    }
}
