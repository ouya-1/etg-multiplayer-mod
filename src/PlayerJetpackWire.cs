using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class PlayerJetpackWire
    {
        internal const byte Message = 0x2A;
        internal const int ItemId = 106, HeaderSize = 20, PartSize = 76, PartCount = 3, StateSize = HeaderSize + PartSize * PartCount;
        internal const byte Present = 1, Attached = 2;
        internal const byte Visible = 1, FlipX = 2, FlipY = 4, Perpendicular = 8;

        internal struct Part
        {
            internal ushort Sprite;
            internal short Clip, Frame;
            internal byte Layer, Flags;
            internal int SortingLayer, SortingOrder;
            internal Vector3 Position, Euler, Scale, SpriteScale;
            internal float Height, Depth;
            internal Color32 Color;
        }

        internal struct Frame
        {
            internal byte Slot, Flags;
            internal uint Instance, Sequence, SourceTick;
            internal Part Root, Exhaust, Floor;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[(frame.Flags & Present) == 0 ? HeaderSize : StateSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message; packet[5] = frame.Slot; packet[6] = revision; packet[7] = frame.Flags;
            ProjectileWire.WriteUInt32(packet, 8, frame.Sequence);
            ProjectileWire.WriteUInt32(packet, 12, frame.SourceTick);
            ProjectileWire.WriteUInt32(packet, 16, frame.Instance);
            if (packet.Length == HeaderSize) return packet;
            WritePart(packet, HeaderSize, frame.Root);
            WritePart(packet, HeaderSize + PartSize, frame.Exhaust);
            WritePart(packet, HeaderSize + PartSize * 2, frame.Floor);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] > 3 || packet[start + 6] != revision || (packet[start + 7] & ~3) != 0) return false;
            if ((packet[start + 7] & Present) == 0)
                return packetLength == HeaderSize && packet[start + 7] == 0 && BitConverter.ToUInt32(packet, start + 16) == 0;
            if (packetLength != StateSize || BitConverter.ToUInt32(packet, start + 16) == 0) return false;
            for (int index = 0; index < PartCount; index++)
            {
                int offset = HeaderSize + index * PartSize;
                if (packet[start + offset + 2] > 31 || (packet[start + offset + 3] & ~15) != 0) return false;
                int sprite = BitConverter.ToUInt16(packet, start + offset);
                if (index == 0 ? sprite != 438 && sprite != 439 : index == 1 ? sprite < 36 || sprite > 39 : sprite < 37 || sprite > 40) return false;
                short clip = BitConverter.ToInt16(packet, start + offset + 72), frame = BitConverter.ToInt16(packet, start + offset + 74);
                if (clip < -1 || frame < -1 || (clip == -1) != (frame == -1) || (clip >= 0 && frame >= (index == 0 ? 2 : 4))) return false;
                for (int field = 12; field <= 68; field += 4)
                {
                    if (field == 64) continue;
                    float value = BitConverter.ToSingle(packet, start + offset + field);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Flags = packet[7], Sequence = BitConverter.ToUInt32(packet, 8),
                SourceTick = BitConverter.ToUInt32(packet, 12), Instance = BitConverter.ToUInt32(packet, 16) };
            if ((frame.Flags & Present) != 0)
            {
                frame.Root = ReadPart(packet, HeaderSize);
                frame.Exhaust = ReadPart(packet, HeaderSize + PartSize);
                frame.Floor = ReadPart(packet, HeaderSize + PartSize * 2);
            }
            return frame;
        }

        private static void WritePart(byte[] packet, int offset, Part part)
        {
            ProjectileWire.WriteUInt16(packet, offset, part.Sprite); packet[offset + 2] = part.Layer; packet[offset + 3] = part.Flags;
            ProjectileWire.WriteUInt32(packet, offset + 4, unchecked((uint)part.SortingLayer));
            ProjectileWire.WriteUInt32(packet, offset + 8, unchecked((uint)part.SortingOrder));
            PutVector(packet, offset + 12, part.Position); PutVector(packet, offset + 24, part.Euler);
            PutVector(packet, offset + 36, part.Scale); PutVector(packet, offset + 48, part.SpriteScale);
            ProjectileWire.WriteSingle(packet, offset + 60, part.Height);
            packet[offset + 64] = part.Color.r; packet[offset + 65] = part.Color.g; packet[offset + 66] = part.Color.b; packet[offset + 67] = part.Color.a;
            ProjectileWire.WriteSingle(packet, offset + 68, part.Depth);
            ProjectileWire.WriteUInt16(packet, offset + 72, unchecked((ushort)part.Clip));
            ProjectileWire.WriteUInt16(packet, offset + 74, unchecked((ushort)part.Frame));
        }

        private static Part ReadPart(byte[] packet, int offset)
        {
            return new Part { Sprite = BitConverter.ToUInt16(packet, offset), Layer = packet[offset + 2], Flags = packet[offset + 3],
                SortingLayer = BitConverter.ToInt32(packet, offset + 4), SortingOrder = BitConverter.ToInt32(packet, offset + 8),
                Position = ReadVector(packet, offset + 12), Euler = ReadVector(packet, offset + 24), Scale = ReadVector(packet, offset + 36),
                SpriteScale = ReadVector(packet, offset + 48), Height = BitConverter.ToSingle(packet, offset + 60),
                Color = new Color32(packet[offset + 64], packet[offset + 65], packet[offset + 66], packet[offset + 67]),
                Depth = BitConverter.ToSingle(packet, offset + 68), Clip = BitConverter.ToInt16(packet, offset + 72),
                Frame = BitConverter.ToInt16(packet, offset + 74) };
        }

        private static void PutVector(byte[] packet, int offset, Vector3 value)
        {
            ProjectileWire.WriteSingle(packet, offset, value.x); ProjectileWire.WriteSingle(packet, offset + 4, value.y); ProjectileWire.WriteSingle(packet, offset + 8, value.z);
        }

        private static Vector3 ReadVector(byte[] packet, int offset)
        { return new Vector3(BitConverter.ToSingle(packet, offset), BitConverter.ToSingle(packet, offset + 4), BitConverter.ToSingle(packet, offset + 8)); }
    }
}
