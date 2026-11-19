using System;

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

        internal static byte[] Build(RatTrapdoorMessage value, byte revision)
        {
            int count = value.Digs == null ? 0 : value.Digs.Length;
            int payload = value.Operation == State ? ChunkBytes : value.Operation == Goop ? 32
                : value.Operation == Dig ? count * 8 : 0;
            byte[] packet = new byte[Header + payload];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = 0x7D; packet[5] = value.Slot; packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(value.Id), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(value.Sequence), 0, packet, 12, 4);
            Array.Copy(BitConverter.GetBytes(value.X), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(value.Y), 0, packet, 20, 4);
            packet[24] = value.Operation; packet[25] = EnvironmentKind;
            if (value.Operation == State)
            {
                packet[26] = value.Chunk; packet[27] = value.Flags;
                Array.Copy(BitConverter.GetBytes(value.Reveal), 0, packet, 28, 4);
                Array.Copy(BitConverter.GetBytes(value.TargetX), 0, packet, 32, 4);
                Array.Copy(BitConverter.GetBytes(value.TargetY), 0, packet, 36, 4);
                Array.Copy(value.Pixels, value.Chunk * ChunkBytes, packet, Header, ChunkBytes);
            }
            else if (value.Operation == Dig)
            {
                Array.Copy(BitConverter.GetBytes((ushort)count), 0, packet, 26, 2);
                for (int index = 0; index < count; index++)
                {
                    int offset = Header + index * 8;
                    Array.Copy(BitConverter.GetBytes(value.Digs[index].Pixel), 0, packet, offset, 2);
                    Array.Copy(BitConverter.GetBytes(value.Digs[index].Radius), 0, packet, offset + 2, 2);
                    Array.Copy(BitConverter.GetBytes(value.Digs[index].Amount), 0, packet, offset + 4, 4);
                }
            }
            else if (value.Operation == Goop) Array.Copy(value.Pixels, 0, packet, Header, 32);
            else if (value.Operation == Explosion)
            {
                Array.Copy(BitConverter.GetBytes(value.ExplosionX), 0, packet, 28, 4);
                Array.Copy(BitConverter.GetBytes(value.ExplosionY), 0, packet, 32, 4);
            }
            return packet;
        }

        internal static bool Valid(byte[] packet, byte revision)
        {
            if (packet == null || packet.Length < Header || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != 0x7D || packet[6] != 0 || packet[7] != revision || packet[25] != EnvironmentKind
                || BitConverter.ToInt32(packet, 8) <= 0 || BitConverter.ToUInt32(packet, 12) == 0
                || !Finite(BitConverter.ToSingle(packet, 16)) || !Finite(BitConverter.ToSingle(packet, 20))) return false;
            byte operation = packet[24];
            if (operation == State)
            {
                float reveal = BitConverter.ToSingle(packet, 28);
                return packet.Length == Header + ChunkBytes && packet[5] == 0 && packet[26] < Chunks
                    && (packet[27] & ~(Open | LockVisible)) == 0 && Finite(reveal) && reveal >= 0f && reveal <= 1f
                    && ((packet[27] & Open) == 0 || (BitConverter.ToInt32(packet, 32) >= 6
                        && BitConverter.ToInt32(packet, 36) == 6));
            }
            if (packet[5] < 1 || packet[5] > 3) return false;
            if (operation == Dig)
            {
                int count = BitConverter.ToUInt16(packet, 26);
                if (count == 0 || count > MaxDigs || packet.Length != Header + count * 8) return false;
                for (int index = 0; index < count; index++)
                {
                    int offset = Header + index * 8;
                    float amount = BitConverter.ToSingle(packet, offset + 4);
                    if (BitConverter.ToUInt16(packet, offset) >= 4096 || BitConverter.ToUInt16(packet, offset + 2) != 10
                        || !Finite(amount) || amount <= 0f) return false;
                }
                return true;
            }
            if (operation == Goop) return packet.Length == Header + 32;
            return packet.Length == Header && (operation == Blank || operation == Explosion
                && Finite(BitConverter.ToSingle(packet, 28)) && Finite(BitConverter.ToSingle(packet, 32)));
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
