using System;

namespace EtgMultiplayer
{
    // Entry is a caller decision: even an exact array can arrive through Slice.
    internal enum PacketEntry { Whole, Slice, Shape }

    internal static class PacketValidationDispatcher
    {
        internal static bool IsCompletePacket(byte[] data, int offset, int length)
        {
            return IsCompletePacketCore(data, offset, length, PacketEntry.Slice);
        }

        internal static bool IsCompletePacketCore(byte[] data, int offset, int length, PacketEntry entry)
        {
            byte opcode;
            bool valid;
            return TryReadPacketOpcode(data, offset, length, out opcode)
                && TryValidatePacketCore(data, offset, length, opcode, entry, out valid) && valid;
        }

        internal static bool TryReadPacketOpcode(byte[] data, int offset, int length, out byte opcode)
        {
            opcode = 0;
            if (data == null || length < 8 || offset < 0 || offset > data.Length - length
                || BitConverter.ToUInt32(data, offset) != WireProtocol.Magic) return false;
            opcode = data[offset + 4];
            return true;
        }

        internal static bool TryValidatePacketRange(byte[] data, int offset, int length, out bool valid)
        {
            valid = false;
            byte opcode;
            if (!TryReadPacketOpcode(data, offset, length, out opcode)) return true;

            // World handles packed shots and batch ACKs first. For a hit batch the pure
            // envelope check must decline; preparation owns and validates the inner copy.
            if (opcode == WireProtocol.MsgEnemyHitBatch) return false;
            return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Slice, out valid);
        }

        internal static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Shape, out valid);
        }

        internal static bool TryValidatePacketCore(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            // Short-circuit on ownership, not validity. No domain owns 0x00.
            return PacketPlayer.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketActors.TryValidate(data, offset, length, opcode, entry, out valid)
                || CombatPacketRules.TryValidate(data, offset, length, opcode,
                    entry == PacketEntry.Whole, entry == PacketEntry.Shape, out valid)
                || WorldPacketShapePolicy.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketEconomy.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketSession.TryValidate(data, offset, length, opcode, entry, out valid);
        }
    }
}
