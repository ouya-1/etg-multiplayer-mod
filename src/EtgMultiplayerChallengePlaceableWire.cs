using System;
using System.Collections.Generic;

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

        internal static byte[] Write(uint sequence, byte revision, IList<Record> records, int start, int count)
        {
            byte[] packet = new byte[12 + count * RecordSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = ChallengeRoomWire.Message;
            packet[5] = Kind;
            packet[6] = (byte)count;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            for (int index = 0; index < count; index++)
            {
                Record record = records[start + index];
                int offset = 12 + index * RecordSize;
                Array.Copy(BitConverter.GetBytes(record.Id), 0, packet, offset, 4);
                Array.Copy(BitConverter.GetBytes(record.Room), 0, packet, offset + 4, 4);
                Array.Copy(BitConverter.GetBytes(record.Generation), 0, packet, offset + 8, 4);
                Array.Copy(BitConverter.GetBytes(record.CatalogId), 0, packet, offset + 12, 2);
                Array.Copy(BitConverter.GetBytes(record.Variant), 0, packet, offset + 14, 2);
                packet[offset + 16] = record.Type;
                packet[offset + 17] = record.Mode;
                packet[offset + 18] = record.Flags;
                packet[offset + 19] = record.Phase;
                Array.Copy(BitConverter.GetBytes(record.LocationX), 0, packet, offset + 20, 4);
                Array.Copy(BitConverter.GetBytes(record.LocationY), 0, packet, offset + 24, 4);
                Array.Copy(BitConverter.GetBytes(record.X), 0, packet, offset + 28, 4);
                Array.Copy(BitConverter.GetBytes(record.Y), 0, packet, offset + 32, 4);
                Array.Copy(BitConverter.GetBytes(record.Z), 0, packet, offset + 36, 4);
                Array.Copy(BitConverter.GetBytes(record.StateTimer), 0, packet, offset + 40, 4);
                Array.Copy(BitConverter.GetBytes(record.TriggerTimer), 0, packet, offset + 44, 4);
                Array.Copy(BitConverter.GetBytes(record.DisabledTimer), 0, packet, offset + 48, 4);
                Array.Copy(BitConverter.GetBytes(record.HammerId), 0, packet, offset + 52, 2);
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
