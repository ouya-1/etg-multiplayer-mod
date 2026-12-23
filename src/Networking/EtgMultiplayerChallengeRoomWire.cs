using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class ChallengeRoomWire
    {
        internal const byte Message = 0xEC;
        internal const byte Snapshot = 0;
        internal const byte OwnerProfile = 1;
        internal const byte Overheat = 2;
        internal const byte BlobImpact = 3;
        internal const byte StoneWave = 4;

        internal sealed class GroupRecord
        {
            internal int Room;
            internal uint Generation;
            internal byte Mode;
            internal ushort[] Modifiers;
            internal float ZoneProgress;
            internal Vector2Record[] ZonePositions;
            internal bool[] ZoneOccupied;
        }

        internal struct Vector2Record
        {
            internal float X;
            internal float Y;
            internal Vector2Record(float x, float y) { X = x; Y = y; }
        }

        // Overlay each scalar with its native byte order, as BitConverter does.
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal ushort ShortValue;
            [FieldOffset(0)] internal uint UIntValue;
            [FieldOffset(0)] internal int IntValue;
            [FieldOffset(0)] internal float FloatValue;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;
        }

        private static void Write16(byte[] packet, int offset, ushort value)
        {
            NativeBytes bytes = new NativeBytes { ShortValue = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
        }

        private static void Write32(byte[] packet, int offset, NativeBytes bytes)
        {
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
            packet[offset + 2] = bytes.B2;
            packet[offset + 3] = bytes.B3;
        }

        internal static byte[] WriteSnapshot(uint sequence, byte mode, IList<GroupRecord> groups)
        {
            int length = 12;
            foreach (GroupRecord group in groups)
                length += 18 + group.Modifiers.Length * 2 + group.ZonePositions.Length * 8;
            byte[] packet = new byte[length];
            Write32(packet, 0, new NativeBytes { UIntValue = WireProtocol.Magic });
            packet[4] = Message;
            packet[5] = Snapshot;
            packet[6] = (byte)groups.Count;
            packet[7] = mode;
            Write32(packet, 8, new NativeBytes { UIntValue = sequence });
            int offset = 12;
            foreach (GroupRecord group in groups)
            {
                Write32(packet, offset, new NativeBytes { IntValue = group.Room });
                Write32(packet, offset + 4, new NativeBytes { UIntValue = group.Generation });
                packet[offset + 8] = group.Mode;
                packet[offset + 9] = (byte)group.Modifiers.Length;
                packet[offset + 10] = (byte)group.ZonePositions.Length;
                Write32(packet, offset + 12, new NativeBytes { FloatValue = group.ZoneProgress });
                ushort occupied = 0;
                for (int index = 0; index < group.ZoneOccupied.Length; index++)
                    if (group.ZoneOccupied[index]) occupied |= (ushort)(1 << index);
                Write16(packet, offset + 16, occupied);
                offset += 18;
                foreach (ushort modifier in group.Modifiers)
                {
                    Write16(packet, offset, modifier);
                    offset += 2;
                }
                foreach (Vector2Record position in group.ZonePositions)
                {
                    Write32(packet, offset, new NativeBytes { FloatValue = position.X });
                    Write32(packet, offset + 4, new NativeBytes { FloatValue = position.Y });
                    offset += 8;
                }
            }
            return packet;
        }

        internal static List<GroupRecord> ReadSnapshot(byte[] packet)
        {
            List<GroupRecord> result = new List<GroupRecord>(packet[6]);
            int offset = 12;
            for (int index = 0; index < packet[6]; index++)
            {
                GroupRecord group = new GroupRecord
                {
                    Room = BitConverter.ToInt32(packet, offset),
                    Generation = BitConverter.ToUInt32(packet, offset + 4),
                    Mode = packet[offset + 8],
                    Modifiers = new ushort[packet[offset + 9]],
                    ZonePositions = new Vector2Record[packet[offset + 10]],
                    ZoneOccupied = new bool[packet[offset + 10]],
                    ZoneProgress = BitConverter.ToSingle(packet, offset + 12)
                };
                ushort occupied = BitConverter.ToUInt16(packet, offset + 16);
                for (int position = 0; position < group.ZoneOccupied.Length; position++)
                    group.ZoneOccupied[position] = (occupied & (1 << position)) != 0;
                offset += 18;
                for (int modifier = 0; modifier < group.Modifiers.Length; modifier++, offset += 2)
                    group.Modifiers[modifier] = BitConverter.ToUInt16(packet, offset);
                for (int position = 0; position < group.ZonePositions.Length; position++, offset += 8)
                    group.ZonePositions[position] = new Vector2Record(
                        BitConverter.ToSingle(packet, offset), BitConverter.ToSingle(packet, offset + 4));
                result.Add(group);
            }
            return result;
        }

        internal static byte[] WriteEvent(byte kind, int room, uint generation, uint sequence,
            ushort modifier, float x, float y, int gunslingTarget = 0)
        {
            byte[] packet = new byte[32];
            Write32(packet, 0, new NativeBytes { UIntValue = WireProtocol.Magic });
            packet[4] = Message;
            packet[5] = kind;
            Write16(packet, 6, modifier);
            Write32(packet, 8, new NativeBytes { IntValue = room });
            Write32(packet, 12, new NativeBytes { UIntValue = generation });
            Write32(packet, 16, new NativeBytes { UIntValue = sequence });
            Write32(packet, 20, new NativeBytes { FloatValue = x });
            Write32(packet, 24, new NativeBytes { FloatValue = y });
            Write32(packet, 28, new NativeBytes { IntValue = gunslingTarget });
            return packet;
        }

        internal static bool IsValid(byte[] packet)
        {
            return IsValidSlice(new PacketSlice(packet));
        }

        internal static bool IsValidSlice(PacketSlice packet)
        {
            if (packet.Length < 12 || packet.Length > WireProtocol.MaxInnerPayload
                || packet.ReadUInt32(0) != WireProtocol.Magic || packet[4] != Message)
                return false;
            if (packet[5] != Snapshot)
                return packet.Length == 32 && packet[5] <= StoneWave && packet[5] >= OwnerProfile
                    && IsFinite(packet.ReadSingle(20))
                    && IsFinite(packet.ReadSingle(24))
                    && (packet[5] == OwnerProfile || packet.ReadUInt32(28) == 0);
            if (packet[6] > 4 || packet[7] > 3 || (packet[6] != 0 && packet[7] == 0)) return false;
            int offset = 12;
            for (int index = 0; index < packet[6]; index++)
            {
                if (offset + 18 > packet.Length
                    || packet.ReadUInt32(offset + 4) == 0
                    || packet[offset + 8] != packet[7]
                    || packet[offset + 9] > 26 || packet[offset + 10] > 11 || packet[offset + 11] != 0
                    || !IsFinite(packet.ReadSingle(offset + 12))
                    || packet.ReadUInt16(offset + 16) >= (1 << packet[offset + 10])) return false;
                int room = packet.ReadInt32(offset);
                for (int prior = 12; prior < offset; prior += 18 + packet[prior + 9] * 2 + packet[prior + 10] * 8)
                    if (packet.ReadInt32(prior) == room) return false;
                int positions = offset + 18 + packet[offset + 9] * 2;
                int end = positions + packet[offset + 10] * 8;
                if (end > packet.Length) return false;
                for (int position = positions; position < end; position += 4)
                    if (!IsFinite(packet.ReadSingle(position))) return false;
                offset = end;
            }
            return offset == packet.Length;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
