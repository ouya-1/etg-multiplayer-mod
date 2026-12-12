using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal static class ChallengePlaceableWire
    {
        internal const byte Kind = 5;
        internal const byte Flame = 1;
        internal const byte Curse = 2;
        internal const byte Hammer = 3;
        internal const byte Gone = 1;
        internal const byte Stopped = 2;
        internal const byte Broken = 4;
        internal const int RecordSize = 60;
        internal const int MaxRecords = (WireProtocol.MaxInnerPayload - 12) / RecordSize;

        internal sealed class Record
        {
            internal uint Id, Generation;
            internal int Room, LocationX, LocationY;
            internal ushort CatalogId, Variant, HammerId;
            internal byte Type, Mode, Flags, Phase;
            internal float X, Y, Z, StateTimer, TriggerTimer, DisabledTimer;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal uint U32;
            [FieldOffset(0)] internal int I32;
            [FieldOffset(0)] internal ushort U16;
            [FieldOffset(0)] internal float F32;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write16(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            internal void Write32(byte[] packet, int offset)
            {
                Write16(packet, offset);
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Write(uint sequence, byte revision, IList<Record> records, int start, int count)
        {
            byte[] packet = new byte[12 + count * RecordSize];
            new NativeBytes { U32 = WireProtocol.Magic }.Write32(packet, 0);
            packet[4] = ChallengeRoomWire.Message;
            packet[5] = Kind;
            packet[6] = (byte)count;
            packet[7] = revision;
            new NativeBytes { U32 = sequence }.Write32(packet, 8);
            for (int index = 0; index < count; index++)
            {
                Record record = records[start + index];
                int offset = 12 + index * RecordSize;
                new NativeBytes { U32 = record.Id }.Write32(packet, offset);
                new NativeBytes { I32 = record.Room }.Write32(packet, offset + 4);
                new NativeBytes { U32 = record.Generation }.Write32(packet, offset + 8);
                new NativeBytes { U16 = record.CatalogId }.Write16(packet, offset + 12);
                new NativeBytes { U16 = record.Variant }.Write16(packet, offset + 14);
                packet[offset + 16] = record.Type;
                packet[offset + 17] = record.Mode;
                packet[offset + 18] = record.Flags;
                packet[offset + 19] = record.Phase;
                new NativeBytes { I32 = record.LocationX }.Write32(packet, offset + 20);
                new NativeBytes { I32 = record.LocationY }.Write32(packet, offset + 24);
                new NativeBytes { F32 = record.X }.Write32(packet, offset + 28);
                new NativeBytes { F32 = record.Y }.Write32(packet, offset + 32);
                new NativeBytes { F32 = record.Z }.Write32(packet, offset + 36);
                new NativeBytes { F32 = record.StateTimer }.Write32(packet, offset + 40);
                new NativeBytes { F32 = record.TriggerTimer }.Write32(packet, offset + 44);
                new NativeBytes { F32 = record.DisabledTimer }.Write32(packet, offset + 48);
                new NativeBytes { U16 = record.HammerId }.Write16(packet, offset + 52);
            }
            return packet;
        }

        internal static Record Read(byte[] packet, int index)
        {
            int offset = 12 + index * RecordSize;
            return new Record
            {
                Id = BitConverter.ToUInt32(packet, offset), Room = BitConverter.ToInt32(packet, offset + 4),
                Generation = BitConverter.ToUInt32(packet, offset + 8), CatalogId = BitConverter.ToUInt16(packet, offset + 12),
                Variant = BitConverter.ToUInt16(packet, offset + 14), Type = packet[offset + 16], Mode = packet[offset + 17],
                Flags = packet[offset + 18], Phase = packet[offset + 19], LocationX = BitConverter.ToInt32(packet, offset + 20),
                LocationY = BitConverter.ToInt32(packet, offset + 24), X = BitConverter.ToSingle(packet, offset + 28),
                Y = BitConverter.ToSingle(packet, offset + 32), Z = BitConverter.ToSingle(packet, offset + 36),
                StateTimer = BitConverter.ToSingle(packet, offset + 40), TriggerTimer = BitConverter.ToSingle(packet, offset + 44),
                DisabledTimer = BitConverter.ToSingle(packet, offset + 48), HammerId = BitConverter.ToUInt16(packet, offset + 52)
            };
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), revision);
        }

        internal static bool ValidSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length < 12 || packet[4] != ChallengeRoomWire.Message || packet[5] != Kind
                || packet[6] == 0 || packet[6] > MaxRecords || packet[7] != revision
                || packet.ReadUInt32(0) != WireProtocol.Magic || packet.ReadUInt32(8) == 0
                || packet.Length != 12 + packet[6] * RecordSize) return false;
            for (int index = 0; index < packet[6]; index++)
            {
                int offset = 12 + index * RecordSize;
                if (packet.ReadUInt32(offset) == 0 || packet.ReadUInt32(offset + 8) == 0
                    || packet[offset + 16] < Flame || packet[offset + 16] > Hammer
                    || packet[offset + 17] < 1 || packet[offset + 17] > 3
                    || (packet[offset + 18] & ~7) != 0 || packet[offset + 19] > 3
                    || (packet[offset + 16] == Hammer && packet.ReadUInt16(offset + 52) == 0)) return false;
                for (int position = offset + 28; position <= offset + 48; position += 4)
                {
                    float value = packet.ReadSingle(position);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
                for (int reserved = offset + 54; reserved < offset + RecordSize; reserved++)
                    if (packet[reserved] != 0) return false;
            }
            return true;
        }
    }
}
