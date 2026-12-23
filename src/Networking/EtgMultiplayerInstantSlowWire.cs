using System;

namespace EtgMultiplayer
{
    internal static class InstantSlowWire
    {
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct InstantSlowWireBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint vuint;
            [System.Runtime.InteropServices.FieldOffset(0)] public int vint;
            [System.Runtime.InteropServices.FieldOffset(0)] public float vfloat;
            [System.Runtime.InteropServices.FieldOffset(0)] public ushort vushort;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;

            public void Copy4(byte[] buffer, int offset)
            {
                buffer[offset] = b0;
                buffer[offset + 1] = b1;
                buffer[offset + 2] = b2;
                buffer[offset + 3] = b3;
            }
        }

        private static void InstantSlowWireWrite(byte[] buffer, int offset, uint value)
        {
            InstantSlowWireBits bits = new InstantSlowWireBits();
            bits.vuint = value;
            bits.Copy4(buffer, offset);
        }

        private static void InstantSlowWireWrite(byte[] buffer, int offset, int value)
        {
            InstantSlowWireBits bits = new InstantSlowWireBits();
            bits.vint = value;
            bits.Copy4(buffer, offset);
        }

        private static void InstantSlowWireWrite(byte[] buffer, int offset, float value)
        {
            InstantSlowWireBits bits = new InstantSlowWireBits();
            bits.vfloat = value;
            bits.Copy4(buffer, offset);
        }

        private static void InstantSlowWireWrite(byte[] buffer, int offset, ushort value)
        {
            InstantSlowWireBits bits = new InstantSlowWireBits();
            bits.vushort = value;
            buffer[offset] = bits.b0;
            buffer[offset + 1] = bits.b1;
        }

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
            InstantSlowWireWrite(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = slot;
            packet[7] = revision;
            InstantSlowWireWrite(packet, SequenceOffset, sequence);
            InstantSlowWireWrite(packet, EnemyIdOffset, (ushort)enemyId);
            InstantSlowWireWrite(packet, FloorOffset, (ushort)floor);
            InstantSlowWireWrite(packet, InTimeOffset, inTime);
            InstantSlowWireWrite(packet, HoldTimeOffset, holdTime);
            InstantSlowWireWrite(packet, OutTimeOffset, outTime);
            InstantSlowWireWrite(packet, ModifierOffset, modifier);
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
