using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal struct RatBossRoomFrame
    {
        internal int RoomKey;
        internal uint Sequence;
        internal byte Operation;
        internal byte FlagsOrVariant;
        internal float X, Y;
    }

    internal static class RatBossRoomWire
    {
        internal const byte EnvironmentKind = 21;
        internal const int Size = 40;

        internal const byte OperationState = 5;
        internal const byte OperationMouseTrap = 7;

        internal const byte FlagGrateOpened = 1;
        internal const byte FlagGratePitfallsEnabled = 2;
        internal const byte FlagMechDestroyed = 4;
        internal const byte FlagMechCameraActive = 8;
        internal const byte FlagPhaseTwoEntered = 16;
        internal const byte AllStateFlags = FlagGrateOpened | FlagGratePitfallsEnabled | FlagMechDestroyed | FlagMechCameraActive | FlagPhaseTwoEntered;
        internal const byte MaxMouseTrapVariant = 2;

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatIntUnion
        {
            [FieldOffset(0)] public float FloatValue;
            [FieldOffset(0)] public int IntValue;
        }

        internal static void WriteInt32(byte[] packet, int offset, int value)
        {
            packet[offset] = (byte)value;
            packet[offset + 1] = (byte)(value >> 8);
            packet[offset + 2] = (byte)(value >> 16);
            packet[offset + 3] = (byte)(value >> 24);
        }

        internal static void WriteUInt32(byte[] packet, int offset, uint value)
        {
            WriteInt32(packet, offset, unchecked((int)value));
        }

        internal static void WriteSingle(byte[] packet, int offset, float value)
        {
            FloatIntUnion union = new FloatIntUnion();
            union.FloatValue = value;
            WriteInt32(packet, offset, union.IntValue);
        }

        internal static byte[] WriteState(int roomKey, uint sequence, byte flags, uint magic, byte revision)
        {
            byte[] packet = new byte[Size];
            WriteUInt32(packet, 0, magic);
            packet[4] = 0x7D;
            packet[7] = revision;
            WriteInt32(packet, 8, roomKey);
            WriteUInt32(packet, 12, sequence);
            packet[24] = OperationState;
            packet[25] = EnvironmentKind;
            packet[26] = (byte)(flags & AllStateFlags);
            return packet;
        }

        internal static byte[] WriteMouseTrap(int roomKey, uint sequence, byte variant, float x, float y, uint magic, byte revision)
        {
            byte[] packet = new byte[Size];
            WriteUInt32(packet, 0, magic);
            packet[4] = 0x7D;
            packet[7] = revision;
            WriteInt32(packet, 8, roomKey);
            WriteUInt32(packet, 12, sequence);
            WriteSingle(packet, 16, x);
            WriteSingle(packet, 20, y);
            packet[24] = OperationMouseTrap;
            packet[25] = EnvironmentKind;
            packet[26] = variant;
            return packet;
        }

        internal static bool Valid(byte[] packet, uint magic, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), magic, revision);
        }

        internal static bool ValidSlice(PacketSlice packet, uint magic, byte revision)
        {
            if (packet.Length != Size || packet.ReadUInt32(0) != magic
                || packet[4] != 0x7D || packet[5] != 0 || packet[6] != 0 || packet[7] != revision
                || packet[25] != EnvironmentKind || packet.ReadUInt32(12) == 0)
                return false;
            for (int offset = 27; offset < Size; offset++)
                if (packet[offset] != 0) return false;
            byte operation = packet[24];
            if (operation == OperationState)
            {
                if ((packet[26] & ~AllStateFlags) != 0) return false;
                for (int offset = 16; offset < 24; offset++)
                    if (packet[offset] != 0) return false;
                return true;
            }
            if (operation == OperationMouseTrap)
            {
                if (packet[26] > MaxMouseTrapVariant) return false;
                float x = packet.ReadSingle(16);
                float y = packet.ReadSingle(20);
                return !float.IsNaN(x) && !float.IsInfinity(x) && Math.Abs(x) <= 100000f
                    && !float.IsNaN(y) && !float.IsInfinity(y) && Math.Abs(y) <= 100000f;
            }
            return false;
        }

        internal static bool TryRead(byte[] packet, uint magic, byte revision, out RatBossRoomFrame frame)
        {
            frame = new RatBossRoomFrame();
            if (!Valid(packet, magic, revision)) return false;
            frame = new RatBossRoomFrame
            {
                RoomKey = BitConverter.ToInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12),
                X = BitConverter.ToSingle(packet, 16),
                Y = BitConverter.ToSingle(packet, 20),
                Operation = packet[24],
                FlagsOrVariant = packet[26]
            };
            return true;
        }
    }
}
