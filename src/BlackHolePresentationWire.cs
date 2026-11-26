using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class BlackHolePresentationWire
    {
        internal const byte StateMessage = 0x2E, EndMessage = 0x2F;
        internal const int HeaderSize = 16, StateSize = 36;

        internal struct Frame
        {
            internal byte Slot;
            internal uint Instance, Sequence;
            internal bool Ended;
            internal Vector2 Center;
            internal float Strength, TimePulse, RadiusFactor;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[frame.Ended ? HeaderSize : StateSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = frame.Ended ? EndMessage : StateMessage;
            packet[5] = frame.Slot; packet[6] = revision;
            ProjectileWire.WriteUInt32(packet, 8, frame.Instance);
            ProjectileWire.WriteUInt32(packet, 12, frame.Sequence);
            if (frame.Ended) return packet;
            ProjectileWire.WriteSingle(packet, 16, frame.Center.x);
            ProjectileWire.WriteSingle(packet, 20, frame.Center.y);
            ProjectileWire.WriteSingle(packet, 24, frame.Strength);
            ProjectileWire.WriteSingle(packet, 28, frame.TimePulse);
            ProjectileWire.WriteSingle(packet, 32, frame.RadiusFactor);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length < HeaderSize || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[5] > 3 || packet[6] != revision || packet[7] != 0 || BitConverter.ToUInt32(packet, 8) == 0)
                return false;
            if (packet[4] == EndMessage) return packet.Length == HeaderSize;
            if (packet[4] != StateMessage || packet.Length != StateSize) return false;
            for (int offset = 16; offset < StateSize; offset += 4)
            {
                float value = ProjectileWire.ReadSingle(packet, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Instance = BitConverter.ToUInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12), Ended = packet[4] == EndMessage };
            if (frame.Ended) return frame;
            frame.Center = new Vector2(ProjectileWire.ReadSingle(packet, 16), ProjectileWire.ReadSingle(packet, 20));
            frame.Strength = ProjectileWire.ReadSingle(packet, 24);
            frame.TimePulse = ProjectileWire.ReadSingle(packet, 28);
            frame.RadiusFactor = ProjectileWire.ReadSingle(packet, 32);
            return frame;
        }
    }
}
