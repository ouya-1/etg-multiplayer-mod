using System;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.EconomyPacketAccess;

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
                    valid = PersonalCoinRules.IsValidSlice(data, offset, length, WireProtocol.Revision);
                    break;
                case ConsumablePickupVfxWire.Message:
                    valid = ConsumablePickupVfxWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    break;
                case RatTheftVisualWire.Message:
                    valid = RatTheftVisualWire.IsCompletePacket(data, offset, length, WireProtocol.Revision);
                    break;

                case Port.MsgCoinSpawn:
                    valid = IsCoin(data, offset, length, Port.CoinSpawnPacketSize);
                    break;
                case Port.MsgCoinClaim:
                    valid = IsCoin(data, offset, length, Port.CoinClaimPacketSize);
                    break;
                case Port.MsgCoinGrant:
                    valid = IsCoin(data, offset, length, Port.CoinGrantPacketSize);
                    break;
                case Port.MsgCoinRemove:
                    valid = IsCoin(data, offset, length, Port.CoinRemovePacketSize);
                    break;
                case Port.MsgCoinGrantAck:
                    valid = IsCoin(data, offset, length, Port.CoinGrantAckPacketSize);
                    break;
                case Port.MsgCoinLedger:
                    valid = IsCoin(data, offset, length, Port.CoinLedgerPacketSize);
                    break;
                case Port.MsgCoinAnnounce:
                    valid = IsCoin(data, offset, length, Port.CoinAnnouncePacketSize);
                    break;
                case Port.MsgCoinAdopt:
                    valid = IsCoin(data, offset, length, Port.CoinAdoptPacketSize);
                    break;
                case Port.MsgCoinResult:
                    valid = IsCoin(data, offset, length, Port.CoinResultPacketSize);
                    break;
                case Port.MsgCoinBaseline:
                    valid = CoinBaselineWire.ValidateSlice(PacketInput.Slice(data, offset, length));
                    break;

                case Port.MsgPickupDrop:
                case Port.MsgPickupSpawn:
                case Port.MsgPickupRemove:
                    valid = IsPickupState(data, offset, length, opcode);
                    break;
                // Pickup control and sharing use the ordinary fixed-size record,
                // not the independent NPC trade request/reply format.
                case Port.MsgPickupClaim:
                case Port.MsgPickupAck:
                case Port.MsgPickupDropAck:
                case Port.MsgPickupReject:
                case Port.MsgPickupShare:
                case Port.MsgPickupShareResult:
                case Port.MsgPickupRetract:
                    valid = length == Port.PacketSize;
                    break;
                case Port.MsgActiveItemUse:
                case Port.MsgActiveItemUsed:
                case Port.MsgDamageCredit:
                    valid = length == EtgMultiplayerPlugin.ActiveItemUseDatagramSize && data[offset + 7] == WireProtocol.Revision;
                    break;
                case Port.MsgCloverReport:
                    valid = length == 12 && data[offset + 5] > 0 && data[offset + 5] <= EtgMultiplayerPlugin.MaxPeers
                        && (data[offset + 6] & ~Port.RewardPassiveHoldingMask) == 0
                        && data[offset + 7] == WireProtocol.Revision && BitConverter.ToUInt32(data, offset + 8) != 0;
                    break;
                case Port.MsgSellPickup:
                    valid = IsSellPickup(data, offset, length);
                    break;
                case Port.MsgSellControl:
                    valid = IsSellControl(data, offset, length);
                    break;

                case NpcOxSourceWire.Message:
                    valid = NpcOxSourceWire.IsValidRange(data, offset, length, WireProtocol.Revision);
                    break;
                case NpcDoctorWire.Message:
                    valid = NpcDoctorWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    break;
                case NpcTutorialWire.Message:
                    NpcTutorialKill tutorial;
                    valid = NpcTutorialWire.TryReadRange(data, offset, length, WireProtocol.Revision, out tutorial);
                    break;
                case Port.MsgMagnificenceState:
                    valid = length == Port.MagnificenceStateSize && data[offset + 7] == WireProtocol.Revision
                        && data[offset + 5] != 0;
                    break;
                case Port.MsgMagnificencePickup:
                    valid = length == Port.MagnificencePickupSize && data[offset + 7] == WireProtocol.Revision
                        && data[offset + 5] != 0;
                    break;
                case ShrineRules.MsgUse:
                    valid = ShrineRules.IsUseShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    break;
                case ShrineRules.MsgState:
                    valid = ShrineRules.IsStateShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    break;
                case EtgMultiplayerHeartStorageWire.MsgStorage:
                case EtgMultiplayerHeartStorageWire.MsgDeposit:
                case EtgMultiplayerHeartStorageWire.MsgWithdraw:
                    valid = EtgMultiplayerHeartStorageWire.IsCompleteRange(data, offset, length, WireProtocol.Revision);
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
                case Port.MsgNpcTradeRequest:
                case Port.MsgNpcTradeReply:
                    valid = NpcTradeWire.CompleteRange(data, offset, length);
                    break;
                case BelloReactionWire.Message:
                    // Both legacy entry points check only the outer length interval.
                    valid = length >= BelloReactionWire.FiringSize && length <= BelloReactionWire.MaxPacketSize;
                    break;
                case Port.MsgSpiceState:
                    valid = length == 12 && data[offset + 5] <= EtgMultiplayerPlugin.MaxPeers && data[offset + 6] <= 4
                        && data[offset + 7] == WireProtocol.Revision && BitConverter.ToUInt32(data, offset + 8) != 0;
                    break;
                default:
                    valid = false;
                    return false;
            }
            return true;
        }

        private static bool IsCoin(byte[] data, int offset, int length, int bodySize)
        {
            return length == bodySize + 8 && data[offset + 5] == WireProtocol.Revision
                && BitConverter.ToUInt64(data, offset + bodySize) != 0;
        }

        private static bool IsPickupState(byte[] data, int offset, int length, byte opcode)
        {
            if (length < Port.PickupSpawnLength || data[offset + 7] != WireProtocol.Revision) return false;
            if (opcode != Port.MsgPickupSpawn && data[offset + 23] != 0
                && !(opcode == Port.MsgPickupRemove && data[offset + 22] == 255 && data[offset + 23] == 1)) return false;
            int size = BitConverter.ToUInt16(data, offset + 20);
            return size <= Port.MaxPickupStateBytes && length == Port.PickupHeaderSize + size;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsSellPickup(byte[] data, int offset, int length)
        {
            if (length < Port.PickupSpawnLength + Port.SellPickupTailSize || data[offset + 7] != WireProtocol.Revision
                || data[offset + 22] != 0 || data[offset + 23] != 0) return false;
            int size = BitConverter.ToUInt16(data, offset + 20);
            if (size < Port.PickupStateMinimum || size > Port.MaxPickupStateBytes
                || length != Port.PickupHeaderSize + size + Port.SellPickupTailSize) return false;
            int tail = offset + Port.PickupHeaderSize + size;
            if (BitConverter.ToUInt32(data, tail) == 0) return false;
            float scale = BitConverter.ToSingle(data, tail + 4);
            return IsFinite(scale) && scale >= 0f && scale <= 1f;
        }

        private static bool IsSellControl(byte[] data, int offset, int length)
        {
            if (length < 24 || data[offset + 7] != WireProtocol.Revision
                || BitConverter.ToInt32(data, offset + 8) <= 0) return false;
            byte kind = data[offset + 6];
            uint stage = BitConverter.ToUInt32(data, offset + 12);
            if (kind == Port.SellBeginAck) return length == 24 && stage == 1;
            if (kind == Port.SellPitAck) return length == 24 && stage >= 1 && stage <= 3;
            if (kind != Port.SellPitStage || length != 40 || stage < 1 || stage > 3
                || data[offset + 24] != Port.EnvironmentTriggered || data[offset + 25] != Port.EnvironmentSellPit) return false;
            float phase = BitConverter.ToSingle(data, offset + 28);
            return IsFinite(BitConverter.ToSingle(data, offset + 16)) && IsFinite(BitConverter.ToSingle(data, offset + 20))
                && (phase == 1f || phase == 2f || phase == 3f);
        }
    }
}
