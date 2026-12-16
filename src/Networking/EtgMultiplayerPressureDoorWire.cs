using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal struct PressureDoorEvent
    {
        public int DoorId;
        // Transaction on requests, minimum endpoint room snapshot sequence on states.
        public uint Sequence;
        public byte Slot;
        public float DoorX, DoorY, PlateX, PlateY;
        public bool Held;
    }

    // State adapter is installed; client contact requests remain unimplemented.
    internal static class PressureDoorWire
    {
        public const int Size = 40;
        public const byte EnvironmentKind = 8;
        private const byte Message = 0x7D;
        private const byte RequestStatus = 6;
        private const byte StateStatus = 5;

        public static byte[] Build(uint magic, byte protocol, bool request, PressureDoorEvent value)
        {
            if (!Valid(value, request)) throw new ArgumentException("Invalid pressure door event", "value");
            byte[] packet = new byte[Size];
            Put(packet, 0, magic);
            packet[4] = Message;
            packet[5] = value.Slot;
            packet[7] = protocol;
            Put(packet, 8, value.DoorId);
            Put(packet, 12, value.Sequence);
            Put(packet, 16, value.DoorX);
            Put(packet, 20, value.DoorY);
            packet[24] = request ? RequestStatus : StateStatus;
            packet[25] = EnvironmentKind;
            packet[26] = value.Held ? (byte)1 : (byte)0;
            Put(packet, 28, value.PlateX);
            Put(packet, 32, value.PlateY);
            return packet;
        }

        public static bool TryRead(byte[] packet, uint magic, byte protocol, bool request,
            out PressureDoorEvent value)
        {
            value = new PressureDoorEvent();
            if (packet == null || packet.Length != Size
                || BitConverter.ToUInt32(packet, 0) != magic || packet[4] != Message
                || packet[7] != protocol || packet[6] != 0
                || packet[24] != (request ? RequestStatus : StateStatus)
                || packet[25] != EnvironmentKind || packet[26] > 1 || (request && packet[26] != 0)
                || packet[27] != 0
                || BitConverter.ToUInt32(packet, 36) != 0) return false;
            PressureDoorEvent candidate = new PressureDoorEvent {
                DoorId = BitConverter.ToInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12),
                Slot = packet[5],
                Held = packet[26] == 1,
                DoorX = BitConverter.ToSingle(packet, 16),
                DoorY = BitConverter.ToSingle(packet, 20),
                PlateX = BitConverter.ToSingle(packet, 28),
                PlateY = BitConverter.ToSingle(packet, 32)
            };
            if (!Valid(candidate, request)) return false;
            value = candidate;
            return true;
        }

        private static bool Valid(PressureDoorEvent value, bool request)
        {
            return value.DoorId > 0 && value.Sequence != 0
                && (request ? value.Slot >= 1 && value.Slot <= 3 && !value.Held : value.Slot == 0)
                && Finite(value.DoorX) && Finite(value.DoorY)
                && Finite(value.PlateX) && Finite(value.PlateY);
        }

        private static bool Finite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeWord
        {
            [FieldOffset(0)] public uint U32;
            [FieldOffset(0)] public int I32;
            [FieldOffset(0)] public float F32;
            [FieldOffset(0)] public byte B0;
            [FieldOffset(1)] public byte B1;
            [FieldOffset(2)] public byte B2;
            [FieldOffset(3)] public byte B3;
        }

        private static void Put(byte[] packet, int offset, uint value)
        {
            NativeWord word = new NativeWord { U32 = value };
            packet[offset] = word.B0;
            packet[offset + 1] = word.B1;
            packet[offset + 2] = word.B2;
            packet[offset + 3] = word.B3;
        }

        private static void Put(byte[] packet, int offset, float value)
        {
            NativeWord word = new NativeWord { F32 = value };
            Put(packet, offset, word.U32);
        }

        private static void Put(byte[] packet, int offset, int value)
        {
            NativeWord word = new NativeWord { I32 = value };
            Put(packet, offset, word.U32);
        }
    }
}
