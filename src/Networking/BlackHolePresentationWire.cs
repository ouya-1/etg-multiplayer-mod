using System;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class BlackHolePresentationWire
    {
        internal const byte StateMessage = 0x2E, EndMessage = 0x2F;
        internal const int HeaderSize = 16, StateSize = 68;

        internal struct Frame
        {
            internal byte Slot;
            internal uint Instance, Sequence;
            internal bool Ended, CoreActive, DestroysBullets, OuterLimits, PlanetReport;
            internal byte OwnerSlot;
            internal uint OwnerBinding, Planets;
            internal Vector2 Center, PhysicsCenter;
            internal float Strength, TimePulse, RadiusFactor;
            internal float Radius, RadiusSquared, Gravity, ActorGravity, DamageRadius, EnemyDps;
        }

        internal static byte[] Encode(Frame frame, byte revision)
        {
            byte[] packet = new byte[frame.PlanetReport ? 28 : frame.Ended ? HeaderSize : StateSize];
            ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
            packet[4] = frame.Ended || frame.PlanetReport ? EndMessage : StateMessage;
            packet[5] = frame.Slot; packet[6] = revision;
            if (!frame.Ended) packet[7] = (byte)((frame.CoreActive ? 1 : 0) | (frame.DestroysBullets ? 2 : 0) | (frame.OuterLimits ? 4 : 0));
            ProjectileWire.WriteUInt32(packet, 8, frame.Instance);
            ProjectileWire.WriteUInt32(packet, 12, frame.Sequence);
            if (frame.PlanetReport)
            {
                packet[7] = 1; packet[16] = frame.OwnerSlot;
                ProjectileWire.WriteUInt32(packet, 20, frame.OwnerBinding);
                ProjectileWire.WriteUInt32(packet, 24, frame.Planets);
                return packet;
            }
            if (frame.Ended) return packet;
            ProjectileWire.WriteSingle(packet, 16, frame.Center.x);
            ProjectileWire.WriteSingle(packet, 20, frame.Center.y);
            ProjectileWire.WriteSingle(packet, 24, frame.Strength);
            ProjectileWire.WriteSingle(packet, 28, frame.TimePulse);
            ProjectileWire.WriteSingle(packet, 32, frame.RadiusFactor);
            ProjectileWire.WriteSingle(packet, 36, frame.PhysicsCenter.x);
            ProjectileWire.WriteSingle(packet, 40, frame.PhysicsCenter.y);
            ProjectileWire.WriteSingle(packet, 44, frame.Radius);
            ProjectileWire.WriteSingle(packet, 48, frame.RadiusSquared);
            ProjectileWire.WriteSingle(packet, 52, frame.Gravity);
            ProjectileWire.WriteSingle(packet, 56, frame.ActorGravity);
            ProjectileWire.WriteSingle(packet, 60, frame.DamageRadius);
            ProjectileWire.WriteSingle(packet, 64, frame.EnemyDps);
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidRange(packet, 0, packet == null ? 0 : packet.Length, revision);
        }

        internal static bool ValidRange(byte[] packet, int start, int packetLength, byte revision)
        {
            if (packet == null || packetLength < HeaderSize || BitConverter.ToUInt32(packet, start) != WireProtocol.Magic
                || packet[start + 5] > 3 || packet[start + 6] != revision || BitConverter.ToUInt32(packet, start + 8) == 0)
                return false;
            if (packet[start + 4] == EndMessage)
                return packet[start + 7] == 0 ? packetLength == HeaderSize : packet[start + 7] == 1 && packetLength == 28
                    && packet[start + 16] <= 3 && packet[start + 17] == 0 && packet[start + 18] == 0 && packet[start + 19] == 0
                    && BitConverter.ToUInt32(packet, start + 20) != 0 && BitConverter.ToInt32(packet, start + 24) > 0;
            if (packet[start + 4] != StateMessage || packetLength != StateSize || (packet[start + 7] & ~7) != 0) return false;
            for (int offset = 16; offset < StateSize; offset += 4)
            {
                float value = ProjectileWire.ReadSingle(packet, start + offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                if (offset >= 44 && value < 0f) return false;
            }
            return true;
        }

        internal static Frame ReadValidated(byte[] packet)
        {
            Frame frame = new Frame { Slot = packet[5], Instance = BitConverter.ToUInt32(packet, 8),
                Sequence = BitConverter.ToUInt32(packet, 12), Ended = packet[4] == EndMessage };
            if (frame.Ended && packet[7] == 1)
            {
                frame.Ended = false; frame.PlanetReport = true; frame.OwnerSlot = packet[16];
                frame.OwnerBinding = BitConverter.ToUInt32(packet, 20); frame.Planets = BitConverter.ToUInt32(packet, 24);
                return frame;
            }
            if (frame.Ended) return frame;
            frame.Center = new Vector2(ProjectileWire.ReadSingle(packet, 16), ProjectileWire.ReadSingle(packet, 20));
            frame.Strength = ProjectileWire.ReadSingle(packet, 24);
            frame.TimePulse = ProjectileWire.ReadSingle(packet, 28);
            frame.RadiusFactor = ProjectileWire.ReadSingle(packet, 32);
            frame.CoreActive = (packet[7] & 1) != 0; frame.DestroysBullets = (packet[7] & 2) != 0;
            frame.OuterLimits = (packet[7] & 4) != 0;
            frame.PhysicsCenter = new Vector2(ProjectileWire.ReadSingle(packet, 36), ProjectileWire.ReadSingle(packet, 40));
            frame.Radius = ProjectileWire.ReadSingle(packet, 44);
            frame.RadiusSquared = ProjectileWire.ReadSingle(packet, 48);
            frame.Gravity = ProjectileWire.ReadSingle(packet, 52);
            frame.ActorGravity = ProjectileWire.ReadSingle(packet, 56);
            frame.DamageRadius = ProjectileWire.ReadSingle(packet, 60);
            frame.EnemyDps = ProjectileWire.ReadSingle(packet, 64);
            return frame;
        }
    }
}
