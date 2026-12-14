using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TryValidateSimplePacketRange(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            int count = data[offset + 6];
            byte revision = data[offset + 7];
            switch (opcode)
            {
                case MsgFloorReady:
                case MsgRoomSeal:
                case MsgEnemyHitAck:
                case MsgProjectileContact:
                case MsgProjectileContactAck:
                    valid = length >= PacketSize;
                    return true;
                case MsgRocketAck:
                case MsgBossAssemblyAck:
                case MsgPickupShare:
                case MsgPickupShareResult:
                case MsgRescuePulse:
                case MsgFinalStatsReady:
                case MsgPickupClaim:
                case MsgPickupAck:
                case MsgPickupDropAck:
                case MsgPickupReject:
                case MsgPickupRetract:
                    valid = length == PacketSize;
                    return true;
                case MsgEnemyRequest:
                    valid = length >= 8 + 2 * count;
                    return true;
                case MsgEnemyRemove:
                    valid = IsCompleteSimpleEnemyRemove(data, offset, length, count);
                    return true;
                case MsgEnemyDeath:
                    valid = length == DeathStreamWire.DeathHeaderSize + DeathStreamWire.DeathRecordSize * count
                        + DeathStreamWire.StreamSeqSize;
                    return true;
                case DeathStreamWire.MsgDeathAck:
                    valid = length == DeathStreamWire.AckSize && revision == ProtocolRevision;
                    return true;
                case EnemyHealthWire.Message:
                    valid = IsCompleteSimpleEnemyHealth(data, offset, length, count, revision);
                    return true;
                case ProjectileDescriptorCatalog.MsgTemplateCatalogRequest:
                    valid = length == ProjectileDescriptorCatalog.RequestSize && data[offset + 5] == ProtocolRevision;
                    return true;
                case MsgWeaponDescriptor:
                    valid = length == WeaponDescriptorSize && count == ProtocolRevision
                        && (revision == WeaponDescriptorKindGun || revision == WeaponDescriptorKindEmpty);
                    return true;
                case MsgWeaponDescriptorRequest:
                    valid = length == 12 && count == ProtocolRevision && revision == 1;
                    return true;
                case MsgCoinSpawn:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinSpawnPacketSize);
                    return true;
                case MsgCoinClaim:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinClaimPacketSize);
                    return true;
                case MsgCoinGrant:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinGrantPacketSize);
                    return true;
                case MsgCoinRemove:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinRemovePacketSize);
                    return true;
                case MsgCoinGrantAck:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinGrantAckPacketSize);
                    return true;
                case MsgCoinLedger:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinLedgerPacketSize);
                    return true;
                case MsgCoinAnnounce:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinAnnouncePacketSize);
                    return true;
                case MsgCoinAdopt:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinAdoptPacketSize);
                    return true;
                case MsgCoinResult:
                    valid = IsCompleteSimpleCoin(data, offset, length, CoinResultPacketSize);
                    return true;
                case MsgPickupSpawn:
                case MsgPickupDrop:
                case MsgPickupRemove:
                    valid = IsCompleteSimplePickupState(data, offset, length, opcode, revision);
                    return true;
                case MsgSellPickup:
                    valid = IsCompleteSimpleSellPickup(data, offset, length, revision);
                    return true;
                case MsgSellControl:
                    valid = IsCompleteSimpleSellControl(data, offset, length, count, revision);
                    return true;
                case MsgActiveItemUse:
                case MsgActiveItemUsed:
                case MsgDamageCredit:
                    valid = length == ActiveItemUseDatagramSize && revision == ProtocolRevision;
                    return true;
                case MsgSpiceState:
                    valid = length == 12 && data[offset + 5] <= MaxPeers && count <= 4 && revision == ProtocolRevision
                        && BitConverter.ToUInt32(data, offset + 8) != 0;
                    return true;
                case MsgCloverReport:
                    valid = length == 12 && data[offset + 5] > 0 && data[offset + 5] <= MaxPeers
                        && (count & ~RewardPassiveHoldingMask) == 0 && revision == ProtocolRevision
                        && BitConverter.ToUInt32(data, offset + 8) != 0;
                    return true;
                case MsgCoopLife:
                    valid = count == 4 && length == 16 + 4 * CoopLifeRecordSize;
                    return true;
                case MsgSettlementAck:
                    valid = length == SettlementAckSize && revision == ProtocolRevision;
                    return true;
                case MsgBossAssembly:
                    valid = length == BossAssemblyPacketSize && revision == ProtocolRevision;
                    return true;
                case MsgPlayerMeshEnds:
                    valid = count > 0 && count <= 240 && revision == ProtocolRevision && length == 8 + count * 4;
                    return true;
                case MsgBlankBossCap:
                    // Only validate the outer shape here. Decode BBC1 after verifying the host.
                    valid = length == WireProtocol.BlankBossCapPacketSize && revision == ProtocolRevision
                        && data[offset + 5] == 0 && count == 0;
                    return true;
                case MsgBlankUsed:
                    valid = length >= BlankDatagramSize && revision == ProtocolRevision
                        && length == Math.Max(BlankDatagramSize,
                            BlankCapabilityIdsOffset + data[offset + BlankCapabilityCountOffset] * 4);
                    return true;
                case MsgBlankAck:
                    valid = length == 16 && revision == ProtocolRevision && count <= 2;
                    return true;
                case MsgEnvironmentAck:
                    valid = length == 40 && revision == ProtocolRevision && count <= EnvironmentAckBusy;
                    return true;
                case MsgCorpseRemove:
                    valid = count <= CorpseRemovalMaxPerPacket && revision == ProtocolRevision && length == 8 + count * 2;
                    return true;
                case MsgCorpseState:
                    valid = count <= CorpseMaxRecordsPerPacket && revision == ProtocolRevision
                        && length == 8 + count * CorpseRecordSize;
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
                        && data[offset + MineCartRiderCountOffset] <= MineCartCapacity
                        && (data[offset + MineCartDriverOffset] == MineCartNoDriver || data[offset + MineCartDriverOffset] <= MaxPeers);
                    return true;
                case MsgMagnificenceState:
                    valid = length == MagnificenceStateSize && revision == ProtocolRevision && data[offset + 5] != 0;
                    return true;
                case MsgMagnificencePickup:
                    valid = length == MagnificencePickupSize && revision == ProtocolRevision && data[offset + 5] != 0;
                    return true;
                case GunSoulResetWire.AckMessage:
                    valid = length == 12 && revision == ProtocolRevision && data[offset + 5] >= 1 && data[offset + 5] <= 4;
                    return true;
                case GunSoulResetWire.BonfireMessage:
                    valid = length == 16 && revision == ProtocolRevision;
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }

        private static bool IsCompleteSimpleEnemyRemove(byte[] data, int offset, int length, int count)
        {
            if (length != 8 + 3 * count) return false;
            for (int record = 0; record < count; record++)
            {
                byte flags = data[offset + 10 + 3 * record];
                if (flags != CompanionAdmission.DeathFlagsSilentRetire
                    && (flags & ~(byte)(3 | CompanionAdmission.DeathFlagsDisplacerImage)) != 0) return false;
            }
            return true;
        }

        private static bool IsCompleteSimpleEnemyHealth(byte[] data, int offset, int length, int count, byte revision)
        {
            if (revision != ProtocolRevision || data[offset + 5] > EnemyHealthWire.ModeSpawn
                || count <= 0 || count > EnemyHealthWire.MaxRecords
                || length != EnemyHealthWire.HeaderSize + EnemyHealthWire.RecordSize * count) return false;
            for (int record = 0; record < count; record++)
            {
                int entry = offset + EnemyHealthWire.HeaderSize + record * EnemyHealthWire.RecordSize;
                if (!IsFinite(BitConverter.ToSingle(data, entry + EnemyHealthWire.CurrentOffset))
                    || !IsFinite(BitConverter.ToSingle(data, entry + EnemyHealthWire.MaxOffset))) return false;
            }
            return true;
        }

        private static bool IsCompleteSimpleCoin(byte[] data, int offset, int length, int size)
        {
            return length == size + 8 && data[offset + 5] == ProtocolRevision
                && BitConverter.ToUInt64(data, offset + size) != 0;
        }

        private static bool IsCompleteSimplePickupState(byte[] data, int offset, int length, byte opcode, byte revision)
        {
            if (length < PickupSpawnLength || revision != ProtocolRevision
                || (opcode != MsgPickupSpawn && data[offset + 23] != 0
                    && !(opcode == MsgPickupRemove && data[offset + 22] == 255 && data[offset + 23] == 1))) return false;
            int size = BitConverter.ToUInt16(data, offset + 20);
            return size <= MaxPickupStateBytes && length == PickupHeaderSize + size;
        }

        private static bool IsCompleteSimpleSellPickup(byte[] data, int offset, int length, byte revision)
        {
            if (length < PickupSpawnLength + SellPickupTailSize || revision != ProtocolRevision
                || data[offset + 22] != 0 || data[offset + 23] != 0) return false;
            int size = BitConverter.ToUInt16(data, offset + 20);
            if (size < PickupStateMinimum || size > MaxPickupStateBytes || length != PickupHeaderSize + size + SellPickupTailSize
                || BitConverter.ToUInt32(data, offset + PickupHeaderSize + size) == 0) return false;
            float scale = BitConverter.ToSingle(data, offset + PickupHeaderSize + size + 4);
            return IsFinite(scale) && scale >= 0f && scale <= 1f;
        }

        private static bool IsCompleteSimpleSellControl(byte[] data, int offset, int length, int kind, byte revision)
        {
            if (length < 24 || revision != ProtocolRevision || BitConverter.ToInt32(data, offset + 8) <= 0) return false;
            uint stage = BitConverter.ToUInt32(data, offset + 12);
            if (kind == SellBeginAck) return length == 24 && stage == 1;
            if (kind == SellPitAck) return length == 24 && stage >= 1 && stage <= 3;
            if (kind != SellPitStage || length != 40 || stage < 1 || stage > 3
                || data[offset + 24] != EnvironmentTriggered || data[offset + 25] != EnvironmentSellPit) return false;
            float phase = BitConverter.ToSingle(data, offset + 28);
            return IsFinite(BitConverter.ToSingle(data, offset + 16)) && IsFinite(BitConverter.ToSingle(data, offset + 20))
                && (phase == 1f || phase == 2f || phase == 3f);
        }
    }
}
