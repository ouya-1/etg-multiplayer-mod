namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.PlayerPacketAccess;

    internal static class PacketPlayer
    {
        internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            switch (opcode)
            {
                case Port.MsgPlayerState:
                    RoomFootprint footprint;
                    valid = length == Port.PlayerStatePacketSize && data[offset + Port.WeaponFooterOffset] == WireProtocol.Revision
                        && RoomFootprintWire.TryReadAt(data, offset, length, out footprint);
                    return true;
                case WireProtocol.MsgPlayerPoseBatch:
                    const int playerStatePacketSize = Port.PlayerStatePacketSize;
                    // Slice and Shape copy even an exact array, but never beyond the inner budget.
                    valid = entry == PacketEntry.Whole
                        ? PlayerPoseBatchWire.Valid(data, playerStatePacketSize)
                        : length <= WireProtocol.MaxInnerPayload
                            && PlayerPoseBatchWire.Valid(PacketInput.BorrowCopy(data, offset, length), playerStatePacketSize);
                    return true;
                case Port.MsgWeaponDescriptor:
                    valid = length == EtgMultiplayerPlugin.WeaponDescriptorSize && data[offset + 6] == WireProtocol.Revision
                        && (data[offset + 7] == EtgMultiplayerPlugin.WeaponDescriptorKindGun || data[offset + 7] == EtgMultiplayerPlugin.WeaponDescriptorKindEmpty);
                    return true;
                case Port.MsgWeaponDescriptorRequest:
                    valid = length == 12 && data[offset + 6] == WireProtocol.Revision && data[offset + 7] == 1;
                    return true;
                case Port.MsgRunStats:
                    valid = PlayerPacketRules.IsCompleteRunStatsPacket(length, data[offset + 6], data[offset + 7],
                        Port.StatsRecordSize, Port.StatsMaxRecordsPerPacket);
                    return true;
                case PlayerDownwellAfterImageWire.EventMessage:
                case PlayerDownwellAfterImageWire.StateMessage:
                    valid = PlayerDownwellAfterImageWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case CompanionPetWire.Message:
                    valid = CompanionPetWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerBattleStandardWire.Message:
                    valid = PlayerBattleStandardWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerCosmicWire.Message:
                    valid = PlayerCosmicWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerRageFaceWire.StateMessage:
                case PlayerRageFaceWire.EventMessage:
                    valid = PlayerRageFaceWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerJetpackWire.Message:
                    valid = PlayerJetpackWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case GunLightWire.Message:
                    valid = GunLightWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case TalkingGunWire.StateMessage:
                    valid = TalkingGunWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case Port.MsgVitalsReport:
                    valid = PlayerPacketRules.IsCompleteVitals0x34Packet(length, Port.VitalsRecordSize);
                    return true;
                case Port.MsgVitalsSnapshot:
                    valid = PlayerPacketRules.IsCompleteVitals0x35Packet(length, data[offset + 6], Port.VitalsRecordSize);
                    return true;
                case Port.MsgCoopLife:
                    valid = data[offset + 6] == 4 && length == 16 + 4 * Port.CoopLifeRecordSize;
                    return true;
                case Port.MsgRescuePulse:
                    valid = length == WireProtocol.BasePacketSize;
                    return true;
                case PlayerCheeseWire.Message:
                    valid = PlayerCheeseWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerCardboardWire.Message:
                    valid = PlayerCardboardWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerCigaretteWire.StateMessage:
                case PlayerCigaretteWire.EventMessage:
                    valid = PlayerCigaretteWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case Port.MsgPlayerViewport:
                    valid = PlayerPacketRules.IsCompletePlayerViewportSlice(new PacketSlice(data, offset, length), EtgMultiplayerPlugin.MaxPeers);
                    return true;
                case Port.MsgSpectrePhase:
                    valid = PlayerPacketRules.IsCompleteSpectrePhasePacket(length, data[offset + 7], WireProtocol.BasePacketSize);
                    return true;
                case Port.MsgPlayerName:
                    valid = Port.Name(data, offset, length);
                    return true;
                case PlayerStatsWire.MsgPlayerStats:
                case PlayerStatsWire.MsgPlayerStatsSnapshot:
                    valid = PlayerStatsWire.ValidateRange(data, offset, length, opcode, WireProtocol.Revision);
                    return true;
                case CompanionsWire.MsgState:
                    valid = CompanionsWire.IsStateShapeSlice(new PacketSlice(data, offset, length), WireProtocol.Revision);
                    return true;
                case CompanionsWire.MsgEnds:
                    valid = CompanionsWire.IsEndsShapeSlice(new PacketSlice(data, offset, length), WireProtocol.Revision);
                    return true;
                case PlayerImpactAudioWire.Message:
                    valid = PlayerImpactAudioWire.Validate(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerBurnBurstWire.Message:
                    valid = PlayerBurnBurstWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerItemPoofWire.Message:
                    valid = PlayerItemPoofWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case Port.MsgSuperhotState:
                case Port.MsgSuperhotReport:
                    valid = PlayerPacketRules.IsCompleteSuperhotPacket(data, offset, length,
                        opcode == Port.MsgSuperhotReport, WireProtocol.BasePacketSize);
                    return true;
                case ScarfMeshWire.Message:
                    valid = ScarfMeshWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerDustWire.Message:
                    valid = PlayerDustWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case PlayerArmorDropWire.Message:
                    valid = PlayerArmorDropWire.ValidSlice(new PacketSlice(data, offset, length), WireProtocol.Revision);
                    return true;
                case Port.MsgHuntProgress:
                case Port.MsgHuntProgressAck:
                    valid = PlayerPacketRules.HuntProgressPacketValidSlice(new PacketSlice(data, offset, length), Port.MsgHuntProgressAck);
                    return true;
                case Port.MsgEnemyKillProgress:
                case Port.MsgEnemyKillProgressAck:
                    valid = Port.EnemyKillProgress(new PacketSlice(data, offset, length));
                    return true;
                case Port.MsgBossFlagProgress:
                case Port.MsgBossFlagProgressAck:
                    valid = Port.BossFlagProgress(new PacketSlice(data, offset, length));
                    return true;
                case GunSoulResetWire.Message:
                    valid = GunSoulResetWire.IsCompleteSlice(new PacketSlice(data, offset, length), WireProtocol.Revision);
                    return true;
                case GunSoulResetWire.AckMessage:
                    valid = length == 12 && data[offset + 7] == WireProtocol.Revision
                        && data[offset + 5] >= 1 && data[offset + 5] <= 4;
                    return true;
                case GunSoulResetWire.BonfireMessage:
                    valid = length == 16 && data[offset + 7] == WireProtocol.Revision;
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }
    }
}
