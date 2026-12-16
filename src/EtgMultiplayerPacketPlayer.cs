namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static class PacketPlayer
        {
            internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
                PacketEntry entry, out bool valid)
            {
                switch (opcode)
                {
                    case MsgPlayerState:
                        RoomFootprint footprint;
                        valid = length == PlayerStatePacketSize && data[offset + WeaponFooterOffset] == ProtocolRevision
                            && RoomFootprintWire.TryReadAt(data, offset, length, out footprint);
                        return true;
                    case WireProtocol.MsgPlayerPoseBatch:
                        // Slice and Shape copy even an exact array, but never beyond the inner budget.
                        valid = entry == PacketEntry.Whole
                            ? ValidatePlayerPoseBatchPacket(data)
                            : length <= WireProtocol.MaxInnerPayload
                                && ValidatePlayerPoseBatchPacket(CompletePacketScratch.Copy(data, offset, length));
                        return true;
                    case MsgWeaponDescriptor:
                        valid = length == WeaponDescriptorSize && data[offset + 6] == ProtocolRevision
                            && (data[offset + 7] == WeaponDescriptorKindGun || data[offset + 7] == WeaponDescriptorKindEmpty);
                        return true;
                    case MsgWeaponDescriptorRequest:
                        valid = length == 12 && data[offset + 6] == ProtocolRevision && data[offset + 7] == 1;
                        return true;
                    case MsgRunStats:
                        valid = IsCompleteRunStatsPacket(length, data[offset + 6], data[offset + 7]);
                        return true;
                    case MsgPlayerDownwellAfterImageEvent:
                    case MsgPlayerDownwellAfterImageState:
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
                    case MsgVitalsReport:
                        valid = IsCompleteVitals0x34Packet(length);
                        return true;
                    case MsgVitalsSnapshot:
                        valid = IsCompleteVitals0x35Packet(length, data[offset + 6]);
                        return true;
                    case MsgCoopLife:
                        valid = data[offset + 6] == 4 && length == 16 + 4 * CoopLifeRecordSize;
                        return true;
                    case MsgRescuePulse:
                        valid = length == PacketSize;
                        return true;
                    case PlayerCheeseWire.Message:
                        valid = PlayerCheeseWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case PlayerCardboardWire.Message:
                        valid = PlayerCardboardWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgPlayerCigaretteState:
                    case MsgPlayerCigaretteEvent:
                        valid = PlayerCigaretteWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgPlayerViewport:
                        valid = IsCompletePlayerViewportSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case MsgSpectrePhase:
                        valid = IsCompleteSpectrePhasePacket(length, data[offset + 7]);
                        return true;
                    case MsgPlayerName:
                        valid = Instance != null && IsCompletePlayerNamePacketSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case PlayerStatsWire.MsgPlayerStats:
                    case PlayerStatsWire.MsgPlayerStatsSnapshot:
                        valid = PlayerStatsWire.ValidateRange(data, offset, length, opcode, ProtocolRevision);
                        return true;
                    case CompanionsWire.MsgState:
                        valid = CompanionsWire.IsStateShapeSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        return true;
                    case CompanionsWire.MsgEnds:
                        valid = CompanionsWire.IsEndsShapeSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        return true;
                    case PlayerImpactAudioWire.Message:
                        valid = PlayerImpactAudioWire.Validate(data, offset, length, ProtocolRevision);
                        return true;
                    case PlayerBurnBurstWire.Message:
                        valid = PlayerBurnBurstWire.ValidateRange(data, offset, length, ProtocolRevision);
                        return true;
                    case PlayerItemPoofWire.Message:
                        valid = PlayerItemPoofWire.ValidateRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgSuperhotState:
                    case MsgSuperhotReport:
                        valid = IsCompleteSuperhotPacket(data, offset, length, opcode);
                        return true;
                    case ScarfMeshWire.Message:
                        valid = ScarfMeshWire.ValidateRange(data, offset, length, ProtocolRevision);
                        return true;
                    case PlayerDustWire.Message:
                        valid = PlayerDustWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgPlayerArmorDrop:
                        valid = PlayerArmorDropWire.ValidSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        return true;
                    case MsgHuntProgress:
                    case MsgHuntProgressAck:
                        valid = HuntProgressPacketValidSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case MsgEnemyKillProgress:
                    case MsgEnemyKillProgressAck:
                        valid = EnemyKillProgressPacketValidSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case MsgBossFlagProgress:
                    case MsgBossFlagProgressAck:
                        valid = BossFlagProgressPacketValidSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case GunSoulResetWire.Message:
                        valid = GunSoulResetWire.IsCompleteSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        return true;
                    case GunSoulResetWire.AckMessage:
                        valid = length == 12 && data[offset + 7] == ProtocolRevision
                            && data[offset + 5] >= 1 && data[offset + 5] <= 4;
                        return true;
                    case GunSoulResetWire.BonfireMessage:
                        valid = length == 16 && data[offset + 7] == ProtocolRevision;
                        return true;
                    default:
                        valid = false;
                        return false;
                }
            }
        }
    }
}
