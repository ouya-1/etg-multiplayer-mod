using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal static class PacketEconomy
        {
            // The caller has checked the header and range. All economy opcodes have
            // the same predicate for Whole, Slice and Shape, including exact arrays.
            internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
                PacketEntry entry, out bool valid)
            {
                switch (opcode)
                {
                    case PersonalCoinRules.MsgCoinPersonalCredit:
                        valid = PersonalCoinRules.IsValidSlice(data, offset, length, ProtocolRevision);
                        break;
                    case ConsumablePickupVfxWire.Message:
                        valid = ConsumablePickupVfxWire.ValidRange(data, offset, length, ProtocolRevision);
                        break;
                    case RatTheftVisualWire.Message:
                        valid = RatTheftVisualWire.IsCompletePacket(data, offset, length, ProtocolRevision);
                        break;

                    case MsgCoinSpawn:
                        valid = IsCoin(data, offset, length, CoinSpawnPacketSize);
                        break;
                    case MsgCoinClaim:
                        valid = IsCoin(data, offset, length, CoinClaimPacketSize);
                        break;
                    case MsgCoinGrant:
                        valid = IsCoin(data, offset, length, CoinGrantPacketSize);
                        break;
                    case MsgCoinRemove:
                        valid = IsCoin(data, offset, length, CoinRemovePacketSize);
                        break;
                    case MsgCoinGrantAck:
                        valid = IsCoin(data, offset, length, CoinGrantAckPacketSize);
                        break;
                    case MsgCoinLedger:
                        valid = IsCoin(data, offset, length, CoinLedgerPacketSize);
                        break;
                    case MsgCoinAnnounce:
                        valid = IsCoin(data, offset, length, CoinAnnouncePacketSize);
                        break;
                    case MsgCoinAdopt:
                        valid = IsCoin(data, offset, length, CoinAdoptPacketSize);
                        break;
                    case MsgCoinResult:
                        valid = IsCoin(data, offset, length, CoinResultPacketSize);
                        break;
                    case MsgCoinBaseline:
                        valid = CoinBaselineWire.ValidateSlice(PacketInput.Slice(data, offset, length));
                        break;

                    case MsgPickupDrop:
                    case MsgPickupSpawn:
                    case MsgPickupRemove:
                        valid = IsPickupState(data, offset, length, opcode);
                        break;
                    // Pickup control and sharing use the ordinary fixed-size record,
                    // not the independent NPC trade request/reply format.
                    case MsgPickupClaim:
                    case MsgPickupAck:
                    case MsgPickupDropAck:
                    case MsgPickupReject:
                    case MsgPickupShare:
                    case MsgPickupShareResult:
                    case MsgPickupRetract:
                        valid = length == PacketSize;
                        break;
                    case MsgActiveItemUse:
                    case MsgActiveItemUsed:
                    case MsgDamageCredit:
                        valid = length == ActiveItemUseDatagramSize && data[offset + 7] == ProtocolRevision;
                        break;
                    case MsgCloverReport:
                        valid = length == 12 && data[offset + 5] > 0 && data[offset + 5] <= MaxPeers
                            && (data[offset + 6] & ~RewardPassiveHoldingMask) == 0
                            && data[offset + 7] == ProtocolRevision && BitConverter.ToUInt32(data, offset + 8) != 0;
                        break;
                    case MsgSellPickup:
                        valid = IsSellPickup(data, offset, length);
                        break;
                    case MsgSellControl:
                        valid = IsSellControl(data, offset, length);
                        break;

                    case NpcOxSourceWire.Message:
                        valid = NpcOxSourceWire.IsValidRange(data, offset, length, ProtocolRevision);
                        break;
                    case NpcDoctorWire.Message:
                        valid = NpcDoctorWire.ValidRange(data, offset, length, ProtocolRevision);
                        break;
                    case NpcTutorialWire.Message:
                        NpcTutorialKill tutorial;
                        valid = NpcTutorialWire.TryReadRange(data, offset, length, ProtocolRevision, out tutorial);
                        break;
                    case MsgMagnificenceState:
                        valid = length == MagnificenceStateSize && data[offset + 7] == ProtocolRevision
                            && data[offset + 5] != 0;
                        break;
                    case MsgMagnificencePickup:
                        valid = length == MagnificencePickupSize && data[offset + 7] == ProtocolRevision
                            && data[offset + 5] != 0;
                        break;
                    case ShrineRules.MsgUse:
                        valid = ShrineRules.IsUseShapeSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        break;
                    case ShrineRules.MsgState:
                        valid = ShrineRules.IsStateShapeSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        break;
                    case EtgMultiplayerHeartStorageWire.MsgStorage:
                    case EtgMultiplayerHeartStorageWire.MsgDeposit:
                    case EtgMultiplayerHeartStorageWire.MsgWithdraw:
                        valid = EtgMultiplayerHeartStorageWire.IsCompleteRange(data, offset, length, ProtocolRevision);
                        break;
                    case ChestCarryWire.MsgChestCarry:
                        valid = ChestCarryWire.ValidateCarrySlice(PacketInput.Slice(data, offset, length));
                        break;
                    case ChestCarryWire.MsgChestCarryAck:
                        valid = ChestCarryWire.ValidateCarryAckSlice(PacketInput.Slice(data, offset, length));
                        break;
                    case ChestCarryWire.MsgChestCarryRemove:
                        valid = ChestCarryWire.ValidateCarryRemoveSlice(PacketInput.Slice(data, offset, length));
                        break;
                    case MsgNpcTradeRequest:
                    case MsgNpcTradeReply:
                        valid = NpcTradeWire.CompleteRange(data, offset, length);
                        break;
                    case BelloReactionWire.Message:
                        // Both legacy entry points check only the outer length interval.
                        valid = length >= BelloReactionWire.FiringSize && length <= BelloReactionWire.MaxPacketSize;
                        break;
                    case MsgSpiceState:
                        valid = length == 12 && data[offset + 5] <= MaxPeers && data[offset + 6] <= 4
                            && data[offset + 7] == ProtocolRevision && BitConverter.ToUInt32(data, offset + 8) != 0;
                        break;
                    default:
                        valid = false;
                        return false;
                }
                return true;
            }

            private static bool IsCoin(byte[] data, int offset, int length, int bodySize)
            {
                return length == bodySize + 8 && data[offset + 5] == ProtocolRevision
                    && BitConverter.ToUInt64(data, offset + bodySize) != 0;
            }

            private static bool IsPickupState(byte[] data, int offset, int length, byte opcode)
            {
                if (length < PickupSpawnLength || data[offset + 7] != ProtocolRevision) return false;
                if (opcode != MsgPickupSpawn && data[offset + 23] != 0
                    && !(opcode == MsgPickupRemove && data[offset + 22] == 255 && data[offset + 23] == 1)) return false;
                int size = BitConverter.ToUInt16(data, offset + 20);
                return size <= MaxPickupStateBytes && length == PickupHeaderSize + size;
            }

            private static bool IsSellPickup(byte[] data, int offset, int length)
            {
                if (length < PickupSpawnLength + SellPickupTailSize || data[offset + 7] != ProtocolRevision
                    || data[offset + 22] != 0 || data[offset + 23] != 0) return false;
                int size = BitConverter.ToUInt16(data, offset + 20);
                if (size < PickupStateMinimum || size > MaxPickupStateBytes
                    || length != PickupHeaderSize + size + SellPickupTailSize) return false;
                int tail = offset + PickupHeaderSize + size;
                if (BitConverter.ToUInt32(data, tail) == 0) return false;
                float scale = BitConverter.ToSingle(data, tail + 4);
                return IsFinite(scale) && scale >= 0f && scale <= 1f;
            }

            private static bool IsSellControl(byte[] data, int offset, int length)
            {
                if (length < 24 || data[offset + 7] != ProtocolRevision
                    || BitConverter.ToInt32(data, offset + 8) <= 0) return false;
                byte kind = data[offset + 6];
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
}
