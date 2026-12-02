using System;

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
        internal const byte Message = 0x1E;
        internal const int Size = 14;

        internal static byte[] Build(ConsumablePickupVfxEvent value, byte revision)
        {
            byte[] packet = new byte[Size];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), 0, packet, 0, 4);
            packet[4] = Message;
            packet[5] = value.Slot;
            packet[6] = (byte)value.Kind;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.PickupId), 0, packet, 12, 2);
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
