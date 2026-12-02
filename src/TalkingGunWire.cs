using System;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class TalkingGunWire
    {
        internal const byte StateMessage = 0x2D;
        internal const ushort GunId = 338;
        internal const byte Present = 1, Registered = 2, Secondary = 4;
        internal const int HeaderSize = 20, TextOffset = 46;

        internal struct Frame
        {
            internal byte Slot, Flags;
            internal uint Sequence, Instance;
            internal ushort EquipmentRevision;
            internal Vector3 Position, BoxOffset;
            internal string Text;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            bool present = (frame.Flags & Present) != 0;
            byte[] text = present ? Encoding.UTF8.GetBytes(frame.Text) : new byte[0];
            byte[] packet = new byte[present ? TextOffset + text.Length : HeaderSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = StateMessage; packet[5] = frame.Slot; packet[6] = revision; packet[7] = frame.Flags;
            ProjectileWire.WriteUInt32(packet, 8, frame.Sequence);
            ProjectileWire.WriteUInt32(packet, 12, frame.Instance);
            ProjectileWire.WriteUInt16(packet, 16, GunId);
            ProjectileWire.WriteUInt16(packet, 18, frame.EquipmentRevision);
            if (!present) return packet;
            ProjectileWire.WriteSingle(packet, 20, frame.Position.x);
            ProjectileWire.WriteSingle(packet, 24, frame.Position.y);
            ProjectileWire.WriteSingle(packet, 28, frame.Position.z);
            ProjectileWire.WriteSingle(packet, 32, frame.BoxOffset.x);
            ProjectileWire.WriteSingle(packet, 36, frame.BoxOffset.y);
            ProjectileWire.WriteSingle(packet, 40, frame.BoxOffset.z);
            ProjectileWire.WriteUInt16(packet, 44, (ushort)text.Length);
            Array.Copy(text, 0, packet, TextOffset, text.Length);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || packetLength > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic || packet[start + 4] != StateMessage
                || packet[start + 5] > 3 || packet[start + 6] != revision || (packet[start + 7] & ~7) != 0
                || BitConverter.ToUInt16(packet, start + 16) != GunId) return false;
            if ((packet[start + 7] & Present) == 0)
                return packetLength == HeaderSize && (packet[start + 7] & Registered) == 0;
            if (packetLength < TextOffset || BitConverter.ToUInt32(packet, start + 12) == 0
                || BitConverter.ToUInt16(packet, start + 44) != packetLength - TextOffset) return false;
            for (int offset = 20; offset < 44; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Flags = packet[7], Sequence = BitConverter.ToUInt32(packet, 8),
                Instance = BitConverter.ToUInt32(packet, 12), EquipmentRevision = BitConverter.ToUInt16(packet, 18) };
            if ((frame.Flags & Present) != 0)
            {
                frame.Position = new Vector3(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24), BitConverter.ToSingle(packet, 28));
                frame.BoxOffset = new Vector3(BitConverter.ToSingle(packet, 32), BitConverter.ToSingle(packet, 36), BitConverter.ToSingle(packet, 40));
                frame.Text = Encoding.UTF8.GetString(packet, TextOffset, packet.Length - TextOffset);
            }
            return frame;
        }
    }
}
