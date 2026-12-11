namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TryValidateLowWorldRange(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            switch (opcode)
            {
                case ProjectileDescriptorWire.MsgEnemyTerminalDefinition:
                    ushort owner;
                    uint catalog, fingerprint;
                    ProjectileDescriptorWire.DescriptorError descriptorError;
                    valid = ProjectileDescriptorWire.ValidateTerminalDefinitionRange(data, offset, length, ProtocolRevision,
                        out owner, out catalog, out fingerprint, out descriptorError);
                    return true;
                case MsgEnemyShardBurst:
                    valid = ValidateEnemyShardBurst(data, ProtocolRevision, offset, length);
                    return true;
                case EnemyChildAnimationWire.Message:
                    valid = EnemyChildAnimationWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case ConsumablePickupVfxWire.Message:
                    valid = ConsumablePickupVfxWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case EnemyTransmogrifyWire.Message:
                    valid = EnemyTransmogrifyWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgEnemyHit:
                    valid = IsCompleteLowEnemyHit(data, offset, length);
                    return true;
                case InstantSlowWire.Message:
                    valid = InstantSlowWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerDownwellAfterImageEvent:
                    valid = PlayerDownwellAfterImageWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case CompanionPetWire.Message:
                    valid = CompanionPetWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerBattleStandardState:
                    valid = PlayerBattleStandardWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerCosmic:
                    valid = PlayerCosmicWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerRageFaceState:
                case MsgPlayerRageFaceEvent:
                    valid = PlayerRageFaceWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerJetpackState:
                    valid = PlayerJetpackWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgGunLightState:
                    valid = GunLightWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgTalkingGunState:
                    valid = TalkingGunWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgBlackHoleState:
                case MsgBlackHoleEnd:
                    valid = BlackHolePresentationWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgInstantSingleVisual:
                    valid = InstantSingleVisualWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case CoopSignalWire.Message:
                    valid = CoopSignalWire.ValidPayloadRange(data, offset, length);
                    return true;
                case CompatAttachedVfxWire.Message:
                    valid = CompatAttachedVfxWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgCompatProjectileImpactVfx:
                    CompatProjectileImpactVfxEvent impact;
                    valid = CompatProjectileImpactVfxWire.TryReadRange(data, offset, length, ProtocolRevision, out impact);
                    return true;
                case CompatExploderVfxWire.Message:
                    CompatExploderVfxWire.Frame explosion;
                    valid = CompatExploderVfxWire.TryReadRange(data, offset, length, ProtocolRevision, out explosion);
                    return true;
                case MsgCompatPersistentVisual:
                    valid = CompatPersistentVisualWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case CompatWorldPointVfxWire.Message:
                    valid = CompatWorldPointVfxWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgGoopOps:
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
                    valid = GoopWire.ValidateRequestRange(data, offset, length, ProtocolRevision, out requestError);
                    return true;
                case MsgGoopBaselineBegin:
                    uint baseline, tick;
                    int chunks;
                    GoopWireError beginError;
                    valid = GoopWire.ValidateBaselineBeginRange(data, offset, length, ProtocolRevision,
                        out baseline, out tick, out chunks, out beginError);
                    return true;
                case MsgGoopBaselineEnd:
                    PacketSlice end = new PacketSlice(data, offset, length);
                    GoopWireError endError;
                    valid = length == GoopWire.BaselineEndSize && GoopWire.ValidateBaselineEndRange(data, offset, length,
                        ProtocolRevision, end.ReadUInt32(6), end.ReadUInt32(10), out endError);
                    return true;
                case MsgSettlement:
                    PacketSlice settlement = new PacketSlice(data, offset, length);
                    valid = length == SettlementHeaderSize + 4 * SettlementRecordSize && settlement[6] == 4
                        && settlement[SettlementProtocolOffset] == ProtocolRevision;
                    return true;
                case PlayerCheeseWire.Message:
                    valid = PlayerCheeseWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case PlayerCardboardWire.Message:
                    valid = PlayerCardboardWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case ProjectileDestroyAudioWire.Message:
                    valid = ProjectileDestroyAudioWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgPlayerCigaretteState:
                case MsgPlayerCigaretteEvent:
                    valid = PlayerCigaretteWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case NpcOxSourceWire.Message:
                    valid = NpcOxSourceWire.IsValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case NpcDoctorWire.Message:
                    valid = NpcDoctorWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case CrestOfferingWire.Message:
                    valid = length >= CrestOfferingWire.Header && length <= CrestOfferingWire.Header + 128;
                    return true;
                case NpcTutorialWire.Message:
                    NpcTutorialKill tutorial;
                    valid = NpcTutorialWire.TryReadRange(data, offset, length, ProtocolRevision, out tutorial);
                    return true;
                case BigShotgunWire.Message:
                    valid = BigShotgunWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BabyDragunWire.MsgBabyDragunPose:
                    valid = BabyDragunWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case RatTheftVisualWire.Message:
                    valid = RatTheftVisualWire.IsCompletePacket(data, offset, length, ProtocolRevision);
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }

        private static bool IsCompleteLowEnemyHit(byte[] data, int offset, int length)
        {
            if (length < 32) return false;
            PacketSlice packet = new PacketSlice(data, offset, length);
            switch (packet[6] & 0xFC)
            {
                case EnemyHitInstantSingle:
                    return length == 36 && IsFinite(packet.ReadSingle(32));
                case EnemyHitBlackHoleNova:
                case EnemyHitNativeBlueGuon:
                    return length == 32;
                case EnemyHitWolf:
                    return length == 32 || (length == 52 && packet[32] == 8
                        && packet[33] == 0 && packet[34] == 0 && packet[35] == 0);
                case EnemyHitNativePlayerExplosion:
                    return length == 32 || (length == 52 && packet[32] == 1 && FreezeHitPacketValid(data, offset, length));
                case EnemyHitFreeze:
                    return FreezeHitPacketValid(data, offset, length);
                case EnemyHitDevolver:
                    return length >= 48 && length <= WireProtocol.MaxInnerPayload && (length - 32) % 16 == 0;
                default:
                    return (packet[6] & EnemyHitNativePlayerSword) == 0 || length >= 36;
            }
        }
    }
}
