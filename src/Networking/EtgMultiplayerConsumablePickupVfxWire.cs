using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal enum ConsumablePickupVfxKind : byte
    {
        Healing = 1,
        Armor = 2,
        Ammo = 3
    }

    internal struct ConsumablePickupVfxEvent
    {
        internal byte Slot;
        internal ConsumablePickupVfxKind Kind;
        internal uint Sequence;
        internal ushort PickupId;
    }

    internal static class ConsumablePickupVfxWire
    {
        [StructLayout(LayoutKind.Explicit)]
        private struct ConsumablePickupVfxWireNative
        {
            [FieldOffset(0)] internal uint Word;
            [FieldOffset(0)] internal ushort Half;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;
        }

        private static void ConsumablePickupVfxWireWrite32(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 4) throw new ArgumentException();
            ConsumablePickupVfxWireNative bytes = new ConsumablePickupVfxWireNative { Word = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        private static void ConsumablePickupVfxWireWrite16(byte[] packet, int offset, ushort value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset < 0) throw new ArgumentOutOfRangeException("destinationIndex");
            if (offset > packet.Length - 2) throw new ArgumentException();
            ConsumablePickupVfxWireNative bytes = new ConsumablePickupVfxWireNative { Half = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
        }

        internal const byte Message = 0x1E;
        internal const int Size = 14;

        internal static byte[] Build(ConsumablePickupVfxEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            ConsumablePickupVfxWireWrite32(packet, 0, unchecked((uint)WireProtocol.Magic));
            packet[4] = Message;
            packet[5] = value.Slot;
            packet[6] = (byte)value.Kind;
            packet[7] = revision;
            ConsumablePickupVfxWireWrite32(packet, 8, unchecked((uint)value.Sequence));
            ConsumablePickupVfxWireWrite16(packet, 12, value.PickupId);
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
                || packet[start + 4] != Message || packet[start + 5] > 3 || packet[start + 7] != revision
                || BitConverter.ToUInt32(packet, start + 8) == 0) return false;
            ushort pickupId = BitConverter.ToUInt16(packet, start + 12);
            ConsumablePickupVfxKind kind = (ConsumablePickupVfxKind)packet[start + 6];
            return kind == ConsumablePickupVfxKind.Ammo ? pickupId == 78 || pickupId == 600
                : (kind == ConsumablePickupVfxKind.Healing || kind == ConsumablePickupVfxKind.Armor)
                    && (pickupId == 73 || pickupId == 85 || pickupId == 120);
        }

        internal static ConsumablePickupVfxEvent Read(byte[] packet)
        {
            return new ConsumablePickupVfxEvent {
                Slot = packet[5], Kind = (ConsumablePickupVfxKind)packet[6],
                Sequence = BitConverter.ToUInt32(packet, 8), PickupId = BitConverter.ToUInt16(packet, 12)
            };
        }
    }
}
