using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class GunLightWire
    {
        internal const byte Message = 0x2B;
        internal const byte Present = 1, Visible = 2, Secondary = 4;
        internal const int HeaderSize = 20, StateSize = 104;

        internal struct Frame
        {
            internal byte Slot, Flags, Layer;
            internal ushort GunId, EquipmentRevision;
            internal uint Sequence, SourceTick;
            internal Vector3 Position, Scale;
            internal Quaternion Rotation;
            internal Color Color;
            internal float Intensity, Range, Depth, SpotAngle, BounceIntensity;
            internal int CullingMask;
            internal LightType Type;
            internal LightShadows Shadows;
            internal LightRenderMode RenderMode;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[(frame.Flags & Present) == 0 ? HeaderSize : StateSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = Message; packet[5] = frame.Slot; packet[6] = revision; packet[7] = frame.Flags;
            ProjectileWire.WriteUInt32(packet, 8, frame.Sequence);
            ProjectileWire.WriteUInt32(packet, 12, frame.SourceTick);
            ProjectileWire.WriteUInt16(packet, 16, frame.GunId);
            ProjectileWire.WriteUInt16(packet, 18, frame.EquipmentRevision);
            if (packet.Length == HeaderSize) return packet;
            packet[20] = frame.Layer; packet[21] = (byte)frame.Type;
            packet[22] = (byte)frame.Shadows; packet[23] = (byte)frame.RenderMode;
            ProjectileWire.WriteUInt32(packet, 24, unchecked((uint)frame.CullingMask));
            WriteVector(packet, 28, frame.Position);
            ProjectileWire.WriteSingle(packet, 40, frame.Rotation.x);
            ProjectileWire.WriteSingle(packet, 44, frame.Rotation.y);
            ProjectileWire.WriteSingle(packet, 48, frame.Rotation.z);
            ProjectileWire.WriteSingle(packet, 52, frame.Rotation.w);
            WriteVector(packet, 56, frame.Scale);
            ProjectileWire.WriteSingle(packet, 68, frame.Color.r);
            ProjectileWire.WriteSingle(packet, 72, frame.Color.g);
            ProjectileWire.WriteSingle(packet, 76, frame.Color.b);
            ProjectileWire.WriteSingle(packet, 80, frame.Color.a);
            ProjectileWire.WriteSingle(packet, 84, frame.Intensity);
            ProjectileWire.WriteSingle(packet, 88, frame.Range);
            ProjectileWire.WriteSingle(packet, 92, frame.Depth);
            ProjectileWire.WriteSingle(packet, 96, frame.SpotAngle);
            ProjectileWire.WriteSingle(packet, 100, frame.BounceIntensity);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 4] != Message || packet[start + 5] > 3 || packet[start + 6] != revision || (packet[start + 7] & ~7) != 0) return false;
            if ((packet[start + 7] & Present) == 0)
                return packetLength == HeaderSize && (packet[start + 7] & Visible) == 0;
            if (packetLength != StateSize || BitConverter.ToUInt16(packet, start + 16) == ushort.MaxValue
                || BitConverter.ToUInt16(packet, start + 18) == 0 || packet[start + 20] > 31 || packet[start + 21] > 3
                || packet[start + 22] > 2 || packet[start + 23] > 2) return false;
            for (int offset = 28; offset < StateSize; offset += 4)
            {
                float value = ProjectileWire.ReadSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            return ProjectileWire.ReadSingle(packet, start + 84) >= 0f && ProjectileWire.ReadSingle(packet, start + 88) >= 0f;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Flags = packet[7], Sequence = BitConverter.ToUInt32(packet, 8),
                SourceTick = BitConverter.ToUInt32(packet, 12), GunId = BitConverter.ToUInt16(packet, 16),
                EquipmentRevision = BitConverter.ToUInt16(packet, 18) };
            if ((frame.Flags & Present) == 0) return frame;
            frame.Layer = packet[20]; frame.Type = (LightType)packet[21];
            frame.Shadows = (LightShadows)packet[22]; frame.RenderMode = (LightRenderMode)packet[23];
            frame.CullingMask = BitConverter.ToInt32(packet, 24);
            frame.Position = ReadVector(packet, 28);
            frame.Rotation = new Quaternion(ProjectileWire.ReadSingle(packet, 40), ProjectileWire.ReadSingle(packet, 44),
                ProjectileWire.ReadSingle(packet, 48), ProjectileWire.ReadSingle(packet, 52));
            frame.Scale = ReadVector(packet, 56);
            frame.Color = new Color(ProjectileWire.ReadSingle(packet, 68), ProjectileWire.ReadSingle(packet, 72),
                ProjectileWire.ReadSingle(packet, 76), ProjectileWire.ReadSingle(packet, 80));
            frame.Intensity = ProjectileWire.ReadSingle(packet, 84); frame.Range = ProjectileWire.ReadSingle(packet, 88);
            frame.Depth = ProjectileWire.ReadSingle(packet, 92); frame.SpotAngle = ProjectileWire.ReadSingle(packet, 96);
            frame.BounceIntensity = ProjectileWire.ReadSingle(packet, 100);
            return frame;
        }

        private static void WriteVector(byte[] packet, int offset, Vector3 value)
        {
            ProjectileWire.WriteSingle(packet, offset, value.x);
            ProjectileWire.WriteSingle(packet, offset + 4, value.y);
            ProjectileWire.WriteSingle(packet, offset + 8, value.z);
        }

        private static Vector3 ReadVector(byte[] packet, int offset)
        {
            return new Vector3(ProjectileWire.ReadSingle(packet, offset), ProjectileWire.ReadSingle(packet, offset + 4),
                ProjectileWire.ReadSingle(packet, offset + 8));
        }
    }
}
