using System;

namespace EtgMultiplayer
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
                    valid = PersonalCoinRules.IsValidSlice(data, offset, length, WireProtocol.Revision);
                    break;
                case ConsumablePickupVfxWire.Message:
                    valid = ConsumablePickupVfxWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    break;
                case RatTheftVisualWire.Message:
                    valid = RatTheftVisualWire.IsCompletePacket(data, offset, length, WireProtocol.Revision);
                    break;

                case CoinWire.Spawn:
                    valid = IsCoin(data, offset, length, CoinWire.SpawnBodySize);
                    break;
                case CoinWire.Claim:
                    valid = IsCoin(data, offset, length, CoinWire.ClaimBodySize);
                    break;
                case CoinWire.Grant:
                    valid = IsCoin(data, offset, length, CoinWire.GrantBodySize);
                    break;
                case CoinWire.Remove:
                    valid = IsCoin(data, offset, length, CoinWire.RemoveBodySize);
                    break;
                case CoinWire.GrantAck:
                    valid = IsCoin(data, offset, length, CoinWire.GrantAckBodySize);
                    break;
                case CoinWire.Ledger:
                    valid = IsCoin(data, offset, length, CoinWire.LedgerBodySize);
                    break;
                case CoinWire.Announce:
                    valid = IsCoin(data, offset, length, CoinWire.AnnounceBodySize);
                    break;
                case CoinWire.Adopt:
                    valid = IsCoin(data, offset, length, CoinWire.AdoptBodySize);
                    break;
                case CoinWire.Result:
                    valid = IsCoin(data, offset, length, CoinWire.ResultBodySize);
                    break;
                case CoinBaselineWire.Message:
                    valid = CoinBaselineWire.ValidateSlice(PacketInput.Slice(data, offset, length));
                    break;

                case PickupWire.Drop:
                case PickupWire.Spawn:
                case PickupWire.Remove:
                    valid = IsPickupState(data, offset, length, opcode);
                    break;
                // Pickup control and sharing use the ordinary fixed-size record,
                // not the independent NPC trade request/reply format.
                case PickupWire.Claim:
                case PickupWire.Ack:
                case PickupWire.DropAck:
                case PickupWire.Reject:
                case PickupWire.Share:
                case PickupWire.ShareResult:
                case PickupWire.Retract:
                    valid = length == WireProtocol.BasePacketSize;
                    break;
                case ActiveItemWire.Use:
                case ActiveItemWire.Used:
                case ActiveItemWire.DamageCredit:
                    valid = length == ActiveItemWire.DatagramSize && data[offset + 7] == WireProtocol.Revision;
                    break;
                case CloverWire.Message:
                    valid = length == 12 && data[offset + 5] > 0 && data[offset + 5] <= WireProtocol.MaxPeers
                        && (data[offset + 6] & ~CloverWire.HoldingMask) == 0
                        && data[offset + 7] == WireProtocol.Revision && BitConverter.ToUInt32(data, offset + 8) != 0;
                    break;
                case SellWire.Pickup:
                    valid = IsSellPickup(data, offset, length);
                    break;
                case SellWire.Control:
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
                case MagnificenceWire.State:
                    valid = length == MagnificenceWire.StateSize && data[offset + 7] == WireProtocol.Revision
                        && data[offset + 5] != 0;
                    break;
                case MagnificenceWire.Pickup:
                    valid = length == MagnificenceWire.PickupSize && data[offset + 7] == WireProtocol.Revision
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
                case NpcTradeWire.Request:
                case NpcTradeWire.Reply:
                    valid = NpcTradeWire.CompleteRange(data, offset, length);
                    break;
                case BelloReactionWire.Message:
                    // Both legacy entry points check only the outer length interval.
                    valid = length >= BelloReactionWire.FiringSize && length <= BelloReactionWire.MaxPacketSize;
                    break;
                case SpiceWire.Message:
                    valid = length == 12 && data[offset + 5] <= WireProtocol.MaxPeers && data[offset + 6] <= 4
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
            if (length < PickupWire.SpawnLength || data[offset + 7] != WireProtocol.Revision) return false;
            if (opcode != PickupWire.Spawn && data[offset + 23] != 0
                && !(opcode == PickupWire.Remove && data[offset + 22] == 255 && data[offset + 23] == 1)) return false;
            int size = BitConverter.ToUInt16(data, offset + 20);
            return size <= PickupWire.MaxPickupStateBytes && length == PickupWire.HeaderSize + size;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static bool IsSellPickup(byte[] data, int offset, int length)
        {
            if (length < PickupWire.SpawnLength + SellWire.PickupTailSize || data[offset + 7] != WireProtocol.Revision
                || data[offset + 22] != 0 || data[offset + 23] != 0) return false;
            int size = BitConverter.ToUInt16(data, offset + 20);
            if (size < PickupWire.StateMinimum || size > PickupWire.MaxPickupStateBytes
                || length != PickupWire.HeaderSize + size + SellWire.PickupTailSize) return false;
            int tail = offset + PickupWire.HeaderSize + size;
            if (BitConverter.ToUInt32(data, tail) == 0) return false;
            float scale = BitConverter.ToSingle(data, tail + 4);
            return IsFinite(scale) && scale >= 0f && scale <= 1f;
        }

        internal static bool IsSellControl(byte[] data, int offset, int length)
        {
            if (length < 24 || data[offset + 7] != WireProtocol.Revision
                || BitConverter.ToInt32(data, offset + 8) <= 0) return false;
            byte kind = data[offset + 6];
            uint stage = BitConverter.ToUInt32(data, offset + 12);
            if (kind == SellWire.BeginAck) return length == 24 && stage == 1;
            if (kind == SellWire.PitAck) return length == 24 && stage >= 1 && stage <= 3;
            if (kind != SellWire.PitStage || length != 40 || stage < 1 || stage > 3
                || data[offset + 24] != EnvironmentWire.Triggered || data[offset + 25] != EnvironmentWire.SellPit) return false;
            float phase = BitConverter.ToSingle(data, offset + 28);
            return IsFinite(BitConverter.ToSingle(data, offset + 16)) && IsFinite(BitConverter.ToSingle(data, offset + 20))
                && (phase == 1f || phase == 2f || phase == 3f);
        }
    }
}
