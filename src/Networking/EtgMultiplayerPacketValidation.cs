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
            return IsCompletePacketCore(data, offset, length, PacketEntry.Slice);
        }

        private static bool IsCompletePacketCore(byte[] data, int offset, int length, PacketEntry entry)
        {
            byte opcode;
            bool valid;
            return TryReadPacketOpcode(data, offset, length, out opcode)
                && TryValidatePacketCore(data, offset, length, opcode, entry, out valid) && valid;
        }

        private static byte[] CopyPacket(byte[] data, int offset, int length)
        {
            byte[] owned = new byte[length];
            Buffer.BlockCopy(data, offset, owned, 0, length);
            return owned;
        }

        private static bool TryReadPacketOpcode(byte[] data, int offset, int length, out byte opcode)
        {
            opcode = 0;
            if (data == null || length < 8 || offset < 0 || offset > data.Length - length
                || BitConverter.ToUInt32(data, offset) != Magic) return false;
            opcode = data[offset + 4];
            return true;
        }

        private static bool TryValidatePacketRange(byte[] data, int offset, int length, out bool valid)
        {
            valid = false;
            byte opcode;
            if (!TryReadPacketOpcode(data, offset, length, out opcode)) return true;

            // World handles packed shots and batch ACKs first. For a hit batch the pure
            // envelope check must decline; preparation owns and validates the inner copy.
            if (opcode == WireProtocol.MsgEnemyHitBatch) return false;
            return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Slice, out valid);
        }

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Shape, out valid);
        }

        private static bool TryValidatePacketCore(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            // Short-circuit on ownership, not validity. No domain owns 0x00.
            return PacketPlayer.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketActors.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketCombat.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketWorld.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketEconomy.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketSession.TryValidate(data, offset, length, opcode, entry, out valid);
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
