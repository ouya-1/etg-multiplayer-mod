using System;
using System.Runtime.InteropServices;

namespace EtgMultiplayer
{
    internal struct RatTrapdoorDig
    {
        internal ushort Pixel, Radius;
        internal float Amount;
    }

    internal sealed class RatTrapdoorMessage
    {
        internal int Id, TargetX, TargetY;
        internal uint Sequence;
        internal byte Slot, Operation, Chunk, Flags;
        internal float X, Y, Reveal, ExplosionX, ExplosionY;
        internal RatTrapdoorDig[] Digs;
        internal byte[] Pixels;
    }

    internal static class RatTrapdoorWire
    {
        internal const byte EnvironmentKind = 19;
        internal const byte State = 1, Dig = 6, Goop = 7, Blank = 8, Explosion = 9;
        internal const byte Open = 1, LockVisible = 2;
        internal const int Header = 40, ChunkPixels = 256, ChunkBytes = 512, MaskBytes = 8192, Chunks = 16, MaxDigs = 128;

        [StructLayout(LayoutKind.Explicit)]
        private struct NativeBytes
        {
            [FieldOffset(0)] internal ushort Short;
            [FieldOffset(0)] internal int Signed;
            [FieldOffset(0)] internal uint Unsigned;
            [FieldOffset(0)] internal float Single;
            [FieldOffset(0)] private byte b0;
            [FieldOffset(1)] private byte b1;
            [FieldOffset(2)] private byte b2;
            [FieldOffset(3)] private byte b3;

            internal void Write2(byte[] packet, int offset)
            {
                packet[offset] = b0;
                packet[offset + 1] = b1;
            }

            internal void Write4(byte[] packet, int offset)
            {
                Write2(packet, offset);
                packet[offset + 2] = b2;
                packet[offset + 3] = b3;
            }
        }

        internal static byte[] Build(RatTrapdoorMessage value, byte revision)
        {
            int count = value.Digs == null ? 0 : value.Digs.Length;
            int payload = value.Operation == State ? ChunkBytes : value.Operation == Goop ? 32
                : value.Operation == Dig ? count * 8 : 0;
            byte[] packet = new byte[Header + payload];
            NativeBytes bytes = new NativeBytes();
            bytes.Unsigned = WireProtocol.Magic; bytes.Write4(packet, 0);
            packet[4] = 0x7D; packet[5] = value.Slot; packet[7] = revision;
            bytes.Signed = value.Id; bytes.Write4(packet, 8);
            bytes.Unsigned = value.Sequence; bytes.Write4(packet, 12);
            bytes.Single = value.X; bytes.Write4(packet, 16);
            bytes.Single = value.Y; bytes.Write4(packet, 20);
            packet[24] = value.Operation; packet[25] = EnvironmentKind;
            if (value.Operation == State)
            {
                packet[26] = value.Chunk; packet[27] = value.Flags;
                bytes.Single = value.Reveal; bytes.Write4(packet, 28);
                bytes.Signed = value.TargetX; bytes.Write4(packet, 32);
                bytes.Signed = value.TargetY; bytes.Write4(packet, 36);
                Array.Copy(value.Pixels, value.Chunk * ChunkBytes, packet, Header, ChunkBytes);
            }
            else if (value.Operation == Dig)
            {
                bytes.Short = (ushort)count; bytes.Write2(packet, 26);
                for (int index = 0; index < count; index++)
                {
                    int offset = Header + index * 8;
                    bytes.Short = value.Digs[index].Pixel; bytes.Write2(packet, offset);
                    bytes.Short = value.Digs[index].Radius; bytes.Write2(packet, offset + 2);
                    bytes.Single = value.Digs[index].Amount; bytes.Write4(packet, offset + 4);
                }
            }
            else if (value.Operation == Goop) Array.Copy(value.Pixels, 0, packet, Header, 32);
            else if (value.Operation == Explosion)
            {
                bytes.Single = value.ExplosionX; bytes.Write4(packet, 28);
                bytes.Single = value.ExplosionY; bytes.Write4(packet, 32);
            }
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            return ValidSlice(new PacketSlice(packet), revision);
        }

        internal static bool ValidSlice(PacketSlice packet, byte revision)
        {
            if (packet.Length < Header || packet.ReadUInt32(0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[6] != 0 || packet[7] != revision || packet[25] != EnvironmentKind
                || packet.ReadInt32(8) <= 0 || packet.ReadUInt32(12) == 0
                || !Finite(packet.ReadSingle(16)) || !Finite(packet.ReadSingle(20))) return false;
            byte operation = packet[24];
            if (operation == State)
            {
                float reveal = packet.ReadSingle(28);
                return packet.Length == Header + ChunkBytes && packet[5] == 0 && packet[26] < Chunks
                    && (packet[27] & ~(Open | LockVisible)) == 0 && Finite(reveal) && reveal >= 0f && reveal <= 1f
                    && ((packet[27] & Open) == 0 || (packet.ReadInt32(32) >= 6
                        && packet.ReadInt32(36) == 6));
            }
            if (packet[5] < 1 || packet[5] > 3) return false;
            if (operation == Dig)
            {
                int count = packet.ReadUInt16(26);
                if (count == 0 || count > MaxDigs || packet.Length != Header + count * 8) return false;
                for (int index = 0; index < count; index++)
                {
                    int offset = Header + index * 8;
                    float amount = packet.ReadSingle(offset + 4);
                    if (packet.ReadUInt16(offset) >= 4096 || packet.ReadUInt16(offset + 2) != 10
                        || !Finite(amount) || amount <= 0f) return false;
                }
                return true;
            }
            if (operation == Goop) return packet.Length == Header + 32;
            return packet.Length == Header && (operation == Blank || operation == Explosion
                && Finite(packet.ReadSingle(28)) && Finite(packet.ReadSingle(32)));
        }

        internal static RatTrapdoorMessage Read(byte[] packet)
        {
            RatTrapdoorMessage value = new RatTrapdoorMessage {
                Id = BitConverter.ToInt32(packet, 8), Sequence = BitConverter.ToUInt32(packet, 12),
                X = BitConverter.ToSingle(packet, 16), Y = BitConverter.ToSingle(packet, 20),
                Slot = packet[5], Operation = packet[24], Chunk = packet[26], Flags = packet[27],
                Reveal = BitConverter.ToSingle(packet, 28), TargetX = BitConverter.ToInt32(packet, 32),
                TargetY = BitConverter.ToInt32(packet, 36)
            };
            if (value.Operation == State || value.Operation == Goop)
            {
                value.Pixels = new byte[packet.Length - Header];
                Array.Copy(packet, Header, value.Pixels, 0, value.Pixels.Length);
            }
            else if (value.Operation == Dig)
            {
                value.Digs = new RatTrapdoorDig[BitConverter.ToUInt16(packet, 26)];
                for (int index = 0; index < value.Digs.Length; index++)
                {
                    int offset = Header + index * 8;
                    value.Digs[index] = new RatTrapdoorDig { Pixel = BitConverter.ToUInt16(packet, offset),
                        Radius = BitConverter.ToUInt16(packet, offset + 2), Amount = BitConverter.ToSingle(packet, offset + 4) };
                }
            }
            else if (value.Operation == Explosion)
            {
                value.ExplosionX = BitConverter.ToSingle(packet, 28);
                value.ExplosionY = BitConverter.ToSingle(packet, 32);
            }
            return value;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
