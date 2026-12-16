using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static class CompletePacketScratch
        {
            [ThreadStatic] private static byte[][] buffers;

            internal static byte[] Copy(byte[] data, int offset, int length)
            {
                if (buffers == null) buffers = new byte[WireProtocol.DatagramBudget + 1][];
                byte[] scratch = buffers[length];
                if (scratch == null) scratch = buffers[length] = new byte[length];
                Buffer.BlockCopy(data, offset, scratch, 0, length);
                return scratch;
            }
        }

        private static bool IsCompletePacket(byte[] data, int offset, int length)
        {
            bool valid;
            if (TryValidatePacketRange(data, offset, length, out valid)) return valid;
            if (data[offset + 4] == MsgWorldEnvelope)
                return IsCompleteWorldEnvelopeRange(data, offset, length);
            if (offset == 0 && length == data.Length) return IsCompletePacket(data);
            if (length > WireProtocol.DatagramBudget) return IsCompletePacket(CopyPacket(data, offset, length));
            return IsCompletePacket(CompletePacketScratch.Copy(data, offset, length));
        }

        private static byte[] CopyPacket(byte[] data, int offset, int length)
        {
            byte[] owned = new byte[length];
            Buffer.BlockCopy(data, offset, owned, 0, length);
            return owned;
        }

        private static bool TryValidatePacketRange(byte[] data, int offset, int length, out bool valid)
        {
            valid = false;
            if (data == null || length < 8 || offset < 0 || offset > data.Length - length
                || BitConverter.ToUInt32(data, offset) != Magic) return true;
            return TryValidatePacketShape(data, offset, length, data[offset + 4], out valid);
        }

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            valid = false;
            int header = offset + 6;
            int count = data[header];
            switch (opcode)
            {
                case ProjectileReflectionTransportWire.Message:
                    valid = ProjectileReflectionTransportWire.Validate(data, offset, length);
                    return true;
                case AuthoredAudioDeliveryWire.Message:
                case AuthoredAudioDeliveryWire.AckMessage:
                    valid = AuthoredAudioDeliveryWire.Validate(data, offset, length, ProtocolRevision);
                    return true;
                case PlayerImpactAudioWire.Message:
                    valid = PlayerImpactAudioWire.Validate(data, offset, length, ProtocolRevision);
                    return true;
                case DrillRoomWire.Message:
                    valid = DrillRoomWire.Valid(data, offset, length, ProtocolRevision);
                    return true;
                case StateFrameCoalesceWire.Message:
                    valid = StateFrameCoalesceWire.IsValidPacket(data, offset, length);
                    return true;
                case WireProtocol.MsgPlayerPoseBatch:
                    valid = length <= WireProtocol.MaxInnerPayload
                        && ValidatePlayerPoseBatchPacket(CompletePacketScratch.Copy(data, offset, length));
                    return true;
                case MsgPlayerState:
                    RoomFootprint footprint;
                    valid = length == PlayerStatePacketSize && data[offset + WeaponFooterOffset] == ProtocolRevision
                        && RoomFootprintWire.TryReadAt(data, offset, length, out footprint);
                    return true;
                case MsgEnemySnap:
                    valid = EnemySnapWire.IsCompleteRange(data, offset, length, ProtocolRevision);
                    return true;
                case MsgEnemySpawn:
                    valid = IsCompleteEnemySpawn(data, offset, length);
                    return true;
                case EtgMultiplayerHeartStorageWire.MsgStorage:
                case EtgMultiplayerHeartStorageWire.MsgDeposit:
                case EtgMultiplayerHeartStorageWire.MsgWithdraw:
                    valid = EtgMultiplayerHeartStorageWire.IsCompleteRange(data, offset, length, ProtocolRevision);
                    return true;
                case ProjectileDescriptorCatalog.MsgTemplateCatalog:
                    valid = ProjectileDescriptorCatalog.ValidateCatalogShape(data, offset, length, ProtocolRevision);
                    return true;
                case MsgGoopChunk:
                    valid = GoopWire.ValidateChunkShape(data, offset, length, ProtocolRevision);
                    return true;
                case MsgGoopDefinitions:
                    valid = GoopWire.ValidateDefinitionsShape(data, offset, length, ProtocolRevision);
                    return true;
                case MsgNpcTradeRequest:
                case MsgNpcTradeReply:
                    valid = NpcTradeWire.CompleteRange(data, offset, length);
                    return true;
                case PlayerStatsWire.MsgPlayerStats:
                case PlayerStatsWire.MsgPlayerStatsSnapshot:
                    valid = PlayerStatsWire.ValidateRange(data, offset, length, opcode, ProtocolRevision);
                    return true;
                case MsgProjectileSnapshot:
                    valid = ShotRecordLayout.IsCompleteProjectileAt(data, offset, length);
                    return true;
                case MsgPlayerShots:
                case MsgPlayerShotEnds:
                    valid = IsCompletePlayerShotPacket(data, opcode == MsgPlayerShotEnds, offset, length);
                    return true;
                case MsgVitalsReport:
                    valid = IsCompleteVitals0x34Packet(length);
                    return true;
                case MsgVitalsSnapshot:
                    valid = IsCompleteVitals0x35Packet(length, (byte)count);
                    return true;
                case MsgSuperhotReport:
                case MsgSuperhotState:
                    valid = IsCompleteSuperhotPacket(data, offset, length, opcode);
                    return true;
                case MsgBossState:
                    valid = IsCompleteBossState(length, count, data[header + 1]);
                    return true;
                case MsgRoomState:
                    valid = IsCompleteRoomStatePacket(length, (byte)count, data[header + 1]);
                    return true;
                case MsgSpectrePhase:
                    valid = IsCompleteSpectrePhasePacket(length, data[header + 1]);
                    return true;
                case MsgRunStats:
                    valid = IsCompleteRunStatsPacket(length, (byte)count, data[header + 1]);
                    return true;
                case MsgProjectileRemove:
                    valid = IsCompleteProjectileRemoveRange(data, offset, length);
                    return true;
                case MsgCoinBaseline:
                    valid = CoinBaselineWire.ValidateSlice(new PacketSlice(data, offset, length));
                    return true;
                case PersonalCoinRules.MsgCoinPersonalCredit:
                    valid = PersonalCoinRules.IsValidSlice(data, offset, length, ProtocolRevision);
                    return true;
                case MapTeleportWire.MsgMapTeleportRequest:
                    valid = MapTeleportWire.IsRequestSlice(new PacketSlice(data, offset, length), ProtocolRevision);
                    return true;
                case MapTeleportWire.MsgMapTeleportVerdict:
                    valid = MapTeleportWire.IsVerdictSlice(new PacketSlice(data, offset, length), ProtocolRevision);
                    return true;
                case GhostShotWire.MsgGhostShotIntent:
                case GhostShotWire.MsgGhostShotState:
                case GhostShotWire.MsgGhostShotEnd:
                    valid = GhostShotWire.ValidateShapeSlice(new PacketSlice(data, offset, length), ProtocolRevision);
                    return true;
                default:
                    if (TryValidateSimplePacketRange(data, offset, length, opcode, out valid)) return true;
                    if (opcode < 0x70) return TryValidateLowWorldRange(data, offset, length, opcode, out valid);
                    if (opcode < 0xA0) return TryValidateMidWorldRange(data, offset, length, opcode, out valid);
                    if (opcode >= 0xB0 && opcode < 0xC0) return TryValidateBWorldRange(data, offset, length, opcode, out valid);
                    if (opcode >= 0xE0) return TryValidateTopWorldRange(data, offset, length, opcode, out valid);
                    return TryValidateHighWorldRange(data, offset, length, opcode, out valid);
            }
        }

        private static bool IsCompleteBossState(int length, int count, byte revision)
        {
            return length >= 12 && count <= 12 && revision == ProtocolRevision
                && length == 12 + count * BossRecordSize;
        }

        private static bool IsCompleteRoomStatePacket(int length, byte roomCount, byte revision)
        {
            return revision == WireProtocol.Revision && roomCount <= 128
                && length == 12 + roomCount * RoomRecordSize;
        }

        private static bool IsCompleteRunStatsPacket(int length, byte count, byte revision)
        {
            return revision == WireProtocol.Revision && count <= StatsMaxRecordsPerPacket
                && length == 12 + count * StatsRecordSize;
        }

        private static bool IsCompleteSpectrePhasePacket(int length, byte revision)
        {
            return length == PacketSize && revision == WireProtocol.Revision;
        }

        private static bool IsCompleteVitals0x34Packet(int length)
        {
            return length == 20 + VitalsRecordSize;
        }

        private static bool IsCompleteVitals0x35Packet(int length, byte count)
        {
            // Snapshots allow trailing bytes, unlike fixed-size reports.
            return count <= 4 && length >= 12 + count * VitalsRecordSize;
        }

        private static bool IsCompleteSuperhotPacket(byte[] data, int offset, int length, byte opcode)
        {
            if (length != PacketSize || data[offset + 7] != WireProtocol.Revision || data[offset + 6] > 1)
                return false;
            float multiplier = BitConverter.ToSingle(data, offset + 12);
            // Only reports carry a signed watch count. State uses byte 16 as a cadence marker.
            return BitConverter.ToUInt32(data, offset + 8) != 0 && IsFinite(multiplier)
                && multiplier >= 0f && multiplier <= 1f
                && (opcode != MsgSuperhotReport || BitConverter.ToInt32(data, offset + 16) >= 0);
        }

        private static bool IsCompleteEnemySpawn(byte[] data, int offset, int length)
        {
            return length >= 9 && data[offset + 8] > 0 && length >= 9 + data[offset + 8];
        }

        private static bool IsCompleteProjectileRemoveRange(byte[] data, int offset, int length)
        {
            int count = data[offset + 6], flags = data[offset + 7];
            if (count != 1) return flags == 0 && length == 8 + count * 4;
            if (length == 12) return (flags & 1) == 0;
            if (length != 28 && length != 44) return false;
            if (length == 44 && (flags & 1) == 0) return false;
            if (length == 28 && ((flags & 1) != 0 || (flags & 56) == 0)) return false;
            for (int field = 12; field < length; field += 4)
            {
                if (field < 28 && (flags & 56) == 0)
                {
                    if (BitConverter.ToUInt32(data, offset + field) != 0) return false;
                }
                else if (!IsFinite(BitConverter.ToSingle(data, offset + field))) return false;
            }
            return true;
        }
    }
}
