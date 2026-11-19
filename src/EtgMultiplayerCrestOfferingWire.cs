using System;
using System.Collections.Generic;
using System.IO;

namespace EtgMultiplayer
{
    public enum CrestOfferingCommand : byte { Request = 1, Prepare, Offer, Commit, Ack, Reject, Query, Cancel }

    public sealed class CrestOfferingFrame
    {
        public CrestOfferingCommand command;
        public Guid operation, requester, token;
        public uint epoch, request;
        public int floor, door;
        public float x, y;
        public byte slot;
        public readonly Dictionary<Guid, Guid> offerings = new Dictionary<Guid, Guid>();
    }

    public static class CrestOfferingWire
    {
        public const byte Message = 0x6C;
        public const int Header = 81;

        public static byte[] Build(CrestOfferingFrame frame)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(0x4D475445u);
                writer.Write(Message);
                writer.Write((byte)1);
                writer.Write((byte)frame.command);
                writer.Write(frame.slot);
                writer.Write(frame.epoch);
                writer.Write(frame.floor);
                writer.Write(frame.door);
                writer.Write(frame.request);
                writer.Write(frame.x);
                writer.Write(frame.y);
                writer.Write(frame.operation.ToByteArray());
                writer.Write(frame.requester.ToByteArray());
                writer.Write(frame.token.ToByteArray());
                writer.Write((byte)frame.offerings.Count);
                foreach (var offering in frame.offerings)
                {
                    writer.Write(offering.Key.ToByteArray());
                    writer.Write(offering.Value.ToByteArray());
                }
                return stream.ToArray();
            }
        }

        public static bool TryRead(byte[] packet, out CrestOfferingFrame frame)
        {
            frame = null;
            if (packet == null || packet.Length < Header || packet.Length > Header + 128
                || BitConverter.ToUInt32(packet, 0) != 0x4D475445u || packet[4] != Message
                || packet[5] != 1 || packet[6] < 1 || packet[6] > 8 || packet[7] > 3
                || packet[80] > 4 || packet.Length != Header + packet[80] * 32) return false;
            using (var reader = new BinaryReader(new MemoryStream(packet, false)))
            {
                reader.BaseStream.Position = 6;
                var value = new CrestOfferingFrame {
                    command = (CrestOfferingCommand)reader.ReadByte(), slot = reader.ReadByte(),
                    epoch = reader.ReadUInt32(), floor = reader.ReadInt32(), door = reader.ReadInt32(),
                    request = reader.ReadUInt32(), x = reader.ReadSingle(), y = reader.ReadSingle(),
                    operation = new Guid(reader.ReadBytes(16)), requester = new Guid(reader.ReadBytes(16)),
                    token = new Guid(reader.ReadBytes(16)) };
                if (value.epoch == 0 || value.floor < 1 || value.floor > ushort.MaxValue
                    || value.door <= 0 || value.request == 0 || value.operation == Guid.Empty
                    || value.requester == Guid.Empty || float.IsNaN(value.x) || float.IsInfinity(value.x)
                    || float.IsNaN(value.y) || float.IsInfinity(value.y)) return false;
                int count = reader.ReadByte();
                for (int index = 0; index < count; index++)
                {
                    Guid owner = new Guid(reader.ReadBytes(16)), token = new Guid(reader.ReadBytes(16));
                    if (owner == Guid.Empty || value.offerings.ContainsKey(owner)) return false;
                    value.offerings.Add(owner, token);
                }
                if (value.command == CrestOfferingCommand.Request && value.token == Guid.Empty) return false;
                if (value.command == CrestOfferingCommand.Commit
                    && (!value.offerings.ContainsKey(value.requester)
                        || value.offerings[value.requester] != value.token || value.token == Guid.Empty)) return false;
                frame = value;
                return true;
            }
        }

        public static bool Complete(byte[] packet)
        {
            CrestOfferingFrame frame;
            return TryRead(packet, out frame);
        }

        public static CrestOfferingFrame Copy(CrestOfferingFrame source, CrestOfferingCommand command)
        {
            var result = new CrestOfferingFrame {
                command = command, slot = source.slot, epoch = source.epoch, floor = source.floor,
                door = source.door, request = source.request, x = source.x, y = source.y,
                operation = source.operation, requester = source.requester, token = source.token };
            foreach (var offering in source.offerings) result.offerings.Add(offering.Key, offering.Value);
            return result;
        }
    }
}
