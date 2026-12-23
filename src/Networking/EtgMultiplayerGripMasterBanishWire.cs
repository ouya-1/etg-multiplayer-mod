using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal enum GripMasterBanishKind : byte
    {
        Offer = 1,
        Accepted = 2,
        Rejected = 3,
        Commit = 4,
        Applied = 5,
        Closed = 6,
        Cancel = 7
    }

    internal sealed class GripMasterBanishEvent
    {
        internal readonly GripMasterBanishKind Kind;
        internal readonly byte Slot;
        internal readonly uint Attempt;
        internal readonly int Enemy;
        internal readonly int Origin;
        internal readonly int Destination;
        internal readonly float HitX;
        internal readonly float HitY;

        internal GripMasterBanishEvent(GripMasterBanishKind kind, byte slot, uint attempt,
            int enemy, int origin, int destination, float hitX, float hitY)
        {
            Kind = kind;
            Slot = slot;
            Attempt = attempt;
            Enemy = enemy;
            Origin = origin;
            Destination = destination;
            HitX = hitX;
            HitY = hitY;
        }

        internal GripMasterBanishEvent WithKind(GripMasterBanishKind kind)
        {
            return new GripMasterBanishEvent(kind, Slot, Attempt, Enemy, Origin,
                Destination, HitX, HitY);
        }
    }

    internal static class GripMasterBanishWire
    {
        internal const byte Message = 0xE0;
        internal const int Size = 32;

        internal static byte[] Build(byte revision, GripMasterBanishEvent message)
        {
            byte[] packet = new byte[Size];
            Put(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = message.Slot;
            packet[6] = (byte)message.Kind;
            packet[7] = revision;
            Put(packet, 8, message.Attempt);
            Put(packet, 12, message.Enemy);
            Put(packet, 16, message.Origin);
            Put(packet, 20, message.Destination);
            Put(packet, 24, message.HitX);
            Put(packet, 28, message.HitY);
            return packet;
        }

        internal static bool TryRead(byte[] packet, byte revision, out GripMasterBanishEvent message)
        {
            message = null;
            if (packet == null || packet.Length != Size
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[7] != revision
                || packet[5] < 1 || packet[5] > 3
                || packet[6] < (byte)GripMasterBanishKind.Offer
                || packet[6] > (byte)GripMasterBanishKind.Cancel) return false;
            uint attempt = BitConverter.ToUInt32(packet, 8);
            int enemy = BitConverter.ToInt32(packet, 12);
            float hitX = BitConverter.ToSingle(packet, 24);
            float hitY = BitConverter.ToSingle(packet, 28);
            if (attempt == 0 || enemy < 0 || float.IsNaN(hitX) || float.IsInfinity(hitX)
                || float.IsNaN(hitY) || float.IsInfinity(hitY)) return false;
            message = new GripMasterBanishEvent((GripMasterBanishKind)packet[6], packet[5],
                attempt, enemy, BitConverter.ToInt32(packet, 16), BitConverter.ToInt32(packet, 20), hitX, hitY);
            return true;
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
