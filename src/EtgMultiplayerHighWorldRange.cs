namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TryValidateHighWorldRange(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            switch (opcode)
            {
                case DoorLockWire.MsgDoorLockRequest:
                    valid = length == SharedKeyWire.Size
                        ? SharedKeyWire.IsSharedKeyPacket(data, offset, length)
                        : DoorLockWire.ValidateRequestRange(data, offset, length);
                    return true;
                case DoorLockWire.MsgDoorLockState:
                    valid = length == SharedKeyWire.Size
                        ? SharedKeyWire.IsSharedKeyPacket(data, offset, length)
                        : DoorLockWire.ValidateStateRange(data, offset, length);
                    return true;
                case BossPartsWire.MsgBossParts:
                    valid = BossPartsWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BossChildrenWire.MsgBossChildren:
                    valid = BossChildrenWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgGenAuthority:
                    valid = IsCompleteGenAuthorityPacketRange(data, offset, length);
                    return true;
                case BossDeathViewWire.MsgBossDeathView:
                    valid = BossDeathViewWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemySubPartsWire.Message:
                    valid = EnemySubPartsWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyChildAnimWire.Message:
                    valid = EnemyChildAnimWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyChildPoseWire.Message:
                    valid = EnemyChildPoseWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case MeduziCorpseWire.Message:
                    valid = MeduziCorpseWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerDownwellAfterImageState:
                    valid = PlayerDownwellAfterImageWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MeduziPresentationWire.StateMessage:
                    valid = MeduziPresentationWire.ValidStateRange(data, offset, length, ProtocolRevision);
                    return true;
                case MeduziPresentationWire.EventMessage:
                    valid = MeduziPresentationWire.ValidEventRange(data, offset, length, ProtocolRevision);
                    return true;
                case MeduziPresentationWire.ProjectileMessage:
                    valid = MeduziPresentationWire.ValidProjectileRange(data, offset, length, ProtocolRevision);
                    return true;
                case MeduziPresentationWire.AnimationMessage:
                    valid = MeduziPresentationWire.ValidAnimationRange(data, offset, length, ProtocolRevision);
                    return true;
                case BulletKingToadieWire.Message:
                    valid = BulletKingToadieWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BossMusicWire.Message:
                    valid = BossMusicWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BossActorVisualWire.Message:
                    valid = BossActorVisualWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyVfxWire.Message:
                    valid = EnemyVfxWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyChildAnimatorWire.Message:
                    valid = EnemyChildAnimatorWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyDeathDropWire.Message:
                    valid = EnemyDeathDropWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyFormWire.Message:
                    valid = EnemyFormWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case TreadnaughtPresentationWire.Message:
                    valid = TreadnaughtPresentationWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BossDialogueWire.Message:
                    valid = BossDialogueWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case PlayerBurnBurstWire.Message:
                    valid = PlayerBurnBurstWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case PlayerItemPoofWire.Message:
                    valid = PlayerItemPoofWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case KickableKickAudioWire.Message:
                    valid = KickableKickAudioWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case ScarfMeshWire.Message:
                    valid = ScarfMeshWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case PlayerDustWire.Message:
                    valid = PlayerDustWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case ForgeHammerWire.Message:
                    PacketSlice forge = new PacketSlice(data, offset, length);
                    valid = forge.Length >= ForgeHammerWire.Size && forge[37] <= ForgeHammerWire.MaxImpactProjectiles
                        && forge.Length == ForgeHammerWire.Size + forge[37] * 4;
                    return true;
                case StatusCrystalsWire.Message:
                    valid = StatusCrystalsWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case BelloReactionWire.Message:
                    valid = length >= BelloReactionWire.FiringSize && length <= BelloReactionWire.MaxPacketSize;
                    return true;
                case MsgFoyerShortcutSync:
                    valid = IsCompleteFoyerShortcutPacket(data, offset, length);
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }
    }
}
