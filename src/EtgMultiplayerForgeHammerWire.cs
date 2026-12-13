using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal enum ForgeHammerPhase : byte
    {
        InitialDelay,
        PreSwing,
        Swing,
        Grounded,
        UpSwing,
        Gone
    }

    internal struct ForgeHammerAnimation
    {
        internal ushort Clip, Frame, Sprite;
        internal byte Flags;
        internal float Height;
    }

    internal sealed class ForgeHammerFrame
    {
        internal ushort HammerId;
        internal int RoomX, RoomY, PlacedX, PlacedY;
        internal uint Sequence, SourceMillis, Impact;
        internal ForgeHammerPhase Phase;
        internal byte Flags, TargetSlot;
        internal float PositionX, PositionY, PositionZ, TargetX, TargetY;
        internal readonly ForgeHammerAnimation[] Animations = new ForgeHammerAnimation[4];
        internal uint[] Projectiles = new uint[0];
    }

    internal static class ForgeHammerWire
    {
        internal const byte Message = 0xDD;
        internal const int Size = 108;
        internal const int MaxImpactProjectiles = 64;
        internal const byte Active = 1, Left = 2, BodyEnabled = 4;
        internal const byte Visible = 1, ObjectActive = 2, Playing = 4;
        internal const ushort NoClip = ushort.MaxValue;

        // Overlay each scalar with its bytes in native memory order.
        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal ushort Short;
            [FieldOffset(0)] internal int Signed;
            [FieldOffset(0)] internal uint Unsigned;
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] internal byte B0;
            [FieldOffset(1)] internal byte B1;
            [FieldOffset(2)] internal byte B2;
            [FieldOffset(3)] internal byte B3;

            internal void WriteFour(byte[] packet, int offset)
            {
                packet[offset] = B0;
                packet[offset + 1] = B1;
                packet[offset + 2] = B2;
                packet[offset + 3] = B3;
            }
        }

        private static void Write(byte[] packet, int offset, ushort value)
        {
            NativeBytes bytes = new NativeBytes { Short = value };
            packet[offset] = bytes.B0;
            packet[offset + 1] = bytes.B1;
        }

        private static void Write(byte[] packet, int offset, int value)
        {
            NativeBytes bytes = new NativeBytes { Signed = value };
            bytes.WriteFour(packet, offset);
        }

        private static void Write(byte[] packet, int offset, uint value)
        {
            NativeBytes bytes = new NativeBytes { Unsigned = value };
            bytes.WriteFour(packet, offset);
        }

        private static void Write(byte[] packet, int offset, float value)
        {
            NativeBytes bytes = new NativeBytes { Single = value };
            bytes.WriteFour(packet, offset);
        }

        internal static byte[] Encode(ForgeHammerFrame frame, byte revision)
        {
            byte[] packet = new byte[Size + frame.Projectiles.Length * 4];
            Write(packet, 0, WireProtocol.Magic);
            packet[4] = Message;
            packet[5] = (byte)frame.Phase;
            packet[6] = frame.Flags;
            packet[7] = revision;
            Write(packet, 8, frame.RoomX);
            Write(packet, 12, frame.RoomY);
            Write(packet, 16, frame.PlacedX);
            Write(packet, 20, frame.PlacedY);
            Write(packet, 24, frame.Sequence);
            Write(packet, 28, frame.SourceMillis);
            Write(packet, 32, frame.Impact);
            packet[36] = frame.TargetSlot;
            packet[37] = (byte)frame.Projectiles.Length;
            Write(packet, 38, frame.HammerId);
            Write(packet, 40, frame.PositionX);
            Write(packet, 44, frame.PositionY);
            Write(packet, 48, frame.PositionZ);
            Write(packet, 52, frame.TargetX);
            Write(packet, 56, frame.TargetY);
            for (int index = 0; index < frame.Animations.Length; index++)
            {
                ForgeHammerAnimation animation = frame.Animations[index];
                int offset = 60 + index * 12;
                Write(packet, offset, animation.Clip);
                Write(packet, offset + 2, animation.Frame);
                Write(packet, offset + 4, animation.Sprite);
                packet[offset + 6] = animation.Flags;
                Write(packet, offset + 8, animation.Height);
            }
            for (int index = 0; index < frame.Projectiles.Length; index++)
                Write(packet, Size + index * 4, frame.Projectiles[index]);
            return packet;
        }

        internal static bool TryRead(byte[] packet, byte revision, out ForgeHammerFrame frame)
        {
            frame = null;
            if (packet == null || packet.Length < Size || packet[37] > MaxImpactProjectiles
                || packet.Length != Size + packet[37] * 4
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic || packet[4] != Message
                || packet[5] > (byte)ForgeHammerPhase.Gone || (packet[6] & ~7) != 0
                || packet[7] != revision
                || (packet[36] > 3 && packet[36] != byte.MaxValue)
                || BitConverter.ToUInt16(packet, 38) == 0 || BitConverter.ToUInt32(packet, 24) == 0)
                return false;
            for (int offset = 40; offset < 60; offset += 4)
            {
                float value = BitConverter.ToSingle(packet, offset);
                if (float.IsNaN(value) || float.IsInfinity(value)) return false;
            }
            ForgeHammerFrame incoming = new ForgeHammerFrame {
                Phase = (ForgeHammerPhase)packet[5], Flags = packet[6], TargetSlot = packet[36],
                RoomX = BitConverter.ToInt32(packet, 8), RoomY = BitConverter.ToInt32(packet, 12),
                PlacedX = BitConverter.ToInt32(packet, 16), PlacedY = BitConverter.ToInt32(packet, 20),
                Sequence = BitConverter.ToUInt32(packet, 24), SourceMillis = BitConverter.ToUInt32(packet, 28),
                Impact = BitConverter.ToUInt32(packet, 32), HammerId = BitConverter.ToUInt16(packet, 38),
                PositionX = BitConverter.ToSingle(packet, 40), PositionY = BitConverter.ToSingle(packet, 44),
                PositionZ = BitConverter.ToSingle(packet, 48), TargetX = BitConverter.ToSingle(packet, 52),
                TargetY = BitConverter.ToSingle(packet, 56)
            };
            for (int index = 0; index < incoming.Animations.Length; index++)
            {
                int offset = 60 + index * 12;
                float height = BitConverter.ToSingle(packet, offset + 8);
                if ((packet[offset + 6] & ~7) != 0 || packet[offset + 7] != 0
                    || float.IsNaN(height) || float.IsInfinity(height)) return false;
                incoming.Animations[index] = new ForgeHammerAnimation {
                    Clip = BitConverter.ToUInt16(packet, offset), Frame = BitConverter.ToUInt16(packet, offset + 2),
                    Sprite = BitConverter.ToUInt16(packet, offset + 4), Flags = packet[offset + 6], Height = height
                };
            }
            incoming.Projectiles = new uint[packet[37]];
            for (int index = 0; index < incoming.Projectiles.Length; index++)
            {
                uint id = BitConverter.ToUInt32(packet, Size + index * 4);
                if (id == 0) return false;
                incoming.Projectiles[index] = id;
            }
            frame = incoming;
            return true;
        }
    }
}
