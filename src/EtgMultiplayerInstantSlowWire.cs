using System;

namespace EtgMultiplayer
{
    internal static class InstantSlowWire
    {
        internal const byte Message = 0x23;
        internal const int Size = 32;
        internal const int SourceSlotOffset = 5;
        internal const int SequenceOffset = 8;
        internal const int EnemyIdOffset = 12;
        internal const int FloorOffset = 14;
        internal const int InTimeOffset = 16;
        internal const int HoldTimeOffset = 20;
        internal const int OutTimeOffset = 24;
        internal const int ModifierOffset = 28;

        internal static byte[] Build(byte slot, uint sequence, int enemyId, int floor,
            float inTime, float holdTime, float outTime, float modifier, byte revision)
        {
            if (slot > 3 || sequence == 0 || enemyId < 0 || enemyId > ushort.MaxValue
                || floor < 0 || floor > ushort.MaxValue
                || !Finite(inTime) || !Finite(holdTime) || !Finite(outTime) || !Finite(modifier)
                || inTime < 0f || holdTime < 0f || outTime < 0f || modifier < 0f || modifier > 1f)
                return null;
            byte[] packet = new byte[Size];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(packet, 0);
            packet[4] = Message;
            packet[5] = slot;
            packet[7] = revision;
            BitConverter.GetBytes(sequence).CopyTo(packet, SequenceOffset);
            BitConverter.GetBytes((ushort)enemyId).CopyTo(packet, EnemyIdOffset);
            BitConverter.GetBytes((ushort)floor).CopyTo(packet, FloorOffset);
            BitConverter.GetBytes(inTime).CopyTo(packet, InTimeOffset);
            BitConverter.GetBytes(holdTime).CopyTo(packet, HoldTimeOffset);
            BitConverter.GetBytes(outTime).CopyTo(packet, OutTimeOffset);
            BitConverter.GetBytes(modifier).CopyTo(packet, ModifierOffset);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength != Size
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] > 3 || packet[start + 6] != 0 || packet[start + 7] != revision
                || BitConverter.ToUInt32(packet, start + SequenceOffset) == 0) return false;
            float inTime = BitConverter.ToSingle(packet, start + InTimeOffset);
            float holdTime = BitConverter.ToSingle(packet, start + HoldTimeOffset);
            float outTime = BitConverter.ToSingle(packet, start + OutTimeOffset);
            float modifier = BitConverter.ToSingle(packet, start + ModifierOffset);
            return Finite(inTime) && Finite(holdTime) && Finite(outTime) && Finite(modifier)
                && inTime >= 0f && holdTime >= 0f && outTime >= 0f
                && modifier >= 0f && modifier <= 1f;
        }

        internal static bool Read(byte[] packet, out InstantSlowFrame frame)
        {
            frame = null;
            if (packet == null || packet.Length != Size) return false;
            frame = new InstantSlowFrame {
                Slot = packet[SourceSlotOffset],
                Sequence = BitConverter.ToUInt32(packet, SequenceOffset),
                EnemyId = BitConverter.ToUInt16(packet, EnemyIdOffset),
                Floor = BitConverter.ToUInt16(packet, FloorOffset),
                InTime = BitConverter.ToSingle(packet, InTimeOffset),
                HoldTime = BitConverter.ToSingle(packet, HoldTimeOffset),
                OutTime = BitConverter.ToSingle(packet, OutTimeOffset),
                Modifier = BitConverter.ToSingle(packet, ModifierOffset)
            };
            return true;
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }

    internal sealed class InstantSlowFrame
    {
        internal byte Slot;
        internal uint Sequence;
        internal int EnemyId;
        internal int Floor;
        internal float InTime, HoldTime, OutTime, Modifier;
    }
}
